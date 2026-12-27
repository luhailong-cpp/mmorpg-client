using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Google.Protobuf;
using Mailpb;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Common;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Table;

namespace MmorpgClient.Game.Mail
{
    /// <summary>真实gate邮件适配。资产只认服务端状态，连接/角色/操作代次共同拦截旧回包。</summary>
    public sealed class MailClient : IDisposable
    {
        private readonly IBattleTransport _net;
        private readonly Func<object> _connection;
        private readonly object _boundConnection;
        private readonly ulong _player;
        private readonly MailUiState _state;
        // 只比较本连接已完成的权威列表；领取受理、PENDING 和分页中间结果都不能触发到账刷新。
        private HashSet<string> _claimedMailIds = new(StringComparer.Ordinal);
        private bool _disposed, _queued;
        private int _generation, _uiGeneration;
        private long _nextPendingRefresh;
        private readonly Func<long> _monotonicMs;
        public bool HasUnseenNotice => _queued;
        public event Action AssetRefreshRequired;
        public MailClient(IBattleTransport net, Func<object> connection, MailUiState state, Func<long> monotonicMs=null)
        {
            _net=net??throw new ArgumentNullException(nameof(net));_connection=connection??throw new ArgumentNullException(nameof(connection));
            _state=state??throw new ArgumentNullException(nameof(state));_boundConnection=connection();_player=net.PlayerId;
            _monotonicMs=monotonicMs??(()=>System.Diagnostics.Stopwatch.GetTimestamp()*1000/System.Diagnostics.Stopwatch.Frequency);
            _state.ActionRequested+=Request;_net.Disconnected+=Disconnected;
            _net.RegisterNotify(MessageIds.MailNotifyMailChanged,_=>{if(Current())_queued=true;});
            _state.BeginOnline();
        }
        private bool Current()=>!_disposed&&_net.IsReady&&_net.PlayerId==_player&&_player!=0&&ReferenceEquals(_boundConnection,_connection());
        public void Tick(bool visible)
        {
            if(!Current()||!visible||_state.IsBusy)return;
            // 结果没确认的操作和还在送达的附件，都隔两秒自己重拉一次，不用玩家去点刷新，更不用重连。
            if(_queued||(_monotonicMs()>=_nextPendingRefresh&&_state.NeedsFollowUp))
            {_queued=false;_nextPendingRefresh=_monotonicMs()+2000;_state.Refresh();}
        }
        private void Request(MailRequest request)
        {
            if(!Current()){_state.Fail(request.Generation,UiText.Get(UiTextIds.GAME_MAIL_0001));return;}
            _uiGeneration=request.Generation;int generation=++_generation;
            var ids=new List<ulong>();foreach(string id in request.MessageIds){if(!ulong.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out ulong value)||value==0){_state.Fail(request.Generation,UiText.Get(UiTextIds.GAME_MAIL_0002));return;}ids.Add(value);}
            if(ids.Count>100&&request.Operation!=MailOperation.ClaimAll){_state.Fail(request.Generation,UiText.Get(UiTextIds.GAME_MAIL_0003));return;}
            switch(request.Operation)
            {
                case MailOperation.Refresh: Fetch(generation,0,new List<MailMessage>(),"");break;
                case MailOperation.Read: Call(generation,MessageIds.MailReadMail,new ReadMailRequest{MailId=ids[0]},ReadMailResponse.Parser,r=>ApplyRead(generation,r));break;
                case MailOperation.Claim:
                case MailOperation.ClaimAll:
                    ClaimBatch(generation,ids,0,"");break;
                case MailOperation.Delete:
                    var delete=new DeleteMailsRequest();delete.MailIds.Add(ids);Call(generation,MessageIds.MailDeleteMails,delete,DeleteMailsResponse.Parser,r=>Fetch(generation,0,new List<MailMessage>(),r.ProtectedMailIds.Count>0?UiText.Get(UiTextIds.GAME_MAIL_0004):DescribeTip(r.ErrorMessage)));break;
                case MailOperation.ClearRead: Call(generation,MessageIds.MailClearReadMails,new ClearReadMailsRequest(),ClearReadMailsResponse.Parser,r=>Fetch(generation,0,new List<MailMessage>(),r.ProtectedMailIds.Count>0?UiText.Get(UiTextIds.GAME_MAIL_0005):DescribeTip(r.ErrorMessage)));break;
            }
        }
        /// <summary>回包带着这一封的最新状态，换掉它就够。每读一封都整本重拉的话，连着点开几封就会撞上列表的限频。</summary>
        private void ApplyRead(int generation,ReadMailResponse response)
        {
            var read=response.Mail==null||response.ErrorMessage?.Id>0?null:Map(response.Mail);
            // 刚到账的走列表那条路，背包才会跟着刷新。
            if(read==null||(read.Claimed&&!_claimedMailIds.Contains(read.Id))){Fetch(generation,0,new List<MailMessage>(),DescribeTip(response.ErrorMessage));return;}
            _state.Complete(_uiGeneration,_state.Messages.Select(m=>m.Id==read.Id?read:m));
        }
        private void ClaimBatch(int generation,List<ulong> ids,int offset,string message)
        {
            var request=new ClaimMailAttachmentsRequest();request.MailIds.Add(ids.Skip(offset).Take(100));
            Call(generation,MessageIds.MailClaimMailAttachments,request,ClaimMailAttachmentsResponse.Parser,response=>
            {string result=DescribeTip(response.ErrorMessage);if(result.Length==0)result=response.Results.Select(x=>DescribeTip(x.ErrorMessage)).FirstOrDefault(x=>x.Length>0)??message;
                if(response.ErrorMessage?.Id>0||offset+100>=ids.Count){Fetch(generation,0,new List<MailMessage>(),result.Length==0?UiText.Get(UiTextIds.GAME_MAIL_0006):result);return;}
                ClaimBatch(generation,ids,offset+100,result);});
        }
        private void Fetch(int generation,ulong before,List<MailMessage> messages,string message)
        {
            Call(generation,MessageIds.MailListMails,new ListMailsRequest{BeforeMailId=before,Limit=100},ListMailsResponse.Parser,response=>
            {
                string failure=DescribeTip(response.ErrorMessage);if(failure.Length>0){Failed(failure);return;}
                int had=messages.Count;var seen=new HashSet<string>(messages.Select(m=>m.Id));foreach(var mail in response.Mails){var view=Map(mail);if(seen.Add(view.Id))messages.Add(view);}
                ulong next=response.NextBeforeMailId;
                if(next!=0)
                {
                    // 邮件号是打散过的，不能比大小判断翻没翻动；这一页没带来新邮件才是原地打转。
                    if(messages.Count==had||messages.Count>=1000){Failed(UiText.Get(UiTextIds.GAME_MAIL_0007));return;}
                    Fetch(generation,next,messages,message);return;
                }
                var claimed=new HashSet<string>(messages.Where(m=>m.Claimed).Select(m=>m.Id),StringComparer.Ordinal);
                bool refreshAssets=claimed.Any(id=>!_claimedMailIds.Contains(id));
                if(!_state.Complete(_uiGeneration,messages,message))return;
                _claimedMailIds=claimed;_nextPendingRefresh=_monotonicMs()+2000;
                // 新连接首次读到已领取也重拉快照；重复列表不反复读背包，不按附件计算增量。
                if(refreshAssets&&Current())AssetRefreshRequired?.Invoke();
            });
        }
        private void Call<T>(int generation,uint id,IMessage request,MessageParser<T> parser,Action<T> receive)where T:IMessage<T>
        {
            if(!Current()||generation!=_generation||!_state.IsPending(_uiGeneration))return;
            // 回调按传输契约回到主线程；同一调用只消费首个结果，不能让旧领取/前页碰到下一段。
            bool completed=false;
            _net.Call(id,request,parser,response=>
            {if(completed||!Current()||generation!=_generation)return;completed=true;if(!_state.IsPending(_uiGeneration))return;receive(response);},error=>
            {
                if(completed||!Current()||generation!=_generation)return;completed=true;
                // 服务端的读、领、删、清理重复做都一样，成没成不知道时重拉列表就清楚了。限频、熔断是确定没执行，只请玩家稍后再试。
                bool refused=error==RpcGuard.CircuitOpenError||(RpcStatus.TryParseLegacyServerTip(error,out uint tip)&&tip!=(uint)common_error.KServiceUnavailable);
                Failed(refused?UiText.Get(UiTextIds.GAME_MAIL_0018):null);
            });
        }
        /// <summary>隔两秒再自动重拉：限频窗口是一秒半，马上重拉还会被挡。</summary>
        private void Failed(string message){_nextPendingRefresh=_monotonicMs()+2000;_state.Fail(_uiGeneration,message,sent:true);}
        private void Disconnected(){if(_disposed)return;++_generation;_state.Reset();}
        public static MailMessage Map(MailView value)
        {
            // 没有附件的个人邮件是通知(例如赠礼收回、赠礼退款),不是奖励:归到「系统」,寄件人写「系统来信」。
            bool isReward = value.Kind == MailKind.Personal &&
                (value.Attachments?.Currencies.Count > 0 || value.Attachments?.Items.Count > 0);
            uint senderTextId = value.Kind == MailKind.Guild
                ? UiTextIds.SERVER_MAIL_SENDER_GUILD
                : isReward
                    ? UiTextIds.SERVER_MAIL_SENDER_REWARD
                    : UiTextIds.SERVER_MAIL_SENDER_SYSTEM;
            var result = new MailMessage
            {
                Id = value.MailId.ToString(CultureInfo.InvariantCulture),
                RawTitle = value.Title ?? string.Empty,
                RawBody = value.Body ?? string.Empty,
                Title = UiText.ResolveServerText(value.Title, allowLocalizedToken: true),
                Body = UiText.ResolveServerText(value.Body, allowLocalizedToken: true),
                SenderTextId = senderTextId,
                Sender = UiText.Get(senderTextId),
                Category = isReward ? MailCategory.Reward : MailCategory.System,
                SentAt = (long)Math.Min(value.SentMs / 1000, (ulong)long.MaxValue),
                ExpiresAt = (long)Math.Min(value.ExpireMs / 1000, (ulong)long.MaxValue),
                IsRead = value.IsRead,
                Claimed = value.ClaimState == MailClaimState.MailClaimClaimed,
                DeliveryPending = value.ClaimState == MailClaimState.MailClaimPending,
                RequiresManual = value.ClaimState == MailClaimState.MailClaimManual || (uint)value.ClaimState > (uint)MailClaimState.MailClaimManual
            };
            if (value.Attachments != null)
            {
                foreach (var currency in value.Attachments.Currencies)
                {
                    result.Rewards.Add(new MailReward
                    {
                        Name = CurrencyLabels.Name(currency.CurrencyType, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0019) + currency.CurrencyType),
                        IconKey = "round_badge_lotus",
                        Count = currency.Amount > long.MaxValue ? long.MaxValue : (long)currency.Amount,
                        IsCurrency = true,
                        CurrencyType = currency.CurrencyType,
                    });
                }
                foreach (var item in value.Attachments.Items)
                {
                    string itemName = ItemTableManager.Instance.FindById(item.ConfigId)?.Name;
                    if (string.IsNullOrEmpty(itemName))
                        itemName = UiText.GetTableText("Item", item.ConfigId, "name", UiText.Get(UiTextIds.GAME_MAIL_0009) + item.ConfigId);
                    result.Rewards.Add(new MailReward
                    {
                        Name = itemName,
                        IconKey = "icon-chest",
                        Count = item.Count,
                        ItemConfigId = item.ConfigId,
                    });
                }
            }
            return result;
        }
        public static string DescribeTip(TipInfoMessage tip)=>tip==null||tip.Id==0?"":tip.Id switch
        {
            (uint)mail_error.KMailNotFound=>UiText.Get(UiTextIds.GAME_MAIL_0010),
            (uint)mail_error.KMailExpired=>UiText.Get(UiTextIds.GAME_MAIL_0011),
            (uint)mail_error.KMailRecipientBoxFull=>UiText.Get(UiTextIds.GAME_MAIL_0012),
            (uint)mail_error.KMailAttachmentInvalid=>UiText.Get(UiTextIds.GAME_MAIL_0013),
            (uint)mail_error.KMailRequestConflict=>UiText.Get(UiTextIds.GAME_MAIL_0014),
            (uint)mail_error.KMailClaimPending=>UiText.Get(UiTextIds.GAME_MAIL_0015),
            (uint)mail_error.KMailClaimManual=>UiText.Get(UiTextIds.GAME_MAIL_0016),
            (uint)mail_error.KMailAttachmentProtected=>UiText.Get(UiTextIds.GAME_MAIL_0017),
            _=>UiText.Get(UiTextIds.GAME_MAIL_0018)
        };
        public void Dispose(){if(_disposed)return;_disposed=true;++_generation;_state.ActionRequested-=Request;_net.Disconnected-=Disconnected;}
    }
}
