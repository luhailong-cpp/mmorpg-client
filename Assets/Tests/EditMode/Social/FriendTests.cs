using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Friendpb;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Social;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Social;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Social
{
    public sealed class FriendClientTests
    {
        private FriendTransport _net;
        private bool _ready;
        private FriendClient _client;
        [SetUp]
        public void SetUp()
        { _ready = true; _net = new FriendTransport(); _client = new FriendClient(_net, () => _net.Identity, () => _ready); }
        [TearDown] public void TearDown() => _client.Dispose();

        // ── 好友申请 ─────────────────────────────────────────────────────────

        [Test]
        public void PendingListKeepsServerRequestIdAndClonesTheResponse()
        {
            _client.Refresh(FriendLists.Requests);
            Assert.That(_net.Calls.Single().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
            var response = Pending(101);
            _net.Reply(0, response); response.Requests[0].RequestId = 999;
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(101));
            Assert.That(_client.IsFresh(FriendLists.Requests), Is.True);
        }

        [TestCase(true)] [TestCase(false)]
        public void DecisionsSendObservedRequestIdAndSenderHint(bool accept)
        {
            LoadRequest(101);
            Assert.That(accept ? _client.AcceptFriend(101) : _client.RejectFriend(101), Is.True);
            var call = _net.Calls[1];
            if (accept)
            {
                var request = (AcceptFriendRequest)call.Request;
                Assert.That(request.RequestId, Is.EqualTo(101));
                Assert.That(request.FromPlayerId, Is.EqualTo(20));
                Assert.That(AcceptFriendRequest.Parser.ParseFrom(request.ToByteArray()).RequestId, Is.EqualTo(101));
            }
            else
            {
                var request = (RejectFriendRequest)call.Request;
                Assert.That(request.RequestId, Is.EqualTo(101));
                Assert.That(request.FromPlayerId, Is.EqualTo(20));
                Assert.That(RejectFriendRequest.Parser.ParseFrom(request.ToByteArray()).RequestId, Is.EqualTo(101));
            }
        }

        [TestCase(true)] [TestCase(false)]
        public void ZeroIdCannotReachDecisionRpcAndRefreshesInstead(bool accept)
        {
            LoadRequest(0);
            Assert.That(_client.Status, Does.Contain("缺少编号"));
            Assert.That(accept ? _client.AcceptFriend(0) : _client.RejectFriend(0), Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
            Assert.That(_net.Calls.Last().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
        }

        [Test]
        public void StaleUiRequestCannotOperateOnNewGenerationFromTheSameSender()
        {
            LoadRequest(101);
            _client.Refresh(FriendLists.Requests); _net.Reply(1, Pending(202));
            Assert.That(_client.AcceptFriend(101), Is.False);
            Assert.That(_net.Calls.Last().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void SuccessfulDecisionDoesNotDeleteBySenderAndWaitsForAuthority()
        {
            LoadRequest(101); _client.AcceptFriend(101);
            _net.Reply(1, new AcceptFriendResponse());
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(101));
            Assert.That(_client.IsFresh(FriendLists.Requests), Is.False);
            Assert.That(_net.Calls[2].Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
            _net.Reply(2, Pending(202));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
            Assert.That(_client.RejectFriend(202), Is.True);
            Assert.That(((RejectFriendRequest)_net.Calls[3].Request).RequestId, Is.EqualTo(202));
        }

        [Test]
        public void UnknownWriteResultPreservesApplicationAndRequiresFreshList()
        {
            LoadRequest(101); _client.AcceptFriend(101); _net.Fail(1);
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(101));
            Assert.That(_client.Status, Does.Contain("尚未确认"));
            Assert.That(_client.IsFresh(FriendLists.Requests), Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(2), "不自动重发");
            Assert.That(_client.AcceptFriend(101), Is.False);
            Assert.That(_net.Calls.Last().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
        }

        [Test]
        public void BusinessRejectionShowsItsTipAndDoesNotEraseApplication()
        {
            LoadRequest(101); _client.RejectFriend(101);
            uint tip = (uint)friend_error.KFriendAlreadyFriends;
            _net.Reply(1, new RejectFriendResponse { ErrorMessage = new TipInfoMessage { Id = tip } });
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(101));
            Assert.That(_client.Status, Is.EqualTo(UiText.GetTip(tip)), "给玩家看提示文字，不是错误码");
            Assert.That(_client.IsFresh(FriendLists.Requests), Is.False);
        }

        [Test]
        public void RepeatedPendingAddWithSameServerIdIsSuccessful()
        {
            Assert.That(_client.AddFriend(20), Is.True);
            _net.Reply(0, new AddFriendResponse { RequestId = 101 });
            Assert.That(_client.LastSubmittedRequestId, Is.EqualTo(101));
            Assert.That(_client.AddFriend(20), Is.True);
            _net.Reply(1, new AddFriendResponse { RequestId = 101 });
            Assert.That(_client.LastSubmittedRequestId, Is.EqualTo(101));
            Assert.That(_client.Status, Does.Contain("已提交"));
            Assert.That(_client.Pending, Is.Empty);
        }

        [Test]
        public void MissingAddResponseIdDoesNotClaimSubmissionSuccess()
        {
            _client.AddFriend(20); _net.Reply(0, new AddFriendResponse());
            Assert.That(_client.LastSubmittedRequestId, Is.Zero);
            Assert.That(_client.Status, Does.Contain("未返回申请编号"));
        }

        // ── 名单 ─────────────────────────────────────────────────────────────

        [Test]
        public void FriendListIsClonedOnlineFirstWithoutSelfZeroOrDuplicates()
        {
            var response = Friends(21, 22, 23, 10, 0, 21);
            response.Friends[0].LastActiveMs = 500;
            response.Friends[1].LastActiveMs = 900;
            response.Friends[2].LastActiveMs = 100;
            response.Friends[2].IsOnline = true;
            response.Friends[2].Name = "青萝";
            Assert.That(_client.IsLoaded(FriendLists.Friends), Is.False);
            _client.Refresh(FriendLists.Friends);
            Assert.That(_net.Calls.Single().Id, Is.EqualTo(ClientPlayerFriendRpc.GetFriendListMessageId));
            _net.Reply(0, response); response.Friends[2].Name = "改过的名字";
            Assert.That(_client.Friends.Select(friend => friend.FriendPlayerId), Is.EqualTo(new ulong[] { 23, 22, 21 }));
            Assert.That(_client.Friends[0].Name, Is.EqualTo("青萝"));
            Assert.That(_client.IsLoaded(FriendLists.Friends) && _client.IsFresh(FriendLists.Friends), Is.True);
        }

        [Test]
        public void SeveralListsAreReadOneAtATimeAndOneFailureDoesNotStopTheRest()
        {
            _client.Refresh(FriendLists.Friends | FriendLists.Requests | FriendLists.Blocks);
            Assert.That(_net.Calls.Single().Id, Is.EqualTo(ClientPlayerFriendRpc.GetFriendListMessageId));
            _net.Fail(0);
            Assert.That(_net.Calls.Last().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
            _net.Reply(1, new GetPendingRequestsResponse());
            Assert.That(_net.Calls.Last().Id, Is.EqualTo(ClientPlayerFriendRpc.ListBlocksMessageId));
            _net.Reply(2, Blocks(30));
            Assert.That(_net.Calls.Count, Is.EqualTo(3), "失败的那份不自动重试");
            Assert.That(_client.Busy, Is.False);
            Assert.That(_client.Blocks.Single().BlockedPlayerId, Is.EqualTo(30));
            Assert.That(_client.IsLoaded(FriendLists.Friends), Is.False);
            Assert.That(_client.IsLoaded(FriendLists.Requests | FriendLists.Blocks), Is.True);
        }

        [Test]
        public void FailedReadKeepsTheOldListAndSaysWhichListWasNotRead()
        {
            LoadFriends(20);
            _client.Refresh(FriendLists.Friends); _net.Fail(1);
            Assert.That(_client.Friends.Single().FriendPlayerId, Is.EqualTo(20));
            Assert.That(_client.IsLoaded(FriendLists.Friends), Is.True);
            Assert.That(_client.IsFresh(FriendLists.Friends), Is.False);
            Assert.That(_client.Status, Is.EqualTo(UiText.Format(UiTextIds.GAME_TEAM_0144, FriendClient.ListName(FriendLists.Friends))));
        }

        // ── 写操作之后重拉哪些名单 ───────────────────────────────────────────

        private static IEnumerable<TestCaseData> Writes()
        {
            TestCaseData Case(string name, Func<FriendClient, bool> write, uint id, IMessage response, FriendLists affected) =>
                new TestCaseData(write, id, response, affected).SetName(name + "ReloadsExactlyTheListsTheServerMayHaveChanged");
            yield return Case("Add", client => client.AddFriend(40), ClientPlayerFriendRpc.AddFriendMessageId,
                new AddFriendResponse { RequestId = 1 }, FriendLists.None);
            yield return Case("Accept", client => client.AcceptFriend(101), ClientPlayerFriendRpc.AcceptFriendMessageId,
                new AcceptFriendResponse(), FriendLists.Friends | FriendLists.Requests);
            yield return Case("Reject", client => client.RejectFriend(101), ClientPlayerFriendRpc.RejectFriendMessageId,
                new RejectFriendResponse(), FriendLists.Requests);
            yield return Case("Remove", client => client.RemoveFriend(20), ClientPlayerFriendRpc.RemoveFriendMessageId,
                new RemoveFriendResponse(), FriendLists.Friends);
            yield return Case("Block", client => client.Block(20), ClientPlayerFriendRpc.BlockMessageId,
                new BlockResponse(), FriendLists.Friends | FriendLists.Requests | FriendLists.Blocks);
            yield return Case("Unblock", client => client.Unblock(30), ClientPlayerFriendRpc.UnblockMessageId,
                new UnblockResponse(), FriendLists.Blocks);
        }

        [TestCaseSource(nameof(Writes))]
        public void WriteReloadsExactlyTheListsTheServerMayHaveChanged(
            Func<FriendClient, bool> write, uint messageId, IMessage response, FriendLists affected)
        {
            var all = new[] { FriendLists.Friends, FriendLists.Requests, FriendLists.Blocks };
            _client.Refresh(FriendLists.Friends | FriendLists.Requests | FriendLists.Blocks);
            _net.Reply(0, Friends(20)); _net.Reply(1, Pending(101)); _net.Reply(2, Blocks(30));

            Assert.That(write(_client), Is.True);
            Assert.That(_net.Calls[3].Id, Is.EqualTo(messageId));
            foreach (var list in all)
                Assert.That(_client.IsFresh(list), Is.EqualTo((affected & list) == 0), list + " 在请求途中能不能操作");
            _net.Reply(3, response);
            Assert.That(_client.Friends.Count + _client.Pending.Count + _client.Blocks.Count, Is.EqualTo(3), "不在本地增删");

            var reloaded = FriendLists.None;
            for (int call = 4; call < _net.Calls.Count; ++call) reloaded |= ReplyEmpty(call);
            Assert.That(reloaded, Is.EqualTo(affected));
            Assert.That(_client.Busy, Is.False);
            Assert.That(all.All(_client.IsFresh), Is.True);
        }

        [Test]
        public void WriteDoesNotLoadListsNobodyHasOpened()
        {
            LoadRequest(101); _client.Block(20); _net.Reply(1, new BlockResponse());
            Assert.That(_net.Calls.Count, Is.EqualTo(3));
            Assert.That(ReplyEmpty(2), Is.EqualTo(FriendLists.Requests));
            Assert.That(_net.Calls.Count, Is.EqualTo(3));
        }

        [Test]
        public void ZeroOrOwnIdNeverReachesTheServer()
        {
            foreach (ulong id in new ulong[] { 0, 10 })
                Assert.That(_client.AddFriend(id) || _client.RemoveFriend(id) || _client.Block(id) || _client.Unblock(id), Is.False);
            Assert.That(_net.Calls, Is.Empty);
        }

        [Test]
        public void RefusalBeforeExecutionShowsTheReasonAndKeepsTheListUsable()
        {
            uint tooFast = (uint)common_error.KRateLimitExceeded;
            LoadFriends(20);
            _client.RemoveFriend(20); _net.Fail(1, "server tip=" + tooFast);
            Assert.That(_client.Status, Is.EqualTo(UiText.GetTip(tooFast)));
            Assert.That(_client.IsFresh(FriendLists.Friends), Is.True);

            Assert.That(_client.RemoveFriend(20), Is.True);
            _net.Reply(2, new RemoveFriendResponse { ErrorMessage = new TipInfoMessage { Id = tooFast } });
            Assert.That(_client.IsFresh(FriendLists.Friends), Is.True, "响应体里的限频同样没有执行");

            Assert.That(_client.RemoveFriend(20), Is.True);
            _net.Fail(3, RpcGuard.CircuitOpenError);
            Assert.That(_client.Status, Is.EqualTo(UiText.GetTip((uint)common_error.KServiceUnavailable)));
            Assert.That(_client.IsFresh(FriendLists.Friends), Is.True, "熔断时请求根本没有发出");
            Assert.That(_net.Calls.Count, Is.EqualTo(4), "不自动重发");
        }

        [Test]
        public void UpstreamTimeoutTipIsAnUnknownResultNotARefusal()
        {
            LoadFriends(20); _client.RemoveFriend(20);
            _net.Fail(1, "server tip=" + (uint)common_error.KServiceUnavailable);
            Assert.That(_client.Status, Does.Contain("尚未确认"));
            Assert.That(_client.IsFresh(FriendLists.Friends), Is.False);
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
        }

        // ── 推荐 ─────────────────────────────────────────────────────────────

        [Test]
        public void AnotherBatchSkipsEveryoneSeenAndStartsOverWhenNobodyIsLeft()
        {
            _client.Refresh(FriendLists.Recommendations);
            Assert.That(((RecommendFriendsRequest)_net.Calls[0].Request).Limit, Is.EqualTo(FriendClient.RecommendBatch));
            Assert.That(Excluded(0), Is.Empty);
            _net.Reply(0, Candidates(30, 31));
            _client.Refresh(FriendLists.Recommendations);
            Assert.That(Excluded(1), Is.EqualTo(new ulong[] { 30, 31 }));
            _net.Reply(1, Candidates(32));
            _client.Refresh(FriendLists.Recommendations);
            Assert.That(Excluded(2), Is.EqualTo(new ulong[] { 30, 31, 32 }));
            _net.Reply(2, Candidates());
            Assert.That(_client.Recommendations.Single().CandidatePlayerId, Is.EqualTo(32), "没有新的人时先留着眼前这批");
            Assert.That(Excluded(3), Is.Empty, "从头再来");
            _net.Reply(3, Candidates());
            Assert.That(_client.Recommendations, Is.Empty, "不带排除也没有人，才是真的没有");
            Assert.That(_net.Calls.Count, Is.EqualTo(4), "不会一直循环");
        }

        [Test]
        public void ExclusionsKeepTheLatestAndStayWithinTheServerLimit()
        {
            for (int batch = 0; batch < 9; ++batch)
            {
                _client.Refresh(FriendLists.Recommendations);
                Assert.That(Excluded(batch).Length, Is.LessThanOrEqualTo(FriendClient.MaxExcluded));
                _net.Reply(batch, Candidates(Ids(100 + batch * FriendClient.RecommendBatch, FriendClient.RecommendBatch)));
            }
            // 前 8 批看过 100..179，只带最近 60 个。
            Assert.That(Excluded(8), Is.EqualTo(Ids(180 - FriendClient.MaxExcluded, FriendClient.MaxExcluded)));
        }

        // ── 推送 ─────────────────────────────────────────────────────────────

        [Test]
        public void PushIsOnlyARefreshHintAndCannotChangeApplicationLocally()
        {
            LoadRequest(101); _client.AcceptFriend(101); _net.Notify(); _net.Notify();
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(101));
            _net.Reply(1, new AcceptFriendResponse());
            Assert.That(_net.Calls.Count, Is.EqualTo(3));
            _net.Reply(2, Pending(202));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void NewRequestPushCountsAtOnceAndClearsOnlyWhenHandled()
        {
            Assert.That(_client.RequestNotice, Is.Zero);
            _net.Notify(FriendEventReason.RequestReceived);
            Assert.That(_client.RequestNotice, Is.EqualTo(1), "名单还没拉回来就要提示");
            Assert.That(_net.Calls.Single().Id, Is.EqualTo(ClientPlayerFriendRpc.GetPendingRequestsMessageId));
            _net.Fail(0);
            Assert.That(_client.RequestNotice, Is.EqualTo(1), "没拉到不能当成没有");
            _client.Refresh(FriendLists.Requests); _net.Reply(1, Pending(101));
            Assert.That(_client.RequestNotice, Is.EqualTo(1), "看过不等于处理过");
            _client.RejectFriend(101); _net.Reply(2, new RejectFriendResponse()); _net.Reply(3, new GetPendingRequestsResponse());
            Assert.That(_client.RequestNotice, Is.Zero);
        }

        [Test]
        public void AcceptedPushReloadsOnlyListsThatWereShown()
        {
            _net.Notify(FriendEventReason.RequestAccepted);
            Assert.That(_net.Calls, Is.Empty);
            LoadFriends(20); _net.Notify(FriendEventReason.RequestAccepted);
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
            Assert.That(ReplyEmpty(1), Is.EqualTo(FriendLists.Friends));
            Assert.That(_client.RequestNotice, Is.Zero);
        }

        // ── 会话 ─────────────────────────────────────────────────────────────

        [Test]
        public void OldDecisionReplyCannotClearNewSessionApplicationFromTheSameSender()
        {
            LoadRequest(101); _client.AcceptFriend(101);
            _client.Reset(); _client.Refresh(FriendLists.Requests); _net.Reply(2, Pending(202));
            _net.Reply(1, new AcceptFriendResponse());
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
            Assert.That(_client.IsFresh(FriendLists.Requests), Is.True);
            Assert.That(_net.Calls.Count, Is.EqualTo(3));
        }

        [Test]
        public void OldReadCannotOverwriteNewSessionList()
        {
            _client.Refresh(FriendLists.Requests); _client.Reset(); _client.Refresh(FriendLists.Requests);
            _net.Reply(1, Pending(202)); _net.Reply(0, Pending(101));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void ConnectionChangeBeforeObservationRejectsOldCallback()
        {
            _client.Refresh(FriendLists.Requests); _net.Identity = new object();
            _net.Reply(0, Pending(101));
            Assert.That(_client.Pending, Is.Empty);
            Assert.That(_client.Busy, Is.False, "旧请求作废后不能一直占着");
            _client.ObserveConnection(); _client.Refresh(FriendLists.Requests); _net.Reply(1, Pending(202));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void PlayerChangeRejectsOldCallbackAndReloadsForNewRecipient()
        {
            _client.Refresh(FriendLists.Requests); _net.PlayerId = 11;
            _net.Reply(0, Pending(101)); _client.ObserveConnection(); _client.Refresh(FriendLists.Requests);
            var response = Pending(202); response.Requests[0].ToPlayerId = 11; _net.Reply(1, response);
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void ReplyWhileOutOfGameIsDroppedWithoutLeavingTheClientBusy()
        {
            _client.Refresh(FriendLists.Requests);
            _ready = false; _net.Reply(0, Pending(101));
            Assert.That(_client.Pending, Is.Empty);
            Assert.That(_client.Busy, Is.False);
            _ready = true; _client.Refresh(FriendLists.Requests); _net.Reply(1, Pending(202));
            Assert.That(_client.Pending.Single().RequestId, Is.EqualTo(202));
        }

        [Test]
        public void DisconnectClearsEveryListAndDisposedClientIgnoresLateResults()
        {
            _client.Refresh(FriendLists.Friends | FriendLists.Requests | FriendLists.Blocks | FriendLists.Recommendations);
            _net.Reply(0, Friends(20)); _net.Reply(1, Pending(101)); _net.Reply(2, Blocks(30)); _net.Reply(3, Candidates(40));
            _client.RejectFriend(101); _net.Disconnect();
            Assert.That(_client.Friends.Count + _client.Pending.Count + _client.Blocks.Count + _client.Recommendations.Count, Is.Zero);
            Assert.That(_client.IsLoaded(FriendLists.Requests) || _client.IsFresh(FriendLists.Requests), Is.False);
            Assert.That(_client.RequestNotice, Is.Zero);
            _client.Dispose(); _net.Reply(4, new RejectFriendResponse());
            Assert.That(_client.Pending, Is.Empty);
            Assert.That(_net.Calls.Count, Is.EqualTo(5));
        }

        [Test]
        public void ProtocolFieldNumbersMatchFrozenContract()
        {
            Assert.That(FriendRequest.RequestIdFieldNumber, Is.EqualTo(5));
            Assert.That(AddFriendResponse.RequestIdFieldNumber, Is.EqualTo(2));
            Assert.That(AcceptFriendRequest.RequestIdFieldNumber, Is.EqualTo(3));
            Assert.That(RejectFriendRequest.RequestIdFieldNumber, Is.EqualTo(3));
        }

        private void LoadRequest(ulong id) { _client.Refresh(FriendLists.Requests); _net.Reply(0, Pending(id)); }
        private void LoadFriends(ulong id)
        { _client.Refresh(FriendLists.Friends); _net.Reply(_net.Calls.Count - 1, Friends(id)); }
        private ulong[] Excluded(int call) => ((RecommendFriendsRequest)_net.Calls[call].Request).ExcludePlayerIds.ToArray();
        private static ulong[] Ids(int first, int count) => Enumerable.Range(first, count).Select(id => (ulong)id).ToArray();

        /// <summary>给一次名单读取回空名单，返回它读的是哪一份。</summary>
        private FriendLists ReplyEmpty(int call)
        {
            uint id = _net.Calls[call].Id;
            if (id == ClientPlayerFriendRpc.GetFriendListMessageId) { _net.Reply(call, Friends()); return FriendLists.Friends; }
            if (id == ClientPlayerFriendRpc.GetPendingRequestsMessageId)
            { _net.Reply(call, new GetPendingRequestsResponse()); return FriendLists.Requests; }
            Assert.That(id, Is.EqualTo(ClientPlayerFriendRpc.ListBlocksMessageId));
            _net.Reply(call, Blocks()); return FriendLists.Blocks;
        }

        internal static GetPendingRequestsResponse Pending(ulong id)
        {
            var response = new GetPendingRequestsResponse();
            response.Requests.Add(new FriendRequest { RequestId = id, FromPlayerId = 20, ToPlayerId = 10 });
            return response;
        }
        internal static GetFriendListResponse Friends(params ulong[] ids)
        {
            var response = new GetFriendListResponse();
            response.Friends.AddRange(ids.Select(id => new FriendEntry { FriendPlayerId = id }));
            return response;
        }
        internal static ListBlocksResponse Blocks(params ulong[] ids)
        {
            var response = new ListBlocksResponse();
            response.Blocks.AddRange(ids.Select(id => new BlockEntry { BlockedPlayerId = id }));
            return response;
        }
        internal static RecommendFriendsResponse Candidates(params ulong[] ids)
        {
            var response = new RecommendFriendsResponse();
            response.Candidates.AddRange(ids.Select(id => new RecommendEntry { CandidatePlayerId = id }));
            return response;
        }
    }

    public sealed class FriendWindowTests
    {
        private GameObject _parent;
        private FriendTransport _net;
        private FriendClient _client;
        private FriendWindow _window;
        [SetUp]
        public void SetUp()
        {
            _parent = new GameObject("FriendWindowTest", typeof(RectTransform));
            _net = new FriendTransport(); _client = new FriendClient(_net, () => _net.Identity);
            _window = new FriendWindow(_parent.transform); _window.Bind(_client);
        }
        [TearDown]
        public void TearDown() { _window.Dispose(); _client.Dispose(); UnityEngine.Object.DestroyImmediate(_parent); }

        [Test]
        public void ActualWindowButtonSendsTheDisplayedApplicationId()
        {
            _window.Show(FriendLists.Requests); _net.Reply(0, FriendClientTests.Pending(101));
            Button("AcceptFriend_101").onClick.Invoke();
            Assert.That(((AcceptFriendRequest)_net.Calls[1].Request).RequestId, Is.EqualTo(101));
        }

        [Test]
        public void SocialEntryShowsTheRequestCountAndOpensTheWindow()
        {
            using var social = new SocialWindow(_parent.transform, new SocialState());
            social.FriendsRequested += () => _window.Show(FriendLists.Friends);
            social.Show();
            var entry = social.Root.GetComponentsInChildren<Button>(false).Single(button => button.name == "SocialFriends");
            Assert.That(entry.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("好友"));
            social.ShowFriendRequestCount(3);
            Assert.That(entry.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("好友 · 3"), "页头不重画也要更新");
            entry.onClick.Invoke();
            Assert.That(_window.IsVisible, Is.True);
            Assert.That(_net.Calls.Single().Id, Is.EqualTo(ClientPlayerFriendRpc.GetFriendListMessageId));
        }

        [Test]
        public void ManualAddButtonSendsTheEnteredPlayerId()
        {
            ShowFriends();
            var input = _window.Root.GetComponentsInChildren<TMP_InputField>(true).Single();
            input.text = "";
            Button("FriendAdd").onClick.Invoke();
            Assert.That(_net.Calls.Count, Is.EqualTo(2), "没填编号不发请求");
            input.text = "20";
            Button("FriendAdd").onClick.Invoke();
            Assert.That(((AddFriendRequest)_net.Calls[2].Request).TargetPlayerId, Is.EqualTo(20));
            _net.Reply(2, new AddFriendResponse { RequestId = 101 });
            Assert.That(Shows("已提交"), Is.True);
        }

        [Test]
        public void LegacyApplicationIsVisibleButCannotBeAcceptedOrRejected()
        {
            _window.Show(FriendLists.Requests); _net.Reply(0, FriendClientTests.Pending(0));
            Assert.That(Button("AcceptFriend_0").interactable, Is.False);
            Assert.That(Button("RejectFriend_0").interactable, Is.False);
            Assert.That(Shows("缺少编号"), Is.True);
            Assert.That(_net.Calls.Count, Is.EqualTo(1));
        }

        [Test]
        public void OpeningOnFriendsAlsoCountsPendingRequestsOnTheirTab()
        {
            var friends = FriendClientTests.Friends(20, 21);
            friends.Friends[0].IsOnline = true; friends.Friends[0].Name = "青萝"; friends.Friends[0].Level = 45;
            friends.Friends[0].ZoneId = 3; friends.Friends[0].ClassId = 1; friends.Friends[0].Gender = 2;
            _window.Show(FriendLists.Friends);
            _net.Reply(0, friends); _net.Reply(1, FriendClientTests.Pending(101));
            Assert.That(Label("FriendName_20"), Is.EqualTo("青萝"));
            Assert.That(Label("FriendDetails_20"), Does.Contain("在线").And.Contain("45").And.Contain("3").And.Contain("20"));
            Assert.That(Label("FriendName_21"), Does.Contain("21"), "没有资料时只报编号，不编名字");
            Assert.That(Label("FriendDetails_21"), Does.Contain("离线"));
            Assert.That(Button("FriendTab_Requests").GetComponentInChildren<TMP_Text>().text, Is.EqualTo("好友申请 · 1"));
        }

        [Test]
        public void FailedFirstReadIsNotShownAsAnEmptyList()
        {
            _window.Show(FriendLists.Friends);
            _net.Fail(0); _net.Reply(1, new GetPendingRequestsResponse());
            Assert.That(Label("FriendEmpty"), Is.EqualTo(UiText.Format(UiTextIds.GAME_TEAM_0144, "好友")));
            Button("FriendRefresh").onClick.Invoke(); _net.Reply(2, FriendClientTests.Friends());
            Assert.That(Label("FriendEmpty"), Is.EqualTo(UiText.Get(UiTextIds.GAME_TEAM_0160)));
        }

        [TestCase("RemoveFriend_20", "ConfirmRemove_20")] [TestCase("BlockPlayer_20", "ConfirmBlock_20")]
        public void IrreversibleActionsAskFirstAndADoubleTapOnlyCancels(string action, string confirm)
        {
            ShowFriends(20);
            float tapped = X(action);
            Button(action).onClick.Invoke();
            Assert.That(_net.Calls.Count, Is.EqualTo(2), "第一下只是询问");
            Assert.That(X("FriendConfirmCancel"), Is.EqualTo(tapped), "连点两下的第二下落在取消上");
            Assert.That(X(confirm), Is.Not.EqualTo(tapped));
            Button("FriendConfirmCancel").onClick.Invoke();
            Assert.That(_net.Calls.Count, Is.EqualTo(2));
            Button(action).onClick.Invoke(); Button(confirm).onClick.Invoke();
            Assert.That(_net.Calls.Count, Is.EqualTo(3));
            Assert.That(_net.Calls[2].Request is RemoveFriendRequest { TargetPlayerId: 20 } or BlockRequest { TargetPlayerId: 20 }, Is.True);
        }

        [Test]
        public void LeavingTheTabForgetsAnUnansweredConfirmation()
        {
            ShowFriends(20);
            Button("RemoveFriend_20").onClick.Invoke();
            Button("FriendTab_Blocks").onClick.Invoke(); _net.Reply(2, FriendClientTests.Blocks());
            Button("FriendTab_Friends").onClick.Invoke(); _net.Reply(3, FriendClientTests.Friends(20));
            Assert.That(Button("RemoveFriend_20").interactable, Is.True);
        }

        [Test]
        public void AskingForConfirmationMovesFocusToCancel()
        {
            using var events = new RegisteredEventSystem();
            ShowFriends(20);
            EventSystem.current.SetSelectedGameObject(Button("RemoveFriend_20").gameObject);
            Button("RemoveFriend_20").onClick.Invoke();
            Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("FriendConfirmCancel"));
        }

        [Test]
        public void BlockedPlayerCanBeReleasedFromItsTab()
        {
            ShowFriends();
            Button("FriendTab_Blocks").onClick.Invoke(); _net.Reply(2, FriendClientTests.Blocks(30));
            Button("UnblockPlayer_30").onClick.Invoke();
            Assert.That(((UnblockRequest)_net.Calls[3].Request).TargetPlayerId, Is.EqualTo(30));
        }

        [Test]
        public void SomeoneAskingToBeFriendsCanBeBlockedDirectly()
        {
            _window.Show(FriendLists.Requests); _net.Reply(0, FriendClientTests.Pending(101));
            Button("BlockPlayer_20").onClick.Invoke(); Button("ConfirmBlock_20").onClick.Invoke();
            Assert.That(((BlockRequest)_net.Calls[1].Request).TargetPlayerId, Is.EqualTo(20), "按玩家编号，不是申请编号");
        }

        [Test]
        public void RecommendationsStayWhenSwitchingTabsAndChangeOnRefresh()
        {
            ShowFriends();
            Button("FriendTab_Recommendations").onClick.Invoke(); _net.Reply(2, FriendClientTests.Candidates(30));
            Button("FriendTab_Friends").onClick.Invoke(); _net.Reply(3, FriendClientTests.Friends());
            Button("FriendTab_Recommendations").onClick.Invoke();
            Assert.That(_net.Calls.Count, Is.EqualTo(4), "切回来还是那一批");
            Button("AddFriend_30").onClick.Invoke();
            Assert.That(((AddFriendRequest)_net.Calls[4].Request).TargetPlayerId, Is.EqualTo(30));
            _net.Reply(4, new AddFriendResponse { RequestId = 7 });
            Button("FriendRefresh").onClick.Invoke();
            Assert.That(((RecommendFriendsRequest)_net.Calls[5].Request).ExcludePlayerIds, Is.EqualTo(new ulong[] { 30 }));
        }

        [Test]
        public void LongListIsPagedAndPageIsClampedWhenTheListShrinks()
        {
            ShowFriends(20, 21, 22, 23, 24, 25, 26);
            Assert.That(RemoveButtons(), Is.EqualTo(FriendWindow.PageSize));
            Assert.That(Button("FriendPrevious").interactable, Is.False);
            Button("FriendNext").onClick.Invoke();
            Assert.That(RemoveButtons(), Is.EqualTo(2));
            Assert.That(Button("FriendNext").interactable, Is.False);
            Button("FriendRefresh").onClick.Invoke(); _net.Reply(2, FriendClientTests.Friends(20));
            Assert.That(RemoveButtons(), Is.EqualTo(1));
            Assert.That(Button("FriendPrevious").interactable, Is.False);
        }

        [Test]
        public void RowsLockWhileTheResultIsUnknownUntilReloaded()
        {
            ShowFriends(20);
            Button("RemoveFriend_20").onClick.Invoke(); Button("ConfirmRemove_20").onClick.Invoke();
            Assert.That(Button("RemoveFriend_20").interactable, Is.False, "请求途中");
            _net.Fail(2);
            Assert.That(Button("RemoveFriend_20").interactable, Is.False, "结果未知");
            Button("FriendRefresh").onClick.Invoke(); _net.Reply(3, FriendClientTests.Friends(20));
            Assert.That(Button("RemoveFriend_20").interactable, Is.True);
        }

        private void ShowFriends(params ulong[] ids)
        {
            _window.Show(FriendLists.Friends);
            _net.Reply(0, FriendClientTests.Friends(ids)); _net.Reply(1, new GetPendingRequestsResponse());
        }
        private Button Button(string name) => _window.Root.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
        private float X(string button) => ((RectTransform)Button(button).transform).anchoredPosition.x;
        private int RemoveButtons() => _window.Root.GetComponentsInChildren<Button>(true).Count(button => button.name.StartsWith("RemoveFriend_"));
        private string Label(string name) => _window.Root.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == name).text;
        private bool Shows(string part) => _window.Root.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains(part));
    }

    public sealed class FriendNoticeTests
    {
        [Test]
        public void PendingRequestCountShowsOnTheEntryTheFriendButtonAndTheHudDot()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(SocialUiRoot);
            var existing = WorldHudNavigation.Instance;
            var host = new GameObject("FriendNoticeTests");
            var root = host.AddComponent<SocialUiRoot>();
            var net = new FriendTransport(); var friends = new FriendClient(net, () => net.Identity);
            void Invoke(string name, params object[] arguments) => type.GetMethod(name, hidden).Invoke(root, arguments);
            string Entry() => ((TMP_Text)type.GetField("_entryText", hidden).GetValue(root)).text;
            string FriendButton() => host.GetComponentsInChildren<Button>(true).Single(button => button.name == "SocialFriends")
                .GetComponentInChildren<TMP_Text>().text;
            bool HudDot()
            {
                WorldHudNavigation.Instance.RefreshPresentation();
                return WorldHudNavigation.Instance.GetComponentsInChildren<Image>(true)
                    .Single(image => image.name == "PendingMailOrTeamNotice").gameObject.activeSelf;
            }
            try
            {
                Invoke("Awake");
                ((RectTransform)type.GetField("_hud", hidden).GetValue(root)).gameObject.SetActive(true);
                type.GetProperty("Friends").SetValue(root, friends);
                root.Window.Show(SocialPage.World);
                Assert.That(HudDot(), Is.False);

                friends.Refresh(FriendLists.Requests); net.Reply(0, FriendClientTests.Pending(101));
                Invoke("ShowRequestCount");
                Assert.That(Entry(), Does.EndWith(" · 1"));
                Assert.That(FriendButton(), Is.EqualTo("好友 · 1"));
                Assert.That(HudDot(), Is.True);

                Invoke("HandleLanguageChanged", "zh_cn");
                Assert.That(Entry(), Does.EndWith(" · 1"), "换语种重写文字时不能把数字丢掉");

                friends.Refresh(FriendLists.Requests); net.Reply(1, new GetPendingRequestsResponse());
                Invoke("ShowRequestCount");
                Assert.That(Entry(), Does.Not.Contain("·"));
                Assert.That(FriendButton(), Is.EqualTo("好友"));
                Assert.That(HudDot(), Is.False);
            }
            finally
            {
                Invoke("OnDestroy"); // 连同好友客户端一起释放
                UnityEngine.Object.DestroyImmediate(host);
                var current = WorldHudNavigation.Instance;
                if (current != null && current != existing) UnityEngine.Object.DestroyImmediate(current.gameObject);
            }
        }
    }

    public sealed class GiftFriendPickerTests
    {
        private const ulong NowSec = 100UL * 86400UL;
        private GameObject _card;
        private TMP_InputField _target;
        private FriendTransport _net;
        private FriendClient _client;
        private GiftFriendPicker _picker;
        [SetUp]
        public void SetUp()
        {
            _card = new GameObject("GiftFriendPickerTest", typeof(RectTransform));
            _target = QdaoUguiFactory.CreateInputField("Target", _card.transform, 0, 0, 624, 54, "", 24);
            _net = new FriendTransport(); _client = new FriendClient(_net, () => _net.Identity);
            _picker = new GiftFriendPicker(_card.transform, 0, 0, _target, () => NowSec);
        }
        [TearDown]
        public void TearDown() { _picker.Close(); _client.Dispose(); UnityEngine.Object.DestroyImmediate(_card); }

        [Test]
        public void OldestFriendsComeFirstWithTheirDays()
        {
            Open(Known(21, 3), Known(22, 12), Known(23, 0));
            Assert.That(Shown(), Is.EqualTo(new[] { "GiftFriend_22", "GiftFriend_21", "GiftFriend_23" }));
            Assert.That(Label("GiftFriend_22"), Is.EqualTo("道友 22（12天）"));
            Assert.That(Label("GiftFriend_23"), Is.EqualTo("道友 23（0天）"));
        }

        [Test]
        public void TappingOrTypingAFriendMarksWhoWillReceiveTheGift()
        {
            Open(Known(21, 30), Known(22, 12));
            Button("GiftFriend_21").onClick.Invoke();
            Assert.That(_target.text, Is.EqualTo("21"));
            Assert.That(Button("GiftFriend_21").image.sprite, Is.Not.EqualTo(Button("GiftFriend_22").image.sprite));
            var chosen = Button("GiftFriend_21").image.sprite;
            _target.text = "22";
            Assert.That(Button("GiftFriend_22").image.sprite, Is.EqualTo(chosen), "手填也要点亮对应的人");
            Assert.That(Button("GiftFriend_21").image.sprite, Is.Not.EqualTo(chosen));
        }

        [Test]
        public void LongListIsPaged()
        {
            Open(Enumerable.Range(0, GiftFriendPicker.PageSize + 2).Select(index => Known(20 + (ulong)index, 50 - index)).ToArray());
            Assert.That(Shown().Length, Is.EqualTo(GiftFriendPicker.PageSize));
            Button("GiftFriendNext").onClick.Invoke();
            Assert.That(Shown(), Is.EqualTo(new[] { "GiftFriend_26", "GiftFriend_27" }));
            Assert.That(Button("GiftFriendNext").interactable, Is.False);
        }

        [Test]
        public void FailedReadCanBeRetriedAndIsNotShownAsNoFriends()
        {
            _picker.Open(_client); _net.Fail(0);
            Assert.That(Label("GiftFriendEmpty"), Is.EqualTo(UiText.Format(UiTextIds.GAME_TEAM_0144, "好友")));
            Button("GiftFriendRefresh").onClick.Invoke(); _net.Reply(1, FriendClientTests.Friends());
            Assert.That(Label("GiftFriendEmpty"), Is.EqualTo(UiText.Get(UiTextIds.GAME_TEAM_0160)));
        }

        [Test]
        public void ClosedPickerNoLongerFollowsTheFriendClient()
        {
            Open(Known(21, 30)); _picker.Close();
            _client.Refresh(FriendLists.Friends); _net.Reply(1, FriendClientTests.Friends());
            Assert.That(Shown(), Is.EqualTo(new[] { "GiftFriend_21" }));
            _picker.Open(null);
            Assert.That(Button("GiftFriendRefresh").interactable, Is.False, "好友功能还没就绪时照样能手填");
        }

        private void Open(params FriendEntry[] friends)
        {
            var response = new GetFriendListResponse(); response.Friends.AddRange(friends);
            _picker.Open(_client); _net.Reply(0, response);
        }
        private static FriendEntry Known(ulong id, int days) =>
            new FriendEntry { FriendPlayerId = id, SinceMs = (long)(NowSec - (ulong)days * 86400UL) * 1000L };
        private Button Button(string name) => _card.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
        private string Label(string name) =>
            _card.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == name).GetComponentInChildren<TMP_Text>().text;
        private string[] Shown() => _card.GetComponentsInChildren<Button>(true).Select(button => button.name)
            .Where(name => name.StartsWith("GiftFriend_")).ToArray();
    }

    internal sealed class FriendTransport : IBattleTransport
    {
        internal sealed class CallRecord
        { public uint Id; public IMessage Request; public Action<IMessage> Success; public Action<string> Error; }
        public readonly List<CallRecord> Calls = new();
        private Action<MessageContent> _notify;
        public object Identity = new object();
        public ulong PlayerId { get; set; } = 10;
        public bool IsReady { get; set; } = true;
        public event Action Disconnected;
        public void Disconnect() { IsReady = false; Disconnected?.Invoke(); }
        public void Reply(int index, IMessage response) => Calls[index].Success(response);
        public void Fail(int index, string error = "rpc timeout") => Calls[index].Error(error);
        public void Notify(FriendEventReason reason = FriendEventReason.Unspecified) =>
            _notify?.Invoke(new MessageContent { SerializedMessage = new FriendEventS2C { Reason = reason }.ToByteString() });
        public void RegisterNotify(uint id, Action<MessageContent> handler) => _notify = handler;
        public void SendOneWay(uint id, IMessage request) => throw new InvalidOperationException("好友写入必须有回包。");
        public void Call<T>(uint id, IMessage request, MessageParser<T> parser, Action<T> success, Action<string> error) where T : IMessage<T>
        { Calls.Add(new CallRecord { Id = id, Request = request, Success = response => success((T)response), Error = error }); }
    }

    /// <summary>EventSystem 没有 ExecuteAlways，EditMode 里要显式走它的启用 / 停用，才会登记成当前实例。</summary>
    internal sealed class RegisteredEventSystem : IDisposable
    {
        private readonly EventSystem _previous = EventSystem.current;
        private readonly GameObject _host = new("TestEventSystem", typeof(EventSystem));
        public RegisteredEventSystem() { Invoke("OnEnable"); EventSystem.current = _host.GetComponent<EventSystem>(); }
        public void Dispose()
        {
            Invoke("OnDisable");
            if (_previous != null) EventSystem.current = _previous;
            UnityEngine.Object.DestroyImmediate(_host);
        }
        private void Invoke(string name) => typeof(EventSystem)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_host.GetComponent<EventSystem>(), null);
    }
}
