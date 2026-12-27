using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Google.Protobuf;
using Guildpb;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Guild
{
    /// <summary>与 go/guild constants.Rank 同表:0 成员 / 1 长老 / 3 帮主;2 与其它值为 RankNone。服务端仍以 MySQL 复核。</summary>
    public static class GuildRoles
    {
        public const uint Member = 0, Officer = 1, Leader = 3;
        public const int RankNone = 0, RankMember = 1, RankOfficer = 2, RankLeader = 3;
        public static int Rank(uint role) => role switch { Member => RankMember, Officer => RankOfficer, Leader => RankLeader, _ => RankNone };
        public static bool CanKick(uint actor, uint target) => Rank(actor) >= RankOfficer && Rank(target) != RankNone && Rank(actor) > Rank(target);
    }

    /// <summary>
    /// 资产通道原因码(服务端 data/tip/Tip.xlsx 的 //asset_error 段,base=27000,码名见各常量)。
    /// 客户端不生成 asset_error 枚举(gen_proto 只收玩家可见的几个域,90 清单 G-02),这里按码名逐个镜像;
    /// 表里改号要同步这里。PENDING 视图里的是"最近一次暂时原因",REJECTED 里的是拒绝原因。
    /// </summary>
    public static class GuildAssetReasons
    {
        public const uint CurrencyInsufficient = 27000; // kAssetCurrencyInsufficient
        public const uint BagFull = 27001;              // kAssetBagFull
        public const uint InBattle = 27002;             // kAssetInBattle
        public const uint Frozen = 27003;               // kAssetFrozen(角色迁移 / 存盘属主切换中)
        public const uint InvalidBundle = 27004;        // kAssetInvalidBundle
        public const uint Blocked = 27005;              // kAssetBlocked
        public const uint PlayerNotHere = 27006;        // kAssetPlayerNotHere
        public const uint PartialApplied = 27007;       // kAssetPartialApplied(90 清单 X-15)
        public const uint AuthFailed = 27008;           // kAssetAuthFailed
    }

    /// <summary>
    /// 落地恢复用的读取种类(服务端 docs/design/landing-recovery-sync-digest.md §4.3):一种对应一个只读请求。
    /// 本类与 GuildClient 都不认识 SyncDomain,种类与同步域的对应只写在 LandingSyncBindings.BindGuild 里。
    /// 写成位标志是为了让排队入口一次排多种;每个请求发出时只带其中一种。
    /// </summary>
    [Flags]
    public enum GuildSyncRead
    {
        None = 0,
        /// <summary>GetPlayerGuild(帮会快照,含不在帮)。</summary>
        Guild = 1,
        /// <summary>ListMyGuildApplications(本人提交的待审申请,只在不在帮时有意义)。</summary>
        MyApplications = 2,
        /// <summary>GetGuildDonateOptions(捐献页)。</summary>
        Donations = 4,
        /// <summary>GetGuildShop(商店页)。</summary>
        Shop = 8,
        /// <summary>GetGuildActivities(活动页)。</summary>
        Activities = 16,
    }

    /// <summary>帮会权威快照。每次请求绑定角色与会话代次，旧回包不能污染重连或换角。</summary>
    public sealed class GuildClient : IDisposable
    {
        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private object _observedConnection;
        private int _generation;
        private bool _disposed;
        // 推送带来的提示(被请离 / 解散)。推送到达时界面正忙于别的文案，Request 的
        // “正在读取帮会…”与 NotInGuild 的默认文案都会盖掉它，所以先存起来，等 Refresh
        // 回包落到最终 Status 上，且只用一次。B6 的写操作提示另起 _writeNotice(90 清单 X-06)。
        private string _pendingNotice;
        // 活动写操作的结果文案里,需要补拉一次 GetPlayerGuild 的那些:点灯 / 领团圆礼成功(帮贡 / 资金变了),
        // 以及历练名单被拒且原因是"有人已离线 / 已不在帮"(成员快照过时了)。那一发会先后把 Status
        // 写成"正在读取帮会…"与"帮会信息已更新";文案先存这里,由下一个 GetPlayerGuild 回包落回 Status,只用一次。
        // 与 _pendingNotice 语义不同(那是推送带来的被请离 / 解散),不能共用一个字段(90 清单 X-06)。
        private string _writeNotice;
        // 单调时钟(毫秒):只用来量"拿到活动视图之后过了多久",与本机墙钟的快慢、时区、被改都无关。
        private readonly Func<long> _monotonicMs;
        private readonly DurableRequestFileStore _economyRecovery;
        private readonly Func<long> _economyUtcMs;
        // 服务端去重至少保留七天；留出一天余量，超窗不重发，只能核账后确认作废本机记录。
        public const long EconomyReplayWindowMs = 6L * 24 * 60 * 60 * 1000;
        // 作废确认的最短间隔(负责人 2026-11-10 定,05-economy.md §5.44.2 末段):损坏或超窗警告写出满这么久之后的点击才算确认。
        // 第一次点击只写警告、不进 Busy,按钮一直可点;不设间隔的话连点两下,第二下会在玩家读到警告之前就作废记录。
        public const long EconomyRetireConfirmDelayMs = 1000;
        // 「恢复原请求」在帮时的结论:作废损坏记录,以及预读之后的每个结局(回放结果、拒绝原因、待重试提示、超窗警告)。
        // 这些时候经济 / 活动快照可能刚被清空(作废、重连后首次读到帮会、换帮),窗口停在那一页会当场自动补拉。
        // 紧随其后的第一次无文案读取(捐献页、商店页、活动页)发出时状态栏仍停在这句上、在途期间也没有推送改写状态栏,
        // 回包后就沿用它一次(TakeRecoveryNotice / KeptRecoveryNotice)。带文案的本页重拉不取它,留给之后对另一页的补拉。
        // 不在帮时只会接着拉本人申请列表,那一发本来就把读取前的文案放回去(见 LoadMyApplications),不用登记。
        private string _economyRecoveryNotice;
        public bool HasPendingEconomyWrite => PlayerId != 0 && _economyRecovery != null
            && !string.IsNullOrEmpty(_economyRecovery.Load(PlayerId));
        public Action<Action,Action<string>> PrepareMatchNetwork { get; set; }
        public ulong PlayerId => _net.PlayerId;
        public GuildInfo Info { get; private set; }
        public GetGuildRankResponse Rank { get; private set; }
        /// <summary>帮会最早可再次改名的时刻 Unix 秒(改名成功或冷却拒收时由服务端填回;0 = 未记录)。</summary>
        public ulong NextRenameTimeUnixSec { get; private set; }
        public bool HasLoaded { get; private set; }
        public bool Busy { get; private set; }
        public bool RequiresReconnect { get; private set; }
        public static string RecoveryMessage => UiText.Get(UiTextIds.GAME_GUILD_0001);
        /// <summary>请求确定没有执行(见 DefinitelyNotExecuted):只提示重试,不锁面板。</summary>
        public static string NotExecutedMessage => UiText.Get(UiTextIds.GAME_GUILD_0002);
        private static string LoadingMessage => UiText.Get(UiTextIds.GAME_GUILD_0003);
        // 与服务端 go/guild/internal/constants 同值；服务端仍会自行校验。
        public const int MaxNameLength = 24;
        // 公告按 UTF-8 字节限长：Gate 单包上限 1KB，按字数给到 500 个汉字的包会在 Gate 被丢弃。
        public const int MaxAnnouncementBytes = 600;
        public const int MaxAnnouncementChars = 200;
        public string Status { get; private set; } = UiText.Get(UiTextIds.GAME_GUILD_0004);

        /// <summary>本人提交的待审入帮申请;null = 未加载(区别于“加载过但没有申请”的空列表)。</summary>
        public IReadOnlyList<GuildApplicationView> MyApplications { get; private set; }
        /// <summary>本帮待审申请人(仅长老 / 帮主可拉);null = 未加载。</summary>
        public IReadOnlyList<GuildApplicantView> Applicants { get; private set; }
        /// <summary>推送要求重拉 GetPlayerGuild;由界面每帧调用的 DrainQueued 消费。</summary>
        public bool RefreshQueued { get; private set; }
        /// <summary>推送要求重拉申请列表(或在列表不可见时重拉帮会以刷新角标)。</summary>
        public bool ApplicantsQueued { get; private set; }
        /// <summary>推送 / 退帮要求重拉本人申请列表。</summary>
        public bool MyApplicationsQueued { get; private set; }

        // ── 经济(B5,服务端 docs/design/guild-phase2/05-economy.md §5.34)──────────
        /// <summary>捐献页快照:选项与本人本周用量、结算中与 10 分钟内的最近结果;null = 未加载。换帮即作废。</summary>
        public GetGuildDonateOptionsResponse Donations { get; private set; }
        /// <summary>商店页快照:商品、可用帮贡、待发放与最近结果;null = 未加载。换帮即作废。</summary>
        public GetGuildShopResponse Shop { get; private set; }
        /// <summary>推送说捐献结算完了,且捐献页拉过:由 DrainQueued 重拉。</summary>
        public bool DonationsQueued { get; private set; }
        /// <summary>推送说兑换发放完了,且商店页拉过:由 DrainQueued 重拉。</summary>
        public bool ShopQueued { get; private set; }
        /// <summary>
        /// 捐献 / 兑换 / 活动与帮战发奖 / 追杀令托管 / 帮徽买断可能改了背包或货币。scene 没有余额推送,界面层据此重拉背包。
        /// 已离帮后才结算的那一笔也会触发(推送按"关于我"判,不要求仍在该帮)。
        /// </summary>
        public event Action AssetsChanged;
        /// <summary>收到 GUILD_CHANGE_KIND_WAR_UPDATED 时通知帮战模块按需刷新，不触发全量 GetPlayerGuild。</summary>
        public event Action WarUpdated;
        /// <summary>
        /// 本人发的追杀令,托管银两在后台循环里有了结局(推送 WAR_BOUNTY_ACTIVATED / WAR_BOUNTY_ESCROW_FAILED,只发给发布人):
        /// true = 已扣到账、追杀令生效;false = 没扣成、追杀令作废。帮战模块据此提示并重拉总览。
        /// </summary>
        public event Action<bool> WarBountyEscrowSettled;
        /// <summary>
        /// 本人的一笔帮战入账(战功宝箱 / 灵脉分红 / 战后奖励 / 追杀令赏金与本金退还)没有全部到账(推送 WAR_CREDIT_NOT_DELIVERED,
        /// 只发给收款人,只在他手上没有回包时发)。帮战模块据此提示。
        /// </summary>
        public event Action WarCreditNotDelivered;
        /// <summary>
        /// 升级按钮能否点:只看职位与是否满级。资金够不够交给服务端判 —— 别的长老刚花过钱时,
        /// 本地 Info.Funds 可能是旧值,按它收起按钮会让"其实够"的人点不了。
        /// </summary>
        public bool CanUpgrade => Info != null && GuildRoles.Rank(Role) >= GuildRoles.RankOfficer && Info.UpgradeCostFunds > 0;
        // 本人结算中的指令。重拉后不在待结算列表里的那几笔 = 刚结算完,拿最近结果给文案。
        private HashSet<ulong> _pendingDonationIds = new HashSet<ulong>(), _pendingShopIds = new HashSet<ulong>();
        // 快照还在、但已知过时:同一个帮会里等级变了(解锁状态)或本人帮贡变了(可用帮贡)。
        // 只作标记、不排队重拉 —— DrainQueued 那一发不带文案,会把升级 / 捐献的结果盖成"…已更新";
        // 由窗口在进页时据 DonationsNeedReload / ShopNeedsReload 自动拉一次。本页重拉成功即清,换帮随 ClearEconomy 清。
        private bool _donationsStale, _shopStale;

        /// <summary>
        /// 捐献页快照该不该重拉:没有快照、已知过时(帮会等级 / 本人帮贡变了),或已过服务端给的下一个周切点
        /// ("本周 x/y" 不再可信)。窗口进页时据此自动拉一次。nowMs 取本地时钟:偏差只让重拉早一点或晚一点,
        /// 次数仍由服务端在事务里复核。
        /// </summary>
        public bool DonationsNeedReload(ulong nowMs) =>
            Donations == null || _donationsStale || Passed(Donations.NextWeeklyResetMs, nowMs);
        /// <summary>商店页同上,另看每日切点(日限购)。</summary>
        public bool ShopNeedsReload(ulong nowMs) =>
            Shop == null || _shopStale || Passed(Shop.NextDailyResetMs, nowMs) || Passed(Shop.NextWeeklyResetMs, nowMs);
        // 0 = 回包里没有切点(样例 / 测试替身),不按时间判过期。
        private static bool Passed(ulong resetMs, ulong nowMs) => resetMs != 0 && nowMs >= resetMs;

        // ── 活动(B6a,服务端 docs/design/guild-phase2/06-activities.md §6.37)──────────
        /// <summary>
        /// 活动页快照:每种类型至多一条视图(配表行 + 帮会进度 + 本人状态);null = 未加载。换帮即作废。
        /// 客户端不加载活动配表,名称、阈值、奖励、能不能参与(blocked_tip_id)全部以它为准。
        /// </summary>
        public GetGuildActivitiesResponse Activities { get; private set; }
        /// <summary>需要重拉活动视图(推送 / 进页 / 刷新键);由 DrainQueued 在活动页可见且空闲的那一帧发出。</summary>
        public bool ActivitiesQueued { get; private set; }
        /// <summary>
        /// 收到定向的同道历练邀请推送,而界面还没为它打开过活动页。GuildUiRoot 每帧看它:不在战斗、没有别的界面挡着、
        /// 也没在打字时打开活动页并 ConsumeTrialInvite;条件不满足就先留着。只在 TrialInviteNoticeMs 内为真 ——
        /// 推迟得太久,邀请早已过期,服务端连房间记录都不留了,这时再弹出活动页,页面上什么都没有。
        /// </summary>
        public bool TrialInvitePending => _trialInvite && _monotonicMs() - _trialInviteAtMs <= TrialInviteNoticeMs;
        /// <summary>
        /// 邀请推送的自动开页时限(毫秒),取服务端两个默认值之和:邀请有效期 30 秒(GuildRule.trial_invite_ttl_seconds)
        /// + 房间记录多留的 60 秒(06 §6.23:过期后的这段时间里视图仍带着"已过期"的房间,开页还有东西可看)。
        /// 客户端不加载 GuildRule;服务端改了有效期时,这里只影响"推迟多久之后不再自动开页",邀请本身照常显示在活动页上。
        /// </summary>
        public const long TrialInviteNoticeMs = 90000;
        // 邀请推送到达的时刻(单调时钟)与它所属的帮会。记帮会是因为推送可能先于第一次读到帮会快照(帮会窗口还没开过):
        // 那次快照落定时活动状态按"换了帮会"清空,属于这个帮会的邀请不能跟着清掉。
        private bool _trialInvite;
        private long _trialInviteAtMs;
        private ulong _trialInviteGuildId;
        // 服务端给"全员同意 → 开战"留的窗口(06 §6.25 的 launchWindowMs,proto 注释"≤5s")。视图不下发这个截止时刻,
        // 只能按视图生成时刻 + 窗口估:过了还停在"正在开战",说明开战结果的推送丢了(或那次调用没走完),重拉一次。
        private const ulong TrialLaunchWindowMs = 5000;
        // 活动快照还在、但已知过时:同一个帮会里等级变了(min_guild_level 的判定结果随之变),或刚打完一场历练
        // (见 NoteBattleEnded)。进页时由窗口重拉。
        private bool _activitiesStale;
        // 最近一次活动写操作的结果文案(点灯 / 领奖的成功提示,或任何一个活动写操作的拒绝原因)。紧随其后的活动视图重拉
        // —— 推送排的,或跨日 / 档期 / 帮会等级变化让窗口自动排的 —— 发出时若状态栏还停在这条文案上,就沿用它一次,
        // 不让那一发的默认文案把刚出来的结果盖掉。只沿用一次:之后玩家再点刷新,看到的是普通的"已更新"。
        // 历练建房 / 应答的成功提示不记在这里(原因见 ActivityWrite)。
        private string _activityResult;
        // 服务端时钟的锚:最近一份活动视图的 server_time_ms,与收到它那一刻的单调时钟读数。
        // 倒计时与"过没过日切点"都按 锚 + 流逝时间 估算,不读本机墙钟(proto:server_time_ms 的注释)。
        private ulong _activityServerMs;
        private long _activityAnchorMs;

        /// <summary>估算的服务端当前时刻(Unix 毫秒);0 = 没有活动视图,或视图没带 server_time_ms(样例 / 测试替身)。</summary>
        public ulong ActivityServerNowMs =>
            _activityServerMs == 0 ? 0 : _activityServerMs + (ulong)Math.Max(0L, _monotonicMs() - _activityAnchorMs);
        /// <summary>各视图里最早的下一个游戏日切点(UTC+8 05:00);0 = 未加载或回包没给。</summary>
        public ulong ActivityNextResetMs
        {
            get
            {
                ulong reset = 0;
                if (Activities != null)
                    for (int i = 0; i < Activities.Activities.Count; i++)
                    {
                        ulong next = Activities.Activities[i].NextResetMs;
                        if (next != 0 && (reset == 0 || next < reset)) reset = next;
                    }
                return reset;
            }
        }
        /// <summary>
        /// 活动页快照该不该重拉:没有快照、已知过时(帮会等级变了、刚打完一场历练)、服务端时钟已过下一个游戏日切点
        /// ("今日 1 / 1" 与置灰的按钮不再可信),或已过某个活动的档期切点、历练邀请房间的截止时刻(见 PassedScheduleBoundary)。
        /// serverNowMs 传 ActivityServerNowMs;传 0 表示不按时间判。
        /// </summary>
        public bool ActivitiesNeedReload(ulong serverNowMs) =>
            Activities == null || _activitiesStale || Passed(ActivityNextResetMs, serverNowMs) || PassedScheduleBoundary(serverNowMs);

        /// <summary>
        /// 档期切点:未开始的活动到了开始时刻、进行中的到了结束时刻。状态、按钮与"本期"进度都要换,同类型的下一行
        /// 也可能顶上来;这两个时刻没有任何推送。状态是服务端按拉取那一刻判的,这里只拿它与视图自带的起止时刻比,
        /// 不在客户端重算状态。估算的服务端时刻只会落后于服务端的真实时刻、不会超前(锚是视图生成的时刻,
        /// 流逝时间却从收到回包才开始算,差的是回程的网络时延),所以这里为真时服务端必已过了切点,
        /// 重拉回来的状态已经变了,不会原样再判一次过时。
        ///
        /// 历练的邀请房间(B6b)同理:房间过期是服务端在读取时按截止时刻折算的,到点**没有推送**。等待确认的房间过了
        /// expire_at_ms、"正在开战"的房间过了开战窗口,都要重拉,否则"等待同道确认""响应邀请"会一直挂在页面上。
        /// 这里只决定"该重拉了",房间是否真的结束仍以重拉回来的 state 为准,客户端不自己把房间判成过期。
        /// </summary>
        private bool PassedScheduleBoundary(ulong serverNowMs)
        {
            if (Activities == null) return false;
            for (int i = 0; i < Activities.Activities.Count; i++)
            {
                GuildActivityView view = Activities.Activities[i];
                if (view.State == GuildActivityState.Upcoming && Passed(view.StartAtMs, serverNowMs)) return true;
                if (view.State == GuildActivityState.Open && Passed(view.EndAtMs, serverNowMs)) return true;
                GuildTrialLobbyView lobby = view.TrialLobby;
                if (lobby == null) continue;
                if (lobby.State == GuildTrialLobbyState.Pending && Passed(lobby.ExpireAtMs, serverNowMs)) return true;
                // 视图没带生成时刻(样例 / 测试替身)就没法估开战窗口,不按时间判。
                if (lobby.State == GuildTrialLobbyState.Launching && view.ServerTimeMs != 0
                    && Passed(view.ServerTimeMs + TrialLaunchWindowMs, serverNowMs)) return true;
            }
            return false;
        }

        public bool IsLeader => Info != null && Info.LeaderId == PlayerId;
        public uint Role => FindMember(PlayerId)?.Role ?? GuildRoles.Member;
        // 对齐服务端 UpdateAnnouncementAuthorized：长老(1)和帮主(3)，不放行未实现的副帮主(2)。
        public bool CanEditAnnouncement => Info != null && GuildRoles.Rank(Role) >= GuildRoles.RankOfficer;
        public bool IsOfficerOrLeader => Info != null && GuildRoles.Rank(Role) >= GuildRoles.RankOfficer;
        public bool CanAssignRoles => Info != null && GuildRoles.Rank(Role) == GuildRoles.RankLeader;
        /// <summary>能否请离该成员:本地先判一次只为收起按钮，服务端仍会按 MySQL 里的职位复核。</summary>
        public bool CanKick(GuildMember target) =>
            Info != null && target != null && target.PlayerId != PlayerId && GuildRoles.CanKick(Role, target.Role);
        /// <summary>本人是否已向该帮会提交过待审申请(MyApplications 未加载时恒为 false)。</summary>
        public bool HasApplied(ulong guildId)
        {
            if (MyApplications != null)
                foreach (var application in MyApplications)
                    if (application.GuildId == guildId) return true;
            return false;
        }
        public event Action Changed;

        // ── 落地恢复(服务端 docs/design/landing-recovery-sync-digest.md §4.3)──────────
        /// <summary>
        /// 读取确认钩子(由 LandingSyncBindings.BindGuild 设置)。带读取种类的只读请求真正发出时调用一次
        /// (参数是这一发的种类),返回的委托在这次读取成功应用之后调用一次;返回 null 表示这次读取不需要确认。
        /// 写请求不调用。不改变任何读取的触发时机。必须在发出时取、成功后才调:只有发出晚于摘要到达的读取
        /// 才能推进缓存版本(L-2)。
        /// </summary>
        public Func<GuildSyncRead, Action> SyncReadStarted { get; set; }
        // 摘要标脏排上、还没发出的读取。任何一发同种读取真正发出即视为满足(见 Request),没发出去就留着。
        private GuildSyncRead _syncReads;
        // 当前正在执行的成功回调所属请求的确认委托;只在该回调期间有效,由读取处成功落定后经 CompleteSyncRead 调用。
        private Action _currentSyncAck;

        /// <summary>
        /// 后台排队读取(落地摘要标脏时调用)。只置位,不写 Status、不触发 Changed:摘要变化可能来自被动方
        /// (设计 §3.5 第 4 条),这里只拉取,任何提示只能来自拉回的内容。帮会快照还没拉过时先补排 GetPlayerGuild,
        /// 其余读取都以它为前提。由 <see cref="DrainSyncQueued"/>(窗口隐藏时)或 <see cref="DrainQueued"/>(窗口可见时)发出。
        /// </summary>
        public void QueueSyncRefresh(GuildSyncRead reads)
        {
            if (_disposed || reads == GuildSyncRead.None) return;
            if ((reads & ~GuildSyncRead.Guild) != 0 && !HasLoaded) reads |= GuildSyncRead.Guild;
            _syncReads |= reads;
        }

        /// <summary>
        /// 排一次 GetPlayerGuild,由窗口可见时的 <see cref="DrainQueued"/> 在空闲的那一帧发出。
        /// 给"打开窗口时恰好有后台读取在途"用:那时直接 Refresh 会被 Busy 挡掉而静默丢失。
        /// </summary>
        public void QueueRefresh()
        {
            if (!_disposed) RefreshQueued = true;
        }

        /// <summary>
        /// 窗口隐藏时由界面每帧调用:只消费落地恢复排的读取,一次最多发一个;Busy / 隔离 / 未就绪时什么也不做,位留着。
        /// 推送排的重拉(RefreshQueued 等)仍只在窗口可见时由 DrainQueued 消费。
        /// </summary>
        public void DrainSyncQueued()
        {
            if (_disposed || Busy || RequiresReconnect || !_net.IsReady || PlayerId == 0) return;
            DrainSync();
        }

        /// <summary>
        /// 发出一个排队中的落地恢复读取。帮会快照优先;快照没拉成(回包带错误码)时其余位本次落地作罢,
        /// 脏标留给下次落地或玩家开窗,不每帧重试。读取被挡住没发出时位留着(Request 只在真正发出时清位)。
        /// </summary>
        private void DrainSync()
        {
            if (_syncReads == GuildSyncRead.None || Busy) return;
            if ((_syncReads & GuildSyncRead.Guild) != 0) { Refresh(); return; }
            if (!HasLoaded) { _syncReads = GuildSyncRead.None; return; }
            if (Info == null)
            {
                // 不在帮:经济与活动无从读起,只有本人申请可拉。
                _syncReads &= ~(GuildSyncRead.Donations | GuildSyncRead.Shop | GuildSyncRead.Activities);
                if ((_syncReads & GuildSyncRead.MyApplications) != 0)
                {
                    // 这一发同时满足 Refresh 的 NotInGuild 分支排的本人申请重拉:与 DrainQueued 同一做法先清旗子,
                    // 否则玩家随后开窗时 DrainQueued 会把刚拉过的列表再拉一遍。
                    MyApplicationsQueued = false;
                    LoadMyApplications();
                }
                return;
            }
            // 已入帮:服务端在入帮那一刻已删光本人申请,不拉。该域由拉到"在帮"快照的那次 GetPlayerGuild 顺带确认
            // (LandingSyncBindings.BindGuild 的复合确认);快照早于摘要拉到时这次落地不确认,留到下次落地。
            _syncReads &= ~GuildSyncRead.MyApplications;
            if ((_syncReads & GuildSyncRead.Activities) != 0) { RefreshActivities(); return; }
            if ((_syncReads & GuildSyncRead.Donations) != 0) { RefreshDonations(); return; }
            if ((_syncReads & GuildSyncRead.Shop) != 0) RefreshShop();
        }

        /// <summary>读取处在成功落定之后调用:交回本次请求的确认委托(没有就什么也不做),只调一次。</summary>
        private void CompleteSyncRead()
        {
            var ack = _currentSyncAck;
            _currentSyncAck = null;
            ack?.Invoke();
        }

        /// <param name="monotonicMs">单调时钟(毫秒),测试注入;默认取进程计时器。</param>
        public GuildClient(IBattleTransport net, Func<object> connectionIdentity = null, Func<long> monotonicMs = null,
            DurableRequestFileStore economyRecovery = null, Func<long> economyUtcMs = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            _monotonicMs = monotonicMs ?? DefaultMonotonicMs;
            _economyRecovery = economyRecovery;
            _economyUtcMs = economyUtcMs ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            _observedConnection = _connectionIdentity();
            _net.Disconnected += HandleDisconnected;
            // 一个 message id 只有一个处理器(GameClient.OnNotify 覆盖写)，帮会推送只在这里注册。
            _net.RegisterNotify(MessageIds.NotifyGuildChanged, HandleGuildChanged);
        }

        public void Reset()
        {
            // 在途请求随代次作废,它的结局再也无从得知(写请求可能已执行):按「结果未知」锁到换连接,同 Request 的失败分支。
            if (Busy) RequiresReconnect = true;
            ++_generation;
            Info = null; Rank = null; HasLoaded = false; Busy = false;
            MyApplications = null; Applicants = null;
            RefreshQueued = ApplicantsQueued = MyApplicationsQueued = false; _pendingNotice = null; _writeNotice = null;
            _staleEconomyRecord = null; _corruptEconomyRecord = null; _economyWarningShownAtMs = 0; _economyRecoveryNotice = null;
            // 落地恢复排的读取属于上一次落地:新落地会重新标脏、重新排(钩子 SyncReadStarted 不清,换角 / 重连不必重绑)。
            _syncReads = GuildSyncRead.None; _currentSyncAck = null;
            ClearEconomy(); ClearActivities(); ClearTrialInvite();
            Status = RequiresReconnect ? RecoveryMessage : UiText.Get(UiTextIds.GAME_GUILD_0004); Changed?.Invoke();
        }

        // Stopwatch 的计时源不随系统时间调整而跳变;先除后乘,避免长时间运行后 ticks × 1000 溢出。
        private static long DefaultMonotonicMs()
        {
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp(), frequency = System.Diagnostics.Stopwatch.Frequency;
            return ticks / frequency * 1000 + ticks % frequency * 1000 / frequency;
        }

        /// <summary>活动快照同样属于某一个帮会:换角、换帮、离帮都要作废(进度、今日次数、邀请房间都是那个帮会的)。</summary>
        private void ClearActivities()
        {
            Activities = null; ActivitiesQueued = false;
            _activitiesStale = false; _activityServerMs = 0; _activityAnchorMs = 0; _activityResult = null;
        }

        /// <summary>
        /// 丢掉还没被界面响应的历练邀请。换角、离帮时与 ClearActivities 一起调;换帮(含第一次读到帮会快照)时
        /// 只丢不属于新帮会的那种,见 Apply。
        /// </summary>
        private void ClearTrialInvite() { _trialInvite = false; _trialInviteAtMs = 0; _trialInviteGuildId = 0; }

        /// <summary>经济快照属于某一个帮会:换角、换帮、离帮都要作废,否则会带着上一个帮会的次数与帮贡进来。</summary>
        private void ClearEconomy()
        {
            Donations = null; Shop = null; DonationsQueued = ShopQueued = false;
            _donationsStale = _shopStale = false;
            _pendingDonationIds.Clear(); _pendingShopIds.Clear();
        }

        /// <summary>
        /// 落一份"不在任何帮"的权威状态(GetPlayerGuild 回 kGuildNotInGuild):本帮快照与帮会内的经济 / 活动 / 邀请状态作废。
        /// 文案由调用方写:Refresh 说"尚未加入帮会",恢复原请求还要接着重发。
        /// </summary>
        private void ApplyNotInGuild()
        {
            Info = null; Applicants = null; HasLoaded = true;
            ClearEconomy(); ClearActivities(); ClearTrialInvite();
            // 入帮时已把本地列表清空;退帮 / 被踢 / 解散后由 DrainQueued 重拉。
            if (MyApplications == null) MyApplicationsQueued = true;
        }

        public void ObserveConnection()
        {
            object current = _connectionIdentity();
            if (ReferenceEquals(current, _observedConnection)) return;
            // GameClient 静默换 Gate 不一定发 Disconnected；真实连接对象变化才解除隔离。
            _observedConnection = current;
            Busy = false;
            RequiresReconnect = false;
            Reset();
        }
        private void HandleDisconnected()
        {
            // 仅真实连接断开时，旧连接回包才不可能再进入下一连接。
            _observedConnection = _connectionIdentity();
            Busy = false;
            RequiresReconnect = false;
            Reset();
        }

        // ── 推送 ────────────────────────────────────────────────────────────
        // 推送只说“变了”，不改 Info:载荷里没有快照，拉取结果才是真相。

        private void HandleGuildChanged(MessageContent content)
        {
            if (_disposed || content == null) return;
            GuildChangedS2C change;
            // 坏包只能丢:推送是至多一次的，没有重投，抛出去会打断 gate 的收包循环。
            try { change = GuildChangedS2C.Parser.ParseFrom(content.SerializedMessage); }
            catch (InvalidProtocolBufferException) { return; }
            bool mine = Info != null && change.GuildId == Info.GuildId;
            bool aboutMe = change.TargetPlayerId == PlayerId;
            // 资产结算(B5):只发给结算的那个人。先于 if 链处理:离帮后才结算的那一笔也得让背包重拉,
            // 而此时 mine 为假、下面的链会走到 return。捐献页 / 商店页只在拉过时才排队重拉。
            bool asset = aboutMe && (change.Kind == GuildChangeKind.FundsChanged || change.Kind == GuildChangeKind.DeliveryDone);
            if (asset)
            {
                AssetsChanged?.Invoke();
                if (change.Kind == GuildChangeKind.FundsChanged) DonationsQueued |= Donations != null;
                else
                {
                    ShopQueued |= Shop != null;
                    // 活动的物品奖励与商店兑换走同一条发放通道、发同一种推送(DELIVERY_DONE):
                    // 活动页上挂着"待发放"时顺带重拉,那一行才会消掉。
                    ActivitiesQueued |= HasPendingActivityReward();
                }
            }
            // 本人那一笔扣款在后台循环里的结局(服务端只在本人手上没有回包时发,只发给本人)。只看 aboutMe、不看 mine:
            // 下单之后离了帮,结局也照样是他的。
            if (aboutMe && (change.Kind == GuildChangeKind.WarBountyActivated || change.Kind == GuildChangeKind.WarBountyEscrowFailed))
            {
                bool activated = change.Kind == GuildChangeKind.WarBountyActivated;
                if (activated) AssetsChanged?.Invoke(); // 托管银两已扣走
                WarBountyEscrowSettled?.Invoke(activated);
                return; // 追杀令不在 GuildInfo 里,不排 GetPlayerGuild
            }
            if (aboutMe && change.Kind == GuildChangeKind.WarCreditNotDelivered)
            {
                // 只到一部分时背包确有变化;没到时多重拉一次无害。帮战入账不在 GuildInfo 里,不排 GetPlayerGuild。
                AssetsChanged?.Invoke();
                WarCreditNotDelivered?.Invoke();
                return;
            }
            if (aboutMe && change.Kind == GuildChangeKind.EmblemUnlockNotCharged)
            {
                // 买断没扣成:帮会快照(已解锁位图 / 佩戴款)一点没变,重拉 GuildInfo 只看得到徽记还锁着、看不出这一笔已经了结,
                // 还会用"帮会信息已更新"盖掉这句 —— 所以不排重拉,只明说。也不借 _pendingNotice:那是被请离 / 解散的专用位。
                Status = UiText.Get(UiTextIds.GAME_GUILD_0327);
                Changed?.Invoke();
                return;
            }
            if (aboutMe && change.Kind == GuildChangeKind.EmblemUnlockRefunding)
            {
                // 与上一条相反:灵石确实扣走了,徽记却没能解锁(扣款途中帮会解散了),服务端正在原额退回。重拉背包看到的是扣过的数;
                // 退款到账另有 DELIVERY_DONE,那时再重拉一次。帮会快照与这一笔无关,不排重拉,理由同上。
                AssetsChanged?.Invoke();
                Status = UiText.Get(UiTextIds.GAME_GUILD_0341);
                Changed?.Invoke();
                return;
            }
            // 帮徽买断在后台扣到账:全帮都收 EMBLEM_CHANGED,target 是下单人 —— 他的灵石扣走了,重拉背包;提示与重拉帮会照下面的链走。
            if (aboutMe && change.Kind == GuildChangeKind.EmblemChanged) AssetsChanged?.Invoke();
            if (mine)
            {
                if (change.Kind == GuildChangeKind.ApplicationReceived) ApplicantsQueued = true;
                else if (change.Kind == GuildChangeKind.WarUpdated)
                {
                    WarUpdated?.Invoke();
                    return;
                }
                else if (change.Kind == GuildChangeKind.ActivityChanged)
                {
                    // 活动进度变了(本档期首次达阈值;历练邀请房间有人同意 / 拒绝 / 开战 / 结算):只重拉活动视图,不排 GetPlayerGuild。
                    // 没拉过活动页也排上:进页时就由 DrainQueued 发出,不必再等窗口自己拉。
                    ActivitiesQueued = true;
                    // 定向给本人的 = 同道历练邀请(服务端只在建房时把 target 填成被邀请人,06 §6.24 第 9 步);界面据此打开活动页。
                    if (aboutMe) NoteTrialInvite(change.GuildId);
                }
                else RefreshQueued = true;
                if (change.Kind == GuildChangeKind.Disbanded) _pendingNotice = UiText.Get(UiTextIds.GAME_GUILD_0005);
                else if (change.Kind == GuildChangeKind.MemberKicked && aboutMe) _pendingNotice = UiText.Get(UiTextIds.GAME_GUILD_0006);
                else if (change.Kind == GuildChangeKind.Renamed) _pendingNotice = UiText.Get(UiTextIds.GAME_GUILD_0007);
                else if (change.Kind == GuildChangeKind.EmblemChanged) _pendingNotice = UiText.Get(UiTextIds.GAME_GUILD_0008);
                if (_pendingNotice != null) Status = _pendingNotice; // 立即可见;Refresh 回包后再次落定
            }
            else if (Info == null && aboutMe && change.Kind == GuildChangeKind.MemberJoined)
            { RefreshQueued = true; Status = UiText.Get(UiTextIds.GAME_GUILD_0009); }
            else if (Info == null && aboutMe && change.Kind == GuildChangeKind.ApplicationRejected)
            { MyApplicationsQueued = true; Status = UiText.Get(UiTextIds.GAME_GUILD_0010); }
            else if (Info == null && aboutMe && change.Kind == GuildChangeKind.ActivityChanged)
            {
                // 本地还没有帮会快照时来了邀请:帮会窗口这次登录还没开过(窗口关着不拉 GetPlayerGuild),这是被邀请人的常态,
                // 不能因为 Info 为空就把邀请丢掉。服务端只邀请它核对过的本帮成员,所以先补拉帮会快照,邀请照常提示;
                // 活动视图等快照落定、进了活动页再拉(那时 Info 才有,见 GuildWindow.MaybeAutoRequest)。
                // 本地快照明明是另一个帮会的(Info 非空且帮会不同)则不认:那不是发给当前这个帮会成员身份的。
                RefreshQueued = true;
                NoteTrialInvite(change.GuildId);
            }
            else if (!asset) return;
            Changed?.Invoke();
        }

        private void NoteTrialInvite(ulong guildId)
        {
            _trialInvite = true; _trialInviteAtMs = _monotonicMs(); _trialInviteGuildId = guildId;
            Status = UiText.Get(UiTextIds.GAME_GUILD_0011);
        }

        /// <summary>
        /// 由界面每帧调用;一次只发一个排队请求,Busy / 隔离 / 未就绪时什么也不做。
        /// activitiesVisible = 活动页正在显示:活动视图只在看得见时才重拉,不可见时标志留着,等进页再发。
        /// </summary>
        public void DrainQueued(bool applicantsVisible, bool activitiesVisible = false)
        {
            if (_disposed || Busy || RequiresReconnect || !_net.IsReady) return;
            if (RefreshQueued) { Refresh(); return; }
            if (ApplicantsQueued && IsOfficerOrLeader)
            {
                ApplicantsQueued = false;
                // 申请视图可见 → 重拉列表;不可见 → 重拉 GetPlayerGuild,服务端重算 pending_application_count,成员页角标随之更新。
                if (applicantsVisible) LoadApplications(); else Refresh();
                return;
            }
            if (MyApplicationsQueued) { MyApplicationsQueued = false; LoadMyApplications(); return; }
            // 活动视图排在帮会快照之后、经济两页之前(90 清单 X-07):点灯 / 领奖成功后先落总览的帮贡与资金,
            // 再轮到本页;标志由 RefreshActivities 自己清(没发出去会放回)。
            if (ActivitiesQueued && activitiesVisible && Info != null) { RefreshActivities(); return; }
            // 经济两页排在帮会快照之后:结算推送同时排了 Refresh 与本页重拉,先落总览的资金 / 帮贡,
            // 本页的"已入账 / 已发放"文案后到,才不会被 Refresh 的"帮会信息已更新"盖掉(90 清单 X-07)。
            if (DonationsQueued) { DonationsQueued = false; if (Donations != null) RefreshDonations(); return; }
            if (ShopQueued) { ShopQueued = false; if (Shop != null) RefreshShop(); return; }
            // 落地恢复排的读取排在推送排队之后:窗口可见时也由这里消费,隐藏时由 DrainSyncQueued 消费。
            DrainSync();
        }

        // ── 读取 ────────────────────────────────────────────────────────────

        public void Refresh() => Refresh(null);

        private void Refresh(string keepStatus)
        {
            // Request 只在真正发出时 ++_generation:被 Busy / 隔离 / 未就绪挡掉则代次不变,
            // 此时要把排队标志放回去，交给下一帧的 DrainQueued 重试。不能用 Busy 判断——
            // 同步回调的替身(GuildUiVerification)在 Request 返回前就已把 Busy 清掉了。
            int before = _generation;
            bool queued = RefreshQueued;
            RefreshQueued = false;
            Request(MessageIds.GetPlayerGuild, new GetPlayerGuildRequest { PlayerId = PlayerId },
                GetPlayerGuildResponse.Parser, response =>
                {
                    // 作废后的只读刷新可保留结论；在途期间新推送改过文案时，以新通知为准。
                    string recoveryNotice = keepStatus == null ? null : Status == LoadingMessage ? keepStatus : Status;
                    // 活动写操作的提示只等这一个回包:无论结果如何都取走,不留给以后不相干的刷新。
                    string writeNotice = _writeNotice; _writeNotice = null;
                    if (response.ErrorMessage?.Id == (uint)guild_error.KGuildNotInGuild)
                    {
                        ApplyNotInGuild();
                        // 已不在帮会:优先说"被请离 / 已解散"(B2 的 _pendingNotice);"花灯已点亮"之类此时已无意义,丢弃。
                        Status = _pendingNotice ?? recoveryNotice ?? UiText.Get(UiTextIds.GAME_GUILD_0012); _pendingNotice = null;
                        // "不在帮"也是一份落定的帮会状态,落地恢复照样确认。
                        CompleteSyncRead();
                        return;
                    }
                    if (!Accept(response.ErrorMessage)) return;
                    // 快照落定后把写操作的提示放回状态栏(否则停在"帮会信息已更新");快照无效时保留 Apply 写的原因。
                    bool applied = Apply(response.Guild);
                    if (applied && (recoveryNotice ?? writeNotice) != null) Status = recoveryNotice ?? writeNotice;
                    // 作废结论落定后,窗口停在捐献 / 商店页会当场补拉(作废清空了经济页快照):登记下来让那一发沿用。
                    if (keepStatus != null) _economyRecoveryNotice = applied && Status == keepStatus ? keepStatus : null;
                    // 快照无效或里面没有本人时不确认:脏标留着,下次落地或开窗再拉。
                    if (applied) CompleteSyncRead();
                    // 帮会仍在,说明“被请离 / 已解散”的提示已经过时,别再落到 Status 上。
                    _pendingNotice = null;
                }, GuildSyncRead.Guild);
            if (_generation == before) RefreshQueued = queued;
        }

        public void Browse(uint page = 1)
        {
            // 帮会榜只有本区榜：服务端按玩家归属区返回，请求里不带区（服务端 gate-online-identity.md §9.6）。
            Request(MessageIds.GetGuildRank, new GetGuildRankRequest
                { Page = Math.Max(1, page), PageSize = 5 },
                GetGuildRankResponse.Parser, response =>
                {
                    if (!Accept(response.ErrorMessage)) return;
                    Rank = response; Status = response.Entries.Count == 0 ? UiText.Get(UiTextIds.GAME_GUILD_0013) : UiText.Get(UiTextIds.GAME_GUILD_0014);
                    // 排行页要按“已申请 / 未申请”换按钮文案;首次打开时顺带排队拉本人申请,
                    // 不在回调里直接连发第二个请求(单请求在途)。
                    if (HasLoaded && Info == null && MyApplications == null) MyApplicationsQueued = true;
                });
        }

        /// <summary>
        /// 本人的待审入帮申请;未入帮时才有意义。回包只换列表、不写文案:Request 发出时会把状态栏写成「正在读取」,
        /// 回包时若在途期间没有别的文案改写它,就放回读取前的那句。排队补拉与落地恢复发出的这一发没有调用方替它写文案,
        /// 未入帮提示、被请离 / 解散通知、申请未获通过的推送、恢复结论都靠这一条留在状态栏;
        /// 提交 / 撤回申请在发出本读取之后再写自己的结果,在途期间状态栏已不是「正在读取」,回包不会盖掉它。
        /// </summary>
        public void LoadMyApplications()
        {
            if (!HasLoaded || Info != null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0015)); return; }
            string statusBefore = Status;
            Request(MessageIds.ListMyGuildApplications, new ListMyGuildApplicationsRequest(),
                ListMyGuildApplicationsResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    // RepeatedField 与响应对象同生命周期,拷一份快照,避免界面持有回包内部集合。
                    MyApplications = new List<GuildApplicationView>(response.Applications);
                    CompleteSyncRead();
                    if (Status == LoadingMessage) Status = statusBefore;
                }, GuildSyncRead.MyApplications);
        }

        /// <summary>
        /// 捐献页、商店页、活动页的无文案读取发出前调用:状态栏仍停在恢复结论上就取出它交给这次回包
        /// (见 _economyRecoveryNotice),否则结论作废。只取这一次:这次读取没发出去或失败,结论也不再恢复。
        /// </summary>
        private string TakeRecoveryNotice()
        {
            string notice = Status == _economyRecoveryNotice ? _economyRecoveryNotice : null;
            _economyRecoveryNotice = null;
            return notice;
        }

        /// <summary>回包时决定是否沿用取出的恢复结论:在途期间推送改写过状态栏(已不是"正在读取")就让给新通知。</summary>
        private string KeptRecoveryNotice(string taken) => taken != null && Status == LoadingMessage ? taken : null;

        /// <summary>本帮待审申请人列表;仅长老 / 帮主可拉。</summary>
        public void LoadApplications() => LoadApplications(keepStatus: false);

        /// <summary>
        /// keepStatus = true 时本次回包**只换数据不换文案**,用于"审批成功 / 失败的提示要在列表刷新之后
        /// 仍留在屏幕上"的场景。
        ///
        /// 为什么不能靠调用顺序解决:Request 在发出时同步写一次 Status("正在读取帮会…"),回包到达时
        /// 再写一次,后者发生在**异步之后** —— 调用方无论把自己的 Status 赋值放在哪一行,都追不上它。
        /// 标志随闭包捕获,不做成实例字段:请求没发出去(权限不足被 Reject)时它跟着闭包一起消失,
        /// 不会泄漏到下一次加载。
        /// </summary>
        private void LoadApplications(bool keepStatus)
        {
            if (!IsOfficerOrLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0016)); return; }
            Request(MessageIds.ListGuildApplications, new ListGuildApplicationsRequest(),
                ListGuildApplicationsResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    Applicants = new List<GuildApplicantView>(response.Applicants);
                    if (keepStatus) return;
                    Status = Applicants.Count == 0 ? UiText.Get(UiTextIds.GAME_GUILD_0017) : UiText.Get(UiTextIds.GAME_GUILD_0018) + Applicants.Count + UiText.Get(UiTextIds.GAME_GUILD_0019);
                });
        }

        // ── 写入 ────────────────────────────────────────────────────────────
        // 写方法成功后直接应用响应里的权威快照,不再额外 Refresh:服务端在提交后
        // 读快照回带(第 2 部分 §5.3),多发一次 GetPlayerGuild 只会多一次等待与闪烁。

        /// <summary>建帮。建帮者取会话、所在区取服务端记录的归属区，请求只带帮名。</summary>
        public void Create(string name)
        {
            name = (name ?? "").Trim();
            if (!CanJoin() || name.Length == 0 || name.Length > MaxNameLength)
            { Reject(UiText.Get(UiTextIds.GAME_GUILD_0020)); return; }
            Request(MessageIds.CreateGuild, new CreateGuildRequest { Name = name },
                CreateGuildResponse.Parser, response =>
                { if (Accept(response.ErrorMessage)) Apply(response.Guild); });
        }

        /// <summary>申请加入帮会(需帮主 / 长老审批)。不叫 Apply:与私有 Apply(GuildInfo) 同名易混。</summary>
        public void ApplyToJoin(ulong guildId)
        {
            if (!CanJoin() || guildId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0021)); return; }
            Request(MessageIds.ApplyJoinGuild, new ApplyJoinGuildRequest { GuildId = guildId },
                ApplyJoinGuildResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    // 先发列表请求再写文案:LoadMyApplications 会把 Status 改成“正在读取帮会…”
                    // 且回包不改文案,顺序反了玩家就看不到“申请已提交”。
                    LoadMyApplications();
                    Status = UiText.Get(UiTextIds.GAME_GUILD_0022);
                });
        }

        /// <summary>撤回一份尚未审批的入帮申请。</summary>
        public void CancelApplication(ulong guildId)
        {
            if (!HasLoaded || Info != null || guildId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0023)); return; }
            Request(MessageIds.CancelGuildApplication, new CancelGuildApplicationRequest { GuildId = guildId },
                CancelGuildApplicationResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage))
                    {
                        // 申请已被审批 / 已过期:本地列表必然过时,重拉一次让排行页按钮收敛。
                        if (IsTip(response.ErrorMessage, guild_error.KGuildApplicationNotFound)) ReloadKeepingTip(LoadMyApplications);
                        return;
                    }
                    LoadMyApplications();
                    Status = UiText.Get(UiTextIds.GAME_GUILD_0024);
                });
        }

        /// <summary>任免长老。role 只允许 0(帮众)/ 1(长老);服务端仍会复核操作者职位与长老上限。</summary>
        public void SetMemberRole(ulong target, uint role)
        {
            if (!CanAssignRoles || target == 0 || target == PlayerId || (role != GuildRoles.Member && role != GuildRoles.Officer))
            { Reject(UiText.Get(UiTextIds.GAME_GUILD_0025)); return; }
            // ExpectedGuildId:服务端在写事务里复核「操作者仍在这个帮」，超时后晚到的旧请求不会作用到新加入的帮会上。
            Request(MessageIds.SetGuildMemberRole, new SetGuildMemberRoleRequest
                { TargetPlayerId = target, Role = role, ExpectedGuildId = Info.GuildId },
                SetGuildMemberRoleResponse.Parser, response =>
                { if (AcceptWrite(response.ErrorMessage)) Apply(response.Guild); });
        }

        /// <summary>请离成员(长老可请离帮众,帮主可请离长老与帮众)。</summary>
        public void Kick(ulong target)
        {
            GuildMember member = FindMember(target);
            if (member == null || !CanKick(member)) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0026)); return; }
            Request(MessageIds.KickGuildMember, new KickGuildMemberRequest { TargetPlayerId = target, ExpectedGuildId = Info.GuildId },
                KickGuildMemberResponse.Parser, response =>
                { if (AcceptWrite(response.ErrorMessage)) Apply(response.Guild); });
        }

        /// <summary>转让帮主。不可撤回:确认框由界面负责,这里只做能否发出的判断。</summary>
        public void TransferLeader(ulong target)
        {
            if (!CanAssignRoles || target == 0 || target == PlayerId || FindMember(target) == null)
            { Reject(UiText.Get(UiTextIds.GAME_GUILD_0027)); return; }
            Request(MessageIds.TransferGuildLeader, new TransferGuildLeaderRequest { TargetPlayerId = target, ExpectedGuildId = Info.GuildId },
                TransferGuildLeaderResponse.Parser, response =>
                { if (AcceptWrite(response.ErrorMessage)) Apply(response.Guild); });
        }

        /// <summary>审批入帮申请。通过与拒绝都回带本帮快照,之后重拉申请列表。</summary>
        public void Review(ulong applicant, bool approve)
        {
            if (!IsOfficerOrLeader || applicant == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0028)); return; }
            Request(MessageIds.ReviewGuildApplication, new ReviewGuildApplicationRequest
                { ApplicantPlayerId = applicant, Approve = approve },
                ReviewGuildApplicationResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage))
                    {
                        // 申请已失效 / 帮会已满:列表过时,重拉后让界面自己收敛。
                        if (IsTip(response.ErrorMessage, guild_error.KGuildApplicationNotFound)
                            || IsTip(response.ErrorMessage, guild_error.KGuildFull))
                            ReloadKeepingTip(() => LoadApplications(keepStatus: true));
                        return;
                    }
                    Apply(response.Guild);
                    // 先发列表请求再写文案,且让本次回包不改文案 —— 两者缺一不可:
                    // 少了前者,Request 同步写的"正在读取帮会…"会盖掉结果;少了后者,列表回包到达时
                    // 又会写成"待审入帮申请 N 份"。同文件 ApplyToJoin / CancelApplication 只需要前者,
                    // 因为 LoadMyApplications 的回包本来就不写 Status。
                    LoadApplications(keepStatus: true);
                    Status = approve ? UiText.Get(UiTextIds.GAME_GUILD_0029) : UiText.Get(UiTextIds.GAME_GUILD_0030);
                });
        }

        public void SaveAnnouncement(string text)
        {
            text = (text ?? "").Trim();
            if (Info == null || !CanEditAnnouncement) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0031)); return; }
            if (text.Length > MaxAnnouncementChars || Encoding.UTF8.GetByteCount(text) > MaxAnnouncementBytes)
            { Reject(UiText.Get(UiTextIds.GAME_GUILD_0032) + MaxAnnouncementChars + UiText.Get(UiTextIds.GAME_GUILD_0033)); return; }
            Request(MessageIds.SetGuildAnnouncement, new SetAnnouncementRequest
                { GuildId = Info.GuildId, Announcement = text },
                SetAnnouncementResponse.Parser, response =>
                { if (Accept(response.ErrorMessage)) Apply(response.Guild); });
        }

        /// <summary>帮会改名(仅帮主;扣帮会资金,旧名保留保护期)。</summary>
        public void Rename(string name)
        {
            name = (name ?? "").Trim();
            if (Info == null || !IsLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0034)); return; }
            if (name.Length == 0 || name.Length > MaxNameLength)
            { Reject(UiText.Get(UiTextIds.GAME_GUILD_0035)); return; }
            Request(MessageIds.RenameGuild, new RenameGuildRequest
                { GuildId = Info.GuildId, Name = name },
                RenameGuildResponse.Parser, response =>
                {
                    if (response.NextRenameTime > 0) NextRenameTimeUnixSec = response.NextRenameTime;
                    if (!Accept(response.ErrorMessage))
                    {
                        // 冷却中:服务端带回了最早可以再改的时刻,直接告诉帮主,不让他一遍遍试。上界是 DateTimeOffset 能表示的最大秒数。
                        if (response.ErrorMessage.Id == (uint)guild_error.KGuildRenameCooldown
                            && response.NextRenameTime > 0 && response.NextRenameTime < 253402300800ul)
                            Status = UiText.Get(UiTextIds.GAME_GUILD_0036)
                                + DateTimeOffset.FromUnixTimeSeconds((long)response.NextRenameTime).LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                                + UiText.Get(UiTextIds.GAME_GUILD_0037);
                        return;
                    }
                    Apply(response.Guild);
                    Status = UiText.Get(UiTextIds.GAME_GUILD_0038);
                });
        }

        public void Leave()
        {
            if (Info == null || IsLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0039)); return; }
            // 身份取会话;ExpectedGuildId 让服务端只退这个帮。玩家已不在该帮时回「不在帮会」,AcceptWrite 排队重拉。
            Request(MessageIds.LeaveGuild, new LeaveGuildRequest { ExpectedGuildId = Info.GuildId },
                LeaveGuildResponse.Parser, response =>
                { if (AcceptWrite(response.ErrorMessage)) Refresh(); });
        }

        public void Disband()
        {
            if (Info == null || !IsLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0040)); return; }
            Request(MessageIds.DisbandGuild, new DisbandGuildRequest { ExpectedGuildId = Info.GuildId },
                DisbandGuildResponse.Parser, response =>
                { if (AcceptWrite(response.ErrorMessage)) Refresh(); });
        }

        // ── 经济:捐献 / 升级 / 商店(B5)──────────────────────────────────────
        // "结算中 / 待发放"不是错误:服务端用视图里的 status 表达,error_message 只放真正的拒绝。
        // 写成功后都跟一发本页重拉(次数、余额、待结算列表都在那份快照里),文案经 keepStatus 带过去,
        // 否则 Request 同步写的"正在读取帮会…"与回包的默认文案会先后把结果盖掉。

        public void RefreshDonations() => RefreshDonations(null);

        private void RefreshDonations(string keepStatus)
        {
            if (Info == null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0041)); return; }
            // 无文案的这一发可能是恢复结论之后窗口的自动补拉(本页快照刚被清空):沿用那句结论一次。
            string recoveryNotice = keepStatus == null ? TakeRecoveryNotice() : null;
            Request(MessageIds.GetGuildDonateOptions, new GetGuildDonateOptionsRequest(),
                GetGuildDonateOptionsResponse.Parser, response =>
                {
                    string kept = keepStatus ?? KeptRecoveryNotice(recoveryNotice);
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    // 上次还在结算、这次不在待结算列表里的 = 刚结算完;文案取最近结果里的那一条(可能已滑出 10 分钟窗口)。
                    string settled = null;
                    foreach (ulong opId in _pendingDonationIds)
                        if (FindDonation(response.PendingDonations, opId) == null)
                            settled ??= DonationResultText(FindDonation(response.RecentResults, opId));
                    _pendingDonationIds.Clear();
                    foreach (var pending in response.PendingDonations) _pendingDonationIds.Add(pending.OpId);
                    Donations = response; _donationsStale = false;
                    CompleteSyncRead();
                    Status = kept ?? settled ?? (response.PendingDonations.Count > 0
                        ? response.PendingDonations.Count + UiText.Get(UiTextIds.GAME_GUILD_0042) + DonationPendingReasonText(response.PendingDonations[0].ReasonTipId)
                        : UiText.Get(UiTextIds.GAME_GUILD_0043));
                    if (settled != null) AssetsChanged?.Invoke();
                }, GuildSyncRead.Donations);
        }

        /// <summary>按配表选项捐一次。本周次数、余额、帮会等级都由服务端在事务里判,本地不预拦。</summary>
        public void Donate(uint donateId)
        {
            if (!EconomyReady()) return;
            if (Info == null || donateId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0041)); return; }
            ulong key = EconomyRequestId();
            if (key == 0) return;
            var request = new DonateToGuildRequest { DonateId = donateId, ClientRequestId = key, ExpectedGuildId = Info.GuildId };
            if (SaveEconomyRequest(MessageIds.DonateToGuild, request, out string saved)) SendDonation(request, saved);
        }

        /// <param name="recovering">
        /// 「恢复原请求」重发原字节:每个结局都登记成恢复结论(见 _economyRecoveryNotice)。预读可能刚因重连或换帮清空了两页快照,
        /// 窗口停在本页会当场补拉,不登记的话结论还没显示就被那一发的默认文案盖掉。
        /// </param>
        private void SendDonation(DonateToGuildRequest request, string saved, bool recovering = false)
        {
            if (!OwnsEconomyRequest(saved, recovering)) return;
            Request(MessageIds.DonateToGuild, request,
                DonateToGuildResponse.Parser, response =>
                {
                    var view = response.Donation;
                    bool validView = view != null && view.OpId != 0 && view.DonateId == request.DonateId && ValidOrderStatus(view.Status);
                    if (!ConfirmEconomyReply(saved, response.ErrorMessage, validView, recovering)) return;
                    if (ConcludedOutsideOriginalGuild(request.ExpectedGuildId, response.ErrorMessage,
                            validView ? DonationResultText(view) : null, validView && SettledWithAssets(view.Status))) return;
                    // 请求者仍在帮时服务端总带最新快照(含结算中):资金与帮贡以它为准。
                    if (IsValidGuild(response.Guild)) Apply(response.Guild);
                    if (!AcceptWrite(response.ErrorMessage))
                    {
                        AfterEconomyReject(response.ErrorMessage, Donations != null, RefreshDonations, recovering);
                        return;
                    }
                    var donation = response.Donation;
                    string text;
                    if (donation == null)
                        text = UiText.Get(UiTextIds.GAME_GUILD_0044);
                    else if (donation.Status == GuildAssetOrderStatus.Applied)
                    {
                        text = UiText.Get(UiTextIds.GAME_GUILD_0045) + donation.ContributionGain + UiText.Get(UiTextIds.GAME_GUILD_0046) + FormatAmount(donation.FundsGain);
                        AssetsChanged?.Invoke();
                    }
                    else if (donation.Status == GuildAssetOrderStatus.Pending)
                    {
                        _pendingDonationIds.Add(donation.OpId);
                        text = donation.ReasonTipId == GuildAssetReasons.CurrencyInsufficient
                            ? UiText.Get(UiTextIds.GAME_GUILD_0047)
                            : UiText.Get(UiTextIds.GAME_GUILD_0048) + AssetReasonText(donation.ReasonTipId);
                    }
                    else
                    {
                        text = DonationResultText(donation);
                        if (donation.Status == GuildAssetOrderStatus.AppliedPartial) AssetsChanged?.Invoke();
                    }
                    if (recovering) _economyRecoveryNotice = text;
                    RefreshDonations(text);
                });
        }

        /// <summary>
        /// 帮主 / 长老花帮会资金升一级。expectedLevel 是玩家在确认框里看到的等级(proto:客户端看到的当前等级),
        /// 不是点确认那一刻的 Info.Level:确认框开着时,别的长老升级的推送会把本地快照刷成新等级,
        /// 按新等级发就会按下一级的花费再扣一次、连升两级。
        /// </summary>
        public void Upgrade(uint expectedLevel)
        {
            if (!CanUpgrade) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0049)); return; }
            // 本地已知等级变了:确认框里的花费与目标等级都过时,不替玩家按新等级升级。
            if (Info.Level != expectedLevel) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0050)); return; }
            Request(MessageIds.UpgradeGuild, new UpgradeGuildRequest { ExpectedLevel = expectedLevel },
                UpgradeGuildResponse.Parser, response =>
                {
                    // 资金不足等业务失败也带最新快照:先落快照,资金显示随之更新,再给拒绝文案。
                    bool applied = IsValidGuild(response.Guild) && Apply(response.Guild);
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    if (!applied)
                    {
                        if (!IsValidGuild(response.Guild)) Status = InvalidSnapshotText;
                        return;
                    }
                    // 等级没变 = 别的长老刚升过(expected_level 对不上),服务端不再扣钱,只回最新快照。
                    Status = Info.Level > expectedLevel ? UiText.Get(UiTextIds.GAME_GUILD_0051) + Info.Level : UiText.Get(UiTextIds.GAME_GUILD_0052);
                });
        }

        public void RefreshShop() => RefreshShop(null);

        private void RefreshShop(string keepStatus)
        {
            if (Info == null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0041)); return; }
            // 同 RefreshDonations:恢复结论之后的那一发自动补拉沿用结论一次。
            string recoveryNotice = keepStatus == null ? TakeRecoveryNotice() : null;
            Request(MessageIds.GetGuildShop, new GetGuildShopRequest(),
                GetGuildShopResponse.Parser, response =>
                {
                    string kept = keepStatus ?? KeptRecoveryNotice(recoveryNotice);
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    string settled = null;
                    foreach (ulong opId in _pendingShopIds)
                        if (FindOrder(response.PendingOrders, opId) == null)
                            settled ??= ShopResultText(FindOrder(response.RecentOrders, opId));
                    _pendingShopIds.Clear();
                    foreach (var pending in response.PendingOrders) _pendingShopIds.Add(pending.OpId);
                    Shop = response; _shopStale = false;
                    CompleteSyncRead();
                    // 没有待发放时写最近一单的完整结果:商店页脚只有 800 宽,拒绝原因、部分发放只写得下结论
                    // (GuildWindow.ShopFooterResultText),全文靠这里。断线重连后 _pendingShopIds 已清空、
                    // settled 为空,进页自动拉取也要看得到上一单(05 §5.32 W14)。
                    Status = kept ?? settled ?? (response.PendingOrders.Count > 0
                        ? response.PendingOrders.Count + UiText.Get(UiTextIds.GAME_GUILD_0053) + AssetReasonText(response.PendingOrders[0].ReasonTipId)
                        : response.RecentOrders.Count > 0 ? UiText.Get(UiTextIds.GAME_GUILD_0054) + ShopResultText(response.RecentOrders[0])
                        : UiText.Get(UiTextIds.GAME_GUILD_0055));
                    if (settled != null) AssetsChanged?.Invoke();
                }, GuildSyncRead.Shop);
        }

        /// <summary>用可用帮贡兑换商品。限购、等级、帮贡都由服务端在事务里判。</summary>
        public void Buy(uint goodsId, uint count = 1)
        {
            if (!EconomyReady()) return;
            if (Info == null || goodsId == 0 || count == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0041)); return; }
            ulong key = EconomyRequestId();
            if (key == 0) return;
            var request = new BuyGuildShopGoodsRequest { GoodsId = goodsId, Count = count, ClientRequestId = key, ExpectedGuildId = Info.GuildId };
            if (SaveEconomyRequest(MessageIds.BuyGuildShopGoods, request, out string saved)) SendShopOrder(request, saved);
        }

        /// <param name="recovering">同 SendDonation。</param>
        private void SendShopOrder(BuyGuildShopGoodsRequest request, string saved, bool recovering = false)
        {
            if (!OwnsEconomyRequest(saved, recovering)) return;
            Request(MessageIds.BuyGuildShopGoods, request,
                BuyGuildShopGoodsResponse.Parser, response =>
                {
                    var view = response.Order;
                    bool validView = view != null && view.OpId != 0 && view.GoodsId == request.GoodsId
                        && view.Count == request.Count && ValidOrderStatus(view.Status);
                    if (!ConfirmEconomyReply(saved, response.ErrorMessage, validView, recovering)) return;
                    // 先于下面的帮贡就地更新:回放的余额属于原帮会(Java 版回放填 0),不能写进现帮会的成员快照。
                    if (ConcludedOutsideOriginalGuild(request.ExpectedGuildId, response.ErrorMessage,
                            validView ? ShopResultText(view) : null, validView && SettledWithAssets(view.Status))) return;
                    if (!AcceptWrite(response.ErrorMessage))
                    {
                        AfterEconomyReject(response.ErrorMessage, Shop != null, RefreshShop, recovering);
                        return;
                    }
                    var order = response.Order;
                    // 回包的余额是提交后的权威值;兑换回包不带帮会快照,总览里"可用帮贡"那一格就地跟上,
                    // 否则要等下一次 GetPlayerGuild 才对得上商店页。捐献页页脚的"可用帮贡"来自捐献快照,
                    // 同样过时了:下次进捐献页自动重拉。
                    var me = FindMember(PlayerId);
                    if (me != null) me.ContributionBalance = response.ContributionBalance;
                    _donationsStale = true;
                    string text;
                    if (order == null)
                        text = UiText.Get(UiTextIds.GAME_GUILD_0056);
                    else if (order.Status == GuildAssetOrderStatus.Applied)
                    {
                        text = UiText.Get(UiTextIds.GAME_GUILD_0057);
                        AssetsChanged?.Invoke();
                    }
                    else if (order.Status == GuildAssetOrderStatus.Pending)
                    {
                        _pendingShopIds.Add(order.OpId);
                        text = UiText.Get(UiTextIds.GAME_GUILD_0058) + AssetReasonText(order.ReasonTipId);
                    }
                    else
                    {
                        text = ShopResultText(order);
                        if (order.Status == GuildAssetOrderStatus.AppliedPartial) AssetsChanged?.Invoke();
                    }
                    if (recovering) _economyRecoveryNotice = text;
                    RefreshShop(text);
                });
        }

        private bool EconomyReady()
        {
            if (_disposed) return false;
            ObserveConnection();
            if (Busy) return false;
            if (RequiresReconnect) { Reject(RecoveryMessage); return false; }
            if (!_net.IsReady || PlayerId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0059)); return false; }
            if (_economyRecovery == null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0060)); return false; }
            return true;
        }

        /// <summary>帮会经济的业务幂等键,与强化、神秘商人、新建加点方案共用 <see cref="ClientRequestKeys.TryCreate"/>。</summary>
        private ulong EconomyRequestId()
        {
            if (ClientRequestKeys.TryCreate(out ulong id)) return id;
            Reject(UiText.Get(UiTextIds.GAME_GUILD_0061));
            return 0;
        }

        private bool SaveEconomyRequest(uint method, IMessage request, out string saved)
        {
            saved = null;
            if (HasPendingEconomyWrite) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0062)); return false; }
            try
            {
                long created = _economyUtcMs();
                if (created <= 0) throw new InvalidDataException();
                saved = string.Join(":", "G1", PlayerId.ToString(CultureInfo.InvariantCulture),
                    Info.GuildId.ToString(CultureInfo.InvariantCulture), created.ToString(CultureInfo.InvariantCulture),
                    method.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(request.ToByteArray()));
                _economyRecovery.Save(PlayerId, saved);
                return true;
            }
            catch (Exception) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0063)); return false; }
        }

        private bool OwnsEconomyRequest(string saved, bool recovering)
        {
            if (_economyRecovery != null && _economyRecovery.Load(PlayerId) == saved)
            {
                // 权威读取可能在网络里停很久，真正重发前再检查一次安全时限。
                var fields = saved.Split(':');
                bool clockBehind = true;
                if (fields.Length == 6 && long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out long created)
                    && WithinReplayWindow(created, out clockBehind)) return true;
                // 这一句也算作废前的那次提示:玩家紧接着再点「恢复原请求」即作废(见 RecoverEconomyRequest)。
                WarnStaleEconomyRequest(saved, clockBehind, recovering);
                return false;
            }
            RejectEconomyRecovery(UiText.Get(UiTextIds.GAME_GUILD_0064), recovering);
            return false;
        }

        /// <summary>
        /// 记录时刻距今是否仍在 EconomyReplayWindowMs 内(服务端去重记录最短保留七天,窗口留了一天余量)。
        /// clockBehind:本机时钟早于记录时刻,或记录时刻无效 —— 无从判断已过去多久,同样不能重发。
        /// </summary>
        private bool WithinReplayWindow(long created, out bool clockBehind)
        {
            long now = _economyUtcMs();
            clockBehind = created <= 0 || now < created;
            return !clockBehind && now - created < EconomyReplayWindowMs;
        }

        private const long DayMs = 24L * 60 * 60 * 1000;

        // 已警告过的那条超期记录;只在状态栏仍显示那句警告时,再点一次才作废(见 RecoverEconomyRequest)。
        private string _staleEconomyRecord;
        // 损坏文本可能只剩同一个占位串，确认必须绑定该次读取的原始文件字节。
        private DurableRequestFileStore.Snapshot _corruptEconomyRecord;
        // 当前这句作废警告(损坏或超窗)写出的时刻,单调时钟。只在写出警告时记;恢复结论沿用把同一句警告放回状态栏时不重记。
        private long _economyWarningShownAtMs;

        /// <summary>
        /// 警告写出后是否已满 EconomyRetireConfirmDelayMs。不满时这一击不算确认:不作废、不发包、不重新计时、不改状态栏,
        /// 满了之后的下一击照常确认。
        /// </summary>
        private bool RetireConfirmDelayElapsed() => _monotonicMs() - _economyWarningShownAtMs >= EconomyRetireConfirmDelayMs;

        private static string CorruptEconomyWarning => UiText.Get(UiTextIds.GAME_GUILD_0317);

        // 确认作废的这一击发现槽位已换成别的记录(05-economy.md §5.44.2):只提示变化,下一次由玩家主动恢复。
        // 不能说成存储故障 —— 玩家照着"重新确认"再点,下一击恢复的是换进来的那条新请求。
        private static string EconomyRecordChangedText => UiText.Get(UiTextIds.GAME_GUILD_0065);

        private void RecoverCorruptEconomyRequest(DurableRequestFileStore.Snapshot snapshot)
        {
            _staleEconomyRecord = null;
            if (_corruptEconomyRecord == null || !_corruptEconomyRecord.Matches(snapshot) || Status != CorruptEconomyWarning)
            {
                _corruptEconomyRecord = snapshot;
                _economyWarningShownAtMs = _monotonicMs();
                Reject(CorruptEconomyWarning);
                return;
            }
            if (!RetireConfirmDelayElapsed()) return;

            _corruptEconomyRecord = null;
            try { _economyRecovery.ClearSnapshot(PlayerId, snapshot); }
            // 读完快照到持锁复核之间,另一个守 .lock 协议的写者换掉了槽位:存储按契约抛 InvalidOperationException。
            catch (InvalidOperationException) { Reject(EconomyRecordChangedText); return; }
            catch (Exception) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0066)); return; }
            // 损坏头没有可信的原方法，只读刷新帮会；旧经济页留给窗口进页时重新读取(停在本页时当场补拉,那一发沿用作废结论)。
            ClearEconomy();
            _economyRecoveryNotice = null;
            Refresh(UiText.Get(UiTextIds.GAME_GUILD_0067));
        }

        private static string StaleEconomyText(bool clockBehind) =>
            (clockBehind
                ? UiText.Get(UiTextIds.GAME_GUILD_0068)
                : UiText.Get(UiTextIds.GAME_GUILD_0069) + EconomyReplayWindowMs / DayMs + UiText.Get(UiTextIds.GAME_GUILD_0070))
            + UiText.Get(UiTextIds.GAME_GUILD_0071);

        private void WarnStaleEconomyRequest(string saved, bool clockBehind, bool recovering = false)
        {
            _corruptEconomyRecord = null;
            _staleEconomyRecord = saved;
            _economyWarningShownAtMs = _monotonicMs();
            RejectEconomyRecovery(StaleEconomyText(clockBehind), recovering);
        }

        /// <summary>
        /// 玩家看过警告后确认作废超期记录:只清本机记录并带着结论重拉本页,不重发原请求,也不换新键替它重发
        /// (05-economy.md §5.44)。此后的捐献 / 兑换是玩家的新意图、新键。
        /// 不在帮时没有本页可拉,只写结论。
        /// </summary>
        private void RetireStaleEconomyRequest(string saved, uint method)
        {
            _staleEconomyRecord = null;
            try { _economyRecovery.Clear(PlayerId, saved); }
            // 同 RecoverCorruptEconomyRequest:按原内容 CAS 删除时发现已换成别的记录。
            catch (InvalidOperationException) { Reject(EconomyRecordChangedText); return; }
            catch (Exception) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0072)); return; }
            string retired = UiText.Get(UiTextIds.GAME_GUILD_0073);
            if (Info == null) Reject(retired);
            else if (method == MessageIds.DonateToGuild) RefreshDonations(retired);
            else RefreshShop(retired);
        }

        /// <summary>这个结局动过玩家的背包或货币(界面要重拉背包)。</summary>
        private static bool SettledWithAssets(GuildAssetOrderStatus status) =>
            status == GuildAssetOrderStatus.Applied || status == GuildAssetOrderStatus.AppliedPartial;

        private static string EconomyLeftGuildText => UiText.Get(UiTextIds.GAME_GUILD_0074);

        /// <summary>
        /// 恢复时预读的 GetPlayerGuild 说本人已不在发起时的帮会(不在任何帮,或已在别的帮):这份回包讲的是原帮会那一笔,
        /// 记录已由 ConfirmEconomyReply 作废,这里只写结论 —— 不拿它改现帮会的快照,也不重拉本页(本页属于现帮会,或根本没有);
        /// 也不排 Refresh:预读刚落定,那一发只会把结论盖成"尚未加入帮会 / 帮会信息已更新"。
        /// 结论登记成恢复结论:换帮后窗口停在本页的自动补拉沿用它一次;不在帮时随后排的本人申请列表读取本来就放回读取前的文案。
        /// resultText 非空 = 服务端按 client_request_id 回放了原订单视图(首发其实已提交)。
        /// 发起时的帮会就是当前帮会(平常的捐献 / 兑换都是)时返回 false,走原流程。
        /// </summary>
        private bool ConcludedOutsideOriginalGuild(ulong expectedGuildId, TipInfoMessage tip, string resultText, bool assetsChanged)
        {
            if (Info != null && Info.GuildId == expectedGuildId) return false;
            if (resultText != null) Status = resultText + UiText.Get(UiTextIds.GAME_GUILD_0075);
            else if (IsTip(tip, guild_error.KGuildNotInGuild)) Status = EconomyLeftGuildText;
            else if (!Accept(tip) && IsTip(tip, common_error.KInvalidParameter)) Status = EconomyKeyConflictText;
            _economyRecoveryNotice = Status;
            if (assetsChanged) AssetsChanged?.Invoke();
            return true;
        }

        private static bool ValidOrderStatus(GuildAssetOrderStatus status) =>
            (uint)status >= (uint)GuildAssetOrderStatus.Pending && (uint)status <= (uint)GuildAssetOrderStatus.AppliedPartial;

        // Reject 会同步通知窗口并触发本页补拉,恢复文案必须在通知前登记,不能等 Reject 返回后再取 Status。
        private void RejectEconomyRecovery(string message, bool recovering)
        {
            if (Busy) return;
            if (recovering) _economyRecoveryNotice = message;
            Reject(message);
        }

        private bool ConfirmEconomyReply(string saved, TipInfoMessage error, bool validView, bool recovering)
        {
            uint tip = error?.Id ?? 0;
            // 有合法订单视图即已绑定原键；空成功、服务故障及繁忙均不能证明首次执行结果。
            if (!validView && (tip == 0 || tip == (uint)guild_error.KGuildBusyRetry || TipFaults.IsFault(tip)))
            {
                RejectEconomyRecovery((tip == 0 ? UiText.Get(UiTextIds.GAME_GUILD_0076) : TipText(error)) + UiText.Get(UiTextIds.GAME_GUILD_0077), recovering);
                return false;
            }
            try { _economyRecovery.Clear(PlayerId, saved); }
            // 回包到达前,另一个守 .lock 协议的进程已把槽位换成别的记录(多半已确认过这一单、又发了新请求):这份回包管不到它。
            // 不能说成本机故障叫玩家「恢复查账」—— 那一击恢复的是换进来的新请求。同作废确认里的替换,只提示变化。
            catch (InvalidOperationException) { RejectEconomyRecovery(EconomyRecordChangedText, recovering); return false; }
            catch (Exception) { RejectEconomyRecovery(UiText.Get(UiTextIds.GAME_GUILD_0078), recovering); return false; }
            return true;
        }

        private static string EconomyKeyConflictText => UiText.Get(UiTextIds.GAME_GUILD_0079);

        /// <summary>
        /// 捐献 / 兑换被业务拒绝之后(拒绝文案已由 AcceptWrite 写好,原键已由 ConfirmEconomyReply 作废):
        /// 本页快照已知过时就带着这条文案重拉一次。直接重拉(Busy 已复位),不走 DrainQueued —— 那一发不带文案,
        /// 会把拒绝原因盖成"捐献信息已更新 / 帮会商店已更新",看着像成功了。
        /// - 未决指令过多 / 资产通道关闭(KGuildAssetPending):待结算列表多半已经过时。
        /// - 1005(kInvalidParameter):服务端说这个键已绑定另一笔请求(客户端复用了键),或去重记录指向的指令已清理
        ///   (05-economy.md 顶部「客户端幂等键」)。它是业务拒绝而非故障,原键不再重发;刷新后由玩家重新操作,那是新意图、新键。
        /// recovering:恢复重发被拒时这句就是恢复结论,先登记再重拉(带文案的这一发不取它,留给之后对另一页的补拉)。
        /// </summary>
        private void AfterEconomyReject(TipInfoMessage tip, bool pageLoaded, Action<string> reloadKeepingStatus, bool recovering)
        {
            bool keyConflict = IsTip(tip, common_error.KInvalidParameter);
            if (keyConflict) Status = EconomyKeyConflictText;
            if (recovering) _economyRecoveryNotice = Status;
            if (pageLoaded && (keyConflict || IsTip(tip, guild_error.KGuildAssetPending))) reloadKeepingStatus(Status);
        }

        /// <summary>
        /// 重连后先读一次本人帮会，再用原字节和原请求号恢复；不生成第二次扣款。
        /// 超出安全恢复期的记录不重发:第一次点只给警告,玩家看着这句警告再点一次才作废(RetireStaleEconomyRequest)。
        /// </summary>
        public void RecoverEconomyRequest()
        {
            if (!EconomyReady()) return;
            DurableRequestFileStore.Snapshot snapshot;
            try { snapshot = _economyRecovery.ReadSnapshot(PlayerId); }
            catch (Exception)
            {
                _staleEconomyRecord = null; _corruptEconomyRecord = null;
                Reject(UiText.Get(UiTextIds.GAME_GUILD_0080));
                return;
            }
            if (snapshot == null)
            {
                _staleEconomyRecord = null; _corruptEconomyRecord = null;
                Reject(UiText.Get(UiTextIds.GAME_GUILD_0081));
                return;
            }
            string saved = snapshot.Value;
            // 这次点击可能是在确认旧记录的作废；槽位换成合法新请求也不能借此自动重发。
            bool confirmationChanged = (_corruptEconomyRecord != null && !_corruptEconomyRecord.Matches(snapshot))
                || (_staleEconomyRecord != null && _staleEconomyRecord != saved);
            IMessage request = null;
            uint method;
            ulong guild;
            bool replayable, clockBehind;
            try
            {
                var fields = saved.Split(':');
                if (fields.Length != 6 || fields[0] != "G1"
                    || !ulong.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong player) || player != PlayerId
                    || !ulong.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out guild) || guild == 0
                    || !long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out long created)
                    || !uint.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out method)
                    || (method != MessageIds.DonateToGuild && method != MessageIds.BuyGuildShopGoods)) throw new InvalidDataException();
                replayable = WithinReplayWindow(created, out clockBehind);
                if (replayable)
                {
                    byte[] bytes = Convert.FromBase64String(fields[5]);
                    if (method == MessageIds.DonateToGuild)
                    {
                        var donation = DonateToGuildRequest.Parser.ParseFrom(bytes);
                        if (donation.ClientRequestId == 0 || donation.DonateId == 0 || donation.ExpectedGuildId != guild) throw new InvalidDataException();
                        request = donation;
                    }
                    else if (method == MessageIds.BuyGuildShopGoods)
                    {
                        var order = BuyGuildShopGoodsRequest.Parser.ParseFrom(bytes);
                        if (order.ClientRequestId == 0 || order.GoodsId == 0 || order.Count == 0 || order.ExpectedGuildId != guild) throw new InvalidDataException();
                        request = order;
                    }
                    else throw new InvalidDataException();
                }
            }
            catch (Exception) { RecoverCorruptEconomyRequest(snapshot); return; }

            _corruptEconomyRecord = null;
            if (!replayable)
            {
                // 状态栏仍是这条记录的那句警告 = 玩家看着警告又点了一次,即确认作废;否则(首次、换过文案、重连过)先警告。
                // 警告写出不满 1 秒的那一击(连点的第二下)不算确认,什么都不改。
                if (_staleEconomyRecord == saved && Status == StaleEconomyText(clockBehind))
                {
                    if (RetireConfirmDelayElapsed()) RetireStaleEconomyRequest(saved, method);
                }
                else WarnStaleEconomyRequest(saved, clockBehind);
                return;
            }

            _staleEconomyRecord = null;
            if (confirmationChanged)
            {
                Reject(EconomyRecordChangedText);
                return;
            }
            Request(MessageIds.GetPlayerGuild, new GetPlayerGuildRequest { PlayerId = PlayerId },
                GetPlayerGuildResponse.Parser, response =>
                {
                    // 不在任何帮、已在别的帮也照原字节重发,不在客户端拦:服务端以 expected_guild_id 设栏(Go economy_logic.go 的
                    // donateOnce / buyOnce 与 Java GuildEconomyService 同形)—— 先按 client_request_id 回放已提交的原视图,未提交且
                    // 已不在原帮的回 kGuildNotInGuild、不写入,提交事务也只锁原帮会的成员行,落不到现帮会。两种回包都经
                    // ConfirmEconomyReply 作废记录;在这里拦下,记录就永远清不掉,本角色再也不能捐献 / 兑换。
                    if (response.ErrorMessage?.Id == (uint)guild_error.KGuildNotInGuild) ApplyNotInGuild();
                    else
                    {
                        if (!AcceptWrite(response.ErrorMessage)) return;
                        if (!IsValidGuild(response.Guild) || !Apply(response.Guild)) return;
                    }
                    if (method == MessageIds.DonateToGuild) SendDonation((DonateToGuildRequest)request, saved, recovering: true);
                    else SendShopOrder((BuyGuildShopGoodsRequest)request, saved, recovering: true);
                });
        }

        // ── 活动:灯会 / 团圆(B6a)、同道历练的建房与应答(B6b)────────────────────
        // 与经济页一样,"物品待发放"不是错误:背包满时奖励保持待发放、腾出空间后自动到账,
        // 服务端用视图字段(my_pending_reward_count 等)表达,error_message 只放真正的拒绝。
        // 历练是邀请确认制:StartTrial 只建一个待确认的房间,名单里的人各自 RespondTrialInvite,全员同意的那一下才开战;
        // 房间的状态(等待 / 开战中 / 已开战 / 已解散及原因)全在历练视图的 trial_lobby 里,客户端只照着显示。

        /// <summary>
        /// 请求重拉活动视图。只置标志:帮会只有一个在途请求位,打开窗口时那一发 GetPlayerGuild 多半还在路上,
        /// 这里直接发会被 Busy 丢掉、页面停在"正在读取";排队后由 DrainQueued 在空闲的那一帧发出。
        /// </summary>
        public void QueueActivities()
        {
            if (Info == null || ActivitiesQueued) return;
            ActivitiesQueued = true; Changed?.Invoke();
        }

        /// <summary>界面已响应邀请推送(打开了活动页),清掉标志。</summary>
        public void ConsumeTrialInvite() => ClearTrialInvite();

        /// <summary>
        /// 一场战斗刚结束(界面层按战斗层的显隐判断,见 GuildUiRoot)。快照里若有在途的历练 —— 房间还没解散,或本人有
        /// 进行中的历练对局 —— 它多半就是刚打完的这一场:结算推送至多一次、可能丢,结算本身也可能晚于战斗结束
        /// (走 Kafka)。标记过时,下次进活动页自动重拉一次。快照里没有在途历练时什么也不做,普通战斗不白拉。
        /// 帮会不注册战斗的推送:一个 message id 只有一个处理器,注册就会顶掉战斗模块自己的。
        /// </summary>
        public void NoteBattleEnded()
        {
            GuildActivityView trial = FindTrial();
            if (trial == null) return;
            GuildTrialLobbyView lobby = trial.TrialLobby;
            bool lobbyAlive = lobby != null && (lobby.State == GuildTrialLobbyState.Pending
                || lobby.State == GuildTrialLobbyState.Launching || lobby.State == GuildTrialLobbyState.Launched);
            if (trial.MyTrialBattleId != 0 || lobbyAlive) _activitiesStale = true;
        }

        public void RefreshActivities() => RefreshActivities(null);

        /// <summary>keepStatus 非空时本次回包只换数据不换文案(拒绝原因要活过这次重拉,做法同 RefreshDonations)。</summary>
        private void RefreshActivities(string keepStatus)
        {
            if (Info == null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0082)); return; }
            // 状态栏还停在上一次活动写操作的结果上:这一发沿用它(见 _activityResult)。调用方自己带了文案的不算沿用,
            // 那一次留给它后面紧跟着的排队重拉(带文案的那一发还在路上时来了推送)。
            bool carried = keepStatus == null && _activityResult != null && Status == _activityResult;
            if (carried) keepStatus = _activityResult;
            // 恢复结论之后的那一发(预读换帮清空了活动快照,窗口停在活动页排的重拉)同样沿用结论一次,见 _economyRecoveryNotice。
            string recoveryNotice = keepStatus == null ? TakeRecoveryNotice() : null;
            // 同 Refresh:被 Busy / 隔离 / 未就绪挡掉时代次不变,把排队标志放回去,下一帧再发。
            int before = _generation;
            bool queued = ActivitiesQueued;
            ActivitiesQueued = false;
            Request(MessageIds.GetGuildActivities, new GetGuildActivitiesRequest(),
                GetGuildActivitiesResponse.Parser, response =>
                {
                    string kept = keepStatus ?? KeptRecoveryNotice(recoveryNotice);
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    Activities = response; _activitiesStale = false;
                    CompleteSyncRead();
                    // 锚跟着这份快照走:回包没带 server_time_ms 就清零(不按时间判过期),不沿用上一份的。
                    _activityServerMs = 0; _activityAnchorMs = 0;
                    for (int i = 0; i < response.Activities.Count; i++)
                        if (AnchorActivityClock(response.Activities[i])) break; // 同一次回包里各视图的 server_time_ms 相同
                    // 有在途的历练时默认文案就写它的状态(谁邀请、几人已同意、为什么解散):这类变化都是别人的操作经推送触发的重拉
                    // 带回来的,状态栏是唯一写得下完整原因(带人名)的地方,卡片上只有一行短结论(GuildWindow.TrialLine)。
                    Status = kept ?? TrialStatusText(FindTrial()) ?? UiText.Get(UiTextIds.GAME_GUILD_0083);
                }, GuildSyncRead.Activities);
            if (_generation == before) ActivitiesQueued = queued;
            else if (carried) _activityResult = null; // 真发出去了才算用掉这一次
        }

        private static string StaleActivityText => UiText.Get(UiTextIds.GAME_GUILD_0084);

        /// <summary>元宵灯会:点一次灯。今日次数、档期、帮会等级、入帮时长都由服务端在事务里判,本地不预拦。</summary>
        public void LightLantern(uint activityId)
        {
            if (activityId == 0) { Reject(StaleActivityText); return; }
            ActivityWrite(MessageIds.LightGuildLantern, new LightGuildLanternRequest { ActivityId = activityId },
                LightGuildLanternResponse.Parser, response => response.ErrorMessage, response => response.Activity,
                UiText.Get(UiTextIds.GAME_GUILD_0085), guildChanged: true);
        }

        /// <summary>中秋团圆:领一次团圆礼(帮贡 + 物品)。在线人数由服务端在领奖那一刻数。</summary>
        public void ClaimReunion(uint activityId)
        {
            if (activityId == 0) { Reject(StaleActivityText); return; }
            ActivityWrite(MessageIds.ClaimGuildReunion, new ClaimGuildReunionRequest { ActivityId = activityId },
                ClaimGuildReunionResponse.Parser, response => response.ErrorMessage, response => response.Activity,
                UiText.Get(UiTextIds.GAME_GUILD_0086), guildChanged: true);
        }

        /// <summary>
        /// 同道历练:建一个邀请房间(不直接开战)。members 是整支队伍,自己必须在首位(服务端也会把发起人挪到首位),
        /// 人数按视图里的 team_size_min / max(含发起人)。这里只挡"明显发不出去"的名单 —— 没有历练视图、不含自己、
        /// 人数越界、有重复或 0;在不在线、是不是本帮、入帮时长、有没有在别的房间里,都由服务端核对并指名道姓地回原因。
        /// 副本由配表定(视图的 dungeon_id),请求里没有"难度"这一项。
        /// </summary>
        public void StartTrial(uint activityId, IReadOnlyList<ulong> members)
        {
            GuildActivityView view = FindActivity(activityId);
            if (view == null || view.Type != GuildActivityType.Trial) { Reject(StaleActivityText); return; }
            if (!IsTrialRoster(members, view)) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0087)); return; }
            var request = new StartGuildTrialRequest { ActivityId = activityId };
            for (int i = 0; i < members.Count; i++) request.MemberPlayerIds.Add(members[i]);
            PrepareTrialNetwork(()=>ActivityWrite(MessageIds.StartGuildTrial, request, StartGuildTrialResponse.Parser,
                response => response.ErrorMessage, response => response.Activity,
                UiText.Get(UiTextIds.GAME_GUILD_0088), guildChanged: false));
        }

        private bool IsTrialRoster(IReadOnlyList<ulong> members, GuildActivityView view)
        {
            if (members == null || members.Count == 0 || members[0] != PlayerId) return false;
            if ((uint)members.Count < view.TeamSizeMin || (uint)members.Count > view.TeamSizeMax) return false;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] == 0) return false;
                for (int j = 0; j < i; j++) if (members[j] == members[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// 同道历练:应答一个邀请房间。被邀请人 accept = true 同意、false 婉拒;发起人 accept = false 即取消房间。
        /// 任何一人婉拒或发起人取消,房间就解散。lobbyId 由界面传入当时看到的那个房间(确认框打开时锁定),
        /// 不取"现在视图里的房间":弹窗开着时房间可能已经换了一个,不能替玩家应答他没看过的邀请。
        /// </summary>
        public void RespondTrialInvite(ulong lobbyId, bool accept)
        {
            if (lobbyId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0089)); return; }
            GuildTrialLobbyView lobby = FindTrial()?.TrialLobby;
            bool cancel = !accept && lobby != null && lobby.LobbyId == lobbyId && lobby.InitiatorPlayerId == PlayerId;
            string notice = accept ? UiText.Get(UiTextIds.GAME_GUILD_0090) : cancel ? UiText.Get(UiTextIds.GAME_GUILD_0091) : UiText.Get(UiTextIds.GAME_GUILD_0092);
            // 成功提示一律看回包里的房间,不按发请求那一刻的快照下结论。同意之后是"还在等别人"还是"全员到齐、已开战";
            // 婉拒 / 取消也不止一种结果:房间可能在这一下之前就已经不等人了(见 DeclinedTrialText)。
            Func<GuildActivityView, string> noticeOf;
            if (accept) noticeOf = view => AcceptedTrialText(view.TrialLobby, lobbyId);
            else noticeOf = view => DeclinedTrialText(view, lobbyId);
            Action send=()=>ActivityWrite(MessageIds.RespondGuildTrialInvite, new RespondGuildTrialInviteRequest { LobbyId = lobbyId, Accept = accept },
                RespondGuildTrialInviteResponse.Parser, response => response.ErrorMessage, response => response.Activity,
                notice, guildChanged: false, noticeOf: noticeOf);
            if(accept)PrepareTrialNetwork(send);else send();
        }

        // 发起者和每位同意者都先提交本人可信 RTT，不依赖曾进入排队页或加入普通队伍。
        private void PrepareTrialNetwork(Action send)
        {
            if(PrepareMatchNetwork==null){send();return;}
            int generation=_generation;ulong player=PlayerId;object connection=_connectionIdentity();
            bool Current()=>!_disposed&&generation==_generation&&player==PlayerId&&_net.IsReady&&ReferenceEquals(connection,_connectionIdentity());
            PrepareMatchNetwork(()=>{if(Current())send();},error=>{if(Current())Reject(error);});
        }

        /// <summary>同意成功后的提示;回包里没有这个房间(或状态不认识)时返回 null,由调用方回落到固定提示。</summary>
        private string AcceptedTrialText(GuildTrialLobbyView lobby, ulong lobbyId)
        {
            if (lobby == null || lobby.LobbyId != lobbyId) return null;
            switch (lobby.State)
            {
                case GuildTrialLobbyState.Pending:
                    return UiText.Format(UiTextIds.GAME_GUILD_0093, lobby.AcceptedPlayerIds.Count, lobby.MemberPlayerIds.Count);
                case GuildTrialLobbyState.Launching:
                case GuildTrialLobbyState.Launched:
                    return UiText.Get(UiTextIds.GAME_GUILD_0094);
                // 本人早就同意过、房间却已解散(别人婉拒 / 超时):服务端仍按成功回视图,提示写解散原因而不是"已同意"。
                case GuildTrialLobbyState.Ended: return LobbyEndText(lobby);
                default: return null;
            }
        }

        /// <summary>
        /// 婉拒 / 取消成功后的提示;返回 null = 用固定提示("已婉拒 / 已取消"):回包里的房间确实是本人这一下解散的,
        /// 或回包没带回这个房间(无从判断)。
        /// 服务端对"本人早已同意、房间却已不在等待确认"的应答不看 accept,一律按成功回视图(06 §6.25 表的 -3 行);
        /// 发起人建房即同意,所以他的"取消邀请"总走得到这一支 —— 最后一票刚到、正在开战或已开战(开战完成后才给他推送,
        /// 这段时间按钮还是"取消邀请"),或者别人先一步婉拒、邀请已过期、开战失败。这时房间不是被这一下解散的:
        /// 提示写房间的实际状态(与随后那一发重拉的默认文案同一句),不说"已取消",玩家不会一边读着"已取消"一边被拉进战斗。
        /// </summary>
        private string DeclinedTrialText(GuildActivityView view, ulong lobbyId)
        {
            GuildTrialLobbyView lobby = view.TrialLobby;
            if (lobby == null || lobby.LobbyId != lobbyId) return null;
            bool endedByMe = lobby.State == GuildTrialLobbyState.Ended
                && lobby.EndTipId == (uint)guild_error.KGuildTrialInviteDeclined
                && lobby.EndParameters.Count > 0 && TryPlayerId(lobby.EndParameters[0], out ulong who) && who == PlayerId;
            return endedByMe ? null : TrialStatusText(view);
        }

        /// <summary>
        /// 活动写操作的公共流程(点灯、领团圆礼、历练建房与应答)。四个写 RPC 的回包同形:
        /// error_message + 本活动提交后的视图。调用方先做各自的本地校验,再把请求交过来。
        ///
        /// guildChanged = 这次写操作当场发了帮贡 / 资金 / 物品(点灯、领奖为 true;历练建房与应答只动邀请房间,为 false)。
        /// 为 true 时:成功只回本活动的视图(proto:帮贡、资金变了由客户端再拉 GetPlayerGuild),所以把提示存进
        /// _writeNotice 并排队 Refresh —— **不在回调里连发第二个请求**,由下一帧的 DrainQueued 发出,回包后提示落回状态栏。
        ///
        /// 结果文案的去留:拒绝原因、点灯 / 领奖的成功提示记进 _activityResult,紧随其后的那一发活动视图重拉沿用它一次。
        /// 历练的成功提示**不**沿用:它后面的重拉都是别人的操作(同意 / 婉拒 / 开战)带来的,沿用就会让"邀请已发出"
        /// 盖住"某某婉拒了邀请";那几发重拉的默认文案本来就按房间状态写(RefreshActivities / TrialStatusText)。
        ///
        /// noticeOf 非空时成功提示由回包里的视图决定(返回 null 则用 notice)。
        /// </summary>
        private void ActivityWrite<T>(uint messageId, IMessage request, MessageParser<T> parser,
            Func<T, TipInfoMessage> tipOf, Func<T, GuildActivityView> viewOf, string notice, bool guildChanged,
            Func<GuildActivityView, string> noticeOf = null) where T : IMessage<T>
        {
            if (Info == null) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0082)); return; }
            Request(messageId, request, parser, response =>
            {
                TipInfoMessage tip = tipOf(response);
                GuildActivityView view = viewOf(response);
                // 拒绝时服务端也可能带回视图(历练开战失败:房间已解散,原因在视图里),先应用再看 tip。
                bool replaced = ReplaceActivity(view);
                if (!AcceptWrite(tip))
                {
                    // 这次拒绝正是房间解散的原因(全员同意后开战失败):状态栏写成与其他成员看到的同一句(带"未能开战"的前因)。
                    GuildTrialLobbyView ended = replaced ? view.TrialLobby : null;
                    if (ended != null && ended.State == GuildTrialLobbyState.Ended && ended.EndTipId == tip.Id) Status = LobbyEndText(ended);
                    _activityResult = Status;
                    // 名单里有人已离线 / 已不在帮会:成员快照过时了(在线状态没有推送,活动页的刷新键也只刷活动视图)。
                    // 补拉一次帮会快照,选人框才不会再把他列出来;拒绝原因经 _writeNotice 活过那一发。
                    if (IsStaleRosterTip(tip)) { _writeNotice = Status; RefreshQueued = true; }
                    // 被拒又没带回视图,多半说明本页已过时(今日已参与、档期已过、人数变了、房间没了):带着拒绝文案直接重拉一次
                    // (Busy 已复位),不走排队 —— 那一发不带文案,会把拒绝原因盖成"帮会活动已更新"。
                    // 已不在帮会的不必拉:AcceptWrite 已排了 Refresh,活动快照随 NotInGuild 一起清掉。
                    if (!replaced && Activities != null && !IsTip(tip, guild_error.KGuildNotInGuild)) RefreshActivities(Status);
                    return;
                }
                string text = (noticeOf != null && view != null ? noticeOf(view) : null) ?? notice;
                Status = text; _activityResult = guildChanged ? text : null;
                if (guildChanged)
                {
                    // 有物品的奖励可能已同步进包(进不了包的稍后由 DELIVERY_DONE 推送再触发一次)。
                    // 没带回视图时不知道有没有物品,按有处理:多拉一次背包无害,漏拉则背包一直是旧的(scene 没有背包推送)。
                    if (view == null || view.RewardItems.Count > 0) AssetsChanged?.Invoke();
                    _writeNotice = text; RefreshQueued = true;
                }
                // 成功却没带回本活动的视图(服务端提交后重建视图失败,写已生效):本页带着提示重拉一次,
                // 否则按钮还停在"可点"。这是少见的兜底路径,所以直接发而不排队(排队那一发不带文案)。
                if (!replaced && Activities != null) RefreshActivities(text);
            });
        }

        /// <summary>历练名单被拒,且原因说明本地成员快照过时(有人已离线 / 已不在帮会)。</summary>
        private static bool IsStaleRosterTip(TipInfoMessage tip)
        {
            if (!IsTip(tip, guild_error.KGuildTrialTeamInvalid)) return false;
            string reason = Parameter(tip, 0);
            return reason == "offline" || reason == "not_member";
        }

        private GuildActivityView FindActivity(uint activityId)
        {
            if (Activities != null && activityId != 0)
                for (int i = 0; i < Activities.Activities.Count; i++)
                    if (Activities.Activities[i].ActivityId == activityId) return Activities.Activities[i];
            return null;
        }

        /// <summary>同道历练的视图(每种类型至多一条);没有快照或服务端没下发历练时为 null。</summary>
        private GuildActivityView FindTrial()
        {
            if (Activities != null)
                for (int i = 0; i < Activities.Activities.Count; i++)
                    if (Activities.Activities[i].Type == GuildActivityType.Trial) return Activities.Activities[i];
            return null;
        }

        /// <summary>就地换掉同一活动的视图;返回 false = 没有视图,或本地列表里没有这一条。</summary>
        private bool ReplaceActivity(GuildActivityView view)
        {
            if (Activities == null || view == null) return false;
            for (int i = 0; i < Activities.Activities.Count; i++)
                if (Activities.Activities[i].ActivityId == view.ActivityId)
                {
                    Activities.Activities[i] = view;
                    AnchorActivityClock(view);
                    return true;
                }
            return false;
        }

        /// <summary>用一份视图校准服务端时钟的锚;视图没带 server_time_ms(样例 / 测试替身)则不动,返回 false。</summary>
        private bool AnchorActivityClock(GuildActivityView view)
        {
            if (view.ServerTimeMs == 0) return false;
            _activityServerMs = view.ServerTimeMs; _activityAnchorMs = _monotonicMs();
            return true;
        }

        private bool HasPendingActivityReward()
        {
            if (Activities != null)
                for (int i = 0; i < Activities.Activities.Count; i++)
                    if (Activities.Activities[i].MyPendingRewardCount > 0) return true;
            return false;
        }

        /// <summary>金额千分位。固定用不变区域:系统区域是德语等时 N0 会出 "12.000",与服务端文案、测试都对不上。</summary>
        public static string FormatAmount(ulong value) => value.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>资产通道原因码的中文(待结算的暂时原因,或拒绝原因)。窗口与状态栏共用。</summary>
        public static string AssetReasonText(uint reasonTipId) => reasonTipId switch
        {
            0 => UiText.Get(UiTextIds.GAME_GUILD_0095),
            GuildAssetReasons.CurrencyInsufficient => UiText.Get(UiTextIds.GAME_GUILD_0096),
            GuildAssetReasons.BagFull => UiText.Get(UiTextIds.GAME_GUILD_0097),
            GuildAssetReasons.InBattle => UiText.Get(UiTextIds.GAME_GUILD_0098),
            GuildAssetReasons.Frozen => UiText.Get(UiTextIds.GAME_GUILD_0099),
            GuildAssetReasons.InvalidBundle => UiText.Get(UiTextIds.GAME_ATTRIBUTE_0005),
            GuildAssetReasons.Blocked => UiText.Get(UiTextIds.GAME_GUILD_0100),
            GuildAssetReasons.PlayerNotHere => UiText.Get(UiTextIds.GAME_GUILD_0101),
            GuildAssetReasons.PartialApplied => UiText.Get(UiTextIds.GAME_GUILD_0102),
            GuildAssetReasons.AuthFailed => UiText.Get(UiTextIds.GAME_ATTRIBUTE_0009),
            _ => UiText.Get(UiTextIds.GAME_GUILD_0103),
        };

        /// <summary>
        /// 结算中捐献的原因(状态栏的"N 笔捐献结算中：…"与捐献页页脚共用)。余额不足(27000)而结果尚未落盘时,
        /// 这笔多半以"未成功"收尾:写"正在确认结算结果"(同 §5.4 与 Donate 回调),不许诺入账。
        /// </summary>
        public static string DonationPendingReasonText(uint reasonTipId) =>
            reasonTipId == GuildAssetReasons.CurrencyInsufficient ? UiText.Get(UiTextIds.GAME_GUILD_0047) : AssetReasonText(reasonTipId);

        /// <summary>一笔捐献的结果文案;null = 已结算但已滑出"最近结果"窗口。</summary>
        public static string DonationResultText(GuildDonationView view)
        {
            if (view == null) return UiText.Get(UiTextIds.GAME_GUILD_0104);
            switch (view.Status)
            {
                case GuildAssetOrderStatus.Applied:
                    return UiText.Get(UiTextIds.GAME_GUILD_0105) + view.ContributionGain + UiText.Get(UiTextIds.GAME_GUILD_0046) + FormatAmount(view.FundsGain);
                case GuildAssetOrderStatus.Rejected: return UiText.Get(UiTextIds.GAME_GUILD_0106) + AssetReasonText(view.ReasonTipId);
                case GuildAssetOrderStatus.Aborted: return UiText.Get(UiTextIds.GAME_GUILD_0107);
                case GuildAssetOrderStatus.AppliedPartial: return UiText.Get(UiTextIds.GAME_GUILD_0108);
                case GuildAssetOrderStatus.Pending: return UiText.Get(UiTextIds.GAME_GUILD_0048) + AssetReasonText(view.ReasonTipId);
                default: return UiText.Get(UiTextIds.GAME_GUILD_0104);
            }
        }

        /// <summary>一单兑换的结果文案;null = 已结算但已滑出"最近结果"窗口。</summary>
        public static string ShopResultText(GuildShopOrderView view)
        {
            if (view == null) return UiText.Get(UiTextIds.GAME_GUILD_0109);
            switch (view.Status)
            {
                case GuildAssetOrderStatus.Applied: return UiText.Get(UiTextIds.GAME_GUILD_0110);
                case GuildAssetOrderStatus.Rejected: return UiText.Get(UiTextIds.GAME_GUILD_0111) + AssetReasonText(view.ReasonTipId);
                case GuildAssetOrderStatus.Aborted: return UiText.Get(UiTextIds.GAME_GUILD_0112);
                case GuildAssetOrderStatus.AppliedPartial: return UiText.Get(UiTextIds.GAME_GUILD_0113);
                case GuildAssetOrderStatus.Pending: return UiText.Get(UiTextIds.GAME_GUILD_0114) + AssetReasonText(view.ReasonTipId);
                default: return UiText.Get(UiTextIds.GAME_GUILD_0109);
            }
        }

        private static GuildDonationView FindDonation(IEnumerable<GuildDonationView> views, ulong opId)
        {
            foreach (var view in views) if (view.OpId == opId) return view;
            return null;
        }
        private static GuildShopOrderView FindOrder(IEnumerable<GuildShopOrderView> views, ulong opId)
        {
            foreach (var view in views) if (view.OpId == opId) return view;
            return null;
        }

        // ── 内部 ────────────────────────────────────────────────────────────

        private bool CanJoin() => HasLoaded && Info == null && !Busy;
        private GuildMember FindMember(ulong playerId)
        {
            if (Info == null || playerId == 0) return null;
            foreach (var member in Info.Members) if (member.PlayerId == playerId) return member;
            return null;
        }
        private ulong MyBalance(GuildInfo info)
        {
            foreach (var member in info.Members) if (member.PlayerId == PlayerId) return member.ContributionBalance;
            return 0;
        }
        private static bool IsTip(TipInfoMessage tip, guild_error code) => tip != null && tip.Id == (uint)code;
        private static bool IsTip(TipInfoMessage tip, common_error code) => tip != null && tip.Id == (uint)code;
        /// <summary>
        /// tip 文案里已经写明“列表已刷新”;重拉会把 Status 改成“正在读取帮会…”,玩家就看不到失败原因了。
        /// 这里把 tip 文案同步保回去。**调用方必须传一个 keepStatus = true 的重拉**,否则回包到达时
        /// 还会再盖一次 —— 这个助手只能挡住同步那一次。
        /// </summary>
        private void ReloadKeepingTip(Action reload) { string tip = Status; reload(); Status = tip; }
        private static string InvalidSnapshotText => UiText.Get(UiTextIds.GAME_GUILD_0115);
        private static bool IsValidGuild(GuildInfo info) => info != null && info.GuildId != 0;
        /// <summary>落一份权威快照;返回 false = 快照无效或里面没有本人,Status 已写明原因,Info 不变。</summary>
        private bool Apply(GuildInfo info)
        {
            if (!IsValidGuild(info)) { Status = InvalidSnapshotText; return false; }
            bool mine = false;
            foreach (var member in info.Members) if (member.PlayerId == PlayerId) mine = true;
            if (!mine) { Status = UiText.Get(UiTextIds.GAME_GUILD_0116); return false; }
            // 换了帮会(含第一次入帮):上一个帮会的捐献 / 商店快照与次数作废。
            if (Info == null || Info.GuildId != info.GuildId)
            {
                ClearEconomy(); ClearActivities();
                // 邀请推送可能先于这份快照到达(帮会窗口还没开过,见 HandleGuildChanged):它正是这个帮会的,留着;
                // 别的帮会的邀请随换帮作废。
                if (_trialInviteGuildId != info.GuildId) ClearTrialInvite();
            }
            else
            {
                // 同一个帮会里等级或本人帮贡变了(本人 / 别的长老升级、捐献入账、活动奖励):两页快照里的
                // 解锁状态与可用帮贡随之过时,标记后由窗口在进页时重拉(见 _donationsStale 注释)。
                if (Info.Level != info.Level || MyBalance(Info) != MyBalance(info)) _donationsStale = _shopStale = true;
                // 活动视图里的"能不能参与"是服务端按拉取那一刻的帮会等级算的;帮贡变化不影响它。
                if (Info.Level != info.Level && Activities != null) _activitiesStale = true;
            }
            Info = info.Clone(); HasLoaded = true; Status = UiText.Get(UiTextIds.GAME_GUILD_0117);
            // 服务端在入帮时已删光本人全部申请,本地列表作废;日后退帮经 Refresh 的
            // NotInGuild 分支重新排队拉取。
            MyApplications = null;
            return true;
        }
        private bool Accept(TipInfoMessage tip)
        {
            if (tip == null || tip.Id == 0) return true;
            Status = DescribeTip(tip, FindTrial()?.TrialLobby?.InitiatorPlayerId ?? 0);
            return false;
        }

        // ── 名字与历练文案 ──────────────────────────────────────────────────

        /// <summary>
        /// 帮会里显示一个角色的唯一兜底规则:有名字显示名字,空名或纯空白回落"道友 · 编号"。
        /// 名字由服务端批量取名填入,取名失败时 fail-open 下发空名,所以兜底必须一直保留。
        /// 规则放在这一层:状态栏的历练文案(本类)与窗口(GuildWindow.MemberDisplayName,转调这里)都要用,
        /// 反过来让本类去调窗口的静态方法就成了 Game 层依赖 UI 层(90 清单 Y-08 的"只留一份规则"照旧成立)。
        /// </summary>
        public static string DisplayName(ulong playerId, string name) =>
            string.IsNullOrWhiteSpace(name) ? UiText.Get(UiTextIds.GAME_GUILD_0118) + playerId : name;

        /// <summary>按当前帮会快照显示一个成员;不在快照里(刚离帮、快照过时)同样回落"道友 · 编号"。</summary>
        public string MemberDisplayName(ulong playerId) => DisplayName(playerId, FindMember(playerId)?.Name);

        /// <summary>
        /// 带上下文的 tip 文案:历练的两个码要把参数里的角色编号换成名字(查当前帮会快照),"婉拒"还要区分是不是
        /// 发起人自己取消(initiatorId = 房间发起人,0 = 不知道)。其余码与 TipText 相同。
        /// </summary>
        private string DescribeTip(TipInfoMessage tip, ulong initiatorId)
        {
            if (tip.Id == (uint)guild_error.KGuildTrialTeamInvalid)
                return TrialReasonText(Parameter(tip, 0), TrialSubject(Parameter(tip, 1)));
            if (tip.Id == (uint)guild_error.KGuildTrialInviteDeclined) return TrialDeclinedText(Parameter(tip, 0), initiatorId);
            return TipText(tip);
        }

        /// <summary>
        /// 历练文案的主语:参数里的角色编号 → "你" 或 "名字 "(带一个空格,后面直接接谓语);
        /// 编号缺失、为 0("size""duplicate" 等与具体某人无关的原因)或根本不是数字时返回 null,由文案换成不指名的说法。
        /// </summary>
        private string TrialSubject(string idText)
        {
            if (!TryPlayerId(idText, out ulong id)) return null;
            return id == PlayerId ? UiText.Get(UiTextIds.GAME_GUILD_0119) : MemberDisplayName(id) + " ";
        }

        private static bool TryPlayerId(string text, out ulong id) =>
            ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != 0;

        /// <summary>
        /// kGuildTrialTeamInvalid 的 reason(第一个参数,服务端 06 §6.24 的全集)写成人话。subject 见 TrialSubject,
        /// null = 不知道是谁。不认识的 reason(服务端日后新增、或参数被别的分支塞了英文说明)一律落到通用说法。
        /// </summary>
        public static string TrialReasonText(string reason, string subject)
        {
            string who = string.IsNullOrEmpty(subject) ? UiText.Get(UiTextIds.GAME_GUILD_0120) : subject;
            switch (reason)
            {
                case "duplicate": return UiText.Get(UiTextIds.GAME_GUILD_0121);
                case "initiator_missing": return UiText.Get(UiTextIds.GAME_GUILD_0122);
                case "size": return UiText.Get(UiTextIds.GAME_GUILD_0123);
                case "not_member": return who + UiText.Get(UiTextIds.GAME_GUILD_0124);
                case "join_recent": return who + UiText.Get(UiTextIds.GAME_GUILD_0125);
                case "offline": return who + UiText.Get(UiTextIds.GAME_GUILD_0126);
                case "busy": return who + UiText.Get(UiTextIds.GAME_GUILD_0127);
                case "in_battle": return who + UiText.Get(UiTextIds.GAME_GUILD_0128);
                case "not_ready": return who + UiText.Get(UiTextIds.GAME_GUILD_0129);
                default: return UiText.Get(UiTextIds.GAME_GUILD_0130);
            }
        }

        private static string TrialDeclinedGenericText => UiText.Get(UiTextIds.GAME_GUILD_0131);

        /// <summary>kGuildTrialInviteDeclined 的参数是婉拒者的编号;他就是房间发起人时说"取消"。</summary>
        private string TrialDeclinedText(string idText, ulong initiatorId)
        {
            if (!TryPlayerId(idText, out ulong id)) return TrialDeclinedGenericText;
            string who = id == PlayerId ? UiText.Get(UiTextIds.GAME_GUILD_0119) : MemberDisplayName(id) + " ";
            return who + (initiatorId != 0 && id == initiatorId ? UiText.Get(UiTextIds.GAME_GUILD_0132) : UiText.Get(UiTextIds.GAME_GUILD_0133));
        }

        /// <summary>
        /// 邀请房间解散的原因(end_tip_id / end_parameters)写成一句完整的话,给状态栏用;卡片上只有一行,
        /// 写的是短结论(GuildWindow.TrialLine)。大多数码走与 Accept 相同的映射;下面几个码在"房间为什么散了"
        /// 这个语境里要换个说法:通用文案是对"我这次操作"说的(如"今日已参与,明日再来"),而这里说的往往是别人
        /// —— 次数用完的是发起人、没及时响应的是别的同道。
        /// </summary>
        public string LobbyEndText(GuildTrialLobbyView lobby)
        {
            if (lobby == null || lobby.EndTipId == 0) return UiText.Get(UiTextIds.GAME_GUILD_0134);
            switch (lobby.EndTipId)
            {
                case (uint)guild_error.KGuildTrialInviteExpired: return UiText.Get(UiTextIds.GAME_GUILD_0135);
                case (uint)guild_error.KGuildActivityAlreadyClaimed: return UiText.Get(UiTextIds.GAME_GUILD_0136);
                case (uint)guild_error.KGuildActivityNotOpen: return UiText.Get(UiTextIds.GAME_GUILD_0137);
                case (uint)guild_error.KGuildTrialServiceBusy: return UiText.Get(UiTextIds.GAME_GUILD_0138);
            }
            var tip = new TipInfoMessage { Id = lobby.EndTipId };
            for (int i = 0; i < lobby.EndParameters.Count; i++) tip.Parameters.Add(lobby.EndParameters[i]);
            string text = DescribeTip(tip, lobby.InitiatorPlayerId);
            return lobby.EndTipId == (uint)guild_error.KGuildTrialTeamInvalid ? UiText.Get(UiTextIds.GAME_GUILD_0139) + text : text;
        }

        /// <summary>
        /// 这个邀请房间是否正等着 me 应答:等待确认中、me 在名单里、不是发起人、还没同意。
        /// 窗口弹不弹邀请框、按钮写不写"响应邀请"、状态栏怎么说,都用这一个判断。
        /// </summary>
        public static bool AwaitsTrialResponse(GuildTrialLobbyView lobby, ulong me) =>
            lobby != null && lobby.State == GuildTrialLobbyState.Pending && lobby.InitiatorPlayerId != me
            && lobby.MemberPlayerIds.Contains(me) && !lobby.AcceptedPlayerIds.Contains(me);

        /// <summary>
        /// 历练在途状态的状态栏文案;没有在途的(没有进行中的对局,也没有房间)返回 null。
        /// 完全由视图推出,所以重拉多少次都是同一句或更新的一句,不存在"被后到的刷新盖掉"。
        /// </summary>
        private string TrialStatusText(GuildActivityView view)
        {
            if (view == null) return null;
            if (view.MyTrialBattleId != 0) return UiText.Get(UiTextIds.GAME_GUILD_0140);
            GuildTrialLobbyView lobby = view.TrialLobby;
            if (lobby == null) return null;
            switch (lobby.State)
            {
                case GuildTrialLobbyState.Pending:
                    if (AwaitsTrialResponse(lobby, PlayerId))
                        return MemberDisplayName(lobby.InitiatorPlayerId) + UiText.Get(UiTextIds.GAME_GUILD_0141);
                    return UiText.Format(UiTextIds.GAME_GUILD_0142, lobby.AcceptedPlayerIds.Count, lobby.MemberPlayerIds.Count);
                case GuildTrialLobbyState.Launching: return UiText.Get(UiTextIds.GAME_GUILD_0143);
                case GuildTrialLobbyState.Launched: return UiText.Get(UiTextIds.GAME_GUILD_0144);
                case GuildTrialLobbyState.Ended: return LobbyEndText(lobby);
                default: return null;
            }
        }

        /// <summary>
        /// 帮会 tip 的中文文案(唯一一份映射):状态栏经 Accept → DescribeTip 用它,邀请房间的结束原因
        /// (end_tip_id / end_parameters)经 LobbyEndText 也落到它。调用方保证 tip 非空且 Id 非 0。
        /// 带参数的码按位次取 tip.Parameters;参数缺失或不是数字(不带参数的码,服务端会塞一段英文说明当唯一参数)
        /// 时回落到不带数字的通用说法,不把英文说明拼进文案。
        /// 这是不认识成员的静态版:历练的两个码在这里不带人名,带人名的版本见 DescribeTip。
        /// </summary>
        public static string TipText(TipInfoMessage tip)
        {
            return tip.Id switch
            {
                (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_GUILD_0145),
                (uint)guild_error.KGuildAlreadyInGuild => UiText.Get(UiTextIds.GAME_GUILD_0146),
                (uint)guild_error.KGuildNotFound => UiText.Get(UiTextIds.GAME_GUILD_0147),
                (uint)guild_error.KGuildNotInGuild => UiText.Get(UiTextIds.GAME_GUILD_0148),
                (uint)guild_error.KGuildFull => UiText.Get(UiTextIds.GAME_GUILD_0149),
                (uint)guild_error.KGuildLeaderCantLeave => UiText.Get(UiTextIds.GAME_GUILD_0150),
                (uint)guild_error.KGuildNotLeader => UiText.Get(UiTextIds.GAME_GUILD_0151),
                (uint)guild_error.KGuildNoPermission => UiText.Get(UiTextIds.GAME_GUILD_0152),
                (uint)guild_error.KGuildNotRanked => UiText.Get(UiTextIds.GAME_GUILD_0153),
                (uint)guild_error.KGuildNameInvalid => UiText.Get(UiTextIds.GAME_GUILD_0154),
                (uint)guild_error.KGuildNameTaken => UiText.Get(UiTextIds.GAME_GUILD_0155),
                (uint)guild_error.KGuildAnnouncementTooLong => UiText.Get(UiTextIds.GAME_GUILD_0156),
                (uint)guild_error.KGuildNameSensitive => UiText.Get(UiTextIds.GAME_GUILD_0157),
                (uint)guild_error.KGuildAnnouncementSensitive => UiText.Get(UiTextIds.GAME_GUILD_0158),
                (uint)guild_error.KGuildTextCheckUnavailable => UiText.Get(UiTextIds.GAME_GUILD_0159),
                (uint)guild_error.KGuildRenameCooldown => UiText.Get(UiTextIds.GAME_GUILD_0160),
                (uint)guild_error.KGuildRenameSameName => UiText.Get(UiTextIds.GAME_GUILD_0161),
                (uint)guild_error.KGuildHomeZoneUnknown => UiText.Get(UiTextIds.GAME_GUILD_0162),
                (uint)guild_error.KGuildZoneMerging => UiText.Get(UiTextIds.GAME_GUILD_0163),
                (uint)guild_error.KGuildTargetNotMember => UiText.Get(UiTextIds.GAME_GUILD_0164),
                (uint)guild_error.KGuildCannotTargetSelf => UiText.Get(UiTextIds.GAME_GUILD_0165),
                (uint)guild_error.KGuildRankTooLow => UiText.Get(UiTextIds.GAME_GUILD_0166),
                (uint)guild_error.KGuildOfficerLimit => UiText.Get(UiTextIds.GAME_GUILD_0167),
                (uint)guild_error.KGuildApplicationNotFound => UiText.Get(UiTextIds.GAME_GUILD_0168),
                (uint)guild_error.KGuildApplicationLimit => UiText.Get(UiTextIds.GAME_GUILD_0169),
                (uint)guild_error.KGuildApplicationQueueFull => UiText.Get(UiTextIds.GAME_GUILD_0170),
                (uint)guild_error.KGuildBusyRetry => UiText.Get(UiTextIds.GAME_GUILD_0171),
                // 经济(B5)。ZoneMerging / RankTooLow 上面 B2 已有,不能再写一遍(CS8510,90 清单 X-05)。
                (uint)guild_error.KGuildFundsInsufficient => UiText.Get(UiTextIds.GAME_GUILD_0172),
                (uint)guild_error.KGuildMaxLevel => UiText.Get(UiTextIds.GAME_GUILD_0173),
                (uint)guild_error.KGuildDonateLimit => UiText.Get(UiTextIds.GAME_GUILD_0174),
                (uint)guild_error.KGuildCurrencyInsufficient => UiText.Get(UiTextIds.GAME_GUILD_0175),
                (uint)guild_error.KGuildAssetPending => UiText.Get(UiTextIds.GAME_GUILD_0176),
                (uint)guild_error.KGuildAssetRejected => UiText.Get(UiTextIds.GAME_GUILD_0177),
                (uint)guild_error.KGuildShopGoodsNotFound => UiText.Get(UiTextIds.GAME_GUILD_0178),
                (uint)guild_error.KGuildShopLevelTooLow => UiText.Get(UiTextIds.GAME_GUILD_0179),
                (uint)guild_error.KGuildShopLimit => UiText.Get(UiTextIds.GAME_GUILD_0180),
                (uint)guild_error.KGuildContributionInsufficient => UiText.Get(UiTextIds.GAME_GUILD_0181),
                // 捐献 / 兑换发指令号失败时回它(号段服务暂不可用),不是玩家能改的事。
                (uint)guild_error.KGuildIdGenUnavailable => UiText.Get(UiTextIds.GAME_GUILD_0182),
                // 活动(B6)。KGuildAssetPending 上面 B5 已有,不能再写一遍(CS8510,90 清单 X-05)。
                (uint)guild_error.KGuildActivityNotOpen => UiText.Get(UiTextIds.GAME_GUILD_0183),
                (uint)guild_error.KGuildActivityAlreadyClaimed => UiText.Get(UiTextIds.GAME_GUILD_0184),
                // 参数 [在线人数, 阈值]。
                (uint)guild_error.KGuildActivityThresholdNotReached =>
                    NumberParameter(tip, 0) != null && NumberParameter(tip, 1) != null
                        ? UiText.Get(UiTextIds.GAME_GUILD_0185) + NumberParameter(tip, 0) + "/" + NumberParameter(tip, 1) + UiText.Get(UiTextIds.GAME_GUILD_0186)
                        : UiText.Get(UiTextIds.GAME_GUILD_0187),
                // 参数 [min_level]。
                (uint)guild_error.KGuildActivityLevelTooLow => NumberParameter(tip, 0) != null
                    ? UiText.Get(UiTextIds.GAME_GUILD_0188) + NumberParameter(tip, 0) + UiText.Get(UiTextIds.GAME_GUILD_0189) : UiText.Get(UiTextIds.GAME_GUILD_0190),
                // 参数 [N 小时]。
                (uint)guild_error.KGuildActivityJoinTooRecent => NumberParameter(tip, 0) != null
                    ? UiText.Get(UiTextIds.GAME_GUILD_0191) + NumberParameter(tip, 0) + UiText.Get(UiTextIds.GAME_GUILD_0192) : UiText.Get(UiTextIds.GAME_GUILD_0193),
                // 历练(B6b)。TeamInvalid 的参数是 [reason, player_id],Declined 的是 [婉拒者];这里是不带人名的说法。
                (uint)guild_error.KGuildTrialTeamInvalid => TrialReasonText(Parameter(tip, 0), null),
                (uint)guild_error.KGuildTrialInviteExpired => UiText.Get(UiTextIds.GAME_GUILD_0089),
                (uint)guild_error.KGuildTrialInviteDeclined => TrialDeclinedGenericText,
                // 参数 [剩余秒数]。
                (uint)guild_error.KGuildTrialInviteCooldown => NumberParameter(tip, 0) != null
                    ? UiText.Get(UiTextIds.GAME_GUILD_0194) + NumberParameter(tip, 0) + UiText.Get(UiTextIds.GAME_GUILD_0195) : UiText.Get(UiTextIds.GAME_GUILD_0196),
                (uint)guild_error.KGuildTrialServiceBusy => UiText.Get(UiTextIds.GAME_GUILD_0197),
                (uint)guild_error.KGuildEmblemPriceChanged => UiText.GetTip(tip.Id),
                _ => UiText.Format(UiTextIds.GAME_GUILD_0198,tip.Id)
            };
        }

        /// <summary>第 index 个 tip 参数原文;没有这个位次时为空串(不抛异常,由调用方当"不认识"处理)。</summary>
        private static string Parameter(TipInfoMessage tip, int index) =>
            index < tip.Parameters.Count ? tip.Parameters[index] : "";

        /// <summary>第 index 个 tip 参数,仅当它是十进制非负整数时返回(原样,不重排格式);否则 null。</summary>
        private static string NumberParameter(TipInfoMessage tip, int index)
        {
            if (index >= tip.Parameters.Count) return null;
            string value = tip.Parameters[index];
            return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _) ? value : null;
        }
        /// <summary>
        /// 管理类请求的 tip 处理:除文案外,“目标已不在帮会 / 自己已不在帮会 / 帮徽报价变了”说明本地快照
        /// 已经过时,排队让界面下一帧自动重拉。KGuildBusyRetry 只显示文案——它是业务 tip,
        /// 走的是 success 回调,连接完好,不排队也不置 RequiresReconnect。
        /// </summary>
        private bool AcceptWrite(TipInfoMessage tip)
        {
            bool ok = Accept(tip);
            if (!ok && (IsTip(tip, guild_error.KGuildTargetNotMember) || IsTip(tip, guild_error.KGuildNotInGuild)
                        || IsTip(tip, guild_error.KGuildEmblemPriceChanged)))
                RefreshQueued = true;
            return ok;
        }
        private void Reject(string message) { if (Busy) return; Status = message; Changed?.Invoke(); }

        /// <param name="read">
        /// 只读请求的落地恢复读取种类;写请求保持 None(不取确认委托)。带种类的请求在成功回调里由读取处
        /// 落定后 CompleteSyncRead,错误回包与被代次作废的回包都不确认。
        /// </param>
        private void Request<T>(uint id, IMessage request, MessageParser<T> parser, Action<T> success,
            GuildSyncRead read = GuildSyncRead.None)
            where T : IMessage<T>
        {
            if (_disposed) return;
            ObserveConnection();
            if (Busy) return;
            if (RequiresReconnect) { Reject(RecoveryMessage); return; }
            if (!_net.IsReady || PlayerId == 0) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0199)); return; }
            // 落地恢复:读取到这里一定会发出,此刻取确认委托;这一发同时满足排队中的同种读取。
            Action syncAck = null;
            if (read != GuildSyncRead.None)
            {
                _syncReads &= ~read;
                syncAck = SyncReadStarted?.Invoke(read);
            }
            int generation = ++_generation;
            ulong player = PlayerId;
            Busy = true; Status = LoadingMessage;
            // 先发包再通知界面：订阅者抛异常时绝不中断 _net.Call，防止单飞 Busy 永久卡死。
            bool settled = false;
            _net.Call(id, request, parser, response =>
            {
                if (settled || !Current(generation, player)) return;
                settled = true;
                Busy = false;
                // 确认委托只在本次回调期间可见。保存再恢复:回调里嵌套发出的请求(同步回包的替身会在返回前就回调)
                // 不会顶掉外层的委托,外层回调结束后也不会残留到别的回包上。
                var outerAck = _currentSyncAck;
                _currentSyncAck = syncAck;
                try { success(response); }
                finally { _currentSyncAck = outerAck; }
                Changed?.Invoke();
            }, error =>
            {
                if (settled || !Current(generation, player)) return;
                settled = true;
                Busy = false;
                if (DefinitelyNotExecuted(error))
                {
                    // 服务端没有任何副作用,重试不会重复操作:只解除 Busy。排队位与落地恢复脏标不放回(同带错误码的回包),
                    // 由玩家刷新或下次落地再拉,免得被限流时每帧重发。捐献 / 兑换的本机记录留着,
                    // 重试走「恢复原请求」、沿用原 client_request_id。
                    Status = NotExecutedMessage;
                }
                else
                {
                    // 结果未知:写请求可能已在服务端生效。回包已按请求号认领、不会串包,锁的是「结果未知时重复发写」:
                    // 换连接后先读权威状态再操作,捐献 / 兑换按原 client_request_id 恢复。
                    RequiresReconnect = true;
                    Status = RecoveryMessage;
                }
                Changed?.Invoke();
            });
            if (!settled) Changed?.Invoke();
        }

        // GameClient.Call 经 RpcStatus.ToLegacyError 交来的错误串:信封错误是 "server tip=N",本地没发出(NotSent)只交出细节原文。
        // 后三条与 GameClient.CallMethod 的 NotSent 细节逐字一致,两边改动必须同步;对不上时落到「结果未知」,只会多锁一次,不会误放行。
        private const string ServerTipPrefix = "server tip=";
        private const string NotConnectedError = "not connected";
        private const string GateRedirectedError = "gate redirected";
        private const string SendFailedPrefix = "send failed: ";

        /// <summary>
        /// 这次失败是否确定没有执行(服务端仓 docs/design/client-request-ordering.md §4.4、§4.7;router forwardlogic 转发前的拒绝):
        /// - 本地没发出(RpcStatusCode.NotSent):未连接、已收到 msg 124 的旧 gate、发送前抛异常。
        /// - gate / 路由服在转发前回的信封:1008 lane 满或限流、1010 包体超限、1006 GM 闸、
        ///   1005 路由服转发前的拒绝(消息号不在路由表等;帮会业务自己的 1005 在回包体里,走成功回调,不经这里)、
        ///   2028 发出前未登录或入队身份失配。
        /// 1003 不算:排队超时、无路由服、重定向时回的 1003 确定未执行,可下游 gRPC 失败、本地截止回的也是 1003,
        /// 客户端分不出,按结果未知处理(保守:最多多锁一次面板,不会在结果未知时重发写请求)。
        /// 超时、断线、回包解析失败、不认识的串同样按结果未知。
        /// </summary>
        private static bool DefinitelyNotExecuted(string error)
        {
            if (string.IsNullOrEmpty(error)) return false;
            if (!error.StartsWith(ServerTipPrefix, StringComparison.Ordinal))
                return error == NotConnectedError || error == GateRedirectedError
                    || error == RpcGuard.CircuitOpenError
                    || error.StartsWith(SendFailedPrefix, StringComparison.Ordinal);
            if (!uint.TryParse(error.Substring(ServerTipPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint tip))
                return false;
            return tip == (uint)common_error.KRateLimitExceeded || tip == (uint)common_error.KMessageSizeExceeded
                || tip == (uint)common_error.KFeatureUnavailable || tip == (uint)common_error.KInvalidParameter
                || tip == (uint)login_error.KLoginSessionNotFound;
        }
        private bool Current(int generation, ulong player) =>
            !_disposed && generation == _generation && _net.IsReady && PlayerId == player
            && ReferenceEquals(_observedConnection, _connectionIdentity());
        public void Dispose()
        {
            _net.Disconnected -= HandleDisconnected;
            // IBattleTransport 没有注销推送的接口;HandleGuildChanged 开头的 _disposed 判断
            // 保证 Dispose 之后到来的推送不再改动状态。
            _disposed = true; ++_generation; Busy = false;
            _syncReads = GuildSyncRead.None; _currentSyncAck = null;
        }

        /// <summary>帮主自愿以个人真实灵石买断本帮永久定制徽记（绝不扣帮会资金）。报价取帮会快照的 EmblemPriceDiamond，原样回传。</summary>
        public void UnlockGuildEmblem(uint emblemId, ulong expectedPriceDiamond)
        {
            if (Info == null || !IsLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0200)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong requestKey))
            {
                Reject(ClientRequestKeys.UnavailableText);
                return;
            }
            Request(MessageIds.UnlockGuildEmblem, new UnlockGuildEmblemRequest
                { ClientRequestId = requestKey, EmblemId = emblemId, ExpectedPriceDiamond = expectedPriceDiamond },
                UnlockGuildEmblemResponse.Parser, response =>
                {
                    if (!AcceptWrite(response.ErrorMessage)) return;
                    if (response.Guild != null) Apply(response.Guild);
                    bool charged = response.Status == GuildAssetOrderStatus.Applied;
                    if (!charged) Status = UiText.Get(UiTextIds.GAME_GUILD_0202);
                    // 扣到了账却带着原因:徽记没能解锁(扣款途中帮会解散了),灵石正在原额退回,不能说"已解锁"。
                    else if (response.ReasonTipId != 0) Status = UiText.Get(UiTextIds.GAME_GUILD_0341);
                    else Status = UiText.Get(UiTextIds.GAME_GUILD_0201);
                    // 当场扣到账:灵石少了,scene 没有余额推送,重拉背包。还在结算的那一笔,结局另有推送
                    // (EMBLEM_CHANGED / EMBLEM_UNLOCK_NOT_CHARGED / EMBLEM_UNLOCK_REFUNDING)。
                    if (charged) AssetsChanged?.Invoke();
                });
        }

        /// <summary>帮主免费在默认帮徽（0）与本帮已解锁定制徽记（1..6）之间切换。</summary>
        public void EquipGuildEmblem(uint emblemId)
        {
            if (Info == null || !IsLeader) { Reject(UiText.Get(UiTextIds.GAME_GUILD_0203)); return; }
            Request(MessageIds.EquipGuildEmblem, new EquipGuildEmblemRequest { EmblemId = emblemId },
                EquipGuildEmblemResponse.Parser, response =>
                {
                    if (!Accept(response.ErrorMessage)) return;
                    if (response.Guild != null) Apply(response.Guild);
                    Status = emblemId == 0u ? UiText.Get(UiTextIds.GAME_GUILD_0204) : UiText.Get(UiTextIds.GAME_GUILD_0205);
                });
        }
    }
}
