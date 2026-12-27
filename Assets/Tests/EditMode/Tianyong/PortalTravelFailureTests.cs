using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf;
using MmorpgClient.Game;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.UI;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 走出口换图的两头：到站（联网时地图先到、自身角色后到，跨图寻路要接得上）与没成（服务端不放行、
    /// 请求发不出去、半路没路可走、地图被卸下，都要当场收场并让玩家看见原因）。
    /// 地图、控制器、传送入口界面都是真的；联网部分只把网关连接换成假的，推送与回包走 <see cref="GameClient"/> 正式的收包入口。
    /// </summary>
    public sealed class PortalTravelFailureTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private const uint MainCity = 1u;
        private const uint YunyinEstate = 15u;
        private const uint WaterfallTown = 34u;
        private const uint OldTown = 40140u;
        private const uint UnrelatedTip = (uint)common_error.KRateLimitExceeded;

        /// <summary>归元城西门，出口 1001，通往归元旧坊。</summary>
        private static readonly Vector3 WestGate = new(2.25f, 0f, 77.75f);

        /// <summary>换图受理之后服务端会补推的全部失败码（与 SceneChannelClient.IsSwitchFailureTip 同一份）。</summary>
        private static readonly uint[] PushedRefusals =
        {
            (uint)scene_error.KEnterSceneSceneFull,
            (uint)scene_error.KSceneChannelUnavailable,
            (uint)scene_error.KSceneChannelSwitchCooldown,
            (uint)scene_error.KEnterSceneFailed,
            (uint)scene_error.KEnterSceneChangingScene,
            (uint)scene_error.KEnterSceneServerBusy,
            (uint)common_error.KServiceUnavailable,
        };

        private readonly List<ToastNoticeEvent> _toasts = new();
        private readonly List<CrossMapNavEndReason> _endings = new();
        private WorldHudNavigation _hudNavigationBefore;
        private GameObject _mapObject;
        private GameObject _actorObject;
        private GameObject _appObject;
        private TianyongMapRuntime _runtime;
        private CityTravelUiRoot _host;
        private GameClient _game;
        private FakeGate _gate;

        private ScenePortalRuntimePresenter Presenter => _runtime.PortalPresenter;
        private CrossMapAutoNavigator Navigator => Presenter.Navigator;
        private TianyongPlayerController Controller => _runtime.LocalPlayerController;
        private SeamlessPortalTriggerModel Exits => (SeamlessPortalTriggerModel)Get(Presenter, "_triggerModel");

        [SetUp]
        public void SetUp()
        {
            _toasts.Clear();
            _endings.Clear();
            UiDomainEvents.ResetForTests();
            UiDomainEvents.ToastRequested += _toasts.Add;
            _hudNavigationBefore = WorldHudNavigation.Instance;
            _mapObject = new GameObject("PortalTravelMap");
            _actorObject = new GameObject("PortalTravelActor");
            _runtime = _mapObject.AddComponent<TianyongMapRuntime>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_host != null)
            {
                Invoke(_host, "OnDestroy"); // 编辑模式不替脚本调生命周期：自己解绑，并清掉静态 Instance
                UnityEngine.Object.DestroyImmediate(_host.gameObject);
            }
            if (_hudNavigationBefore == null && WorldHudNavigation.Instance != null)
                UnityEngine.Object.DestroyImmediate(WorldHudNavigation.Instance.gameObject);
            Invoke(_runtime, "OnDestroy");
            foreach (var created in new[] { _appObject, _mapObject, _actorObject })
                if (created != null) UnityEngine.Object.DestroyImmediate(created);
            if (_game != null)
            {
                _game.Dispose();
                if (_game.World.Root != null) UnityEngine.Object.DestroyImmediate(_game.World.Root.gameObject);
            }
            _host = null;
            _appObject = null;
            _game = null;
            _gate = null;
            UiDomainEvents.ResetForTests();
        }

        // ── 到站 ────────────────────────────────────────────────

        [Test]
        public void MapArrivesBeforeTheActor_JourneyGoesOnOnceThePlayerStandsThere()
        {
            Begin(null);
            EnterMap(MainCity);
            Assert.That(Presenter.StartCrossMapAutoNavigate(YunyinEstate, out string error), Is.True, error);
            var steps = Navigator.CurrentPlan.Steps;
            Assert.That(steps.Count, Is.GreaterThan(1), "要有中途换图才测得到“接着走下一段”");
            AssertHeadingTo(steps[0]);

            for (int i = 0; i < steps.Count; ++i)
            {
                LoseActor();
                Invoke(_runtime, "EnterScene", steps[i].ToSceneId);
                Assert.That(Navigator.IsActive, Is.True);
                Assert.That(Navigator.CurrentStepIndex, Is.EqualTo(i), "人还没到，不能先往下走");
                Assert.That(Exits.ActiveSceneId, Is.Zero, "上一张图的出口不能留到人到位之后再判");

                BindActor(_runtime.CurrentSpawn);
                if (i + 1 == steps.Count) break;
                Assert.That(Navigator.CurrentStepIndex, Is.EqualTo(i + 1));
                Assert.That(Navigator.CurrentPlan.Steps, Is.SameAs(steps), "按原路线走，不算走偏");
                AssertHeadingTo(steps[i + 1]);
            }

            Assert.That(_runtime.ActiveSceneConfigId, Is.EqualTo(YunyinEstate));
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.Arrived }));
            Assert.That(_toasts, Is.Empty);
        }

        [Test]
        public void AppearingInsideAnExit_ThatExitWaitsUntilThePlayerLeaves()
        {
            Begin(null);
            EnterMap(MainCity);
            Assert.That(Exits.SuppressedPortalCount, Is.Zero, "出生点离每个出口都很远");

            EnterMap(MainCity, WestGate);
            Assert.That(Exits.SuppressedPortalCount, Is.EqualTo(1), "按真实站位判断，不是按出生点");
        }

        [Test]
        public void OfflinePreview_TheExitSwitchesTheMapLocallyAndLandsAtThePairedGate()
        {
            Begin(null);
            EnterMap(MainCity);
            StepIntoWestGate();

            Assert.That(_runtime.ActiveSceneConfigId, Is.EqualTo(OldTown));
            Assert.That(WorldPortalCatalog.Graph.TryGetPortal(1001u, out var gate), Is.True);
            var feet = Controller.FeetPosition;
            Assert.That(Controller.ActiveNavigation.IsWalkable(feet), Is.True);
            Assert.That(Distance(feet, gate.ToLandingUnityX, gate.ToLandingUnityZ), Is.LessThan(12d));
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.Arrived }));
            Assert.That(_toasts, Is.Empty);
        }

        [Test]
        public void OnlineArrival_FinishesTheCrossingWithoutAnyNotice()
        {
            BeginOnline();
            OpenTravelHost();
            EnterMap(MainCity);
            StepIntoWestGate();

            PushArrival(OldTown);
            Assert.That(Travel.IsPending, Is.False);
            Assert.That(_runtime.ActiveSceneConfigId, Is.EqualTo(OldTown));
            Assert.That(_endings, Is.Empty, "人还没到，还不能说到了");

            BindActor(_runtime.CurrentSpawn);
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.Arrived }));
            Assert.That(_toasts, Is.Empty);
        }

        [Test]
        public void ServerSendsThePlayerElsewhereDuringACrossing_ThatCrossingIsForgotten()
        {
            BeginOnline();
            OpenTravelHost();
            EnterMap(MainCity);
            StepIntoWestGate();
            Assert.That(Get(Presenter, "_pendingLanding"), Is.Not.Null);

            PushArrival(WaterfallTown);
            Assert.That(Get(Presenter, "_pendingLanding"), Is.Null, "留着会让之后直达旧坊时误当成走过了西门");
            Assert.That(Travel.IsPending, Is.False);

            BindActor(_runtime.CurrentSpawn);
            Assert.That(Navigator.State, Is.EqualTo(CrossMapNavState.WalkingToPortal));
            Assert.That(Navigator.CurrentPlan.StartSceneId, Is.EqualTo(WaterfallTown), "从现在的位置重新找路");
            Assert.That(Navigator.TargetSceneId, Is.EqualTo(OldTown));
            Assert.That(_toasts, Is.Empty);
        }

        // ── 没成 ────────────────────────────────────────────────

        [Test]
        public void OnlineWithoutATravelHost_StaysPutInsteadOfSwitchingLocally()
        {
            Assert.That(CityTravelUiRoot.Instance == null, Is.True);
            BeginOnline();
            EnterMap(MainCity);
            StepIntoWestGate();

            AssertStayedPut(UiText.Get(UiTextIds.UI_GAMEPLAY_1120));
            Presenter.TickRuntime(Controller, _game);
            Assert.That(_toasts.Count, Is.EqualTo(1), "人还站在圈里，不能一帧报一次");
        }

        [Test]
        public void GateRejectsTheRequest_TheCrossingEndsAtOnce()
        {
            BeginOnline();
            OpenTravelHost();
            EnterMap(MainCity);
            StepIntoWestGate();
            var sent = _gate.Sent.Single(request => request.MessageId == MessageIds.EnterScene);
            Assert.That(EnterSceneC2SRequest.Parser.ParseFrom(sent.Body).SceneInfo.SceneConfigId, Is.EqualTo(OldTown));

            Dispatch(new MessageContent
            {
                Id = sent.Id,
                MessageId = sent.MessageId,
                ErrorMessage = new TipInfoMessage { Id = (uint)common_error.KServiceUnavailable },
            });
            AssertStayedPut(UiText.Get(UiTextIds.UI_GAMEPLAY_1120));
        }

        [Test]
        public void RefusalPushedAfterAcceptance_EndsTheCrossingWithTheServersReason()
        {
            BeginOnline();
            OpenTravelHost();
            EnterMap(MainCity);
            StepIntoWestGate();

            PushTip(UnrelatedTip);
            Assert.That(Navigator.State, Is.EqualTo(CrossMapNavState.WaitingSceneTransition), "无关的提示不算这次没成");
            Assert.That(_toasts, Is.Empty);

            const uint refusal = (uint)scene_error.KSceneChannelUnavailable;
            PushTip(refusal);
            AssertStayedPut(GameClient.DescribeTravelTip(refusal));
            PushTip(refusal);
            Assert.That(_toasts.Count, Is.EqualTo(1), "已经收场，同样的提示再来与这次无关");
        }

        /// <summary>神秘商人、试炼手记的直达不开地图窗：服务端补推的每一种失败都要飘字，途中的无关提示要放过。</summary>
        [TestCaseSource(nameof(PushedRefusals))]
        public void DirectTravelWithTheWindowClosed_ShowsEveryPushedRefusal(uint refusal)
        {
            BeginOnline();
            OpenTravelHost();
            Assert.That(_host.RequestTravelToScene(OldTown, 9ul, out string error), Is.True, error);

            PushTip(UnrelatedTip);
            Assert.That(Travel.IsPending, Is.True);
            Assert.That(_toasts, Is.Empty);

            PushTip(refusal);
            Assert.That(Travel.IsPending, Is.False);
            AssertOneErrorToast(GameClient.DescribeTravelTip(refusal));
        }

        [Test]
        public void PathLostOnTheWay_TheJourneyEndsAndSaysSo()
        {
            Begin(null);
            EnterMap(MainCity);
            Assert.That(Presenter.StartCrossMapAutoNavigate(YunyinEstate, out string error), Is.True, error);
            Presenter.TickRuntime(Controller, null);
            Assert.That(Navigator.IsActive, Is.True, "路还在，照常走");

            Controller.WarpTo(Controller.FeetPosition); // 服务端连续纠偏、反复受阻、沉默状态都会这样清掉路径
            Presenter.TickRuntime(Controller, null);
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.Unreachable }));
            AssertOneErrorToast(UiText.Get(UiTextIds.WORLD_TIANYONG_0045));

            Presenter.TickRuntime(Controller, null);
            Assert.That(_toasts.Count, Is.EqualTo(1));
        }

        [Test]
        public void MapUnloaded_TheJourneyEndsWithIt()
        {
            Begin(null);
            EnterMap(MainCity);
            Assert.That(Presenter.StartCrossMapAutoNavigate(YunyinEstate, out string error), Is.True, error);

            Invoke(_runtime, "EnterScene", 999u); // 没有交付的图：运行时把旧图卸下
            Assert.That(_runtime.Map, Is.Null);
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.TransitionFailed }));
            Assert.That(Presenter.StartCrossMapAutoNavigate(OldTown, out error), Is.False);
            Assert.That(error, Is.EqualTo(UiText.Get(UiTextIds.WORLD_TIANYONG_0041)));
        }

        // ── 夹具 ────────────────────────────────────────────────

        private CityTravelRequest Travel => (CityTravelRequest)Get(_host, "_request");

        private void Begin(GameClient game)
        {
            _runtime.Initialize(game, null, null, null);
            Navigator.JourneyEnded += (reason, _) => _endings.Add(reason);
        }

        /// <summary>已经在归元城里的联网会话。先绑定地图运行时再标成“已进入游戏”，免得它自己抢先进图。</summary>
        private void BeginOnline()
        {
            _game = new GameClient("http://127.0.0.1:1");
            _gate = new FakeGate();
            Begin(_game);
            Set(_game, "_gate", _gate);
            Set(_game, "<PlayerId>k__BackingField", 42ul);
            Set(_game, "<TokenVerified>k__BackingField", true);
            Set(_game, "<InGame>k__BackingField", true);
            Set(_game, "<CurrentSceneConfigId>k__BackingField", MainCity);
        }

        /// <summary>真的传送入口界面，地图窗关着。AppBootstrap 不激活，只借它把地图运行时递过去。</summary>
        private void OpenTravelHost()
        {
            _host = new GameObject("PortalTravelHost").AddComponent<CityTravelUiRoot>();
            if (_host.Window == null) Invoke(_host, "Awake");
            _appObject = new GameObject("PortalTravelApp");
            _appObject.SetActive(false);
            var app = _appObject.AddComponent<AppBootstrap>();
            Set(app, "<WorldMap>k__BackingField", _runtime);
            Set(_host, "_app", app);
            Invoke(_host, "Bind", _game);
            Assert.That(_host.Window.IsVisible, Is.False);
        }

        /// <summary>换图并让自身角色站好（缺省站在出生点），次序与联网进场一致：先换地图，后到人。</summary>
        private void EnterMap(uint scene, Vector3? feet = null)
        {
            LoseActor();
            Invoke(_runtime, "EnterScene", scene);
            BindActor(feet ?? _runtime.CurrentSpawn);
        }

        private void LoseActor() => Invoke(_runtime, "HandleLocalPlayerChanged", (object)null);

        private void BindActor(Vector3 feet)
        {
            _actorObject.transform.position = feet;
            Invoke(_runtime, "HandleLocalPlayerChanged",
                new ActorView { Go = _actorObject, Kind = ActorKind.Player, Entity = 41 });
        }

        /// <summary>跨图寻路走到西门口的那一帧：站进触发圈，发起换图。</summary>
        private void StepIntoWestGate()
        {
            Controller.WarpTo(WestGate);
            Assert.That(Presenter.StartCrossMapAutoNavigate(OldTown, out string error), Is.True, error);
            Presenter.TickRuntime(Controller, _game);
        }

        private void PushTip(uint tip) => Push(MessageIds.TipToClient, new TipInfoMessage { Id = tip });

        /// <summary>服务端的入场通知：旧角色随之清掉、地图换好，新角色要再等 ActorCreate（用 <see cref="BindActor"/> 代替）。</summary>
        private void PushArrival(uint scene) => Push(MessageIds.NotifyEnterScene,
            new EnterSceneS2C { SceneInfo = new SceneInfoComp { SceneConfigId = scene, SceneId = 7 } });

        private void Push(uint messageId, IMessage body)
            => Dispatch(new MessageContent { MessageId = messageId, SerializedMessage = body.ToByteString() });

        private void Dispatch(MessageContent message) => Invoke(_game, "DispatchInbound", message);

        private void AssertStayedPut(string reason)
        {
            Assert.That(_runtime.ActiveSceneConfigId, Is.EqualTo(MainCity), "服务端没放行，画面不能先换图");
            Assert.That(_endings, Is.EqualTo(new[] { CrossMapNavEndReason.TransitionFailed }));
            Assert.That(Exits.SuppressedPortalCount, Is.EqualTo(1), "走出圈再回来之前，这个出口不再触发");
            AssertOneErrorToast(reason);
        }

        private void AssertOneErrorToast(string message)
        {
            Assert.That(_toasts.Select(toast => toast.Message), Is.EqualTo(new[] { message }));
            Assert.That(_toasts[0].IsError, Is.True);
        }

        private void AssertHeadingTo(CrossMapRouteStep step)
        {
            Assert.That(Controller.PathDestination.HasValue, Is.True, "应当正往下一个出口走");
            Assert.That(Distance(Controller.PathDestination.Value, step.ExitUnityX, step.ExitUnityZ), Is.LessThan(2d));
        }

        private static double Distance(Vector3 from, double unityX, double unityZ)
            => Math.Sqrt((from.x - unityX) * (from.x - unityX) + (from.z - unityZ) * (from.z - unityZ));

        private static void Invoke(object target, string method, params object[] args)
            => target.GetType().GetMethod(method, Hidden).Invoke(target, args);

        private static object Get(object target, string field)
            => target.GetType().GetField(field, Hidden).GetValue(target);

        private static void Set(object target, string field, object value)
            => target.GetType().GetField(field, Hidden).SetValue(target, value);

        /// <summary>只记录发出的请求，从不自己收东西；回包与推送由用例交给 <see cref="Dispatch"/>。</summary>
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
