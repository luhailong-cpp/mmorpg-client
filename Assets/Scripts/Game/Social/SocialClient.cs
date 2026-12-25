using System;
using Google.Protobuf;
using Chatpb;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Social
{
    /// <summary>
    /// Live text chat only. No invented group service, profile metadata or rumor schema.
    /// 世界频道的新消息靠服务端推送 NotifyWorldChat(至多一次);打开面板、切换频道、点刷新和发送成功后拉一次历史补齐,不定时轮询。
    /// </summary>
    public sealed class SocialClient : IDisposable
    {
        public static string RecoveryMessage => UiText.Get(UiTextIds.GAME_SOCIAL_0018);
        /// <summary>举报补充说明的字节上限,与服务端 go/chat 的 maxReportDetailSize 同值(服务端按 UTF-8 字节数收)。</summary>
        public const int MaxReportDetailBytes=200;
        private readonly IBattleTransport _net; private readonly SocialState _state; private readonly Func<object> _identity;
        private object _observed; private int _generation; private bool _busy,_reconnect,_disposed;
        private SocialChannel? _queued;
        public bool Busy=>_busy; public bool RequiresReconnect=>_reconnect;
        public SocialClient(IBattleTransport net,SocialState state,Func<object> connectionIdentity=null)
        {
            _net=net??throw new ArgumentNullException(nameof(net));_state=state??throw new ArgumentNullException(nameof(state));
            if(state.IsPreview)throw new ArgumentException("Live transport cannot bind to preview state.");
            _identity=connectionIdentity??(()=>net);_observed=_identity();_net.Disconnected+=Disconnected;_state.Reset(net.PlayerId);Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0019));
            // 同一消息号只保留最后注册的处理器:换角色或重连后新建的 SocialClient 会替换掉旧的;旧实例 Dispose 之后它的处理器直接返回。
            _net.RegisterNotify(ClientPlayerChatRpc.NotifyWorldChatMessageId,WorldChatPushed);
            _net.RegisterNotify(ClientPlayerChatRpc.NotifyWorldChatRetractedMessageId,WorldChatRetractedPushed);
        }
        // 世界频道推送(docs/design/chat-world-channel-fanout.md §4):只收当前已就绪的角色;解析失败整条丢弃,下次拉历史补上。
        private void WorldChatPushed(MessageContent content)
        {
            if(_disposed||content==null||!_net.IsReady||_net.PlayerId==0)return;
            ChatMessage message;
            try{message=ChatMessage.Parser.ParseFrom(content.SerializedMessage);}
            catch(InvalidProtocolBufferException){return;}
            _state.ApplyPushed(SocialChannel.World,message);
        }
        private void WorldChatRetractedPushed(MessageContent content)
        {
            if(_disposed||content==null||!_net.IsReady||_net.PlayerId==0)return;
            ChatRetractedNotify notify;
            try{notify=ChatRetractedNotify.Parser.ParseFrom(content.SerializedMessage);}
            catch(InvalidProtocolBufferException){return;}
            if(_state.ApplyRetracted(SocialChannel.World,notify.SenderPlayerId,notify.SendTimeMs))
                Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0020));
        }
        public void ObserveConnection()
        {
            if(_disposed)return;object id=_identity();if(ReferenceEquals(id,_observed))return;
            _observed=id;_busy=false;_reconnect=false;Reset();
        }
        public void Reset()
        {
            if(_busy)_reconnect=true;++_generation;_busy=false;_queued=null;_state.Reset(_net.PlayerId);Publish(_reconnect?RecoveryMessage:UiText.Get(UiTextIds.GAME_SOCIAL_0021));
        }
        private void Disconnected(){_observed=_identity();_busy=false;_reconnect=false;Reset();}
        public void Refresh(SocialChannel channel)
        {
            ObserveConnection();if(_disposed)return;
            if(!Supported(channel)){Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0022));return;}
            if(_busy){_queued=channel;return;}
            Request(ClientPlayerChatRpc.PullChatHistoryMessageId,new PullChatHistoryRequest{Channel=Proto(channel),Limit=50},PullChatHistoryResponse.Parser,response=>
            {if(!Accept(response.ErrorMessage))return;_state.ApplyHistory(channel,response.Messages);Publish(response.Messages.Count==0?UiText.Get(UiTextIds.GAME_SOCIAL_0023):UiText.Get(UiTextIds.GAME_SOCIAL_0024));});
        }
        public bool Send(SocialChannel channel,string text)
        {
            text=(text??"").Trim();ObserveConnection();
            if(channel==SocialChannel.System||!Supported(channel)||!SocialState.ValidMessage(text)){Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0025));return false;}
            if(!Ready())return false;
            var request=new SendChatRequest{RequestId=Guid.NewGuid().ToString("N"),Message=new ChatMessage{SenderPlayerId=_net.PlayerId,Channel=Proto(channel),Content=text}};
            Request(ClientPlayerChatRpc.SendChatMessageId,request,SendChatResponse.Parser,response=>
            {
                if(!Accept(response.ErrorMessage))return;
                // Only the acknowledged draft is cleared. Text typed while the request was pending survives.
                if(_state.Draft(channel).Trim()==text)_state.SetDraft(channel,"");
                Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0026));Refresh(channel);
            });return true;
        }
        public bool Report(SocialChannel channel,ulong targetSenderPlayerId,long sendTimeMs,uint reason,string detail="")
        {
            ObserveConnection();
            if(!Supported(channel)||targetSenderPlayerId==0||sendTimeMs<=0||reason==0||reason>4)
            {Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0027));return false;}
            // 超过服务端的字节上限会被当成参数错误拒掉,玩家只看得到一句「未完成请求」:在这里先说清楚。
            detail=(detail??"").Trim();
            if(System.Text.Encoding.UTF8.GetByteCount(detail)>MaxReportDetailBytes){Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0028));return false;}
            if(!Ready())return false;
            var request=new ReportChatRequest
            {
                Channel=Proto(channel),
                TargetSenderPlayerId=targetSenderPlayerId,
                SendTimeMs=sendTimeMs,
                Reason=reason,
                Detail=detail
            };
            Request(ClientPlayerChatRpc.ReportChatMessageId,request,ReportChatResponse.Parser,response=>
            {
                if(!Accept(response.ErrorMessage))return;
                Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0029));
            });
            return true;
        }
        private static bool Supported(SocialChannel c)=>c==SocialChannel.World;
        private static ChatChannelType Proto(SocialChannel c)=>c==SocialChannel.World?ChatChannelType.World:c==SocialChannel.Team?ChatChannelType.Team:ChatChannelType.System;
        private bool Ready()
        {
            if(_disposed||_busy)return false;if(_reconnect){Publish(RecoveryMessage);return false;}
            if(!_net.IsReady||_net.PlayerId==0){Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0030));return false;}return true;
        }
        private bool Accept(TipInfoMessage tip)
        {
            if(tip==null||tip.Id==0)return true;
            // 限流/防刷/屏蔽提示均保留草稿,按服务端提示码给出明确引导。
            Publish(tip.Id switch
            {
                (uint)common_error.KRateLimitExceeded=>UiText.Get(UiTextIds.GAME_SOCIAL_0031)+tip.Id+UiText.Get(UiTextIds.GAME_SOCIAL_0032),
                (uint)chat_error.KChatContentRejected=>UiText.Get(UiTextIds.GAME_SOCIAL_0033),
                (uint)chat_error.KChatContentCheckUnavailable=>UiText.Get(UiTextIds.GAME_SOCIAL_0034),
                (uint)chat_error.KChatLevelTooLow=>UiText.Get(UiTextIds.GAME_SOCIAL_0035),
                (uint)chat_error.KChatDuplicateSpam=>UiText.Get(UiTextIds.GAME_SOCIAL_0036),
                (uint)chat_error.KChatPrivateTargetLimit=>UiText.Get(UiTextIds.GAME_SOCIAL_0037),
                (uint)chat_error.KChatContactRejected=>UiText.Get(UiTextIds.GAME_SOCIAL_0038),
                (uint)chat_error.KChatMessageNotFound=>UiText.Get(UiTextIds.GAME_SOCIAL_0039),
                _=>UiText.Get(UiTextIds.GAME_SOCIAL_0040)+tip.Id+UiText.Get(UiTextIds.GAME_SOCIAL_0041)
            });
            return false;
        }
        private void Publish(string message)=>_state.RuntimeStatus(_net.IsReady&&_net.PlayerId!=0,_busy,_reconnect,message);
        private void Request<T>(uint id,IMessage request,MessageParser<T> parser,Action<T> success) where T:IMessage<T>
        {
            if(!Ready())return;int generation=++_generation;ulong player=_net.PlayerId;object connection=_observed;
            _busy=true;Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0042));
            _net.Call(id,request,parser,response=>
            {
                if(!Current(generation,player,connection))return;_busy=false;success(response);
                if(!_busy&&_queued.HasValue){var next=_queued.Value;_queued=null;Refresh(next);}
            },error=>
            {
                if(!Current(generation,player,connection))return;_busy=false;_queued=null;
                bool rejected=IsDefiniteRejection(error);_reconnect=!rejected;
                Publish(rejected?UiText.Get(UiTextIds.GAME_SOCIAL_0043):RecoveryMessage);
            });
        }
        private static bool IsDefiniteRejection(string error)
        {
            if(error==RpcGuard.CircuitOpenError)return true; // 本地就拦下了，没有发出去
            const string prefix="server tip=";
            if(string.IsNullOrEmpty(error)||!error.StartsWith(prefix,StringComparison.Ordinal)||!uint.TryParse(error.Substring(prefix.Length),out uint tip))return false;
            // ServiceUnavailable 与 ChatContentCheckUnavailable 均按故障处理:发送结果尚未确认。
            return tip==(uint)common_error.KInvalidParameter||tip==(uint)common_error.KFeatureUnavailable||tip==(uint)common_error.KRateLimitExceeded||tip==(uint)common_error.KMessageSizeExceeded
                ||tip==(uint)chat_error.KChatContentRejected||tip==(uint)chat_error.KChatLevelTooLow||tip==(uint)chat_error.KChatDuplicateSpam
                ||tip==(uint)chat_error.KChatPrivateTargetLimit||tip==(uint)chat_error.KChatContactRejected||tip==(uint)chat_error.KChatMessageNotFound;
        }
        private bool Current(int generation,ulong player,object connection)=>!_disposed&&generation==_generation&&_net.IsReady&&_net.PlayerId==player&&ReferenceEquals(connection,_identity());
        public void Dispose(){_disposed=true;++_generation;_busy=false;_queued=null;_net.Disconnected-=Disconnected;}
    }
}
