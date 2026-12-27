using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf;
using MmorpgClient.Game;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Net
{
    /// <summary>
    /// 跨区传送发请求这一段（ZoneTravelClient）：受理与失败恰好报一次；每种收口都放开在途标志，不然下一次传送会被
    /// “正在传送中”挡住；给玩家看的原因里没有内部码和英文。换连接之后的流程见 GameClientGateEnvelopeTests 与 GameClientReconnectTests。
    /// </summary>
    public sealed class ZoneTravelClientTests
    {
        private const uint TargetZone = 9u;
        private const uint TargetScene = 40140u;
        private const uint ServiceUnavailable = (uint)common_error.KServiceUnavailable;
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly Stack<IEnumerator> _frames = new();
        private readonly List<string> _errors = new();
        private int _accepted;
        private GameClient _game;
        private FakeGate _gate;

        [SetUp]
        public void SetUp()
        {
            _frames.Clear();
            _errors.Clear();
            _accepted = 0;
            _game = new GameClient("http://127.0.0.1:1");
            _gate = new FakeGate();
            Set("_gate", _gate);
            Set("<PlayerId>k__BackingField", 42ul);
            Set("<TokenVerified>k__BackingField", true);
            Set("<InGame>k__BackingField", true);
        }

        [TearDown]
        public void TearDown()
        {
            _game.Dispose();
            if (_game.World.Root != null) UnityEngine.Object.DestroyImmediate(_game.World.Root.gameObject);
        }

        [Test]
        public void BadTargetOrNotInGame_IsRejectedWithoutAsking()
        {
            Travel(0u);
            Assert.That(_errors, Is.EqualTo(new[] { UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0032) }));

            _errors.Clear();
            Set("<InGame>k__BackingField", false);
            Travel(TargetZone);
            Assert.That(_errors, Is.EqualTo(new[] { UiText.Get(UiTextIds.GAME_ATTRIBUTE_0038) }));
            Assert.That(_accepted, Is.Zero);
            Assert.That(_game.IsTravelPending, Is.False);
            Assert.That(Requests, Is.Empty);
        }

        [Test]
        public void ServerRefusal_ReportsItsReason_AndTheNextTravelMayStart()
        {
            const uint inTeam = (uint)scene_error.KZoneTravelInTeam;
            Travel(TargetZone);
            var sent = TravelToZoneRequest.Parser.ParseFrom(Requests.Single().Body);
            Assert.That(sent.TargetZoneId, Is.EqualTo(TargetZone));
            Assert.That(sent.SceneConfigId, Is.EqualTo(TargetScene));
            Assert.That(_game.IsTravelPending, Is.True);

            Reply(new TravelToZoneResponse { ErrorMessage = new TipInfoMessage { Id = inTeam } });
            Assert.That(_errors, Is.EqualTo(new[] { GameClient.DescribeTravelTip(inTeam) }));
            Assert.That(_accepted, Is.Zero);
            Assert.That(_game.IsTravelPending, Is.False);

            Travel(TargetZone);
            Assert.That(Requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void Accepted_StaysPending_UntilTheServerSaysItDidNotHappen()
        {
            Travel(TargetZone);
            Reply(new TravelToZoneResponse());
            Assert.That(_accepted, Is.EqualTo(1));
            Assert.That(_errors, Is.Empty);
            Assert.That(_game.IsTravelPending, Is.True, "受理不是抵达");

            Travel(TargetZone);
            Assert.That(_errors, Is.EqualTo(new[] { UiText.Get(UiTextIds.GAME_GAMECLIENT_0051) }), "同一时刻只有一次传送");
            Assert.That(Requests.Count, Is.EqualTo(1));
            Assert.That(_game.IsTravelPending, Is.True, "被拒的第二次不能把第一次的在途标志清掉");

            PushTip((uint)common_error.KRateLimitExceeded);
            Assert.That(_game.IsTravelPending, Is.True, "途中的无关提示不算这次没成");
            PushTip((uint)scene_error.KZoneTravelTargetBusy);
            Assert.That(_game.IsTravelPending, Is.False);
            Assert.That(_accepted, Is.EqualTo(1));
        }

        [Test]
        public void NoConclusionBeforeTheDeadline_FreesTheNextTravelAndKeepsTheConnection()
        {
            Travel(TargetZone);
            Reply(new TravelToZoneResponse());
            Set("_travelDeadline", -1f); // 不睡墙钟
            _game.Tick();
            Assert.That(_game.IsTravelPending, Is.False);
            Assert.That(_game.IsGateReady, Is.True, "老连接多半还是好的，不为此断线");
        }

        /// <summary>信封拒绝、超时：说人话，并放开在途标志。<paramref name="envelopeTip"/> 为 0 表示一直没有回包。</summary>
        [TestCase(ServiceUnavailable, ServiceUnavailable)]
        [TestCase((uint)common_error.KRateLimitExceeded, (uint)common_error.KRateLimitExceeded)]
        [TestCase(0u, ServiceUnavailable)]
        public void TransportFailure_IsExplainedWithoutInternalCodes(uint envelopeTip, uint explainedAs)
        {
            Travel(TargetZone);
            if (envelopeTip != 0) ReplyEnvelope(envelopeTip);
            else TimeOut();

            Assert.That(_errors, Is.EqualTo(new[] { GameClient.DescribeTravelTip(explainedAs) }));
            Assert.That(_errors[0], Does.Not.Match("[A-Za-z]"));
            Assert.That(_accepted, Is.Zero);
            Assert.That(_game.IsTravelPending, Is.False);
        }

        /// <summary>重定向抢在应答之前到：旧连接上的这条请求会以失败收场，但人正在被搬走，不能报“传送失败”。</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void RedirectBeforeTheReply_CountsAsAccepted(bool stillRedirecting)
        {
            Travel(TargetZone);
            if (stillRedirecting) Set("_redirecting", true);
            else Set("_gate", new FakeGate()); // 重定向已经换好新连接
            ReplyEnvelope(ServiceUnavailable);
            Assert.That(_accepted, Is.EqualTo(1));
            Assert.That(_errors, Is.Empty);
        }

        [Test]
        public void ConnectionLostBeforeTheReply_IsAFailure()
        {
            Travel(TargetZone);
            Set("_gate", null);
            TimeOut();
            Assert.That(_accepted, Is.Zero, "连接没了不等于换好了新连接");
            Assert.That(_errors.Count, Is.EqualTo(1));
            Assert.That(_game.IsTravelPending, Is.False);
        }

        // ── 夹具 ────────────────────────────────────────────────

        private List<ClientRequest> Requests => _gate.Sent.Where(r => r.MessageId == MessageIds.TravelToZone).ToList();

        private void Travel(uint zone)
        {
            _frames.Clear();
            _frames.Push(_game.ZoneTravel.TravelToZone(zone, TargetScene, () => ++_accepted, _errors.Add));
            RunUntilItWaits();
        }

        /// <summary>替 Unity 推进嵌套协程：走到要等下一帧，或整个跑完。</summary>
        private void RunUntilItWaits()
        {
            while (_frames.Count > 0)
            {
                var top = _frames.Peek();
                if (!top.MoveNext()) _frames.Pop();
                else if (top.Current is IEnumerator nested) _frames.Push(nested);
                else return;
            }
        }

        private void Reply(TravelToZoneResponse body) => Answer(new MessageContent { SerializedMessage = body.ToByteString() });

        private void ReplyEnvelope(uint tip) => Answer(new MessageContent { ErrorMessage = new TipInfoMessage { Id = tip } });

        private void Answer(MessageContent reply)
        {
            var request = Requests.Last();
            reply.Id = request.Id;
            reply.MessageId = request.MessageId;
            Dispatch(reply);
            RunUntilItWaits();
            Assert.That(_frames, Is.Empty, "有了回包就应当收口");
        }

        private void TimeOut()
        {
            ((OutstandingCalls)typeof(GameClient).GetField("_calls", Hidden).GetValue(_game)).ExpireDue(double.MaxValue);
            RunUntilItWaits();
            Assert.That(_frames, Is.Empty);
        }

        private void PushTip(uint tip) => Dispatch(new MessageContent
        {
            MessageId = MessageIds.TipToClient,
            SerializedMessage = new TipInfoMessage { Id = tip }.ToByteString(),
        });

        private void Dispatch(MessageContent message)
            => typeof(GameClient).GetMethod("DispatchInbound", Hidden).Invoke(_game, new object[] { message });

        private void Set(string field, object value)
            => typeof(GameClient).GetField(field, Hidden).SetValue(_game, value);

        /// <summary>只记录发出的请求；回包与推送由用例交给 <see cref="Dispatch"/>。</summary>
        private sealed class FakeGate : IFramedConnection
        {
            public readonly List<ClientRequest> Sent = new();
            public bool Connected => true;
            public event Action<IMessage> OnMessage { add { } remove { } }
            public event Action<string> OnError { add { } remove { } }
            public event Action OnDisconnected { add { } remove { } }
            public void Connect(string host, int port) { }
            public void Send(IMessage message) { if (message is ClientRequest request) Sent.Add(request); }
            public void Poll() { }
            public void Dispose() { }
        }
    }
}
