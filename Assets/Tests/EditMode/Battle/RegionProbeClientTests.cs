using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    public sealed class RegionProbeClientTests
    {
        private sealed class Connection : IFramedConnection
        {
            public bool Connected { get; private set; }
            public readonly List<IMessage> Sent = new();
            public readonly Queue<IMessage> Incoming = new();
            public event Action<IMessage> OnMessage;
            public event Action<string> OnError;
            public event Action OnDisconnected;
            public void Connect(string host, int port) { Connected = true; }
            public void Send(IMessage message) { Sent.Add(message); }
            public void Poll() { while (Incoming.Count > 0 && Connected) OnMessage?.Invoke(Incoming.Dequeue()); }
            public void Dispose() { Connected = false; }
        }
        private sealed class Recovery : IMatchJoinRecovery
        {
            public Match.JoinQueueRequest Request;
            public bool Cancel;
            public bool Broken;
            public Match.JoinQueueRequest Read(ulong playerId, out bool cancellationRequested)
            { cancellationRequested = Cancel; if(Broken)throw new InvalidOperationException("broken fixture");return Request?.PlayerId == playerId ? Request.Clone() : null; }
            public void Save(Match.JoinQueueRequest request, bool cancellationRequested) { Request = request.Clone(); Cancel = cancellationRequested; }
            public void Clear(ulong playerId) { if (Request?.PlayerId == playerId) Request = null; }
        }
        private static FakeBattleTransport.RecordedCall StartGlobal(FakeBattleTransport net, BattleClient battle)
        {
            var connection = new Connection();
            battle.RegionProbe = new RegionProbeClient(net, () => connection, work => work());
            battle.Tick(0);
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });
            battle.JoinQueue(Match.MatchMode._1V1, 1);
            var plan = new Match.GetNetworkProbePlanResponse { Required = true, PlanId = "plan" };
            plan.Targets.Add(new Match.NetworkProbeTarget { PhysicalRegion = 1, Host = "127.0.0.1", Port = 10000,
                Grant = new Match.SignedNetworkProbe { Payload = ByteString.CopyFromUtf8("grant"), Signature = ByteString.CopyFrom(new byte[32]) } });
            net.CallsOf(MessageIds.GetNetworkProbePlan).Last().Respond(plan);
            battle.Tick(0.01);
            for (uint i = 0; i < 3; i++) connection.Incoming.Enqueue(new Match.NetworkProbeChallenge { Nonce = ByteString.CopyFrom(new byte[32]), SampleIndex = i });
            connection.Incoming.Enqueue(new Match.NetworkProbeComplete { Receipt = new Match.SignedNetworkProbe { Payload = ByteString.CopyFromUtf8("receipt"), Signature = ByteString.CopyFrom(new byte[32]) } });
            battle.Tick(0.02);
            net.CallsOf(MessageIds.CommitNetworkProbe).Last().Respond(new Match.CommitNetworkProbeResponse { ExpiresAtMs = 100000 });
            return net.CallsOf(MessageIds.JoinQueue).Last();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QueueRecoveryWaitsForRoleBindingOnLoginAndReconnect(bool notifyDisconnect)
        {
            const ulong player = 1001;
            const string requestId = "ab8bf759-c39e-4dad-a131-4eadca24642c";
            var net = new FakeBattleTransport { PlayerId = 0 };
            bool enteredScene = false;
            var battle = new BattleClient(net)
            {
                QueueSessionReady = () => enteredScene,
                RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()),
            };

            battle.Tick(0);
            Assert.That(battle.ProbeQueueStatus(_ => Assert.Fail("未绑定角色时不能查询队列")), Is.False);
            Assert.That(net.Calls, Is.Empty);
            net.PlayerId = player; // EnterGame 仅受理，尚未确认入场。
            battle.Tick(0.5);
            Assert.That(net.Calls, Is.Empty);
            enteredScene = true;
            battle.Tick(1);
            var first = net.CallsOf(MessageIds.GetQueueStatus).Single();
            Assert.That(((Match.GetQueueStatusRequest)first.Request).PlayerId, Is.EqualTo(player));
            first.Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });

            enteredScene = false;
            net.PlayerId = 0;
            net.IsReady = false;
            if (notifyDisconnect) net.RaiseDisconnected();
            battle.Tick(2);
            battle.QueueRecovery = new Recovery
            {
                Request = new Match.JoinQueueRequest { PlayerId = player, RequestId = requestId },
            };
            net.IsReady = true;
            battle.Tick(3);
            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Has.Count.EqualTo(1));
            net.PlayerId = player;
            battle.Tick(3.5);
            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Has.Count.EqualTo(1));
            enteredScene = true;
            battle.Tick(4);
            var calls = net.CallsOf(MessageIds.GetQueueStatus);
            Assert.That(calls, Has.Count.EqualTo(2));
            var resumed = (Match.GetQueueStatusRequest)calls.Last().Request;
            Assert.That(resumed.PlayerId, Is.EqualTo(player));
            Assert.That(resumed.RequestId, Is.EqualTo(requestId));
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
        }

        [Test]
        public void SlowProbePlanDoesNotQueryAnUnsentSoloJoin()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net)
            {
                RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()),
            };
            battle.Tick(0);
            net.CallsOf(MessageIds.GetQueueStatus).Single().Respond(
                new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });
            net.Calls.Clear();

            battle.JoinQueue(Match.MatchMode.PveSolo, 1);
            var pendingPlan = net.CallsOf(MessageIds.GetNetworkProbePlan).Single();
            battle.Tick(3.1);
            battle.Tick(6.2);

            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Is.Empty,
                "地域探测尚未完成，服务端还没有收到入队请求，不能查询并用 NotQueued 撤掉本次匹配");
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
            Assert.That(net.CallsOf(MessageIds.JoinQueue), Is.Empty);

            pendingPlan.Respond(new Match.GetNetworkProbePlanResponse { Required = false });
            var join = (Match.JoinQueueRequest)net.CallsOf(MessageIds.JoinQueue).Single().Request;
            Assert.That(join.Mode, Is.EqualTo(Match.MatchMode.PveSolo));
            Assert.That(join.BattleConfigId, Is.EqualTo(1));
            battle.Tick(6.3);
            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Is.Empty,
                "首轮排队轮询应从真正提交入队请求后计时");
            battle.Tick(9.3);
            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Has.Count.EqualTo(1));
        }

        [Test]
        public void FirstReadyTickDoesNotQueryAnUnsentSoloJoin()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net)
            {
                RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()),
            };
            battle.JoinQueue(Match.MatchMode.PveSolo, 1);
            var pendingPlan = net.CallsOf(MessageIds.GetNetworkProbePlan).Single();

            battle.Tick(0);

            Assert.That(net.CallsOf(MessageIds.GetQueueStatus), Is.Empty,
                "首次就绪的补查同样不能抢在本次地域探测及入队请求之前");
            pendingPlan.Respond(new Match.GetNetworkProbePlanResponse { Required = false });
            Assert.That(net.CallsOf(MessageIds.JoinQueue), Has.Count.EqualTo(1));
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
        }

        [Test]
        public void EchoesChallengesAndSubmitsUnmodifiedSignedReceipt()
        {
            var net = new FakeBattleTransport(); var connection = new Connection();
            using var client = new RegionProbeClient(net, () => connection, work => work());
            string accepted = null;
            client.Prepare(plan => accepted = plan, Assert.Fail);
            var grant = new Match.SignedNetworkProbe { Payload = ByteString.CopyFromUtf8("grant"), Signature = ByteString.CopyFrom(new byte[32]) };
            var planResponse = new Match.GetNetworkProbePlanResponse { Required = true, PlanId = "plan" };
            planResponse.Targets.Add(new Match.NetworkProbeTarget { PhysicalRegion = 2, Host = "127.0.0.1", Port = 10000, Grant = grant });
            net.Calls.Single().Respond(planResponse); client.Tick(0);
            Assert.That(connection.Sent[0], Is.TypeOf<Match.NetworkProbeStart>());
            for (uint i = 0; i < 3; i++) connection.Incoming.Enqueue(new Match.NetworkProbeChallenge { Nonce = ByteString.CopyFrom(new byte[32]), SampleIndex = i });
            client.Tick(0.1);
            Assert.That(connection.Sent.OfType<Match.NetworkProbeEcho>().Select(e => e.SampleIndex), Is.EqualTo(new uint[] { 0, 1, 2 }));
            var receipt = new Match.SignedNetworkProbe { Payload = ByteString.CopyFromUtf8("server-measured"), Signature = ByteString.CopyFrom(new byte[32]) };
            connection.Incoming.Enqueue(new Match.NetworkProbeComplete { Receipt = receipt }); client.Tick(0.2);
            var commit = net.Calls.Last(); Assert.That(commit.Request, Is.TypeOf<Match.CommitNetworkProbeRequest>());
            Assert.That(((Match.CommitNetworkProbeRequest)commit.Request).Receipts[0], Is.EqualTo(receipt));
            commit.Respond(new Match.CommitNetworkProbeResponse { ExpiresAtMs = 100000 }); Assert.That(accepted, Is.EqualTo("plan"));
        }

        [Test]
        public void CancelAcknowledgementDoesNotPretendFormationWasCancelled()
        {
            var net = new FakeBattleTransport(); var battle = new BattleClient(net);
            StartGlobal(net, battle).Respond(new Match.JoinQueueResponse { QueueTicket = "ticket" });
            battle.CancelQueue();
            net.CallsOf(MessageIds.CancelQueue).Last().Respond(new Empty());
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued), "Empty只表示取消请求已处理，不能证明取消赢过成局");
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.Matched, QueueTicket = "ticket", BattleId = 9, RequestCancelled = true });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Preparing));
        }

        [Test]
        public void UnknownJoinNeedsSqlCancellationProofBeforeLeavingQueue()
        {
            var net = new FakeBattleTransport(); var recovery = new Recovery();
            var battle = new BattleClient(net) { QueueRecovery = recovery };
            var join = StartGlobal(net, battle);
            var request = (Match.JoinQueueRequest)join.Request;
            Assert.That(recovery.Request.RequestId, Is.EqualTo(request.RequestId), "发包前已保存原意图");
            join.FailWith("reply lost");
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued), "NotQueued不能证明迟到Join永远不会提交");
            battle.CancelQueue();
            var cancel = (Match.CancelQueueRequest)net.CallsOf(MessageIds.CancelQueue).Last().Request;
            Assert.That(cancel.RequestId, Is.EqualTo(request.RequestId)); Assert.That(cancel.QueueTicket, Is.Empty);
            Assert.That(recovery.Cancel, Is.True);
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued, RequestCancelled = true });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None)); Assert.That(recovery.Request, Is.Null);
            join.Respond(new Match.JoinQueueResponse { QueueTicket = "late-old-ticket" });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None));
        }

        [Test]
        public void UnknownJoinWhoseOriginalHasExpiredLeavesTheQueueOnNotQueued()
        {
            var net = new FakeBattleTransport(); var recovery = new Recovery();
            var battle = new BattleClient(net) { QueueRecovery = recovery };
            var join = StartGlobal(net, battle);
            join.FailWith("reply lost");
            // 本机原件过了保留期:存储按不存在处理;服务端的收据也可能已清掉,永远不会回「已撤销」。
            recovery.Request = null;
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None), "客户端从不重发入队,原件过期后的「不在排」就是最终结论");
            Assert.That(net.CallsOf(MessageIds.CancelQueue), Is.Empty);
        }

        [Test]
        public void RecreatedClientResumesExactUnknownCancellationIntent()
        {
            var net = new FakeBattleTransport(); var recovery = new Recovery();
            string request = Guid.NewGuid().ToString("D");
            recovery.Save(new Match.JoinQueueRequest { PlayerId = net.PlayerId, RequestId = request, Mode = Match.MatchMode._1V1 }, true);
            var battle = new BattleClient(net) { QueueRecovery = recovery, RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()) };
            battle.Tick(0);
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
            Assert.That(((Match.CancelQueueRequest)net.CallsOf(MessageIds.CancelQueue).Last().Request).RequestId, Is.EqualTo(request));
            Assert.That(((Match.GetQueueStatusRequest)net.CallsOf(MessageIds.GetQueueStatus).Last().Request).RequestId, Is.EqualTo(request));
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued, RequestCancelled = true });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None));
        }
        [Test] public void CorruptRecoveryCannotBeReleasedByNotQueuedOrCancel()
        {
            var net=new FakeBattleTransport();var recovery=new Recovery{Broken=true};
            var battle=new BattleClient(net){QueueRecovery=recovery,RegionProbe=new RegionProbeClient(net,()=>new Connection(),work=>work())};
            battle.Tick(0);net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse{State=Match.QueueState.NotQueued});
            battle.CancelQueue();battle.JoinQueue(Match.MatchMode._1V1,1);
            Assert.That(battle.Phase,Is.EqualTo(BattlePhase.Queued));Assert.That(net.CallsOf(MessageIds.JoinQueue),Is.Empty);
        }

        [Test]
        public void LateProbePlanAfterDisconnectCannotStartMatch()
        {
            var net = new FakeBattleTransport(); var battle = new BattleClient(net);
            battle.RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work());
            battle.JoinQueue(Match.MatchMode._1V1, 1); var pending = net.Calls.Single();
            net.RaiseDisconnected(); pending.Respond(new Match.GetNetworkProbePlanResponse { Required = false });
            Assert.That(net.CallsOf(MessageIds.JoinQueue), Is.Empty);
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None));
        }

        [Test]
        public void OldQueuePollCannotRestoreCancelledGeneration()
        {
            var net = new FakeBattleTransport(); var battle = new BattleClient(net);
            StartGlobal(net, battle).Respond(new Match.JoinQueueResponse { QueueTicket = "ticket" });
            battle.Tick(4);
            var oldPoll = net.CallsOf(MessageIds.GetQueueStatus).Last();
            battle.CancelQueue();
            Assert.That(net.CallsOf(MessageIds.GetQueueStatus).Last(), Is.SameAs(oldPoll), "单在途：取消后的求证等旧查询释放后再发");
            oldPoll.Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.Ready, QueueTicket = "ticket", BattleId = 9 });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued), "取消代次不接受旧查询的Ready结果");
            battle.Tick(4.1);
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.NotQueued, RequestCancelled = true });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None));
            oldPoll.Respond(new Match.GetQueueStatusResponse { State = Match.QueueState.Ready, QueueTicket = "ticket", BattleId = 9 });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.None), "旧代查询回包不能覆盖已确认取消后的状态");
        }

        // 约战票十分钟有效,而一次测速服务端只认两分钟:发起人等人来应的时候要接着测,不然好友点应战时找不到双方都合适的机房。
        [Test]
        public void OpenDuelTicketKeepsMeasuringUntilAFriendAccepts()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net) { RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()) };
            var errors = new List<string>();
            battle.OnError += errors.Add;
            void Answer() => net.CallsOf(MessageIds.GetNetworkProbePlan).Last().Respond(new Match.GetNetworkProbePlanResponse { Required = false });
            int Plans() => net.CallsOf(MessageIds.GetNetworkProbePlan).Count;
            void OpenTicket(ulong challengeId)
            {
                battle.CreateOpenDuelShareTicket(null, _ => { }, Assert.Fail);
                Answer();
                net.CallsOf(MessageIds.ChallengePlayer).Last().Respond(new Match.ChallengePlayerResponse { ChallengeId = challengeId });
            }

            battle.Tick(100);
            Assert.That(Plans(), Is.Zero, "没有约战票也没在排队,不测速");
            OpenTicket(77);
            battle.Tick(101);
            Answer();
            int plans = Plans();
            battle.Tick(125);
            Assert.That(Plans(), Is.EqualTo(plans), "二十五秒一次,没到点不重复问");
            battle.Tick(126);
            Assert.That(Plans(), Is.EqualTo(plans + 1));
            net.CallsOf(MessageIds.GetNetworkProbePlan).Last().FailWith("timeout");
            Assert.That(errors, Is.Empty, "没人在等这次测速,失败不弹提示");
            battle.Tick(151);
            Assert.That(Plans(), Is.EqualTo(plans + 2), "这次没测成,下一轮接着测");
            Answer();

            net.PlayerId = 1002;
            battle.Tick(176);
            Assert.That(Plans(), Is.EqualTo(plans + 2), "换了角色,不替上一个角色的约战票测速");
            net.PlayerId = 1001;
            net.PushNotify(MessageIds.NotifyChallengeResult, new Match.ChallengeResultS2C { ChallengeId = 76, Accepted = true });
            net.RaiseDisconnected(); // 备战收起,同一个角色重新登录
            battle.Tick(177);
            Assert.That(Plans(), Is.EqualTo(plans + 3), "别的切磋有了结果、重新登录,都不影响这张票");
            Answer();

            net.PushNotify(MessageIds.NotifyChallengeResult, new Match.ChallengeResultS2C { ChallengeId = 77, Accepted = true });
            net.RaiseDisconnected();
            battle.Tick(300);
            Assert.That(Plans(), Is.EqualTo(plans + 3), "已经有人应战,不用再测");
        }

        [Test]
        public void OpenDuelTicketStopsMeasuringWhenItExpires()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net) { RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()) };
            battle.Tick(100);
            battle.CreateOpenDuelShareTicket(null, _ => { }, Assert.Fail);
            net.CallsOf(MessageIds.GetNetworkProbePlan).Last().Respond(new Match.GetNetworkProbePlanResponse { Required = false });
            net.CallsOf(MessageIds.ChallengePlayer).Last().Respond(new Match.ChallengePlayerResponse { ChallengeId = 77 });
            int plans = net.CallsOf(MessageIds.GetNetworkProbePlan).Count;

            battle.Tick(100 + BattleClient.OpenDuelTicketSeconds);

            Assert.That(net.CallsOf(MessageIds.GetNetworkProbePlan), Has.Count.EqualTo(plans));
        }

        [Test]
        public void AdoptedQueueWithAProductionRegionProbeStillSendsCancellation()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net) { RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()) };
            Assert.That(battle.AdoptQueue("随队匹配"), Is.True);
            battle.CancelQueue();
            Assert.That(net.CallsOf(MessageIds.CancelQueue), Has.Count.EqualTo(1), "服务端已随队入队，不能只取消本地网络探测");
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
        }

        [Test]
        public void AdoptedGlobalQueuePreparingTimeoutReturnsToPollingWithoutDiscardingTheQueue()
        {
            var net = new FakeBattleTransport();
            var battle = new BattleClient(net) { RegionProbe = new RegionProbeClient(net, () => new Connection(), work => work()) };
            battle.AdoptQueue("随队匹配");
            battle.Tick(0);
            net.CallsOf(MessageIds.GetQueueStatus).Last().Respond(new Match.GetQueueStatusResponse
                { State = Match.QueueState.Matched, QueueTicket = "team-ticket", BattleId = 9 });
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Preparing));
            battle.Tick(BattleClient.PreparingTimeoutSeconds);
            Assert.That(battle.Phase, Is.EqualTo(BattlePhase.Queued));
            Assert.That(battle.QueueAdopted, Is.True);
        }
    }
}
