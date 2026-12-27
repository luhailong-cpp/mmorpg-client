using System;
using System.Collections;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Attribute;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.FestivalBeast;
using MmorpgClient.Game.Jianghu;
using MmorpgClient.Game.Pet;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Tournament;
using MmorpgClient.Game.Role;
using MmorpgClient.Game.Season;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.Game.TacticalPuzzle;
using MmorpgClient.Game.TravelPass;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.Game.Skills;
using MmorpgClient.Game.Sync;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.Net;
using MmorpgClient.World;
using UnityEngine;

// Top-level proto types from .proto files that declare no `package` are
// emitted into the global namespace by protoc. Loginpb.* lives in the
// `Loginpb` namespace because login.proto declares `package loginpb;`.
using Loginpb;
using MmorpgClient.Localization;

namespace MmorpgClient.Game
{
    /// <summary>
    /// High-level facade that drives the login -> enter scene -> cast skill flow.
    /// Owns the HTTP gateway client and the persistent gate TCP connection.
    /// All callbacks fire on the Unity main thread (driven by <see cref="Tick"/>).
    ///
    /// Multi-node aware: which zone/gate/login instance serves this session is
    /// decided per-EnterZone by the gateway + login services; nothing here pins
    /// a fixed node. Server-pushed RedirectToGateNotify (cross-zone / gate
    /// migration) is handled transparently by reconnecting to the new gate.
    /// </summary>
    public sealed partial class GameClient : IRpcChannel, IDisposable
    {
        private readonly GatewayHttpClient _http;
        private readonly MuduoCodec _codec;
        private IFramedConnection _gate;

        // 大厅连接上的在途请求-响应调用。回包只按 MessageContent.id 认领:服务端每条请求回包都回显
        // ClientRequest.id(路由 / 直连 / scene / gate 拒绝信封,服务端仓 docs/design/client-rpc-callback.md §3),
        // 早先「id 为 0 时按 message_id 先进先出」的兜底已删 —— 它会把超时后迟到的回包错配给下一次同号请求。
        private readonly OutstandingCalls _calls;

        private readonly Dictionary<uint, Action<MessageContent>> _notifyHandlers = new();
        // Persisted appearance_id owns identity. Empty IDs from legacy saves
        // retain class/gender mapping; scene entity handles never select a body.
        private readonly Dictionary<ulong, AccountSimplePlayer> _knownRoles = new();
        private readonly Dictionary<ulong, string> _sceneAppearances = new();

        private long _accessTokenExpire;       // unix seconds
        private int _tokenRefreshFailures;     // 局内换令牌连续失败的次数,拿到新令牌清零
        private double _nextTokenRefreshAt;    // 局内下一次可以换令牌的时刻(MonotonicSeconds)
        private bool _enteredScene;            // set by NotifyEnterScene
        // EnterGame 已被受理、正在等 NotifyEnterScene 的那一段(EnterGameAndWaitScene 的等待循环)。
        // 单独一个布尔而不是拿 !InGame 反推:游戏内换图失败也会收到同一个码(kEnterSceneFailed),
        // 那条路不在等进场,不能被这里的快速收口误伤。
        private bool _awaitingSceneEntry;
        // 等进场期间收到的进场失败 tip(0 = 没收到);判据见 IsEnterFailureTip。
        // 刻意**不**随 DisconnectInternal 清零:服务端推完进场失败 tip 常紧跟断线或踢线,tip 与断线哨兵
        // 会在同一次 Poll 里先后派发;断线若抹掉它,等入场循环只能判成"连接已断开",丢掉真正的原因。
        // 复位点只有一个:唯一读者 EnterGameAndWaitScene 在发出 EnterGame 之前自行复位;写入方(msg 23 处理器)
        // 只在 _awaitingSceneEntry 为真时写,而那个标志照常随断线清。以后新增读者必须自己复位。
        private uint _enterFailedTipId;
        // 本次管线是不是被"服务端明说进场失败"收掉的。与 _awaitingSceneEntry 不同,它**不**随 DisconnectInternal 清零:
        // FailPipeline 先拆连接、后回调 onError,回调里还要靠它决定要不要把这次的原因拼进切服失败的文案。
        // 每次 EnterGameAndWaitScene / RedirectFlow 换连接前复位。
        private bool _enterRejectedByServer;
        private bool _redirecting;             // RedirectToGateNotify flow active
        // 收到 msg 124 之后被搬走的旧 gate 连接:RedirectFlow 摘掉它的派发时记下,换连接 / 断线时清掉。
        // 旧 gate 对 124 之后到达的请求一律回 1003(确定未执行),而它的回包客户端已不再派发;所以从这一刻起
        // 对它的发送当场以 NotSent 失败(可在新连接上重试),不再登记成在途、拖到换连接时变成「结果未知」。
        // 服务端仓 docs/design/client-request-ordering.md O9、§4.6。
        private IFramedConnection _retiredGate;
        private ulong _redirectPlayerId;       // 重定向前的角色 id(重连后沿用,不重新选角)
        // 本次 EnterGame 请求的角色 id。应答回来之前 PlayerId 仍是 0,而重定向推送(Kafka → gate)
        // 可能先于应答到达、并作废那条等应答的管线 —— 那时只能靠它沿用角色,见 ResolveRedirectPlayerId。
        private ulong _enterRequestPlayerId;
        private uint _redirectZoneId;          // 重定向目标 gate 所属的 zone(票据只读解析;解析不出时是重定向前的旧值)
        private int _redirectHops;             // 连续跟随的重定向次数(环路熔断;成功进场、EnterZone 与玩家主动传送时归零)
        // 重定向前的战斗直连 battle_id:换连接会 Close 链路并清掉它,新连接进场后据此补签重建。链式重定向(搬到新 gate 的
        // 途中又收到一条 msg 124)时上一段的成功回调不会再跑,所以放在字段里交给下一段,最后进场的那一段负责重建。
        private ulong _redirectBattleId;
        // 重定向世代:每启动一段 RedirectFlow +1。被下一段接管的旧协程退出时据此得知 _redirecting 已不归它管,不去清。
        private int _redirectGen;
        // 跨 zone 传送在途:TravelToZone 已发出,正在等 msg 124(成了)或失败 tip(没成)。
        // 只覆盖"还连着老 gate"的那一段 —— msg 124 一到就交棒给 _redirecting。
        // 收口点一共四个,缺一个就会把"传送中"卡死:msg 124、msg 23、断线、Tick 超时。
        private bool _travelPending;
        private float _travelDeadline;         // realtimeSinceStartup;_travelPending 的兜底期限
        // 当前连接被 gate 明确拒票(ClientTokenVerifyResponse.success=false),供验票等待当帧收口。
        // 它是每条连接的握手状态,只在 AdoptGate 复位;刻意**不**随 DisconnectInternal 清:gate 拒票后紧跟
        // shutdown,拒绝应答与断线哨兵常在同一次 Poll 里先后派发,断线若清掉它,验票等待只能判成
        // "连接已断开",丢掉真正的原因。具体拒绝原因只进 "[gate] token rejected" 日志。
        private bool _tokenRejectedByGate;
        private bool _disconnectNotificationSent = true;
        private bool _disconnectInProgress;
        private bool _disposed;

        // 管线世代:每次 EnterZone / RedirectFlow 启动时 +1。旧管线协程在每个
        // yield 恢复点比对世代,不一致立即退出(不触发任何回调),防止用户
        // 重复点「进入」或重定向并发时,多条管线互踩共享的 _gate/_calls/
        // TokenVerified/_enteredScene 状态。
        private int _pipelineGen;

        public ulong PlayerId { get; private set; }
        /// <summary>
        /// 当前角色的归属修订号(过户一次加一),取自受理的 EnterGame 应答,与 PlayerId 同时置位、同时清零。
        /// 0 = 未知(旧服务端,或这次进场沿用了上一发仍在途的 EnterGame、没有拿到应答)。
        /// 本机待确认记录按它判断是不是角色换主人之前留下的(DurableRequestFileStore);未知时不作废任何记录。
        /// </summary>
        public ulong OwnerRevision { get; private set; }
        public string AccessToken { get; private set; }
        public string RefreshToken { get; private set; }
        public ActorWorld World { get; }
        public bool TokenVerified { get; private set; }
        public bool InGame { get; private set; }
        public ulong CurrentSceneId { get; private set; }
        public uint CurrentSceneConfigId { get; private set; }

        /// <summary>
        /// 当前 gate 连接地址 "ip:port"(assign-gate 分配或 RedirectToGateNotify 重定向后更新;
        /// 未连过为 null)。跨区验证用它当"落区证据":本地部署里各 zone 的 gate 端口不同,
        /// 两实例地址相同即说明其实进了同一个 zone(对齐服务端 robot 的 zone-placement 断言)。
        /// </summary>
        public string AssignedGate { get; private set; }
        /// <summary>构造本连接时使用的 HTTP 网关；联调门禁不读取可变的界面设置。</summary>
        public string GatewayBaseUrl { get; }

        /// <summary>
        /// "此刻人在哪个区"的单一真源:= 当前连着的那个 gate 所属的 zone;0 = 没连着(或还没过验票)。
        /// 置位点只有验票通过那一处(ConnectAndEnter):普通进入取 EnterZone 的 zoneId;重定向取服务端签发的
        /// 票据里的 target_zone_id(见 <see cref="ParseTicketZoneId"/>)。断线清零。
        /// UI 一律读它,不要自己旁路记账 —— 地图窗以前自记的"所在区"只在特定时序下更新,
        /// 记脏之后可去列表会滤掉真正的归属区,玩家在界面上回不了家
        /// (服务端 docs/design/cross-zone-scene-travel.md §12.5.4 CL-3)。
        /// 只用于展示与过滤,能不能去始终由服务端裁决。
        /// </summary>
        public uint CurrentZoneId { get; private set; }

        /// <summary>
        /// 最近一次 <see cref="OnDisconnected"/> 通知所带的原因:某个失败流程主动断线时是给人看的失败文案,
        /// 普通断线(对端关闭 / 未带传送失败码的踢线 / 主动 Disconnect)为 null;带传送失败码的踢线
        /// 见 <see cref="DescribeKickReason"/>。每次通知前都会重写,所以订阅者在回调里
        /// 读到的一定是"这一次"的原因;有值时 UI 应显示它,而不是用笼统的"连接已断开"盖掉。
        /// </summary>
        public string DisconnectReason { get; private set; }

        /// <summary>
        /// 统一 RPC 限流与按服务域熔断守卫：挂载在 <see cref="CallMethod{TResp}(uint, IMessage, MessageParser{TResp}, RpcDone{TResp}, float)"/>，
        /// 覆盖所有经大厅 gate 发出的业务 RPC，换连接与断线时统一清零。
        /// </summary>
        public RpcGuard RpcGuard { get; }

        /// <summary>只读检查：当前消息号是否既未被熔断、也还有限流配额（供界面置灰按钮用）。</summary>
        public bool CanSend(uint messageId) => RpcGuard.CanSend(messageId);

        /// <summary>
        /// 回合制战斗网络层(状态机 + battle/match 消息收发)。构造时经
        /// <see cref="DirectRoutingBattleTransport"/> 挂接:战斗 RPC 走 <see cref="BattleLink"/> 直连,
        /// 排队 / 切磋等走本管线(OnNotify/Call/SendOneWay);同一实例兼作直连就绪通道(IBattleChannel)。
        /// UI 路经 BattleClient.Instance 解析。
        /// </summary>
        public BattleClient Battle { get; }

        /// <summary>
        /// 近期战斗结果补查(服务端 docs/design/battle-result-recovery.md §7):每次落地查一次,收到没有上下文的终局再查一次,
        /// 玩家没看过的结果由 BattleUiRoot 补弹,展示之后确认已读。由 <see cref="Tick"/> 驱动。
        /// </summary>
        public BattleResultRecoveryClient BattleResults { get; }

        /// <summary>
        /// PVP 战报列表与回放拉取(docs/handoff/battle-report-replay-client.md):两条请求只走大厅连接(gate → match),
        /// 不建 battle 直连;纯请求-响应,不需要 Tick。
        /// </summary>
        public BattleReportClient BattleReports { get; }

        /// <summary>论剑排位首发 V1 网络层（RPC 448–451，走大厅 gate -> match 路由）。</summary>
        public RankedClient Ranked { get; }

        /// <summary>全服赛季战队锦标赛《群仙问道赛》V1 网络层（RPC 465–475，走大厅 gate -> match 路由）。</summary>
        public TournamentClient Tournament { get; }

        /// <summary>五行试炼志 V2 网络层（RPC 456–458，走大厅 gate -> scene 路由）。</summary>
        public TrialJournalClient TrialJournal { get; }

        /// <summary>万象残局坊 V1 网络层（RPC 575–581，走大厅 gate -> match 路由）。</summary>
        public TacticalPuzzleClient TacticalPuzzle { get; }

        /// <summary>赛季技能与赛季印网络层（RPC 453–455，走大厅 gate -> scene 路由）。</summary>
        public SeasonClient Season { get; }

        /// <summary>官方灵石百宝阁 V1 网络层（RPC 509–510，走大厅 gate -> scene 路由）。</summary>
        public SpiritShopClient SpiritShop { get; }

        /// <summary>青云游历手记网络层（RPC 526–529，走大厅 gate -> scene 路由）。</summary>
        public TravelPassClient TravelPass { get; }

        /// <summary>江湖恩怨与天墉生死状一期网络层（RPC 547–557，走大厅 gate 路由）。</summary>
        public JianghuClient Jianghu { get; }

        /// <summary>瑞兽迎春限时活动非视觉数据与恢复适配层（RPC 476–478，走大厅 gate -> scene 路由）。</summary>
        public FestivalBeastClient FestivalBeast { get; }

        /// <summary>
        /// 观战网络层(与 Battle 平行的只读状态机,消息号不同互不干扰)。
        /// 与 Battle 共用同一个 DirectRoutingBattleTransport(消息号不相交,注册覆盖语义不冲突)
        /// 与同一条战斗直连。
        /// </summary>
        public SpectateClient Spectate { get; }
        public BattleSpectateChatClient SpectateChat { get; }

        /// <summary>
        /// 角色属性加点网络层(docs/design/player-attribute-allocation.md)。与 Battle/Spectate
        /// 平行:各持一个无状态 GameClientBattleTransport,底层仍是同一条 gate 连接。
        /// 本身无定时器(纯请求-响应 + 一条 S2C 推送),不需要 Tick。
        /// </summary>
        public AttributeClient Attributes { get; }

        /// <summary>
        /// 战斗直连链路(turn-based-battle-server.md §18):客户端第二条 TCP 连接,直连 battle
        /// 节点、票据入场。落点分配经大厅 NotifyBattleAssigned 到达后由它建连;Battle / Spectate
        /// 的四条战斗 RPC 经 <see cref="DirectRoutingBattleTransport"/> 只走这条直连 —— gate 不中继战斗
        /// (turn-based §22 D66),直连未就绪时战斗 RPC 本地快速失败,由 BattleClient 推迟到就绪再发。
        /// 大厅断线即关闭(重连后由 NotifyBattleReconnect 触发补签重建)。
        /// </summary>
        public BattleDirectLink BattleLink { get; }

        /// <summary>
        /// 宝宝(宠物)网络层(docs/design/player-pet.md)。与 Attributes 平行:
        /// 各持一个无状态 GameClientBattleTransport,底层仍是同一条 gate 连接。
        /// 本身无定时器(纯请求-响应 + 一条 S2C 推送),不需要 Tick。
        /// </summary>
        public PetClient Pets { get; }

        /// <summary>
        /// 主角表现层层级状态机（基于 Inspiaaa/UnityHFSM）：仅承载客户端动画/特效/防误触预判，
        /// 订阅 <see cref="OnSelfActorStateChanged"/> 向服务端权威 <see cref="SelfActorState"/> 单向收敛，
        /// 由 <see cref="Tick"/> 在主线程推进，换场景与断线随 <see cref="ResetSelfActorStateFlags"/> 复位。
        /// </summary>
        public ProtagonistPresentationHfsm Presentation { get; }

        /// <summary>
        /// 角色技能书(服务端 docs/design/class-skills.md §4):ListSkills / UpgradeSkill 的业务适配器,
        /// 实现技能 UI 的 ISkillBookSource,由 AppBootstrap 绑到 SkillUiRoot。与 Attributes 平行,纯请求-响应,不需要 Tick。
        /// </summary>
        public SkillBookClient Skills { get; }
        /// <summary>率土式分卷宗技能制书、未学书架与主城名匠代打摊位业务适配器。</summary>
        public SkillCraftClient SkillCraft { get; }
        public DurableRequestFileStore TeamMatchRecovery { get; }
        public DurableRequestFileStore TeamActionRecovery { get; }

        public PlayerFeaturesClient Features { get; }

        /// <summary>
        /// 跨 zone 场景传送的调用点(服务端 docs/design/cross-zone-scene-travel.md CZ-7)。
        /// 所有引用"跑过 gen 才存在"的符号(MessageIds.TravelToZone、TravelToZoneRequest/Response)
        /// 的代码都关在 <see cref="ZoneTravelClient"/> 那一个文件里;本文件只提供在途状态与收口。
        /// </summary>
        public ZoneTravelClient ZoneTravel { get; }

        /// <summary>
        /// 落地恢复(服务端 docs/design/landing-recovery-sync-digest.md §4.3):每次落地(首登、重登、跨 zone 重定向的
        /// 第二条腿)向 scene 取一次按域版本摘要,与本地缓存比对后只让变了的域回源拉取。由 <see cref="Tick"/> 驱动;
        /// GetSyncDigest / NotifySyncDigest 的推送处理器在它构造时经传输接口注册,全仓只有那一处。
        /// 各域消费者(组队 / 好友 / 帮会)由持有它们的界面宿主经 <see cref="LandingSyncBindings"/> 接上。
        /// 摘要变化不是红点依据(被动方隐私,设计 §3.5 第 4 条)。
        /// </summary>
        public LandingSyncClient LandingSync { get; }

        /// <summary>
        /// RedirectFlow 正在搬连接(msg 124 之后、目标 gate 上重跑完 Login + EnterGame 之前)。
        /// 这段时间 InGame / IsGateReady 会被 ResetConnectionState 清成 false,但玩家并没有掉线;
        /// UI 要靠它区分"正在换服"与"真的断线了",否则传送遮罩会在半路被收掉。
        /// </summary>
        public bool IsRedirecting => _redirecting;

        /// <summary>TravelToZone 在途(已发出,还没等到 msg 124 / 失败 tip / 断线 / 超时)。</summary>
        public bool IsTravelPending => _travelPending;

        /// <summary>
        /// gate 连接已建立且 token 校验通过(战斗排队轮询等周期请求的放行条件)。
        /// 收到 msg 124 之后的旧连接不算就绪(见 _retiredGate),各功能这段时间不再发请求。
        /// </summary>
        public bool IsGateReady => _gate != null && _gate.Connected && TokenVerified && !ReferenceEquals(_gate, _retiredGate);

        /// <summary>当前真实 Gate 的不透明标识；仅用于引用比较，静默重登录/重定向也会改变。</summary>
        public object GateConnectionIdentity => _gate;

        /// <summary>
        /// 最近一次 EnterZone 用口令登录时输入的账号;第三方登录为空串(账号由服务端从渠道凭证算出,客户端不知道)。
        /// 登录之后的分配 gate、会话绑定、重连与跨区都只用 access token,不读它。
        /// </summary>
        public string Account { get; private set; }

        public event Action<string> OnLog;
        public event Action OnDisconnected;
        /// <summary>
        /// 同一次登录的 RefreshToken 轮换后触发:(被换掉的旧令牌, 新令牌),供外层把系统安全存储里的那一枚换新。
        /// 新登录(口令、渠道)签发的不算轮换、不触发:外层存着的可能是另一个账号,进区成功后才由外层整条改存。
        /// </summary>
        public event Action<string, string> OnRefreshTokenRotated;
        /// <summary>服务端确认登录态已失效(401 拒绝刷新、改密/停用或注销踢线)时触发,带着失效的 RefreshToken,供外层清除存着的同一枚。</summary>
        public event Action<string> OnSessionInvalidated;
        /// <summary>Queue progress during EnterZone (assign-gate code=100).</summary>
        public event Action<AssignGateResult> OnQueueUpdate;
        /// <summary>Coarse progress text for the UI status line.</summary>
        public event Action<string> OnFlowStatus;
        /// <summary>
        /// 最近一次登录 / 切服 / 重连 / 跨区传送失败的英文原因。只在这些流程的失败回调里读:回调触发之前刚写好。
        /// 回调自己带的是给玩家看的文案,随界面语言变;日志和开发工具要写原因时用这个。
        /// </summary>
        public string LastFlowFailure { get; private set; }
        /// <summary>Raised after the authoritative scene switch cleared the old actor world.</summary>
        public event Action<SceneInfoComp> OnSceneEntered;
        /// <summary>
        /// 服务端 tip 推送(msg 23)。**异步失败只会从这里来**:请求已经回过"受理"之后才发生的失败
        /// (传送冻结 / 存盘之后被 scene_manager 拒、换图被换手门拒),响应体里拿不到,服务端只能补推一条 tip。
        /// 要监听 tip 一律订阅本事件 —— OnNotify 是覆盖语义,子模块再对 msg 23 注册一次会把这里静默盖掉。
        /// </summary>
        public event Action<TipInfoMessage> OnServerTip;
        public event Action<Teampb.TeamSnapshotS2C> OnTeamSnapshot;

        /// <summary>
        /// Coroutine starter wired by AppBootstrap. GameClient is not a
        /// MonoBehaviour, but the redirect flow needs to spawn a coroutine
        /// from inside a notify handler.
        /// </summary>
        public Func<IEnumerator, Coroutine> CoroutineRunner;

        /// <summary>选角/建角界面回填的结果(见 <see cref="PlayerChooser"/>)。</summary>
        public sealed class PlayerChoice
        {
            /// <summary>>0 = 用这个已有角色进入游戏。</summary>
            public ulong SelectedPlayerId;
            /// <summary>true = 用下面的职业/性别创建新角色并进入。</summary>
            public bool CreateNew;
            public uint ClassId;   // Class 配表 id
            public uint Gender;    // 1=男 2=女
            public string AppearanceId; // Stable catalog ID, independent of class/gender.
            /// <summary>
            /// 建角时玩家填的角色名(已经 RoleNameRules.TryNormalize 归一化)。null / 空串 = 交给服务端生成,
            /// 只有无界面路径与调试自动驾驶会这样做;正式建角页必填(服务端 docs/design/guild-phase2/03-names.md §3.22)。
            /// </summary>
            public string Name;
            /// <summary>
            /// 上一次建角被服务端以"可修正"的原因拒绝时给人看的文案(名字不合规 / 重名 / 敏感词 / 服务端繁忙);
            /// null = 没有。管线据此把同一个 PlayerChoice 再交给选角 UI,UI 保留 Name / ClassId / Gender / AppearanceId
            /// 回到建角页并显示它;离开建角页时由 UI 清掉。
            /// </summary>
            public string RejectHint;
            /// <summary>
            /// 上一次进场被服务端以「进场失败」(3023)退回、连接还在时给人看的文案;null = 没有。管线把同一个 PlayerChoice
            /// 再交给选角 UI(CreateNew 已复位),UI 回到选角页显示它,玩家可以重进同一角色,也可以换角或建角
            /// (换角由管线先 LeaveGame,见 GameClient.RoleSwitch.cs);UI 显示过就清掉。
            /// </summary>
            public string EnterRejectHint;
            /// <summary>true = 放弃进入,回到选服界面。</summary>
            public bool Cancelled;
        }

        /// <summary>
        /// 选角/建角 UI 钩子。TCP Login 拿到账号角色列表后,管线把「按选中区过滤后
        /// 的角色列表」交给它,协程结束时从 PlayerChoice 读结果再继续 EnterGame。
        /// 参数:(zoneId, 该区角色列表, 待回填的结果)。
        /// 不挂接(null)时保持旧行为:区内无角色则按默认职业静默建号,有则进第一个
        /// —— 现有 EditMode 回归与无 UI 的调试路径依赖这一行为。
        /// </summary>
        public Func<uint, IReadOnlyList<AccountSimplePlayer>, PlayerChoice, IEnumerator> PlayerChooser;

        public GameClient(string gatewayBaseUrl)
        {
            GatewayBaseUrl = gatewayBaseUrl;
            _http = new GatewayHttpClient(gatewayBaseUrl);
            _calls = new OutstandingCalls(ex => LogError($"[rpc] callback threw: {ex}"));
            _codec = new MuduoCodec();
            // top-level (no package) protos emitted by protoc
            _codec.Register<ClientRequest>();
            _codec.Register<MessageContent>();
            _codec.Register<ClientTokenVerifyRequest>();
            _codec.Register<ClientTokenVerifyResponse>();
            _codec.Register<ClientHeartbeatResponse>();
            // 战斗直连握手包(§18.2);两条连接共用同一个 codec 实例
            _codec.Register<BattleTokenVerifyRequest>();
            _codec.Register<BattleTokenVerifyResponse>();
            _codec.Register<Match.NetworkProbeChallenge>();
            _codec.Register<Match.NetworkProbeComplete>();

            World = new ActorWorld();
            World.AppearanceProvider = ResolveActorCharacterId;
            RpcGuard = new RpcGuard(() => Time.realtimeSinceStartup);

            // 战斗直连链路要先于 WireSceneNotifyHandlers 建好:NotifyBattleAssigned 的处理器指向它
            // 连接按平台选传输(原生 TCP、小游戏 WebSocket);小游戏没有线程池,Connect 就地执行(ClientTransport.ConnectRunner)。
            BattleLink = new BattleDirectLink(() => ClientTransport.Create(_codec), s => Log($"[battle-direct] {s}"),
                connectRunner: ClientTransport.ConnectRunner,
                onCallbackException: ex => LogError($"[battle-direct] callback threw: {ex}"));
            BattleLink.TicketReissuer = RequestBattleTicket;
            BattleLink.OnVerified += id =>
                Log($"[battle-direct] verified battle_id={id} role={BattleLink.Role} endpoint={BattleLink.Assignment?.Host}:{BattleLink.Assignment?.Port}");
            BattleLink.OnClosed += (battleId, kind, reason) =>
                Log($"[battle-direct] closed battle_id={battleId} kind={kind} reason={reason}");

            WireSceneNotifyHandlers();

            // 回合制战斗:BattleClient 的 battle/match OnNotify 注册在其构造时
            // 经传输接口完成;单例挂接方式与 GameClient 一致(实例由宿主持有,
            // 静态 Instance 供 UI 层解析)。
            // Battle / Spectate 共用一个 DirectRoutingBattleTransport:四条战斗 RPC 只走 BattleLink 直连
            // (gate 不中继战斗,turn-based §22 D66/D74),其余走本管线;它同时是两者的直连就绪通道。
            var battleRoute = new DirectRoutingBattleTransport(new GameClientBattleTransport(this), BattleLink,
                s => Log($"[battle-route] {s}"));
            Battle = BattleClient.Attach(battleRoute, battleRoute);
            Battle.QueueSessionReady = () => InGame;
            // 近期战斗结果走大厅管线(scene 的玩家 RPC),不走战斗直连;落地判定与 LandingSync 同一口径(InGame + 就绪 + 连接身份)。
            BattleResults = BattleResultRecoveryClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => InGame, () => Time.realtimeSinceStartup, s => Log($"[battle-result] {s}"));
            // PVP 战报回放只走大厅连接(gate → match),不碰 BattleLink 直连。
            BattleReports = BattleReportClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                s => Log($"[battle-report] {s}"));
            Ranked = RankedClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup, RpcGuard);
            Tournament = TournamentClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup, RpcGuard);
            TrialJournal = new TrialJournalClient(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            TacticalPuzzle = new TacticalPuzzleClient(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            Season = SeasonClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            SpiritShop = new SpiritShopClient(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            SpiritShop.BagReceived += bag =>
            {
                if (bag != null && !Features.TryApplyExternalCharacterBag(bag) && InGame && IsGateReady)
                    Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            TravelPass = new TravelPassClient(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            TravelPass.BagReceived += bag =>
            {
                if (bag != null && !Features.TryApplyExternalCharacterBag(bag) && InGame && IsGateReady)
                    Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            TravelPass.PremiumUnlocked += () =>
            {
                if (InGame && IsGateReady) Features?.RequestActivities();
            };
            TravelPass.RewardClaimed += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestActivities();
            };
            Jianghu = JianghuClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup);
            Jianghu.BagReceived += bag =>
            {
                if (bag != null && !Features.TryApplyExternalCharacterBag(bag) && InGame && IsGateReady)
                    Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            FestivalBeast = FestivalBeastClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => (long)(Time.realtimeSinceStartup * 1000f));
            Battle.OnBattleStart += start => FestivalBeast.HandleBattleState(start?.State);
            Battle.OnTurnResult += turn => FestivalBeast.HandleBattleState(turn?.State, turn);
            Battle.OnBattleEnd += end =>
            {
                TrialJournal.HandleBattleSettled();
                TacticalPuzzle.HandleBattleSettled();
                Season.HandleBattleSettled();
                TravelPass.HandleBattleSettled();
                Jianghu.HandleBattleSettled();
                FestivalBeast.HandleBattleSettled(end);
                Features?.RequestEquipmentMaterialReward();
            };
            BattleResults.OnRecoveredResult += result =>
            {
                if (result != null && result.TrialJournalEntryId != 0)
                    TrialJournal.HandleBattleSettled();
                if (result != null && result.FestivalActivityInstanceId != 0)
                    FestivalBeast.HandleRecoveredBattleResult(result);
                if (result != null)
                {
                    TravelPass.HandleBattleSettled();
                    Jianghu.HandleBattleSettled();
                }
            };
            Battle.OnBattleEndWithoutContext += (end, notified) => BattleResults.HandleEndWithoutContext(end?.BattleId ?? 0, notified);
            Battle.RegionProbe = new RegionProbeClient(battleRoute, () => ClientTransport.Create(_codec), ClientTransport.ConnectRunner);
            // 本机待确认记录一律带上归属修订号来源:角色换主人之前留下的记录不恢复、不重发。
            Func<ulong> ownerRevision = () => OwnerRevision;
            Battle.QueueRecovery = new FileMatchJoinRecovery(System.IO.Path.Combine(Application.persistentDataPath, "match-intents"), gatewayBaseUrl, ownerRevision);
            // 匹配与组队这三处(上一行的入队记录在 FileMatchJoinRecovery 里设)只留 MatchRequestMaxAge:服务端到期会删这些请求的收据。
            TeamMatchRecovery = DurableRequestFileStore.ForOrigin(System.IO.Path.Combine(Application.persistentDataPath,"team-match-intents"),gatewayBaseUrl,ownerRevision,DurableRequestFileStore.MatchRequestMaxAge);
            TeamActionRecovery = DurableRequestFileStore.ForOrigin(System.IO.Path.Combine(Application.persistentDataPath,"team-action-intents"),gatewayBaseUrl,ownerRevision,DurableRequestFileStore.MatchRequestMaxAge);
            Spectate = SpectateClient.Attach(battleRoute, battleRoute);
            SpectateChat = BattleSpectateChatClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => Time.realtimeSinceStartup, RpcGuard);
            Func<bool> cultivationWritesBlocked = () => Battle.HasActiveBattle || Spectate.Phase != SpectatePhase.None;
            Attributes = AttributeClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity, cultivationWritesBlocked);
            Pets = PetClient.Attach(new GameClientBattleTransport(this), cultivationWritesBlocked);
            Skills = SkillBookClient.Attach(new GameClientBattleTransport(this), this, () => GateConnectionIdentity, cultivationWritesBlocked);
            SkillCraft = SkillCraftClient.Attach(new GameClientBattleTransport(this), this, () => GateConnectionIdentity, cultivationWritesBlocked);
            SkillCraft.RecoveryStore = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "skill-craft-intents"), gatewayBaseUrl, ownerRevision);
            var companion = World.Root.GetComponent<QdaoPetCompanion>() ?? World.Root.gameObject.AddComponent<QdaoPetCompanion>();
            companion.Bind(World, Pets);
            Features = PlayerFeaturesClient.Attach(new GameClientBattleTransport(this), () => GateConnectionIdentity);
            Features.ActivityRewardRecovery = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "activity-reward-intents"), gatewayBaseUrl, ownerRevision);
            Features.EquipmentCraftRecovery = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "equipment-craft-intents"), gatewayBaseUrl, ownerRevision);
            Features.MaterialRewardRecovery = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "equipment-material-intents"), gatewayBaseUrl, ownerRevision);
            Features.EquipLoadoutUnlockRecovery = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "equipment-loadout-unlock-intents"), gatewayBaseUrl, ownerRevision);
            FestivalBeast.LaunchRecoveryStore = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "festival-beast-launch-intents"), gatewayBaseUrl, ownerRevision);
            FestivalBeast.ClaimRecoveryStore = DurableRequestFileStore.ForOrigin(
                System.IO.Path.Combine(Application.persistentDataPath, "festival-beast-claim-intents"), gatewayBaseUrl, ownerRevision);

            // 跨模块权威刷新：制书/拆页刷新背包，研习技能书刷新对应角色或灵宠技能/属性，装备打磨刷新铸器熟练度。
            SkillCraft.BookCrafted += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.BookDismantled += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.BookSealed += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.BookUnsealed += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.ScrollMilestoneClaimed += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.BooksBatchDismantled += _ =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            // 揭榜有了结论(成交、书不符退回、书没扣到):背包与银两以服务端为准重拉。
            SkillCraft.WantedFulfillConcluded += () =>
            {
                if (InGame && IsGateReady) Features?.RequestBag(PlayerFeaturesClient.CharacterBagType);
            };
            SkillCraft.BookLearned += _ =>
            {
                if (!InGame || !IsGateReady) return;
                Skills?.Refresh(MmorpgClient.UI.Ugui.Skills.SkillBookContext.Character());
                Attributes?.RequestPanel();
                Pets?.RequestList();
            };
            Features.OnEquipmentCraftApplied += _ =>
            {
                if (InGame && IsGateReady && SkillCraft != null && !SkillCraft.IsBusy && !SkillCraft.IsLoading)
                    SkillCraft.RefreshState();
            };
            Features.OnEquipLoadoutSwitched += _ =>
            {
                if (!InGame || !IsGateReady) return;
                Attributes?.RequestPanel();
                Skills?.Refresh(MmorpgClient.UI.Ugui.Skills.SkillBookContext.Character());
                Pets?.RequestList();
                Season?.RequestState(force: true);
            };
            Skills.LoadoutSlotsRented += _ =>
            {
                if (!InGame || !IsGateReady) return;
                Features?.RequestEquipLoadouts();
                Attributes?.RequestPanel();
            };
            ZoneTravel = new ZoneTravelClient(this);
            // 落地判定用「在游戏中」+ 传输就绪(IsGateReady)+ (PlayerId, 连接身份);缓存按 (gateway 地址哈希, 玩家) 分键存 PlayerPrefs。
            LandingSync = new LandingSyncClient(new GameClientBattleTransport(this), () => GateConnectionIdentity,
                () => InGame, () => Time.realtimeSinceStartup,
                new PlayerPrefsSyncDigestStore(PlayerPrefsSyncDigestStore.NamespaceForGateway(gatewayBaseUrl)),
                s => Log($"[sync] {s}"));
            Presentation = new ProtagonistPresentationHfsm();
            Presentation.Bind(this);
            Presentation.OnCastPresentationEnded += HandleCastPresentationEnded;
        }

        private void HandleCastPresentationEnded(uint _, bool completed)
        {
            if (completed || World == null || !World.HasLocalPlayer) return;
            if (World.TryGetActor(World.LocalEntity, out var local) && local.Go != null)
                local.Go.GetComponent<MmorpgClient.World.QdaoBoySpriteAnimator>()?.StopAction();
        }

        public GatewayHttpClient Http => _http;

        /// <summary>Server-owned identity from live scene AOI (including active 1h trial) or account role list.</summary>
        public string ResolveCharacterId(ulong playerId)
        {
            if (playerId == 0) return null;
            // 场景内实时 AOI 外观（含 1 小时试用与永久切形象后的即时广播）优先于登录期静态角色列表。
            if (_sceneAppearances.TryGetValue(playerId, out var appearanceId) && !string.IsNullOrEmpty(appearanceId))
                return appearanceId;
            _knownRoles.TryGetValue(playerId, out var role);
            if (role != null && !string.IsNullOrEmpty(role.AppearanceId))
                return QdaoCharacterCatalog.ResolveRole(role.ClassId, role.Gender, role.AppearanceId);
            return role != null ? QdaoCharacterCatalog.ResolveRole(role.ClassId, role.Gender) : null;
        }

        /// <summary>
        /// 账号角色列表里的角色名(服务端 AccountSimplePlayer.name,只读副本,全服唯一)。
        /// 查不到或服务端没带名字(早于名字功能的旧角色、回源失败)时返回 null / 空串,调用方自己兜底。
        /// 列表由 <see cref="CacheRoleMetadata"/> 在 Login / CreatePlayer 应答时刷新。
        /// </summary>
        public string ResolveRoleName(ulong playerId)
            => playerId != 0 && _knownRoles.TryGetValue(playerId, out var role) ? role.Name : null;

        /// <summary>Server-owned class from the same account role snapshot as ResolveRoleName; zero when unknown.</summary>
        public uint ResolveRoleClassId(ulong playerId)
            => playerId != 0 && _knownRoles.TryGetValue(playerId, out var role) ? role.ClassId : 0;

        private string ResolveActorCharacterId(ActorView view)
        {
            if (view == null || view.Kind != ActorKind.Player) return null;
            ulong playerId = view.PlayerId;
            if (playerId == 0 && World.HasLocalPlayer && view.Entity == World.LocalEntity)
                playerId = PlayerId;
            return ResolveCharacterId(playerId);
        }

        private void CacheRoleMetadata(IEnumerable<AccountSimplePlayerWrapper> players)
        {
            _knownRoles.Clear();
            _roleRoster.Clear();
            foreach (var wrapper in players)
            {
                var role = wrapper?.Player;
                if (role == null || role.PlayerId == 0) continue;
                _knownRoles[role.PlayerId] = role.Clone();
                _roleRoster.Add(_knownRoles[role.PlayerId]);
            }
            World.RefreshAppearances();
        }

        private float _nextPetListRequestTime;
        private float _lastPresentationTickTime = -1f;
        public void Tick()
        {
            _gate?.Poll();
            TickReconnect();
            _calls.ExpireDue(Time.realtimeSinceStartup);
            if (!InGame || !IsGateReady) _nextPetListRequestTime = 0f;
            else if (!Pets.HasList && !Pets.ListRequestPending && Time.realtimeSinceStartup >= _nextPetListRequestTime)
            {
                _nextPetListRequestTime = Time.realtimeSinceStartup + 15f;
                Pets.RequestList();
            }
            // 落地判定 / 取摘要 / 超时退避 / 通知各域消费者。Call 的等待循环会重入这里,在途标志防重复发送。
            LandingSync?.Tick();
            TickMinorPlayTimeReminder(); // 未成年人到点前 10 / 5 / 1 分钟提醒(GameClient.AntiAddiction.cs)
            BattleResults?.Tick(); // 近期战斗结果:落地补查、失败退避、补发确认
            Ranked?.Tick(); // 论剑结算权威结果有界轮询与会话边界观察
            Tournament?.ObserveConnection(); // 群仙问道赛会话边界观察（切号/换 Gate 自动作废旧回调）
            TrialJournal?.Tick(); // 五行试炼志:快照节流队列与会话边界观察
            TacticalPuzzle?.ObserveConnection(); // 万象残局坊:会话边界观察
            Season?.Tick(); // 赛季印与赛季技能:快照节流队列与会话边界观察
            bool inBattleOrSpectate = (Battle != null && Battle.HasActiveBattle)
                || (Spectate != null && Spectate.Phase != SpectatePhase.None);
            if (SpiritShop != null)
            {
                SpiritShop.InBattle = inBattleOrSpectate;
                SpiritShop.Tick();
            }
            if (TravelPass != null)
            {
                TravelPass.InBattle = inBattleOrSpectate;
                TravelPass.Tick();
            }
            if (Jianghu != null)
            {
                Jianghu.InBattle = inBattleOrSpectate;
                Jianghu.Tick();
            }
            if (InGame) Features?.TickEquipmentCraftRecovery();
            if (InGame) SkillCraft?.TickRecovery();
            if (InGame) Features?.TickMaterialRewardRecovery();
            if (InGame) Features?.TickEquipLoadoutUnlockRecovery();
            if (InGame) Features?.TickActivityRewardRecovery();
            if (InGame) FestivalBeast?.Tick();
            MaybeRefreshToken();
            BattleLink?.Tick(Time.realtimeSinceStartup); // 直连握手期限/重连倒计时/请求超时由主循环驱动
            Battle?.Tick(Time.realtimeSinceStartup); // 排队轮询/准备超时由主循环驱动
            Spectate?.Tick(Time.realtimeSinceStartup); // 观战首帧超时由主循环驱动
            SpectateChat?.Tick(Time.realtimeSinceStartup); // 局外人观战交流轮询与会话边界观察
            // 传送在途的兜底:受理之后 msg 124 与失败 tip 都没等到(服务端消息丢了 / 源 scene 挂了)。
            // 只清本地状态、**不断线**:老连接大概率还是好的,玩家可以再点一次;真断了自有 OnDisconnected。
            if (_travelPending && Time.realtimeSinceStartup > _travelDeadline)
            {
                _travelPending = false;
                Log("[travel] no redirect or failure tip before the deadline; clearing the pending travel");
                Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0001));
            }
            var nowRealtime = Time.realtimeSinceStartup;
            float presentationDt = _lastPresentationTickTime < 0f ? 0f : Math.Max(0f, nowRealtime - _lastPresentationTickTime);
            _lastPresentationTickTime = nowRealtime;
            Presentation?.Tick(presentationDt);
        }

        /// <summary>
        /// 战斗票据补签(§18 D25):客户端丢票 / 大厅重连后,经大厅会话调 MatchService.RequestBattleTicket,
        /// match 定位房间所在 battle 节点由其自签。BattleLink 的 TicketReissuer 挂点。
        /// 返回 false = 此刻发不出(大厅未就绪 / 无协程宿主)。
        /// 失败回调结构化为 (tipId, detail)(turn-based §22 D74):响应体的 tip 与 Call 层的 tip 都还原成码,
        /// 链路据此区分「战斗已结束」(kInvalidParameter → BattleGone)与「暂时连不上」;传输失败 tipId=0。
        /// </summary>
        private bool RequestBattleTicket(ulong battleId, Action<BattleAssignedS2C> onAssigned, Action<uint, string> onError)
        {
            var runner = CoroutineRunner;
            if (runner == null || !IsGateReady) return false;
            runner(Call(MessageIds.RequestBattleTicket,
                new RequestBattleTicketRequest { BattleId = battleId },
                RequestBattleTicketResponse.Parser,
                r =>
                {
                    if (r.ErrorMessage != null && r.ErrorMessage.Id != 0) { onError(r.ErrorMessage.Id, "response tip"); return; }
                    if (r.Assignment == null || r.Assignment.BattleId == 0) { onError(0, "empty assignment"); return; }
                    onAssigned(r.Assignment);
                },
                err => onError(ParseCallLevelTip(err), err)));
            return true;
        }

        /// <summary>
        /// <see cref="Call{TResp}"/> 把 MessageContent 层的 TipInfoMessage 折算成 "server tip=N" 交给 onError,
        /// 这里还原成码;其它错误串(断线 / 超时 / 解析失败)是传输层失败,返回 0。
        /// </summary>
        private static uint ParseCallLevelTip(string err)
        {
            const string prefix = "server tip=";
            return err != null && err.StartsWith(prefix, StringComparison.Ordinal)
                   && uint.TryParse(err.Substring(prefix.Length), out var tip)
                ? tip
                : 0;
        }

        public void OnNotify(uint messageId, Action<MessageContent> handler)
            => _notifyHandlers[messageId] = handler;

        void IRpcChannel.RegisterNotify(uint messageId, Action<MessageContent> handler)
            => OnNotify(messageId, handler);

        public void SetTokens(string access, string refresh, long accessExpire)
        {
            AccessToken = access;
            RefreshToken = refresh;
            _accessTokenExpire = accessExpire;
            _tokenRefreshFailures = 0;
            _nextTokenRefreshAt = 0;
        }

        // 轮换换来的新一对:记下,并让外层把存着的旧令牌换掉(留着已作废的旧令牌,下次用就会被当成重用而吊销整条登录)。
        private void AdoptRotatedTokens(string access, string refresh, long accessExpire)
        {
            string replaced = RefreshToken;
            SetTokens(access, refresh, accessExpire);
            OnRefreshTokenRotated?.Invoke(replaced, refresh);
        }

        // 登录失效:清掉内存里的令牌,并告诉外层失效的是哪一枚。
        private void InvalidateSession()
        {
            string rejected = RefreshToken;
            SetTokens(null, null, 0);
            OnSessionInvalidated?.Invoke(rejected);
        }

        /// <summary>本区暂停创建新角色时给玩家的文案:服务端建角被拒(tip kLoginZoneCreateRoleClosed)与排队前的预判共用。</summary>
        public static string ZoneCreateRoleClosedMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0002);

        /// <summary>渠道(Apple / Google / 小游戏等)凭证被网关拒绝(code 401)时的文案:要重新向渠道授权,不是口令错。</summary>
        public static string ChannelCredentialRejectedMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0003);

        /// <summary>没挂冷静期界面的调用方(调试自动驾驶等)进区时,账号在注销中给的失败文案。</summary>
        public static string AccountDeletionPendingMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0004);

        /// <summary>冷静期满、注销开始执行时在线设备被踢下线的文案(踢线原因 kLoginAccountDeletionInProgress)。</summary>
        public static string AccountDeletionExecutingMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0005);

        /// <summary>
        /// 官方通行证里改了密码(含找回密码)、账号被停用或删除之后的文案(服务端 docs/design/official-passport-registration.md §3.6):
        /// 在线设备被踢下线(踢线原因 kLoginPassportCredentialChanged),或用改密之前拿到的授权去登录被拒。令牌已作废,要重新登录。
        /// </summary>
        public static string PassportCredentialChangedMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0006);

        /// <summary>
        /// 排队之前能不能断定「这个账号在所选区要新建角色、而这个区已暂停创角」。能断定就不必去排队:
        /// 排完队、连上 gate 之后也只会在 CreatePlayer 被拒(服务端 docs/design/zone-full-handling.md §6)。
        /// <paramref name="players"/> 是 /api/login 回的账号角色列表(全服的,每个带所在区)。判据与进区后挑本区角色的过滤一致:
        /// zone_id 等于所选区、或为 0(老网关不带这个字段,或加字段之前的存量角色)都算「可能有」,不拦。
        /// 拦错的代价是老玩家进不了区,所以只在确定没有时才拦;漏掉的仍由服务端在 CreatePlayer 拒绝。
        /// </summary>
        public static bool MustCreateRoleInClosedZone(bool zoneCreateRoleClosed, GatewayPlayerInfo[] players, uint zoneId)
        {
            if (!zoneCreateRoleClosed) return false;
            if (players == null) return true;
            foreach (var p in players)
                if (p != null && (p.zone_id == zoneId || p.zone_id == 0)) return false;
            return true;
        }

        // ── EnterZone: the full multi-step pipeline ───────────────────────
        //
        //   1. POST /api/login        (zone-pinned HTTP login, queue-aware)
        //      then stop here if the zone is closed for new characters and the
        //      account has none in it (MustCreateRoleInClosedZone) — no queueing
        //   2. POST /api/assign-gate  (queue-aware, may poll /api/queue-status)
        //   3. TCP connect + ClientTokenVerifyRequest handshake
        //   4. TCP Login (auth_type=access_token) — binds session -> account
        //   5. CreatePlayer if the account has no player yet
        //   6. EnterGame — reply only means "accepted"; success is the
        //      NotifyEnterScene push (entergamelogic.go finishes async).

        /// <param name="zoneCreateRoleClosed">
        /// 区服列表里这个区的 create_role_closed。只用于排队前的预判(见 <see cref="MustCreateRoleInClosedZone"/>);
        /// 不传或列表过期时照常走完整条管线,由服务端裁定。
        /// </param>
        public IEnumerator EnterZone(uint zoneId, string account, string password, string deviceId,
                                     Action onSuccess, Action<string> onError, bool zoneCreateRoleClosed = false)
            => EnterZone(zoneId, LoginCredential.ForPassword(account, password), deviceId, onSuccess, onError, zoneCreateRoleClosed);

        /// <summary>
        /// 用本地系统安全存储持久化的 RefreshToken 静默续期并直接进区:
        ///   1. POST /api/refresh-token 轮换新令牌对(触发 <see cref="OnRefreshTokenRotated"/>,先持久化新 RefreshToken 再进区);
        ///   2. 只有 401(过期、吊销、通行证改密/封禁/删除)算登录失效:清内存令牌、触发 <see cref="OnSessionInvalidated"/> 并通知 onSessionExpired;
        ///   3. 断网、限流(429)与服务端故障都不清除本地 RefreshToken,玩家稍后点一下就能再进;
        ///   4. 轮换成功后携新 AccessToken 走完整 <see cref="EnterZone"/>(含实名、注销冷静期、排队与建角)。
        /// </summary>
        public IEnumerator EnterZoneWithRefreshToken(uint zoneId, string refreshToken, string deviceId,
                                                     Action onSuccess, Action<string> onError,
                                                     Action onSessionExpired = null,
                                                     bool zoneCreateRoleClosed = false,
                                                     Action<uint, long> onAccountDeletionPending = null,
                                                     Func<long, IEnumerator> previousAccountDeletedNotice = null,
                                                     Func<IEnumerator> realNameRequired = null)
        {
            if (string.IsNullOrEmpty(refreshToken))
            {
                onSessionExpired?.Invoke();
                ReportFlowFailure(onError, ChannelCredentialRejectedMessage, "no remembered refresh token");
                yield break;
            }
            CancelReconnect();
            int gen = ++_pipelineGen;
            Log("refreshing the remembered session");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0007));
            // 令牌来自本机安全存储,先认领:RefreshTokens 靠它分辨途中有没有换账号。内存里的 access token 可能是另一个账号的,一并放掉。
            SetTokens(null, refreshToken, 0);
            var refresh = new TokenRefreshResult();
            yield return RefreshTokens(refreshToken, refresh);
            if (gen != _pipelineGen) yield break;

            if (refresh.Rejected)
            {
                onSessionExpired?.Invoke();
                ReportFlowFailure(onError, DescribeChannelCredentialRejected(new GatewayLoginResult
                {
                    code = refresh.Response.code,
                    message = refresh.Response.message,
                }), $"remembered session rejected: {refresh.Diagnostic}");
                yield break;
            }
            if (!refresh.Refreshed)
            {
                ReportFlowFailure(onError, UiText.Get(
                        refresh.Response == null ? UiTextIds.GAME_GAMECLIENT_0008
                        : refresh.Response.code == GatewayLoginResult.CodeRateLimited ? UiTextIds.GAME_GAMECLIENT_0057
                        : UiTextIds.GAME_GAMECLIENT_0009),
                    $"remembered session refresh failed: {refresh.Diagnostic}");
                yield break;
            }

            yield return EnterZone(zoneId, LoginCredential.ForAccessToken(AccessToken), deviceId,
                onSuccess, onError, zoneCreateRoleClosed,
                onAccountDeletionPending, previousAccountDeletedNotice, realNameRequired);
        }

        /// <summary>
        /// 用任一种登录方式进区(口令,或小游戏 / Apple / Google 等渠道凭证,见 <see cref="LoginCredential"/>)。
        /// 只有第 1 步按登录方式组请求;之后分配 gate、gate 上绑定会话都只用这一步签发的 access token。
        /// </summary>
        /// <param name="onAccountDeletionPending">
        /// 账号在注销冷静期或执行中(/api/login 回 account_deletion_state 非 0,服务端 docs/design/account-deletion.md §4.3):
        /// 管线到此为止、不分配 gate,签发的令牌留在 <see cref="AccessToken"/> 给撤销用;回调收 (state, execute_after Unix 秒)。
        /// 不传时按失败回 onError。
        /// </param>
        /// <param name="previousAccountDeletedNotice">
        /// 同一身份以前的账号已注销完成、这次登录建的是新账号(previous_account_deleted_at 非 0,§4.5):管线等这个协程结束
        /// 再往下走,让玩家先看到提示。只有建新账号的那一次登录会带;不传时只记日志。
        /// </param>
        /// <param name="realNameRequired">
        /// 本次登录的渠道要游戏方实名、账号还没实名(anti_addiction.real_name_required,服务端
        /// docs/design/real-name-anti-addiction.md §5.2):管线等这个协程结束。协程里由界面收集姓名和身份证号、调
        /// <see cref="SubmitRealName"/>;提交成功后 <see cref="AntiAddiction"/> 随之更新,管线据此继续或停下。不传时按失败回 onError。
        /// </param>
        public IEnumerator EnterZone(uint zoneId, LoginCredential credential, string deviceId,
                                     Action onSuccess, Action<string> onError, bool zoneCreateRoleClosed = false,
                                     Action<uint, long> onAccountDeletionPending = null,
                                     Func<long, IEnumerator> previousAccountDeletedNotice = null,
                                     Func<IEnumerator> realNameRequired = null)
        {
            CancelReconnect();
            _deviceId = deviceId;
            int gen = ++_pipelineGen;
            ResetConnectionState(); // 清掉上一次失败/遗留的连接与 pending 状态
            // 重定向跳数按"一次登录会话"计:这里是新会话的起点,把熔断计数归零,
            // 否则上一条会话用掉的跳数会把这条会话的正常重定向提前掐死。
            _redirectHops = 0;
            ApplyAntiAddiction(null); // 上一次进区的防沉迷状态作废,以这次 /api/login 的为准
            Account = credential.IsPassword ? credential.Account : string.Empty;

            // ── 1. HTTP login (issues access/refresh tokens + player list) ──
            Log($"http login started zone={zoneId}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0010));
            GatewayLoginResult loginHttp = null;
            // 第 1、2 步共用一个排队总预算(服务端 open-server-rate-limit-design.md §11.5 第 7 条)与无票 429 的重试次数。
            double queueDeadline = QueueNowSeconds + QueueWaitBudgetSeconds;
            int rateLimitedRetries = 0;
            while (true)
            {
                if (QueueNowSeconds >= queueDeadline) { ReportFlowFailure(onError, QueueBudgetExceededMessage, "queue wait budget used up"); yield break; }
                GatewayLoginResult r = null;
                string err = null;
                yield return _http.Login(BuildHttpLoginRequest(zoneId, credential, deviceId), x => r = x, e => err = e);
                if (gen != _pipelineGen) yield break;
                if (err != null) { ReportFlowFailure(onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), err); yield break; }

                if (r.code == GatewayLoginResult.CodeQueueing)
                {
                    Log($"http login queueing pos={r.queue_pos} retry_after_ms={r.retry_after_ms}");
                    Status(UiText.Format(UiTextIds.GAME_GAMECLIENT_0011,Math.Max(0, r.queue_pos)));
                    yield return WaitQueueMs(gen, QueueRetryDelayMs(r.retry_after_ms), queueDeadline);
                    if (gen != _pipelineGen) yield break;
                    continue;
                }
                // 429 在网关转发 login 之前就回了,一次性的渠道凭证没被用掉,原样重发安全。
                if (r.code == GatewayLoginResult.CodeRateLimited && rateLimitedRetries < RateLimitedMaxRetries)
                {
                    long waitMs = QueueRetryDelayMs(RateLimitedBackoffMs(++rateLimitedRetries));
                    Log($"http login rate limited; retrying in {waitMs}ms");
                    Status(UiText.Format(UiTextIds.GAME_GAMECLIENT_0012,waitMs / 1000));
                    yield return WaitQueueMs(gen, waitMs, queueDeadline);
                    if (gen != _pipelineGen) yield break;
                    continue;
                }
                if (r.code != GatewayLoginResult.CodeOk)
                {
                    if (credential.AuthType == LoginAuthTypes.AccessToken && r.code == GatewayLoginResult.CodeAuthRejected)
                        InvalidateSession();
                    // 渠道凭证被拒不是「账号或密码错误」:渠道令牌一次性,要重新向渠道取,不重发旧的。
                    ReportFlowFailure(onError, !credential.IsPassword && r.code == GatewayLoginResult.CodeAuthRejected
                        ? DescribeChannelCredentialRejected(r)
                        : DescribeLoginCode(r), $"http login rejected code={r.code} msg={r.message}");
                    yield break;
                }
                loginHttp = r;
                break;
            }
            _queueWaitGen = 0; // 第 1 步不再等了,界面收起「取消排队」

            if (!string.IsNullOrEmpty(loginHttp.access_token))
                SetTokens(loginHttp.access_token, loginHttp.refresh_token, loginHttp.access_token_expire);
            // 凭 access token 再登一次(实名之后继续进区)时服务端不签新令牌,沿用现有的。
            else if (!credential.IsPassword && credential.AuthType != LoginAuthTypes.AccessToken)
            {
                // 第三方登录没有口令可回退:gate 上只能凭 access token 绑定会话,而渠道凭证已被这一次登录用掉。
                // 服务端签发失败时回的是故障码(走不到这里),这里只兜住异常的成功回包。
                ReportFlowFailure(onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0013), "http login returned no access token for a channel login");
                yield break;
            }
            Log($"http login ok, players={loginHttp.players?.Length ?? 0}");

            // 账号在注销冷静期 / 执行中:进不了游戏,不去分配 gate;令牌已经留在上面,冷静期内撤销要用它(§4.3、§4.4)。
            if (loginHttp.account_deletion_state != 0)
            {
                Log($"account deletion state={loginHttp.account_deletion_state}; stopping before assign-gate");
                if (onAccountDeletionPending != null)
                    onAccountDeletionPending(loginHttp.account_deletion_state, loginHttp.account_deletion_execute_after);
                else
                    ReportFlowFailure(onError, AccountDeletionPendingMessage, $"account deletion state={loginHttp.account_deletion_state}");
                yield break;
            }
            if (loginHttp.previous_account_deleted_at != 0)
            {
                Log($"previous account deleted at {loginHttp.previous_account_deleted_at}; this login created a new account");
                if (previousAccountDeletedNotice != null)
                {
                    yield return previousAccountDeletedNotice(loginHttp.previous_account_deleted_at);
                    if (gen != _pipelineGen) yield break;
                }
            }

            // 防沉迷(服务端 docs/design/real-name-anti-addiction.md §5.3):要实名就先等界面实名;未成年人不在可玩时段就不去排队。
            // 真正的拦截在 gate 上的 Login,这里只是不让玩家白排一次队。
            ApplyAntiAddiction(loginHttp.anti_addiction);
            if (AntiAddiction.real_name_required)
            {
                if (realNameRequired != null)
                {
                    yield return realNameRequired();
                    if (gen != _pipelineGen) yield break;
                }
                if (AntiAddiction.real_name_required)
                {
                    ReportFlowFailure(onError, RealNameRequiredMessage, "real-name verification required");
                    yield break;
                }
            }
            if (AntiAddiction.minor && AntiAddiction.play_deadline_ms == 0)
            {
                ReportFlowFailure(onError, MinorNotInPlayTimeMessage, "minor account is outside the allowed play time");
                yield break;
            }

            // 所选区暂停创角、而账号在这个区没有角色:排完队进去也只能在建角时被拒,所以不去排队,直接回选服界面。
            if (MustCreateRoleInClosedZone(zoneCreateRoleClosed, loginHttp.players, zoneId))
            {
                ReportFlowFailure(onError, ZoneCreateRoleClosedMessage,
                    $"zone {zoneId} is closed for new characters and the account has none there; not queueing");
                yield break;
            }

            // ── 2. Assign gate (queue-aware) ──
            // 持票轮询按服务端 docs/design/open-server-rate-limit-design.md §11.5,与 robot 的 AssignGateWithQueue 同口径:
            // 持 queue_token 只查 /api/queue-status;查询本身失败(网络 / HTTP 非 200 / code=500)才带原票立即重调一次
            // assign-gate 恢复,恢复回 100 / 429 / 500 或自身失败都保票、按退避回到查询;503 zone_* / 404 是终态;410 丢票、不带票重排。
            Log($"assigning gate zone={zoneId}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0014));
            AssignGateResult assigned = null;
            string queueToken = null;
            // queue-status 连续失败的次数,定持票等待的退避下限:查询的非失败回包清零,恢复重入的回包不清零,丢票时清零。
            int statusFailures = 0;
            double nextTokenRefreshAt = double.NegativeInfinity;
            while (true)
            {
                // 每个请求发出前确认排队总预算没用完(第 7 条);已发出的请求照常等回包,截止后才到的放行照样进。
                if (QueueNowSeconds >= queueDeadline) { ReportFlowFailure(onError, QueueBudgetExceededMessage, "queue wait budget used up"); yield break; }
                // 排队可能比 access token(2 小时)还长:快到期就先换一对新令牌,否则恢复重入回 401、放行后进 gate 也认证不过。
                // 暂时换不成就隔 60 秒再试(查询不用 access token,照常进行);refresh 令牌被拒就是登录失效。
                if (AccessTokenExpiresSoon() && QueueNowSeconds >= nextTokenRefreshAt)
                {
                    var refresh = new TokenRefreshResult();
                    yield return RefreshTokens(RefreshToken, refresh);
                    if (gen != _pipelineGen) yield break;
                    if (refresh.Rejected)
                    {
                        ReportFlowFailure(onError, LoginExpiredMessage, "refresh token rejected while queueing");
                        yield break;
                    }
                    if (refresh.Refreshed)
                        Log("access_token refreshed while queueing");
                    else
                    {
                        nextTokenRefreshAt = QueueNowSeconds + TokenRefreshSlowRetrySeconds;
                        Log($"access_token refresh while queueing failed ({refresh.Diagnostic}); retrying in {TokenRefreshSlowRetrySeconds}s");
                    }
                    // refresh 请求本身可能耗时跨过总预算:紧接其后的 assign-gate / queue-status 发出前再核一次。
                    if (QueueNowSeconds >= queueDeadline) { ReportFlowFailure(onError, QueueBudgetExceededMessage, "queue wait budget used up"); yield break; }
                }
                AssignGateResult r = null;
                string err = null;
                if (string.IsNullOrEmpty(queueToken))
                {
                    yield return _http.AssignGate(BuildAssignGateRequest(zoneId, AccessToken, deviceId), x => r = x, e => err = e);
                }
                else
                {
                    yield return _http.QueryQueueStatus(queueToken, zoneId, x => r = x, e => err = e);
                    if (gen != _pipelineGen) yield break;
                    if (err == null && r.code != AssignGateResult.CodeInternal)
                    {
                        statusFailures = 0;
                    }
                    else
                    {
                        statusFailures++;
                        Log($"queue-status failed ({err ?? "code=500 error=" + r.error}), consecutive={statusFailures}; re-entering assign-gate with the queue token");
                        if (QueueNowSeconds >= queueDeadline) { ReportFlowFailure(onError, QueueBudgetExceededMessage, "queue wait budget used up"); yield break; }
                        r = null;
                        err = null;
                        yield return _http.AssignGate(BuildAssignGateRequest(zoneId, AccessToken, deviceId, queueToken), x => r = x, e => err = e);
                    }
                }
                if (gen != _pipelineGen) yield break;
                bool holdingToken = !string.IsNullOrEmpty(queueToken);
                // 首次分配或无票重调本身失败:按错误结束、交外层。
                if (err != null && !holdingToken)
                { ReportFlowFailure(onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), err); yield break; }
                // 持票时走到这里的失败只来自恢复重入:被 IP 桶挡住(429)、回 500,或自身网络 / HTTP 失败。都保票、按退避
                // 回到查询,直到总预算用完(第 4、6 条);不套无票 429 的退避,否则会错过放行窗口。
                if (holdingToken && (err != null || r.code == AssignGateResult.CodeRateLimited || r.code == AssignGateResult.CodeInternal))
                {
                    Log($"assign-gate re-entry did not resume ({err ?? "code=" + r.code + " error=" + r.error}); keeping the queue token");
                    Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0015));
                    yield return WaitQueueMs(gen, QueueRetryDelayMs(err == null ? r.retry_after_ms : 0, statusFailures), queueDeadline);
                    if (gen != _pipelineGen) yield break;
                    continue;
                }
                if (r.code == AssignGateResult.CodeQueueing)
                {
                    if (r.queue_source == "login" && !string.IsNullOrEmpty(r.queue_token))
                        queueToken = r.queue_token;
                    Log($"assign-gate queueing source={r.queue_source} rank={r.queue_rank} total={r.queue_total}");
                    Status(r.queue_source == "login"
                        ? UiText.Format(UiTextIds.GAME_GAMECLIENT_0016,r.queue_rank + 1,Math.Max(r.queue_total, r.queue_rank + 1))
                        : holdingToken ? UiText.Get(UiTextIds.GAME_GAMECLIENT_0015) : UiText.Get(UiTextIds.GAME_GAMECLIENT_0017));
                    OnQueueUpdate?.Invoke(r); // 放在 Status 之后:选服界面用它写更清楚的「第几位 / 共几人」
                    yield return WaitQueueMs(gen, QueueRetryDelayMs(r.retry_after_ms, statusFailures), queueDeadline);
                    if (gen != _pipelineGen) yield break;
                    continue;
                }
                if (r.code == AssignGateResult.CodeQueueExpired && holdingToken)
                {
                    // Queue slot lost (e.g. client slept) — restart from assign-gate.
                    queueToken = null;
                    statusFailures = 0;
                    Log("assign-gate queue slot expired; queueing again");
                    Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0018));
                    continue;
                }
                // 无票 429(IP 桶或账号冷却):按 30、60、120 秒退避重调,与第 1 步共用次数上限(§11.5「未持有 queue_token」)。
                if (r.code == AssignGateResult.CodeRateLimited && rateLimitedRetries < RateLimitedMaxRetries)
                {
                    long waitMs = QueueRetryDelayMs(RateLimitedBackoffMs(++rateLimitedRetries));
                    Log($"assign-gate rate limited; retrying in {waitMs}ms");
                    Status(UiText.Format(UiTextIds.GAME_GAMECLIENT_0012,waitMs / 1000));
                    yield return WaitQueueMs(gen, waitMs, queueDeadline);
                    if (gen != _pipelineGen) yield break;
                    continue;
                }
                // 其余交外层:503 zone_* / 404(终态,不重入)、401,以及无票的 410(免得不等待地反复重调)、500 与重试用完的 429。
                if (r.code != AssignGateResult.CodeOk)
                {
                    ReportFlowFailure(onError, DescribeAssignCode(r), $"assign-gate rejected code={r.code} error={r.error}");
                    yield break;
                }
                assigned = r;
                break;
            }
            _queueWaitGen = 0; // 轮到了,接下来是连接与入场,不再能「取消排队」
            Log($"assigned gate {assigned.gate_ip}:{assigned.gate_port}");

            // ── 3~6. Connect, verify, bind session, enter ──
            // 口令回退只给口令登录:没拿到 token 时 gate 上用口令认证。第三方登录在上面已确认拿到了 token。
            yield return ConnectAndEnter(gen, zoneId,
                assigned.gate_ip, (int)assigned.gate_port,
                SafeBase64(assigned.token_payload), SafeBase64(assigned.token_signature),
                credential.IsPassword ? credential.Password : null, onSuccess, onError,
                wsUrl: assigned.gate_ws_url);
        }

        /// <summary>
        /// POST /api/login 的请求体。口令登录带账号与口令;第三方登录只带登录方式与渠道凭证,账号与口令留空
        /// (服务端从凭证算出账号,不读这两个字段)。
        /// </summary>
        public static GatewayLoginRequest BuildHttpLoginRequest(uint zoneId, LoginCredential credential, string deviceId)
            => new GatewayLoginRequest
            {
                zone_id = zoneId,
                account = credential.IsPassword ? credential.Account : string.Empty,
                password = credential.IsPassword ? credential.Password : string.Empty,
                auth_type = credential.AuthType,
                auth_token = credential.IsPassword ? string.Empty : credential.AuthToken,
                device_id = deviceId ?? string.Empty,
            };

        /// <summary>
        /// 申请注销(POST /api/account/delete,服务端 docs/design/account-deletion.md §4.2):注销要求重新认证,凭据与 /api/login 同形;
        /// Apple 另带这次重新授权拿到的 authorization_code(login 换票后立刻撤销,§8)。结论按 <see cref="ClassifyAccountDeletion"/> 分支。
        /// </summary>
        public IEnumerator RequestAccountDeletion(uint zoneId, LoginCredential credential, string authorizationCode,
                                                  Action<GatewayAccountDeletionResult> onDone, Action<string> onError)
            => _http.DeleteAccount(BuildAccountDeletionRequest(zoneId, credential, authorizationCode), onDone, onError);

        /// <summary>撤销注销(POST /api/account/delete/cancel,§4.4):凭冷静期内 /api/login 签发、留在 <see cref="AccessToken"/> 的令牌。</summary>
        public IEnumerator CancelAccountDeletion(uint zoneId, Action<GatewayAccountDeletionResult> onDone, Action<string> onError)
            => _http.CancelAccountDeletion(zoneId, AccessToken, onDone, onError);

        /// <summary>POST /api/account/delete 的请求体:凭据字段取自 <see cref="BuildHttpLoginRequest"/>,两处按登录方式取字段的规则只有这一份。</summary>
        public static GatewayAccountDeletionRequest BuildAccountDeletionRequest(uint zoneId, LoginCredential credential, string authorizationCode)
        {
            var login = BuildHttpLoginRequest(zoneId, credential, null);
            return new GatewayAccountDeletionRequest
            {
                zone_id = login.zone_id,
                auth_type = login.auth_type,
                auth_token = login.auth_token,
                account = login.account,
                password = login.password,
                authorization_code = authorizationCode ?? string.Empty,
            };
        }

        /// <summary>
        /// POST /api/assign-gate 的请求体。带 access token:服务端只认它解出的账号
        /// 做免排队判定与排队身份,不再接受客户端自报的账号名。
        /// queue_token 只在持票查询失败后的恢复重入时带(服务端 open-server-rate-limit-design.md §11.5 第 3 条),首次分配为空。
        /// 全限定:Loginpb.AssignGateRequest(proto)与 HTTP DTO 同名,两个命名空间都在 using 里,不限定会 CS0104。
        /// </summary>
        public static MmorpgClient.Net.AssignGateRequest BuildAssignGateRequest(uint zoneId, string accessToken, string deviceId,
                                                                               string queueToken = null)
            => new MmorpgClient.Net.AssignGateRequest
            {
                zone_id = zoneId,
                access_token = accessToken ?? string.Empty,
                device_id = deviceId ?? string.Empty,
                queue_token = queueToken ?? string.Empty,
            };

        /// <summary>
        /// Steps 3-6 of the pipeline, shared with the redirect flow (which
        /// receives raw token bytes from RedirectToGateNotify instead of
        /// base64 JSON fields).
        ///
        /// <paramref name="preConnected"/> 是重定向专用:那条路必须"先连上新 gate、
        /// 再关旧的",所以建连接这一步由 <see cref="RedirectFlow"/> 提前做掉,这里只接管。
        /// 传 null 时按老路自己建连接(EnterZone 首次进入,本来就没有旧连接要保)。
        /// </summary>
        private IEnumerator ConnectAndEnter(int gen, uint zoneId, string ip, int port, byte[] payload, byte[] signature,
                                            string passwordFallback,
                                            Action onSuccess, Action<string> onError,
                                            IFramedConnection preConnected = null, string wsUrl = null)
        {
            // 世代已经翻篇:预建的连接没人接管了,必须自己关掉,否则泄漏一条 TCP + 两个线程。
            if (gen != _pipelineGen) { preConnected?.Dispose(); yield break; }
            _pipelineTicketAccepted = false;
            Log($"[gate] connecting {ip}:{port}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0019));
            if (preConnected != null)
            {
                AdoptGate(preConnected);
            }
            else
            {
                try { ConnectGate(ip, port, wsUrl); }
                catch (Exception ex) { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), $"connect gate: {ex.Message}"); yield break; }
            }
            // 连上之后才认这个地址:失败时 AssignedGate 还是老 gate,
            // 跨区验证脚本读到的"落区证据"就不会是一条从没连上过的地址。
            AssignedGate = $"{ip}:{port}";

            _gate.OnMessage += DispatchInbound;
            _gate.OnDisconnected += HandleTransportDisconnected;

            try
            {
                _gate.Send(new ClientTokenVerifyRequest
                {
                    Payload = ByteString.CopyFrom(payload),
                    Signature = ByteString.CopyFrom(signature),
                    DeviceId = _deviceId ?? "",
                });
            }
            catch (Exception ex)
            {
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), $"token verify: {ex.Message}");
                yield break;
            }
            // 验票等待(服务端 docs/design/cross-zone-scene-travel.md §12.5.4 CL-8):gate 明确拒票、或这条连接
            // 已经没了,都当帧收口,不再干等满 TokenVerifyTimeoutSec —— 重定向路径上干等只会让 _redirecting 多挂。
            // 循环形状与 Call 同序:先 Tick(派发本帧收到的帧与断线哨兵)、再判;Tick 里若启动了新管线
            // (登录期重定向),Tick 之后的世代检查先退出,不会被误判成断线。
            // 具体拒绝原因只进 "[gate] token rejected" 日志;首登路径的 onError 会直接显示在选服界面,
            // 所以给人看的只有固定句子。
            var verifyingGate = _gate;
            float deadline = Time.realtimeSinceStartup + TokenVerifyTimeoutSec;
            var verify = PipelineWaitOutcome.Waiting;
            while (true)
            {
                if (gen != _pipelineGen) yield break;
                Tick();
                if (gen != _pipelineGen) yield break;
                verify = ClassifyPipelineWait(TokenVerified, _tokenRejectedByGate,
                    IsStillCurrentGate(verifyingGate), Time.realtimeSinceStartup, deadline);
                if (verify != PipelineWaitOutcome.Waiting) break;
                yield return null;
            }
            if (verify == PipelineWaitOutcome.RejectedByServer)
            {
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0020), "gate rejected the login ticket");
                yield break;
            }
            if (verify == PipelineWaitOutcome.ConnectionLost)
            {
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0021), "connection lost while waiting for token verify");
                yield break;
            }
            if (verify == PipelineWaitOutcome.TimedOut)
            { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), "token verify timeout"); yield break; }
            // 验票通过 = 这条连接确实挂在目标 gate 上了,"所在区"从这一刻起才算数。
            // 重定向时 zoneId 形参恒为 0(它只管选角过滤),所在区由 RedirectFlow 从票据里解出来。
            CurrentZoneId = _redirecting ? _redirectZoneId : zoneId;
            _pipelineTicketAccepted = true;
            Log($"gate token verified, zone={CurrentZoneId}");

            // ── TCP Login: binds this TCP session to the account on the
            // zone's login service (writes login_session:{sid} -> account).
            // Prefer token re-auth so the password never rides the game TCP;
            // fall back to password when the HTTP step didn't issue tokens.
            Log("session login started");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0022));
            var loginReq = BuildSessionLoginRequest(passwordFallback);

            LoginResponse loginResp = null;
            yield return Call(MessageIds.Login, loginReq,
                LoginResponse.Parser, r => loginResp = r,
                e => FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0008), $"login: {e}"));
            if (gen != _pipelineGen) yield break;
            if (loginResp == null) yield break;
            if (loginResp.ErrorMessage != null && loginResp.ErrorMessage.Id != 0)
            {
                // gate 上的 Login 是防沉迷的拦截点(没实名、未成年人不在可玩时段),这两种给明确文案。
                FailPipeline(gen, onError, DescribeAntiAddictionTip(loginResp.ErrorMessage.Id) ?? UiText.Format(UiTextIds.GAME_GAMECLIENT_0023,loginResp.ErrorMessage.Id),
                    $"login rejected tip={loginResp.ErrorMessage.Id}");
                yield break;
            }
            if (!string.IsNullOrEmpty(loginResp.AccessToken))
                SetTokens(loginResp.AccessToken, loginResp.RefreshToken, loginResp.AccessTokenExpire);
            Log($"session login ok, players={loginResp.Players.Count}");
            CacheRoleMetadata(loginResp.Players);

            // ── 选角 / 建角 ──
            ulong playerId = 0;
            if (_redirecting && _redirectPlayerId != 0)
            {
                // 跨区/跨 gate 重定向:沿用当前角色,不重新弹选角
                playerId = _redirectPlayerId;
            }
            else if (_reconnecting && _reconnectPlayerId != 0)
            {
                // 短重连沿用已登录角色，不重新选角，也不在角色列表为空时建角。
                playerId = _reconnectPlayerId;
            }
            else
            {
                // 按选中区过滤(规则见 ZonePlayers):角色列表取自刚才 Login 应答(CacheRoleMetadata 已记下)。
                var zonePlayers = ZonePlayers(_roleRoster, zoneId);

                if (PlayerChooser != null)
                {
                    // 建角被服务端以"可修正"的原因拒绝(名字不合规 / 重名 / 敏感词 / 服务端繁忙)时,
                    // 带着同一个 choice 回到建角页让玩家改名或再点一次。不设轮数上限:玩家随时可以取消回选服
                    // (服务端 docs/design/guild-phase2/03-names.md §3.22)。传输错误仍由 CreatePlayerCo 收掉整条管线。
                    // 进场失败(3023)且连接还在时也回到这里(EnterGameAndWaitScene 的 onReselect):服务端保留了本连接的登录态,
                    // 同一连接上可以重进同一角色,也可以换角或建角,换角由 EnterGameOnConnection 先 LeaveGame。
                    // 所以有选角界面时「选角 → 进场」是一个循环,在这里收尾;重定向 / 短重连 / 无界面路径走下面的统一出口。
                    var choice = new PlayerChoice();
                    int reselects = 0;
                    while (true)
                    {
                        while (true)
                        {
                            yield return PlayerChooser(zoneId, zonePlayers, choice);
                            if (gen != _pipelineGen) yield break;
                            if (choice.Cancelled)
                            { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0024), "role selection cancelled"); yield break; }
                            if (!choice.CreateNew) { playerId = choice.SelectedPlayerId; break; }

                            // A deliberate profession default is UI state, not a stable server identity.
                            // Resolve it once for this request; leave choice unchanged for rejection/reopen.
                            if (!TryResolveCreationAppearance(choice.ClassId, choice.Gender, choice.AppearanceId, out var requestAppearance))
                            {
                                choice.RejectHint = UiText.Get(UiTextIds.GAME_GAMECLIENT_0025);
                                choice.CreateNew = false;
                                continue;
                            }
                            ulong newId = 0;
                            string reject = null;
                            yield return CreatePlayerCo(gen, choice.ClassId, choice.Gender, choice.Name, requestAppearance,
                                loginResp.Players, id => newId = id, hint => reject = hint, onError);
                            if (gen != _pipelineGen) yield break;
                            if (reject != null)
                            {
                                // Name / ClassId / Gender / AppearanceId 原样保留,建角页据此回填
                                choice.RejectHint = reject;
                                choice.CreateNew = false;
                                continue;
                            }
                            if (newId == 0) yield break; // CreatePlayerCo 已 FailPipeline
                            playerId = newId;
                            break;
                        }
                        if (playerId == 0)
                        { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0026), "no role selected"); yield break; }
                        // 记住该区最近进入的角色(选角屏用来标注 [上次])
                        if (!_redirecting && zoneId != 0)
                            MmorpgClient.Core.ClientSettings.SetLastPlayer(zoneId, playerId);
                        string reselectHint = null;
                        Action<string> reselect = null;
                        if (!_redirecting && !_reconnecting && reselects < MaxEnterReselects) reselect = hint => reselectHint = hint;
                        yield return EnterGameAndWaitScene(gen, playerId, onSuccess, onError, passwordFallback, reselect);
                        if (gen != _pipelineGen || reselectHint == null) yield break;
                        ++reselects;
                        choice.CreateNew = false;
                        choice.EnterRejectHint = reselectHint;
                        playerId = 0;
                        // 建角或换角重新 Login 之后角色列表可能变了:按最新的应答重建。
                        zonePlayers = ZonePlayers(_roleRoster, zoneId);
                    }
                }
                else if (zonePlayers.Count == 0)
                {
                    // 无界面路径:名字留空由服务端生成(RoleNameRule 配的前缀 + 随机后缀),拒绝即失败
                    ulong newId = 0;
                    yield return CreatePlayerCo(gen, 0, 0, "", null, loginResp.Players, id => newId = id, null, onError);
                    if (gen != _pipelineGen) yield break;
                    if (newId == 0) yield break;
                    playerId = newId;
                }
                else
                {
                    playerId = zonePlayers[0].PlayerId;
                }
            }
            if (playerId == 0)
            { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0026), "no role selected"); yield break; }

            // 记住该区最近进入的角色(选角屏用来标注 [上次])
            if (!_redirecting && zoneId != 0)
                MmorpgClient.Core.ClientSettings.SetLastPlayer(zoneId, playerId);

            // 重定向 / 短重连 / 无界面路径:进场失败照旧拆连接回选服(不传 onReselect)。
            yield return EnterGameAndWaitScene(gen, playerId, onSuccess, onError, passwordFallback);
        }

        private static bool TryResolveCreationAppearance(uint classId, uint gender, string selected, out string requestAppearance)
        {
            requestAppearance = null;
            if (classId < 1 || classId > 4 || gender < 1 || gender > 2) return false;
            if (!string.IsNullOrEmpty(selected) && !QdaoCharacterCatalog.IsCreatableAppearance(selected)) return false;
            var resolved = QdaoCharacterCatalog.ResolveRole(classId, gender, selected);
            if (!QdaoCharacterCatalog.IsCreatableAppearance(resolved)) return false;
            requestAppearance = resolved;
            return true;
        }

        /// <summary>
        /// CreatePlayer(带职业/性别/名字/外观)并从"全量列表响应"里 diff 出新角色 id。
        /// classId/gender 传 0 表示交给服务端取默认(配表第一个职业 / 男);name 传空串表示由服务端生成
        /// (只给无界面路径,正式建角页必填)。
        /// 服务端回名字 tip 或可重试的失败(见 <see cref="RoleNameRules.TipText"/> /
        /// <see cref="RoleNameRules.RetryableCreateHint"/>)且 <paramref name="onRetryableReject"/> 非空时,
        /// 只把文案交给它、**不拆管线**,由调用方回到建角页;其它 tip 与传输错误照旧 FailPipeline。
        /// </summary>
        private IEnumerator CreatePlayerCo(int gen, uint classId, uint gender, string name, string appearanceId,
            Google.Protobuf.Collections.RepeatedField<AccountSimplePlayerWrapper> known,
            Action<ulong> onCreated, Action<string> onRetryableReject, Action<string> onError)
        {
            Log($"create player started class={classId} gender={gender}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0027));
            var knownIds = new HashSet<ulong>();
            foreach (var w in known)
                if (w.Player != null) knownIds.Add(w.Player.PlayerId);

            CreatePlayerResponse cpResp = null;
            yield return Call(MessageIds.CreatePlayer,
                new CreatePlayerRequest
                {
                    ClassId = classId,
                    Gender = gender,
                    Name = name ?? "",
                    AppearanceId = appearanceId ?? "",
                },
                CreatePlayerResponse.Parser, r => cpResp = r,
                e => FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0048), $"create player: {e}"));
            if (gen != _pipelineGen) yield break;
            if (cpResp == null) yield break;
            if (cpResp.ErrorMessage != null && cpResp.ErrorMessage.Id != 0)
            {
                uint tipId = cpResp.ErrorMessage.Id;
                // 名字的最终裁定在服务端(字数按 RoleNameRule 配表、重名、敏感词),客户端预检只挡明显的格式问题,
                // 所以这里以 tip 为准给文案。可重试的失败原样再点创建是安全的:同名同职业同性别的重试
                // 会被服务端认作"上次应答丢失"并直接返回已建好的角色(03-names §3.11)。
                string hint = RoleNameRules.TipText(tipId, cpResp.ErrorMessage.Parameters)
                              ?? RoleNameRules.RetryableCreateHint(tipId);
                if (hint != null && onRetryableReject != null)
                {
                    Log($"create player rejected tip={tipId}, back to role creation");
                    onRetryableReject(hint);
                    yield break;
                }
                // 本区暂停创建新角色(区服目录的运营开关):换个区才能建,原地重试没有用,回选服界面并给出原因。
                if (tipId == (uint)login_error.KLoginZoneCreateRoleClosed)
                {
                    FailPipeline(gen, onError, ZoneCreateRoleClosedMessage, $"create player rejected tip={tipId} (zone closed for new characters)");
                    yield break;
                }
                FailPipeline(gen, onError, UiText.Format(UiTextIds.GAME_GAMECLIENT_0028,tipId), $"create player rejected tip={tipId}");
                yield break;
            }

            CacheRoleMetadata(cpResp.Players);
            ulong newId = FindCreatedPlayer(cpResp.Players, knownIds, name, classId, gender);
            if (newId == 0)
            { FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0029), "create player response has no uniquely matching new role"); yield break; }

            // Validate the server-owned saved ID, not its display-only compatibility alias.
            if (!string.IsNullOrEmpty(appearanceId) &&
                (!_knownRoles.TryGetValue(newId, out var createdRole) || createdRole.AppearanceId != appearanceId))
            {
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0030),
                    $"server did not persist the requested appearance={appearanceId} player_id={newId}");
                yield break;
            }
            Log($"created new player {newId} class={classId} gender={gender} name={ResolveRoleName(newId)} appearance={ResolveCharacterId(newId)}");
            onCreated(newId);
        }

        private static ulong FindCreatedPlayer(IEnumerable<AccountSimplePlayerWrapper> players,
            HashSet<ulong> knownIds, string name, uint classId, uint gender)
        {
            string normalized = null;
            if (!string.IsNullOrEmpty(name) && !RoleNameRules.TryNormalize(name, out normalized, out _))
                return 0;

            // 已提交但应答丢失的具名请求可能已出现在登录列表。账号角色顺序不能用于确定重试的结果。
            ulong match = 0;
            foreach (var wrapper in players)
            {
                var role = wrapper?.Player;
                if (role == null || role.PlayerId == 0) continue;
                bool matches = normalized == null ? !knownIds.Contains(role.PlayerId)
                    : string.Equals(role.Name, normalized, StringComparison.Ordinal) &&
                      (classId == 0 || role.ClassId == classId) && (gender == 0 || role.Gender == gender);
                if (!matches) continue;
                if (match != 0) return 0;
                match = role.PlayerId;
            }
            return match;
        }

        /// <summary>
        /// EnterGame + wait for the NotifyEnterScene push. The EnterGame reply
        /// only means "request accepted" — the login service finishes the data
        /// load / scene routing asynchronously (entergamelogic.go).
        /// </summary>
        /// <param name="passwordFallback">换角时 LeaveGame 清掉了登录态、要在同一连接上重新 Login 时用(同 ConnectAndEnter)。</param>
        /// <param name="onReselect">
        /// 非 null = 有选角界面、可以回选角:服务端推进场失败(3023)而连接还在时不拆连接,把给人看的原因交给它,
        /// 由调用方回到选角(服务端特意保留了本连接的登录态,供同一连接重试)。null = 照旧拆连接回选服。
        /// </param>
        private IEnumerator EnterGameAndWaitScene(int gen, ulong playerId, Action onSuccess, Action<string> onError,
            string passwordFallback = null, Action<string> onReselect = null)
        {
            Log($"[enter] entering game player_id={playerId}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0031));
            _enteredScene = false;
            // 在**发出** EnterGame 之前就开始听失败 tip:login 的异步链与 gRPC 应答走的是两条通道
            // (tip 经 Kafka → gate 推送),快速失败时 tip 可能先于应答到达,晚置位就漏掉了。
            // 代价:tip 早到只是先记下,收口要等下面的 Call 返回(最迟是它 15s 的 RPC 超时)才走到
            // 等待循环 —— 不中途打断在途 RPC 是刻意取舍(打断要另起一套取消语义,而应答通常是毫秒级)。
            _enterRejectedByServer = false;
            _enterFailedTipId = 0;
            _awaitingSceneEntry = true;
            // 发 EnterGame:同一连接上换角先 LeaveGame、结果不明时同一请求重发一次、LeaveGame 清掉登录态后重新 Login,
            // 都在 EnterGameOnConnection(GameClient.RoleSwitch.cs);它在真正发出 EnterGame 之前再复位一次失败 tip,
            // 并负责记 _enterRequestPlayerId(它要先读到「本连接上可能还绑着的角色」)。
            var outcome = new EnterGameOutcome();
            yield return EnterGameOnConnection(gen, playerId, passwordFallback, onError, outcome);
            if (gen != _pipelineGen) yield break;
            var egResp = outcome.Response;
            if (egResp == null) yield break; // 管线已收口(EnterGameOnConnection 里 FailPipeline 过)
            if (egResp.ErrorMessage != null && egResp.ErrorMessage.Id != 0)
            { FailPipeline(gen, onError, UiText.Format(UiTextIds.GAME_GAMECLIENT_0032,egResp.ErrorMessage.Id), $"enter game rejected tip={egResp.ErrorMessage.Id}"); yield break; }
            // 先于 PlayerId 置位:读本机待确认记录的地方一看到这名角色,拿到的就是它的归属修订号(沿用在途进场时应答是合成的,为 0 = 未知)。
            OwnerRevision = egResp.OwnerRevision;
            PlayerId = egResp.PlayerId != 0 ? egResp.PlayerId : playerId;
            Log($"enter game accepted, player_id={PlayerId}");

            // Match the production robot's authoritative scene-ready budget:
            // a saturated scene loop can legitimately delay the first push.
            //
            // 连接已失(断线,或被踢线 34)时当帧收口(服务端 docs/design/cross-zone-scene-travel.md §12.5.4 CL-8):
            // 那之后还干等满 SceneEntryTimeoutSec,只会让 RedirectFlow 的 _redirecting 多挂;断线通知已由
            // HandleTransportDisconnected / 踢线处理器发过,这里只补管线自己的收口。
            // 循环形状与验票等待相同(先 Tick、再判,见 ConnectAndEnter);判定优先级见 ClassifyPipelineWait。
            var enterGate = _gate;
            float deadline = Time.realtimeSinceStartup + SceneEntryTimeoutSec;
            var entry = PipelineWaitOutcome.Waiting;
            while (true)
            {
                if (gen != _pipelineGen) yield break;
                Tick();
                if (gen != _pipelineGen) yield break;
                entry = ClassifyPipelineWait(_enteredScene, _enterFailedTipId != 0,
                    IsStillCurrentGate(enterGate), Time.realtimeSinceStartup, deadline);
                if (entry != PipelineWaitOutcome.Waiting) break;
                yield return null;
            }
            // 进场通知与失败 tip 同帧到达时以进场为准:人已经进去了,不能再把连接拆掉。
            if (entry == PipelineWaitOutcome.RejectedByServer)
            {
                // 服务端明说"这次进场没成"(契约见 IsEnterFailureTip),不必再等满期限。
                // 具体原因只在服务端日志里,这里只有这一个码可说。与超时同一条收口:拆连接、回选服。
                // (_enterFailedTipId 不随断线清零,见字段注释;所以它与断线同一次 Poll 派发时仍判成这一支。)
                uint failedTip = _enterFailedTipId;
                Log($"[enter] server reported enter failure tip={failedTip}");
                // 有选角界面、连接还在:不拆连接,回到选角。服务端特意保留了本连接的登录态供同一连接重试
                // (entergamelogic.go notifyEnterGameFailed);再进同一角色直接 EnterGame,换角先 LeaveGame
                // (C++ 版 3023 不解绑,见 GameClient.RoleSwitch.cs)。连接已失(3023 常紧跟踢线)照旧拆连接回选服。
                if (onReselect != null && IsStillCurrentGate(enterGate))
                {
                    Log("[enter] keeping the connection and returning to role selection");
                    _awaitingSceneEntry = false;
                    PlayerId = 0;
                    OwnerRevision = 0;
                    onReselect(EnterRejectedReselectHint);
                    yield break;
                }
                _enterRejectedByServer = true;
                FailPipeline(gen, onError, DescribeTravelTip(failedTip), $"enter game failed tip={failedTip}");
                yield break;
            }
            if (entry == PipelineWaitOutcome.ConnectionLost)
            {
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0033), "connection lost while waiting for scene entry");
                yield break;
            }
            if (entry == PipelineWaitOutcome.TimedOut)
            {
                // 兜底:服务端的失败通知是 best-effort(推不到就只有这条超时)。
                // Stop polling this gate before surfacing the timeout so a
                // late NotifyEnterScene cannot split InGame from the UI state.
                FailPipeline(gen, onError, UiText.Get(UiTextIds.GAME_GAMECLIENT_0034), "scene entry timeout");
                yield break;
            }

            _awaitingSceneEntry = false;
            InGame = true;
            Log($"[enter] entered game player_id={PlayerId}");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0035));
            onSuccess();
        }

        // ── Redirect (cross-zone / gate migration) ───────────────────────
        //
        // 服务端半边只做一件事:cpp/nodes/gate/handler/event/gate_event_handler.cpp
        // 的 RedirectToGateEventHandler 把 target_ip / target_port / token_payload /
        // token_signature / token_deadline 打进 RedirectToGateNotify(msg 124)推给客户端,
        // **搬迁动作全在客户端**。login 侧开关 HomeZone.RedirectOnEnterEnabled 默认关着,
        // 正是因为客户端不做下面这套动作就会卡死:login 的 EnterGame 那时已经回了成功
        // 并清掉了登录会话,老 gate 上再没有任何东西会推进这个玩家,客户端自己重试只会撞
        // kLoginSessionNotFound。
        //
        // 契约里最容易误解的一点:票据只认证**这一条 TCP**,不是跨区的登录会话转移。
        // 目标 gate 校验 HMAC-SHA256(gate_token_secret, token_payload) 与 token_signature
        // 常数时间相等,再解出 GateTokenPayload 校验 gate_node_id == 本 gate、
        // expire_timestamp > now(cpp/nodes/gate/handler/rpc/client_message_processor.cpp
        // DispatchTokenVerify)。校验通过只是把这条连接标成 verified —— 新 zone 的 login
        // 那边**没有**任何会话。所以必须完整重跑 Login + EnterGame,这正是 ConnectAndEnter
        // 干的事,**不能跳**;跳掉的客户端会连上一个哑连接,表现为"重定向后卡死"。
        //
        // 参考实现逐条对齐 robot/pkg/redirect.go 的 FollowRedirect:
        //   ① 本地校验目标(地址;token_deadline 只记日志不拦截,见 ValidateRedirectTarget)
        //   ② 环路熔断  ③ 可达性探测
        //   ④ 换连接(先连新、后关旧)              ⑤ 票据原样转发  ⑥ 重跑 Login+EnterGame
        //
        // robot 的第 ⑦ 步"补投握手期间攒下的推送"(ReplayDeferred)在这里**不需要对应代码**:
        // GateTcpClient 的读线程始终把帧塞进 _inbox 这条 ConcurrentQueue,握手期间到达的推送
        // 一条都没丢;ConnectAndEnter 的等待循环每帧调 Tick() → _gate.Poll(),队列自然被排空。
        // 换句话说 inbox 本身就是 robot 那个 deferred 队列,而且不需要显式 replay。
        // (对应地,GateTcpClient.Poll 里的 _disposed 判据保证旧连接残留的帧不会漏到新会话上。)
        //
        // 各等待点怎么收口(服务端 docs/design/cross-zone-scene-travel.md §12.5.4 CL-8;
        // 有界各段之和见 RedirectFlowWorstCaseSec):
        //   探测(ProbeGate)                 ≤ RedirectProbeTimeoutSec,之后查世代;
        //   验票(ConnectAndEnter)           ≤ TokenVerifyTimeoutSec,gate 明确拒票或连接已失当帧收口;
        //   Login / EnterGame                走 Call,各 ≤ RpcTimeoutSec,断线当帧收口;EnterGame 结果不明(超时 / 1003)时
        //                                    同一请求重发一次(GameClient.RoleSwitch.cs),所以 EnterGame 一段 ≤ 2 × RpcTimeoutSec;
        //   等入场(EnterGameAndWaitScene)   ≤ SceneEntryTimeoutSec,进场失败 tip 或连接已失当帧收口。
        // 验票与等入场的判定共用 ClassifyPipelineWait,"连接已失"只看主线程的 _gate(IsStillCurrentGate)。
        // 两个例外,不在任何上界内:
        //   · 选角:只在 _redirectPlayerId==0 时出现,等的是玩家操作,本来就没有上界;
        //   · OpenGate 同步建连:阻塞主线程,时长由操作系统决定(探测通过后目标才变黑洞时约 21s)。
        // 第二条腿上再来一条 msg 124(链式重定向)不再干等:新的一段 RedirectFlow 当帧接管,上一段按管线世代退出。
        // 上面的上界是「一段」的;链式时整体最多 MaxRedirectHops 段。跨 zone 传送的第二条腿走票据分支、不会再被改派
        // (§12.7),链式只出现在 gate 排空迁移上(同 zone 的票据不带目标区),见 RedirectFlow 里 chained 一段。
        // finally 里清 _redirecting 的时机:本段没被下一段接管时照旧在退出时清,上面各点收口越早,它清得越早;
        // 被接管时不清,归下一段管(_redirectGen)。

        /// <summary>
        /// 两次成功进场之间允许连续跟随的重定向次数上限,与 robot 的 MaxRedirectHops 同值。
        /// 配错的归属映射(A 的映射指向 B、B 的又指回 A)会让两边 gate 互相踢皮球,
        /// 没有这道熔断就是一个不停重连的死循环。
        /// 计数在成功进场(NotifyEnterScene)时归零,见 <see cref="NoteSceneEnteredForRedirect"/>。
        /// 还没进场又被改派(链式重定向)时逐跳累计,正是这个上限要管的情形。
        /// </summary>
        public const int MaxRedirectHops = 3;

        /// <summary>
        /// 记一次成功进场,把跟随重定向的跳数归零(与 robot 的 NoteSceneEntered 同语义)。
        /// 熔断防的是重定向来回弹:来回弹发生在登录期,弹的过程中不会成功进场,所以进场后归零不削弱它。
        /// 进场之后再收到的 msg 124 是新的一次换 gate(gate 排空迁移、跨 zone 传送),不能和之前的跳数累计:
        /// 一个 zone 的 gate 逐台换完,同一个玩家可能被迁不止 MaxRedirectHops 次,累计下去第 4 次就会被拒并断线
        /// (服务端 docs/design/gate-drain-session-migration.md §7.3、§10 第 2 条)。
        /// </summary>
        private void NoteSceneEnteredForRedirect() => _redirectHops = 0;

        /// <summary>目标 gate 可达性探测预算(秒),与 robot redirectDialTimeout 同值。</summary>
        private const float RedirectProbeTimeoutSec = 5f;

        /// <summary>验票等待预算(秒):发出 ClientTokenVerifyRequest 后等应答(ConnectAndEnter)。</summary>
        private const float TokenVerifyTimeoutSec = 10f;

        /// <summary>单次请求-响应的超时(秒),见 <see cref="Call{TResp}"/>。</summary>
        private const float RpcTimeoutSec = 15f;

        /// <summary>EnterGame 受理之后等 NotifyEnterScene 的预算(秒),见 EnterGameAndWaitScene。</summary>
        private const float SceneEntryTimeoutSec = 60f;

        /// <summary>
        /// 收到 msg 124 之后,RedirectFlow 换连接这一段有界各段的最坏耗时(秒)
        /// = 探测 + 验票 + 3 个 RPC + 等入场。3 个 RPC 指新连接上的 Login、EnterGame,以及 EnterGame 结果不明时
        /// 同一请求的那一次重发(EnterGameOnConnection)。新连接上没有绑着的角色,不会走换角的 LeaveGame / 重新 Login。
        /// 不含选角(只在 _redirectPlayerId==0 时出现,等玩家操作,没有上界)与 OpenGate 的同步建连
        /// (时长由操作系统决定)—— 后者连同按帧检查的粒度,由 CityTravelRequest.CrossZoneSlackSeconds 的余量去盖。
        /// <see cref="CityTravelRequest.CrossZoneTimeoutSeconds"/> 由它推出;别处不许手抄这个和,
        /// 任何一段改值,总上限都在编译期跟着变。
        /// </summary>
        public const float RedirectFlowWorstCaseSec =
            RedirectProbeTimeoutSec + TokenVerifyTimeoutSec + 3f * RpcTimeoutSec + SceneEntryTimeoutSec;

        /// <summary>
        /// 只做本地可判的检查,不碰网络;返回 null 表示通过,否则是给人看的失败原因。
        /// 对齐 robot/pkg/redirect.go 的 RedirectTarget.Validate,**唯一的刻意差异是 token_deadline**:
        /// 这里只打日志、不拦截(理由见方法体内注释)。
        /// 纯函数:本机时间由调用方传入(<paramref name="nowUnixSec"/>,unix 秒),便于 EditMode 回归测试;
        /// <paramref name="pastDeadlineSec"/> 为本机时间越过 token_deadline 的秒数,未越过或未下发 deadline 时为 -1,
        /// 只供调用方打排障日志,**不得**据此拒绝。
        /// </summary>
        public static string ValidateRedirectTarget(RedirectToGateNotify ev, long nowUnixSec, out long pastDeadlineSec)
        {
            pastDeadlineSec = -1;
            if (ev == null) return "empty notify";
            if (string.IsNullOrWhiteSpace(ev.TargetIp)) return "empty target_ip";
            if (ev.TargetPort == 0 || ev.TargetPort > 65535) return $"invalid target_port {ev.TargetPort}";
            // token_deadline 是 gate 侧 GateTokenPayload.expire_timestamp 的副本,单位是
            // **unix 秒**(不是本仓库常见的毫秒),由 scene_manager 按**服务端时钟**签出(TTL 300s)。
            //
            // 为什么不拿本机时钟判过期并拦截:
            //   ① 本机时钟不可信。玩家机器比服务端快 ≥300s 时,msg 124 一到就会被本地判"已过期",
            //      每次跨区传送(含回家)必现;robot 同款校验跑在服务端时钟下,压测永远测不出来。
            //   ② msg 124 到达时服务端已经放行:源实体即将销毁、归属已交给目标 zone。客户端在这里
            //      自行作废,等于把一次服务端认可的传送单方面变成断线,没有任何收益。
            //   ③ 有效期的权威是目标 gate:DispatchTokenVerify 用服务端时钟校验
            //      expire_timestamp > now,过期即回 token_expired 并关连接
            //      (cpp/nodes/gate/handler/rpc/client_message_processor.cpp "Check expiry" 段)。
            //
            // 票据真过期时怎么收场:目标 gate 回 ClientTokenVerifyResponse(success=false) 后立刻 shutdown
            // (延迟强关只是兜底),拒绝应答与 FIN 背靠背到达,通常和断线哨兵在同一次 Poll 里先后派发:
            // 客户端先记一条 "[gate] token rejected: token expired",随后哨兵经 HandleTransportDisconnected
            // 发出通用断线通知(此时 DisconnectReason 为 null,显示的是通用断线文案);ConnectAndEnter 的
            // 验票等待在同一帧判成"被拒",走 FailPipeline → RedirectFlow 的 onError,补一条 LogError 与
            // 状态栏文案,断线通知已发过、不会重复。
            // 拒绝应答单独先到(FIN 晚一个 Poll)时,FailPipeline 当帧就 Dispose 了连接,哨兵不再派发,
            // 由 onError 发出唯一一次带原因的通知。两种时序的最终状态栏相同。会话同样报废,但判定出自服务端。
            //
            // 调用方仍据 pastDeadlineSec 打一条日志,专门用来排查玩家时钟偏差:它是本机时间越过 deadline
            // 的秒数;服务端签发即下发,所以它加上 300 近似就是"本机比服务端快了多少"(还含网络延迟)。
            if (ev.TokenDeadline > 0 && nowUnixSec >= ev.TokenDeadline)
                pastDeadlineSec = nowUnixSec - ev.TokenDeadline;
            return null;
        }

        /// <summary>
        /// 目标 gate 可达性探测:拨通就挂,只为把"地址不对"变成一条立刻可见的错误。
        ///
        /// 为什么非探不可:换连接用的 <c>TcpClient.Connect</c> 是**同步阻塞**的,拿它去连一个
        /// 被黑洞掉的 target_ip,Unity 主线程会卡满 SYN 重试(Windows 上约 21 秒),整个客户端
        /// 表现为"静默卡死" —— 与 robot 那边 muduo 拨号永不返回错误是同一类症状
        /// (见 robot/pkg/redirect.go 的 probeTCP)。先用带超时的异步连接探一次,不通就在
        /// **还连着老 gate** 的时候失败出去。
        /// </summary>
        private static IEnumerator ProbeGate(string host, int port, float timeoutSec, Action<string> onFail)
        {
            System.Net.Sockets.TcpClient probe = null;
            System.Threading.Tasks.Task task = null;
            string err = null;
            try
            {
                probe = new System.Net.Sockets.TcpClient { NoDelay = true };
                task = probe.ConnectAsync(host, port);
            }
            catch (Exception ex) { err = ex.Message; }

            if (err == null)
            {
                float deadline = Time.realtimeSinceStartup + timeoutSec;
                while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                if (!task.IsCompleted)
                {
                    err = $"connect timed out after {timeoutSec:0.#}s";
                    // 下面 Close 之后这个 Task 必然以异常收场。不观察它,.NET 会在终结器线程上
                    // 抛 UnobservedTaskException,在播放器日志里就是一条没有上下文的无主报错。
                    task.ContinueWith(t => { _ = t.Exception; },
                                      System.Threading.Tasks.TaskScheduler.Default);
                }
                else if (task.IsFaulted)
                {
                    err = task.Exception?.GetBaseException().Message ?? "connect failed";
                }
            }
            try { probe?.Close(); } catch { }
            if (err != null) onFail(err);
        }

        /// <summary>
        /// 重定向失败的统一出口。**刻意不做静默丢弃**:走到这里说明这条会话已经没救了 ——
        /// 老 gate 的登录会话在 EnterGame 成功时就被清掉,不会再有 RoutePlayer 到来,
        /// 悄悄咽下去只会让玩家卡在一条哑连接上。所以既要炸出可见的错误,也要主动断线,
        /// 把控制权交回外层(UI 回登录 / DevAutoPilot 判失败)。
        ///
        /// 换连接**之前**失败时老连接其实还活着,这里主动断掉是刻意的:重定向意味着服务端
        /// 已经认定这个玩家的归属不在本 zone,继续赖在老 gate 上没有意义。
        /// 换连接**之后**失败由 ConnectAndEnter 的 FailPipeline 走同一条路(见 RedirectFlow 的 onError)。
        /// </summary>
        private void FailRedirect(string target, string reason)
        {
            LogError($"[gate] redirect to {target} failed: {reason}");
            string text = UiText.Get(UiTextIds.GAME_GAMECLIENT_0036);
            Status(text);
            // 文案随断线通知带出去:选服界面的断线处理器排在 Status 之后执行,不带的话会被
            // "与服务器的连接已断开"盖掉(见 DisconnectReason)。
            DisconnectInternal(notify: true, forceNotification: true, reason: text);
        }

        private IEnumerator RedirectFlow(RedirectToGateNotify ev)
        {
            string target = $"{ev?.TargetIp}:{ev?.TargetPort}";

            // ① 本地判据先行。这一段全部在**老连接还活着**的时候做完,失败即就地作废。
            long localNow = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long pastDeadlineSec;
            string invalid = ValidateRedirectTarget(ev, localNow, out pastDeadlineSec);
            if (invalid != null) { FailRedirect(target, invalid); yield break; }
            if (pastDeadlineSec >= 0)
                Log($"[gate] redirect token looks expired by local clock, proceeding anyway " +
                    $"(gate decides): local_now={localNow} deadline={ev.TokenDeadline} " +
                    $"past_deadline_sec={pastDeadlineSec}");

            // ② 环路熔断(robot MaxRedirectHops 同值同语义)。
            if (_redirectHops >= MaxRedirectHops)
            {
                FailRedirect(target, $"hop limit reached ({MaxRedirectHops} hops), refusing to follow");
                yield break;
            }
            _redirectHops++;
            // 这一跳的序号:进场通知会把 _redirectHops 归零,完成日志要用这里记下的值。
            int hop = _redirectHops;

            // 链式重定向:上一段 RedirectFlow 还没进场(_redirecting 仍为真),当前连接 —— 也就是上一段的目标 gate ——
            // 又推来一条 msg 124。两种来源(服务端 docs/design/gate-drain-session-migration.md §13):
            //   · gate 排空迁移撞上跨 zone 传送的交接:迁到同 zone 的新 gate 后,第二条腿的 EnterGame 被 login 按落点改派到别的 zone;
            //   · 上一段的目标 gate 自己也开始排空。
            // 这不是重复推送:旧连接的派发在上一段第一个 yield 之前就摘掉了,能派发到这里的只可能来自当前连接。
            // 接着跟,受上面的跳数上限约束(与 robot 的 FollowRedirect 一致);不跟的话这条腿只能等满入场超时后失败。
            // 上一段换连接时已把角色、所在区、战斗 battle_id 清掉,下面三处取不到新值时沿用上一段捕获的
            // (CarryOverOnChainedRedirect)。上一段的协程在下一次恢复时按管线世代退出,不触发任何回调。
            bool chained = _redirecting;
            if (chained)
                Log($"[gate] redirect arrived before the previous one entered a scene; following it hop={hop}/{MaxRedirectHops}");

            CancelReconnect();
            int gen = ++_pipelineGen;   // 作废任何在跑的管线(链式时含上一段的第二条腿),重定向接管连接
            int redirectGen = ++_redirectGen;
            _redirecting = true;
            // ResetConnectionState 会清 PlayerId,先捕获以沿用当前角色。EnterGame 应答还没回来时
            // PlayerId 是 0,退回本次请求里的角色 —— 否则第二条腿会重新弹选角,而目标区的角色列表
            // 按区过滤,玩家的角色(归属别的区)不在里面,只能选错或新建(GO-5 让登录时重定向更常见)。
            _redirectPlayerId = CarryOverOnChainedRedirect(
                ResolveRedirectPlayerId(PlayerId, _enterRequestPlayerId), _redirectPlayerId, chained);
            // 目标 gate 属于哪个区:从票据里**只读**解出来,只为展示(CurrentZoneId)。票据本身仍然原样转发。
            // 解不出来不算重定向失败 —— 这不是安全校验,验票是目标 gate 的事;保留旧值并留一条日志即可。
            // 同样要赶在 ResetConnectionState 之前捕获旧值(它会把 CurrentZoneId 清零)。
            uint ticketZoneId = ParseTicketZoneId(ev.TokenPayload);
            uint zoneBeforeRedirect = (uint)CarryOverOnChainedRedirect(CurrentZoneId, _redirectZoneId, chained);
            if (ticketZoneId == 0)
                Log($"[gate] redirect ticket carries no zone id, keep current zone={zoneBeforeRedirect}");
            _redirectZoneId = ticketZoneId != 0 ? ticketZoneId : zoneBeforeRedirect;
            // 战斗直连要在重定向后自愈,而 ResetConnectionState 会 Close 链路并清掉 battle_id,
            // 先捕获。**不能只指望服务端推 NotifyBattleReconnect**:那条推送只在
            // enter_gs_type==LOGIN_RECONNECT(旧会话已 StateDisconnecting)或实体被重建走
            // RestoreBattleFreezeOnLogin 时发出;gate 迁移时旧会话通常仍是 StateOnline →
            // login 判 ReplaceLogin → 两条分支都不触发(scene 侧 player_battle.cpp
            // OnPlayerEnterScene 的两步守卫)。gate 不中继战斗(turn-based §22 D66),
            // 重定向后唯一的恢复路径就是客户端用这里捕获的 battle_id 走 RequestBattleTicket 重建直连
            // (服务端若同时推 BattleReconnectS2C,链路按 battle_id + 在途补签去重)。
            // 补签失败不会静默:链路以 BattleGone / Unreachable 终结,BattleClient 据此收敛或提示玩家。
            // 链式时上一段已 Close 链路、它的成功回调也不会再跑,battle_id 从 _redirectBattleId 接过来。
            ulong participantBattleId = BattleLink != null && BattleLink.Role != eBattleTicketRole.BattleTicketRoleObserver
                ? BattleLink.BattleId
                : 0;
            ulong battleIdBeforeRedirect = CarryOverOnChainedRedirect(participantBattleId, _redirectBattleId, chained);
            _redirectBattleId = battleIdBeforeRedirect;

            // 从这一刻起,老连接不再驱动任何状态 —— 但**先不关**(还要留着兜底,见 ③)。
            //
            // robot 那边靠"换连接必须由 RecvLoop 自己做"来保证这件事:单线程的接收循环
            // 停在处理器里,老连接期间不可能再派发任何东西。Unity 这边没有这种天然屏障:
            // 本处理器是在 _gate.Poll() 的调用栈里跑的,Poll 返回之后主循环每帧还会接着
            // 派发老连接的消息,而 ③ 的探测会 yield 几帧甚至几秒。那段时间里,老 zone 的
            // 推送是噪声,更糟的是老 gate 万一先断开,HandleTransportDisconnected 会抢在
            // 重定向完成之前把 UI 打回登录。摘掉这两个事件就把窗口封死了。
            var stale = _gate;
            if (stale != null)
            {
                stale.OnMessage -= DispatchInbound;
                stale.OnDisconnected -= HandleTransportDisconnected;
                // 还排在旧 gate 队列里的请求,gate 已在 124 之前逐条回过 1003(先于 124 到达,已按请求号收口);
                // 之后再发到旧 gate 的请求只会收到 1003 且回包不再派发,所以不再往它上面发(见 _retiredGate)。
                _retiredGate = stale;
            }

            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0037));
            Log($"[gate] redirect to {target} hop={hop}/{MaxRedirectHops} " +
                $"token_payload={ev.TokenPayload.Length}B deadline={ev.TokenDeadline}");
            try
            {
                // ③ 探一次目标 gate 通不通(理由见 ProbeGate)。
                //    老连接此刻还连着(只是上面刚摘掉了事件,不再派发),探不通就在这里失败,
                //    不会出现"关了旧的又连不上新的"的裸奔窗口。
                string probeErr = null;
                // 小游戏(WebSocket)没有原始套接字可探,也不需要:它的 Connect 不阻塞,通不通由第 ④ 步等到打开为止来判。
                if (!ClientTransport.UseWebSocket)
                    yield return ProbeGate(ev.TargetIp, (int)ev.TargetPort, RedirectProbeTimeoutSec,
                                           e => probeErr = e);
                if (gen != _pipelineGen) yield break;
                if (probeErr != null)
                {
                    FailRedirect(target, $"target gate unreachable: {probeErr}");
                    yield break;
                }

                // ④ 换连接:**先把新连接建起来**,确认成功之后才关旧的
                //    (次序对齐 robot SwapConn;理由见 OpenGate 的注释)。
                IFramedConnection fresh = null;
                string connErr = null;
                try { fresh = OpenGate(ev.TargetIp, (int)ev.TargetPort, ev.TargetWsUrl); }
                catch (Exception exc) { connErr = exc.Message; }
                if (connErr != null) { FailRedirect(target, $"connect gate: {connErr}"); yield break; }

                // WebSocket 的 Connect 立即返回:等它真正打开再往下走(TCP 到这里已经连上,不进循环)。老连接此刻还连着,
                // 打不开就在这里失败,仍然不会出现"关了旧的又连不上新的"。期限与上面的探测相同,两者只走其一。
                float openDeadline = Time.realtimeSinceStartup + RedirectProbeTimeoutSec;
                bool freshLost = false;
                Action onFreshLost = () => freshLost = true;
                fresh.OnDisconnected += onFreshLost;
                while (!fresh.Connected && !freshLost && Time.realtimeSinceStartup < openDeadline)
                {
                    fresh.Poll();
                    yield return null;
                    // 世代已经翻篇:这条预建的连接没人接管了,自己关掉。
                    if (gen != _pipelineGen) { fresh.Dispose(); yield break; }
                }
                fresh.OnDisconnected -= onFreshLost;
                if (!fresh.Connected)
                {
                    fresh.Dispose();
                    FailRedirect(target, "target gate unreachable: connection did not open");
                    yield break;
                }

                ResetConnectionState();   // 旧连接与旧 zone 的会话状态到这一刻才清掉
                _enterRejectedByServer = false;   // 管线可能在走到 EnterGame 之前就失败,不能读到上一次的值
                // ⑤⑥ 票据 payload / signature **原样**转发(签名是 64 个 ASCII 十六进制字符
                //     装在 bytes 里,绝不能解码),随后在新连接上完整重跑 Login + EnterGame。
                yield return ConnectAndEnter(gen, 0,
                    ev.TargetIp, (int)ev.TargetPort,
                    ev.TokenPayload.ToByteArray(), ev.TokenSignature.ToByteArray(),
                    null,
                    () =>
                    {
                        Log($"[gate] redirect complete gate={AssignedGate} player_id={PlayerId} hop={hop}");
                        if (battleIdBeforeRedirect != 0)
                        {
                            // 与服务端可能推来的 NotifyBattleReconnect 幂等(链路内部按
                            // battle_id + 在途补签去重),两者谁先到都只补签一次
                            Log($"[battle-direct] rebuilding the direct link after redirect battle_id={battleIdBeforeRedirect}");
                            BattleLink?.HandleReconnectHint(battleIdBeforeRedirect);
                        }
                    },
                    e =>
                    {
                        // 已经换过连接了:老连接关了、老 zone 的登录会话也早没了,这条会话就是死的。
                        // FailPipeline 已经 ResetConnectionState,这里补一次带通知的断线让 UI 收场。
                        LogError($"[gate] redirect to {target} failed after swap: {LastFlowFailure}");
                        // 只有"服务端明说进场失败"时才把原因拼给玩家看(那段是 DescribeTravelTip 的玩家文案);
                        // 其余失败(验票、登录、断线等)玩家只需要知道要重新登录,原因在上面的 LogError 里。
                        // 文案随断线通知带出去,免得被选服界面的"连接已断开"盖掉(见 DisconnectReason)。
                        string text = _enterRejectedByServer
                            ? UiText.Format(UiTextIds.GAME_GAMECLIENT_0038,e)
                            : UiText.Get(UiTextIds.GAME_GAMECLIENT_0036);
                        Status(text);
                        DisconnectInternal(notify: true, forceNotification: true, reason: text);
                    },
                    preConnected: fresh);
            }
            finally
            {
                // 被下一段 RedirectFlow 接管(链式)时 _redirecting 与 battle_id 归下一段管,这里不碰;
                // 其余退出(进场成功、失败、被登出或新的 EnterZone 作废)照旧清掉。
                if (redirectGen == _redirectGen)
                {
                    _redirecting = false;
                    _redirectBattleId = 0;
                }
            }
        }

        /// <summary>
        /// Explicit C2S EnterScene. Server normally pushes NotifyEnterScene
        /// automatically after EnterGame, so use this only when switching
        /// scene at runtime (instance / dungeon / mirror).
        /// </summary>
        public IEnumerator EnterScene(uint sceneConfigId, ulong sceneId,
                                      Action onSuccess, Action<string> onError)
        {
            var req = new EnterSceneC2SRequest
            {
                SceneInfo = new SceneInfoComp
                {
                    SceneConfigId = sceneConfigId,
                    SceneId = sceneId,
                },
            };
            EnterSceneC2SResponse resp = null;
            yield return Call(MessageIds.EnterScene, req, EnterSceneC2SResponse.Parser,
                r => resp = r, e => onError($"enter scene: {e}"));
            if (resp == null) yield break;
            if (resp.ErrorMessage != null && resp.ErrorMessage.Id != 0)
            { onError($"enter scene tip={resp.ErrorMessage.Id}"); yield break; }
            onSuccess();
        }

        // ── 跨 zone 传送的在途状态(RPC 本体在 WorldTravel/ZoneTravelClient.cs)──────────
        //
        // 为什么状态放这里、RPC 放那边:RPC 要用的消息号与 proto 类要等服务端 regen + 客户端两个 gen
        // 脚本跑过才存在,Assets/Scripts 只有一个 asmdef、一红全红,所以把"会红的代码"收进一个文件。
        // 而在途状态必须由本类收口(msg 124 / msg 23 / 断线 / Tick 都在这里),且不依赖任何新符号。

        /// <summary>
        /// 传送失败码 → 给人看的文案。码只写枚举名、不写数字:号由服务端导表器(data/tip/Tip.xlsx)发,
        /// 手抄的数字下次导表就可能对不上(AGENTS.md §7.5)。枚举来自 generated/code/proto/tip/ 下的
        /// scene_error_tip / cross_server_error_tip / common_error_tip 三份 proto,都已收进 tools/gen_proto.ps1。
        /// 覆盖传送链会回到客户端的全部码(服务端 docs/design/cross-zone-scene-travel.md §12.5.4 CL-6):
        /// 同步拒绝走 TravelToZone 应答体,受理后的失败走 msg 23,未成且回不到原地时再带同码踢线 34。
        /// 认不出的码退回裸编号 —— 宁可显示得难看,也不要编一个可能是错的原因。
        /// </summary>
        public static string DescribeTravelTip(uint tipId) => tipId switch
        {
            (uint)scene_error.KZoneTravelTargetZoneNotFound => UiText.Get(UiTextIds.GAME_GAMECLIENT_0039),
            (uint)scene_error.KZoneTravelInBattle => UiText.Get(UiTextIds.GAME_GAMECLIENT_0040),
            (uint)scene_error.KZoneTravelInTeam => UiText.Get(UiTextIds.GAME_GAMECLIENT_0041),
            (uint)scene_error.KZoneTravelTargetBusy => UiText.Get(UiTextIds.GAME_GAMECLIENT_0042),
            (uint)scene_error.KEnterSceneFailed => UiText.Get(UiTextIds.GAME_GAMECLIENT_0043),
            // 以下都是同步拒绝(走响应体),不属于 IsTravelFailureTip 认的"受理后失败",所以不进那个判据:
            // 在途期间一条同码的推送若被当成失败,会把一次还没结束的传送判死。
            (uint)scene_error.KEnterSceneSceneNotFound => UiText.Get(UiTextIds.GAME_GAMECLIENT_0044),
            (uint)scene_error.KEnterSceneChangingScene => UiText.Get(UiTextIds.GAME_GAMECLIENT_0045),
            // 服务端还挂着一次归属交接(跨区传送,或同 zone 跨节点换图的冻结)时又收到 TravelToZone。
            // 客户端自己的在途闸在 TravelToZone 的 RPC 超时(RpcTimeoutSec)后就放开了,服务端交接可能
            // 仍在进行,这时再点一次就会收到它。
            (uint)cross_server_error.KSceneTransferInProgress => UiText.Get(UiTextIds.GAME_GAMECLIENT_0046),
            // TravelToZone 不是 GM 消息,这条 RPC 上的 kFeatureUnavailable 只来自服务端的"实体退出中"闸
            // (停机 / 排空 / 身份冲突时,连接还在但实体正在退出),说成"暂时无法传送"不算编造原因。
            (uint)common_error.KFeatureUnavailable => UiText.Get(UiTextIds.GAME_GAMECLIENT_0047),
            // 换图 / 进镜像副本的请求在服务端内部没拿到结果(scene_manager 不可达或超时)。结果未知:
            // 多数情况没换成、留在原地,少数情况稍后仍会被搬过去 —— 所以文案只说"繁忙、稍后再试",
            // 不说"失败";也**不**进 IsTravelFailureTip(那是"确定没成"的判据,跨区传送的失败不发这个码)。
            // 服务端:docs/design/grpc-client-deadline-failure-callback.md §5。
            (uint)scene_error.KEnterSceneServerBusy => UiText.Get(UiTextIds.GAME_GAMECLIENT_0048),
            // 换图请求没送到 scene 节点(节点正在重启 / 换主)时 gate 推的码,同样是结果未知,口径同上一条。
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_GAMECLIENT_0048),
            // gate 限流写在信封上:这一包没有送到 scene,确定没有执行。
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_GAMECLIENT_0057),
            // 直达某条分线(跨图寻神秘商人)时 scene_manager 选线预检的三个拒绝,文案与切线面板同一份。
            (uint)scene_error.KEnterSceneSceneFull => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0028),
            (uint)scene_error.KSceneChannelUnavailable => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0030),
            (uint)scene_error.KSceneChannelSwitchCooldown => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0025),
            _ => UiText.Format(UiTextIds.GAME_GAMECLIENT_0049,tipId),
        };

        /// <summary>
        /// 这条 tip 是不是"这次传送没成"。受理之后服务端只会用这几个码报失败:跨区走
        /// kZoneTravelTargetBusy、同区换图走 kEnterSceneFailed,同步拒绝的那几个码则走响应体
        /// (见 ZoneTravelClient),为省心一并认下。
        ///
        /// 为什么不是"在途期间收到任何 tip 都算失败":那样一条**无关**的 tip(别的系统推的、限流的)
        /// 会把一次其实成功的传送先报成失败,紧接着玩家又被搬过去 —— 正是别处费力避免的
        /// "先报失败、后传送成功"。认不出的码不在这里下结论,交给调用方自己的超时预算兜底。
        /// </summary>
        public static bool IsTravelFailureTip(uint tipId) =>
            tipId == (uint)scene_error.KZoneTravelTargetZoneNotFound ||
            tipId == (uint)scene_error.KZoneTravelInBattle ||
            tipId == (uint)scene_error.KZoneTravelInTeam ||
            tipId == (uint)scene_error.KZoneTravelTargetBusy ||
            tipId == (uint)scene_error.KEnterSceneFailed;

        /// <summary>
        /// 这条 tip 是不是"EnterGame 受理之后,进场没成"。契约(服务端 docs/design/cross-zone-scene-travel.md
        /// §12.5.2):EnterGame 应答无错只表示**已受理**;之后 login 的异步链没成(预加载失败、
        /// SceneManager.EnterScene 被拒……),服务端经 gate 推一条 msg 23,码**统一**是 kEnterSceneFailed,
        /// 具体原因只进服务端日志。普通登录与重定向后的第二条腿是同一条路、同一个码。
        ///
        /// 为什么不是"等进场期间收到任何 tip 都算失败":与 <see cref="IsTravelFailureTip"/> 同一口径 ——
        /// 一条无关的 tip 会把一次其实成功的进场先拆掉连接。认不出的码不下结论,交给 60s 超时兜底。
        ///
        /// 注意同一个码也属于 IsTravelFailureTip(游戏内同区换图失败)。两者靠**所处阶段**区分:
        /// 本判据只在等进场时生效(_awaitingSceneEntry),那时 InGame 为假,不可能有换图在途。
        /// </summary>
        public static bool IsEnterFailureTip(uint tipId) =>
            tipId == (uint)scene_error.KEnterSceneFailed;

        /// <summary>
        /// 踢线(msg 34,GameKickPlayerRequest.reason.id)的原因 → 断线文案;返回 null 表示用通用断线文案。
        /// 契约(服务端 docs/design/cross-zone-scene-travel.md §12,S3L1-1 第二层出口):跨区传送受理后没成、
        /// 而源 scene 已无法让玩家留在原地时,服务端先推传送失败 tip,紧跟一条带同一码的踢线,玩家须重登。
        /// 只认传送失败码(与 <see cref="IsTravelFailureTip"/> 同一口径);顶号等其它踢线原因、以及
        /// 未填原因(0)一律不下结论,维持原来的通用文案 —— 宁可笼统,也不要把别的原因说成传送失败。
        /// </summary>
        public static string DescribeKickReason(uint reasonId) =>
            reasonId == (uint)login_error.KLoginMinorPlayTimeOver ? MinorPlayTimeOverMessage
            // 账号注销(服务端 docs/design/account-deletion.md §7.2):申请成功后踢掉在线设备带冷静期码,到期执行时带执行中码。
            // 两种都不自动重连:冷静期内进不了游戏,执行中的账号也撤不回来。
            : reasonId == (uint)login_error.KLoginAccountDeletionPending ? AccountDeletionPendingMessage
            : reasonId == (uint)login_error.KLoginAccountDeletionInProgress ? AccountDeletionExecutingMessage
            // 官方通行证改密 / 停用(§3.6):令牌已作废,自动重连也进不来,不重连。
            : reasonId == (uint)login_error.KLoginPassportCredentialChanged ? PassportCredentialChangedMessage
            : IsTravelFailureTip(reasonId) ? DescribeTravelTip(reasonId) + UiText.Get(UiTextIds.GAME_GAMECLIENT_0050) : null;

        /// <summary>
        /// 重定向后第二条腿要沿用的角色:已进游戏(PlayerId 非 0)取当前角色;EnterGame 应答还没回来时
        /// 取本次 EnterGame 请求里的角色。两者都是 0 才返回 0(调用方据此重新选角)。
        /// </summary>
        public static ulong ResolveRedirectPlayerId(ulong currentPlayerId, ulong enterRequestPlayerId) =>
            currentPlayerId != 0 ? currentPlayerId : enterRequestPlayerId;

        /// <summary>
        /// 链式重定向(搬到新 gate 的途中、还没进场又收到一条 msg 124)时要不要沿用上一段捕获的值:
        /// 本段取到非 0 就用本段的;取不到 —— 上一段换连接时清掉了 —— 且确实是链式,才沿用上一段的。
        /// 不是链式时一律用本段的值,哪怕是 0:上一次重定向留下的旧值与这一次无关。
        /// 角色、所在区、战斗 battle_id 三项同一规则,见 RedirectFlow。
        /// </summary>
        public static ulong CarryOverOnChainedRedirect(ulong fresh, ulong previous, bool chained) =>
            fresh != 0 || !chained ? fresh : previous;

        /// <summary>管线等待点(验票、等入场)每一帧的判定结果,见 <see cref="ClassifyPipelineWait"/>。</summary>
        public enum PipelineWaitOutcome
        {
            Waiting,
            Succeeded,
            RejectedByServer,
            ConnectionLost,
            TimedOut,
        }

        /// <summary>
        /// 管线等待点的纯判定(ConnectAndEnter 的验票等待、EnterGameAndWaitScene 的等入场共用)。
        /// 优先级:成功 &gt; 服务端明确拒绝 &gt; 连接已失 &gt; 到期,理由:
        ///  - 成功优先:沿用"进场通知与失败 tip 同帧时以进场为准"的约定(人已经进去了,不能再拆连接)。
        ///    断线会经 DisconnectInternal 清掉 _enteredScene / TokenVerified,所以断线一旦派发,
        ///    "成功"就不可能再压过它 —— 连接没了,进去了也没用。
        ///  - 拒绝优先于断线:gate 拒票后紧跟 shutdown,服务端推进场失败 tip 后也常紧跟踢线;拒绝与断线哨兵
        ///    常在同一次 Poll 里先后派发,判成断线会丢掉真正的原因。
        ///  - 到期放在最后:<paramref name="now"/> &gt;= <paramref name="deadline"/> 才算到期,
        ///    与原来 while (now &lt; deadline) 的语义一致。
        /// <paramref name="connectionAlive"/> 必须是主线程判据(<see cref="IsStillCurrentGate"/>),
        /// **不得**读 GateTcpClient.Connected:读线程在 EOF 时先翻 _running、后排断线哨兵,排在哨兵前面的
        /// 拒绝应答 / 进场失败 tip / NotifyEnterScene(乃至 msg 124)这时还在 inbox 里没派发,拿它判断线
        /// 会随机丢掉原因。
        /// </summary>
        public static PipelineWaitOutcome ClassifyPipelineWait(bool succeeded, bool rejectedByServer,
                                                               bool connectionAlive, float now, float deadline)
        {
            if (succeeded) return PipelineWaitOutcome.Succeeded;
            if (rejectedByServer) return PipelineWaitOutcome.RejectedByServer;
            if (!connectionAlive) return PipelineWaitOutcome.ConnectionLost;
            if (now >= deadline) return PipelineWaitOutcome.TimedOut;
            return PipelineWaitOutcome.Waiting;
        }

        /// <summary>
        /// 从服务端签发的 gate 票据里**只读**解出目标 gate 所属的 zone:优先 target_zone_id(跨区传送票),
        /// 为 0 时取 zone_id。解析失败或两者皆 0 返回 0,由调用方决定怎么办。
        /// 只为展示(<see cref="CurrentZoneId"/>),不是安全校验;入参不被改动,
        /// 不影响 payload / signature 原样转发给目标 gate。
        /// </summary>
        public static uint ParseTicketZoneId(ByteString tokenPayload)
        {
            if (tokenPayload == null || tokenPayload.IsEmpty) return 0;
            try
            {
                var ticket = GateTokenPayload.Parser.ParseFrom(tokenPayload);
                return ticket.TargetZoneId != 0 ? ticket.TargetZoneId : ticket.ZoneId;
            }
            catch (InvalidProtocolBufferException)
            {
                return 0;
            }
        }

        /// <summary>
        /// 进入"传送在途"。返回 null = 放行,否则是给人看的拒绝原因。只给 <see cref="ZoneTravelClient"/> 用。
        /// <paramref name="budgetSec"/> 必须大于服务端交接出结论的最坏时长:冻结硬上限 70s
        /// (travel_freeze_cap::kFreezeCap,单调时钟)+ 1s 扫描,最迟约 71s(取值与余量见
        /// ZoneTravelClient.TravelBudgetSec / CityTravelRequest.AcceptedHandoffBudgetSeconds),否则客户端会抢在
        /// 服务端之前宣布超时,随后到达的 msg 124 又把人搬走,UI 上就是"先报失败、后传送成功"。
        /// </summary>
        public string BeginZoneTravel(float budgetSec)
        {
            if (!InGame || !IsGateReady) return UiText.Get(UiTextIds.GAME_ATTRIBUTE_0038);
            if (_redirecting || _travelPending) return UiText.Get(UiTextIds.GAME_GAMECLIENT_0051);
            _travelPending = true;
            _travelDeadline = Time.realtimeSinceStartup + budgetSec;
            // 玩家主动传送是一次新的意图起点,不是"被服务端踢皮球"。MaxRedirectHops 防的是配置环路
            // (A→B→A→B 无人参与的连跳);不在这里归零的话,同一登录会话里第 4 次正常传送会被熔断
            // 并强制断线 —— 而那一刻服务端已经 INCR 了 owner_epoch、销毁了源端实体。
            // robot/pkg/redirect.go 是同款计数,两边要保持同一语义。
            _redirectHops = 0;
            Log($"[travel] zone travel requested; waiting up to {budgetSec}s for the redirect");
            Status(UiText.Get(UiTextIds.GAME_GAMECLIENT_0052));
            return null;
        }

        /// <summary>
        /// 同步失败的收口(RPC 发不出 / 超时 / 响应体带拒绝码)。只给 <see cref="ZoneTravelClient"/> 用。
        /// 异步失败不走这里:msg 23 处理器、断线与 Tick 超时各自收口。已经不在途时是空操作。
        /// </summary>
        public void EndZoneTravel(string status)
        {
            if (!_travelPending) return;
            _travelPending = false;
            Log("[travel] pending travel ended without a redirect");
            if (!string.IsNullOrEmpty(status)) Status(status);
        }

        /// <summary>
        /// 释放技能。表现(FX)由服务端推送的 NotifySkillUsed / NotifySkillInterrupted 驱动
        /// (见 <see cref="WireSceneNotifyHandlers"/>);ReleaseSkill 自己的回包只用来记录拒绝原因。
        /// </summary>
        public void ReleaseSkill(uint skillTableId, ulong targetEntity, UnityEngine.Vector3? position = null)
        {
            var req = new ReleaseSkillRequest
            {
                SkillTableId = skillTableId,
                TargetId = targetEntity,
            };
            if (position.HasValue)
            {
                req.Position = WorldCoordinateConverter.ToServerVector(position.Value);
            }
            CallMethod(MessageIds.ReleaseSkill, req, ReleaseSkillResponse.Parser, (status, response) =>
            {
                if (!status.IsOk)
                {
                    Log($"[skill] ReleaseSkill {skillTableId} failed: {status}");
                    return;
                }
                var tip = response.ErrorMessage?.Id ?? 0;
                if (tip != 0) Log($"[skill] ReleaseSkill {skillTableId} rejected: tip={tip}");
            });
        }

        // ── Movement ─────────────────────────────────────────────
        //
        // Coordinate mapping: server uses UE-style (X=forward, Y=right, Z=up).
        // Unity uses (X=right, Y=up, Z=forward). We mirror SpawnActorView's
        // mapping so positions round-trip cleanly:
        //     server.X <-> unity.Z
        //     server.Y <-> unity.X
        //     server.Z <-> unity.Y

        private uint _moveInputSeq;
        private bool _isMoving;

        public uint NextInputSeq() => ++_moveInputSeq;
        public bool IsMoving => _isMoving;

        public void SendMoveStart(UnityEngine.Vector3 startPos, UnityEngine.Vector3 euler,
                                  UnityEngine.Vector3 velocity, UnityEngine.Vector3? targetPos = null)
        {
            var req = new MoveStartC2S
            {
                StartLocation  = WorldCoordinateConverter.ToServerLocation(startPos),
                Rotation       = WorldCoordinateConverter.ToServerRotation(euler),
                Velocity       = WorldCoordinateConverter.ToServerVelocity(velocity),
                TargetLocation = WorldCoordinateConverter.ToServerLocation(targetPos ?? UnityEngine.Vector3.zero),
                ClientTimeMs   = NowUnixMs(),
                InputSeq       = NextInputSeq(),
            };
            _isMoving = TrySendOneWay(MessageIds.MoveStart, req);
            Presentation?.SetMoving(_isMoving);
        }

        public void SendMoveStop(UnityEngine.Vector3 endPos, UnityEngine.Vector3 euler)
        {
            var req = new MoveStopC2S
            {
                EndLocation  = WorldCoordinateConverter.ToServerLocation(endPos),
                Rotation     = WorldCoordinateConverter.ToServerRotation(euler),
                ClientTimeMs = NowUnixMs(),
                InputSeq     = NextInputSeq(),
            };
            SendOneWay(MessageIds.MoveStop, req);
            _isMoving = false;
            Presentation?.SetMoving(false);
        }

        public void SendMoveSync(UnityEngine.Vector3 pos, UnityEngine.Vector3 euler, UnityEngine.Vector3 velocity)
        {
            var req = new MoveSyncC2S
            {
                Location     = WorldCoordinateConverter.ToServerLocation(pos),
                Rotation     = WorldCoordinateConverter.ToServerRotation(euler),
                Velocity     = WorldCoordinateConverter.ToServerVelocity(velocity),
                ClientTimeMs = NowUnixMs(),
                InputSeq     = NextInputSeq(),
            };
            SendOneWay(MessageIds.MoveSync, req);
        }

        private static ulong NowUnixMs()
            => (ulong)System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // ── internals ────────────────────────────────────────────

        private void ConnectGate(string host, int port, string wsUrl) => AdoptGate(OpenGate(host, port, wsUrl));

        /// <summary>
        /// 建一条新的 gate 连接但**不接管**:不碰 _gate / _calls / TokenVerified。
        /// 抛异常时内部已经把半成品连接关掉了,调用方不用善后。
        ///
        /// 之所以要把"建连接"和"接管"拆开:重定向必须先把新连接建起来、确认成功之后
        /// 才允许关旧连接(对齐 robot/pkg/client.go GameClient.SwapConn 的次序)。
        /// 反过来先关旧的,一旦新 gate 连不上,玩家就被扔在一条已经关掉的连接上,
        /// 谁也救不回来 —— 老 gate 那边的登录会话早在 EnterGame 成功时就被清掉了。
        /// </summary>
        private IFramedConnection OpenGate(string host, int port, string wsUrl)
        {
            var fresh = ClientTransport.Create(_codec);
            fresh.OnError += e => Log($"[gate] error: {e}");
            try { fresh.Connect(host, port, wsUrl); }
            catch { fresh.Dispose(); throw; }
            return fresh;
        }

        /// <summary>
        /// 接管一条已经建好的连接。旧连接在这一刻(新连接确定可用之后)才关。
        /// </summary>
        private void AdoptGate(IFramedConnection fresh)
        {
            var stale = _gate;
            _gate = null;
            _retiredGate = null;
            stale?.Dispose();
            // 旧连接上的在途调用结局未知,以 Disconnected 完成(旧字符串 "disconnected",ZoneTravelClient 据此判传送已交接)。
            // 回调此刻看到的 _gate 为空:回调里重发会以 NotSent 失败,不会抢在新连接验票之前发出(gate 对未验签的请求直接断连)。
            _calls.FailAll(RpcStatus.Disconnected("disconnected"));
            RpcGuard.Reset();
            TokenVerified = false;
            _tokenRejectedByGate = false; // 每条连接的握手状态,只在这里复位(见字段注释)
            _gate = fresh;
            _disconnectNotificationSent = false;
        }

        private static byte[] SafeBase64(string s)
        {
            if (string.IsNullOrEmpty(s)) return Array.Empty<byte>();
            // Java/Jackson emits standard padded base64; .NET wants no
            // surrounding whitespace.
            try { return Convert.FromBase64String(s.Trim()); }
            catch { return Array.Empty<byte>(); }
        }

        // 仅供 EditMode 单测替换排队等待与单调时钟(不暴露 public API);null 时走生产单调时钟与逐帧等待。
        private Func<double> _queueClockOverride;
        private Func<long, IEnumerator> _queueWaitOverride;

        private double QueueNowSeconds => _queueClockOverride != null ? _queueClockOverride() : MonotonicSeconds;

        // 正停在排队 / 限流等待上的那条管线的世代;与 _pipelineGen 不同就作废(取消、换管线)。轮到了或失败了归 0。
        private int _queueWaitGen;

        /// <summary>
        /// <see cref="EnterZone"/> 正在排队或等限流过去(开服时可能是几小时)。界面据此提供「取消排队」,放弃用 <see cref="Disconnect"/>:
        /// 这时还没有 gate 连接,协程随世代退出、不发断线通知。服务端的排位不用另外撤销,没人再来查就自己过期;很快回来的人还能接上原来的位置。
        /// </summary>
        public bool IsWaitingInQueue => _queueWaitGen != 0 && _queueWaitGen == _pipelineGen;

        private IEnumerator WaitQueueMs(int gen, long ms, double deadline)
        {
            _queueWaitGen = gen;
            return WaitMs(gen, ms, deadline);
        }

        // 重试前的等待:跟随管线世代(_pipelineGen)与截止时刻(deadline)随时可中断,
        // 避免登出、切服或总预算已到时协程继续干等到 30s / 120s 计时结束。
        private IEnumerator WaitMs(int gen, long ms, double deadline)
        {
            if (_queueWaitOverride != null)
            {
                yield return _queueWaitOverride(ms);
                yield break;
            }
            double until = Math.Min(QueueNowSeconds + ms / 1000.0, deadline);
            while (QueueNowSeconds < until && gen == _pipelineGen) yield return null;
        }

        // 排队 / 限流重试前的等待(服务端 docs/design/open-server-rate-limit-design.md §11.5):
        // 基础间隔 = max(服务端给的 retry_after_ms, 2 秒),服务端没给(0)时就是 2 秒;再加 [0, 基础间隔的 20%] 的均匀抖动,
        // 抖动按不超过 30 秒的基础间隔算(波次提示可能是一小时,不让抖动拖出几分钟)。下限挡住旧网关原样下发的
        // 「区桶补到一个令牌」的 1~2ms,抖动把同一时刻被拒的一批人错开,不让他们同时打回同一个区。
        // 持票查询连续失败时,2 秒的下限换成 QueueBackoffFloorMs 的退避值(第 2 条);consecutiveFailures 缺省 0,口径不变。
        private const long QueueRetryFloorMs = 2000;
        private const long QueueRetryJitterBasisCapMs = 30000;
        // 退避下限封顶 30 秒:login 放行窗口 AdmitTTL(60 秒)的一半,退避中被放行的人仍能在窗口内再查到一次。
        private const long QueueBackoffCapMs = 30000;
        // 排队总预算(第 7 条):与排队令牌的 24 小时绝对寿命一致,再等服务端也只会回 410。
        // access token 只有 2 小时,排队循环里快到期就换新(AccessTokenExpiresSoon),不靠预算兜。
        private const double QueueWaitBudgetSeconds = 24 * 60 * 60;
        private static string QueueBudgetExceededMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0053);
        // access token 剩不到这么久就换新(局内 MaybeRefreshToken 与排队循环共用)。
        private const long AccessTokenRefreshMarginSeconds = 10 * 60;
        // 无票 429 最多重试几次(30、60、120 秒各一次),之后报错交玩家,不无限重试。
        private const int RateLimitedMaxRetries = 3;
        private static string LoginExpiredMessage => UiText.Get(UiTextIds.GAME_GAMECLIENT_0054);

        private static long QueueRetryDelayMs(long serverRetryAfterMs, int consecutiveFailures = 0)
        {
            long baseMs = Math.Max(serverRetryAfterMs, QueueBackoffFloorMs(consecutiveFailures));
            long jitterLimitMs = Math.Min(baseMs, QueueRetryJitterBasisCapMs) / 5;
            return baseMs + (long)(UnityEngine.Random.value * jitterLimitMs);
        }

        /// <summary>
        /// 持票查询连续失败 n 次时的等待下限:n 为 0、1 时 2 秒,之后逐次翻倍,第 5 次起封顶 30 秒(2、4、8、16、30、30…)。
        /// 逐次翻倍到封顶为止,n 再大也不溢出。测试程序集没有 InternalsVisibleTo,所以只能是 public。
        /// </summary>
        public static long QueueBackoffFloorMs(int consecutiveFailures)
        {
            long floor = QueueRetryFloorMs;
            for (int i = 1; i < consecutiveFailures && floor < QueueBackoffCapMs; i++) floor *= 2;
            return Math.Min(floor, QueueBackoffCapMs);
        }

        /// <summary>
        /// 无票请求第 retry 次(1 起)因 429 重试前的等待基数:30、60、120 秒(服务端 open-server-rate-limit-design.md
        /// §11.5「未持有 queue_token」),抖动由 QueueRetryDelayMs 加。public 理由同上。
        /// </summary>
        public static long RateLimitedBackoffMs(int retry) => retry <= 1 ? 30000 : retry == 2 ? 60000 : 120000;

        private bool AccessTokenExpiresSoon() =>
            !string.IsNullOrEmpty(RefreshToken) && _accessTokenExpire != 0 &&
            _accessTokenExpire - DateTimeOffset.UtcNow.ToUnixTimeSeconds() <= AccessTokenRefreshMarginSeconds;

        // ── 换令牌 ──
        // 回包丢了(断网、超时、网关回 500)时,客户端分不清服务端有没有已经轮换。服务端只在轮换后 30 秒内认同一枚旧令牌的重发、
        // 原样回同一对;过了这个窗口再发,会被当成令牌被盗、吊销整条登录(服务端 docs/design/dual-token-authentication.md
        // 「轮换重试的宽限窗口」)。所以结果未知时先在窗口内尽快重发几次,都不行才退到 60 秒一次。
        private const int TokenRefreshQuickRetries = 3;
        private const double TokenRefreshSlowRetrySeconds = 60;
        // 局内换令牌单独用短超时(与 HTTP 的 5 秒相同):通用的 15 秒会让窗口里只来得及重发一次。
        private const float TokenRefreshCallTimeoutSec = 5f;

        /// <summary>
        /// 换令牌连续失败 failures 次(1 起)后隔几秒再发:1、2、4 秒,之后 60 秒。每次最多等 5 秒超时,第三次重发最晚在第 22 秒发出,
        /// 落在服务端 30 秒的重发窗口里。测试程序集没有 InternalsVisibleTo,所以只能是 public。
        /// </summary>
        public static double TokenRefreshRetrySeconds(int failures) =>
            failures > TokenRefreshQuickRetries ? TokenRefreshSlowRetrySeconds : 1 << (Math.Max(failures, 1) - 1);

        /// <summary><see cref="RefreshTokens"/> 的结论。Refreshed 与 Rejected 都不是:暂时没换成,旧令牌留着,稍后再试。</summary>
        private sealed class TokenRefreshResult
        {
            public bool Refreshed; // 已换成新的一对并记下
            public bool Rejected;  // 401:登录失效,令牌已清、外层已通知
            public GatewayRefreshTokenResult Response; // 最后一次的回包;没收到就是 null
            public string Diagnostic; // 英文原因,只进日志
        }

        /// <summary>
        /// 用 refresh token 换一对新令牌(HTTP;免登进区、排队中、断线恢复共用这一份口径):
        ///   - 换成了立刻记下。令牌属于这次登录、不属于发起它的管线,管线中途被取消也要记,否则手里只剩已作废的旧令牌;
        ///   - 401 是登录失效:清令牌,触发 <see cref="OnSessionInvalidated"/>;
        ///   - 限流(429)没有转发到 login,旧令牌一定还有效,不急着重发;其余失败结果未知,按 <see cref="TokenRefreshRetrySeconds"/> 尽快重发。
        /// 途中退出登录或换了账号(手里已不是发出去的那一枚),就不再动任何令牌。
        /// </summary>
        private IEnumerator RefreshTokens(string refreshToken, TokenRefreshResult result)
        {
            for (int failures = 1; ; failures++)
            {
                GatewayRefreshTokenResult r = null;
                string err = null;
                yield return _http.RefreshToken(refreshToken, x => r = x, e => err = e);
                result.Response = r;
                result.Diagnostic = err ?? $"code={r?.code} msg={r?.message}";
                bool issued = r != null && r.code == GatewayLoginResult.CodeOk && !string.IsNullOrEmpty(r.access_token);
                if (RefreshToken != refreshToken)
                {
                    // 同一枚旧令牌的另一次请求先换成了:服务端对两次请求回的是同一对。
                    result.Refreshed = issued && r.refresh_token == RefreshToken;
                    yield break;
                }
                if (issued)
                {
                    AdoptRotatedTokens(r.access_token, r.refresh_token, r.access_token_expire);
                    result.Refreshed = true;
                    yield break;
                }
                if (r != null && r.code == GatewayLoginResult.CodeAuthRejected)
                {
                    result.Rejected = true;
                    InvalidateSession();
                    yield break;
                }
                if (r != null && r.code == GatewayLoginResult.CodeRateLimited) yield break;
                if (failures > TokenRefreshQuickRetries) yield break;
                Log($"token refresh attempt {failures} failed, retrying in {TokenRefreshRetrySeconds(failures)}s: {result.Diagnostic}");
                yield return WaitMs(_pipelineGen, (long)(TokenRefreshRetrySeconds(failures) * 1000), double.PositiveInfinity);
                if (RefreshToken != refreshToken) yield break;
            }
        }

        /// <summary>
        /// 请服务端作废本机已经不要了的一次登录(退出登录等)。尽力而为:本机已经忘掉它,网关连不上时玩家照样算退出了,
        /// 那次登录等令牌自己到期。内存里正用着的那一次不动。
        /// </summary>
        public IEnumerator RevokeLogin(string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken) || refreshToken == RefreshToken) yield break;
            GatewayLogoutResult result = null;
            string error = null;
            yield return _http.Logout(refreshToken, r => result = r, e => error = e);
            if (result == null || result.code != GatewayLoginResult.CodeOk)
                Log($"logout: the server did not revoke the login, it stays valid until it expires: {error ?? $"code={result.code} msg={result.message}"}");
        }

        /// <summary>
        /// 渠道凭证被拒(401)的文案。网关把 login 的业务拒绝原样写成 message = upstream_err=&lt;tip&gt;:
        /// 官方通行证在改密之前签的授权被拒时说清原因,其余一律「登录授权已失效」。
        /// </summary>
        public static string DescribeChannelCredentialRejected(GatewayLoginResult r) =>
            r.message == "upstream_err=" + (uint)login_error.KLoginPassportCredentialChanged
                ? PassportCredentialChangedMessage
                : ChannelCredentialRejectedMessage;

        /// <summary>
        /// HTTP 登录失败码 → 给人看的文案(网关 LoginResponse,服务端 docs/design/third-party-login-end-to-end-design.md §三)。
        /// 500 除了 login 不可达(login_unavailable)与网关内部异常,2026-10-18 起还包括 Tip.xlsx 标了 fault 的
        /// login in-band 码(message 仍是 upstream_err=&lt;tip&gt;):都是服务端出错、凭证不一定有问题,只提示稍后重试,
        /// 不能落到"账号或密码错误"。message 原样留在括号里,玩家反馈时带得出 tip 码。
        /// 测试程序集没有 InternalsVisibleTo,所以只能是 public。
        /// </summary>
        public static string DescribeLoginCode(GatewayLoginResult r) => r.code switch
        {
            GatewayLoginResult.CodeQueueTimeout => UiText.Get(UiTextIds.GAME_GAMECLIENT_0055),
            GatewayLoginResult.CodeAuthRejected => UiText.Get(UiTextIds.GAME_GAMECLIENT_0056),
            GatewayLoginResult.CodeRateLimited  => UiText.Get(UiTextIds.GAME_GAMECLIENT_0057),
            GatewayLoginResult.CodeInternal     => UiText.Format(UiTextIds.GAME_GAMECLIENT_0058,LoginCodeDetail(r)),
            _ => UiText.Format(UiTextIds.GAME_GAMECLIENT_0059,LoginCodeDetail(r)),
        };

        private static string LoginCodeDetail(GatewayLoginResult r)
            => string.IsNullOrEmpty(r.message) ? r.code.ToString() : r.message;

        public static string DescribeAssignCode(AssignGateResult r) => r.code switch
        {
            AssignGateResult.CodeAuthRejected    => LoginExpiredMessage,
            AssignGateResult.CodeZoneNotFound    => UiText.Get(UiTextIds.GAME_GAMECLIENT_0060),
            AssignGateResult.CodeZoneUnavailable => DescribeZoneUnavailable(r.error),
            AssignGateResult.CodeRateLimited     => UiText.Get(UiTextIds.GAME_GAMECLIENT_0057),
            _ => UiText.Format(UiTextIds.GAME_GAMECLIENT_0061,(string.IsNullOrEmpty(r.error) ? r.code.ToString() : r.error)),
        };

        private static string DescribeZoneUnavailable(string tag) => tag switch
        {
            "zone_maintenance" => UiText.Get(UiTextIds.GAME_GAMECLIENT_0062),
            "zone_closed"      => UiText.Get(UiTextIds.GAME_GAMECLIENT_0063),
            "zone_not_open"    => UiText.Get(UiTextIds.GAME_GAMECLIENT_0064),
            _ => UiText.Get(UiTextIds.GAME_GAMECLIENT_0065),
        };

        // ── 账号注销(服务端 docs/design/account-deletion.md §5.2):接口结论 → 界面下一步 ──
        // 四个注销码(kLoginAccountDeletion*)由导表器从 Tip.xlsx 发号,这里只认生成枚举的名字、不写码值:
        // 同一批还有防沉迷的 login 段新码,两边落表先后不定,设计稿里的 2038~2041 不一定是最终码值。

        /// <summary>注销 / 撤销注销接口的结论归成的界面下一步(<see cref="ClassifyAccountDeletion"/>)。</summary>
        public enum AccountDeletionStep
        {
            Scheduled,          // 已进入冷静期(申请成功,或本来就在冷静期)
            Cancelled,          // 撤销成功,账号恢复正常
            Blocked,            // 预检没过,看 blockers
            Reauthorize,        // Apple 授权码无效:重新拉起 Apple
            CredentialRejected, // 凭证无效(口令错、渠道令牌失效、撤销时 access token 失效):渠道重新拉起 SDK,不重发旧令牌
            AlreadyExecuting,   // 已在执行,无法撤销
            RateLimited,        // 网关限流
            Retry,              // 渠道不可用、服务端故障与认不出的结论:稍后重试
        }

        /// <summary>
        /// 注销接口的应答 → 界面下一步:按 tip 分支,不解析 message(§5.2)。tip 为 0 时看 state:申请成功是 1,撤销成功是 0。
        /// </summary>
        public static AccountDeletionStep ClassifyAccountDeletion(GatewayAccountDeletionResult r)
        {
            if (r == null) return AccountDeletionStep.Retry;
            switch (r.tip)
            {
                case (uint)login_error.KLoginAccountDeletionBlocked: return AccountDeletionStep.Blocked;
                case (uint)login_error.KLoginAccountDeletionReauthRequired: return AccountDeletionStep.Reauthorize;
                case (uint)login_error.KLoginAccountDeletionInProgress: return AccountDeletionStep.AlreadyExecuting;
                case (uint)login_error.KLoginAccountDeletionPending:
                    return r.state == 2 ? AccountDeletionStep.AlreadyExecuting : AccountDeletionStep.Scheduled;
                case (uint)login_error.KLoginAccountNotFound: return AccountDeletionStep.CredentialRejected;
            }
            if (r.code == GatewayLoginResult.CodeAuthRejected) return AccountDeletionStep.CredentialRejected;
            if (r.code == GatewayLoginResult.CodeRateLimited) return AccountDeletionStep.RateLimited;
            if (r.code != GatewayLoginResult.CodeOk || r.tip != 0) return AccountDeletionStep.Retry;
            return r.state switch
            {
                1 => AccountDeletionStep.Scheduled,
                0 => AccountDeletionStep.Cancelled,
                2 => AccountDeletionStep.AlreadyExecuting,
                _ => AccountDeletionStep.Retry,
            };
        }

        /// <summary>
        /// 注销预检的挂起原因(低基数枚举串,§5.2)→ 给玩家看的文案。认不出的按「有未完成的游戏内事务」显示,
        /// 服务端以后加原因时客户端不用同批改。
        /// </summary>
        public static string DescribeAccountDeletionBlocker(string reason)
        {
            reason ??= string.Empty;
            if (reason == "guild_leader") return UiText.Get(UiTextIds.GAME_GAMECLIENT_0066);
            if (reason == "role_listed") return UiText.Get(UiTextIds.GAME_GAMECLIENT_0067);
            if (reason == "trade_commerce") return UiText.Get(UiTextIds.GAME_GAMECLIENT_0068);
            if (reason.StartsWith("team_", StringComparison.Ordinal)) return UiText.Get(UiTextIds.GAME_GAMECLIENT_0069);
            if (reason.StartsWith("match_", StringComparison.Ordinal)) return UiText.Get(UiTextIds.GAME_GAMECLIENT_0070);
            if (reason.EndsWith("_asset_op", StringComparison.Ordinal) || reason.EndsWith("_owed", StringComparison.Ordinal) ||
                reason == "player_inbox_item" || reason.StartsWith("guild_trial_", StringComparison.Ordinal))
                return UiText.Get(UiTextIds.GAME_GAMECLIENT_0071);
            return UiText.Get(UiTextIds.GAME_GAMECLIENT_0072);
        }

        /// <summary>挂起清单 → 去重后逐行的文案(多名角色同一原因只列一次);清单为空时给一条兜底。</summary>
        public static string DescribeAccountDeletionBlockers(GatewayAccountDeletionBlocker[] blockers)
        {
            var lines = new List<string>();
            if (blockers != null)
                foreach (var blocker in blockers)
                {
                    string line = DescribeAccountDeletionBlocker(blocker?.reason);
                    if (!lines.Contains(line)) lines.Add(line);
                }
            if (lines.Count == 0) lines.Add(DescribeAccountDeletionBlocker(null));
            return "· " + string.Join("\n· ", lines);
        }

        /// <summary>注销相关的时刻(Unix 秒)→ 本地时间;0 或越界(服务端没给)时说「近期」,不让界面回调抛异常。</summary>
        public static string FormatAccountDeletionTime(long unixSeconds)
            => unixSeconds > 0 && unixSeconds < 253402214400L // 9999-12-31,再大 DateTimeOffset 换算会抛
                ? DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime()
                    .ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                : UiText.Get(UiTextIds.GAME_GAMECLIENT_0073);

        private void FailPipeline(int gen, Action<string> onError, string playerText, string diagnostic)
        {
            if (gen != _pipelineGen) return;
            ResetConnectionState();
            ReportFlowFailure(onError, playerText, diagnostic);
        }

        /// <summary>
        /// 登录 / 切服 / 重连 / 跨区传送失败的统一上报口:玩家文案只交给界面,日志只写英文原因。
        /// 两段不能合用一个串:玩家文案随界面语言变,写进日志就没法按文字查;英文原因直接给玩家看又看不懂。
        /// </summary>
        internal void ReportFlowFailure(Action<string> onError, string playerText, string diagnostic)
        {
            LastFlowFailure = diagnostic;
            _queueWaitGen = 0;
            Log($"[flow] failed: {diagnostic}");
            onError?.Invoke(playerText);
        }

        /// <summary>
        /// 管线等待点的"连接还在"判据:等待开始时捕获的那条连接仍是当前连接。只读主线程状态:
        ///  - _gate 只在主线程上变:该连接的断线哨兵被派发(HandleTransportDisconnected → DisconnectInternal)、
        ///    显式断线或踢线、新管线接管(那时世代已变,等待循环会先按世代退出);
        ///  - 读线程把断线哨兵排在该连接全部数据帧之后,所以这里翻成 false 时,之前到达的帧都已派发过;
        ///  - null 视为已失:等待开始时连接可能已被同一次 Poll 里的哨兵摘掉。
        /// 不读 GateTcpClient.Connected 的理由见 <see cref="ClassifyPipelineWait"/>。通告心跳之后半开 TCP
        /// 会由网络线程的读超时关闭并产生哨兵；验签前或旧 gate 仍由各段期限兜底。
        /// </summary>
        private bool IsStillCurrentGate(IFramedConnection gate) => gate != null && ReferenceEquals(_gate, gate);

        /// <summary>
        /// 请求-响应调用,每次调用自带回调(<see cref="IRpcChannel"/> 的契约):发出即返回,done 恰好调用一次。
        /// 超时 <see cref="RpcTimeoutSec"/>,由 <see cref="Tick"/> 扫描;断线 / 换连接时以 Disconnected 完成;
        /// 未连接、连接已被 msg 124 搬走或发送异常时在返回前同步以 NotSent 完成。回调全部落在主线程。
        /// gate 级失败(排队满 1008、排队超时 / 下游失败 / 重定向 1003 等)是带请求号、body 为空的错误信封,
        /// 以 ServerTip 完成,不会当成功解析空 body(服务端仓 docs/design/client-request-ordering.md §4.7)。
        /// </summary>
        public void CallMethod<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser, RpcDone<TResp> done)
            where TResp : IMessage<TResp>
            => CallMethod(messageId, request, parser, done, RpcTimeoutSec);

        /// <summary>同上,单独指定这次调用的超时(秒)。</summary>
        public void CallMethod<TResp>(uint messageId, IMessage request, MessageParser<TResp> parser, RpcDone<TResp> done,
                                      float timeoutSec)
            where TResp : IMessage<TResp>
        {
            var gate = _gate;
            if (gate == null || !gate.Connected)
            {
                OutstandingCalls.Typed(parser, done)(RpcStatus.NotSent("not connected"), null);
                return;
            }
            if (ReferenceEquals(gate, _retiredGate))
            {
                // msg 124 之后的旧连接:gate 只会回 1003 且回包已不再派发。确定未执行,换到新连接后再发。
                OutstandingCalls.Typed(parser, done)(RpcStatus.NotSent("gate redirected"), null);
                return;
            }
            if (!RpcGuard.TryBeginCall(messageId, out var guardRejection))
            {
                OutstandingCalls.Typed(parser, done)(guardRejection, null);
                return;
            }

            RpcDone<TResp> guardedDone = (status, response) =>
            {
                RpcGuard.CompleteCall(messageId, status);
                done?.Invoke(status, response);
            };
            var completion = OutstandingCalls.Typed(parser, guardedDone);
            ulong id = _calls.Add(Time.realtimeSinceStartup + timeoutSec, completion);
            try
            {
                gate.Send(new ClientRequest
                {
                    Id = id,
                    MessageId = messageId,
                    Body = request.ToByteString(),
                });
            }
            catch (Exception ex)
            {
                // 还在表里才由这里完成;发送失败 = 连接已死,随后的断线处理让其余在途调用以 Disconnected 完成。
                if (_calls.Remove(id))
                    completion(RpcStatus.NotSent($"send failed: {ex.Message}"), null);
                if (ReferenceEquals(_gate, gate))
                    HandleTransportDisconnected();
            }
        }

        /// <summary>
        /// <see cref="CallMethod{TResp}(uint, IMessage, MessageParser{TResp}, RpcDone{TResp})"/> 的协程外形,
        /// 供 <c>yield return</c> 串起来的管线与 <see cref="Game.Battle.IBattleTransport"/> 适配层使用。
        /// 错误仍按旧字符串契约交给 onError(<see cref="RpcStatus.ToLegacyError"/>);新代码直接用 CallMethod。
        /// 等待期间每帧调一次 <see cref="Tick"/>:管线可能跑在主循环不驱动 Tick 的语境里(沿用旧行为)。
        /// </summary>
        public IEnumerator Call<TResp>(uint messageId, IMessage request,
                                       MessageParser<TResp> parser,
                                       Action<TResp> onResp,
                                       Action<string> onError)
            where TResp : IMessage<TResp>
        {
            bool finished = false;
            CallMethod(messageId, request, parser, (status, response) =>
            {
                finished = true;
                if (status.IsOk) onResp(response);
                else onError(status.ToLegacyError());
            });
            while (!finished)
            {
                Tick();
                if (finished) yield break;
                yield return null;
            }
        }

        /// <summary>单向发送(fire-and-forget)。public 理由同 <see cref="Call{TResp}"/>。</summary>
        public void SendOneWay(uint messageId, IMessage request)
            => TrySendOneWay(messageId, request);

        private bool TrySendOneWay(uint messageId, IMessage request)
        {
            var gate = _gate;
            // msg 124 之后的旧连接同样不再发(见 _retiredGate):gate 只会回 1003,移动等状态在新连接入场后重新上报。
            if (gate == null || !gate.Connected || ReferenceEquals(gate, _retiredGate)) return false;
            try
            {
                // 单向消息不登记回调,请求号填 0(不关联):服务端对它的错误信封同样带 id = 0,
                // 与推送一样按 message_id 交给 OnNotify(如 RegisterMovementReply)。
                gate.Send(new ClientRequest
                {
                    Id = 0,
                    MessageId = messageId,
                    Body = request.ToByteString(),
                });
                return true;
            }
            catch (Exception ex)
            {
                Log($"[gate] send skipped: {ex.Message}");
                if (ReferenceEquals(_gate, gate))
                    HandleTransportDisconnected();
                return false;
            }
        }

        private void DispatchInbound(IMessage msg)
        {
            // Token verify response is its own top-level type, not a MessageContent.
            if (msg is ClientTokenVerifyResponse tvr)
            {
                if (tvr.Success) TokenVerified = true;
                else
                {
                    // 锁存给验票等待当帧收口用;原因只进日志(见 _tokenRejectedByGate)。
                    _tokenRejectedByGate = true;
                    Log($"[gate] token rejected: {tvr.Error}");
                }
                return;
            }
            if (msg is GateTcpClient.DisconnectedSentinel) return;
            if (msg is not MessageContent mc) return;

            // 回包:只按请求号认领(IRpcChannel 契约)。
            if (mc.Id != 0)
            {
                if (!_calls.TryComplete(mc))
                {
                    // 迟到回包:这次调用已以超时 / 断线完成过,不能再当推送派发(否则会被同号的推送处理器当成新数据)。
                    Log($"[rpc] late reply dropped id={mc.Id} message_id={mc.MessageId} late_total={_calls.LateReplies}");
                }
                return;
            }
            // 推送,以及单向消息的错误信封(id = 0):按 message_id 派发。
            if (_notifyHandlers.TryGetValue(mc.MessageId, out var nh)) nh(mc);
            else if ((mc.ErrorMessage?.Id ?? 0) != 0)
                // 单向请求(应答为 Empty,如移动号)被 gate 拒绝的信封,body 为空、没有处理器:只记日志,不当数据用。
                Log($"[rpc] one-way request rejected message_id={mc.MessageId} tip={mc.ErrorMessage.Id}");
            else Log($"[unhandled] message_id={mc.MessageId} bytes={mc.SerializedMessage.Length}");
        }

        private void WireSceneNotifyHandlers()
        {
            // 坏包只记日志丢弃:这条解析跑在收包分发里,异常抛出去会中断同一批里后面的消息。
            // TeamClient 自己注册的 203 / 215 已有同样的兜底,这里是组队推送里唯一走 GameClient 内部解析的一条。
            OnNotify(MessageIds.NotifyTeamSnapshot, mc =>
            {
                Teampb.TeamSnapshotS2C snapshot;
                try
                {
                    snapshot = Teampb.TeamSnapshotS2C.Parser.ParseFrom(mc.SerializedMessage);
                }
                catch (InvalidProtocolBufferException ex)
                {
                    LogError($"[team] drop malformed team snapshot: {ex.Message}");
                    return;
                }
                OnTeamSnapshot?.Invoke(snapshot);
            });
            RegisterMovementReply(MessageIds.MoveStart, "MoveStart");
            RegisterMovementReply(MessageIds.MoveSync, "MoveSync");
            RegisterMovementReply(MessageIds.MoveStop, "MoveStop");
            WireTeamFollowHandlers();
            RegisterRoleRenameHandlers();
            RegisterAppearanceHandlers();
            WireSelfActorStateHandlers();

            OnNotify(MessageIds.NotifyEnterScene, mc =>
            {
                var ev = EnterSceneS2C.Parser.ParseFrom(mc.SerializedMessage);
                CurrentSceneId = ev.SceneInfo?.SceneId ?? 0;
                CurrentSceneConfigId = ev.SceneInfo?.SceneConfigId ?? 0;
                _enteredScene = true;
                NoteSceneEnteredForRedirect();
                Log($"[scene] entered scene_id={CurrentSceneId}, config={CurrentSceneConfigId}");
                World.Clear();
                // 组队跟随:驱动随旧场景作废,仍在跟随的服务器入场后再推;入场计数让跟随声明在新场景再说一次。
                ResetTeamFollowState();
                ResetSelfActorStateFlags();
                SceneEntryEpoch++;
                _sceneAppearances.Clear();
                TrialJournal?.HandleSceneEntered();
                TacticalPuzzle?.HandleSceneEntered();
                Season?.HandleSceneEntered();
                SpiritShop?.HandleSceneEntered();
                TravelPass?.HandleSceneEntered();
                Jianghu?.HandleSceneEntered();
                OnSceneEntered?.Invoke(ev.SceneInfo);
            });

            // Cross-zone / gate migration: the server hands us a fresh gate
            // endpoint + token; connect to the new gate, then drop the old link
            // and re-run the whole connect pipeline there. 详见 RedirectFlow 上方的注释。
            //
            // 这里是 msg 124 在本工程里**唯一**的处理器。推送注册以 OnNotify /
            // <Service>Rpc.On<Method>(Net/Generated/Rpc 下生成的类型化注册)为准;
            // 旧的每消息生成 Handler 及其注册表已删除,不再有第二处注册入口。
            // ⚠️ OnNotify 是覆盖语义:别处再注册 124(包括 SceneClientPlayerCommonRpc.OnRedirectToGate)
            // 会**静默盖掉**下面这个处理器,重定向就又变回"服务端推了、客户端什么都不做"。
            // 要改用类型化注册,就在这里原地替换,不要另起一处。
            OnNotify(MessageIds.RedirectToGate, mc =>
            {
                var ev = RedirectToGateNotify.Parser.ParseFrom(mc.SerializedMessage);
                // _redirecting 为真时再来的 124 不是重复推送,照样交给 RedirectFlow(它按链式重定向处理并受跳数上限约束)。
                // 旧连接的重复推送到不了这里:RedirectFlow 在第一个 yield 之前就摘掉了旧连接的派发,GateTcpClient.Poll
                // 逐帧读事件,同一批里排在后面的帧也不会再派发。以前这里一律忽略,第二条腿上被 login 改派
                // (gate 排空迁移撞上跨 zone 传送)或新 gate 也开始排空时,玩家只能干等满入场超时后掉回登录界面。
                if (CoroutineRunner == null)
                {
                    // 没有协程宿主 = 没人能跑这套流程。老 gate 的登录会话早已被 EnterGame 清掉,
                    // 静默丢弃就是把玩家永久钉死在一条哑连接上(重试只会撞 kLoginSessionNotFound)。
                    // 宁可炸出来并断线,让外层重连兜底。
                    LogError($"[gate] redirect dropped: no coroutine runner (target={ev.TargetIp}:{ev.TargetPort})");
                    DisconnectInternal(notify: true, forceNotification: true);
                    return;
                }
                // 传送等的就是这条推送:在途状态到此结束,后半程由 _redirecting 接力
                // (RedirectFlow 在第一个 yield 之前就会置位,两个标志之间没有空窗)。
                _travelPending = false;
                CoroutineRunner(RedirectFlow(ev));
            });

            // 战斗落点分配(§18 D26):开局 / 观战接入时 battle 节点经大厅推来
            // host:port + 票据,直连链路据此建第二条连接。同 message_id 只能有一个处理器,
            // 这里是唯一注册点,Battle / Spectate 都不要再抢注。
            OnNotify(MessageIds.NotifyBattleAssigned, mc =>
                BattleLink.HandleAssigned(BattleAssignedS2C.Parser.ParseFrom(mc.SerializedMessage)));

            OnNotify(MessageIds.NotifyActorCreate, mc =>
            {
                var ev = ActorCreateS2C.Parser.ParseFrom(mc.SerializedMessage);
                SpawnActorView(ev);
            });

            OnNotify(MessageIds.NotifyActorListCreate, mc =>
            {
                var ev = ActorListCreateS2C.Parser.ParseFrom(mc.SerializedMessage);
                foreach (var a in ev.ActorList) SpawnActorView(a);
                Log($"[scene] +{ev.ActorList.Count} actors");
            });

            OnNotify(MessageIds.NotifyActorDestroy, mc =>
            {
                var ev = ActorDestroyS2C.Parser.ParseFrom(mc.SerializedMessage);
                World.DespawnActor(ev.Entity);
            });

            OnNotify(MessageIds.NotifyActorListDestroy, mc =>
            {
                var ev = ActorListDestroyS2C.Parser.ParseFrom(mc.SerializedMessage);
                foreach (var e in ev.Entity) World.DespawnActor(e);
            });

            OnNotify(MessageIds.NotifySkillUsed, mc =>
            {
                var ev = SkillUsedS2C.Parser.ParseFrom(mc.SerializedMessage);
                Log($"[skill] caster_entity={ev.Entity} skill={ev.SkillTableId} targets={ev.TargetEntity.Count}");
                if (World.HasLocalPlayer && ev.Entity == World.LocalEntity)
                    Presentation?.BeginCastPresentation(ev.SkillTableId);
                if (World.TryGetActor(ev.Entity, out var caster))
                {
                    SkillFx.PlayCast(caster.Go, ev.SkillTableId);
                    foreach (var tid in ev.TargetEntity)
                    {
                        if (World.TryGetActor(tid, out var tv))
                        {
                            SkillFx.PlayBeam(caster.Go.transform.position + UnityEngine.Vector3.up,
                                             tv.Go.transform.position + UnityEngine.Vector3.up,
                                             new Color(1f, 0.9f, 0.3f));
                            SkillFx.PlayHitWithFeel(tv.Go, caster.Go.transform.position, new Color(1f, 0.2f, 0.2f), isCrit: false, skillId: ev.SkillTableId);
                        }
                    }
                }
            });

            OnNotify(MessageIds.NotifySkillInterrupted, mc =>
            {
                var ev = SkillInterruptedS2C.Parser.ParseFrom(mc.SerializedMessage);
                Log($"[skill] interrupted entity={ev.Entity} skill={ev.SkillTableId} reason={ev.ReasonCode}");
                if (World.HasLocalPlayer && ev.Entity == World.LocalEntity)
                    Presentation?.InterruptCastPresentation();
            });

            OnNotify(MessageIds.NotifyActorMove, mc =>
            {
                var ev = ActorMoveS2C.Parser.ParseFrom(mc.SerializedMessage);
                ApplyServerMove(ev);
            });

            OnNotify(MessageIds.NotifyActorMoveList, mc =>
            {
                var ev = ActorMoveListS2C.Parser.ParseFrom(mc.SerializedMessage);
                foreach (var m in ev.Moves) ApplyServerMove(m);
            });

            OnNotify(MessageIds.NotifyTeleport, mc =>
            {
                var ev = TeleportS2C.Parser.ParseFrom(mc.SerializedMessage);
                var pos = WorldCoordinateConverter.FromServerVector(ev.Transform?.Location);
                var euler = WorldCoordinateConverter.FromServerRotation(ev.Transform?.Rotation);
                World.Teleport(ev.Entity, pos, euler);
                Log($"[move] teleport entity={ev.Entity} reason={ev.Reason} input_seq<={ev.InputSeq}");
            });

            OnNotify(MessageIds.NotifyMoveAck, mc =>
            {
                var ev = MoveAckS2C.Parser.ParseFrom(mc.SerializedMessage);
                MoveAckCount++;
                var pos = WorldCoordinateConverter.FromServerLocation(ev.ServerLocation);
                // 诊断只观察真实137裁决；即使无需回拉本地角色，也保留其序号和权威位置。
                OnMoveAcknowledged?.Invoke(ev.InputSeq, pos);
                // For now we just trust the server; a full client-prediction
                // pipeline would rewind/replay any pending input > ev.InputSeq.
                // 组队跟随由服务器驱动时位置跟着发给自己的 ActorMoveS2C 走;此时到的只会是驱动开始前那次上报的迟到裁决,不能拿它把人拽回去。
                if (!World.HasLocalPlayer || TeamFollowDriven) return;
                var local = GetActorPos(World.LocalEntity);
                var dist = UnityEngine.Vector3.Distance(pos, local);
                // Every ack is a server-side correction (the server only sends
                // one when its verdict differs from the report), so log the
                // coordinates: diagnosing "pulled back to where?" needs them.
                Log($"[move] ack input_seq={ev.InputSeq} server={FormatServer(ev.ServerLocation)} " +
                    $"unity={FormatUnity(pos)} local={FormatUnity(local)} dist={FormatF2(dist)} moving={_isMoving}");
                // While moving, small disagreements stay inside the prediction
                // dead-band (the next report re-converges). While stationary
                // there is nothing to predict, so any server verdict is final:
                // a MoveStop that the server clamped at a wall must land the
                // actor on the server's point, not leave it 0.3-1.5 m inside.
                var settle = !_isMoving && dist > 0.05f;
                if (dist > 1.5f || settle)
                {
                    World.Teleport(World.LocalEntity, pos, GetActorEuler(World.LocalEntity));
                    MoveReconcileCount++;
                    Log($"[move] reconcile {(dist > 1.5f ? "snap" : "settle")} input_seq={ev.InputSeq} to={FormatUnity(pos)} " +
                        $"after={FormatUnity(GetActorPos(World.LocalEntity))}");
                    OnMoveReconcile?.Invoke(ev.InputSeq, pos);
                }
            });

            OnNotify(MessageIds.TipToClient, mc =>
            {
                var tip = TipInfoMessage.Parser.ParseFrom(mc.SerializedMessage);
                Log($"[tip] id={tip.Id}");
                // 传送在途时收到**传送失败码**才算"这次传送没成"(服务端此时已解冻,玩家留在原地);
                // 别的 tip 放过去,由调用方的预算超时兜底。判据见 IsTravelFailureTip。
                if (IsTravelFailureTip(tip.Id)) EndZoneTravel(DescribeTravelTip(tip.Id));
                // 等进场期间收到进场失败码:只记下来,由 EnterGameAndWaitScene 的等待循环在自己的
                // 协程里收口(这里是 _gate.Poll() 的调用栈,不在这里拆连接)。不在等进场时
                // (游戏内换图失败也是这个码)不记。广播照旧,不吞。
                if (_awaitingSceneEntry && IsEnterFailureTip(tip.Id)) _enterFailedTipId = tip.Id;
                OnServerTip?.Invoke(tip);
            });

            OnNotify(MessageIds.KickPlayer, mc =>
            {
                // 踢线必须断:原因解不出来也照断,只是退回通用断线文案(fail-closed)。
                uint reasonId = 0;
                try
                {
                    reasonId = GameKickPlayerRequest.Parser.ParseFrom(mc.SerializedMessage).Reason?.Id ?? 0;
                }
                catch (InvalidProtocolBufferException e)
                {
                    LogError($"[gate] kick reason unparsable: {e.Message}");
                }
                var text = DescribeKickReason(reasonId);
                Log($"[gate] kicked by server reason={reasonId}");
                if (reasonId == (uint)login_error.KLoginPassportCredentialChanged ||
                    reasonId == (uint)login_error.KLoginAccountDeletionPending ||
                    reasonId == (uint)login_error.KLoginAccountDeletionInProgress)
                    InvalidateSession();
                if (text == null)
                {
                    Disconnect();
                    return;
                }
                // 跨区传送受理后没成、源 scene 又回不到原地(服务端 D-B:先推失败 tip,紧跟本条踢线)。
                // 文案随断线通知带出去,否则前一条 tip 的文案会被选服界面的"连接已断开"盖掉(见 DisconnectReason)。
                Status(text);
                CancelReconnect();
                DisconnectInternal(notify: true, forceNotification: true, reason: text);
            });
        }

        private void RegisterMovementReply(uint messageId, string name)
        {
            OnNotify(messageId, mc =>
            {
                var tipId = mc.ErrorMessage?.Id ?? 0;
                if (tipId != 0)
                    Log($"[movement] {name} rejected: tip={tipId}");
            });
        }

        private void SpawnActorView(ActorCreateS2C ev)
        {
            if (ev.ActorType == ActorType.Player && ev.Guid != 0 &&
                (!string.IsNullOrEmpty(ev.AppearanceId) || ev.ClassId != 0))
                _sceneAppearances[ev.Guid] = QdaoCharacterCatalog.ResolveRole(ev.ClassId, ev.Gender, ev.AppearanceId);
            var loc = ev.Transform?.Location;
            var rot = ev.Transform?.Rotation;
            // UE-style world (X forward, Y right, Z up) -> Unity (X right, Y up, Z forward).
            // Pick a stable mapping: UE.X -> Unity.Z, UE.Y -> Unity.X, UE.Z -> Unity.Y.
            var pos = WorldCoordinateConverter.FromServerVector(loc);
            var euler = WorldCoordinateConverter.FromServerRotation(rot);

            var kind = ev.ActorType switch
            {
                ActorType.Player => ActorKind.Player,
                ActorType.Npc => ActorKind.Npc,
                _ => ActorKind.Unknown,
            };
            World.SpawnActor(ev.Entity, kind, ev.ConfigId, pos, euler, ev.Guid);

            // Local player binding: server uses `guid == player_id` for the
            // owning client's actor.
            if (kind == ActorKind.Player && ev.Guid == PlayerId && PlayerId != 0)
            {
                // The authoritative enter position: the server validates it
                // against the scene navmesh and respawns illegal saves before
                // sending this, so it should already be walkable client-side.
                Log($"[actor] self entity={ev.Entity} server={FormatServer(loc)} unity={FormatUnity(pos)}");
                World.SetLocalPlayer(ev.Entity);
            }
        }

        // ── Movement diagnostics ─────────────────────────────────
        // Counters/events for automated acceptance (DevAutoPilot -moveTest):
        // an ack means the server disagreed with a report; a reconcile means
        // the disagreement was large enough (>1.5m) to snap the local actor.

        public int MoveAckCount { get; private set; }
        public int MoveReconcileCount { get; private set; }
        public uint LastMoveInputSequence => _moveInputSeq;
        public event Action<uint, UnityEngine.Vector3> OnMoveAcknowledged;
        public event Action<uint, UnityEngine.Vector3> OnMoveReconcile;

        // Machine-parsed by tools/run_move_test.ps1: always '.' decimals, whatever the OS locale.
        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        private static string FormatF2(double d) => d.ToString("F2", Inv);

        private static string FormatUnity(UnityEngine.Vector3 v)
            => string.Format(Inv, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);

        private static string FormatServer(global::Location l)
            => l == null ? "(null)" : string.Format(Inv, "({0:F2},{1:F2},{2:F2})", l.X, l.Y, l.Z);

        private static string FormatServer(global::Vector3 v)
            => v == null ? "(null)" : string.Format(Inv, "({0:F2},{1:F2},{2:F2})", v.X, v.Y, v.Z);

        private void ApplyServerMove(ActorMoveS2C ev)
        {
            var pos = WorldCoordinateConverter.FromServerVector(ev.Transform?.Location);
            var euler = WorldCoordinateConverter.FromServerRotation(ev.Transform?.Rotation);
            var velocity = WorldCoordinateConverter.FromServerVelocity(ev.Velocity);
            World.ApplyMove(ev.Entity, pos, euler, velocity);
        }

        private UnityEngine.Vector3 GetActorPos(ulong entity)
        {
            if (!World.TryGetActor(entity, out var v) || v.Go == null)
                return UnityEngine.Vector3.zero;

            var movement = v.Go.GetComponent<MmorpgClient.World.Tianyong.TianyongPlayerController>();
            if (movement == null) return v.Go.transform.localPosition;
            return World.Root != null
                ? World.Root.InverseTransformPoint(movement.FeetPosition)
                : movement.FeetPosition;
        }

        private UnityEngine.Vector3 GetActorEuler(ulong entity)
            => World.TryGetActor(entity, out var v) && v.Go != null
                ? v.Go.transform.localEulerAngles : UnityEngine.Vector3.zero;

        private void MaybeRefreshToken()
        {
            if (!IsGateReady || !AccessTokenExpiresSoon() || MonotonicSeconds < _nextTokenRefreshAt) return;
            _nextTokenRefreshAt = double.PositiveInfinity; // 这一次有结论之前不再发;CallMethod 保证回调(回包 / 超时 / 断线)
            Log("refreshing access_token");
            // 请求自带回调:轮换后的令牌对从这次调用的回包里取。没换成就按 TokenRefreshRetrySeconds 再发,断线的话重连上就补发。
            CallMethod(MessageIds.RefreshToken, new RefreshTokenRequest { RefreshToken = RefreshToken },
                RefreshTokenResponse.Parser, (status, r) =>
                {
                    if (status.IsOk && !string.IsNullOrEmpty(r.AccessToken))
                    {
                        AdoptRotatedTokens(r.AccessToken, r.RefreshToken, r.AccessTokenExpire);
                        Log("access_token refreshed");
                        return;
                    }
                    double retryIn = TokenRefreshRetrySeconds(++_tokenRefreshFailures);
                    _nextTokenRefreshAt = MonotonicSeconds + retryIn;
                    Log($"access_token refresh failed ({(status.IsOk ? "tip=" + (r.ErrorMessage?.Id ?? 0) : status.ToString())}); retrying in {retryIn}s");
                }, TokenRefreshCallTimeoutSec);
        }

        private void Log(string s) => OnLog?.Invoke(s);
        /// <summary>流程进度,只给界面。这段文字随界面语言变,不写进日志;要留痕就另写一行英文 Log。</summary>
        private void Status(string playerText) => OnFlowStatus?.Invoke(playerText);

        /// <summary>
        /// 会让会话报废的错误走这里,要炸得看得见:Debug.LogError 在编辑器 Console 里是红的,
        /// 也会带堆栈进播放器日志 —— 跨区验证脚本(tools/run_crosszone_pair.ps1)与
        /// tools/build_crosszone_player.ps1 都是直接 grep 播放器日志的。同时照常走 OnLog,
        /// 挂在上面的文件日志(MmorpgLogger)与 UI 一条都不少。
        /// </summary>
        private void LogError(string s)
        {
            OnLog?.Invoke(s);
            Debug.LogError("[GameClient] " + s);
        }

        private void HandleTransportDisconnected()
        {
            // 发送失败可能先于主循环 Poll：先认领已经入队的踢线/重定向，不能把顶号当网络闪断。
            var failedGate = _gate;
            failedGate?.Poll();
            if (!ReferenceEquals(_gate, failedGate)) return;
            if (TryStartReconnect()) return;
            // 在重连的握手/入场中再断线，由该管线统一失败，不起第二条重连。
            DisconnectInternal(notify: !_reconnecting, forceNotification: false);
        }

        private void ResetConnectionState()
            => DisconnectInternal(notify: false, forceNotification: false);

        public void Disconnect()
        {
            bool wasReconnecting = _reconnecting;
            CancelReconnect();
            ++_pipelineGen; // 显式登出也作废尚在等 HTTP / TCP 的恢复管线。
            DisconnectInternal(notify: true, forceNotification: wasReconnecting);
        }

        /// <summary>统一释放连接与全部子领域客户端的事件订阅，避免静态单例/回调在销毁后残留。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CoroutineRunner = null;
            if (Presentation != null)
            {
                Presentation.OnCastPresentationEnded -= HandleCastPresentationEnded;
                Presentation.Dispose();
            }
            Disconnect();
            SkillCraft?.Dispose();
            Skills?.Dispose();
            Battle?.Dispose();
            BattleResults?.Dispose();
            BattleReports?.Dispose();
            Ranked?.Dispose();
            Tournament?.Dispose();
            TrialJournal?.Dispose();
            TacticalPuzzle?.Dispose();
            Season?.Dispose();
            SpiritShop?.Dispose();
            TravelPass?.Dispose();
            Jianghu?.Dispose();
            FestivalBeast?.Dispose();
            Spectate?.Dispose();
            SpectateChat?.Dispose();
            Attributes?.Dispose();
            Pets?.Dispose();
            Features?.Dispose();
            LandingSync?.Dispose();
            _notifyHandlers.Clear();
        }

        /// <param name="reason">给人看的断线原因;只有失败流程主动断线时才传,见 <see cref="DisconnectReason"/>。</param>
        private void DisconnectInternal(bool notify, bool forceNotification, string reason = null)
        {
            if (_disconnectInProgress) return;

            var hadSessionState = _gate != null || TokenVerified || InGame ||
                                  CurrentSceneId != 0 || CurrentSceneConfigId != 0 ||
                                  World.Actors.Count != 0;
            var shouldNotify = notify && !_disconnectNotificationSent &&
                               (forceNotification || hadSessionState);

            _disconnectInProgress = true;
            if (shouldNotify) _disconnectNotificationSent = true;
            try
            {
                // Make outward-facing state unavailable before disabling the
                // local movement component. Its OnDisable may attempt a final
                // MoveStop, which must now become a harmless no-op.
                var gate = _gate;
                _gate = null;
                _retiredGate = null;
                InGame = false;
                TokenVerified = false;
                CurrentSceneId = 0;
                CurrentSceneConfigId = 0;
                PlayerId = 0;
                OwnerRevision = 0;
                // 静默重连/跨区重定向也要清掉上一会话的属性、宠物列表/商店与观战相位，并作废旧在途读取。
                Attributes?.Reset();
                Pets?.Reset();
                Spectate?.Reset();
                _enterRequestPlayerId = 0; // RedirectFlow 在 ResetConnectionState 之前已捕获
                CurrentZoneId = 0;      // 所在区 = 当前连着的 gate 所属的区;连接没了就没有"所在区"
                _knownRoles.Clear();
                _roleRoster.Clear();
                _sceneAppearances.Clear();
                _enteredScene = false;
                _awaitingSceneEntry = false;
                // _enterFailedTipId 刻意不清:唯一读者 EnterGameAndWaitScene 在开头复位;断线不能抹掉同一次 Poll 里
                // 先派发的进场失败 tip,否则等入场循环只能判成"连接已断开"。见字段注释。
                _travelPending = false; // 连接没了,等不到 msg 124 / tip 了;不清的话重连后第一次传送会被"正在传送中"挡住
                _isMoving = false;
                _moveInputSeq = 0;
                _lastPresentationTickTime = -1f;
                ResetRoleRenameState();
                gate?.Dispose();
                // 大厅会话没了,战斗直连的票据与路由也随之作废(§18.2:两连接互不拆台,但
                // 直连的身份来自大厅会话;重连后 scene 推 NotifyBattleReconnect 再补签重建)
                if (hadSessionState) BattleLink?.Close("lobby_disconnected");
                World.Clear();
                ResetTeamFollowState();
                ResetSelfActorStateFlags();
            }
            catch
            {
                // 拆连接中途抛异常(World.Clear、直连 Close 等):断线通知发不出去了,但 _gate 可能已置空、回包再也认领不到,
                // 在途调用仍要立刻以 "disconnected" 收场,不能拖到 15s 后变成 "rpc timeout"(业务把后者当成另一种失败)。
                _calls.FailAll(RpcStatus.Disconnected("disconnected"));
                throw;
            }
            finally
            {
                _disconnectInProgress = false;
            }

            try
            {
                if (shouldNotify)
                {
                    // 每次通知前重写(普通断线写成 null),订阅者读到的不会是上一次失败留下的旧文案。
                    DisconnectReason = reason;
                    OnDisconnected?.Invoke();
                }
            }
            finally
            {
                // 在途调用最后才失败:连接状态已全部复位、断线通知已发出(与改造前协程下一帧才报 "disconnected" 的先后一致),
                // 回调里再发请求会以 NotSent 失败,不会落到半拆的连接上。放在 finally:某个断线订阅者抛异常也照样执行。
                _calls.FailAll(RpcStatus.Disconnected("disconnected"));
                RpcGuard.Reset();
            }
        }
    }
}
