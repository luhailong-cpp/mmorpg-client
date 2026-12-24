using System;
using System.Collections.Generic;
using System.Linq;
using Chatpb;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Social;
using MmorpgClient.Net.Generated;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Social
{
    public sealed class SocialStateTests
    {
        [Test] public void ProductionStartsEmptyAndCannotLoadSamples()
        {var s=new SocialState();Assert.That(s.Groups,Is.Empty);Assert.That(s.Rumors,Is.Empty);Assert.That(s.Messages(SocialChannel.World),Is.Empty);Assert.Throws<InvalidOperationException>(()=>s.LoadDemo());Assert.That(s.PreviewSend(SocialChannel.World,"你好"),Is.False);}
        [Test] public void ExplicitPreviewContainsThreeCompleteViews()
        {var s=new SocialState(true);Assert.That(s.Groups.Count,Is.EqualTo(2));Assert.That(s.Messages(SocialChannel.World).Count,Is.EqualTo(6));Assert.That(s.Rumors.Count,Is.EqualTo(5));Assert.That(s.People.Count(),Is.EqualTo(6));}
        [TestCase(SocialChannel.Current)] [TestCase(SocialChannel.Guild)] [TestCase(SocialChannel.Team)] [TestCase(SocialChannel.System)]
        public void CurrentServerDoesNotPretendUnsupportedChannelsExist(SocialChannel c)
        {var s=new SocialState();s.RuntimeStatus(true,false,false,"");Assert.That(s.Supports(c),Is.False);Assert.That(s.CanSend(c),Is.False);}
        [Test] public void DraftsAreIndependentAcrossChannels()
        {var s=new SocialState(true);s.SetDraft(SocialChannel.World,"世界草稿");s.SelectChannel(SocialChannel.Guild);s.SetDraft(SocialChannel.Guild,"同门草稿");s.SelectChannel(SocialChannel.World);Assert.That(s.Draft(s.Channel),Is.EqualTo("世界草稿"));Assert.That(s.Draft(SocialChannel.Guild),Is.EqualTo("同门草稿"));}
        [Test] public void MessageValidationUsesUnicodeCodePointsWithoutTruncatingComposition()
        {string emoji=char.ConvertFromUtf32(0x1F33F);string value=string.Concat(Enumerable.Repeat(emoji,120));Assert.That(SocialState.TextLength(value),Is.EqualTo(120));Assert.That(SocialState.ValidMessage(value),Is.True);Assert.That(SocialState.ValidMessage(value+emoji),Is.False);Assert.That(SocialState.ValidMessage(" \n "),Is.False);}
        [Test] public void SharingCardPreservesUnsentComposerDraft()
        {var s=new SocialState(true);s.SetDraft(SocialChannel.World,"稍后发送的问候");Assert.That(s.PreviewSend(SocialChannel.World,"","bamboo"),Is.True);Assert.That(s.Draft(SocialChannel.World),Is.EqualTo("稍后发送的问候"));Assert.That(s.Messages(SocialChannel.World).Last().Card,Is.EqualTo("bamboo"));}
        [Test] public void GroupInvitesDeduplicateAndPreserveExistingMembers()
        {var s=new SocialState(true);Assert.That(s.Invite(new ulong[]{2,5,5,6}),Is.True);Assert.That(s.SelectedGroup.Members.Count,Is.EqualTo(6));Assert.That(s.SelectedGroup.Members.Distinct().Count(),Is.EqualTo(6));}
        [Test] public void GroupCreateChecksDuplicateAndBlankNames()
        {var s=new SocialState(true);Assert.That(s.CreateGroup(" "),Is.False);Assert.That(s.CreateGroup("青云同游"),Is.False);Assert.That(s.CreateGroup("松风雅集"),Is.True);Assert.That(s.SelectedGroup.Name,Is.EqualTo("松风雅集"));Assert.That(s.SelectedGroup.Members,Is.EqualTo(new ulong[]{1}));}
        [Test] public void RapidCreateAndLeaveCannotReuseAnotherGroupsIdentity()
        {var s=new SocialState(true,()=>1000000);s.CreateGroup("甲");long first=s.SelectedGroupId;s.CreateGroup("乙");s.SelectGroup(first);s.LeaveGroup();s.CreateGroup("丙");Assert.That(s.Groups.Select(g=>g.Id).Distinct().Count(),Is.EqualTo(s.Groups.Count));}
        [Test] public void NonOwnerCannotEditGroupAnnouncement()
        {var s=new SocialState(true);s.SelectGroup(102);string original=s.SelectedGroup.Announcement;Assert.That(s.SaveGroup("修改","改公告"),Is.False);Assert.That(s.SelectedGroup.Announcement,Is.EqualTo(original));}
        [Test] public void GroupPinMuteAndLeaveAreIsolatedToSelectedGroup()
        {var s=new SocialState(true);s.SetGroupPinned(false);s.SetGroupAlerts(false);Assert.That(s.SelectedGroup.Pinned,Is.False);Assert.That(s.SelectedGroup.Alerts,Is.False);Assert.That(s.LeaveGroup(),Is.True);Assert.That(s.Groups.Count,Is.EqualTo(1));Assert.That(s.SelectedGroup.Id,Is.EqualTo(102));}
        [Test] public void GroupSendValidatesAndClearsOnlyItsOwnDraft()
        {var s=new SocialState(true);s.SetDraft(SocialChannel.World,"世界保留");s.SelectedGroup.Draft="群聊问候";Assert.That(s.SendGroup("群聊问候"),Is.True);Assert.That(s.SelectedGroup.Draft,Is.Empty);Assert.That(s.Draft(SocialChannel.World),Is.EqualTo("世界保留"));Assert.That(s.SelectedGroup.Messages.Last().Text,Is.EqualTo("群聊问候"));}
        [Test] public void RumorFiltersAndCountdownAreReadOnlyAndClockDriven()
        {long now=1000000;var s=new SocialState(true,()=>now);s.FilterRumors(RumorCategory.Beast,"");Assert.That(s.FilteredRumors().Count(),Is.EqualTo(2));Assert.That(s.Rumors[0].StateLabel(now),Does.Contain("03:00"));now+=181000;Assert.That(s.Rumors[0].StateLabel(now),Does.Contain("现身时刻已到"));Assert.That(s.Rumors[0].Text,Does.Not.Contain("3分钟后"));s.FilterRumors(RumorCategory.Treasure,"不存在");Assert.That(s.FilteredRumors(),Is.Empty);Assert.That(s.PreviewSend(SocialChannel.System,"不能说话"),Is.False);}
        [Test] public void AuthoritativeHistoryFiltersWrongChannelAndSortsOldestFirst()
        {var s=new SocialState();s.Reset(8);s.ApplyHistory(SocialChannel.World,new[]{new ChatMessage{Channel=ChatChannelType.World,Content="新",SendTimeMs=20,SenderPlayerId=9},new ChatMessage{Channel=ChatChannelType.Team,Content="不属于世界",SendTimeMs=15},new ChatMessage{Channel=ChatChannelType.World,Content="旧",SendTimeMs=10,SenderPlayerId=8}});Assert.That(s.Messages(SocialChannel.World).Select(m=>m.Text),Is.EqualTo(new[]{"旧","新"}));Assert.That(s.Messages(SocialChannel.World)[0].SenderName,Is.EqualTo("我"));}
        [Test] public void HistoryMergesWithEarlierPushesInsteadOfReplacingThem()
        {
            var s=new SocialState();s.Reset(8);
            s.ApplyPushed(SocialChannel.World,World(9,"推送先到",30));
            s.ApplyHistory(SocialChannel.World,new[]{World(8,"旧",10),World(9,"中",20)});
            Assert.That(s.Messages(SocialChannel.World).Select(m=>m.Text),Is.EqualTo(new[]{"旧","中","推送先到"}),"拉历史途中或之前到达的推送不能被历史冲掉");
            s.ApplyHistory(SocialChannel.World,new[]{World(8,"旧",10),World(9,"中",20),World(9,"推送先到",30)});
            Assert.That(s.Messages(SocialChannel.World).Count,Is.EqualTo(3),"历史里补到同一条推送不重复");
        }
        [Test] public void DuplicateOrWrongChannelPushIsIgnoredWithoutChangeEvent()
        {
            var s=new SocialState();s.Reset(8);int changes=0;s.Changed+=()=>changes++;
            s.ApplyPushed(SocialChannel.World,World(9,"你好",10));
            s.ApplyPushed(SocialChannel.World,World(9,"你好",10));
            s.ApplyPushed(SocialChannel.World,new ChatMessage{Channel=ChatChannelType.Team,SenderPlayerId=9,Content="队伍",SendTimeMs=11});
            Assert.That(s.Messages(SocialChannel.World).Select(m=>m.Text),Is.EqualTo(new[]{"你好"}));
            Assert.That(changes,Is.EqualTo(1));
        }
        [Test] public void PushCountsUnreadOnlyWhileTheChannelIsNotOnScreen()
        {
            var s=new SocialState();s.Reset(8);
            s.ApplyPushed(SocialChannel.World,World(9,"第一条",10));
            Assert.That(s.Unread(SocialChannel.World),Is.EqualTo(1));
            s.SelectPage(SocialPage.World);s.SelectChannel(SocialChannel.World);
            s.ApplyPushed(SocialChannel.World,World(9,"第二条",20));
            Assert.That(s.Unread(SocialChannel.World),Is.Zero);
        }
        [Test] public void LocalWindowKeepsOnlyTheNewestMessages()
        {
            var s=new SocialState();s.Reset(8);s.SelectPage(SocialPage.World);s.SelectChannel(SocialChannel.World);
            for(int i=1;i<=SocialState.HistoryLimit+5;i++)s.ApplyPushed(SocialChannel.World,World(9,"消息"+i,i));
            Assert.That(s.Messages(SocialChannel.World).Count,Is.EqualTo(SocialState.HistoryLimit));
            Assert.That(s.Messages(SocialChannel.World)[0].Text,Is.EqualTo("消息6"));
            s.SelectPage(SocialPage.Groups);
            s.ApplyHistory(SocialChannel.World,new[]{World(9,"更早的历史",0)});
            Assert.That(s.Unread(SocialChannel.World),Is.Zero,"落在窗口之外的旧消息不算未读");
        }
        private static ChatMessage World(ulong sender,string text,long timeMs)=>new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=sender,Content=text,SendTimeMs=timeMs};
        [Test] public void SessionResetClearsEveryDraftMessageGroupAndRumor()
        {var s=new SocialState(true);s.SetDraft(SocialChannel.Team,"旧草稿");s.Reset(99);Assert.That(s.PlayerId,Is.EqualTo(99));Assert.That(s.Groups,Is.Empty);Assert.That(s.Rumors,Is.Empty);foreach(var c in SocialState.ChatChannels){Assert.That(s.Draft(c),Is.Empty);Assert.That(s.Messages(c),Is.Empty);}}
    }
    public sealed class SocialClientTests
    {
        private SocialFakeTransport _net;private SocialState _state;private SocialClient _client;private object _connection;
        [SetUp]public void SetUp(){_connection=new object();_net=new SocialFakeTransport();_state=new SocialState();_client=new SocialClient(_net,_state,()=>_connection);}
        [TearDown]public void TearDown()=>_client.Dispose();
        [Test]public void RefreshUsesExistingMessageNumberChannelAndFiftyItemLimit()
        {_client.Refresh(SocialChannel.World);Assert.That(_net.Calls.Single().Id,Is.EqualTo(ClientPlayerChatRpc.PullChatHistoryMessageId));var request=(PullChatHistoryRequest)_net.Calls[0].Request;Assert.That(request.Channel,Is.EqualTo(ChatChannelType.World));Assert.That(request.Limit,Is.EqualTo(50));Assert.That(request.PeerPlayerId,Is.Zero);}
        [TestCase(SocialChannel.Current)][TestCase(SocialChannel.Guild)][TestCase(SocialChannel.Team)][TestCase(SocialChannel.System)]
        public void UnsupportedChannelsNeverSendRpc(SocialChannel channel)
        {_client.Refresh(channel);Assert.That(_client.Send(channel,"问候"),Is.False);Assert.That(_net.Calls,Is.Empty);}
        [Test]public void EmptyOrOverLimitTextNeverReachesTransport()
        {Assert.That(_client.Send(SocialChannel.World," "),Is.False);Assert.That(_client.Send(SocialChannel.World,new string('字',121)),Is.False);Assert.That(_net.Calls,Is.Empty);}
        [Test]public void SendUsesBusinessRequestIdButDoesNotInsertOptimisticMessage()
        {_state.SetDraft(SocialChannel.World,"你好");Assert.That(_client.Send(SocialChannel.World,"你好"),Is.True);var request=(SendChatRequest)_net.Calls[0].Request;Assert.That(_net.Calls[0].Id,Is.EqualTo(ClientPlayerChatRpc.SendChatMessageId));Assert.That(request.RequestId.Length,Is.EqualTo(32));Assert.That(request.Message.Content,Is.EqualTo("你好"));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);Assert.That(_state.Draft(SocialChannel.World),Is.EqualTo("你好"));}
        [Test]public void SuccessfulEmptyProtobufAckClearsAcknowledgedDraftAndPullsHistory()
        {_state.SetDraft(SocialChannel.World,"你好");_client.Send(SocialChannel.World,"你好");_net.Calls[0].Success(new SendChatResponse());Assert.That(_state.Draft(SocialChannel.World),Is.Empty);Assert.That(_net.Calls.Count,Is.EqualTo(2));Assert.That(_net.Calls[1].Id,Is.EqualTo(ClientPlayerChatRpc.PullChatHistoryMessageId));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);var response=new PullChatHistoryResponse();response.Messages.Add(new ChatMessage{SenderPlayerId=11,Channel=ChatChannelType.World,Content="你好",SendTimeMs=123});_net.Calls[1].Success(response);Assert.That(_state.Messages(SocialChannel.World).Single().Text,Is.EqualTo("你好"));}
        [Test]public void NewDraftTypedDuringSendIsPreservedAfterAck()
        {_state.SetDraft(SocialChannel.World,"旧消息");_client.Send(SocialChannel.World,"旧消息");_state.SetDraft(SocialChannel.World,"下一句");_net.Calls[0].Success(new SendChatResponse());Assert.That(_state.Draft(SocialChannel.World),Is.EqualTo("下一句"));}
        [Test]public void InnerServerRejectionPreservesDraftAndAllowsRetry()
        {_state.SetDraft(SocialChannel.World,"你好");_client.Send(SocialChannel.World,"你好");_net.Calls[0].Success(new SendChatResponse{ErrorMessage=new TipInfoMessage{Id=(uint)common_error.KRateLimitExceeded}});Assert.That(_state.Draft(SocialChannel.World),Is.EqualTo("你好"));Assert.That(_client.RequiresReconnect,Is.False);Assert.That(_state.Status,Does.Contain("1008"));}
        [TestCase(common_error.KInvalidParameter)][TestCase(common_error.KFeatureUnavailable)][TestCase(common_error.KRateLimitExceeded)][TestCase(common_error.KMessageSizeExceeded)]public void DefiniteOuterServerTipDoesNotRequireRelogin(common_error tip)
        {_client.Refresh(SocialChannel.World);_net.Calls[0].Error("server tip="+(uint)tip);Assert.That(_client.RequiresReconnect,Is.False);_client.Refresh(SocialChannel.World);Assert.That(_net.Calls.Count,Is.EqualTo(2));}
        [Test]public void OuterServiceUnavailableDoesNotClaimRejectionOrRetryWithNewBusinessId()
        {_state.SetDraft(SocialChannel.World,"回包未知");_client.Send(SocialChannel.World,"回包未知");_net.Calls[0].Error("server tip="+(uint)common_error.KServiceUnavailable);Assert.That(_client.RequiresReconnect,Is.True);Assert.That(_state.Draft(SocialChannel.World),Is.EqualTo("回包未知"));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);Assert.That(_state.Status,Does.Contain("尚未确认"));Assert.That(_client.Send(SocialChannel.World,"回包未知"),Is.False);Assert.That(_net.Calls.Count,Is.EqualTo(1));}
        [Test]public void TimeoutDoesNotClaimSuccessAndBlocksAmbiguousRetryUntilConnectionChanges()
        {_client.Send(SocialChannel.World,"未确认消息");_net.Calls[0].Error("timeout");Assert.That(_client.RequiresReconnect,Is.True);Assert.That(_state.Messages(SocialChannel.World),Is.Empty);_client.Send(SocialChannel.World,"未确认消息");Assert.That(_net.Calls.Count,Is.EqualTo(1));_connection=new object();_client.ObserveConnection();Assert.That(_client.RequiresReconnect,Is.False);_client.Refresh(SocialChannel.World);Assert.That(_net.Calls.Count,Is.EqualTo(2));}
        [Test]public void ResetRejectsLateReplyAndDoesNotReusePendingSlot()
        {_client.Refresh(SocialChannel.World);_client.Reset();_net.Calls[0].Success(History("旧会话消息"));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);Assert.That(_client.RequiresReconnect,Is.True);}
        [Test]public void ConnectionChangeIsRejectedBeforeNextRootObservation()
        {_client.Refresh(SocialChannel.World);_connection=new object();_net.Calls[0].Success(History("旧连接消息"));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);}
        [Test]public void PlayerChangeRejectsOldReply()
        {_client.Refresh(SocialChannel.World);_net.PlayerId=22;_net.Calls[0].Success(History("旧角色消息"));Assert.That(_state.Messages(SocialChannel.World),Is.Empty);_client.Reset();Assert.That(_state.PlayerId,Is.EqualTo(22));}
        [Test]public void ConcurrentRefreshesCoalesceWithoutDuplicateRequest()
        {_client.Refresh(SocialChannel.World);_client.Refresh(SocialChannel.World);_client.Refresh(SocialChannel.World);Assert.That(_net.Calls.Count,Is.EqualTo(1));_net.Calls[0].Success(History("真实消息"));Assert.That(_net.Calls.Count,Is.EqualTo(2));}
        [Test]public void DisconnectedTransportCannotSend()
        {_net.IsReady=false;Assert.That(_client.Send(SocialChannel.World,"你好"),Is.False);Assert.That(_net.Calls,Is.Empty);}
        [Test]public void LiveClientRejectsPreviewState()
        {Assert.Throws<ArgumentException>(()=>new SocialClient(_net,new SocialState(true)));}
        [Test]public void RateLimitTipTellsThePlayerToWaitAndOtherTipsKeepTheGenericText()
        {
            _state.SetDraft(SocialChannel.World,"你好");_client.Send(SocialChannel.World,"你好");
            _net.Calls[0].Success(new SendChatResponse{ErrorMessage=new TipInfoMessage{Id=(uint)common_error.KRateLimitExceeded}});
            Assert.That(_state.Status,Does.Contain("请稍等几秒再发"));Assert.That(_state.Draft(SocialChannel.World),Is.EqualTo("你好"),"被限流的发言没有落库，草稿保留");
            Assert.That(_client.Send(SocialChannel.World,"你好"),Is.True,"限流是明确拒绝，可以直接重发");
            _net.Calls[1].Success(new SendChatResponse{ErrorMessage=new TipInfoMessage{Id=(uint)common_error.KFeatureUnavailable}});
            Assert.That(_state.Status,Does.Contain("聊天服务未完成请求"));
        }
        [Test]public void WorldPushAppearsWithoutAnyRequestAndDedupesWithHistory()
        {
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=44,Content="推送",SendTimeMs=1000});
            Assert.That(_state.Messages(SocialChannel.World).Single().Text,Is.EqualTo("推送"));
            Assert.That(_net.Calls,Is.Empty,"推送不触发拉历史");
            _client.Refresh(SocialChannel.World);_net.Calls[0].Success(History("推送"));
            Assert.That(_state.Messages(SocialChannel.World).Count,Is.EqualTo(1));
        }
        [Test]public void PushIsIgnoredAfterDisposeOrWhileNotReadyAndMalformedPushIsDropped()
        {
            var message=new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=44,Content="推送",SendTimeMs=1000};
            _net.IsReady=false;_net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,message);
            Assert.That(_state.Messages(SocialChannel.World),Is.Empty);
            _net.IsReady=true;
            Assert.DoesNotThrow(()=>_net.Notifies[ClientPlayerChatRpc.NotifyWorldChatMessageId](new MessageContent{MessageId=ClientPlayerChatRpc.NotifyWorldChatMessageId,SerializedMessage=ByteString.CopyFrom(0xFF,0xFF,0xFF)}));
            Assert.That(_state.Messages(SocialChannel.World),Is.Empty);
            _client.Dispose();_net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,message);
            Assert.That(_state.Messages(SocialChannel.World),Is.Empty);
        }
        [Test]public void WorldRetractedPushRemovesMessageAndRefreshesState()
        {
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=44,Content="违规广告",SendTimeMs=1000});
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=45,Content="正常发言",SendTimeMs=1001});
            Assert.That(_state.Messages(SocialChannel.World).Count,Is.EqualTo(2));

            _net.Push(ClientPlayerChatRpc.NotifyWorldChatRetractedMessageId,new ChatRetractedNotify{Channel=ChatChannelType.World,SenderPlayerId=44,SendTimeMs=1000,Reason="platform_async_reject"});
            Assert.That(_state.Messages(SocialChannel.World).Single().Text,Is.EqualTo("正常发言"));
            Assert.That(_state.Status,Does.Contain("撤回"));
        }
        [Test]public void RetractedMessageIsNotBroughtBackByLaterHistoryOrPush()
        {
            var bad=new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=44,Content="违规广告",SendTimeMs=1000};
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,bad);
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatRetractedMessageId,new ChatRetractedNotify{Channel=ChatChannelType.World,SenderPlayerId=44,SendTimeMs=1000});
            // 撤回之后才到的历史应答(在途的拉取,或另一个副本还没过期的缓存)和重复推送都还带着这条:不能合并回来。
            var history=new PullChatHistoryResponse();history.Messages.Add(bad);
            history.Messages.Add(new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=45,Content="正常发言",SendTimeMs=1001});
            _state.ApplyHistory(SocialChannel.World,history.Messages);
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,bad);
            Assert.That(_state.Messages(SocialChannel.World).Single().Text,Is.EqualTo("正常发言"));
            // 撤回先于消息本身到达(推送乱序)也一样。
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatRetractedMessageId,new ChatRetractedNotify{Channel=ChatChannelType.World,SenderPlayerId=46,SendTimeMs=2000});
            _net.Push(ClientPlayerChatRpc.NotifyWorldChatMessageId,new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=46,Content="迟到的违规",SendTimeMs=2000});
            Assert.That(_state.Messages(SocialChannel.World).Single().Text,Is.EqualTo("正常发言"));
        }
        [Test]public void ReportDetailOverTheServerByteLimitNeverReachesTransport()
        {
            // 67 个汉字 = 201 字节,超过服务端的 200 字节上限;66 个正好在上限内。
            Assert.That(_client.Report(SocialChannel.World,44,1000,1,new string('字',67)),Is.False);
            Assert.That(_net.Calls,Is.Empty);
            Assert.That(_state.Status,Does.Contain("补充说明过长"));
            Assert.That(_client.Report(SocialChannel.World,44,1000,1,new string('字',66)),Is.True);
        }
        [Test]public void ReportChatSendsRequestAndHandlesNewModerationTipsWithoutReconnect()
        {
            Assert.That(_client.Report(SocialChannel.World,44,1000,1,"推广引流"),Is.True);
            var req=(ReportChatRequest)_net.Calls[0].Request;
            Assert.That(_net.Calls[0].Id,Is.EqualTo(ClientPlayerChatRpc.ReportChatMessageId));
            Assert.That(req.TargetSenderPlayerId,Is.EqualTo(44));
            Assert.That(req.Reason,Is.EqualTo(1));
            _net.Calls[0].Success(new ReportChatResponse());
            Assert.That(_state.Status,Does.Contain("举报已提交"));

            _state.SetDraft(SocialChannel.World,"vx123456");
            _client.Send(SocialChannel.World,"vx123456");
            _net.Calls[1].Success(new SendChatResponse{ErrorMessage=new TipInfoMessage{Id=(uint)chat_error.KChatContactRejected}});
            Assert.That(_client.RequiresReconnect,Is.False);
            Assert.That(_state.Status,Does.Contain("联系方式"));

            _client.Send(SocialChannel.World,"普通发言");
            _net.Calls[2].Success(new SendChatResponse{ErrorMessage=new TipInfoMessage{Id=(uint)chat_error.KChatLevelTooLow}});
            Assert.That(_state.Status,Does.Contain("等级不足"));
        }
        private static PullChatHistoryResponse History(string text){var response=new PullChatHistoryResponse();response.Messages.Add(new ChatMessage{Channel=ChatChannelType.World,SenderPlayerId=44,Content=text,SendTimeMs=1000});return response;}
    }
    public sealed class SocialUiRootLifecycleTests
    {
        [TestCase(false)] [TestCase(true)]
        public void MissingOrDestroyedViewReleasesClientsAndAllowsRepeatedCleanup(bool built)
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(MmorpgClient.UI.Ugui.Social.SocialUiRoot);
            var navigation = MmorpgClient.UI.Ugui.WorldHudNavigation.Instance;
            var host = new UnityEngine.GameObject("SocialUiRootLifecycleTests");
            host.SetActive(false);
            var root = host.AddComponent<MmorpgClient.UI.Ugui.Social.SocialUiRoot>();
            void Invoke(string name) => type.GetMethod(name, hidden).Invoke(root, null);
            try
            {
                if (built) Invoke("Awake");
                else type.GetProperty("State").SetValue(root, new SocialState());
                var net = new SocialFakeTransport();
                type.GetProperty("Client").SetValue(root, new SocialClient(net, root.State));
                type.GetProperty("Friends").SetValue(root, new FriendClient(net));
                if (built)
                {
                    root.FriendRequests.Bind(root.Friends);
                    UnityEngine.Object.DestroyImmediate(host.transform.Find("SocialCanvas").gameObject);
                }
                Assert.DoesNotThrow(net.Disconnect, "销毁视图后的断线回调不能访问原生控件");
                Assert.DoesNotThrow(() => Invoke("Update"));
                Assert.That(root.Client, Is.Null);
                Assert.That(root.Friends, Is.Null);
                Assert.That(typeof(SocialFakeTransport).GetField("Disconnected", hidden).GetValue(net), Is.Null);
                Assert.DoesNotThrow(root.Toggle);
                Assert.DoesNotThrow(root.HidePanel);
                Assert.DoesNotThrow(() => Invoke("OnDisable"));
                Assert.DoesNotThrow(() => Invoke("OnDestroy"));
                Assert.DoesNotThrow(() => Invoke("OnDestroy"));
                Assert.DoesNotThrow(() => root.State.Notify("晚到的状态"));
                Assert.That(root.enabled, Is.True, "生命周期保护不能永久禁用宿主");
            }
            finally
            {
                Invoke("OnDestroy");
                UnityEngine.Object.DestroyImmediate(host);
                var current = MmorpgClient.UI.Ugui.WorldHudNavigation.Instance;
                if (current != null && current != navigation) UnityEngine.Object.DestroyImmediate(current.gameObject);
            }
        }

        [Test]
        public void FidelityPagesRenderNativeTitleWithoutOpaqueExactTitleOverlay()
        {
            var host = new UnityEngine.GameObject("SocialFidelityTitleTest", typeof(UnityEngine.RectTransform));
            var design = MmorpgClient.UI.Ugui.QdaoUguiFactory.CreateCenteredRect("Design", host.transform, 2560, 1080);
            var state = new SocialState(true);
            var window = new MmorpgClient.UI.Ugui.Social.SocialWindow(design, state);
            try
            {
                foreach (var page in new[] { SocialPage.Groups, SocialPage.World, SocialPage.Rumor })
                {
                    window.Show(page);
                    var title = host.GetComponentsInChildren<TMPro.TMP_Text>(false)
                        .Single(label => label.name == "SocialTitle");
                    Assert.That(title.text, Is.EqualTo("仙  友"), page.ToString());
                    Assert.That(host.GetComponentsInChildren<UnityEngine.UI.Image>(false)
                        .Any(image => image.name == "exact_title"), Is.False, page.ToString());
                }
            }
            finally
            {
                window.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldPushRenderWithDestroyedEventSystemSelectionDoesNotThrowOrFreeze()
        {
            var host = new UnityEngine.GameObject("SocialDestroyedSelectionTest", typeof(UnityEngine.RectTransform));
            var design = MmorpgClient.UI.Ugui.QdaoUguiFactory.CreateCenteredRect("Design", host.transform, 2560, 1080);
            var existingEs = UnityEngine.EventSystems.EventSystem.current;
            UnityEngine.GameObject esGo = null;
            UnityEngine.GameObject ephemeral = null;
            var state = new SocialState();
            state.Reset(8);
            var window = new MmorpgClient.UI.Ugui.Social.SocialWindow(design, state);
            try
            {
                if (existingEs == null)
                {
                    esGo = new UnityEngine.GameObject("TempEventSystem", typeof(UnityEngine.EventSystems.EventSystem));
                    UnityEngine.EventSystems.EventSystem.current = esGo.GetComponent<UnityEngine.EventSystems.EventSystem>();
                }
                window.Show(SocialPage.World, refreshHistory: false);

                ephemeral = new UnityEngine.GameObject("DestroyedFocusTarget");
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(ephemeral);
                UnityEngine.Object.DestroyImmediate(ephemeral);
                ephemeral = null;

                Assert.DoesNotThrow(() => state.ApplyPushed(SocialChannel.World,
                    new ChatMessage { Channel = ChatChannelType.World, SenderPlayerId = 9, Content = "推送测试", SendTimeMs = 1000 }));
                Assert.DoesNotThrow(() => state.ApplyPushed(SocialChannel.World,
                    new ChatMessage { Channel = ChatChannelType.World, SenderPlayerId = 9, Content = "二次推送仍可重绘", SendTimeMs = 2000 }));
            }
            finally
            {
                if (ephemeral != null) UnityEngine.Object.DestroyImmediate(ephemeral);
                window.Dispose();
                if (esGo != null)
                {
                    UnityEngine.EventSystems.EventSystem.current = existingEs;
                    UnityEngine.Object.DestroyImmediate(esGo);
                }
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }

    internal sealed class SocialFakeTransport:IBattleTransport
    {
        internal sealed class CallRecord {public uint Id;public IMessage Request;public Action<IMessage> Success;public Action<string> Error;}
        public readonly List<CallRecord> Calls=new();public ulong PlayerId{get;set;}=11;public bool IsReady{get;set;}=true;public event Action Disconnected;
        public void Disconnect(){IsReady=false;Disconnected?.Invoke();}
        public readonly Dictionary<uint,Action<MessageContent>> Notifies=new();
        public void RegisterNotify(uint id,Action<MessageContent> handler)=>Notifies[id]=handler;
        public void Push(uint id,IMessage message)=>Notifies[id](new MessageContent{MessageId=id,SerializedMessage=message.ToByteString()});
        public void SendOneWay(uint id,IMessage request)=>throw new InvalidOperationException("Social must use acknowledged RPCs.");
        public void Call<T>(uint id,IMessage request,MessageParser<T> parser,Action<T> success,Action<string> error)where T:IMessage<T>
        {Calls.Add(new CallRecord{Id=id,Request=request,Success=response=>success((T)response),Error=error});}
    }
}
