#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MmorpgClient.Game;
using MmorpgClient.UI;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.App
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>仅命令行开启的实机验收；复用登录、传送和移动链路，不直接修改角色坐标。</summary>
    [DisallowMultipleComponent]
    public sealed class FestivalRegionAutoVerify : MonoBehaviour
    {
        private const string Prefix = "[CurrentMapVerify]";
        public const string YuexiBayVerifyArgument = "-yuexiBayVerify";
        private const uint YuexiBaySceneId = 3;
        private static readonly Vector3 YuexiSouthDock = new(148.4375f, 0, 99.125f);
        private static readonly Vector3 YuexiNorthDock = new(181.25f, 0, 169.75f);

        [Serializable]
        public sealed class SceneEvidence
        {
            public uint sceneConfigId;
            public string sceneInstanceId;
            public int sceneNotifications;
            public float[] expectedSpawn;
            public float[] arrivedAt;
            public float spawnError;
            public int walkableCells;
            public int blockedCells;
            public int navigationMismatches;
            public float wasdDistance;
            public float[] pathTarget;
            public float[] pathEnd;
            public float pathError;
            public int movementAcks;
            public int movementReconciles;
            public string mapKey;
            public string appearance;
            public bool appearanceOnly;
            public int manifestTileCount;
            public int expectedVisibleTiles;
            public int loadedVisibleTiles;
            public int pendingTiles;
            public string[] visibleTileResources;
            public bool illegalMoveRejected;
            public uint illegalMoveInputSequence;
            public float[] illegalMoveReported;
            public float[] illegalMoveClientBefore;
            public float[] illegalMoveServerPosition;
            public float[] illegalMoveClientPosition;
            public float illegalMoveServerFromClientBefore;
            public float illegalMoveServerFromSpawn;
            public bool authoritativeLegalEndpointConfirmed;
            public float[] serverSpawn;
            public bool serverSpawnVerified;
            public bool feetPreservedOnSwitch;
            public int illegalMoveAckCount;
            public float illegalMoveElapsedSeconds;
            public string resourcePath;
            public int nativeWidth;
            public int nativeHeight;
            public string dayScreenshot;
            public bool passed;
        }

        [Serializable]
        public sealed class VerificationReport
        {
            public string result = "RUNNING";
            public string phase = "login";
            public string reason = "";
            public string scope = "current-three-maps";
            public string remainingChecks = "";
            public string playerId;
            public string gate;
            public string startedUtc;
            public string finishedUtc;
            public float elapsedSeconds;
            public int sceneNotifications;
            public int screenshots;
            public int screenWidth;
            public int screenHeight;
            public List<SceneEvidence> scenes = new();
        }

        private static readonly Vector3[] Directions = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private readonly VerificationReport _report = new();
        private AppBootstrap _app;
        private GameClient _game;
        private TianyongPlayerController _controller;
        private string _output;
        private bool _done;
        private bool _quit = true;
        private bool _connectedOnce;
        private float _startTime;
        private float _deadline;
        private float _timeout = 300f;
        private int _sceneNotifications;
        private string _exception;
        private bool _localYuexiBay;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            var args = Environment.GetCommandLineArgs();
            if (!HasArgument(args, "-currentMapVerify") && !HasArgument(args, "-festivalMapVerify") &&
                !HasArgument(args, YuexiBayVerifyArgument)) return;
            if (FindAnyObjectByType<FestivalRegionAutoVerify>() != null) return;
            var go = new GameObject("[CurrentMapVerify]");
            DontDestroyOnLoad(go);
            go.AddComponent<FestivalRegionAutoVerify>();
        }

        private void Start()
        {
            var args = Environment.GetCommandLineArgs();
            _localYuexiBay = HasArgument(args, YuexiBayVerifyArgument);
            _output = ArgumentValue(args, "-currentMapVerifyOut") ?? ArgumentValue(args, "-festivalMapVerifyOut")
                ?? Path.GetFullPath("current-map-verification");
            _quit = !HasArgument(args, "-currentMapVerifyNoQuit") && !HasArgument(args, "-festivalMapVerifyNoQuit");
            if (float.TryParse(ArgumentValue(args, "-currentMapVerifyTimeout") ?? ArgumentValue(args, "-festivalMapVerifyTimeout"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out float timeout) && timeout > 0) _timeout = timeout;
            _startTime = Time.realtimeSinceStartup;
            _deadline = _startTime + _timeout;
            _report.startedUtc = DateTime.UtcNow.ToString("O");
            Application.runInBackground = true;
            Application.logMessageReceived += HandleLog;
            Directory.CreateDirectory(_output);
            SaveReport();
            if (_localYuexiBay)
            {
                _report.scope = "yuexi-bay-paired-loopback";
                Application.targetFrameRate = 60;
            }
            if (!DevAutoPilot.IsActive || DevAutoPilot.Current.MoveTest || !string.IsNullOrEmpty(DevAutoPilot.Current.AutoQueue))
            {
                Finish(false, "requires -zone auto login without -moveTest or -autoQueue");
                return;
            }
            StartCoroutine(Run());
        }

        private void Update()
        {
            if (_done) return;
            if (!string.IsNullOrEmpty(_exception)) { Finish(false, "runtime exception: " + _exception); return; }
            if (Time.realtimeSinceStartup >= _deadline) { Finish(false, "overall verification timeout"); return; }
            if (_connectedOnce && (_game == null || !_game.InGame || !_game.IsGateReady))
                Finish(false, "disconnected during verification");
        }

        private IEnumerator Run()
        {
            float loginDeadline = Time.realtimeSinceStartup + 90f;
            while (!_done && Time.realtimeSinceStartup < loginDeadline)
            {
                _app = AppBootstrap.Instance;
                _game = _app?.GameClient;
                if (_game != null && _game.InGame && _game.IsGateReady && TryController(out _) &&
                    CityTravelUiRoot.Instance != null) break;
                yield return null;
            }
            if (_done) yield break;
            if (_game == null || !_game.InGame || !TryController(out _controller))
            { Finish(false, "login or map controller not ready within 90s"); yield break; }
            _connectedOnce = true;
            _game.OnSceneEntered += HandleSceneEntered;
            _report.playerId = _game.PlayerId.ToString(CultureInfo.InvariantCulture);
            _report.gate = _game.AssignedGate;
            yield return new WaitForSecondsRealtime(.8f);

            if (_localYuexiBay)
            {
                yield return VerifyYuexiBay();
                yield break;
            }

            foreach (uint sceneConfigId in VerificationRoute(_game.CurrentSceneConfigId))
            {
                if (_done) yield break;
                yield return Visit(sceneConfigId);
                if (_done) yield break;
            }

            const int expectedRecords = 3;
            if (_report.scenes.Count != expectedRecords || _report.screenshots != expectedRecords)
            { Finish(false, "scene or screenshot count is incomplete"); yield break; }
            foreach (var scene in _report.scenes)
                if (!scene.passed) { Finish(false, "some scene records did not pass"); yield break; }
            Finish(true, "three current maps passed real travel, original art loading, navigation consistency, movement and return to the city");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool CanUseYuexiBay() => FestivalMapLocalTestPolicy.CanUseYuexiBay(
            Application.isEditor || Debug.isDebugBuild, Environment.GetCommandLineArgs(),
            _game.GatewayBaseUrl, _game.AssignedGate);

        private IEnumerator VerifyYuexiBay()
        {
            if (!CanUseYuexiBay())
            { Finish(false, "actual gateway or gate is not the explicitly specified isolated dev server of Yuexi Bay"); yield break; }
            var region = CurrentMapCatalog.Find(YuexiBaySceneId);
            if (!FestivalMapLocalTestPolicy.IsYuexiBayTarget(region, "spring") ||
                !FestivalMapLocalTestPolicy.IsYuexiBayTarget(region, "mid-autumn"))
            { Finish(false, "Yuexi Bay dual-festival delivery is not ready"); yield break; }

            var travel = CityTravelUiRoot.Instance;
            if (_game.CurrentSceneConfigId == YuexiBaySceneId)
            {
                int beforeLeave = _sceneNotifications;
                travel.RequestTravel(1u, "normal");
                float leaveDeadline = Time.realtimeSinceStartup + 40f;
                while (!_done && Time.realtimeSinceStartup < leaveDeadline &&
                       (_game.CurrentSceneConfigId != 1 || _sceneNotifications == beforeLeave || !TryController(out _)))
                    yield return null;
                if (_done) yield break;
                if (_game.CurrentSceneConfigId != 1 || _sceneNotifications == beforeLeave)
                { Finish(false, "existing role did not leave Yuexi Bay on the server notification"); yield break; }
                yield return null;
            }

            SetPhase("enter_yuexi");
            var spring = region.ForAppearance("spring");
            var autumn = region.ForAppearance("mid-autumn");
            var entry = new SceneEvidence {
                sceneConfigId = YuexiBaySceneId, mapKey = spring.Key, appearance = spring.Appearance,
                expectedSpawn = Coordinates(spring.Spawn), resourcePath = spring.TexturePath
            };
            _report.scenes.Add(entry);
            int noticeBefore = _sceneNotifications;
            Vector3? serverSpawn = null;
            void ObserveSpawn(MmorpgClient.World.ActorView view)
            {
                if (_game.CurrentSceneConfigId == YuexiBaySceneId && view.PlayerId == _game.PlayerId &&
                    view.Go != null && !serverSpawn.HasValue)
                    serverSpawn = view.Go.transform.position;
            }
            _game.World.OnActorSpawned += ObserveSpawn;
            try
            {
                if (!travel.RequestLocalFestivalTravel(YuexiBaySceneId, spring.Appearance))
                { Finish(false, "Yuexi Bay travel request was rejected by the local test policy or the travel state machine"); yield break; }
                float entryDeadline = Time.realtimeSinceStartup + 60f;
                while (!_done && Time.realtimeSinceStartup < entryDeadline &&
                       (_game.CurrentSceneConfigId != YuexiBaySceneId || _sceneNotifications <= noticeBefore ||
                        !TryController(out _controller) || !serverSpawn.HasValue))
                    yield return null;
                if (_done) yield break;
                entry.serverSpawn = serverSpawn.HasValue ? Coordinates(serverSpawn.Value) : null;
                entry.sceneNotifications = _sceneNotifications - noticeBefore;
                entry.sceneInstanceId = _game.CurrentSceneId.ToString(CultureInfo.InvariantCulture);
                entry.serverSpawnVerified = serverSpawn.HasValue && Vector3.Distance(serverSpawn.Value, spring.Spawn) < .05f;
                if (!entry.serverSpawnVerified || _game.CurrentSceneConfigId != YuexiBaySceneId || entry.sceneNotifications <= 0 ||
                    _game.CurrentSceneId == 0 || !TryController(out _controller))
                { Finish(false, "server scene entry, original spawn position or player controller did not match"); yield break; }
            }
            finally { _game.World.OnActorSpawned -= ObserveSpawn; }

            // 和玩家滚轮拉近使用相同的相机范围。全景时可见分片超出流送预算，底图会补齐。
            var cameraRig = _app.WorldMap.CameraRig;
            if (cameraRig == null)
            { Finish(false, "Yuexi Bay has no active map camera"); yield break; }
            cameraRig.SetZoom(cameraRig.MinimumZoom);
            cameraRig.Snap();
            SetPhase("spring_spawn_tiles");
            yield return WaitForTiles(spring);
            if (_done) yield break;

            _controller.SetScriptedInputOwner(true);
            entry.arrivedAt = Coordinates(_controller.FeetPosition);
            entry.spawnError = Distance(_controller.FeetPosition, spring.Spawn);
            var navigation = _controller.Navigation;
            for (int x = 0; x < navigation.Width; x++)
            for (int z = 0; z < navigation.Depth; z++)
            {
                var point = NavigationProbeCenter(navigation, x, z);
                bool walkable = navigation.IsWalkable(point);
                if (walkable) entry.walkableCells++; else entry.blockedCells++;
                if (walkable != spring.IsWalkable(point)) entry.navigationMismatches++;
            }
            if (entry.walkableCells != 952 || entry.walkableCells + entry.blockedCells != 24912 ||
                entry.navigationMismatches != 0 || entry.spawnError > .05f || !spring.SharesNavigationWith(autumn))
            { Finish(false, "client active navigation differs from the published dual-festival mask or spawn"); yield break; }

            SetPhase("spring_south_dock");
            yield return WalkYuexiDock(spring, YuexiSouthDock, entry);
            yield return WaitForTiles(spring);
            if (_done) yield break;
            entry.passed = true;
            CaptureTileEvidence(entry);

            SetPhase("mid_autumn_switch");
            var switchFeet = _controller.FeetPosition;
            ulong instance = _game.CurrentSceneId, entity = _game.World.LocalEntity;
            int notices = _sceneNotifications;
            if (!travel.RequestLocalFestivalTravel(YuexiBaySceneId, autumn.Appearance))
            { Finish(false, "Yuexi Bay mid-autumn appearance did not pass the same-map switch entry"); yield break; }
            yield return WaitForTiles(autumn);
            if (_done || !ControllerValid()) yield break;
            var second = new SceneEvidence {
                sceneConfigId = YuexiBaySceneId, sceneInstanceId = entry.sceneInstanceId,
                mapKey = autumn.Key, appearance = autumn.Appearance, appearanceOnly = true,
                arrivedAt = Coordinates(_controller.FeetPosition), resourcePath = autumn.TexturePath,
                feetPreservedOnSwitch = Vector3.Distance(switchFeet, _controller.FeetPosition) < .05f &&
                    _game.CurrentSceneId == instance && _game.World.LocalEntity == entity && _sceneNotifications == notices,
            };
            _report.scenes.Add(second);
            if (!second.feetPreservedOnSwitch)
            { Finish(false, "festival switch changed the server scene, actor or feet position"); yield break; }

            SetPhase("mid_autumn_north_dock");
            yield return WalkYuexiDock(autumn, YuexiNorthDock, second);
            yield return WaitForTiles(autumn);
            if (_done) yield break;
            second.passed = true;
            CaptureTileEvidence(second);
            Finish(true, "Yuexi Bay passed real entry, server spawn, both authoritative dock landings, blocked input rejection and the festival switch");
        }

        private IEnumerator WalkYuexiDock(CurrentMapDefinition region, Vector3 target, SceneEvidence evidence)
        {
            evidence.pathTarget = Coordinates(target);
            int beforeReconcile = _game.MoveReconcileCount, beforeAck = _game.MoveAckCount;
            if (!_controller.ClickAt(target))
            { Finish(false, "live controller rejected the Yuexi Bay dock click target"); yield break; }
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!_done && Time.realtimeSinceStartup < deadline &&
                   (_controller.PathDestination.HasValue || _controller.IsMoving || _game.IsMoving))
            {
                if (!ControllerValid()) yield break;
                if (!_controller.Navigation.IsWalkable(_controller.FeetPosition))
                { Finish(false, "controller feet entered a blocked cell"); yield break; }
                yield return null;
            }
            if (_done || !ControllerValid()) yield break;
            yield return new WaitForSecondsRealtime(.35f);
            if (_done || !ControllerValid()) yield break;
            var stopped = _controller.FeetPosition;
            evidence.pathEnd = Coordinates(stopped);
            evidence.pathError = Distance(stopped, target);
            evidence.movementAcks = _game.MoveAckCount - beforeAck;
            evidence.movementReconciles = _game.MoveReconcileCount - beforeReconcile;
            if (evidence.pathError >= .4f || _controller.IsMoving || _game.IsMoving)
            { Finish(false, $"live controller did not stop at the target dock error_m={evidence.pathError:F3}"); yield break; }

            // 两个码头的北侧都是水面。选择足够深的邻近点，让阻挡位移越过服务端 0.5 米回执阈值。
            var forbidden = target + Vector3.forward * 4f;
            if (region.IsWalkable(forbidden) || !CanUseYuexiBay())
            { Finish(false, "water probe north of the dock failed its validity check, or the connection no longer belongs to the isolated dev server"); yield break; }

            Vector3? authoritative = null;
            uint sequence = 0;
            void Observe(uint input, Vector3 position)
            {
                if (input == sequence) authoritative = position;
            }
            _game.OnMoveAcknowledged += Observe;
            ulong instance = _game.CurrentSceneId;
            try
            {
                _game.SendMoveStop(forbidden, _controller.transform.eulerAngles);
                sequence = _game.LastMoveInputSequence;
                evidence.illegalMoveInputSequence = sequence;
                evidence.illegalMoveReported = Coordinates(forbidden);
                evidence.illegalMoveClientBefore = Coordinates(stopped);
                deadline = Time.realtimeSinceStartup + 5f;
                while (!_done && !authoritative.HasValue && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (_done || !ControllerValid()) yield break;
                evidence.illegalMoveServerPosition = authoritative.HasValue ? Coordinates(authoritative.Value) : null;
                evidence.illegalMoveClientPosition = Coordinates(_controller.FeetPosition);
                evidence.illegalMoveRejected = authoritative.HasValue && _game.CurrentSceneId == instance &&
                    region.IsWalkable(authoritative.Value) && Distance(authoritative.Value, forbidden) > .5f;
                evidence.authoritativeLegalEndpointConfirmed = evidence.illegalMoveRejected &&
                    Distance(authoritative.Value, target) <= .4f &&
                    Distance(authoritative.Value, stopped) <= .4f &&
                    Distance(authoritative.Value, _controller.FeetPosition) <= .3f;
                if (!evidence.authoritativeLegalEndpointConfirmed)
                    Finish(false, "no matching server block verdict received, or the authoritative position did not reach the dock");
            }
            finally { _game.OnMoveAcknowledged -= Observe; }
        }
#else
        private IEnumerator VerifyYuexiBay()
        {
            Finish(false, "Yuexi Bay integration check only runs in development builds");
            yield break;
        }
#endif

        public static uint[] VerificationRoute(uint currentScene)
        {
            // Same-scene travel deliberately sends no scene notification. Visit the
            // other maps first, then return to the account's starting map.
            return currentScene switch
            {
                2 => new uint[] { 3, 1, 2 },
                3 => new uint[] { 1, 2, 3 },
                _ => new uint[] { 2, 3, 1 },
            };
        }

        private IEnumerator Visit(uint sceneConfigId)
        {
            SetPhase("travel_" + sceneConfigId);
            ResetController();
            var evidence = new SceneEvidence { sceneConfigId = sceneConfigId };
            _report.scenes.Add(evidence);
            var region = CurrentMapCatalog.FindForOnline(sceneConfigId);
            if (region == null) { Finish(false, "target scene has no current map delivery"); yield break; }
            evidence.mapKey = region.Key;
            evidence.appearance = region.Appearance;
            evidence.resourcePath = region.TexturePath;
            var expectedSpawn = region.Spawn;
            evidence.expectedSpawn = Coordinates(expectedSpawn);
            int notificationStart = _sceneNotifications;
            CityTravelUiRoot.Instance.Toggle();
            CityTravelUiRoot.Instance.RequestTravel(sceneConfigId, "normal");
            float deadline = Time.realtimeSinceStartup + 80f;
            while (!_done && Time.realtimeSinceStartup < deadline)
            {
                if (_game.CurrentSceneConfigId == sceneConfigId && _sceneNotifications > notificationStart &&
                    TryController(out _controller) && MapReady(region)) break;
                yield return null;
            }
            if (_done) yield break;
            if (_game.CurrentSceneConfigId != sceneConfigId || _sceneNotifications <= notificationStart ||
                !TryController(out _controller) || !MapReady(region))
            { Finish(false, "target scene did not get the server notification, map texture and a ready controller together"); yield break; }
            CityTravelUiRoot.Instance.HidePanel();
            _controller.SetScriptedInputOwner(true);
            yield return new WaitForSecondsRealtime(.8f);
            if (!ControllerValid()) yield break;
            evidence.sceneNotifications = _sceneNotifications - notificationStart;
            evidence.sceneInstanceId = _game.CurrentSceneId.ToString(CultureInfo.InvariantCulture);
            evidence.arrivedAt = Coordinates(_controller.FeetPosition);
            evidence.spawnError = Distance(_controller.FeetPosition, expectedSpawn);
            var nav = _controller.Navigation;
            if (!nav.IsWalkable(_controller.FeetPosition) || evidence.spawnError > 2f)
            { Finish(false, "server spawn does not match the walkable spawn of the current map"); yield break; }
            for (int x = 0; x < nav.Width; ++x)
            for (int z = 0; z < nav.Depth; ++z)
            {
                var point = NavigationProbeCenter(nav, x, z);
                bool walkable = nav.IsWalkable(point);
                if (walkable) ++evidence.walkableCells; else ++evidence.blockedCells;
                if (walkable != region.IsWalkable(point)) ++evidence.navigationMismatches;
            }
            Debug.Log($"{Prefix} NAV scene={sceneConfigId} walkable={evidence.walkableCells} blocked={evidence.blockedCells} " +
                $"mismatches={evidence.navigationMismatches} spawn_error={evidence.spawnError:F3}");
            if (evidence.walkableCells == 0 || evidence.blockedCells == 0 || evidence.navigationMismatches != 0)
            { Finish(false, "navigation probe is incomplete or controller navigation does not match the map"); yield break; }

            SetPhase("move_" + sceneConfigId);
            int acksStart = _game.MoveAckCount;
            int reconcilesStart = _game.MoveReconcileCount;
            var wasdStart = _controller.FeetPosition;
            if (!FindStraightDirection(nav, wasdStart, out var direction, 8f))
            { Finish(false, "no legal straight path of the required length near the spawn"); yield break; }
            _controller.SetDebugDirection(direction);
            yield return new WaitForSecondsRealtime(.6f);
            if (!ControllerValid()) yield break;
            _controller.SetDebugDirection(Vector3.zero);
            yield return new WaitForSecondsRealtime(.6f);
            if (!ControllerValid()) yield break;
            evidence.wasdDistance = Distance(wasdStart, _controller.FeetPosition);
            if (evidence.wasdDistance < 2f || !nav.IsWalkable(_controller.FeetPosition))
            { Finish(false, "WASD move in a legal direction had no effect or left the road"); yield break; }
            if (!FindPathTarget(nav, _controller.FeetPosition, out var target, 8f))
            { Finish(false, "no connected path target at the required distance"); yield break; }
            evidence.pathTarget = Coordinates(target);
            if (!_controller.ClickAt(target))
            { Finish(false, "click-to-move rejected a reachable target"); yield break; }
            deadline = Time.realtimeSinceStartup + 25f;
            while (!_done && Time.realtimeSinceStartup < deadline)
            {
                if (!ControllerValid()) yield break;
                if (Distance(_controller.FeetPosition, target) <= 1.2f && !_controller.IsMoving) break;
                yield return null;
            }
            if (_done) yield break;
            yield return new WaitForSecondsRealtime(.8f);
            if (!ControllerValid()) yield break;
            evidence.pathEnd = Coordinates(_controller.FeetPosition);
            evidence.pathError = Distance(_controller.FeetPosition, target);
            evidence.movementAcks = _game.MoveAckCount - acksStart;
            evidence.movementReconciles = _game.MoveReconcileCount - reconcilesStart;
            Debug.Log($"{Prefix} MOVE scene={sceneConfigId} wasd={evidence.wasdDistance:F3} " +
                $"path_error={evidence.pathError:F3} acks={evidence.movementAcks} reconciles={evidence.movementReconciles}");
            // NotifyMoveAck 仅在服务器纠偏时发送；合法移动不应期待 ACK。
            // 此处只证明客户端行走且没有被回拉，权威接受需另取服务端/旁观者位置证据。
            if (evidence.pathError > 1.5f || !nav.IsWalkable(_controller.FeetPosition) || evidence.movementReconciles != 0)
            { Finish(false, "legal road path did not arrive or was snapped back by the server"); yield break; }
            evidence.dayScreenshot = "scene-" + sceneConfigId + "-" + region.Appearance + ".png";
            yield return WaitForTiles(region);
            if (_done) yield break;
            CaptureTileEvidence(evidence);
            yield return Capture(evidence.dayScreenshot);
            if (_done) yield break;

            var native = region.LoadTexture();
            evidence.nativeWidth = native.width;
            evidence.nativeHeight = native.height;
            evidence.passed = true;
            SaveReport();
        }

        private static bool FinitePoint(Vector3 value)
            => !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y) &&
               !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        public static Vector3 NavigationProbeCenter(TianyongNavigationGrid nav, int x, int z)
        {
            float left = nav.Bounds.xMin + x * nav.CellSize, bottom = nav.Bounds.yMin + z * nav.CellSize;
            float right = Mathf.Min(left + nav.CellSize, nav.Bounds.xMax), top = Mathf.Min(bottom + nav.CellSize, nav.Bounds.yMax);
            // 与运行网格一致，边缘格使用有效范围交集的中心；无交集的填充格仍采原格中心。
            if (right > nav.EffectiveBounds.xMin && left < nav.EffectiveBounds.xMax &&
                top > nav.EffectiveBounds.yMin && bottom < nav.EffectiveBounds.yMax)
            {
                left = Mathf.Max(left, nav.EffectiveBounds.xMin); right = Mathf.Min(right, nav.EffectiveBounds.xMax);
                bottom = Mathf.Max(bottom, nav.EffectiveBounds.yMin); top = Mathf.Min(top, nav.EffectiveBounds.yMax);
            }
            return new Vector3((left + right) * .5f, 0, (bottom + top) * .5f);
        }

        private bool TryController(out TianyongPlayerController controller)
        {
            controller = null;
            var world = _game?.World;
            if (_app?.WorldMap?.Map == null || world == null || !world.HasLocalPlayer ||
                !world.TryGetActor(world.LocalEntity, out var view) || view.Go == null) return false;
            controller = view.Go.GetComponent<TianyongPlayerController>();
            return controller != null && controller.enabled && controller.Motor != null && controller.Navigation != null &&
                ReferenceEquals(controller.Navigation, _app.WorldMap.Map.Navigation);
        }

        private bool MapReady(CurrentMapDefinition region)
        {
            var map = _app?.WorldMap?.Map;
            if (map?.Root == null || !map.Root.activeInHierarchy) return false;
            if (region == null) return false;
            var expected = region.LoadTexture();
            if (expected == null || _app.WorldMap.ActiveSceneConfigId != region.SceneConfigId ||
                _app.WorldMap.Appearance != region.Appearance) return false;
            if (region.IsModern)
            {
                var tiles = map.Root.GetComponent<CurrentMapTileStreaming>();
                if (tiles?.Manifest == null || tiles.Manifest.key != region.AssetKey ||
                    tiles.Manifest.sceneId != region.AssetSceneConfigId || tiles.Manifest.appearance != region.Appearance ||
                    tiles.Manifest.revision != region.Revision || tiles.Manifest.resourceRoot != region.ResourceFolder ||
                    tiles.VisibleTileCount == 0 || tiles.PendingTileCount != 0 ||
                    tiles.LoadedVisibleTilePaths.Length != tiles.VisibleTileCount) return false;
            }
            foreach (var renderer in map.Root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.mainTexture == expected) return true;
            return false;
        }

        private IEnumerator WaitForTiles(CurrentMapDefinition region)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!_done && Time.realtimeSinceStartup < deadline && !MapReady(region)) yield return null;
            if (!_done && !MapReady(region)) Finish(false, "runtime tiles for the actual view were not all ready within 20s; the base map fallback does not count as a pass");
        }

        private void CaptureTileEvidence(SceneEvidence evidence)
        {
            var tiles = _app?.WorldMap?.Map?.Root?.GetComponent<CurrentMapTileStreaming>();
            evidence.manifestTileCount = tiles?.Manifest?.tiles?.Length ?? 0;
            evidence.expectedVisibleTiles = tiles?.VisibleTileCount ?? 0;
            evidence.visibleTileResources = tiles?.LoadedVisibleTilePaths ?? Array.Empty<string>();
            evidence.loadedVisibleTiles = evidence.visibleTileResources.Length;
            evidence.pendingTiles = tiles?.PendingTileCount ?? 0;
        }

        private bool ControllerValid()
        {
            if (TryController(out var current) && ReferenceEquals(current, _controller)) return true;
            Finish(false, "player controller disappeared during the current phase");
            return false;
        }

        public static bool FindStraightDirection(TianyongNavigationGrid nav, Vector3 start, out Vector3 direction, float requiredDistance = 8f)
        {
            foreach (var candidate in Directions)
            {
                var side = new Vector3(-candidate.z, 0, candidate.x) * .7f;
                bool clear = true;
                for (float distance = .5f; distance <= requiredDistance; distance += .5f)
                {
                    var point = start + candidate * distance;
                    if (nav.IsWalkable(point) && nav.IsWalkable(point + side) && nav.IsWalkable(point - side)) continue;
                    clear = false;
                    break;
                }
                if (!clear) continue;
                direction = candidate;
                return true;
            }
            direction = Vector3.zero;
            return false;
        }

        public static bool FindPathTarget(TianyongNavigationGrid nav, Vector3 start, out Vector3 target, float minimumDistance = 8f)
        {
            foreach (float distance in new[] { 16f, 24f, 12f, 32f, 8f, 4f })
            foreach (var direction in Directions)
            {
                var candidate = start + direction * distance;
                if (!nav.TryFindNearestWalkable(candidate, out candidate) || Distance(start, candidate) < minimumDistance) continue;
                var path = nav.FindPath(start, candidate);
                if (path.Count < 2) continue;
                float length = 0;
                for (int i = 1; i < path.Count; ++i) length += Distance(path[i - 1], path[i]);
                if (length > 100f) continue;
                target = candidate;
                return true;
            }
            target = start;
            return false;
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            if (_done) yield break;
            Texture2D screenshot = null;
            try
            {
                if (Screen.width < 640 || Screen.height < 360) throw new InvalidOperationException("Game window resolution is too low.");
                // Ask Unity for the completed game view; ReadPixels without an explicit target
                // can read a stale backbuffer on D3D12 even after WaitForEndOfFrame.
                screenshot = ScreenCapture.CaptureScreenshotAsTexture(1);
                if (screenshot == null) throw new InvalidOperationException("Final game frame is unavailable.");
                var pixels = screenshot.GetPixels32();
                byte min = 255, max = 0;
                for (int i = 0; i < pixels.Length; i += 401)
                { min = Math.Min(min, pixels[i].r); max = Math.Max(max, pixels[i].r); }
                if (max - min < 25) throw new InvalidOperationException("Screenshot appears to be blank.");
                File.WriteAllBytes(Path.Combine(_output, name), screenshot.EncodeToPNG());
                ++_report.screenshots;
                _report.screenWidth = Screen.width;
                _report.screenHeight = Screen.height;
                Debug.Log(Prefix + " SCREENSHOT " + name);
                SaveReport();
            }
            catch (Exception error) { Finish(false, "screenshot failed: " + error.Message); }
            finally { if (screenshot != null) Destroy(screenshot); }
        }

        private void SetPhase(string phase)
        {
            _report.phase = phase;
            Debug.Log(Prefix + " phase=" + phase);
            SaveReport();
        }

        private void HandleSceneEntered(SceneInfoComp scene)
        {
            ++_sceneNotifications;
            Debug.Log(Prefix + " SCENE_NOTIFY config=" + (scene?.SceneConfigId ?? 0));
        }

        private void HandleLog(string message, string trace, LogType type)
        {
            if (!_done && type == LogType.Exception)
                _exception = message;
        }

        private void ResetController()
        {
            if (_controller != null)
            {
                _controller.SetDebugDirection(Vector3.zero);
                _controller.SetDebugIgnoreMask(false);
                _controller.SetScriptedInputOwner(false);
            }
            _controller = null;
        }

        private void Finish(bool passed, string reason)
        {
            if (_done) return;
            _done = true;
            ResetController();
            _report.result = passed ? "PASS" : "FAIL";
            _report.reason = reason;
            _report.finishedUtc = DateTime.UtcNow.ToString("O");
            SaveReport();
            Debug.Log($"{Prefix} RESULT={_report.result} phase={_report.phase} scenes={_report.scenes.Count} " +
                $"screenshots={_report.screenshots} reason={reason}");
            if (_quit)
            {
#if UNITY_EDITOR
                if (_localYuexiBay && Application.isEditor)
                { UnityEditor.EditorApplication.Exit(passed ? 0 : 1); return; }
#endif
                Application.Quit(passed ? 0 : 1);
            }
        }

        private void SaveReport()
        {
            _report.elapsedSeconds = Time.realtimeSinceStartup - _startTime;
            _report.sceneNotifications = _sceneNotifications;
            File.WriteAllText(Path.Combine(_output, _localYuexiBay ? "yuexi-bay-network-verification.json" :
                "current-map-verification.json"), JsonUtility.ToJson(_report, true));
        }

        private void OnDestroy()
        {
            ResetController();
            if (_game != null) _game.OnSceneEntered -= HandleSceneEntered;
            Application.logMessageReceived -= HandleLog;
        }

        private static float[] Coordinates(Vector3 value) => new[] { value.x, value.y, value.z };
        private static float Distance(Vector3 a, Vector3 b)
        { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
        private static bool HasArgument(string[] args, string key)
        {
            foreach (string arg in args) if (string.Equals(arg, key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        private static string ArgumentValue(string[] args, string key)
        {
            for (int i = 0; i < args.Length; ++i)
            {
                if (args[i].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return args[i].Substring(key.Length + 1);
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) return args[i + 1];
            }
            return null;
        }
    }
}
#endif
