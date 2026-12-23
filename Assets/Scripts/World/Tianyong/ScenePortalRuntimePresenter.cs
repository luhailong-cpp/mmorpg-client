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
    ///    组队跟随或断线立即干净停止。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScenePortalRuntimePresenter : MonoBehaviour
    {
        private sealed class PendingLandingContext
        {
            public uint TargetSceneId;
            public uint PairPortalId;
            public Vector3 LandingFeet;
            public Vector3 EntryStepDirection;
            public DouyinTransitionStyle TransitionStyle;
            public string TargetDisplayName;
            public double ExpiresAtSeconds;
        }

        private readonly SeamlessPortalTriggerModel _triggerModel = new();
        private readonly CrossMapAutoNavigator _navigator = new();
        private readonly List<GameObject> _portalVisuals = new();
        private readonly Dictionary<string, ResourceRequest> _prewarmRequests = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Texture2D> _prewarmedTextures = new(StringComparer.Ordinal);

        private TianyongMapRuntime _runtime;
        private SeamlessSceneTransitionOverlay _overlay;
        private PendingLandingContext _pendingLanding;
        private uint _activeSceneId;
        private int _sessionGeneration;
        private ulong _boundPlayerId;
        private bool _transitionInFlight;
        private double _transitionInFlightUntilSeconds;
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
            _transitionInFlight = false;
            _lastNavigatorDestination = null;
            _hasSampledFeet = false;
            _triggerModel.Reset();
            _navigator.Cancel(CrossMapNavEndReason.Disconnected);
            _overlay?.CancelVeilImmediate();
            _overlay?.SetCrossMapNavigationBanner(false);
            ClearPortalVisuals();
        }

        /// <summary>供 <see cref="TianyongMapRuntime"/> 在世界地图直传切图前截取旧场景画面，避免任何跨图闪切。</summary>
        public void CaptureBeforeDirectSceneSwap(Camera worldCamera)
        {
            if (_overlay == null || _overlay.IsVeilActive || worldCamera == null) return;
            _overlay.BeginAlgorithmicTransition(worldCamera, "North", DouyinTransitionStyle.RadialZoomThrough);
        }

        /// <summary>在 <see cref="TianyongMapRuntime"/> 完成新地图安装与控制器绑定后调用。</summary>
        public void OnMapReady(uint sceneConfigId, CurrentMapDefinition definition, TianyongPlayerController controller, ulong playerId)
        {
            _boundPlayerId = playerId;
            _activeSceneId = sceneConfigId;
            _transitionInFlight = false;
            _lastNavigatorDestination = null;

            double now = Time.realtimeSinceStartupAsDouble;
            uint? arrivedPairPortalId = null;
            string arrivalBannerSubtitle = null;
            Vector3 landedFeet = controller != null ? controller.FeetPosition : (definition?.Spawn ?? Vector3.zero);

            // 若本次切图由出口传送触发且目标图匹配，应用对称入口安全落点、镜头同向惯性滑入与入图延续步
            if (_pendingLanding != null &&
                _pendingLanding.TargetSceneId == sceneConfigId &&
                now <= _pendingLanding.ExpiresAtSeconds)
            {
                arrivedPairPortalId = _pendingLanding.PairPortalId;
                arrivalBannerSubtitle = UiText.Format(UiTextIds.WORLD_TIANYONG_0040, _pendingLanding.TargetDisplayName);
                var landingStyle = _pendingLanding.TransitionStyle;
                var entryDir = _pendingLanding.EntryStepDirection;

                if (controller != null && !controller.ServerDriven &&
                    controller.ActiveNavigation != null &&
                    controller.ActiveNavigation.IsWalkable(_pendingLanding.LandingFeet))
                {
                    controller.WarpTo(_pendingLanding.LandingFeet);
                    controller.ReportPositionToServer();
                    landedFeet = _pendingLanding.LandingFeet;

                    // 仅在非跨图续跑状态下沿入图方向自然迈出 2.8m，延续走路动势
                    if (!_navigator.IsActive && entryDir.sqrMagnitude > 0.01f)
                    {
                        var glideTarget = landedFeet + entryDir * 2.8f;
                        if (controller.ActiveNavigation.IsWalkable(glideTarget))
                            controller.SetDestination(glideTarget);
                    }
                }

                // 同步启动新图镜头惯性滑入：与抖音式 GPU 着色器推镜完全同频（0.62s/0.72s 后归零回 1:1 线性跟镜）
                float glideDuration = DouyinTransitionCurveModel.DefaultDurationSeconds(landingStyle);
                float zoomBoost = landingStyle == DouyinTransitionStyle.RadialZoomThrough ? 0.075f : 0.052f;
                Vector3 glideOffset = landingStyle == DouyinTransitionStyle.DirectionalFlow && entryDir.sqrMagnitude > 0.01f
                    ? -entryDir.normalized * 10.5f
                    : Vector3.zero;
                _runtime?.CameraRig?.BeginEntryGlide(glideOffset, zoomBoost, glideDuration);

                _pendingLanding = null;
            }
            else if (_pendingLanding != null && now > _pendingLanding.ExpiresAtSeconds)
            {
                _pendingLanding = null;
            }
            else if (_overlay != null && _overlay.IsVeilActive)
            {
                // 世界地图直传切图也同步柔和推镜落定
                _runtime?.CameraRig?.BeginEntryGlide(
                    Vector3.zero, 0.068f, DouyinTransitionCurveModel.DefaultRadialDurationSeconds);
            }

            _hasSampledFeet = true;
            _lastSampledFeet = landedFeet;
            _lastSampledTimeSeconds = now;

            var graph = WorldPortalCatalog.Graph;
            var outgoing = graph != null ? graph.GetOutgoingPortals(sceneConfigId) : Array.Empty<WorldPortalEdge>();
            _triggerModel.OnSceneEntered(
                sceneConfigId,
                landedFeet.x,
                landedFeet.z,
                now,
                outgoing,
                arrivedPairPortalId);

            RebuildPortalVisuals(outgoing);

            string friendlyName = WorldPortalCatalog.ResolveFriendlyName(sceneConfigId, definition?.Name ?? "");
            var region = graph?.FindRegionForScene(sceneConfigId);
            if (string.IsNullOrEmpty(arrivalBannerSubtitle) && region != null)
                arrivalBannerSubtitle = WorldPortalCatalog.ResolveRegionName(region) + " · " + WorldPortalCatalog.ResolveRegionSubtitle(region);
            _overlay?.CompleteAlgorithmicTransition(friendlyName, arrivalBannerSubtitle);

            if (_navigator.IsActive)
            {
                _navigator.OnSceneEntered(
                    _boundPlayerId,
                    _sessionGeneration,
                    sceneConfigId,
                    landedFeet.x,
                    landedFeet.z);
            }
        }

        public void OnMapUnloaded()
        {
            ClearPortalVisuals();
            _activeSceneId = 0u;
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

        public void TickRuntime(TianyongPlayerController controller, GameClient client)
        {
            if (_activeSceneId == 0u) return;
            SyncPortalVisualVisibility(!(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false));
            if (controller == null) return;
            UpdateCompletedPrewarms();

            double now = Time.realtimeSinceStartupAsDouble;
            if (_transitionInFlight && now >= _transitionInFlightUntilSeconds)
            {
                _transitionInFlight = false;
                _overlay?.CancelVeilImmediate();
                _navigator.OnTransitionFailed();
            }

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
                if (_navigator.State == CrossMapNavState.WalkingToPortal ||
                    _navigator.State == CrossMapNavState.WalkingToFinalTarget)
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

            // 类抖音方向速度预测预热：结合当前行进方向提前 28m 预测玩家将走入的出口并静默预热目标邻图
            var graph = WorldPortalCatalog.Graph;
            uint predictedPortalId = graph != null
                ? DouyinTransitionCurveModel.EvaluatePredictivePrewarm(
                    feet.x, feet.z, velX, velZ, graph.GetOutgoingPortals(_activeSceneId), IsEdgeOpenForCurrentSession)
                : 0u;
            uint prefetchPortalId = predictedPortalId != 0u ? predictedPortalId : eval.PrefetchPortalId;
            if (prefetchPortalId != 0u && graph != null && graph.TryGetPortal(prefetchPortalId, out var prefetchEdge))
            {
                PrewarmTargetMapAsync(prefetchEdge.ToSceneId);
            }

            if (_navigator.IsActive)
            {
                _navigator.Tick(_boundPlayerId, _sessionGeneration, _activeSceneId, feet.x, feet.z);
                return;
            }

            if (eval.ShouldTrigger && WorldPortalCatalog.Graph.TryGetPortal(eval.TriggerPortalId, out var triggerEdge))
            {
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
            var style = DouyinTransitionCurveModel.ResolveStyleForPortalKind(edge.PortalKind);
            _pendingLanding = new PendingLandingContext
            {
                TargetSceneId = edge.ToSceneId,
                PairPortalId = edge.PairPortalId,
                LandingFeet = new Vector3((float)edge.ToLandingUnityX, 0f, (float)edge.ToLandingUnityZ),
                EntryStepDirection = DirectionToInwardVector(edge.EntryDirection),
                TransitionStyle = style,
                TargetDisplayName = targetName,
                ExpiresAtSeconds = Time.realtimeSinceStartupAsDouble + CityTravelRequest.AcceptedHandoffBudgetSeconds,
            };

            _transitionInFlight = true;
            _transitionInFlightUntilSeconds = Time.realtimeSinceStartupAsDouble + 12d;
            // 在切换场景前截取旧地图真实相机画面，启动抖音式方向/径向 GPU 流转
            _overlay?.BeginAlgorithmicTransition(_runtime?.WorldCamera, edge.ExitDirection, style);

            // 联网态：经 CityTravelUiRoot 复用正式 EnterScene 权威切图（不弹阻塞大地图窗）
            if (client != null && client.InGame && client.IsGateReady && CityTravelUiRoot.Instance != null)
            {
                string appearance = ResolvePreferredAppearance(targetDef, _runtime?.Appearance);
                if (CityTravelUiRoot.Instance.RequestSeamlessPortalTravel(edge.ToSceneId, appearance, out _))
                {
                    _transitionInFlightUntilSeconds = Time.realtimeSinceStartupAsDouble + CityTravelRequest.AcceptedHandoffBudgetSeconds;
                    return;
                }
            }

            // 离线/本地预览态：直接在 TianyongMapRuntime 上无缝热切目标地图
            if (_runtime != null && _runtime.TrySeamlessLocalTransition(edge.ToSceneId))
            {
                return;
            }

            _transitionInFlight = false;
            _pendingLanding = null;
            _overlay?.CancelVeilImmediate();
            _navigator.OnTransitionFailed();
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
                var font = QdaoUguiTheme.ResolveFont();
                if (font != null) tmp.font = font;
                tmp.text = UiText.Format(UiTextIds.WORLD_TIANYONG_0048,
                    WorldPortalCatalog.ResolveFriendlyName(edge.ToSceneId, edge.ToSceneId.ToString()));
                tmp.fontSize = 11f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = new Color(1f, 0.96f, 0.82f, 0.95f);
                tmp.outlineWidth = 0.22f;
                tmp.outlineColor = new Color(0.08f, 0.22f, 0.17f, 0.92f);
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
