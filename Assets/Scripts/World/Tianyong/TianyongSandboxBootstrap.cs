using MmorpgClient.World.CurrentMaps;
using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.World.Tianyong
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// Offline, server-independent Tianyong test harness. Open the sandbox
    /// scene and press Play to validate rendering, collision and movement.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TianyongSandboxBootstrap : MonoBehaviour
    {
        [SerializeField] private TianyongMapConfig config;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Light directionalLight;
        [SerializeField] private GameObject debugPlayerPrefab;
        [SerializeField] private TianyongTheme initialTheme = TianyongTheme.City;
        [SerializeField] private bool showHelp = true;
        [SerializeField] private string characterId = QdaoCharacterCatalog.DefaultId;
        [SerializeField] private uint deliveredMapId;
        [SerializeField] private string deliveredAppearance = "spring";
        [SerializeField] private bool lockDeliveredMap;
        private TMPro.TMP_Text _playerLabel;

        private TianyongMapInstance _map;
        private TianyongCameraController _cameraController;
        private TianyongPlayerController _playerController;
        private CurrentMapDefinition _deliveredDefinition;
        private string _deliveryStatus = string.Empty;

        public TianyongMapInstance Map => _map;
        public GameObject Player => _playerController != null ? _playerController.gameObject : null;
        public Camera WorldCamera => worldCamera;
        public System.Collections.Generic.IReadOnlyList<QdaoCharacterCatalog.Definition> AvailableCharacters
            => QdaoCharacterCatalog.AvailableAll;

        /// <summary>
        /// The camera rig, so an acceptance drive can exercise zoom (the edge
        /// clamp only misbehaves while the ortho size is easing, which no
        /// screenshot can catch unless something calls SetZoom).
        /// </summary>
        public TianyongCameraController CameraRig => _cameraController;
        public Light DirectionalLight => directionalLight;
        public uint DeliveredMapId => _deliveredDefinition?.SceneConfigId ?? 0;
        public string DeliveredAppearance => _deliveredDefinition?.Appearance;

        private void Start() => BuildSandbox();

        public void BuildSandbox()
        {
            if (_map != null) return;
            if (config == null) config = TianyongMapConfig.LoadDefault();
            if (config != null) initialTheme = config.InitialTheme;

            ResolveSceneRig();
            if (deliveredMapId != 0)
            {
                _cameraController = CreateCameraController();
                SelectDeliveredMap(deliveredMapId, deliveredAppearance);
                return;
            }
            _map = TianyongMapBuilder.Build(transform, initialTheme, config);

            var prefab = debugPlayerPrefab != null
                ? debugPlayerPrefab
                : config != null ? config.DebugPlayerPrefab : null;
            var player = prefab != null
                ? Instantiate(prefab, transform)
                : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "[TianyongDebugPlayer]";
            if (player.transform.parent == null) player.transform.SetParent(transform, true);
            player.transform.position = TianyongMapDefinition.DefaultSpawn;

            // Same look as production actors: the qdao walk sprite (or 30fps 2D skeletal rig)
            // when present and a name label parked under the feet.
            characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
            QdaoBoySpriteAnimator.TryAttach(player, characterId);
            _playerLabel = WorldNameplate.Create(player.transform,
                Qdao2DSkeletalRigCatalog.ResolveDisplayName(characterId) ?? UiText.Get(UiTextIds.WORLD_TIANYONG_0027), WorldNameplate.LocalPlayerColor);
            WorldLabelBillboard.Attach(_playerLabel.gameObject);

            _playerController = player.GetComponent<TianyongPlayerController>();
            if (_playerController == null) _playerController = player.AddComponent<TianyongPlayerController>();
            _playerController.Initialize(null, _map.Navigation, worldCamera, config);

            _cameraController = CreateCameraController();
            _cameraController.SetTarget(player.transform);
            _cameraController.SetTheme(initialTheme, TianyongPaintedCity.IsEnabledFor(initialTheme, config));
            TianyongLighting.Apply(initialTheme, directionalLight);
            _map.UpdateVisibleChunks(player.transform.position, config?.VisibleChunkRadius ?? 3);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 离线验收:-sandboxDrive 时自动走位截图(TianyongSandboxAutoDrive);未带参数时无副作用。
            TianyongSandboxHudVerification.TryAttach(this);
            TianyongSandboxAutoDrive.TryAttach(this);
#endif
        }

        private TianyongCameraController CreateCameraController()
            => config != null
                ? new TianyongCameraController(worldCamera, config.CameraZoomMin, config.CameraZoomMax, config.CameraZoomDefault)
                : new TianyongCameraController(
                    worldCamera,
                    MapVisualScalePolicy.PcBaseZoomMin,
                    MapVisualScalePolicy.PcBaseZoomMax,
                    MapVisualScalePolicy.PcBaseZoomDefault);

        /// <summary>Load a delivered map locally; never sends a scene or movement request to a server.</summary>
        public bool SelectDeliveredMap(uint mapId, string appearance = null)
        {
            TianyongMapInstance candidate = null;
            GameObject newPlayer = null;
            System.Action restorePlayer = null;
            System.Action restoreCamera = null;
            var previousMap = _map;
            var previousDefinition = _deliveredDefinition;
            var controller = _playerController;
            var label = _playerLabel;
            var previousPlayerScale = controller != null ? controller.transform.localScale : Vector3.one;
            try
            {
                bool allowed = !lockDeliveredMap || mapId == deliveredMapId;
                if (!allowed || mapId == 0)
                    throw new System.InvalidOperationException("Selected map is outside the preview range of this scene.");
                var installed = CurrentMapCatalog.Find(mapId);
                var selected = installed?.ForAppearance(appearance ?? installed.Appearance);
                if (selected == null || !selected.IsModern)
                    throw new System.InvalidOperationException("Formal resources of the selected map or appearance have not been imported.");
                if (previousDefinition?.ContentIdentity == selected.ContentIdentity) return true;
                bool sameMap = previousDefinition != null && previousDefinition.SceneConfigId == mapId;
                if (sameMap && !previousDefinition.SharesNavigationWith(selected))
                    throw new System.InvalidOperationException("An appearance of the same map must keep the same navigation and effective bounds.");

                candidate = CurrentMapBuilder.Build(transform, selected);
                candidate.Root.SetActive(false);
                var spawn = selected.Spawn;
                var feet = sameMap && controller != null ? controller.FeetPosition : spawn;
                var fallback = TianyongPlayerController.ResolveFallbackSpawn(candidate.Navigation, feet, spawn);
                if (!candidate.Navigation.IsWalkable(feet)) feet = fallback;
                TianyongCameraController.ValidateWorldBounds(selected.EffectiveWorldRect);
                candidate.UpdateVisibleChunks(feet, config?.VisibleChunkRadius ?? 3);
                restoreCamera = _cameraController?.CaptureMapBinding();

                float actorScale = MapVisualScalePolicy.ResolveActorVisualScale(selected.Key);
                float motorScale = MapVisualScalePolicy.ResolveMovementScale(selected.Key);
                if (controller == null)
                {
                    var prefab = debugPlayerPrefab != null ? debugPlayerPrefab : config?.DebugPlayerPrefab;
                    newPlayer = prefab != null ? Instantiate(prefab, transform) : GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    newPlayer.name = "[FestivalMapDebugPlayer]";
                    newPlayer.SetActive(false);
                    if (newPlayer.transform.parent == null) newPlayer.transform.SetParent(transform, true);
                    newPlayer.transform.position = feet;
                    newPlayer.transform.localScale = Vector3.one * actorScale;
                    characterId = QdaoCharacterCatalog.ResolveVisualId(characterId);
                    QdaoBoySpriteAnimator.TryAttach(newPlayer, characterId);
                    label = WorldNameplate.Create(newPlayer.transform,
                        QdaoCharacterCatalog.Find(characterId)?.Name ?? UiText.Get(UiTextIds.WORLD_TIANYONG_0027), WorldNameplate.LocalPlayerColor);
                    WorldLabelBillboard.Attach(label.gameObject);
                    controller = newPlayer.GetComponent<TianyongPlayerController>();
                    if (controller == null) controller = newPlayer.AddComponent<TianyongPlayerController>();
                    controller.Initialize(null, candidate.Navigation, worldCamera, config, spawn, motorScale);
                    controller.WarpTo(feet);
                }
                else
                {
                    restorePlayer = controller.CaptureMapBinding();
                    if (controller.Motor != null) controller.Motor.stepOffset = 0f;
                    controller.transform.localScale = Vector3.one * actorScale;
                    controller.ApplyPreparedMapNavigation(candidate.Navigation, fallback, feet, motorScale);
                }

                var zoomWindow = MapVisualScalePolicy.ResolveZoomWindow(
                    selected.Key,
                    MapVisualScalePolicy.IsMobileZoomProfile());
                if (_cameraController == null) _cameraController = CreateCameraController();
                _cameraController.SetTheme(TianyongTheme.City, true);
                _cameraController.SetSceneBackgroundColorOverride(
                    TianyongCameraController.ResolveSceneBackgroundColorOverride(selected.SceneConfigId));
                _cameraController.SetZoomRange(zoomWindow.Min, zoomWindow.Max, zoomWindow.Default, zoomWindow.ScrollStep);
                _cameraController.SetWorldBounds(selected.EffectiveWorldRect);
                _cameraController.SetTarget(controller.transform);
                candidate.Root.SetActive(true);
                if (newPlayer != null) newPlayer.SetActive(true);

                // Every fallible source, navigation and binding step has completed.
                _map = candidate;
                _deliveredDefinition = selected;
                _playerController = controller;
                _playerLabel = label;
                deliveredMapId = mapId;
                deliveredAppearance = selected.Appearance;
                _deliveryStatus = selected.Name + " · " + AppearanceName(selected.Appearance);
            }
            catch (System.Exception error)
            {
                if (candidate?.Root != null) candidate.Root.SetActive(false);
                candidate?.Dispose();
                if (newPlayer != null)
                {
                    newPlayer.SetActive(false);
                    if (Application.isPlaying) Destroy(newPlayer); else DestroyImmediate(newPlayer);
                }
                if (restorePlayer != null)
                {
                    if (controller.Motor != null) controller.Motor.stepOffset = 0f;
                    controller.transform.localScale = previousPlayerScale;
                }
                restorePlayer?.Invoke();
                restoreCamera?.Invoke();
                _deliveryStatus = UiText.Get(UiTextIds.WORLD_TIANYONG_0029) + error.Message;
                Debug.LogError("[FestivalMapPreview] Map selection failed: " + error.Message);
                return false;
            }

            if (previousMap?.Root != null) previousMap.Root.SetActive(false);
            previousMap?.Dispose();
            TianyongLighting.Apply(TianyongTheme.City, directionalLight);
            Debug.Log($"[FestivalMapPreview] ready map={deliveredMapId} appearance={deliveredAppearance} spawn={_deliveredDefinition.Spawn}");
            return true;
        }

        private static string AppearanceName(string appearance)
            => appearance == "spring" ? UiText.Get(UiTextIds.UI_GAMEPLAY_0299) : appearance == "mid-autumn" ? UiText.Get(UiTextIds.UI_GAMEPLAY_0293) : appearance;

        /// <summary>Switch the offline playable appearance without rebuilding the map or controller.</summary>
        public bool SelectCharacter(string id)
        {
            id = QdaoCharacterCatalog.ResolveVisualId(id);
            if (Player == null) return false;
            if (Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id))
                return SelectSkeletalRig(id);
            if (QdaoCharacterCatalog.Find(id) == null) return false;
            var previousId = Player.GetComponent<QdaoBoySpriteAnimator>()?.CharacterId;
            if (!QdaoBoySpriteAnimator.TryAttach(Player, id)) return false;
            var animator = Player.GetComponent<QdaoBoySpriteAnimator>();
            if (animator.CharacterId != id)
            {
                // Incomplete imports may resolve to the legacy fallback. Keep
                // the previous visible character/name and report the failed switch.
                animator.SetAppearance(previousId);
                return false;
            }
            characterId = id;
            if (_playerLabel != null) _playerLabel.text = QdaoCharacterCatalog.Find(id).Name;
            return true;
        }

        /// <summary>在天墉城实机场景中直接切换为 30fps Unity 2D 骨骼角色（支持 01_sun_wukong / 01_ice_sword_girl）。</summary>
        public bool SelectSkeletalRig(string rigId)
        {
            if (Player == null || string.IsNullOrWhiteSpace(rigId)) return false;
            if (!QdaoBoySpriteAnimator.TryAttachSkeletalRig(Player, rigId)) return false;
            characterId = rigId;
            if (_playerLabel != null) _playerLabel.text = Qdao2DSkeletalRigCatalog.ResolveDisplayName(rigId) + UiText.Get(UiTextIds.WORLD_TIANYONG_0030);
            return true;
        }

        private void CycleSkeletalRig()
        {
            var ids = Qdao2DSkeletalRigCatalog.RegisteredRigIds;
            if (ids == null || ids.Length == 0 || Player == null) return;
            var anim = Player.GetComponent<QdaoBoySpriteAnimator>();
            int nextIndex = 0;
            if (anim != null && anim.UsesSkeletalRig)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    if (ids[i] == anim.CharacterId) { nextIndex = (i + 1) % ids.Length; break; }
                }
            }
            SelectSkeletalRig(ids[nextIndex]);
            RefreshMountedPlayerLabel(anim);
        }

        /// <summary>天墉城实机一键上马/下马（若当前为旧序列帧外观则自动切到 Style 5 2D 骨骼角色后上马）。</summary>
        public bool ToggleMount(string mountId = null)
        {
            if (Player == null) return false;
            var anim = Player.GetComponent<QdaoBoySpriteAnimator>();
            if (anim != null && anim.IsMounted)
            {
                anim.Dismount();
                RefreshMountedPlayerLabel(anim);
                return false;
            }
            if (anim == null || !anim.UsesSkeletalRig)
            {
                if (!SelectSkeletalRig("pb_33_qingyi_huashi")) return false;
                anim = Player.GetComponent<QdaoBoySpriteAnimator>();
            }
            string targetMount = string.IsNullOrWhiteSpace(mountId) ? Qdao2DSkeletalRigCatalog.Style5MountRigIds[0] : mountId;
            bool ok = anim != null && anim.TryMount(targetMount);
            RefreshMountedPlayerLabel(anim);
            return ok;
        }

        /// <summary>在全部 6 只 Style 5 古彩坐骑间顺序轮换，最后一档切回步行下马。</summary>
        public void CycleMount()
        {
            var mounts = Qdao2DSkeletalRigCatalog.Style5MountRigIds;
            if (Player == null || mounts == null || mounts.Length == 0) return;
            var anim = Player.GetComponent<QdaoBoySpriteAnimator>();
            if (anim == null || !anim.UsesSkeletalRig)
            {
                if (!SelectSkeletalRig("pb_33_qingyi_huashi")) return;
                anim = Player.GetComponent<QdaoBoySpriteAnimator>();
            }
            if (!anim.IsMounted)
            {
                anim.TryMount(mounts[0]);
            }
            else
            {
                int idx = System.Array.IndexOf(mounts, anim.ActiveMountId);
                if (idx < 0 || idx + 1 >= mounts.Length) anim.Dismount();
                else anim.TryMount(mounts[idx + 1]);
            }
            RefreshMountedPlayerLabel(anim);
        }

        private void RefreshMountedPlayerLabel(QdaoBoySpriteAnimator anim)
        {
            if (_playerLabel == null || anim == null || !anim.UsesSkeletalRig) return;
            string heroName = Qdao2DSkeletalRigCatalog.ResolveDisplayName(anim.CharacterId);
            if (anim.IsMounted)
                _playerLabel.text = $"{heroName} · 骑乘{Qdao2DSkeletalRigCatalog.ResolveDisplayName(anim.ActiveMountId)}";
            else
                _playerLabel.text = heroName + UiText.Get(UiTextIds.WORLD_TIANYONG_0030);
        }

        /// <summary>验收截图时隐藏左上角的操作提示框。</summary>
        public void SetHelpVisible(bool visible) => showHelp = visible;

        public void SetTheme(TianyongTheme theme)
        {
            if (deliveredMapId != 0) return;
            initialTheme = theme;
            if (_map == null) return;
            var focus = Player != null ? Player.transform.position : TianyongMapDefinition.DefaultSpawn;
            _map.Dispose();
            _map = TianyongMapBuilder.Build(transform, theme, config);
            _map.UpdateVisibleChunks(focus, config?.VisibleChunkRadius ?? 3);
            _playerController.Initialize(null, _map.Navigation, worldCamera, config);
            _cameraController.SetTheme(theme, TianyongPaintedCity.IsEnabledFor(theme, config));
            TianyongLighting.Apply(theme, directionalLight);
        }

        private void Update()
        {
            if (_map == null) return;
            if (!GameplayInputGate.IsKeyboardBlocked)
            {
                if (deliveredMapId == 0 && Input.GetKeyDown(KeyCode.F1)) SetTheme(TianyongTheme.City);
                else if (deliveredMapId == 0 && Input.GetKeyDown(KeyCode.F2)) SetTheme(TianyongTheme.Market);
                else if (deliveredMapId == 0 && Input.GetKeyDown(KeyCode.F3)) SetTheme(TianyongTheme.Snow);
                else if (deliveredMapId == 0 && Input.GetKeyDown(KeyCode.F4)) SetTheme(TianyongTheme.Lantern);
                else if (Input.GetKeyDown(KeyCode.F5))
                {
                    var roster = AvailableCharacters;
                    if (roster.Count == 0) return;
                    var index = 0;
                    for (var i = 0; i < roster.Count; i++)
                        if (roster[i].Id == characterId) { index = (i + 1) % roster.Count; break; }
                    SelectCharacter(roster[index].Id);
                }
                else if (Input.GetKeyDown(KeyCode.F6))
                {
                    CycleSkeletalRig();
                }
                else if (Input.GetKeyDown(KeyCode.F7))
                {
                    ToggleMount();
                }
                else if (Input.GetKeyDown(KeyCode.F8))
                {
                    CycleMount();
                }
                else if (Input.GetKeyDown(KeyCode.J))
                {
                    Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("attack");
                }
                else if (Input.GetKeyDown(KeyCode.K))
                {
                    Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("cast");
                }
                else if (Input.GetKeyDown(KeyCode.L))
                {
                    Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("hit");
                }
            }

            var focus = Player != null ? Player.transform.position : TianyongMapDefinition.DefaultSpawn;
            _map.UpdateVisibleChunks(focus, config?.VisibleChunkRadius ?? 3);
        }

        private void LateUpdate()
        {
            if (_map == null) return;
            _cameraController?.Tick(Time.deltaTime, !GameplayInputGate.IsPointerBlocked);
            _map.UpdateCityTiles(worldCamera, _playerController != null ? _playerController.FeetPosition : TianyongMapDefinition.DefaultSpawn);
        }

        private void ResolveSceneRig()
        {
            if (worldCamera == null) worldCamera = Camera.main ?? FindAnyObjectByType<Camera>();
            if (worldCamera == null)
            {
                var go = new GameObject("[MainCamera]");
                go.tag = "MainCamera";
                go.transform.SetParent(transform, false);
                worldCamera = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }

            if (directionalLight == null)
            {
                foreach (var light in FindObjectsByType<Light>())
                {
                    if (light.type != LightType.Directional) continue;
                    directionalLight = light;
                    break;
                }
            }
            if (directionalLight == null)
            {
                var go = new GameObject("[TianyongSun]");
                go.transform.SetParent(transform, false);
                directionalLight = go.AddComponent<Light>();
                directionalLight.type = LightType.Directional;
            }
        }

        private void OnGUI()
        {
            if (!showHelp) return;
            if (deliveredMapId != 0)
            {
                DrawSingleMapControls();
                return;
            }
            var activeLabel = Qdao2DSkeletalRigCatalog.ResolveDisplayName(characterId);
            GUI.Box(new Rect(16f, 16f, 460f, 224f),
                UiText.Format(UiTextIds.WORLD_TIANYONG_0031,activeLabel));
            if (GUI.Button(new Rect(28f, 142f, 212f, 34f), UiText.Get(UiTextIds.WORLD_TIANYONG_0032))) CycleSkeletalRig();
            if (GUI.Button(new Rect(250f, 142f, 214f, 34f), UiText.Get(UiTextIds.WORLD_TIANYONG_0033))) SelectSkeletalRig("01_sun_wukong");
            if (GUI.Button(new Rect(28f, 184f, 138f, 34f), UiText.Get(UiTextIds.WORLD_TIANYONG_0034))) Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("attack");
            if (GUI.Button(new Rect(176f, 184f, 138f, 34f), UiText.Get(UiTextIds.WORLD_TIANYONG_0035))) Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("cast");
            if (GUI.Button(new Rect(324f, 184f, 140f, 34f), UiText.Get(UiTextIds.WORLD_TIANYONG_0036))) Player?.GetComponent<QdaoBoySpriteAnimator>()?.PlayAction("hit");
        }

        private void DrawSingleMapControls()
        {
            string name = _deliveredDefinition?.Name ?? UiText.Get(UiTextIds.WORLD_TIANYONG_0037);
            GUI.Box(new Rect(16, 16, 440, 128), name + UiText.Get(UiTextIds.WORLD_TIANYONG_0038));
            GUI.Label(new Rect(30, 42, 406, 24), UiText.Get(UiTextIds.WORLD_TIANYONG_0039));
            DrawDeliveredAppearanceButtons(70);
            GUI.Label(new Rect(30, 106, 406, 30), _deliveryStatus);
        }

        private void DrawDeliveredAppearanceButtons(float y)
        {
            var installed = CurrentMapCatalog.Find(deliveredMapId);
            var appearances = new[] { "spring", "mid-autumn" };
            bool wasEnabled = GUI.enabled;
            for (int i = 0; i < appearances.Length; i++)
            {
                string appearance = appearances[i];
                GUI.enabled = wasEnabled && installed?.IsModern == true && installed.ForAppearance(appearance) != null;
                if (GUI.Button(new Rect(30 + i * 125, y, 116, 32), AppearanceName(appearance)))
                    SelectDeliveredMap(deliveredMapId, appearance);
            }
            GUI.enabled = wasEnabled;
        }

        private void OnDestroy()
        {
            _map?.Dispose();
            _map = null;
            GameplayInputGate.ResetForTests();
        }
    }
}
