using MmorpgClient.Audio;
using MmorpgClient.Game;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.World.CurrentMaps;
using UnityEngine;

namespace MmorpgClient.World.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Binds the scene protocol to the playable Tianyong world. Scene, camera,
    /// lighting and map data are explicit dependencies so the same runtime can
    /// be hosted by the production AppRoot prefab and deterministic tests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TianyongMapRuntime : MonoBehaviour
    {
        [SerializeField] private TianyongMapConfig config;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Light directionalSun;
        [SerializeField] private TianyongTheme initialTheme = TianyongTheme.City;

        private GameClient _client;
        private TianyongMapInstance _map;
        private TianyongCameraController _cameraController;
        private ScenePortalRuntimePresenter _portalPresenter;
        private ActorView _localPlayer;
        private uint _activeSceneConfigId;
        private CurrentMapDefinition _currentMap;
        private string _appearance = "normal";

        public TianyongMapInstance Map => _map;
        public TianyongTheme Theme => TianyongTheme.City;
        public TianyongMapConfig Config => config;
        public Camera WorldCamera => worldCamera;
        internal TianyongCameraController CameraRig => _cameraController;
        public Light DirectionalSun => directionalSun;
        public uint ActiveSceneConfigId => _activeSceneConfigId;
        public GameClient BoundClient => _client;
        public TianyongPlayerController LocalPlayerController => ResolveLocalController();
        public ScenePortalRuntimePresenter PortalPresenter => _portalPresenter;
        public bool FestivalAppearance => _currentMap != null && _currentMap.Appearance != "normal";
        public string Appearance => _currentMap?.Appearance ?? "normal";
        public Vector3 CurrentSpawn => (_currentMap ?? CurrentMapCatalog.FindForOnline(1u)).Spawn;

        public void SetFestivalAppearance(bool festival)
        {
            TrySetAppearance(festival ? "spring" : "normal");
        }

        /// <summary>Only delivered formal appearances can switch; visual changes cannot replace navigation.</summary>
        public bool TrySetAppearance(string appearance)
        {
            if (_currentMap == null || !MapDeliveryContract.IsAppearance(appearance)) return false;
            var selected = FindForServerScene(_activeSceneConfigId)?.ForAppearance(appearance);
            if (selected == null) return false;
            if (selected.ContentIdentity == _currentMap.ContentIdentity) return true;
            if (_map != null && _currentMap.SharesNavigationWith(selected) && _map.TrySwitchAppearanceInPlace(selected.Appearance))
            {
                _currentMap = selected;
                _appearance = selected.Appearance;
                return true;
            }
            return TryInstallMap(selected, true, true);
        }

        public void RefreshCurrentDelivery()
        {
            if (_activeSceneConfigId == 0) return;
            CurrentMapCatalog.ReloadDeliveries();
            EnterScene(_activeSceneConfigId);
        }

        public void Initialize(GameClient client)
            => Initialize(client, worldCamera, directionalSun, config);

        public void Initialize(
            GameClient client,
            Camera camera,
            Light sun,
            TianyongMapConfig mapConfig)
        {
            Unsubscribe();
            UnloadMap();

            _client = client;
            if (_portalPresenter == null)
            {
                _portalPresenter = GetComponent<ScenePortalRuntimePresenter>();
                if (_portalPresenter == null) _portalPresenter = gameObject.AddComponent<ScenePortalRuntimePresenter>();
            }
            _portalPresenter.Initialize(this);
            _portalPresenter.OnSessionReset(_client?.PlayerId ?? 0UL);
            config = mapConfig != null ? mapConfig : config != null ? config : TianyongMapConfig.LoadDefault();
            if (config != null) initialTheme = config.InitialTheme;

            worldCamera = camera != null ? camera : worldCamera != null ? worldCamera : ResolveWorldCamera();
            directionalSun = sun != null ? sun : directionalSun != null ? directionalSun : ResolveDirectionalSun();
            _cameraController = worldCamera != null
                ? new TianyongCameraController(
                    worldCamera,
                    config != null ? config.CameraZoomMin : MapVisualScalePolicy.PcBaseZoomMin,
                    config != null ? config.CameraZoomMax : MapVisualScalePolicy.PcBaseZoomMax,
                    config != null ? config.CameraZoomDefault : MapVisualScalePolicy.PcBaseZoomDefault)
                : null;

            if (_client == null) return;
            _client.OnSceneEntered += HandleSceneEntered;
            _client.OnDisconnected += HandleDisconnected;
            _client.World.OnLocalPlayerChanged += HandleLocalPlayerChanged;

            if (_client.InGame)
            {
                EnterScene(_client.CurrentSceneConfigId);
                // Initialization may occur after the actor's one-shot spawn notification.
                if (_client.World.HasLocalPlayer &&
                    _client.World.TryGetActor(_client.World.LocalEntity, out var localPlayer))
                    HandleLocalPlayerChanged(localPlayer);
            }
        }

        public void SetTheme(TianyongTheme theme)
        {
            // Retained for callers compiled against the previous runtime. Current
            // server maps are day-only; keyboard themes cannot restore legacy maps.
        }

        private int VisibleChunkRadius => config != null ? config.VisibleChunkRadius : 3;
        private uint SceneConfigId => config != null
            ? config.SceneConfigId
            : TianyongMapDefinition.DefaultSceneConfigId;

        private void HandleSceneEntered(SceneInfoComp sceneInfo)
            => EnterScene(sceneInfo?.SceneConfigId ?? 0);

        private void HandleDisconnected()
        {
            _portalPresenter?.OnSessionReset(0UL);
            UnloadMap();
            GameAudioService.NotifyReturnToLogin();
        }

        /// <summary>离线/本地沙盒模式下的类无缝切换入口，复用正式换图原子提交链。</summary>
        public bool TrySeamlessLocalTransition(uint targetSceneConfigId)
        {
            if (targetSceneConfigId == 0u || targetSceneConfigId == _activeSceneConfigId) return false;
            var nextDef = FindForServerScene(targetSceneConfigId);
            if (nextDef == null) return false;
            EnterScene(targetSceneConfigId);
            return _activeSceneConfigId == targetSceneConfigId;
        }

        private CurrentMapDefinition FindForServerScene(uint sceneConfigId)
        {
            var installed = CurrentMapCatalog.Find(sceneConfigId);
            if (installed != null && FestivalMapLocalTestPolicy.CanUseLocalDelivery(installed, installed.Appearance,
                    Application.isEditor || Debug.isDebugBuild, System.Environment.GetCommandLineArgs(),
                    _client?.GatewayBaseUrl, _client?.AssignedGate))
                return installed;
            return CurrentMapCatalog.FindForOnline(sceneConfigId);
        }

        private void EnterScene(uint sceneConfigId)
        {
            // The current first-enter packet may omit scene_conf_id. Only the
            // configured default map accepts that compatibility value.
            if (sceneConfigId == 0) sceneConfigId = SceneConfigId;
            var nextMapDefinition = FindForServerScene(sceneConfigId);
            if (nextMapDefinition == null)
            {
                // An installed-catalog refresh is not a server scene change.
                if (_map != null && _activeSceneConfigId == sceneConfigId)
                {
                    Debug.LogError("[CurrentMap] New delivery for the active scene is not ready; keeping the current map.");
                    return;
                }
                UnloadMap();
                return;
            }
            nextMapDefinition = nextMapDefinition.ForAppearance(_appearance) ?? nextMapDefinition;

            // 先构建有效地图再替换旧地图；不能拿旧城导航继续控制新地点。
            if (_map == null || _activeSceneConfigId != sceneConfigId ||
                _currentMap.ContentIdentity != nextMapDefinition.ContentIdentity)
            {
                TryInstallMap(nextMapDefinition, _map != null && _activeSceneConfigId == sceneConfigId, false);
                return;
            }
            PrepareActiveMap();
        }

        private bool TryInstallMap(CurrentMapDefinition definition, bool preserveCurrentOnFailure, bool requireSameNavigation)
        {
            var previousMap = _map;
            var previousDefinition = _currentMap;
            var previousScene = _activeSceneConfigId;
            var previousAppearance = _appearance;
            var previousRelocated = _playerRelocated;
            var previousPlayer = _localPlayer;
            var playerObject = previousPlayer?.Go;
            var previousController = playerObject != null ? playerObject.GetComponent<TianyongPlayerController>() : null;
            var previousPosition = playerObject != null ? playerObject.transform.position : Vector3.zero;
            var previousHasTarget = previousPlayer != null && previousPlayer.HasTarget;
            var previousVelocity = previousPlayer != null ? previousPlayer.Velocity : Vector3.zero;
            float previousActorScale = _client?.World?.ActorVisualScale ?? 1f;
            System.Action restorePlayer = null;
            System.Action restoreCamera = null;
            TianyongMapInstance candidate = null;
            try
            {
                if (requireSameNavigation && !previousDefinition.SharesNavigationWith(definition))
                    throw new System.InvalidOperationException("An appearance of the same map must keep exactly the same navigation and effective bounds.");
                // 仅在非边沿步行过界的远距切图（如世界地图直传）前抓取清晰淡出帧；边沿过界由世界空间双图拼接无缝承接
                if (previousMap != null && previousScene != 0u && previousScene != definition.SceneConfigId)
                    _portalPresenter?.CaptureBeforeDirectSceneSwap(worldCamera, definition.SceneConfigId);
                candidate = CurrentMapBuilder.Build(transform, definition);
                candidate.Root.SetActive(false);
                // Prepare resources without registering another global NavMesh.
                var spawn = definition.Spawn;
                var bounds = definition.EffectiveWorldRect;
                TianyongCameraController.ValidateWorldBounds(bounds);
                candidate.UpdateVisibleChunks(spawn, VisibleChunkRadius);
                restorePlayer = previousController?.CaptureMapBinding();
                restoreCamera = _cameraController?.CaptureMapBinding();
                if (previousController != null)
                {
                    previousController.SuspendForMapChange();
                    previousController.enabled = false;
                }
                previousMap?.DeactivateNavigation();
                candidate.ActivateNavigation();
                if (playerObject != null)
                    TianyongPlayerController.ResolveFallbackSpawn(candidate.ActiveNavigation, playerObject.transform.position, spawn);

                _map = candidate;
                _currentMap = definition;
                _activeSceneConfigId = definition.SceneConfigId;
                _appearance = definition.Appearance;
                // Binding can still fail (for example a disappearing actor).
                // Keep the old root alive until this entire preparation succeeds.
                PrepareActiveMap(false);
            }
            catch (System.Exception error)
            {
                _map = previousMap;
                _currentMap = previousDefinition;
                _activeSceneConfigId = previousScene;
                _appearance = previousAppearance;
                _localPlayer = previousPlayer;
                _playerRelocated = previousRelocated;
                _client?.World?.SetActorVisualScale(previousActorScale);
                candidate?.Root.SetActive(false);
                candidate?.Dispose();
                if (preserveCurrentOnFailure)
                {
                    try { previousMap?.ActivateNavigation(); }
                    catch (System.Exception restoreError)
                    {
                        Debug.LogError("[CurrentMap] Failed to restore the previous navigation; map disabled: " + restoreError.Message);
                        UnloadMap();
                        return false;
                    }
                }
                if (restorePlayer != null) restorePlayer();
                else if (previousController == null && playerObject != null)
                {
                    var added = playerObject.GetComponent<TianyongPlayerController>();
                    if (added != null) { added.enabled = false; Destroy(added); }
                    playerObject.transform.position = previousPosition;
                }
                restoreCamera?.Invoke();
                if (previousPlayer != null)
                {
                    previousPlayer.HasTarget = previousHasTarget;
                    previousPlayer.Velocity = previousVelocity;
                }
                if (preserveCurrentOnFailure)
                {
                    Debug.LogError("[CurrentMap] New delivery switch did not complete; keeping the current map and navigation: " + error.Message);
                    return false;
                }
                // A real server scene change must not leave old navigation attached.
                UnloadMap();
                throw;
            }

            // The candidate and its runtime bindings are ready. Retire the old
            // view only at the final commit, never on a failed same-scene refresh.
            if (previousMap?.Root != null) previousMap.Root.SetActive(false);
            previousMap?.Dispose();
            ReportRelocatedPlayer();
            return true;
        }

        private bool _playerRelocated;

        private void PrepareActiveMap(bool reportRelocation = true)
        {
            _map.Root.SetActive(true);
            _map.UpdateVisibleChunks(CurrentSpawn, VisibleChunkRadius);
            TianyongLighting.Apply(TianyongTheme.City, directionalSun);
            float actorScale = MapVisualScalePolicy.ResolveActorVisualScale(_currentMap.Key);
            _client?.World?.SetActorVisualScale(actorScale);
            var zoomWindow = MapVisualScalePolicy.ResolveZoomWindow(
                _currentMap.Key,
                MapVisualScalePolicy.IsMobileZoomProfile());
            _cameraController?.SetTheme(TianyongTheme.City, true);
            _cameraController?.SetSceneBackgroundColorOverride(
                TianyongCameraController.ResolveSceneBackgroundColorOverride(_currentMap.SceneConfigId));
            _cameraController?.SetZoomRange(zoomWindow.Min, zoomWindow.Max, zoomWindow.Default, zoomWindow.ScrollStep);
            _cameraController?.SetWorldBounds(_currentMap.EffectiveWorldRect);
            if (_localPlayer?.Go != null) AttachLocalController(_localPlayer, reportRelocation);
            _portalPresenter?.OnMapReady(_activeSceneConfigId, _currentMap, ResolveLocalController(), _client?.PlayerId ?? 0UL);
            GameAudioService.NotifySceneEntered(_activeSceneConfigId, _currentMap?.Key);
            Debug.Log($"[CurrentMap] ready scene={_activeSceneConfigId} map={_currentMap.Key} spawn={CurrentSpawn} actorScale={actorScale:0.###} zoom=[{zoomWindow.Min:0.##},{zoomWindow.Max:0.##}] default={zoomWindow.Default:0.##}");
        }

        private void HandleLocalPlayerChanged(ActorView view)
        {
            if (_localPlayer?.Go != null && _localPlayer != view)
            {
                var previousController = _localPlayer.Go.GetComponent<TianyongPlayerController>();
                if (previousController != null)
                {
                    previousController.SuspendForMapChange();
                    previousController.enabled = false;
                }
            }

            _localPlayer = view;
            if (view?.Go == null || _map == null)
            {
                _cameraController?.SetTarget(null);
                return;
            }

            try { AttachLocalController(view); }
            catch (System.Exception error)
            {
                var failedController = view.Go.GetComponent<TianyongPlayerController>();
                if (failedController != null) failedController.enabled = false;
                Debug.LogError("[CurrentMap] Failed to bind the actor to map navigation; movement stopped: " + error.Message);
                _portalPresenter?.CancelCrossMapNavigation(CrossMapNavEndReason.TransitionFailed);
                return;
            }
            _portalPresenter?.OnLocalControllerReady(ResolveLocalController());
        }

        private void AttachLocalController(ActorView view, bool reportRelocation = true)
        {
            var controller = view.Go.GetComponent<TianyongPlayerController>();
            var serverFeet = controller != null && controller.Motor != null
                ? controller.FeetPosition
                : view.Go.transform.position;
            var feetPosition = serverFeet;
            // The server now validates the enter position against the same
            // walk mask and respawns illegal saves, so this branch is a safety
            // net (scene without navdata, stale server data). When it fires the
            // relocation must be reported back, otherwise the server keeps the
            // illegal point and the first movement is judged from it.
            var relocated = false;
            if (!_map.ActiveNavigation.IsWalkable(feetPosition))
            {
                if (_map.ActiveNavigation.IsAuthoredFlat)
                    throw new System.InvalidOperationException("Server feet position does not match the authored navigation; local movement on this map stopped.");
                if (!_map.ActiveNavigation.TryFindNearestWalkable(feetPosition, out feetPosition))
                    feetPosition = CurrentSpawn;
                relocated = true;
            }

            view.HasTarget = false;
            view.Velocity = Vector3.zero;

            if (controller == null) controller = view.Go.AddComponent<TianyongPlayerController>();
            controller.enabled = true;
            float motorScale = MapVisualScalePolicy.ResolveMovementScale(_currentMap.Key);
            if (controller.Motor == null)
            {
                controller.Initialize(_client, _map.ActiveNavigation, worldCamera, config, CurrentSpawn, motorScale);
                controller.WarpTo(feetPosition);
            }
            else
            {
                var fallback = TianyongPlayerController.ResolveFallbackSpawn(_map.ActiveNavigation, view.Go.transform.position, CurrentSpawn);
                controller.ApplyPreparedMapNavigation(_map.ActiveNavigation, fallback, feetPosition, motorScale);
            }
            if (relocated)
            {
                Debug.LogWarning(
                    $"[TianyongMapRuntime] server spawn {serverFeet} is not walkable; relocated local actor to {controller.FeetPosition}; position report follows map commit");
                _playerRelocated = true;
                if (reportRelocation) ReportRelocatedPlayer();
            }
            _cameraController?.SetTarget(view.Go.transform);
            _map.UpdateVisibleChunks(feetPosition, VisibleChunkRadius);
        }

        private GameObject _cachedFocusGo;
        private TianyongPlayerController _cachedFocusController;

        private TianyongPlayerController ResolveLocalController()
        {
            var go = _localPlayer?.Go;
            if (go == null)
            {
                _cachedFocusGo = null;
                _cachedFocusController = null;
                return null;
            }
            if (!ReferenceEquals(go, _cachedFocusGo) || _cachedFocusController == null)
            {
                _cachedFocusGo = go;
                _cachedFocusController = go.GetComponent<TianyongPlayerController>();
            }
            return _cachedFocusController;
        }

        private void ReportRelocatedPlayer()
        {
            if (!_playerRelocated) return;
            _playerRelocated = false;
            if (_localPlayer?.Go == null) return;
            // Network reporting occurs after commit; it cannot roll back artwork.
            try { ResolveLocalController()?.ReportPositionToServer(); }
            catch (System.Exception error) { Debug.LogWarning("[CurrentMap] Position report failed: " + error.Message); }
        }

        private void Update()
        {
            if (_map == null) return;

            var focus = GetFocusPosition();
            _map.UpdateVisibleChunks(focus, VisibleChunkRadius);
            _portalPresenter?.TickRuntime(ResolveLocalController(), _client);
        }

        private void LateUpdate()
        {
            if (_map == null) return;
            _cameraController?.Tick(Time.deltaTime, !GameplayInputGate.IsPointerBlocked);
            _portalPresenter?.SyncEdgeCrossingVisuals();
            _map.UpdateCityTiles(worldCamera, GetFocusPosition());
        }

        private Vector3 GetFocusPosition()
        {
            if (_localPlayer?.Go == null) return CurrentSpawn;
            var controller = ResolveLocalController();
            return controller != null && controller.Motor != null
                ? controller.FeetPosition
                : _localPlayer.Go.transform.position;
        }

        private Camera ResolveWorldCamera()
            => GetComponentInChildren<Camera>(true) ?? Camera.main;

        private Light ResolveDirectionalSun()
        {
            foreach (var light in GetComponentsInChildren<Light>(true))
            {
                if (light.type == LightType.Directional) return light;
            }

            foreach (var light in FindObjectsByType<Light>())
            {
                if (light.type == LightType.Directional) return light;
            }

            return null;
        }

        private void UnloadMap()
        {
            _portalPresenter?.OnMapUnloaded();
            _cameraController?.ClearEntryGlide();
            var controller = ResolveLocalController();
            if (controller != null)
            {
                controller.SuspendForMapChange();
                controller.enabled = false;
            }

            _map?.Dispose();
            _map = null;
            _currentMap = null;
            _activeSceneConfigId = 0;
            _appearance = "normal";
            _localPlayer = null;
            _client?.World?.SetActorVisualScale(1f);
            _cachedFocusGo = null;
            _cachedFocusController = null;
            _cameraController?.SetTarget(null);
        }

        private void Unsubscribe()
        {
            if (_client == null) return;
            _client.OnSceneEntered -= HandleSceneEntered;
            _client.OnDisconnected -= HandleDisconnected;
            _client.World.OnLocalPlayerChanged -= HandleLocalPlayerChanged;
        }

        private void OnDestroy()
        {
            Unsubscribe();
            UnloadMap();
        }
    }
}
