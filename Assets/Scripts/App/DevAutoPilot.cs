#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.UI;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.App
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 无人值守自动驾驶(开发/验证用):按命令行参数绕过选区 UI 直接
    /// EnterZone → 进场景 → JoinQueue → 自动战斗 → 打完退出。用途是双实例
    /// 跨区匹配验证(tools/run_crosszone_pair.ps1),对齐服务端
    /// robot/battle_smoke_cross_zone_scenario.go 的流程与断言。
    ///
    /// 命令行(播放器):
    ///   -gateway http://127.0.0.1:8081 -zone 1 -account robot_9101 -password 123456
    ///   -autoQueue 1v1 -battleConfig 1 -autoBattle -quitOnBattleEnd -logTag A
    ///   可选超时覆盖:-loginTimeout 30 -queueTimeout 60 -battleTimeout 180(秒)
    ///   跨 zone 传送验收(与 -moveTest / -autoQueue 互斥,优先级 moveTest > travelZone > autoQueue):
    ///   -travelZone 2 [-travelScene 1] [-quitOnTravelEnd] [-travelTimeout 120]
    ///   进场后发 TravelToZone,等 msg 124 重定向 + 目标 zone 重新进场;-travelScene 0/不给 = 目标区默认大世界。
    /// 编辑器调试:命令行没带 -zone 时,依次从环境变量 MMORPG_AUTOPILOT_ARGS、
    ///   PlayerPrefs "mmorpg.devautopilot.args" 读同格式的一整行参数。
    ///
    /// 只有带 -zone 才激活;不激活时本类不挂组件、不改任何既有行为。
    /// 激活后 gateway/account 以命令行为准(AppBootstrap 构造 Session 时套用),
    /// 且 GameClient.PlayerChooser 置 null:EnterZone 管线在该区无角色时按
    /// 服务端默认职业静默建号,有角色则进第一个(GameClient.EnterZone 既有分支)。
    ///
    /// 日志前缀 [AutoPilot][tag]。run_crosszone_pair.ps1 只解析这四种行(见该脚本的 Get-FirstMatch 段):
    ///   stage=in_game … gate=ip:port(落区证据:两实例 gate 相同即不是跨区)/
    ///   BattleStart battle_id=N / BattleEnd battle_id=N outcome=X turns=N … direct_turns=N /
    ///   RESULT=PASS … 或 RESULT=FAIL stage=… reason=…(整行原样带走,不再拆里面的字段)
    /// 战斗直连(turn-based §22 D74,直连是战斗唯一通路,gate 不中继):每个回合结果都必须在直连已为本局
    /// 验证时到达,BattleEnd 时断言 direct_turns == turns;直连判定连不上(OnBattleChannelFailed)立即 FAIL
    /// stage=battle_direct,不空等战斗总超时。
    ///
    /// 传送验收(-travelZone)另外打这两种行,**没有**脚本解析它们 —— 该脚本只会发 -autoQueue,
    /// 连 -travelZone 开关都没有,传送验收目前是手工起播放器、人看日志:
    ///   stage=travel_begin target_zone=N scene_config=N gate_before=ip:port /
    ///   RESULT=PASS stage=travel gate_before=… gate_after=…(**gate 地址变了才算 PASS**,理由同 stage=in_game)
    ///   —— 末尾这条会被脚本当成普通 RESULT 行原样收走,所以在 pair 模式下它只是"有个结论",
    ///   gate_before/after 变没变不会被机械校验。要机械校验请用服务端的 travel-smoke(robot)。
    /// 失败判定对齐服务端 robot:进场时残留战斗/排队相位、JoinQueue 被拒、开局即终局
    /// (turns=0,既有缺陷"上一局阵亡带 0 血入队开局判负")、有回合没经直连到达、
    /// 直连连不上都直接 FAIL,不空等超时。
    /// 退出码:0 = 打完;1 = 任一阶段超时/失败(仅 -quitOnBattleEnd 时退出进程)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DevAutoPilot : MonoBehaviour
    {
        /// <summary>编辑器调试用 PlayerPrefs 键:整行参数,格式与命令行一致。</summary>
        public const string EditorArgsPrefKey = "mmorpg.devautopilot.args";
        /// <summary>环境变量:整行参数,格式与命令行一致(编辑器/播放器都认)。</summary>
        public const string ArgsEnvVar = "MMORPG_AUTOPILOT_ARGS";

        public sealed class Options
        {
            public string Gateway;          // null = 不覆盖 ClientSettings.GatewayBaseUrl
            public uint Zone;               // 0 = 未激活
            public string Account;
            public string Password;
            // Optional formal appearance acceptance: select the exact persisted identity,
            // or create it through the same PlayerChooser/CreatePlayer pipeline as the UI.
            public string AppearanceId;
            public bool AppearanceUi; // Real role buttons and original chooser; login remains network-driven.
            public bool RequireAppearanceRole;
            public uint RoleClass = 1;
            public uint RoleGender = 1;
            public string AutoQueue;        // "1v1" / null
            public uint? BattleConfig;      // null = 用 BattleUiStyle 默认
            public bool AutoBattle;
            public bool QuitOnBattleEnd;
            public string LogTag;
            public float LoginTimeout = 30f;
            public float QueueTimeout = 60f;
            public float BattleTimeout = 180f;

            // ── 演出截图(视觉验收用;-shotDir 为空 = 完全关闭,零开销)──
            public string ShotDir;              // 截图输出目录;为空则不截图
            public float ShotInterval = 0.4f;   // 定时截图间隔(realtime 秒)
            public int ShotSuperSize = 1;       // ScreenCapture 超采样倍数(1 = 原分辨率)
            public int ShotMax = 400;           // 单实例最多截多少张(防跑飞把磁盘写满)
            public bool ShotAll;                // true = 从登录就开始截;默认只截战斗段

            // ── 移动验收(-moveTest):进场后按脚本驱动真实控制器走 WASD/撞墙/寻路 ──
            public bool MoveTest;               // 与 -autoQueue 互斥,同时给时以 -moveTest 为准
            public bool QuitOnMoveTestEnd;      // 移动验收结束后退出进程(退出码同 -quitOnBattleEnd 语义)
            public float MoveTestTimeout = 90f; // 整段移动验收的兜底超时(秒)

            // ── 跨 zone 传送验收(-travelZone):进场后发 TravelToZone,断言真的换到了别的 gate ──
            public uint TravelZone;             // 目标 zone id;0 = 不做传送验收
            public uint TravelScene;            // 目标地图配置 id;0 = 交给目标 zone 挑默认大世界
            public bool QuitOnTravelEnd;        // 传送验收结束后退出进程(退出码同 -quitOnBattleEnd 语义)
            // 整段兜底超时(秒)。各段预算:还连着老 gate、等 msg 124 或失败 tip 的那一段按
            // ZoneTravelClient.TravelBudgetSec 等;收到 msg 124 之后换连接的那一段(探测 + 验票 + Login
            // + EnterGame + 等 NotifyEnterScene)见 GameClient.RedirectFlowWorstCaseSec,所以默认比其它阶段都长。
            // 硬约束只有一条:必须大于 ZoneTravelClient.TravelBudgetSec,否则验收会抢在服务端给结论之前判超时,
            // FAIL 行里看不到真正的失败 tip。各段同时踩满最坏值(按客户端预算约 195s,推导见
            // CityTravelRequest.CrossZoneTimeoutSeconds)不在默认值的覆盖范围内 —— 验收脚本有意设得更严,
            // 那样的环境本身就该判不通过;确要排查时用 -travelTimeout 放宽。
            public float TravelTimeout = 120f;

            public bool Active => Zone != 0;
        }

        private enum Stage { Login, Queue, Battle, MoveTest, Travel, Done }

        private static Options _current;
        private static bool _parsed;

        /// <summary>解析结果(懒解析一次)。未激活时 Active=false。</summary>
        public static Options Current
        {
            get
            {
                if (!_parsed)
                {
                    _parsed = true;
                    _current = ResolveOptions();
                }
                return _current;
            }
        }

        public static bool IsActive => Current != null && Current.Active;

        private AppBootstrap _app;
        private GameClient _client;
        // 战斗直连证据(§18 验收判据"战斗流量零字节经 gate"的客户端侧对照):
        // 收到回合结果时直连已为本局验证的次数。收缩后(turn-based §22 D74)直连是唯一通路,
        // 回合结果只能从直连来,BattleEnd 时必须等于 _turns;不等 = 有回合结果在直连未就绪时到达
        // (服务端仍经 gate 下发战斗帧,或客户端就绪判定有误),按失败处理
        private int _directTurns;
        private BattleClient _battle;
        private Options _opt;
        private string _prefix;

        private Stage _stage = Stage.Login;
        private float _deadline;              // realtimeSinceStartup;0 = 无超时
        private bool _finished;
        private bool _queuedSeen;
        private string _lastBattleError;
        private ulong _battleId;
        private int _turns;
        private uint _lastRound;
        private bool _appearanceBattleViewVerified;

        // 截图状态:_shotMarker 是"下一张截图的标签",由战斗事件打点,截完即清
        private bool _shotRunning;
        private int _shotSeq;
        private string _shotMarker = "boot";

        // 移动验收当前小阶段(超时 FAIL 行里带上,方便定位卡在哪一步)
        private string _movePhase = "-";

        // 传送验收:发起前的落区证据与角色 id(抵达后逐项比对),以及当前小阶段
        private string _travelGateBefore;
        private ulong _travelPlayerBefore;
        private string _travelPhase = "-";
        private bool _travelHooked;

        // ── 参数解析 ──────────────────────────────────────

        private static Options ResolveOptions()
        {
            if (MmorpgClient.Core.ClientLaunchArguments.ManualPlay) return new Options();
            var opt = Parse(Environment.GetCommandLineArgs(), skipFirst: true);
            if (opt.Active) return opt;

            // 无命令行(编辑器/手动起播放器)时的调试入口:环境变量 → PlayerPrefs
            string line = null;
            try { line = Environment.GetEnvironmentVariable(ArgsEnvVar); } catch { }
            if (string.IsNullOrWhiteSpace(line))
            {
                try { line = PlayerPrefs.GetString(EditorArgsPrefKey, string.Empty); } catch { }
            }
            if (string.IsNullOrWhiteSpace(line)) return opt;
            return Parse(Tokenize(line), skipFirst: false);
        }

        /// <summary>解析 argv:支持 "-key value" 与 "-key=value";未知参数(Unity 自身的)忽略。</summary>
        public static Options Parse(IReadOnlyList<string> args, bool skipFirst)
        {
            var opt = new Options();
            if (args == null) return opt;
            for (int i = skipFirst ? 1 : 0; i < args.Count; i++)
            {
                string raw = args[i];
                if (string.IsNullOrEmpty(raw) || raw[0] != '-') continue;
                string key = raw.TrimStart('-');
                string inlineValue = null;
                int eq = key.IndexOf('=');
                if (eq >= 0)
                {
                    inlineValue = key.Substring(eq + 1);
                    key = key.Substring(0, eq);
                }

                string NextValue()
                {
                    if (inlineValue != null) return inlineValue;
                    if (i + 1 < args.Count && !(args[i + 1].StartsWith("-") && args[i + 1].Length > 1 && !char.IsDigit(args[i + 1][1])))
                    {
                        i++;
                        return args[i];
                    }
                    return null;
                }

                switch (key.ToLowerInvariant())
                {
                    case "gateway":         opt.Gateway = NextValue(); break;
                    case "zone":            opt.Zone = ParseUInt(NextValue()); break;
                    case "account":         opt.Account = NextValue(); break;
                    case "password":        opt.Password = NextValue(); break;
                    case "appearanceid":    opt.AppearanceId = NextValue(); break;
                    case "appearanceui":    opt.AppearanceUi = true; break;
                    case "requireappearancerole": opt.RequireAppearanceRole = true; break;
                    case "roleclass":       opt.RoleClass = ParseUInt(NextValue()); break;
                    case "rolegender":      opt.RoleGender = ParseUInt(NextValue()); break;
                    case "autoqueue":       opt.AutoQueue = NextValue()?.ToLowerInvariant(); break;
                    case "battleconfig":    opt.BattleConfig = ParseUInt(NextValue()); break;
                    case "autobattle":      opt.AutoBattle = true; break;
                    case "quitonbattleend": opt.QuitOnBattleEnd = true; break;
                    case "logtag":          opt.LogTag = NextValue(); break;
                    case "logintimeout":    opt.LoginTimeout = ParseFloat(NextValue(), opt.LoginTimeout); break;
                    case "queuetimeout":    opt.QueueTimeout = ParseFloat(NextValue(), opt.QueueTimeout); break;
                    case "battletimeout":   opt.BattleTimeout = ParseFloat(NextValue(), opt.BattleTimeout); break;
                    case "shotdir":         opt.ShotDir = NextValue(); break;
                    case "shotinterval":    opt.ShotInterval = ParseFloat(NextValue(), opt.ShotInterval); break;
                    case "shotsupersize":   opt.ShotSuperSize = (int)ParseUInt(NextValue()); break;
                    case "shotmax":         opt.ShotMax = (int)ParseUInt(NextValue()); break;
                    case "shotall":         opt.ShotAll = true; break;
                    case "movetest":        opt.MoveTest = true; break;
                    case "quitonmovetestend": opt.QuitOnMoveTestEnd = true; break;
                    case "movetesttimeout": opt.MoveTestTimeout = ParseFloat(NextValue(), opt.MoveTestTimeout); break;
                    case "travelzone":      opt.TravelZone = ParseUInt(NextValue()); break;
                    case "travelscene":     opt.TravelScene = ParseUInt(NextValue()); break;
                    case "quitontravelend": opt.QuitOnTravelEnd = true; break;
                    case "traveltimeout":   opt.TravelTimeout = ParseFloat(NextValue(), opt.TravelTimeout); break;
                }
            }
            if (string.IsNullOrEmpty(opt.LogTag))
                opt.LogTag = string.IsNullOrEmpty(opt.Account) ? "auto" : opt.Account;
            return opt;
        }

        private static uint ParseUInt(string s)
            => uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0u;

        private static float ParseFloat(string s, float fallback)
            => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0f ? v : fallback;

        /// <summary>把一整行参数切成 argv(支持双引号包住带空格的值)。</summary>
        private static List<string> Tokenize(string line)
        {
            var result = new List<string>();
            var cur = new System.Text.StringBuilder();
            bool quoted = false;
            foreach (char c in line)
            {
                if (c == '"') { quoted = !quoted; continue; }
                if (!quoted && char.IsWhiteSpace(c))
                {
                    if (cur.Length > 0) { result.Add(cur.ToString()); cur.Clear(); }
                    continue;
                }
                cur.Append(c);
            }
            if (cur.Length > 0) result.Add(cur.ToString());
            return result;
        }

        // ── 挂接 ─────────────────────────────────────────

        /// <summary>
        /// AppBootstrap 构造 SessionModel 后调用:自动模式下 gateway/account
        /// 以命令行为准,覆盖 PlayerPrefs 里的默认值(不回写 PlayerPrefs,
        /// 双实例共用同一份 PlayerPrefs,不能互相污染)。
        /// </summary>
        public static void ApplyToSession(SessionModel session)
        {
            var opt = Current;
            if (session == null || opt == null || !opt.Active) return;
            if (!string.IsNullOrEmpty(opt.Gateway)) session.GatewayBaseUrl = opt.Gateway;
            if (!string.IsNullOrEmpty(opt.Account)) session.Account = opt.Account;
            if (opt.Password != null) session.Password = opt.Password;
        }

        /// <summary>AppBootstrap 在 GameClient 创建后调用;未激活时不挂组件,返回 null。</summary>
        public static DevAutoPilot Attach(AppBootstrap app)
        {
            if (app == null || !IsActive) return null;
            var existing = app.GetComponent<DevAutoPilot>();
            if (existing != null) return existing;
            var pilot = app.gameObject.AddComponent<DevAutoPilot>();
            pilot._app = app;
            pilot._opt = Current;
            pilot._prefix = $"[AutoPilot][{pilot._opt.LogTag}]";
            return pilot;
        }

        // ── 生命周期 ──────────────────────────────────────

        private void Start()
        {
            if (_app == null) _app = GetComponent<AppBootstrap>() ?? AppBootstrap.Instance;
            if (_opt == null) _opt = Current;
            if (_prefix == null) _prefix = $"[AutoPilot][{_opt?.LogTag}]";
            if (_app == null || _app.GameClient == null || _opt == null || !_opt.Active)
            {
                Fail("boot", "AppBootstrap/GameClient not ready or auto pilot options not active");
                return;
            }

            // 双实例前提:失焦的实例也要跑 Update,否则收不到网络消息
            // (ProjectSettings.runInBackground 也已置 1,这里是双保险)
            Application.runInBackground = true;

            // -shotAll:从登录就开始截(默认只截战斗段,见 HandleBattleStart)
            if (_opt.ShotAll) BeginShots();

            _client = _app.GameClient;
            _battle = _client.Battle;

            // 静默选角:无角色按默认职业建号,有角色进第一个(见 GameClient.PlayerChooser 注释)
            if (_opt.AppearanceUi)
            {
                var ui = MmorpgClient.UI.Ugui.Role.RoleFlowUi.Instance;
                var originalChooser = _client.PlayerChooser;
                if (ui == null || originalChooser?.Target != ui || string.IsNullOrEmpty(_opt.AppearanceId) ||
                    string.IsNullOrWhiteSpace(_opt.ShotDir))
                { Fail("appearance_ui", "-appearanceUi requires the original role UI, an explicit appearance id and -shotDir"); return; }
                var driver = new DevRoleUiDriver(this, ui, originalChooser, _opt, Log,
                    error => { Fail("appearance_ui", error); _client.Disconnect(); }, () => _finished);
                _client.PlayerChooser = driver.Choose;
                Log("appearance_ui_mode login=network_autopilot roles=original_RoleFlowUi input=programmatic_unity_buttons");
            }
            else _client.PlayerChooser = string.IsNullOrEmpty(_opt.AppearanceId) ? null : ChooseAppearance;

            _client.OnDisconnected += HandleDisconnected;
            if (_battle != null)
            {
                _battle.OnPhaseChanged += HandlePhaseChanged;
                _battle.OnBattleStart += HandleBattleStart;
                _battle.OnTurnResult += HandleTurnResult;
                _battle.OnBattleEnd += HandleBattleEnd;
                _battle.OnError += HandleBattleError;
                _battle.OnBattleChannelReady += HandleBattleChannelReady;
                _battle.OnBattleChannelFailed += HandleBattleChannelFailed;
                // 自动战斗记忆:BattleClient 在本局直连就绪时按记忆补发 SetAutoBattle(true)
                // (开局瞬间直连通常还没握手完,不能发大厅 —— gate 不中继战斗,turn-based §22 D74)
                if (_opt.AutoBattle) _battle.AutoBattleLatched = true;
            }

            Log($"stage=login zone={_opt.Zone} account={_opt.Account} gateway={_app.Session?.GatewayBaseUrl} " +
                $"autoQueue={_opt.AutoQueue ?? "-"} battleConfig={(_opt.BattleConfig.HasValue ? _opt.BattleConfig.Value.ToString() : "default")} " +
                $"autoBattle={_opt.AutoBattle} quitOnBattleEnd={_opt.QuitOnBattleEnd} " +
                $"timeouts(login/queue/battle)={_opt.LoginTimeout}/{_opt.QueueTimeout}/{_opt.BattleTimeout}s");

            if (string.IsNullOrEmpty(_opt.Account) || _opt.Password == null)
            {
                Fail("login", "missing -account / -password");
                return;
            }

            _stage = Stage.Login;
            _deadline = Time.realtimeSinceStartup + _opt.LoginTimeout;
            // deviceId 用账号:双实例同机 SystemInfo.deviceUniqueIdentifier 相同,按任务约定区分
            _app.Run(_client.EnterZone(_opt.Zone, _opt.Account, _opt.Password, _opt.Account,
                HandleEnterSuccess, _ => Fail("login", _client.LastFlowFailure)));
        }

        private void Update()
        {
            if (_finished || _deadline <= 0f) return;
            if (Time.realtimeSinceStartup < _deadline) return;
            switch (_stage)
            {
                case Stage.Login:  Fail("login", $"login/enter scene timed out after {_opt.LoginTimeout}s"); break;
                case Stage.Queue:  Fail("queue", $"timed out after {_opt.QueueTimeout}s waiting for BattleStart in queue phase={_battle?.Phase}"); break;
                case Stage.Battle: Fail("battle", $"battle timed out after {_opt.BattleTimeout}s battle_id={_battleId} turns={_turns} phase={_battle?.Phase}"); break;
                case Stage.MoveTest: Fail("move_test", $"move test timed out after {_opt.MoveTestTimeout}s phase={_movePhase}"); break;
                case Stage.Travel: Fail("travel", $"travel timed out after {_opt.TravelTimeout}s phase={_travelPhase} " +
                                        $"gate_before={_travelGateBefore ?? "-"} gate_now={_client?.AssignedGate ?? "-"} " +
                                        $"redirecting={_client?.IsRedirecting} pending={_client?.IsTravelPending}"); break;
                default: _deadline = 0f; break;
            }
        }

        private void OnDestroy()
        {
            if (_client != null) _client.OnDisconnected -= HandleDisconnected;
            UnhookTravel();
            if (_battle != null)
            {
                _battle.OnPhaseChanged -= HandlePhaseChanged;
                _battle.OnBattleStart -= HandleBattleStart;
                _battle.OnTurnResult -= HandleTurnResult;
                _battle.OnBattleEnd -= HandleBattleEnd;
                _battle.OnError -= HandleBattleError;
                _battle.OnBattleChannelReady -= HandleBattleChannelReady;
                _battle.OnBattleChannelFailed -= HandleBattleChannelFailed;
            }
        }

        // ── 阶段推进 ──────────────────────────────────────

        private System.Collections.IEnumerator ChooseAppearance(uint zone,
            IReadOnlyList<AccountSimplePlayer> roles, GameClient.PlayerChoice choice)
        {
            // 为什么先看 RejectHint:GameClient 建角被服务端以可修正原因退回后,会带着同一个 choice 再调一次本选角器,
            // 且不设轮数上限——那个设计的前提是"真人随时能点取消"。本选角器是无人值守的,下面的逻辑每轮都会
            // 原样再置 CreateNew;服务端持续回可重试的原因(登录进行中、存储写失败等)时就会无延迟地无限重发建角请求。
            // 约束:自动化路径被退回一次即失败收场(fail-closed),不重试、不换名,退回原因原样带进失败行供排查;
            // 置 Cancelled 让管线走"放弃进入"分支结束,而不是依赖别的字段恰好为零。
            if (!string.IsNullOrEmpty(choice.RejectHint))
            {
                choice.Cancelled = true;
                Fail("appearance_select", $"server rejected role creation shown_text=\"{choice.RejectHint}\"");
                yield break;
            }
            var definition = QdaoCharacterCatalog.Find(_opt.AppearanceId);
            if (definition?.ResolveAppearance() == null)
            {
                choice.Cancelled = true;
                Fail("appearance_select", "requested appearance is not a retained, fully accepted character: " + _opt.AppearanceId);
                yield break;
            }
            foreach (var role in roles)
                if (role.AppearanceId == _opt.AppearanceId)
                {
                    choice.SelectedPlayerId = role.PlayerId;
                    Log($"appearance_select existing player_id={role.PlayerId} appearance_id={role.AppearanceId}");
                    yield break;
                }
            if (_opt.RequireAppearanceRole)
            {
                choice.Cancelled = true;
                Fail("appearance_select", "relogin role list did not restore the requested appearance; refusing to auto-create a substitute role: " + _opt.AppearanceId);
                yield break;
            }
            if (!QdaoCharacterCatalog.IsCreatableAppearance(_opt.AppearanceId))
            {
                choice.Cancelled = true;
                Fail("appearance_select", "requested appearance is not available for role creation: " + _opt.AppearanceId);
                yield break;
            }
            choice.CreateNew = true;
            choice.ClassId = _opt.RoleClass;
            choice.Gender = _opt.RoleGender;
            choice.AppearanceId = _opt.AppearanceId;
            Log($"appearance_select create appearance_id={choice.AppearanceId} class_id={choice.ClassId} gender={choice.Gender}");
        }

        private void HandleEnterSuccess()
        {
            if (string.IsNullOrEmpty(_opt.AppearanceId)) HandleVerifiedEnterSuccess();
            else StartCoroutine(VerifyEnteredAppearance());
        }

        private System.Collections.IEnumerator VerifyEnteredAppearance()
        {
            var until = Time.realtimeSinceStartup + 15f;
            while (!_finished && Time.realtimeSinceStartup < until)
            {
                var world = _client.World;
                if (world.HasLocalPlayer && world.TryGetActor(world.LocalEntity, out var actor) && actor.Go != null)
                {
                    var animator = actor.Go.GetComponent<QdaoBoySpriteAnimator>();
                    if (animator != null)
                    {
                        var persisted = _client.ResolveCharacterId(_client.PlayerId);
                        if (persisted != _opt.AppearanceId || actor.CharacterId != persisted || animator.CharacterId != persisted)
                        {
                            Fail("appearance_city", $"expected={_opt.AppearanceId} persisted={persisted} actor={actor.CharacterId} renderer={animator.CharacterId}");
                            yield break;
                        }
                        Log($"appearance_city player_id={_client.PlayerId} appearance_id={persisted} version={animator.ArtworkVersion} actor_id={actor.Entity}");
                        MarkShot("appearance_city");
                        HandleVerifiedEnterSuccess();
                        yield break;
                    }
                }
                yield return null;
            }
            if (!_finished) Fail("appearance_city", "timed out waiting for the ActorWorld appearance");
        }

        private void HandleVerifiedEnterSuccess()
        {
            if (_finished) return;
            if (_client == null || _client.World == null)
            {
                Fail("login", "GameClient/World not ready");
                return;
            }
            // gate 地址是"真落在哪个 zone"的运行时证据(脚本据此断言 A/B 不同 gate)
            Log($"stage=in_game player_id={_client.PlayerId} scene_id={_client.CurrentSceneId} " +
                $"scene_config={_client.CurrentSceneConfigId} gate={_client.AssignedGate ?? "-"}");
            _app.Ugui?.SetServerSelectVisible(false); // 选区屏不再遮挡战斗层

            if (_opt.MoveTest)
            {
                if (!string.IsNullOrEmpty(_opt.AutoQueue))
                    Debug.LogWarning($"{_prefix} -moveTest and -autoQueue both given; ignoring -autoQueue");
                _stage = Stage.MoveTest;
                _deadline = Time.realtimeSinceStartup + _opt.MoveTestTimeout;
                StartCoroutine(MoveTestRoutine());
                return;
            }

            if (_opt.TravelZone != 0)
            {
                if (!string.IsNullOrEmpty(_opt.AutoQueue))
                    Debug.LogWarning($"{_prefix} -travelZone and -autoQueue both given; ignoring -autoQueue");
                BeginTravelStage();
                return;
            }

            if (string.IsNullOrEmpty(_opt.AutoQueue))
            {
                _stage = Stage.Done;
                _deadline = 0f;
                Log("RESULT=PASS stage=in_game (no -autoQueue, staying in scene)");
                return;
            }
            if (_battle == null)
            {
                Fail("queue", "BattleClient not initialized");
                return;
            }

            Match.MatchMode mode;
            switch (_opt.AutoQueue)
            {
                case "1v1": mode = Match.MatchMode._1V1; break;
                default:
                    Fail("queue", $"unsupported -autoQueue={_opt.AutoQueue} (only 1v1 is supported)");
                    return;
            }
            // 队列按 (mode, battle_config_id) 分 key:必须与服务端 robot 跨区冒烟
            // (crossZoneBattleConfigId=1)一致才能凑到一起,默认取 BattleUiStyle 常量
            uint config = _opt.BattleConfig ?? UI.Ugui.Battle.BattleUiStyle.Pvp1V1BattleConfigId;

            // 上一轮被脚本强杀(不发 LeaveGame)时 scene 仍持 InBattleComp,登录后会推
            // BattleReconnectS2C 把相位拉到 WaitingAction/Resolving;此时 JoinQueue 会被
            // BattleClient 前置拒绝且不改相位,_queuedSeen 永远为 false,只能空等 60s。
            // 直接判失败并把真实原因写进 RESULT,不让它伪装成"匹配服务没响应"。
            if (_battle.Phase != BattlePhase.None)
            {
                Fail("queue", $"battle phase on entry={_battle.Phase} (leftover battle/queue from the previous run; rerun after the scene side releases battle:lock)");
                return;
            }

            _stage = Stage.Queue;
            _queuedSeen = false;
            _lastBattleError = null;
            _deadline = Time.realtimeSinceStartup + _opt.QueueTimeout;
            Log($"stage=queue mode={_opt.AutoQueue} battle_config={config} player_id={_battle.MyPlayerId}");
            _battle.JoinQueue(mode, config);
        }

        private void HandlePhaseChanged(BattlePhase phase)
        {
            if (_finished) return;
            Log($"phase={phase}");
            if (_stage != Stage.Queue) return;
            if (phase == BattlePhase.Queued || phase == BattlePhase.Preparing) _queuedSeen = true;
            // 排队/准备阶段回落 None = 入队被拒 / 取消 / Preparing 15s 超时(BattleClient 已抛 OnError)
            if (phase == BattlePhase.None && _queuedSeen)
                Fail("queue", _lastBattleError ?? "queue phase fell back to None");
        }

        private void HandleBattleStart(BattleStartS2C ev)
        {
            if (_finished || ev == null) return;
            if (!string.IsNullOrEmpty(_opt.AppearanceId))
            {
                BattleActorState self = null;
                if (ev.State != null)
                    foreach (var actor in ev.State.Actors)
                        if (actor.ActorId == _client.PlayerId) { self = actor; break; }
                if (self == null || self.AppearanceId != _opt.AppearanceId)
                {
                    Fail("appearance_battle", $"expected={_opt.AppearanceId} snapshot={self?.AppearanceId ?? "missing"}");
                    return;
                }
                Log($"appearance_battle player_id={_client.PlayerId} appearance_id={self.AppearanceId}");
            }
            _battleId = ev.BattleId != 0 ? ev.BattleId : ev.State?.BattleId ?? 0;
            _turns = 0;
            _directTurns = 0;
            _lastRound = ev.State?.RoundIndex ?? 0;
            _stage = Stage.Battle;
            _deadline = Time.realtimeSinceStartup + _opt.BattleTimeout;
            if (_opt.AutoBattle && _battle != null) _battle.AutoBattleLatched = true; // 幂等,Start 已置
            MarkShot("start");
            BeginShots();   // 默认从开局开始截(已在跑则幂等)
            Log($"BattleStart battle_id={_battleId} round={_lastRound} actors={ev.State?.Actors.Count ?? 0} autoBattle={_opt.AutoBattle}");
            if (!string.IsNullOrEmpty(_opt.AppearanceId))
            {
                _appearanceBattleViewVerified = false;
                StartCoroutine(VerifyBattleAppearance(_battleId));
            }
        }

        private System.Collections.IEnumerator VerifyBattleAppearance(ulong battleId)
        {
            var appearance = QdaoCharacterCatalog.Find(_opt.AppearanceId)?.ResolveAppearance();
            if (appearance == null) { Fail("appearance_battle_view", "complete artwork for the same identity does not exist"); yield break; }
            var untilView = Time.realtimeSinceStartup + 15f;
            bool sawIdle = false;
            var movingFrames = new HashSet<string>();
            Vector2 previous = default;
            bool positioned = false;
            while (!_finished && _battleId == battleId && !_appearanceBattleViewVerified)
            {
                yield return new WaitForEndOfFrame();
                if (_finished || _battleId != battleId) yield break;
                var screen = BattleUiRoot.Instance?.ActiveBattleScreen;
                if (screen == null || !screen.TryGetAppearanceView(_client.PlayerId, out var view, out var portrait) ||
                    view.BodyImage == null || !view.BodyImage.isActiveAndEnabled ||
                    view.Root.GetComponent<CanvasGroup>()?.alpha < .95f)
                {
                    if (Time.realtimeSinceStartup > untilView) Fail("appearance_battle_view", "timed out waiting for the live BattleScreen/Body/Portrait");
                    continue;
                }
                var body = view.BodyImage.sprite;
                var expectedPortrait = QdaoCharacterCatalog.LoadPortrait(_opt.AppearanceId);
                if (view.CharacterId != _opt.AppearanceId || view.LastState?.AppearanceId != _opt.AppearanceId ||
                    expectedPortrait == null || portrait.sprite != expectedPortrait ||
                    !TryBattleFrameResource(appearance, body, out var path, out var walking))
                { Fail("appearance_battle_view", "battle character/portrait/body frame does not match the persisted identity"); yield break; }
                var geometry = appearance.GeometryForResource(path);
                if (!geometry.Matches(body) || Resources.Load<Texture2D>(path) != body.texture)
                { Fail("appearance_battle_view", "body texture, frame size, PPU or pivot does not match the contract: " + path); yield break; }
                var position = view.Root.anchoredPosition;
                float distance = positioned ? Vector2.Distance(previous, position) : 0f;
                previous = position;
                positioned = true;
                string capture = null;
                if (!walking && !sawIdle)
                {
                    sawIdle = true;
                    capture = CaptureAppearanceFrame("appearance_battle_idle");
                    if (_finished) yield break;
                    Log($"appearance_battle_idle player_id={_client.PlayerId} appearance_id={view.CharacterId} resource={path} width={geometry.Width} ppu={N(geometry.PixelsPerUnit)} pivot=0.5,0.08 screenshot={capture ?? "disabled"}");
                }
                if (walking && distance > .001f && movingFrames.Add(path))
                {
                    if (movingFrames.Count == 1) capture = CaptureAppearanceFrame("appearance_battle_walk");
                    if (_finished) yield break;
                    Log($"appearance_battle_walk player_id={_client.PlayerId} appearance_id={view.CharacterId} resource={path} width={geometry.Width} ppu={N(geometry.PixelsPerUnit)} delta_pixels={N(distance)} screenshot={capture ?? "none"}");
                }
                if (sawIdle && movingFrames.Count >= 2)
                {
                    _appearanceBattleViewVerified = true;
                    Log($"appearance_battle_view player_id={_client.PlayerId} appearance_id={view.CharacterId} battle_id={battleId} version={appearance.Version} idle=true walk_frames={movingFrames.Count} portrait={portrait.sprite.name} source=actual_BattleScreen");
                }
            }
        }

        private static bool TryBattleFrameResource(QdaoCharacterCatalog.Appearance appearance, Sprite sprite,
            out string path, out bool walking)
        {
            path = null;
            walking = false;
            if (sprite == null) return false;
            // Match only the already displayed sprite, then load that single path for identity proof.
            // This does not preload either direction or manufacture a frame for the presenter.
            foreach (var direction in new[] { "E", "W" })
            {
                string idle = appearance.IdleResourcePath(direction);
                if (sprite.name == idle || appearance.IsHd && sprite.name == appearance.Id + "_idle_" + direction + "_00")
                { path = idle; return true; }
                for (int frame = 0; frame < appearance.FrameCount; frame++)
                {
                    string candidate = appearance.FrameResourcePath(direction, frame);
                    if (sprite.name != candidate && !(appearance.IsHd && sprite.name == appearance.Id + "_run_" + direction + "_" + frame.ToString("00"))) continue;
                    path = candidate;
                    walking = true;
                    return true;
                }
            }
            return false;
        }

        private string CaptureAppearanceFrame(string marker)
        {
            if (!ShotsEnabled) return null;
            Texture2D capture = null;
            try
            {
                System.IO.Directory.CreateDirectory(_opt.ShotDir);
                string file = System.IO.Path.Combine(_opt.ShotDir, $"{_opt.LogTag}_{_shotSeq++:0000}_{marker}.png");
                capture = ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(file, capture.EncodeToPNG());
                return System.IO.Path.GetFullPath(file);
            }
            catch (Exception e) { Fail("appearance_battle_capture", e.Message); return null; }
            finally { if (capture != null) Destroy(capture); }
        }

        private void HandleTurnResult(TurnResultS2C ev)
        {
            if (_finished || ev == null) return;
            if (_battleId != 0 && ev.BattleId != 0 && ev.BattleId != _battleId) return;
            _turns++;
            _lastRound = ev.RoundIndex;
            // 直接看链路本身(不经 BattleClient 的就绪判定):直连已验证、且服务的正是本局
            var link = _client?.BattleLink;
            bool direct = link != null && link.IsVerified && (_battleId == 0 || link.BattleId == _battleId);
            if (direct) _directTurns++;
            MarkShot($"turn{_turns}");
            Log($"Turn battle_id={_battleId} round={ev.RoundIndex} events={ev.Events.Count} turns={_turns} direct={(direct ? 1 : 0)}");
        }

        private void HandleBattleEnd(BattleEndS2C ev)
        {
            if (_finished || ev == null) return;
            // 登录时 scene 可能补推离线期间结束的上一局 BattleEnd(BattleClient 在
            // 无战斗上下文时已丢弃);这里再按 battle_id 过滤一次,只认本局
            if (_battleId == 0 || (ev.BattleId != 0 && ev.BattleId != _battleId))
            {
                Log($"ignore stale BattleEnd battle_id={ev.BattleId} (current={_battleId})");
                return;
            }
            MarkShot("end");
            // direct_turns:从直连收到的回合结果数(对齐服务端 robot 的 a_direct_turns 断言口径)
            Log($"BattleEnd battle_id={_battleId} outcome={ev.Outcome} turns={_turns} last_round={_lastRound} direct_turns={_directTurns}");
            // 对齐 robot 的 turn-count 断言:开局即终局(一回合没打)不算打完。
            // 已知会命中的既有缺陷:上一局阵亡玩家带 0 血再入队,引擎开局即判负。
            if (_turns < 1)
            {
                Fail("battle", $"zero_turns battle_id={_battleId} outcome={ev.Outcome} (battle ended at start; expected turns >= 1)");
                return;
            }
            // 收缩后的不变量(turn-based §22 D74 / §19.3 第 4 步判据):回合结果全部经战斗直连到达
            if (_directTurns != _turns)
            {
                Fail("battle_direct", $"direct_turns={_directTurns} turns={_turns} battle_id={_battleId}" +
                                      " (expected equal: the direct link is the only battle channel, but turn results arrived while it was not ready)");
                return;
            }
            if (!string.IsNullOrEmpty(_opt.AppearanceId)) StartCoroutine(FinishAfterBattleAppearance(ev));
            else Finish(true, $"RESULT=PASS battle_id={_battleId} outcome={ev.Outcome} turns={_turns} gate={_client?.AssignedGate ?? "-"}");
        }

        private System.Collections.IEnumerator FinishAfterBattleAppearance(BattleEndS2C ev)
        {
            // The network can deliver BattleEnd before the existing presenter finishes the last turn.
            float until = Time.realtimeSinceStartup + 15f;
            while (!_finished && !_appearanceBattleViewVerified && Time.realtimeSinceStartup < until) yield return null;
            if (_finished) yield break;
            if (!_appearanceBattleViewVerified)
            { Fail("appearance_battle_view", "live battle never showed the matching portrait, an idle frame and at least two walking frames while moving"); yield break; }
            Finish(true, $"RESULT=PASS battle_id={_battleId} outcome={ev.Outcome} turns={_turns} gate={_client?.AssignedGate ?? "-"}");
        }

        private void HandleBattleError(string shownText)
        {
            if (_finished) return;
            // 事件只带给玩家看的文案,随界面语言变:原文放进 shown_text 当数据,能检索的是前面的英文。
            _lastBattleError = $"battle error phase={_battle?.Phase} shown_text=\"{shownText}\"";
            Debug.LogWarning($"{_prefix} {_lastBattleError}");
            // 排队阶段的错误若没伴随相位回落(JoinQueue 前置拒绝 / 迟到的 ErrInBattle 响应,
            // 相位仍是重连恢复的 WaitingAction 等),HandlePhaseChanged 永远等不到 None,
            // 这里直接判失败;正常的入队失败(Queued → None)仍由 HandlePhaseChanged 收口。
            if (_stage == Stage.Queue && _battle != null
                && _battle.Phase != BattlePhase.Queued && _battle.Phase != BattlePhase.Preparing)
            {
                Fail("queue", _lastBattleError);
            }
        }

        private void HandleDisconnected()
        {
            if (_finished) return;
            Fail(_stage.ToString().ToLowerInvariant(), "disconnected from server");
        }

        private void HandleBattleChannelReady()
        {
            if (_finished) return;
            // 排障用:就绪时 BattleClient 已补拉权威状态并按记忆补发自动战斗
            Log($"battle_direct ready battle_id={_battleId} turns={_turns} direct_turns={_directTurns}");
        }

        private void HandleBattleChannelFailed(string _)
        {
            if (_finished) return;
            // 恢复预算已用完(同票重连 + 退避补签都失败):收缩后没有 gate 回落,本局只能靠服务端超时默认出手,
            // 自动驾驶等不出可信结论 —— 立即失败,不空等战斗总超时
            var link = _client?.BattleLink;
            Fail("battle_direct", $"direct link recovery budget used up battle_id={_battleId} turns={_turns} direct_turns={_directTurns} " +
                                  $"link_state={link?.State} endpoint={link?.Assignment?.Host ?? "-"}:{link?.Assignment?.Port ?? 0}");
        }

        // ── 跨 zone 传送验收(-travelZone)────────────────────
        // 目的:把"场景内发 TravelToZone → msg 124 → 连到目标 zone 的 gate → 重跑 Login+EnterGame → 进场"
        // 变成一条可离线判定的流水线(服务端 docs/design/cross-zone-scene-travel.md 阶段 2)。
        // 判据:
        //   * **gate 地址必须变**:本地部署各 zone 的 gate 端口不同,地址没变 = 其实没换区
        //     (与 stage=in_game 的落区证据同一口径)。服务端若把"目标区 = 当前区"当普通换图处理,
        //     这里会按 FAIL 报出来,而不是假装传送成功;
        //   * 角色 id 不能变:重定向沿用当前角色(票据也绑了 player_id),变了就是串号;
        //   * 目标地图只打印不判死(scene_match=):目标 zone 的 login 可以自己指定落点,
        //     scene_manager 那边是"请求指定了就以请求为准",客户端没法断言必须相等。
        // 失败来源三条,谁先到算谁:同步拒绝(onError)、在老 gate 上收到的失败 tip、断线(HandleDisconnected)。

        private void BeginTravelStage()
        {
            _stage = Stage.Travel;
            _travelPhase = "request";
            _deadline = Time.realtimeSinceStartup + _opt.TravelTimeout;
            _travelGateBefore = _client.AssignedGate;
            _travelPlayerBefore = _client.PlayerId;
            Log($"stage=travel_begin target_zone={_opt.TravelZone} scene_config={_opt.TravelScene} " +
                $"gate_before={_travelGateBefore ?? "-"} player_id={_travelPlayerBefore}");

            if (_client.ZoneTravel == null)
            {
                Fail("travel", "GameClient.ZoneTravel not initialized");
                return;
            }
            _client.OnSceneEntered += HandleTravelSceneEntered;
            _client.OnServerTip += HandleTravelTip;
            _travelHooked = true;
            _app.Run(_client.ZoneTravel.TravelToZone(_opt.TravelZone, _opt.TravelScene,
                () =>
                {
                    if (_finished) return;
                    _travelPhase = "accepted";
                    Log("stage=travel_accepted (waiting for msg 124 redirect)");
                },
                _ => Fail("travel", _client.LastFlowFailure)));
        }

        private void UnhookTravel()
        {
            if (!_travelHooked || _client == null) return;
            _travelHooked = false;
            _client.OnSceneEntered -= HandleTravelSceneEntered;
            _client.OnServerTip -= HandleTravelTip;
        }

        private void HandleTravelTip(TipInfoMessage tip)
        {
            if (_finished || _stage != Stage.Travel) return;
            // 只认"还在老 gate 上"收到的 tip:那是源 scene 在说传送没成(此时它已解冻,玩家留在原地)。
            // 重定向一旦接管,老连接的消息派发就被摘掉了,之后的 tip 全来自目标 zone 的登录/进场流程,
            // 与传送成败无关,不能拿来判失败。
            if (_client.IsRedirecting || _client.AssignedGate != _travelGateBefore) return;
            Fail("travel", $"server tip={tip?.Id} phase={_travelPhase}");
        }

        private void HandleTravelSceneEntered(SceneInfoComp scene)
        {
            if (_finished || _stage != Stage.Travel) return;
            _travelPhase = "scene_entered";
            StartCoroutine(TravelSettleRoutine(scene?.SceneConfigId ?? 0));
        }

        /// <summary>
        /// NotifyEnterScene 到达的那一帧,RedirectFlow 还差最后一步(下一帧才置 InGame、跑完 finally)。
        /// 等整条重登录管线真正收尾再下结论,PASS 才意味着"目标 zone 上是一个完整可用的会话"。
        /// 等不到由 Update 的阶段超时兜底(Fail 置 _finished,这里的循环随之退出)。
        /// </summary>
        private System.Collections.IEnumerator TravelSettleRoutine(uint arrivedSceneConfig)
        {
            while (!_finished && (_client.IsRedirecting || !_client.InGame)) yield return null;
            if (_finished) yield break;

            string gateAfter = _client.AssignedGate;
            ulong playerAfter = _client.PlayerId;
            bool moved = gateAfter != _travelGateBefore;
            bool samePlayer = playerAfter == _travelPlayerBefore;
            string sceneMatch = _opt.TravelScene == 0 ? "n/a" : (arrivedSceneConfig == _opt.TravelScene ? "true" : "false");
            string detail = $"stage=travel target_zone={_opt.TravelZone} gate_before={_travelGateBefore ?? "-"} " +
                            $"gate_after={gateAfter ?? "-"} player_before={_travelPlayerBefore} player_after={playerAfter} " +
                            $"scene_config={arrivedSceneConfig} scene_match={sceneMatch}";
            if (!moved) { Finish(false, $"RESULT=FAIL {detail} reason=gate address unchanged (no real zone change)"); yield break; }
            if (!samePlayer) { Finish(false, $"RESULT=FAIL {detail} reason=player id changed after redirect"); yield break; }
            Finish(true, $"RESULT=PASS {detail}");
        }

        // ── 移动验收(-moveTest)──────────────────────────
        // 目的:把"登录 → 首次移动 → 连续 WASD → 撞墙 → 点击寻路"变成可离线判定的
        // 一条流水线,验收 2026-09-05 的出生点/导航修复:
        //   * 出生点必须在客户端 WalkMask 上(服务器权威落位后自身 ActorCreate 的坐标);
        //   * 合法道路上的移动不能被服务器回拉(MoveReconcileCount 不增);
        //   * 绕过客户端 mask 硬冲墙时服务器必须回 MoveAck 纠偏(证明服务端导航是这张图);
        //   * 点击寻路能到达。
        // 关键日志行(tools/run_move_test.ps1 按此解析):
        //   move: spawn feet=(x,y,z) walkable=True|False
        //   move: wasd dir=… from=… to=… moved=… walkable=…
        //   move: wall … / move: server_wall … / move: path …
        //   RESULT=PASS stage=move_test spawn=… final=… acks=N snaps=0  或 RESULT=FAIL stage=move_test reason=…
        // 移动全部走 TianyongPlayerController 的真实路径(SetDebugDirection 等价于按住 WASD,
        // SetDestination 等价于点击),网络消息与人手操作完全一致。

        private static readonly (string Name, Vector3 Dir)[] WasdDirections =
        {
            ("W(+Z)", Vector3.forward),
            ("D(+X)", Vector3.right),
            ("S(-Z)", Vector3.back),
            ("A(-X)", Vector3.left),
        };

        // 日志被 run_move_test.ps1 用正则解析:小数点必须是 '.',与 OS 区域无关
        private static string F(Vector3 v)
            => string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);

        private static string N(float f, string fmt = "F2") => f.ToString(fmt, CultureInfo.InvariantCulture);

        // Unity 的 == null 对已销毁组件返回 true;角色被 Despawn/重进场景后继续用 ctrl 会抛
        // MissingReferenceException 把协程静默掐死,只剩超时。每个阶段的 yield 之后都查一次。
        private bool MoveCtrlGone(TianyongPlayerController ctrl)
        {
            if (ctrl != null && ctrl.Motor != null) return false;
            Fail("move_test", $"local actor/controller destroyed phase={_movePhase} (scene re-entry/disconnect/ActorDestroy)");
            return true;
        }

        private TianyongPlayerController _moveCtrl;

        /// <summary>任何退出路径都把脚本驱动关掉,免得下一个控制器/真人输入被残留标志影响。</summary>
        private void ResetMoveDrive()
        {
            var ctrl = _moveCtrl;
            _moveCtrl = null;
            if (ctrl == null || ctrl.Motor == null) return;
            ctrl.SetDebugDirection(Vector3.zero);
            ctrl.SetDebugIgnoreMask(false);
        }

        private static float DistXZ(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private System.Collections.IEnumerator MoveTestRoutine()
        {
            // 1. 等本地角色 + 控制器就绪(自身 ActorCreate → SetLocalPlayer → AttachLocalController)
            _movePhase = "wait_local";
            TianyongPlayerController ctrl = null;
            float waitUntil = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < waitUntil)
            {
                if (_finished) yield break;
                var world = _client.World;
                if (world != null && world.HasLocalPlayer &&
                    world.TryGetActor(world.LocalEntity, out var view) && view.Go != null)
                {
                    ctrl = view.Go.GetComponent<TianyongPlayerController>();
                    if (ctrl != null && ctrl.Motor != null && ctrl.Navigation != null) break;
                    ctrl = null;
                }
                yield return null;
            }
            if (ctrl == null)
            {
                Fail("move_test", "local actor/movement controller not ready within 15s (own ActorCreate not received or map not loaded)");
                yield break;
            }
            _moveCtrl = ctrl;
            // 让进场时可能的本地兜底落位 + MoveStop 上报先跑完
            yield return new WaitForSecondsRealtime(0.8f);
            if (MoveCtrlGone(ctrl)) yield break;

            var nav = ctrl.Navigation;
            var spawn = ctrl.FeetPosition;
            var spawnWalkable = nav.IsWalkable(spawn);
            int acks0 = _client.MoveAckCount;
            int snaps0 = _client.MoveReconcileCount;
            Log($"move: spawn feet={F(spawn)} walkable={spawnWalkable} acks={acks0} snaps={snaps0}");
            if (!spawnWalkable)
            {
                Fail("move_test", $"spawn is not walkable feet={F(spawn)}");
                yield break;
            }

            // 2. 连续 WASD:四个方向各按 1.2s。合法移动不能被回拉。
            _movePhase = "wasd";
            float maxMoved = 0f;
            foreach (var (name, dir) in WasdDirections)
            {
                if (_finished) yield break;
                var from = ctrl.FeetPosition;
                int snapsBefore = _client.MoveReconcileCount;
                ctrl.SetDebugDirection(dir);
                yield return new WaitForSecondsRealtime(1.2f);
                if (MoveCtrlGone(ctrl)) yield break;
                ctrl.SetDebugDirection(Vector3.zero);
                // 停下后再等一拍:MoveStop 发出、可能的 MoveAck 回来
                yield return new WaitForSecondsRealtime(0.4f);
                if (MoveCtrlGone(ctrl)) yield break;
                var to = ctrl.FeetPosition;
                var moved = DistXZ(from, to);
                var walkable = nav.IsWalkable(to);
                int snapped = _client.MoveReconcileCount - snapsBefore;
                maxMoved = Mathf.Max(maxMoved, moved);
                Log($"move: wasd dir={name} from={F(from)} to={F(to)} moved={N(moved)} walkable={walkable} snaps={snapped}");
                if (!walkable)
                {
                    Fail("move_test", $"WASD {name} ended on a non-walkable point feet={F(to)}");
                    yield break;
                }
                if (snapped > 0)
                {
                    Fail("move_test", $"WASD {name} legal move snapped back by server snaps={snapped} from={F(from)} to={F(to)}");
                    yield break;
                }
            }
            if (maxMoved < 2f)
            {
                Fail("move_test", $"WASD max displacement over four directions is only {N(maxMoved)}m; actor is stuck");
                yield break;
            }

            // 3. 客户端撞墙:找最近的不可走方向,硬按过去,mask 必须挡住(不穿墙、不被回拉)。
            _movePhase = "wall";
            var here = ctrl.FeetPosition;
            string wallName = null;
            Vector3 wallDir = Vector3.zero;
            float wallDist = float.PositiveInfinity;
            foreach (var (name, dir) in WasdDirections)
            {
                for (float d = 1f; d <= 60f; d += 1f)
                {
                    if (nav.IsWalkable(here + dir * d)) continue;
                    if (d < wallDist)
                    {
                        wallDist = d;
                        wallDir = dir;
                        wallName = name;
                    }
                    break;
                }
            }
            if (wallName == null)
            {
                Log("move: wall skipped (no blocked cell within 60m in any axis direction)");
            }
            else
            {
                var from = ctrl.FeetPosition;
                int snapsBefore = _client.MoveReconcileCount;
                float hold = Mathf.Clamp(wallDist / 9f + 1.5f, 2f, 8f);
                ctrl.SetDebugDirection(wallDir);
                yield return new WaitForSecondsRealtime(hold);
                if (MoveCtrlGone(ctrl)) yield break;
                ctrl.SetDebugDirection(Vector3.zero);
                yield return new WaitForSecondsRealtime(0.4f);
                if (MoveCtrlGone(ctrl)) yield break;
                var to = ctrl.FeetPosition;
                var along = Vector3.Dot(to - from, wallDir);
                var walkable = nav.IsWalkable(to);
                int snapped = _client.MoveReconcileCount - snapsBefore;
                Log($"move: wall dir={wallName} wall_at={N(wallDist, "F0")}m hold={N(hold, "F1")}s from={F(from)} to={F(to)} along={N(along)} walkable={walkable} snaps={snapped}");
                if (!walkable || along > wallDist + 0.5f)
                {
                    Fail("move_test", $"client wall penetration dir={wallName} along={N(along)}m wall_at={N(wallDist, "F0")}m walkable={walkable}");
                    yield break;
                }
                if (snapped > 0)
                {
                    Fail("move_test", $"legal stop at wall snapped back by server snaps={snapped} to={F(to)}");
                    yield break;
                }

                // 4. 服务端撞墙:绕过客户端 mask 硬冲进墙 1.5s(约 13m),服务器必须回 MoveAck 把人拉回。
                //    没有 ack = 服务端对这张图没有导航(旧 bin 被拒注册后 fail-open),验收不过。
                _movePhase = "server_wall";
                from = ctrl.FeetPosition;
                int acksBefore = _client.MoveAckCount;
                snapsBefore = _client.MoveReconcileCount;
                ctrl.SetDebugIgnoreMask(true);
                ctrl.SetDebugDirection(wallDir);
                yield return new WaitForSecondsRealtime(1.5f);
                if (MoveCtrlGone(ctrl)) yield break;
                ctrl.SetDebugDirection(Vector3.zero);
                ctrl.SetDebugIgnoreMask(false);
                // 等最后一个 MoveStop 的裁决回来(静止时 GameClient 会应用任何幅度的 ack,
                // 所以最终位置 = 服务器的阻挡点,而不是停在墙里等下一次移动)
                yield return new WaitForSecondsRealtime(1.0f);
                if (MoveCtrlGone(ctrl)) yield break;
                to = ctrl.FeetPosition;
                along = Vector3.Dot(to - from, wallDir);
                walkable = nav.IsWalkable(to);
                int acksGot = _client.MoveAckCount - acksBefore;
                snapped = _client.MoveReconcileCount - snapsBefore;
                Log($"move: server_wall dir={wallName} wall_at={N(wallDist, "F0")}m from={F(from)} to={F(to)} along={N(along)} walkable={walkable} acks={acksGot} snaps={snapped}");
                if (acksGot == 0)
                {
                    Fail("move_test", $"no MoveAck after bypassing the client mask into the wall dir={wallName} (server has no navigation or does not validate) to={F(to)}");
                    yield break;
                }
                if (!walkable || along > wallDist + 2.5f)
                {
                    Fail("move_test", $"still inside the wall after server correction along={N(along)}m wall_at={N(wallDist, "F0")}m walkable={walkable} to={F(to)}");
                    yield break;
                }
            }

            // 5. 点击寻路:挑一个 ≥8m、有路可达的合法目标,SetDestination 等价于点击地面。
            _movePhase = "path";
            var start = ctrl.FeetPosition;
            Vector3? target = null;
            Vector3[] offsets =
            {
                new(0f, 0f, -30f), new(0f, 0f, 30f), new(30f, 0f, 0f), new(-30f, 0f, 0f),
                new(20f, 0f, -20f), new(-20f, 0f, -20f), new(20f, 0f, 20f), new(-20f, 0f, 20f),
                new(0f, 0f, -15f), new(0f, 0f, 15f), new(15f, 0f, 0f), new(-15f, 0f, 0f),
            };
            foreach (var off in offsets)
            {
                if (!nav.TryFindNearestWalkable(start + off, out var cand)) continue;
                if (DistXZ(start, cand) < 8f) continue;
                var path = nav.FindPath(start, cand);
                if (path.Count < 2) continue;
                target = cand;
                break;
            }
            if (target == null)
            {
                Fail("move_test", $"no reachable path target >= 8m away from={F(start)}");
                yield break;
            }
            {
                int snapsBefore = _client.MoveReconcileCount;
                if (!ctrl.SetDestination(target.Value))
                {
                    Fail("move_test", $"SetDestination({F(target.Value)}) found no legal path");
                    yield break;
                }
                float pathDeadline = Time.realtimeSinceStartup + 25f;
                bool started = false;
                float idleSince = -1f;
                while (Time.realtimeSinceStartup < pathDeadline)
                {
                    if (_finished) yield break;
                    if (MoveCtrlGone(ctrl)) yield break;
                    if (ctrl.IsMoving) { started = true; idleSince = -1f; }
                    else if (started)
                    {
                        if (idleSince < 0f) idleSince = Time.realtimeSinceStartup;
                        else if (Time.realtimeSinceStartup - idleSince > 0.5f) break;
                    }
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(0.4f);
                if (MoveCtrlGone(ctrl)) yield break;
                var end = ctrl.FeetPosition;
                var remain = DistXZ(end, target.Value);
                var walkable = nav.IsWalkable(end);
                int snapped = _client.MoveReconcileCount - snapsBefore;
                Log($"move: path from={F(start)} target={F(target.Value)} end={F(end)} remain={N(remain)} started={started} walkable={walkable} snaps={snapped}");
                if (!started || remain > 1.5f)
                {
                    // 寻路阶段走正常 Update 路径,受 UI 键盘门控影响(脚本 WASD 阶段不受),
                    // 失败时把门控状态一起打出来,免得误判成导航问题
                    Fail("move_test", $"click-to-move did not arrive target={F(target.Value)} end={F(end)} remain={N(remain)} started={started} keyboardBlocked={GameplayInputGate.IsKeyboardBlocked}");
                    yield break;
                }
                if (snapped > 0)
                {
                    Fail("move_test", $"snapped back by server while pathing snaps={snapped}");
                    yield break;
                }
            }

            _movePhase = "done";
            var final = ctrl.FeetPosition;
            // 让最后一个 MoveStop 落地并被服务器存成"重登出生点"(下一次登录应从这里起)
            yield return new WaitForSecondsRealtime(0.5f);
            if (MoveCtrlGone(ctrl)) yield break;
            final = ctrl.FeetPosition;
            Finish(true,
                $"RESULT=PASS stage=move_test spawn={F(spawn)} final={F(final)} " +
                $"acks={_client.MoveAckCount - acks0} snaps={_client.MoveReconcileCount - snaps0} " +
                $"player_id={_client.PlayerId} gate={_client.AssignedGate ?? "-"}");
        }

        // ── 收尾 ─────────────────────────────────────────

        private void Fail(string stage, string reason)
        {
            if (_finished) return;
            Finish(false, $"RESULT=FAIL stage={stage} reason={reason}");
        }

        private void Finish(bool ok, string line)
        {
            if (_finished) return;
            _finished = true;
            _stage = Stage.Done;
            _deadline = 0f;
            ResetMoveDrive();
            UnhookTravel();
            if (ok) Log(line); else Debug.LogError($"{_prefix} {line}");

            var quit = _opt.QuitOnBattleEnd || (_opt.MoveTest && _opt.QuitOnMoveTestEnd) ||
                       (_opt.TravelZone != 0 && _opt.QuitOnTravelEnd);
            if (!quit)
            {
                _shotRunning = false;   // 不退出也停截图,避免一直写盘
                return;
            }
            int code = ok ? 0 : 1;
            // 截图模式下先把结算演出多截几帧再退(退早了最后几张写不出来)
            if (_shotRunning && isActiveAndEnabled)
            {
                StartCoroutine(FinishWithShots(code, line));
                return;
            }
            QuitNow(code, line);
        }

        private void Log(string message) => Debug.Log($"{_prefix} {message}");

        // ── 演出截图 ──────────────────────────────────────
        // 目的:让"战斗表现"可被离线验收 —— 播放器跑一局真实战斗,按固定间隔 + 关键事件
        // (开局/每回合/终局)截帧到磁盘,再拿这些帧与参考录像逐项比对(阵型、伤害数字、
        // 特效、命令环)。默认关闭;只有传 -shotDir 才有任何开销。

        /// <summary>标记下一张截图的事件标签(截完即清回 tick)。</summary>
        private void MarkShot(string marker)
        {
            if (!ShotsEnabled) return;
            _shotMarker = marker;
        }

        private bool ShotsEnabled => _opt != null && !string.IsNullOrEmpty(_opt.ShotDir);

        private void BeginShots()
        {
            if (!ShotsEnabled || _shotRunning) return;
            try
            {
                System.IO.Directory.CreateDirectory(_opt.ShotDir);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{_prefix} cannot create screenshot directory, screenshots disabled dir={_opt.ShotDir} error={e.Message}");
                _opt.ShotDir = null;
                return;
            }
            _shotRunning = true;
            Log($"shots begin dir={_opt.ShotDir} interval={_opt.ShotInterval}s superSize={_opt.ShotSuperSize} max={_opt.ShotMax}");
            StartCoroutine(ShotLoop());
        }

        private System.Collections.IEnumerator ShotLoop()
        {
            var wait = new WaitForEndOfFrame();
            float next = 0f;
            while (_shotRunning && _shotSeq < _opt.ShotMax)
            {
                yield return wait;
                // 事件打点的帧立刻截,其余按间隔截
                bool marked = _shotMarker != null && _shotMarker != "tick";
                if (!marked && Time.realtimeSinceStartup < next) continue;
                CaptureNow(marked ? _shotMarker : "tick");
                next = Time.realtimeSinceStartup + Mathf.Max(0.05f, _opt.ShotInterval);
                _shotMarker = "tick";
            }
        }

        /// <summary>当帧结束时把屏幕写盘;必须在 WaitForEndOfFrame 之后调用。</summary>
        private void CaptureNow(string marker)
        {
            string safeTag = string.IsNullOrEmpty(_opt.LogTag) ? "auto" : _opt.LogTag;
            string name = $"{safeTag}_{_shotSeq:0000}_{marker}.png";
            try
            {
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_opt.ShotDir, name),
                    Mathf.Max(1, _opt.ShotSuperSize));
                _shotSeq++;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{_prefix} screenshot failed name={name} error={e.Message}");
            }
        }

        /// <summary>终局后再多截几帧(结算面板要时间弹出),然后才允许退出。</summary>
        private System.Collections.IEnumerator FinishWithShots(int code, string line)
        {
            var wait = new WaitForEndOfFrame();
            for (int i = 0; i < 6 && _shotSeq < _opt.ShotMax; i++)
            {
                yield return wait;
                CaptureNow(i == 0 ? "final" : "settle");
                // 结算演出是逐条飞入的,隔几帧再截下一张
                for (int f = 0; f < 12; f++) yield return null;
            }
            _shotRunning = false;
            Log($"shots done count={_shotSeq} dir={_opt.ShotDir}");
            QuitNow(code, line);
        }

        private void QuitNow(int code, string line)
        {
            Log($"quit exit_code={code}");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(code);
#endif
        }
    }
}
#endif
