using System;
using System.Collections.Generic;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.CurrentMaps;
using TMPro;
using UnityEngine;

namespace MmorpgClient.World.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 场景传送门运行时与无缝跨图寻路协调器（挂载于 <see cref="TianyongMapRuntime"/>）：
    /// 1. 在当前地图出口坐标绘制玉金流光地标圈与方向路牌（点击路牌即可自动走向该出口）；
    /// 2. 玩家接近出口 20m 时经 <c>Resources.LoadAsync</c> 静默预热相邻目标地图底图，切图零白屏；
    /// 3. 玩家踩进出口触发圈时，拉起极淡云雾过渡层并调用权威切图（或离线无缝切换），落地后
    ///    自动对准目标对称入口安全落点、沿入图方向缓步前行并武装防乒乓滞回锁；
    /// 4. 承载 <see cref="CrossMapAutoNavigator"/> 跨图自动寻路（BFS/Dijkstra），中途手动操作、进战、
    ///    组队跟随或断线立即干净停止；
    /// 5. 联网时只认服务端的结论：切图没成就停在原图、飘字说明原因（<see cref="OnPortalTravelFailed"/>），
    ///    本地直接换图只给离线预览用；
    /// 6. 联网到站分两拍：NotifyEnterScene 先换好地图（<see cref="OnMapReady"/>），自身角色随后才到、控制器那时才绑上
    ///    （<see cref="OnLocalControllerReady"/>）。武装出口与跨图寻路续跑都要看真实站位，一律等到控制器在手才做。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScenePortalRuntimePresenter : MonoBehaviour
    {
        private sealed class PendingLandingContext
        {
            public uint SourceSceneId;
            public uint TargetSceneId;
            public uint PairPortalId;
            public WorldPortalEdge ForwardPortal;
            public AdjacentMapStitchPlacement StitchPlacement;
            public CurrentMapDefinition PreviousMapDefinition;
            public Vector3 PlayerFeetAtCrossing;
            public Vector3 CameraFocusAtCrossing;
            public float CameraZoomAtCrossing;
            public Vector3 LandingFeet;
            public Vector3 EntryStepDirection;
            public string TargetDisplayName;
            public double ExpiresAtSeconds;
        }

        /// <summary>
        /// 联网踩门的兜底计时。成与不成由 <see cref="CityTravelUiRoot"/> 下结论，它的等待上限从受理那一刻才起算；
        /// 这里从发请求起算，必须把受理前那一段也盖住。比它先到期，就会抢先报“没等到”，真正的失败原因到达时已无人接。
        /// </summary>
        private const double OnlineTravelFallbackSeconds =
            CityTravelRequest.TimeoutSeconds + CityTravelRequest.AcceptedHandoffBudgetSeconds;

        private readonly SeamlessPortalTriggerModel _triggerModel = new();
        private readonly CrossMapAutoNavigator _navigator = new();
        private readonly List<GameObject> _portalVisuals = new();
        private readonly Dictionary<string, ResourceRequest> _prewarmRequests = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _prewarmedTextures = new(StringComparer.Ordinal);

        private TianyongMapRuntime _runtime;
        private SeamlessSceneTransitionOverlay _overlay;
        private WorldMapEdgeStitchRuntime _edgeStitch;
        private CurrentMapDefinition _activeMapDefinition;
        private PendingLandingContext _pendingLanding;
        private uint _activeSceneId;
        private int _sessionGeneration;
        private ulong _boundPlayerId;
        private bool _transitionInFlight;
        private double _transitionInFlightUntilSeconds;
        private bool _arrivalAwaitsController;
        private uint? _arrivedPairPortalId;
        private Vector3? _lastNavigatorDestination;
        private Vector3 _lastSampledFeet;
        private double _lastSampledTimeSeconds;
        private bool _hasSampledFeet;
        private static Texture2D _sharedRingTexture;

        public CrossMapAutoNavigator Navigator => _navigator;
        public bool IsCrossMapNavigating => _navigator.IsActive;

        private void OnEnable() => UiText.LanguageChanged += HandleLanguageChanged;

        private void OnDisable() => UiText.LanguageChanged -= HandleLanguageChanged;

        // 路牌和寻路条是拼好的整句，切换语种后按新语种重画。
        private void HandleLanguageChanged(string _)
        {
            if (_activeSceneId != 0u)
                RebuildPortalVisuals(WorldPortalCatalog.Graph.GetOutgoingPortals(_activeSceneId));
            HandleNavigatorStateChanged(_navigator.State, _navigator.CurrentPlan, _navigator.CurrentStepIndex);
        }

        public void Initialize(TianyongMapRuntime runtime)
        {
            if (_runtime == runtime) return;
            _runtime = runtime;
            _overlay = GetComponent<SeamlessSceneTransitionOverlay>();
            if (_overlay == null) _overlay = gameObject.AddComponent<SeamlessSceneTransitionOverlay>();
            _overlay.Initialize(() => CancelCrossMapNavigation(CrossMapNavEndReason.ManualOverride));
            _edgeStitch = GetComponent<WorldMapEdgeStitchRuntime>();
            if (_edgeStitch == null) _edgeStitch = gameObject.AddComponent<WorldMapEdgeStitchRuntime>();

            _navigator.WalkDestinationRequested -= HandleWalkDestinationRequested;
            _navigator.PortalTransitionRequested -= HandleNavigatorPortalTransition;
            _navigator.StateChanged -= HandleNavigatorStateChanged;
            _navigator.JourneyEnded -= HandleNavigatorJourneyEnded;

            _navigator.WalkDestinationRequested += HandleWalkDestinationRequested;
            _navigator.PortalTransitionRequested += HandleNavigatorPortalTransition;
            _navigator.StateChanged += HandleNavigatorStateChanged;
            _navigator.JourneyEnded += HandleNavigatorJourneyEnded;
        }

        public void OnSessionReset(ulong playerId)
        {
            _sessionGeneration++;
            _boundPlayerId = playerId;
            _pendingLanding = null;
            _activeMapDefinition = null;
            _transitionInFlight = false;
            _arrivalAwaitsController = false;
            _lastNavigatorDestination = null;
            _hasSampledFeet = false;
            _triggerModel.Reset();
            _navigator.Cancel(CrossMapNavEndReason.Disconnected);
            _edgeStitch?.ClearAll();
            _runtime?.CameraRig?.ClearEdgeCrossingPan();
            _overlay?.CancelVeilImmediate();
            _overlay?.SetCrossMapNavigationBanner(false);
            ClearPortalVisuals();
        }

        /// <summary>
        /// 仅在世界地图远距直传（非边沿步行过界）前抓取清晰淡出帧；
        /// 正在走世界空间双图边沿无缝过界时绝不触发全屏遮罩，保持双图实景连续。
        /// </summary>
        public void CaptureBeforeDirectSceneSwap(Camera worldCamera, uint targetSceneConfigId = 0u)
        {
            if (_overlay == null || _overlay.IsVeilActive || worldCamera == null) return;
            if (_pendingLanding != null &&
                (targetSceneConfigId == 0u || _pendingLanding.TargetSceneId == targetSceneConfigId) &&
                Time.realtimeSinceStartupAsDouble <= _pendingLanding.ExpiresAtSeconds)
            {
                return;
            }
            _overlay.BeginAlgorithmicTransition(worldCamera, "North", DouyinTransitionStyle.RadialZoomThrough);
        }

        /// <summary>
        /// 在 <see cref="TianyongMapRuntime"/> 装好新地图后调用。<paramref name="controller"/> 为 null 表示自身角色还没到
        /// （联网换图的常态），与站位有关的收尾留给 <see cref="OnLocalControllerReady"/>。
        /// </summary>
        public void OnMapReady(uint sceneConfigId, CurrentMapDefinition definition, TianyongPlayerController controller, ulong playerId)
        {
            _boundPlayerId = playerId;
            _activeSceneId = sceneConfigId;
            _activeMapDefinition = definition;
            _transitionInFlight = false;
            _lastNavigatorDestination = null;
            _edgeStitch?.ClearAll();
            _runtime?.CameraRig?.ClearEdgeCrossingPan();

            double now = Time.realtimeSinceStartupAsDouble;
            _arrivedPairPortalId = null;
            string arrivalBannerSubtitle = null;
            var graph = WorldPortalCatalog.Graph;
            var outgoing = graph != null ? graph.GetOutgoingPortals(sceneConfigId) : Array.Empty<WorldPortalEdge>();

            // 仅在真正触发过门切图时启动 3D 双图边沿平滑过渡（平时在图内逛地图绝不提前显示另一张图）：
            // 1. 首帧同步把刚离开的旧地图摆在新地图对应边沿外侧，SeamReveal=0（100% 旧图零跳变）；
            // 2. 镜头从旧图重基准位置平滑跨过 13m 清晰双边羽化带滑入新图正常范围（~0.62s–0.88s）；
            // 3. 到达新图正常范围后立即销毁旧图底图，恢复 100% 纯净新图。
            if (_pendingLanding != null &&
                _pendingLanding.TargetSceneId == sceneConfigId &&
                now <= _pendingLanding.ExpiresAtSeconds)
            {
                var ctx = _pendingLanding;
                _pendingLanding = null;
                _arrivedPairPortalId = ctx.PairPortalId;
                arrivalBannerSubtitle = UiText.Format(UiTextIds.WORLD_TIANYONG_0040, ctx.TargetDisplayName);
                var entryDir = ctx.EntryStepDirection;

                bool trailingMounted = false;
                if (_edgeStitch != null && definition != null && ctx.PreviousMapDefinition != null &&
                    graph != null && ctx.PairPortalId != 0u &&
                    graph.TryGetPortal(ctx.PairPortalId, out var returnPortal))
                {
                    trailingMounted = _edgeStitch.BeginCrossingTransition(
                        returnPortal, ctx.ForwardPortal, definition, ctx.PreviousMapDefinition, definition.Appearance);
                }

                // 优先采用精确重基准后的连续落点（防止玩家迈过边界被拉回），不可走时退回安全落点
                Vector3 desiredLanding = ctx.LandingFeet;
                if (controller != null && !controller.ServerDriven && controller.ActiveNavigation != null)
                {
                    var (rx, rz) = AdjacentMapEdgeStitchModel.RebaseWorldPosition(
                        ctx.PlayerFeetAtCrossing.x, ctx.PlayerFeetAtCrossing.z,
                        ctx.StitchPlacement.DeltaX, ctx.StitchPlacement.DeltaZ);
                    var rebasedFeet = new Vector3((float)rx, 0f, (float)rz);
                    if (controller.ActiveNavigation.IsWalkable(rebasedFeet))
                    {
                        desiredLanding = rebasedFeet;
                    }
                    else if (controller.ActiveNavigation.TryFindNearestWalkable(rebasedFeet, out var nearest) &&
                             (nearest - rebasedFeet).sqrMagnitude <= 36f)
                    {
                        desiredLanding = nearest;
                    }

                    if (controller.ActiveNavigation.IsWalkable(desiredLanding))
                    {
                        controller.WarpTo(desiredLanding);
                        controller.ReportPositionToServer();

                        // 沿行进方向自然续步走进新地图（并顺势走出返程门滞回圈），像在同一个场景中直接跨过路口
                        if (!_navigator.IsActive && entryDir.sqrMagnitude > 0.01f)
                        {
                            var continueTarget = desiredLanding + entryDir.normalized * 5.2f;
                            if (controller.ActiveNavigation.IsWalkable(continueTarget))
                                controller.SetDestination(continueTarget);
                            else if (controller.ActiveNavigation.IsWalkable(ctx.LandingFeet))
                                controller.SetDestination(ctx.LandingFeet);
                        }
                    }
                }

                // 仅在旧图成功挂到边沿外侧时启动跨界滑镜，平时绝不放开地图边界
                if (trailingMounted && _runtime?.CameraRig != null)
                {
                    var (fx, fz) = AdjacentMapEdgeStitchModel.RebaseWorldPosition(
                        ctx.CameraFocusAtCrossing.x, ctx.CameraFocusAtCrossing.z,
                        ctx.StitchPlacement.DeltaX, ctx.StitchPlacement.DeltaZ);
                    var rebasedFocus = new Vector3((float)fx, 0f, (float)fz);
                    double glideDist = Vector3.Distance(rebasedFocus, _runtime.CameraRig.Focus);
                    float duration = AdjacentMapEdgeStitchModel.ComputeCrossingDurationSeconds(glideDist);
                    _runtime.CameraRig.BeginEdgeCrossingPan(rebasedFocus, ctx.CameraZoomAtCrossing, duration);
                }
                else if (trailingMounted)
                {
                    // 无相机句柄时不滞留旧图拼接
                    _edgeStitch?.ClearAll();
                }
            }
            else if (_pendingLanding != null && (controller == null || now > _pendingLanding.ExpiresAtSeconds))
            {
                // 服务端把人送进了别的图（或原图重进）：这次过门已经了结，留着会让之后直达那张图时误当成跨过了边沿。
                // 控制器还在手上的是原图自己刷新景色，不算。
                _pendingLanding = null;
            }

            RebuildPortalVisuals(outgoing);

            string friendlyName = WorldPortalCatalog.ResolveFriendlyName(sceneConfigId, definition?.Name ?? "");
            var region = graph?.FindRegionForScene(sceneConfigId);
            if (string.IsNullOrEmpty(arrivalBannerSubtitle) && region != null)
                arrivalBannerSubtitle = WorldPortalCatalog.ResolveRegionName(region) + " · " + WorldPortalCatalog.ResolveRegionSubtitle(region);
            _overlay?.CompleteAlgorithmicTransition(friendlyName, arrivalBannerSubtitle);

            _arrivalAwaitsController = controller == null;
            if (_arrivalAwaitsController)
            {
                // 上一张图的出口不能留到人到位之后再判。
                _triggerModel.Reset();
                _hasSampledFeet = false;
            }
            else SettleArrival(controller);
        }

        /// <summary>
        /// 自身角色的控制器绑好后调用，补做 <see cref="OnMapReady"/> 时还做不了的收尾。每次到站只做一次：
        /// 同一张图里角色重建不算到站，不能白白吃掉跨图寻路的重规划次数。
        /// </summary>
        public void OnLocalControllerReady(TianyongPlayerController controller)
        {
            if (_arrivalAwaitsController && controller != null) SettleArrival(controller);
        }

        /// <summary>按玩家在新图里的真实站位武装出口（人就站在圈里时先不触发），并让进行中的跨图寻路接着走下一段。</summary>
        private void SettleArrival(TianyongPlayerController controller)
        {
            _arrivalAwaitsController = false;
            var feet = controller.FeetPosition;
            _hasSampledFeet = true;
            _lastSampledFeet = feet;
            _lastSampledTimeSeconds = Time.realtimeSinceStartupAsDouble;
            _triggerModel.OnSceneEntered(
                _activeSceneId,
                feet.x,
                feet.z,
                _lastSampledTimeSeconds,
                WorldPortalCatalog.Graph.GetOutgoingPortals(_activeSceneId),
                _arrivedPairPortalId);
            _navigator.OnSceneEntered(_boundPlayerId, _sessionGeneration, _activeSceneId, feet.x, feet.z);
        }

        /// <summary>地图卸下后没有出口可踩、没有路可走：在途切图与跨图寻路一并收掉，不让提示条挂在空场景上。</summary>
        public void OnMapUnloaded()
        {
            _edgeStitch?.ClearAll();
            _runtime?.CameraRig?.ClearEdgeCrossingPan();
            _activeMapDefinition = null;
            ClearPortalVisuals();
            _activeSceneId = 0u;
            _arrivalAwaitsController = false;
            _transitionInFlight = false;
            _pendingLanding = null;
            _navigator.Cancel(CrossMapNavEndReason.TransitionFailed);
        }

        /// <summary>启动从当前地图到任意目标小地图的无缝跨图自动寻路（Dijkstra 最短总耗时）。</summary>
        public bool StartCrossMapAutoNavigate(uint targetSceneId, out string error, Vector3? targetUnityPos = null)
        {
            error = "";
            if (_runtime == null || _activeSceneId == 0u)
            {
                error = UiText.Get(UiTextIds.WORLD_TIANYONG_0041);
                return false;
            }
            var controller = _runtime.LocalPlayerController;
            if (controller == null)
            {
                error = UiText.Get(UiTextIds.WORLD_TIANYONG_0042);
                return false;
            }
            if (controller.ServerDriven)
            {
                error = UiText.Get(UiTextIds.WORLD_TIANYONG_0043);
                return false;
            }
            if (IsCombatOrOverlayBlocking())
            {
                error = UiText.Get(UiTextIds.WORLD_TIANYONG_0044);
                return false;
            }

            var graph = WorldPortalCatalog.Graph;
            var feet = controller.FeetPosition;
            bool started = _navigator.StartJourney(
                graph,
                _boundPlayerId,
                _sessionGeneration,
                _activeSceneId,
                feet.x,
                feet.z,
                targetSceneId,
                targetUnityPos.HasValue ? targetUnityPos.Value.x : (double?)null,
                targetUnityPos.HasValue ? targetUnityPos.Value.z : (double?)null,
                useShortestTime: true,
                edgeFilter: IsEdgeOpenForCurrentSession);

            if (!started)
            {
                error = UiText.Get(UiTextIds.WORLD_TIANYONG_0045);
                return false;
            }
            return true;
        }

        public void CancelCrossMapNavigation(CrossMapNavEndReason reason)
        {
            _lastNavigatorDestination = null;
            _navigator.Cancel(reason);
        }

        /// <summary>
        /// 踩门切图没成（请求没发出去、服务端拒绝、受理后补推失败提示、等不到入场通知）：立刻收场，跨图寻路随之结束，
        /// 不等交接预算到期。人还站在触发圈里，所以这个出口要走出去再回来才重新触发。
        /// <paramref name="reason"/> 飘字告诉玩家；空串不飘（没有原因可说）。没有在途切图时什么都不做。
        /// </summary>
        public void OnPortalTravelFailed(string reason)
        {
            if (!_transitionInFlight && _pendingLanding == null) return;
            _triggerModel.SuppressUntilExit(_pendingLanding?.ForwardPortal.PortalId ?? 0u);
            _transitionInFlight = false;
            _pendingLanding = null;
            _overlay?.CancelVeilImmediate();
            _navigator.OnTransitionFailed();
            UiDomainEvents.PublishToast(reason, isError: true);
        }

        /// <summary>在 LateUpdate 相机步进后同帧同步边沿羽化进度，零 1 帧滞后，结束瞬间立即卸载旧图。</summary>
        public void SyncEdgeCrossingVisuals()
        {
            if (_edgeStitch == null || !_edgeStitch.IsTransitionActive) return;
            var camRig = _runtime?.CameraRig;
            float progress = (camRig != null && camRig.IsEdgeCrossingPanActive)
                ? camRig.EdgeCrossingPanProgress
                : 1f;
            _edgeStitch.UpdateCrossingProgress(progress);
        }

        public void TickRuntime(TianyongPlayerController controller, GameClient client)
        {
            if (_activeSceneId == 0u) return;
            SyncPortalVisualVisibility(!(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false));
            if (controller == null) return;
            UpdateCompletedPrewarms();

            double now = Time.realtimeSinceStartupAsDouble;
            if (_transitionInFlight && now >= _transitionInFlightUntilSeconds)
                OnPortalTravelFailed(UiText.Get(UiTextIds.UI_GAMEPLAY_1107));

            bool blocked = controller.ServerDriven || IsCombatOrOverlayBlocking();
            if (_navigator.IsActive)
            {
                if (controller.ServerDriven)
                {
                    _navigator.Cancel(CrossMapNavEndReason.TeamFollowActive);
                    return;
                }
                if (IsCombatOrOverlayBlocking())
                {
                    _navigator.Cancel(CrossMapNavEndReason.BattleStarted);
                    return;
                }
                // 玩家手动点击其他位置或按方向键打断自动寻路
                if (IsNavigatorWalking)
                {
                    if (HasManualDirectionInput() || DidPlayerOverrideDestination(controller))
                    {
                        _navigator.Cancel(CrossMapNavEndReason.ManualOverride);
                        return;
                    }
                }
            }

            var feet = controller.FeetPosition;
            double velX = 0d;
            double velZ = 0d;
            if (_hasSampledFeet)
            {
                double dt = now - _lastSampledTimeSeconds;
                if (dt > 0.005d && dt < 0.5d)
                {
                    velX = (feet.x - _lastSampledFeet.x) / dt;
                    velZ = (feet.z - _lastSampledFeet.z) / dt;
                }
            }
            _lastSampledFeet = feet;
            _lastSampledTimeSeconds = now;
            _hasSampledFeet = true;

            bool canAutoTrigger = !blocked && !_transitionInFlight && !GameplayInputGate.IsPointerBlocked;
            var eval = _triggerModel.Evaluate(feet.x, feet.z, now, canAutoTrigger, IsEdgeOpenForCurrentSession);

            var graph = WorldPortalCatalog.Graph;
            var outgoing = graph != null ? graph.GetOutgoingPortals(_activeSceneId) : Array.Empty<WorldPortalEdge>();

            uint predictedPortalId = graph != null
                ? DouyinTransitionCurveModel.EvaluatePredictivePrewarm(
                    feet.x, feet.z, velX, velZ, outgoing, IsEdgeOpenForCurrentSession)
                : 0u;
            uint prefetchPortalId = predictedPortalId != 0u ? predictedPortalId : eval.PrefetchPortalId;
            if (prefetchPortalId != 0u && graph != null && graph.TryGetPortal(prefetchPortalId, out var prefetchEdge))
            {
                PrewarmTargetMapAsync(prefetchEdge.ToSceneId);
            }

            if (_navigator.IsActive)
            {
                _navigator.Tick(_boundPlayerId, _sessionGeneration, _activeSceneId, feet.x, feet.z);
                // 还没走到，路却没了（反复受阻、服务端连续纠偏、沉默状态都会清掉路径）：如实结束，不让提示条一直挂着。
                if (IsNavigatorWalking && !controller.PathDestination.HasValue)
                {
                    _navigator.Cancel(CrossMapNavEndReason.Unreachable);
                    UiDomainEvents.PublishToast(UiText.Get(UiTextIds.WORLD_TIANYONG_0045), isError: true);
                }
                return;
            }

            if (eval.ShouldTrigger && WorldPortalCatalog.Graph.TryGetPortal(eval.TriggerPortalId, out var triggerEdge))
            {
                // A route across a portal is not a request to leave the map.
                if (controller.PathDestination is Vector3 destination)
                {
                    double dx = destination.x - triggerEdge.FromUnityX;
                    double dz = destination.z - triggerEdge.FromUnityZ;
                    if (dx * dx + dz * dz > triggerEdge.TriggerRadiusMeters * triggerEdge.TriggerRadiusMeters) return;
                }
                TriggerSeamlessPortalTransition(triggerEdge, client);
            }
        }

        private void HandleWalkDestinationRequested(uint sceneId, double targetX, double targetZ)
        {
            if (sceneId != _activeSceneId || _runtime == null) return;
            var controller = _runtime.LocalPlayerController;
            if (controller == null || controller.ServerDriven) return;
            var dest = new Vector3((float)targetX, 0f, (float)targetZ);
            _lastNavigatorDestination = dest;
            controller.SetDestination(dest);
        }

        private void HandleNavigatorPortalTransition(WorldPortalEdge edge)
        {
            TriggerSeamlessPortalTransition(edge, _runtime?.BoundClient);
        }

        private void HandleNavigatorStateChanged(CrossMapNavState state, CrossMapRoutePlan plan, int stepIndex)
        {
            if (_overlay == null) return;
            if (state == CrossMapNavState.Idle || plan == null)
            {
                _overlay.SetCrossMapNavigationBanner(false);
                return;
            }

            string targetName = WorldPortalCatalog.ResolveFriendlyName(plan.TargetSceneId, plan.TargetSceneId.ToString());
            if (stepIndex >= 0 && stepIndex < plan.Steps.Count)
            {
                var step = plan.Steps[stepIndex];
                string nextName = WorldPortalCatalog.ResolveFriendlyName(step.ToSceneId, step.ToSceneId.ToString());
                _overlay.SetCrossMapNavigationBanner(
                    true,
                    UiText.Format(UiTextIds.WORLD_TIANYONG_0046, targetName, nextName, stepIndex + 1, plan.Steps.Count));
            }
            else
            {
                _overlay.SetCrossMapNavigationBanner(true, UiText.Format(UiTextIds.WORLD_TIANYONG_0047, targetName));
            }
        }

        private void HandleNavigatorJourneyEnded(CrossMapNavEndReason reason, uint targetSceneId)
        {
            _lastNavigatorDestination = null;
            _overlay?.SetCrossMapNavigationBanner(false);
        }

        private void TriggerSeamlessPortalTransition(WorldPortalEdge edge, GameClient client)
        {
            if (_transitionInFlight) return;
            var targetDef = CurrentMapCatalog.FindForOnline(edge.ToSceneId) ?? CurrentMapCatalog.Find(edge.ToSceneId);
            if (targetDef == null) return;

            PrewarmTargetMapAsync(edge.ToSceneId);

            string targetName = WorldPortalCatalog.ResolveFriendlyName(edge.ToSceneId, targetDef.Name);
            var graph = WorldPortalCatalog.Graph;
            WorldPortalEdge? reverseEdge = null;
            if (graph != null && edge.PairPortalId != 0u && graph.TryGetPortal(edge.PairPortalId, out var rev))
                reverseEdge = rev;
            WorldRect2D? activeRect = _activeMapDefinition != null
                ? new WorldRect2D(_activeMapDefinition.WorldRect.xMin, _activeMapDefinition.WorldRect.yMin, _activeMapDefinition.WorldRect.width, _activeMapDefinition.WorldRect.height)
                : (WorldRect2D?)null;
            var targetVariant = targetDef.ForAppearance(ResolvePreferredAppearance(targetDef, _runtime?.Appearance)) ?? targetDef;
            var neighborRect = new WorldRect2D(targetVariant.WorldRect.xMin, targetVariant.WorldRect.yMin, targetVariant.WorldRect.width, targetVariant.WorldRect.height);
            var placement = AdjacentMapEdgeStitchModel.ComputePlacement(edge, reverseEdge, activeRect, neighborRect);

            var controller = _runtime?.LocalPlayerController;
            var camRig = _runtime?.CameraRig;
            var playerFeet = controller != null ? controller.FeetPosition : new Vector3((float)edge.FromUnityX, 0f, (float)edge.FromUnityZ);
            var camFocus = camRig != null ? camRig.Focus : playerFeet;
            float camZoom = camRig?.RenderCamera != null ? camRig.RenderCamera.orthographicSize : (camRig?.RequestedZoom ?? 24f);

            _pendingLanding = new PendingLandingContext
            {
                SourceSceneId = _activeSceneId,
                TargetSceneId = edge.ToSceneId,
                PairPortalId = edge.PairPortalId,
                ForwardPortal = edge,
                StitchPlacement = placement,
                PreviousMapDefinition = _activeMapDefinition,
                PlayerFeetAtCrossing = playerFeet,
                CameraFocusAtCrossing = camFocus,
                CameraZoomAtCrossing = camZoom,
                LandingFeet = new Vector3((float)edge.ToLandingUnityX, 0f, (float)edge.ToLandingUnityZ),
                EntryStepDirection = DirectionToInwardVector(edge.EntryDirection),
                TargetDisplayName = targetName,
                ExpiresAtSeconds = Time.realtimeSinceStartupAsDouble + OnlineTravelFallbackSeconds,
            };

            _transitionInFlight = true;
            _transitionInFlightUntilSeconds = Time.realtimeSinceStartupAsDouble + 12d;
            // 边沿过界走世界空间真双图无缝拼接，绝不启用全屏模糊/马赛克遮罩！

            // 联网态：经 CityTravelUiRoot 复用正式 EnterScene 权威切图（不弹阻塞大地图窗）。
            // 请求没被接受就是没成，绝不能落到下面的本地热切：那样画面换了图，服务端却还把人留在原图。
            if (client != null && client.InGame)
            {
                string blockedReason = UiText.Get(UiTextIds.UI_GAMEPLAY_1120);
                if (CityTravelUiRoot.Instance != null && CityTravelUiRoot.Instance.RequestSeamlessPortalTravel(
                        edge.ToSceneId, ResolvePreferredAppearance(targetDef, _runtime?.Appearance), out blockedReason))
                {
                    _transitionInFlightUntilSeconds = Time.realtimeSinceStartupAsDouble + OnlineTravelFallbackSeconds;
                    return;
                }
                OnPortalTravelFailed(blockedReason);
                return;
            }

            // 离线/本地预览态：直接在 TianyongMapRuntime 上无缝热切目标地图
            if (_runtime != null && _runtime.TrySeamlessLocalTransition(edge.ToSceneId))
            {
                return;
            }

            OnPortalTravelFailed("");
        }

        private void PrewarmTargetMapAsync(uint targetSceneId)
        {
            var target = CurrentMapCatalog.FindForOnline(targetSceneId) ?? CurrentMapCatalog.Find(targetSceneId);
            if (target == null) return;
            string appearance = ResolvePreferredAppearance(target, _runtime?.Appearance);
            var variant = target.ForAppearance(appearance) ?? target;
            string path = variant.TexturePath;
            if (string.IsNullOrEmpty(path) || _prewarmedTextures.ContainsKey(path) || _prewarmRequests.ContainsKey(path))
                return;
            // 控制同时在途预热缓存数量，兼顾 WebGL2 显存护栏
            if (_prewarmedTextures.Count >= 4)
            {
                _prewarmedTextures.Clear();
            }
            var req = Resources.LoadAsync<Texture2D>(path);
            if (req != null) _prewarmRequests[path] = req;
        }

        private void UpdateCompletedPrewarms()
        {
            if (_prewarmRequests.Count == 0) return;
            List<string> done = null;
            foreach (var kv in _prewarmRequests)
            {
                if (!kv.Value.isDone) continue;
                done ??= new List<string>();
                done.Add(kv.Key);
                if (kv.Value.asset is Texture2D tex)
                    _prewarmedTextures[kv.Key] = tex;
            }
            if (done != null)
                for (int i = 0; i < done.Count; ++i) _prewarmRequests.Remove(done[i]);
        }

        private void RebuildPortalVisuals(IReadOnlyList<WorldPortalEdge> outgoing)
        {
            ClearPortalVisuals();
            if (outgoing == null || outgoing.Count == 0) return;

            var ringTex = EnsureRingTexture();
            var ringSprite = Sprite.Create(
                ringTex,
                new Rect(0f, 0f, ringTex.width, ringTex.height),
                new Vector2(0.5f, 0.5f),
                64f);

            for (int i = 0; i < outgoing.Count; ++i)
            {
                var edge = outgoing[i];
                if (!IsEdgeOpenForCurrentSession(edge)) continue;

                var root = new GameObject($"ScenePortal_{edge.PortalId}_To_{edge.ToSceneId}");
                root.transform.SetParent(transform, false);
                root.transform.position = new Vector3((float)edge.FromUnityX, 0.06f, (float)edge.FromUnityZ);

                var ringGo = new GameObject("PortalAuraRing");
                ringGo.transform.SetParent(root.transform, false);
                ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                float diameter = Mathf.Max(3.6f, edge.TriggerRadiusMeters * 1.65f);
                ringGo.transform.localScale = new Vector3(diameter, diameter, 1f);
                var sr = ringGo.AddComponent<SpriteRenderer>();
                sr.sprite = ringSprite;
                sr.color = PortalKindColor(edge.PortalKind);
                sr.sortingOrder = 5;

                // 轻雅方向路牌文字
                var labelGo = new GameObject("PortalSignLabel");
                labelGo.transform.SetParent(root.transform, false);
                labelGo.transform.localPosition = new Vector3(0f, 0.6f, 0.8f);
                labelGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var tmp = labelGo.AddComponent<TextMeshPro>();
                tmp.text = UiText.Format(UiTextIds.WORLD_TIANYONG_0048,
                    WorldPortalCatalog.ResolveFriendlyName(edge.ToSceneId, edge.ToSceneId.ToString()));
                tmp.fontSize = 11f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = new Color(1f, 0.96f, 0.82f, 0.95f);
                QdaoUguiTheme.ApplyWorldTextStyle(tmp, 0.22f, new Color(0.08f, 0.22f, 0.17f, 0.92f));
                tmp.sortingOrder = 15;

                root.SetActive(!(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false));
                _portalVisuals.Add(root);
            }
        }

        private void SyncPortalVisualVisibility(bool visible)
        {
            for (int i = 0; i < _portalVisuals.Count; ++i)
            {
                var visual = _portalVisuals[i];
                if (visual != null && visual.activeSelf != visible)
                    visual.SetActive(visible);
            }
        }

        private void ClearPortalVisuals()
        {
            for (int i = 0; i < _portalVisuals.Count; ++i)
            {
                if (_portalVisuals[i] == null) continue;
                if (Application.isPlaying) Destroy(_portalVisuals[i]);
                else DestroyImmediate(_portalVisuals[i]);
            }
            _portalVisuals.Clear();
        }

        private bool IsEdgeOpenForCurrentSession(WorldPortalEdge edge)
        {
            if (!edge.Enabled) return false;
            return CurrentMapCatalog.FindForOnline(edge.ToSceneId) != null;
        }

        private bool IsNavigatorWalking =>
            _navigator.State == CrossMapNavState.WalkingToPortal ||
            _navigator.State == CrossMapNavState.WalkingToFinalTarget;

        private bool DidPlayerOverrideDestination(TianyongPlayerController controller)
        {
            if (!_lastNavigatorDestination.HasValue || !controller.PathDestination.HasValue) return false;
            var current = controller.PathDestination.Value;
            var expected = _lastNavigatorDestination.Value;
            float dx = current.x - expected.x;
            float dz = current.z - expected.z;
            return (dx * dx + dz * dz) > 16f;
        }

        private static bool HasManualDirectionInput()
        {
            if (GameplayInputGate.IsKeyboardBlocked) return false;
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed ||
                kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed))
                return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.1f)
                return true;
#endif
            return false;
        }

        private bool IsCombatOrOverlayBlocking()
        {
            if (BattleUiRoot.Instance?.IsBattleLayerVisible == true) return true;
            var game = _runtime?.BoundClient;
            if (game?.Battle != null && game.Battle.Phase != BattlePhase.None) return true;
            if (game?.Spectate != null && game.Spectate.Phase != SpectatePhase.None) return true;
            return false;
        }

        private static string ResolvePreferredAppearance(CurrentMapDefinition def, string preferred)
        {
            if (!string.IsNullOrEmpty(preferred) && def.ForAppearance(preferred) != null) return preferred;
            return def.Appearance ?? "spring";
        }

        private static Vector3 DirectionToInwardVector(string entryDirection)
        {
            // EntryDirection 是到达图的门所在方位，往图内走的方向正好相反
            return entryDirection switch
            {
                "North" => new Vector3(0f, 0f, -1f),
                "South" => new Vector3(0f, 0f, 1f),
                "East" => new Vector3(-1f, 0f, 0f),
                "West" => new Vector3(1f, 0f, 0f),
                "Northeast" => new Vector3(-0.707f, 0f, -0.707f),
                "Northwest" => new Vector3(0.707f, 0f, -0.707f),
                "Southeast" => new Vector3(-0.707f, 0f, 0.707f),
                "Southwest" => new Vector3(0.707f, 0f, 0.707f),
                _ => Vector3.zero,
            };
        }

        private static Color PortalKindColor(int portalKind) => portalKind switch
        {
            2 => new Color(0.32f, 0.84f, 0.95f, 0.78f), // 渡口海路：碧青流光
            3 => new Color(0.84f, 0.62f, 0.96f, 0.78f), // 地宫古窟：灵紫微光
            4 => new Color(0.98f, 0.92f, 0.66f, 0.82f), // 云坛雪峰：金玉仙光
            _ => new Color(0.45f, 0.94f, 0.72f, 0.78f), // 官道陆路：翠玉柔光
        };

        private static Texture2D EnsureRingTexture()
        {
            if (_sharedRingTexture != null) return _sharedRingTexture;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.085f, 2f));
                    float innerRing = Mathf.Exp(-Mathf.Pow((r - 0.56f) / 0.07f, 2f)) * 0.55f;
                    float softCore = r < 0.78f ? (1f - r / 0.78f) * 0.16f : 0f;
                    float a = Mathf.Clamp01(outerRing + innerRing + softCore);
                    byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 250, 232, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _sharedRingTexture = tex;
            return _sharedRingTexture;
        }

        private void OnDestroy()
        {
            _navigator.WalkDestinationRequested -= HandleWalkDestinationRequested;
            _navigator.PortalTransitionRequested -= HandleNavigatorPortalTransition;
            _navigator.StateChanged -= HandleNavigatorStateChanged;
            _navigator.JourneyEnded -= HandleNavigatorJourneyEnded;
            ClearPortalVisuals();
        }
    }
}
