using System.Collections;
using System;
using MmorpgClient.Game;
using MmorpgClient.Net;
using MmorpgClient.UI.Ugui;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.UI
{
    /// <summary>
    /// Single entry point for the production client. Normally serialized in
    /// the AppRoot prefab, with auto-spawn retained for empty test scenes.
    /// Bootstraps the native Unity uGUI runtime,
    /// owns the long-lived <see cref="GameClient"/> + <see cref="GatewayHttpClient"/>
    /// and drives the production client lifecycle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AppBootstrap : MonoBehaviour
    {
        public const string GameObjectName = "[MmorpgClient]";

        private static AppBootstrap _instance;

        [Header("Persistent scene rig")]
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Light directionalSun;
        [SerializeField] private TianyongMapConfig mapConfig;

        /// <summary>离线沙盒或美术/骨骼展示场景自带摄像机与交互驱动，不应自动挂载登录 UI 与联网 AppRoot。</summary>
        public static bool IsOfflinePreviewOrShowcaseScene()
            => FindAnyObjectByType<TianyongSandboxBootstrap>() != null
               || FindAnyObjectByType<Qdao2DRigShowcaseDriver>() != null
               || FindAnyObjectByType<Qdao2DMountShowcaseDriver>() != null
               || FindAnyObjectByType<ZhaoYun3DCompareDriver>() != null
#if UNITY_EDITOR
               || FindAnyObjectByType<NpcArtShowroom>() != null
#endif
               ;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            // The sandbox and 2D rig/NPC showcase scenes own their own camera
            // and offline controls; spawning AppBootstrap would cover them with
            // login UI and make scene inspection depend on network state.
            if (IsOfflinePreviewOrShowcaseScene()) return;
            if (FindAnyObjectByType<AppBootstrap>() != null) return;
            var go = new GameObject(GameObjectName);
            go.AddComponent<AppBootstrap>();
        }

        public static AppBootstrap Instance => _instance;

        public SessionModel Session { get; private set; }
        public GameClient   GameClient { get; private set; }
        public GatewayHttpClient Gateway { get; private set; }
        public QdaoUguiRuntime Ugui { get; private set; }
        public TianyongMapRuntime WorldMap { get; private set; }

        private Action<string> _gameLogHandler;
        private UnityEngine.Transform _actorWorldRoot;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                var duplicateRoot = transform.root;
                if (_instance.transform.root == duplicateRoot) Destroy(this);
                else Destroy(duplicateRoot.gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(transform.root.gameObject);
            MmorpgClient.UI.Viewport.ViewportProfileService.EnsureInitialized(applyPlatformOrientation: true);
            EnsureSceneRig();
            MmorpgClient.Localization.ClientLocalizationBootstrap.EnsureLoaded(this);
            MmorpgClient.Table.ClientTableBootstrap.EnsureLoaded(this);

            if (mapConfig == null) mapConfig = TianyongMapConfig.LoadDefault();

            Session    = new SessionModel();  // gateway URL / last account come from ClientSettings (PlayerPrefs)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 自动驾驶(-zone 命令行)激活时 gateway/account/password 以命令行为准,
            // 不读 PlayerPrefs 默认值(双实例同机共用 PlayerPrefs)
            App.DevAutoPilot.ApplyToSession(Session);
#endif
            Gateway    = new GatewayHttpClient(Session.GatewayBaseUrl);
            GameClient = new GameClient(Session.GatewayBaseUrl);
            GameClient.World.SetRootParent(_actorWorldRoot);
            // 名牌显示名:本地玩家取账号角色列表里的角色名(再退到会话里的旧字段);远端玩家/NPC 的名字协议
            // (ActorCreateS2C)尚未下发,交给 ActorWorld 的种类回退("玩家"/"NPC")。
            GameClient.World.DisplayNameProvider = ResolveActorDisplayName;
            GameClient.CoroutineRunner = Run; // RedirectToGateNotify 重连流程需要宿主协程
            _gameLogHandler = s => Debug.Log("[GameClient] " + s);
            GameClient.OnLog += _gameLogHandler;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 无人值守流程(选区→登录→排队→自动战斗→退出);未带 -zone 时不挂,零影响。
            // 其 Start 在下一帧跑,晚于下面 RoleFlowUi.Attach,故能把 PlayerChooser 置回 null。
            App.DevAutoPilot.Attach(this);
#endif
            WorldMap = GetComponent<TianyongMapRuntime>();
            if (WorldMap == null) WorldMap = gameObject.AddComponent<TianyongMapRuntime>();
            WorldMap.Initialize(GameClient, worldCamera, directionalSun, mapConfig);

            Debug.Log("[AppBootstrap] Awake (native uGUI)");
            if (!MmorpgClient.Localization.ClientLocalizationBootstrap.IsSwitching
                && !MmorpgClient.Table.ClientTableBootstrap.IsLoading)
            {
                InitializeUiRuntime();
            }
            else
            {
                // WebGL / Android 的语种包与配置表经 UnityWebRequest 异步拉取，待首批拉齐再构建 uGUI，避免出现 "#403434" 占位符与空表状态。
                StartCoroutine(WaitForAsyncBootstrapThenInitUi());
            }
        }

        private IEnumerator WaitForAsyncBootstrapThenInitUi()
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while ((MmorpgClient.Localization.ClientLocalizationBootstrap.IsSwitching
                    || MmorpgClient.Table.ClientTableBootstrap.IsLoading)
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            if (this == null || _instance != this) yield break;
            InitializeUiRuntime();
        }

        private void InitializeUiRuntime()
        {
            try
            {
                Ugui = QdaoUguiRuntime.Create(this);
                // 选角/建角界面:挂接 GameClient.PlayerChooser,EnterZone 管线
                // 在 TCP Login 后弹出(见 RoleFlowUi)
                MmorpgClient.UI.Ugui.Role.RoleFlowUi.Attach(this);
                // 技能书与典籍制书:业务适配器只绑这一次;登录 / 断线 / 换号由适配器自己跟踪(未就绪时显示未同步)
                MmorpgClient.UI.Ugui.Skills.SkillUiRoot.EnsureSpawned();
                MmorpgClient.UI.Ugui.Skills.SkillUiRoot.Instance?.Bind(GameClient.Skills);
                MmorpgClient.UI.Ugui.Skills.SkillUiRoot.Instance?.BindCraft(GameClient.SkillCraft);
                MmorpgClient.UI.Share.MiniGameDeepLinkCoordinator.Attach(this);
                MmorpgClient.UI.Ugui.Onboarding.StarterOnboardingUiRoot.EnsureSpawned();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Debug.LogError(
                    "[AppBootstrap] Native uGUI bootstrap failed. " +
                    "Destroying the incomplete persistent root.");
                enabled = false;
                // Do not leave a disabled DontDestroyOnLoad singleton that
                // blocks a clean bootstrap after a scene reload. OnDestroy
                // owns the normal client/event cleanup and clears _instance.
                Destroy(transform.root.gameObject);
            }
        }

        private void Update()
        {
            GameClient?.Tick();
            GameClient?.World?.Tick();
            Ugui?.Tick(Time.deltaTime);
        }

        public Coroutine Run(IEnumerator routine) => StartCoroutine(routine);

        private void OnApplicationPause(bool paused) => GameClient?.OnApplicationPause(paused);

        /// <summary>
        /// Readable nameplate text for the local player: the gateway player
        /// list entry matching <see cref="Game.GameClient.PlayerId"/>, else the
        /// nickname chosen in the role flow. Remote actors return null so the
        /// world falls back to its kind label until the protocol carries names.
        /// 角色名(服务端名字注册表,03-names §3.22)优先:取 TCP Login / CreatePlayer 应答里的
        /// AccountSimplePlayer.name,没有才走下面两个旧兜底。
        /// </summary>
        private string ResolveActorDisplayName(ActorView view)
        {
            var client = GameClient;
            var session = Session;
            if (view == null || client == null || session == null) return null;
            if (view.Kind != ActorKind.Player) return null;
            var world = client.World;
            if (world == null || !world.HasLocalPlayer || view.Entity != world.LocalEntity) return null;

            var playerId = client.PlayerId;
            if (playerId != 0)
            {
                var roleName = client.ResolveRoleName(playerId);
                if (!string.IsNullOrWhiteSpace(roleName)) return roleName;
                foreach (var p in session.Players)
                {
                    if (p == null || p.player_id != playerId) continue;
                    if (!string.IsNullOrWhiteSpace(p.name)) return p.name;
                }
            }
            return string.IsNullOrWhiteSpace(session.RoleNickname) ? null : session.RoleNickname;
        }

        private void EnsureSceneRig()
        {
            if (worldCamera == null)
                worldCamera = GetComponentInChildren<Camera>(true) ?? Camera.main;
            if (worldCamera == null)
            {
                var camGo = new GameObject("[MainCamera]");
                camGo.tag = "MainCamera";
                camGo.transform.SetParent(transform, false);
                worldCamera = camGo.AddComponent<Camera>();
                worldCamera.clearFlags = CameraClearFlags.SolidColor;
                worldCamera.backgroundColor = new Color(0.20f, 0.23f, 0.19f);
                worldCamera.transform.position = new UnityEngine.Vector3(0f, 4f, -10f);
                worldCamera.transform.rotation = Quaternion.Euler(15f, 0f, 0f);
                camGo.AddComponent<AudioListener>();
            }
            else
            {
                AdoptIntoPersistentRoot(worldCamera.transform);
                if (FindAnyObjectByType<AudioListener>() == null)
                    worldCamera.gameObject.AddComponent<AudioListener>();
            }

            if (directionalSun == null)
            {
                foreach (var light in GetComponentsInChildren<Light>(true))
                {
                    if (light.type != LightType.Directional) continue;
                    directionalSun = light;
                    break;
                }
            }
            if (directionalSun == null)
            {
                foreach (var light in FindObjectsByType<Light>())
                {
                    if (light.type != LightType.Directional) continue;
                    directionalSun = light;
                    break;
                }
            }
            if (directionalSun == null)
            {
                var lightGo = new GameObject("[DirLight]");
                lightGo.transform.SetParent(transform, false);
                directionalSun = lightGo.AddComponent<Light>();
                directionalSun.type = LightType.Directional;
                directionalSun.intensity = 1.1f;
                lightGo.transform.rotation = Quaternion.Euler(40f, 30f, 0f);
            }
            else
            {
                AdoptIntoPersistentRoot(directionalSun.transform);
            }

            _actorWorldRoot = transform.Find("[ActorWorld]");
            if (_actorWorldRoot == null)
            {
                var existing = GameObject.Find("[ActorWorld]");
                _actorWorldRoot = existing != null ? existing.transform : null;
            }
            if (_actorWorldRoot == null)
            {
                var actorRootObject = new GameObject("[ActorWorld]");
                actorRootObject.transform.SetParent(transform, false);
                _actorWorldRoot = actorRootObject.transform;
            }
            else
            {
                AdoptIntoPersistentRoot(_actorWorldRoot);
            }
        }

        private void AdoptIntoPersistentRoot(UnityEngine.Transform child)
        {
            if (child == null || child == transform || child.IsChildOf(transform)) return;
            child.SetParent(transform, true);
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            _instance = null;

            StopAllCoroutines();

            if (GameClient != null)
            {
                GameClient.CoroutineRunner = null;
                if (_gameLogHandler != null) GameClient.OnLog -= _gameLogHandler;
                // 先从技能界面解绑,再统一断开连接并释放全部子客户端事件订阅
                MmorpgClient.UI.Ugui.Skills.SkillUiRoot.Instance?.Unbind(GameClient.Skills);
                MmorpgClient.UI.Ugui.Skills.SkillUiRoot.Instance?.BindCraft(null);
                GameClient.Dispose();
            }

            _gameLogHandler = null;
            WorldMap = null;
            Ugui = null;
            GameClient = null;
            Gateway = null;
            Session = null;
            _actorWorldRoot = null;
        }

    }
}
