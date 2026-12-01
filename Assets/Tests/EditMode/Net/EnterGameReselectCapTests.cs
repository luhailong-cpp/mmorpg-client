using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using Google.Protobuf;
using Loginpb;
using MmorpgClient.Game;
using MmorpgClient.Net;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace MmorpgClient.Tests.EditMode.Net
{
    /// <summary>
    /// 选角页上「进场失败 → 回选角」的次数上限(GameClient.RoleSwitch.cs 的 MaxEnterReselects = 3),走完整的登录管线:
    /// 反射调私有协程 ConnectAndEnter,客户端经真 TCP 连回环假 gate(验票、令牌 Login 回两个角色),不走 HTTP;
    /// 假 gate 每收到一次 EnterGame 都受理(回 PlayerId),紧接着推进场失败 tip(msg TipToClient,kEnterSceneFailed = 3023)。
    /// 钉住:首次 1 次 + 回选 3 次 = 一共选 4 次,后 3 次带回选提示;第 4 次进场失败之后管线收口(onError 一次、连接拆掉、
    /// 不在游戏里),不再发第 5 次 EnterGame。对照:重定向 / 短重连路径沿用原角色、不回选角,第一次 3023 就拆连接。
    /// 只加用例、不改产品代码(服务端仓 docs/handoff/new-computer-start-here-handoff-20261127.md §3.1,2026-11-30)。
    /// 同一连接上换角与重发的编排在 <see cref="EnterGameRoleSwitchFlowTests"/>。
    /// </summary>
    public sealed class EnterGameReselectCapTests
    {
        private const ulong RoleA = 7101;
        private const ulong RoleB = 7102;
        /// <summary>首次 1 次 + MaxEnterReselects(3) 次回选。</summary>
        private const int ExpectedChoices = 4;
        /// <summary>假 gate 最多受理这么多次 EnterGame:客户端失控时不无限陪跑,多出来的那一次足以让断言报出「第 5 次」。</summary>
        private const int MaxServedEnterGames = ExpectedChoices + 2;
        private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly byte[] TicketPayload = { 1, 2, 3 };
        private static readonly byte[] TicketSignature = { 4, 5, 6 };

        private GameClient _game;
        private TcpListener _gateListener;
        private TcpListener _gatewayListener;

        [SetUp]
        public void SetUp()
        {
            // 构造 GameClient 要一个网关地址;这些用例从 ConnectAndEnter 起步、不走 HTTP,只占一个端口。
            _gatewayListener = new TcpListener(IPAddress.Loopback, 0); _gatewayListener.Start();
            _game = new GameClient($"http://127.0.0.1:{((IPEndPoint)_gatewayListener.LocalEndpoint).Port}");
            _game.CoroutineRunner = _ => null;
            _game.SetTokens("test-access", "test-refresh", DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600);
            SetProperty("Account", "reselect-cap-test");
            _gateListener = new TcpListener(IPAddress.Loopback, 0); _gateListener.Start();
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Disconnect(); _gateListener?.Stop(); _gatewayListener?.Stop();
            if (_game?.World.Root != null) UnityEngine.Object.DestroyImmediate(_game.World.Root.gameObject);
        }

        /// <summary>
        /// 每次都选同一个角色、每次进场都被服务端推 3023:回选 3 次之后不再回选,第 4 次失败照旧拆连接、回选服。
        /// 同一角色重进不先 LeaveGame、也不重新 Login(本连接上绑着的就是它)。
        /// </summary>
        [UnityTest]
        public IEnumerator EnterFailureReturnsToRoleSelectionThreeTimesThenTearsTheConnectionDown()
        {
            var gate = ServeRejectingGate();
            var hints = new List<string>();
            var rosterSizes = new List<int>();
            _game.PlayerChooser = (_, players, choice) =>
            {
                hints.Add(choice.EnterRejectHint);
                rosterSizes.Add(players.Count);
                choice.SelectedPlayerId = RoleA;
                choice.CreateNew = false;
                return Nothing();
            };
            var errors = new List<string>();
            int successes = 0;
            yield return Pump(ConnectAndEnter(() => successes++, errors.Add));
            gate.Finish();

            Assert.That(hints.Count, Is.EqualTo(ExpectedChoices), "首次 1 次 + 回选 3 次");
            Assert.That(hints[0], Is.Null, "第一次选角没有回选提示");
            for (int i = 1; i < hints.Count; ++i)
                Assert.That(hints[i], Is.EqualTo(GameClient.EnterRejectedReselectHint), $"第 {i + 1} 次选角是进场失败后的回选");
            Assert.That(rosterSizes, Is.All.EqualTo(2), "回选角时角色列表按最新的 Login 应答重建,两个角色都在");
            Assert.That(errors.Count, Is.EqualTo(1), "回选次数用完后管线只收口一次: " + string.Join(" | ", errors));
            Assert.That(errors[0], Is.Not.EqualTo(GameClient.EnterRejectedReselectHint), "收口给的是回选服的原因,不是回选角的提示");
            Assert.That(successes, Is.Zero);
            Assert.That(_game.InGame, Is.False);
            Assert.That(Get("_gate"), Is.Null, "第 4 次进场失败照旧拆连接");
            Assert.That(gate.EnterGamePlayerIds, Is.EqualTo(new[] { RoleA, RoleA, RoleA, RoleA }), "没有第 5 次 EnterGame");
            Assert.That(gate.OtherRequestIds, Is.Empty, "同一角色重进不先 LeaveGame,也不重新 Login");
        }

        /// <summary>对照:重定向的第二条腿沿用原角色(_redirecting),第一次 3023 就拆连接,不回选角。</summary>
        [UnityTest]
        public IEnumerator RedirectLegTearsTheConnectionDownOnTheFirstEnterFailure()
        {
            Set("_redirecting", true); Set("_redirectPlayerId", RoleA); Set("_redirectZoneId", 1u);
            return FirstEnterFailureTearsTheConnectionDown();
        }

        /// <summary>对照:短重连沿用已登录角色(_reconnecting),第一次 3023 就拆连接,不回选角。恢复期限拨远,只看这一次进场。</summary>
        [UnityTest]
        public IEnumerator ShortReconnectTearsTheConnectionDownOnTheFirstEnterFailure()
        {
            Set("_reconnecting", true); Set("_reconnectPlayerId", RoleA); Set("_reconnectDeadline", double.MaxValue);
            return FirstEnterFailureTearsTheConnectionDown();
        }

        private IEnumerator FirstEnterFailureTearsTheConnectionDown()
        {
            var gate = ServeRejectingGate();
            _game.PlayerChooser = (_, __, ___) => throw new InvalidOperationException("重定向 / 短重连沿用原角色,不弹选角");
            var errors = new List<string>();
            int successes = 0;
            yield return Pump(ConnectAndEnter(() => successes++, errors.Add));
            gate.Finish();

            Assert.That(errors.Count, Is.EqualTo(1), "第一次进场失败就收口: " + string.Join(" | ", errors));
            Assert.That(successes, Is.Zero);
            Assert.That(_game.InGame, Is.False);
            Assert.That(Get("_gate"), Is.Null, "不回选角,拆连接");
            Assert.That(gate.EnterGamePlayerIds, Is.EqualTo(new[] { RoleA }), "只进了一次");
            Assert.That(gate.OtherRequestIds, Is.Empty);
        }

        // ── 假 gate ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// 接一条连接:验票通过,令牌 Login 回两个角色;之后每收到一次 EnterGame 都受理、紧接着推进场失败 tip。
        /// 客户端拆掉连接(读到 EOF)时线程正常收尾。别的请求只记下消息号并回错误信封,让客户端不必干等 RPC 超时。
        /// </summary>
        private sealed class RejectingGate
        {
            public readonly List<ulong> EnterGamePlayerIds = new();
            public readonly List<uint> OtherRequestIds = new();
            public Exception Failure;
            public Thread Thread;

            public void Finish()
            {
                Assert.That(Thread.Join(5000), Is.True, "假 gate 线程没有结束");
                Assert.That(Failure, Is.Null, Failure?.ToString());
            }
        }

        private RejectingGate ServeRejectingGate()
        {
            var gate = new RejectingGate();
            var listener = _gateListener;
            gate.Thread = new Thread(() =>
            {
                try
                {
                    using var peer = listener.AcceptTcpClient();
                    var stream = peer.GetStream(); stream.ReadTimeout = 5000;
                    var codec = new MuduoCodec();
                    codec.Register<ClientTokenVerifyRequest>(); codec.Register<ClientHeartbeatRequest>(); codec.Register<ClientRequest>();
                    var verify = (ClientTokenVerifyRequest)ReadFrame(stream, codec);
                    Assert.That(verify.Payload.ToByteArray(), Is.EqualTo(TicketPayload));
                    Assert.That(verify.Signature.ToByteArray(), Is.EqualTo(TicketSignature));
                    WriteFrame(stream, codec, new ClientTokenVerifyResponse { Success = true, HeartbeatIntervalMs = 100, HeartbeatTimeoutMs = 5000 });

                    var login = ReadRequest(stream, codec);
                    Assert.That(login.MessageId, Is.EqualTo(MessageIds.Login));
                    Assert.That(LoginRequest.Parser.ParseFrom(login.Body).AuthType, Is.EqualTo("access_token"));
                    WriteFrame(stream, codec, Reply(login, new LoginResponse { Players = { Role(RoleA, "RoleA"), Role(RoleB, "RoleB") } }));

                    while (gate.EnterGamePlayerIds.Count < MaxServedEnterGames)
                    {
                        ClientRequest call;
                        try { call = ReadRequest(stream, codec); }
                        catch (IOException) { return; } // 客户端拆了连接(含 EndOfStreamException):正常收尾
                        if (call.MessageId != MessageIds.EnterGame)
                        {
                            gate.OtherRequestIds.Add(call.MessageId);
                            WriteFrame(stream, codec, new MessageContent { Id = call.Id, MessageId = call.MessageId,
                                ErrorMessage = new TipInfoMessage { Id = (uint)common_error.KServiceUnavailable } });
                            continue;
                        }
                        var enter = EnterGameRequest.Parser.ParseFrom(call.Body);
                        gate.EnterGamePlayerIds.Add(enter.PlayerId);
                        WriteFrame(stream, codec, Reply(call, new EnterGameResponse { PlayerId = enter.PlayerId }));
                        // 受理之后 login 的异步进场链失败:经 gate 推进场失败 tip(服务端 entergamelogic.go notifyEnterGameFailed)。
                        WriteFrame(stream, codec, new MessageContent { MessageId = MessageIds.TipToClient,
                            SerializedMessage = new TipInfoMessage { Id = (uint)scene_error.KEnterSceneFailed }.ToByteString() });
                    }
                }
                catch (Exception ex) { gate.Failure = ex; }
            }) { IsBackground = true };
            gate.Thread.Start();
            return gate;
        }

        private static AccountSimplePlayerWrapper Role(ulong playerId, string name) => new AccountSimplePlayerWrapper
        {
            Player = new AccountSimplePlayer { PlayerId = playerId, Name = name, ClassId = 1, Gender = 1, ZoneId = 1 },
        };

        private static MessageContent Reply(ClientRequest call, IMessage body)
            => new MessageContent { Id = call.Id, MessageId = call.MessageId, SerializedMessage = body.ToByteString() };

        private static ClientRequest ReadRequest(NetworkStream stream, MuduoCodec codec)
        {
            while (true)
            {
                var message = ReadFrame(stream, codec);
                if (message is ClientHeartbeatRequest hb) { WriteFrame(stream, codec, new ClientHeartbeatResponse { Seq = hb.Seq }); continue; }
                return (ClientRequest)message;
            }
        }

        private static IMessage ReadFrame(NetworkStream stream, MuduoCodec codec)
        {
            byte[] ReadExactly(int count)
            {
                var data = new byte[count];
                for (int offset = 0; offset < count;)
                { int n = stream.Read(data, offset, count - offset); if (n == 0) throw new EndOfStreamException(); offset += n; }
                return data;
            }
            byte[] header = ReadExactly(4);
            int length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
            Assert.That(length, Is.InRange(1, 65536));
            var frame = new byte[length + 4];
            Buffer.BlockCopy(header, 0, frame, 0, 4); Buffer.BlockCopy(ReadExactly(length), 0, frame, 4, length);
            return codec.TryDecode(frame, 0, frame.Length, out _);
        }

        private static void WriteFrame(NetworkStream stream, MuduoCodec codec, IMessage message)
        { byte[] bytes = codec.Encode(message); stream.Write(bytes, 0, bytes.Length); }

        // ── 驱动私有协程 ───────────────────────────────────────────────────────────────

        /// <summary>同生产调用点(EnterZone 的第 3~6 步),只是地址直接给本机假 gate;zoneId = 0 不写「上次进入的角色」本地设置。</summary>
        private IEnumerator ConnectAndEnter(Action onSuccess, Action<string> onError)
            => (IEnumerator)typeof(GameClient).GetMethod("ConnectAndEnter", Hidden).Invoke(_game, new object[]
            {
                (int)Get("_pipelineGen"), 0u, "127.0.0.1", ((IPEndPoint)_gateListener.LocalEndpoint).Port,
                TicketPayload, TicketSignature, "", onSuccess, onError, null, null,
            });

        private static IEnumerator Nothing() { yield break; }

        /// <summary>按生产协程的语义展开嵌套协程,每步 Tick 一次(派发回包与推送);10 秒还没走完判失败,不挂死。</summary>
        private IEnumerator Pump(IEnumerator routine)
        {
            var clock = Stopwatch.StartNew();
            var stack = new Stack<IEnumerator>(); stack.Push(routine);
            try
            {
                while (stack.Count != 0)
                {
                    Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)), "登录管线 10 秒没走完");
                    var next = stack.Peek();
                    if (!next.MoveNext()) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (next.Current is IEnumerator nested) { stack.Push(nested); continue; }
                    _game.Tick();
                    yield return null;
                }
            }
            finally { while (stack.Count != 0) (stack.Pop() as IDisposable)?.Dispose(); }
        }

        private object Get(string field) => typeof(GameClient).GetField(field, Hidden).GetValue(_game);
        private void Set(string field, object value) => typeof(GameClient).GetField(field, Hidden).SetValue(_game, value);
        private void SetProperty(string property, object value) => Set("<" + property + ">k__BackingField", value);
    }
}
