using System;
using System.Globalization;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
// 强化前置检查、宝石数量汇总与孔位查找只有 EquipBagModel 这一份(界面置灰与这里的本地拒绝 / 重拉判定同口径)。
// 用别名只引这两个纯逻辑类型,不把整个界面命名空间带进数据层。
using EquipBagModel = MmorpgClient.UI.Ugui.Gameplay.EquipBagModel;
using EquipEnhanceCheck = MmorpgClient.UI.Ugui.Gameplay.EquipEnhanceCheck;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.PlayerFeatures
{
    /// <summary>
    /// 一次强化的结果。只有被服务器受理的强化才有(被拒绝的请求走 OnError);
    /// Success == false 是「掷骰没过」:金币与材料已扣,不是错误。
    /// </summary>
    public readonly struct EquipEnhanceOutcome
    {
        public ulong ItemId { get; }
        public bool Success { get; }
        /// <summary>操作后的强化等级(成功 = 原等级 + 1;没过时按表不变或回落)。</summary>
        public uint Level { get; }
        /// <summary>操作后的保底累计失败次数（0 = 无保底或已成功清零）。</summary>
        public uint PityCount { get; }
        /// <summary>目标档保底阈值（0 = 必成档，非 0 如 20 表示第 20 次必成）。</summary>
        public uint PityLimit { get; }

        public EquipEnhanceOutcome(ulong itemId, bool success, uint level, uint pityCount = 0, uint pityLimit = 0)
        {
            ItemId = itemId;
            Success = success;
            Level = level;
            PityCount = pityCount;
            PityLimit = pityLimit;
        }
    }

    /// <summary>
    /// Player-owned bag, mission and activity snapshots over the existing gate transport.
    /// Lists are server authoritative. A request is bound to its player and connection
    /// epoch so late callbacks cannot repopulate another character's windows.
    /// 背包快照按 bag_type 各存各的(0 人物背包 / 1 仓库 / 2 装备栏 / 3 临时格),互不清空;
    /// 穿上 / 卸下的回包带人物背包与装备栏两份全量,本地整体覆盖,不做增量推算
    /// (服务端 docs/design/equipment-attributes.md §3.2 / §6)。
    /// 穿脱失败不作废在途的读取;失败后服务器状态未知(超时、回包缺快照等)时自动重拉这两份快照。
    /// 强化 / 镶嵌 / 取下宝石与穿脱共用同一个在途标志和同一套回包处理
    /// (服务端 docs/design/equipment-enhance-inlay.md §6.1):回包同样带两份全量;强化掷骰没过不是失败
    /// (没有 tip,快照照常覆盖),结果经 <see cref="OnEnhanceResult"/> 单独通知。
    /// </summary>
    public sealed partial class PlayerFeaturesClient : IDisposable
    {
        public static PlayerFeaturesClient Instance { get; private set; }

        /// <summary>bag_type 取值,见服务端 proto/scene/player_bag.proto 的 BagLayoutInfo.bag_type。</summary>
        public const uint CharacterBagType = 0;
        public const uint WarehouseBagType = 1;
        public const uint EquipmentBagType = 2;
        /// <summary>
        /// 银两 / 绑定银两在 BagInfo.Currency.Values 里的下标;镜像服务端
        /// cpp/libs/modules/currency/constants/currency.h 的 kCurrencyGold / kCurrencyBindGold。
        /// </summary>
        public const int GoldCurrencyIndex = 0;
        public const int BindGoldCurrencyIndex = 3;
        /// <summary>
        /// 强化 / 镶嵌 / 取下 两次发包的最小间隔(毫秒)。超限的包会被 gate 计成非法包,累计到阈值就断线,
        /// 所以数据层自己把连点压在限流档位之内。取 700 是按**默认档**留的:服务端限流器是「相邻两秒合计 N 个」,
        /// 这三个方法进限流表之前吃默认档 3(持续连点要 ≥ 667 毫秒才不超限);进表之后档位更宽
        /// (强化 10、镶嵌 / 取下 5),700 同样够用。
        /// </summary>
        public const long ForgeMinIntervalMs = 700;
        private const uint MaxBagType = 3;
        // 与 GameClient.Call 把信封错误码折算成 onError 串的前缀逐字一致;两边改动必须同步。
        private const string EnvelopeTipPrefix = "server tip=";
        private static string NetworkErrorText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0054);
        // 「{操作名}:{原因}」里的操作名。强化不叫「强化失败」:那会和掷骰没过(不是错误)混在一起。
        private static string EnhanceOperation => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0055);
        private static string InlayOperation => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0056);
        private static string RemoveGemOperation => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0057);
        // 默认时钟:进程内单调,不受改系统时间影响。
        private static readonly System.Diagnostics.Stopwatch MonotonicClock = System.Diagnostics.Stopwatch.StartNew();

        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private object _observedConnection;
        private readonly BagInfo[] _bags = new BagInfo[MaxBagType + 1];
        private ulong _snapshotPlayerId;
        private int _epoch;
        private int _bagRequest;
        private int _equipmentRequest;
        // 装备类操作(穿上 / 卸下 / 强化 / 镶嵌 / 取下)共用的序号:只用来认出上一次操作的迟到回调,不作废任何读取。
        private int _equipActionRequest;
        private int _missionRequest;
        private int _activityRequest;
        // 装备类操作在途期间被挡下的刷新(人物背包 / 装备栏),操作收口后补发。
        private bool _bagReadDeferred;
        private bool _equipmentReadDeferred;
        private bool _expandingWarehouse;
        // 装备栏读取失败与穿脱失败分开存:穿脱失败后可能自动重拉两份快照,重拉成功不能把失败原因冲掉。
        private string _equipmentReadError = string.Empty;
        private string _equipActionError = string.Empty;
        // 上一次强化 / 镶嵌 / 取下的发包时刻(_nowMs 的读数);null = 还没发过。
        // 断线 / 换角色不清:它只管发包节奏,与快照属于谁无关。
        private long? _lastForgeSendMs;
        private Func<long> _nowMs = DefaultNowMs;
        private bool _disposed;

        /// <summary>当前查看的那一类背包(<see cref="RequestedBagType"/>)的快照;切到另一类且还没拉到过时为 null。</summary>
        public BagInfo Bag => _bags[RequestedBagType];
        /// <summary>
        /// 人物背包(bag_type = 0)快照。<see cref="Bag"/> 是「当前查看的那一类」,可能是仓库;
        /// 强化的金币 / 材料与镶嵌的宝石只认这一份。
        /// </summary>
        public BagInfo CharacterBag => _bags[CharacterBagType];
        /// <summary>装备栏(bag_type = 2)快照:槽位定义在 Layout.EquipSlots(含空槽),占用关系在 Layout.Slots。</summary>
        public BagInfo Equipment => _bags[EquipmentBagType];
        public GetMissionListResponse Missions { get; private set; }
        /// <summary>随当前角色连接清理的任务展示偏好，不保存任务进度。</summary>
        public MissionTrackingState MissionTracking { get; } = new MissionTrackingState();
        public GetActivityListResponse Activities { get; private set; }
        /// <summary>快照绑定角色；断线或换角清理后为0，供活动个人偏好隔离。</summary>
        public ulong SnapshotPlayerId => _snapshotPlayerId;
        public bool HasBag => Bag != null;
        public bool HasEquipment => Equipment != null;
        public bool HasMissions => Missions != null;
        public bool HasActivities => Activities != null;
        public bool BagLoading { get; private set; }
        public bool EquipmentLoading { get; private set; }
        public bool MissionsLoading { get; private set; }
        public bool ActivitiesLoading { get; private set; }
        public bool BusySort { get; private set; }
        /// <summary>穿上 / 卸下 / 强化 / 镶嵌 / 取下在途(UI 据此禁用按钮);这五种操作同一时刻只允许一个。</summary>
        public bool BusyEquip { get; private set; }
        public bool BusyMissionAction { get; private set; }
        public uint RequestedBagType { get; private set; }
        public string BagError { get; private set; } = string.Empty;
        /// <summary>
        /// 背包页状态行显示的装备侧错误:上一次装备类操作(穿上 / 卸下 / 强化 / 镶嵌 / 取下)的失败原因优先,
        /// 其次是装备栏读取失败。
        /// </summary>
        public string EquipmentError => _equipActionError.Length != 0 ? _equipActionError : _equipmentReadError;
        /// <summary>
        /// 装备栏读取本身的失败原因(不含装备类操作的失败);下一次读取开始、读取成功、或下一次装备类操作开始时清空。
        /// 强化 / 镶嵌面板用它区分「快照没同步上」与「操作被拒」。
        /// </summary>
        public string EquipmentReadError => _equipmentReadError;
        public string MissionsError { get; private set; } = string.Empty;
        public string ActivitiesError { get; private set; } = string.Empty;
        /// <summary>
        /// 最近一次强化的结果;没有则为 null。任何一次装备类操作开始(通过连点闸之后,无论随后是报错还是发包)、
        /// 断线、换角色时清空,所以它不会与装备类操作的失败原因同时存在。
        /// </summary>
        public EquipEnhanceOutcome? LastEnhanceOutcome { get; private set; }
        /// <summary>
        /// 距离下一次强化 / 镶嵌 / 取下可以发包还剩多少毫秒(0 = 现在就能发)。只给界面置灰用的读数:
        /// 闸本身仍在 PerformEquipAction 里,间隔内的点击照样静默丢弃。与闸同口径 —— 时钟读数倒退(时钟被换过)时为 0。
        /// 读数会随时间自己变小却不触发 <see cref="OnChanged"/>,界面要按帧(或定时)重新读它。
        /// </summary>
        public long ForgeCooldownRemainingMs
        {
            get
            {
                if (!_lastForgeSendMs.HasValue) return 0;
                long elapsed = _nowMs() - _lastForgeSendMs.Value;
                return elapsed < 0 || elapsed >= ForgeMinIntervalMs ? 0 : ForgeMinIntervalMs - elapsed;
            }
        }
        /// <summary>
        /// 发包间隔用的毫秒时钟,默认是进程内单调时钟;只给用例替换,传 null 恢复默认。
        /// 不走构造函数(GameClient 里那一处构造调用是别的会话的在途文件);
        /// 测试程序集没有 InternalsVisibleTo,所以只能是 public。
        /// </summary>
        public Func<long> NowMs
        {
            get => _nowMs;
            set => _nowMs = value ?? DefaultNowMs;
        }

        public event Action OnChanged;
        public event Action<string> OnError;
        /// <summary>
        /// 一次强化被服务器受理(成功或掷骰没过)。在两份快照覆盖完、<see cref="OnChanged"/> 之后触发,每次强化一次;
        /// 被拒绝、超时、回包缺快照都不触发(走 <see cref="OnError"/>)。
        /// </summary>
        public event Action<EquipEnhanceOutcome> OnEnhanceResult;

        public PlayerFeaturesClient(IBattleTransport transport, Func<object> connectionIdentity = null)
        {
            _net = transport ?? throw new ArgumentNullException(nameof(transport));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            _observedConnection = _connectionIdentity();
            _net.Disconnected += HandleDisconnected;
        }

        public static PlayerFeaturesClient Attach(IBattleTransport transport, Func<object> connectionIdentity = null)
        {
            var client = new PlayerFeaturesClient(transport, connectionIdentity);
            Instance = client;
            return client;
        }

        public void RequestBag(uint bagType = 0)
        {
            if (!PrepareRequest(out var playerId)) return;
            if (bagType > MaxBagType) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0058)); return; }
            if (BusySort) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0059)); return; }
            if (BusyEquip || BusyEquipmentCraft || BusyMaterialReward)
            {
                // 正在看的这一类会被穿脱回包整体覆盖:不发、也不报错(报了会盖住穿脱自己的失败原因),
                // 记下这一次刷新,穿脱收口后补发。切到别的类型仍然要等。
                if (bagType == RequestedBagType && ViewingEquipAffectedBag) { _bagReadDeferred = true; return; }
                FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0060));
                return;
            }

            int epoch = _epoch;
            int request = ++_bagRequest;
            RequestedBagType = bagType;
            BagLoading = true;
            BagError = string.Empty;
            OnChanged?.Invoke();
            _net.Call(SceneBagClientPlayerRpc.GetBagMessageId,
                new GetBagRequest { BagType = bagType }, GetBagResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _bagRequest) return;
                    BagLoading = false;
                    if (HasTip(response.ErrorMessage)) { FailBag(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0061), response.ErrorMessage)); return; }
                    if (!ValidBag(response.Bag, bagType)) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0062)); return; }
                    _bags[bagType] = response.Bag;
                    BagError = string.Empty;
                    OnChanged?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _bagRequest) return;
                    BagLoading = false;
                    FailBag(error);
                });
        }

        /// <summary>由其他直购模块在同回包带回全量人物背包时原地刷新快照，免去额外拉包。</summary>
        public bool TryApplyExternalCharacterBag(BagInfo bag)
        {
            if (_disposed || !ValidBag(bag, CharacterBagType) || BusyEquip || _net == null || !_net.IsReady || _net.PlayerId == 0)
                return false;
            if (!ReferenceEquals(_observedConnection, _connectionIdentity()))
                return false;
            if (_snapshotPlayerId != 0 && _snapshotPlayerId != _net.PlayerId)
                return false;
            _snapshotPlayerId = _net.PlayerId;
            ++_bagRequest;
            _bags[CharacterBagType] = bag;
            BagLoading = false;
            BagError = string.Empty;
            OnChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// 拉取装备栏(= GetBag(bag_type = 2))。与 <see cref="RequestBag"/> 各走各的序号:
        /// 不改 <see cref="RequestedBagType"/>,不清人物背包快照,也不作废它的在途请求。
        /// </summary>
        public void RequestEquipment()
        {
            if (!PrepareRequest(out var playerId)) return;
            // 穿脱回包自带装备栏全量:不发、也不报错,记下这一次刷新,穿脱收口后补发。
            if (BusyEquip || BusyEquipmentCraft || BusyMaterialReward) { _equipmentReadDeferred = true; return; }
            _equipActionError = string.Empty; // 玩家主动刷新:上一次穿脱的失败原因一并收起
            ReadEquipment(playerId);
        }

        /// <summary>发出装备栏读取。不动穿脱的失败原因:穿脱失败后的自动重拉也走这里。</summary>
        private void ReadEquipment(ulong playerId)
        {
            int epoch = _epoch;
            int request = ++_equipmentRequest;
            EquipmentLoading = true;
            _equipmentReadError = string.Empty;
            OnChanged?.Invoke();
            _net.Call(SceneBagClientPlayerRpc.GetBagMessageId,
                new GetBagRequest { BagType = EquipmentBagType }, GetBagResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _equipmentRequest) return;
                    EquipmentLoading = false;
                    if (HasTip(response.ErrorMessage)) { FailEquipment(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0063), response.ErrorMessage)); return; }
                    if (!ValidBag(response.Bag, EquipmentBagType)) { FailEquipment(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0064)); return; }
                    _bags[EquipmentBagType] = response.Bag;
                    _equipmentReadError = string.Empty;
                    OnChanged?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _equipmentRequest) return;
                    EquipmentLoading = false;
                    // 这条原因会显示在背包页状态行:传输层的内部英文串不上屏。
                    FailEquipment(TryParseEnvelopeTip(error, out uint tipId)
                        ? DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0063), new TipInfoMessage { Id = tipId })
                        : UiText.Format(UiTextIds.GAME_PLAYERFEATURES_0065,NetworkErrorText));
                });
        }

        /// <summary>穿上人物背包里的一件装备(同部位已满时由服务器替换槽号最小的那件,旧装备回背包)。</summary>
        public void EquipItem(ulong itemId) => PerformEquipAction(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0066), false,
            () => itemId == 0 ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0067) : null,
            (complete, fail) => _net.Call(MessageIds.EquipItem, new EquipItemRequest { ItemId = itemId },
                EquipItemResponse.Parser,
                response => complete(response.ErrorMessage, response.Bag, response.Equipment), fail));

        /// <summary>卸下装备栏里的一件装备,回人物背包(背包满由服务器拒绝)。</summary>
        public void UnequipItem(ulong itemId) => PerformEquipAction(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0068), false,
            () => itemId == 0 ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0069) : null,
            (complete, fail) => _net.Call(MessageIds.UnequipItem, new UnequipItemRequest { ItemId = itemId },
                UnequipItemResponse.Parser,
                response => complete(response.ErrorMessage, response.Bag, response.Equipment), fail));

        /// <summary>
        /// 强化一件装备(人物背包里的或穿在身上的;仓库 / 临时格里的不行)。金币与材料成败都扣。
        /// 结果看 <see cref="OnEnhanceResult"/> / <see cref="LastEnhanceOutcome"/>:掷骰没过不是错误,不走 OnError。
        /// 金币 / 材料够不够不在这里拦(快照可能偏旧,拦了会把人锁死),由服务器裁决;
        /// 按钮置灰用 EquipBagModel.CheckEnhance。
        /// 请求带两样东西(服务端 equipment-enhance-inlay.md §4.3、client-request-idempotency.md §2.1):
        /// expected_level = 发包那一刻快照里这件装备的强化等级(0 级也填 0),对不上服务器整笔拒绝(kEquipEnhanceLevelChanged);
        /// client_request_id = 这一次点击的幂等键,结果不明(超时 / 信封 1003)、连接没变时原样重发一次,服务端按键去重。
        /// </summary>
        public void EnhanceEquip(ulong itemId, bool allowBoundMaterials = false)
        {
            // 发包那一刻本地快照对「金币 / 材料够不够」的判断。被这两个码拒绝时据此区分
            // 「本来就知道不够」(不重拉)与「本地以为够」(快照过期,重拉)。
            var knownAtSend = EquipEnhanceCheck.Unknown;
            uint expectedLevel = 0;
            uint? expectedPityCount = null;
            ulong requestKey = 0;
            string RejectLocally()
            {
                if (itemId == 0) return UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0070);
                if (TryFindForgeTarget(itemId, out var target))
                {
                    if (target == null) return $"{EnhanceOperation}:{ItemNotFoundText}";
                    if (target.EnhanceMaxLevel == 0) return $"{EnhanceOperation}:{EnhanceUnavailableText}";
                    if (target.EnhanceLevel >= target.EnhanceMaxLevel) return $"{EnhanceOperation}:{EnhanceMaxLevelText}";
                    knownAtSend = EquipBagModel.CheckEnhance(target, CharacterBag);
                    expectedLevel = target.EnhanceLevel;
                    if (target.EnhanceNext != null && target.EnhanceNext.PityLimit > 0)
                        expectedPityCount = target.EnhancePityCount;
                }
                // 两份快照有一份还没拉到:不做本地拒绝,直接发包。期望等级取还在的那份快照里的这一件,
                // 哪份都没有就填 0 —— 对不上时服务器回 kEquipEnhanceLevelChanged、什么都不扣,两份快照随即重拉。
                else
                {
                    var partial = FindInAnySnapshot(itemId);
                    expectedLevel = partial?.EnhanceLevel ?? 0;
                    if (partial?.EnhanceNext != null && partial.EnhanceNext.PityLimit > 0)
                        expectedPityCount = partial.EnhancePityCount;
                }
                // 本地检查都过了才生成键:被本地拦下的点击不算一次操作。
                if (!ClientRequestKeys.TryCreate(out requestKey)) return $"{EnhanceOperation}:{ClientRequestKeys.UnavailableText}";
                return null;
            }
            EnhanceEquipRequest request = null;
            PerformEquipAction(EnhanceOperation, true, RejectLocally,
                (complete, fail) =>
                {
                    // 只构造一次:结果不明时的重发必须逐字节相同(同一个键、同一个期望等级与保底次数),服务端按参数指纹认重发。
                    if (request == null)
                    {
                        request = new EnhanceEquipRequest
                        {
                            ItemId = itemId,
                            ExpectedLevel = expectedLevel,
                            ClientRequestId = requestKey,
                            AllowBoundMaterials = allowBoundMaterials,
                        };
                        if (expectedPityCount.HasValue) request.ExpectedPityCount = expectedPityCount.Value;
                    }
                    _net.Call(MessageIds.EnhanceEquip, request, EnhanceEquipResponse.Parser,
                        response =>
                        {
                            if (response.ErrorMessage?.Id == (uint)common_error.KInvalidParameter)
                                ClientRequestKeys.ReportKeyReused("EnhanceEquip");
                            // replayed = true 是首次那一次的结果(重发命中了已受理的那一次,没有再扣、再掷):
                            // 按首次结果照常发布。每次点击至多发布一次结果,结果不明的那一次没有发布过,所以特效只播一次。
                            complete(response.ErrorMessage, response.Bag, response.Equipment,
                                () => LastEnhanceOutcome = new EquipEnhanceOutcome(
                                    itemId, response.Success, response.EnhanceLevel,
                                    response.EnhancePityCount, response.EnhancePityLimit));
                        },
                        fail);
                },
                tipId => IsRuleRejection(tipId, knownAtSend),
                resendOnceOnUnknown: true);
        }

        /// <summary>
        /// 把人物背包里的一颗宝石嵌进装备的指定孔位(孔位号 0 起)。按宝石的 config 消耗 1 颗,不指定哪一堆;
        /// 孔里已有宝石要先取下。类型合不合由服务器裁决,候选列表用 EquipBagModel.GemChoices。
        /// </summary>
        public void InlayGem(ulong itemId, uint socket, uint gemConfigId)
        {
            string RejectLocally()
            {
                if (itemId == 0) return UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0071);
                if (gemConfigId == 0) return UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0072);
                if (!TryFindForgeTarget(itemId, out var target)) return null;
                if (target == null) return $"{InlayOperation}:{ItemNotFoundText}";
                var hole = EquipBagModel.FindGemSocket(target, socket);
                if (hole == null) return $"{InlayOperation}:{GemSocketInvalidText}";
                if (hole.GemConfigId != 0) return $"{InlayOperation}:{GemSocketOccupiedText}";
                if (EquipBagModel.CountOf(CharacterBag, gemConfigId) == 0) return $"{InlayOperation}:{GemNotOwnedText}";
                return null;
            }
            PerformEquipAction(InlayOperation, true, RejectLocally,
                (complete, fail) => _net.Call(MessageIds.InlayGem,
                    new InlayGemRequest { ItemId = itemId, Socket = socket, GemConfigId = gemConfigId },
                    InlayGemResponse.Parser,
                    response => complete(response.ErrorMessage, response.Bag, response.Equipment), fail));
        }

        /// <summary>取下指定孔位的宝石,原样退回 1 颗到人物背包(背包放不下由服务器拒绝)。</summary>
        public void RemoveGem(ulong itemId, uint socket)
        {
            string RejectLocally()
            {
                if (itemId == 0) return UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0073);
                if (!TryFindForgeTarget(itemId, out var target)) return null;
                if (target == null) return $"{RemoveGemOperation}:{ItemNotFoundText}";
                // 快照里列着这个孔、而且是空的,才在本地拒绝。没列出来的孔不拦:策划删掉孔位定义之后,
                // 孔里的宝石仍然可以按孔位号取下(服务端设计文档 §8),有没有由服务器说了算。
                var hole = EquipBagModel.FindGemSocket(target, socket);
                if (hole != null && hole.GemConfigId == 0) return $"{RemoveGemOperation}:{GemSocketEmptyText}";
                return null;
            }
            PerformEquipAction(RemoveGemOperation, true, RejectLocally,
                (complete, fail) => _net.Call(MessageIds.RemoveGem,
                    new RemoveGemRequest { ItemId = itemId, Socket = socket }, RemoveGemResponse.Parser,
                    response => complete(response.ErrorMessage, response.Bag, response.Equipment), fail));
        }

        /// <summary>
        /// 这件物品是否穿在身上。「穿着」= 它在装备栏快照里,实例上没有已装备标记
        /// (服务端设计文档 §4.3);装备栏还没拉到时一律 false。
        /// </summary>
        public bool IsEquipped(ulong itemId)
        {
            if (itemId == 0 || Equipment == null) return false;
            foreach (var item in Equipment.Items)
                if (item.ItemId == itemId) return true;
            return false;
        }

        /// <summary>
        /// 强化 / 镶嵌 / 取下的目标:人物背包里的或身上穿着的(与服务端 LocateEquipment 同序:先背包后装备栏)。
        /// 返回 false = 两份快照有一份还没拉到,本地无从判断:不做本地拒绝,直接发包让服务器裁决。
        /// 返回 true 而 target 为 null = 两份快照里都没有这件物品。
        /// </summary>
        private bool TryFindForgeTarget(ulong itemId, out BagItemInfo target)
        {
            target = null;
            if (CharacterBag == null || Equipment == null) return false;
            foreach (var item in CharacterBag.Items)
                if (item.ItemId == itemId) { target = item; return true; }
            foreach (var item in Equipment.Items)
                if (item.ItemId == itemId) { target = item; return true; }
            return true;
        }

        /// <summary>两份快照里还在的那份(先人物背包后装备栏)中的这件物品;都没有或都没拉到时为 null。</summary>
        private BagItemInfo FindInAnySnapshot(ulong itemId)
        {
            if (CharacterBag != null)
                foreach (var item in CharacterBag.Items)
                    if (item.ItemId == itemId) return item;
            if (Equipment != null)
                foreach (var item in Equipment.Items)
                    if (item.ItemId == itemId) return item;
            return null;
        }

        /// <summary>
        /// 装备类操作的响应体出口:tip、人物背包、装备栏;applied 在两份快照覆盖之后、通知之前执行
        /// (强化在这里记下结果),被拒绝或缺快照时不执行。
        /// </summary>
        private delegate void EquipActionReply(TipInfoMessage tip, BagInfo bag, BagInfo equipment, Action applied = null);

        /// <summary>
        /// 穿上 / 卸下 / 强化 / 镶嵌 / 取下共用的执行骨架:同一个在途标志(BusyEquip)、同一个请求序号,
        /// 互斥、在途期间刷新的延后补发、旧连接 / 旧角色回包的拒绝都只有这一份。
        /// </summary>
        /// <param name="operation">「{操作名}:{原因}」里的操作名。</param>
        /// <param name="forge">强化 / 镶嵌 / 取下:受 <see cref="ForgeMinIntervalMs"/> 的发包间隔约束;穿脱不受。</param>
        /// <param name="rejectLocally">发包前的本地检查:返回拒绝文案,null = 放行。确认了角色与互斥之后才调用。</param>
        /// <param name="send">发包:响应体交给第一个回调,传输层 / 信封错误交给第二个。</param>
        /// <param name="isRuleRejection">这个拒绝码是否不必重拉;不传 = IsRuleRejection 的通用判定。</param>
        /// <param name="resendOnceOnUnknown">
        /// 请求带业务幂等键(目前只有强化):结果不明(<see cref="ClientRequestKeys.ShouldResendOnce"/>)、连接与角色没变、
        /// 请求序号没变、还没重发过时,原样再发一次(send 必须复用同一个请求对象),在途标志与发包间隔都不动。
        /// 不带键的操作(穿脱 / 镶嵌 / 取下)不传,行为不变:结果不明一律只重拉快照。
        /// </param>
        private void PerformEquipAction(string operation, bool forge, Func<string> rejectLocally,
            Action<EquipActionReply, Action<string>> send, Func<uint, bool> isRuleRejection = null,
            bool resendOnceOnUnknown = false)
        {
            if (!PrepareRequest(out var playerId)) return;
            if (BusyEquip) return; // 连点:上一次还没回包,不发第二个包也不报错
            if (HasPendingEquipmentCraft) { FailEquipAction(EquipmentCraftPendingText); return; }
            if (HasPendingMaterialReward) { FailEquipAction(MaterialRewardPendingText); return; }
            if (BusyActivityReward) { FailEquipAction(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0074)); return; }
            // 连点的另一种形态:上一包已经回来,但离它发出还不到最小间隔。同样不发、不报错。
            // 差值为负 = 时钟被换过:放行(宁可多发一包,不能把人永久锁在间隔里)。
            long now = forge ? _nowMs() : 0;
            if (forge && _lastForgeSendMs.HasValue && now >= _lastForgeSendMs.Value
                && now - _lastForgeSendMs.Value < ForgeMinIntervalMs) return;
            // 这一次点击会有可见的结果(报错或进入在途):上一次强化的结果不再是「最近一次」。
            LastEnhanceOutcome = null;
            if (BusyMissionAction) { FailEquipAction(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0075)); return; }
            if (BusySort) { FailEquipAction(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0059)); return; }
            if (BusyTemporary) { FailEquipAction(TemporaryBusyText); return; }
            string localError = rejectLocally();
            if (localError != null) { FailEquipAction(localError); return; }

            int epoch = _epoch;
            // 在途的读取此刻不作废:穿脱被拒时服务器状态没变,它们照常落地;成功时才作废(见 Complete)。
            int request = ++_equipActionRequest;
            BusyEquip = true;
            _equipActionError = _equipmentReadError = string.Empty;
            OnChanged?.Invoke();
            if (!IsCurrent(epoch, playerId) || request != _equipActionRequest) return;

            isRuleRejection ??= tipId => IsRuleRejection(tipId);
            // resync:服务器状态未知,或本地快照已被证明过期 —— 两份快照都重新拉一遍(与在途期间被挡下的
            // 刷新一起补发)。规则类拒绝不拉:状态没变,而且每次拒绝都补两个读会把连点放大成 gate 限流。
            void Reject(string message, bool resync)
            {
                BusyEquip = false;
                if (resync)
                {
                    _equipmentReadDeferred = true;
                    if (ViewingEquipAffectedBag) _bagReadDeferred = true;
                }
                FailEquipAction(message);
                SendDeferredReads(epoch, playerId);
            }
            void Complete(TipInfoMessage tip, BagInfo bag, BagInfo equipment, Action applied = null)
            {
                if (!IsCurrent(epoch, playerId) || request != _equipActionRequest) return;
                // 业务拒绝码在响应体里(信封只承载 gate 级错误):有 tip 就保留旧快照。
                if (HasTip(tip)) { Reject(DescribeEquipTip(operation, tip), !isRuleRejection(tip.Id)); return; }
                // 没有 tip 却缺快照:操作已经生效(强化连金币材料都扣了),只是没带回来,本地两份都过期了。
                if (!ValidBag(bag, CharacterBagType) || !ValidBag(equipment, EquipmentBagType))
                { Reject(forge ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0076) : UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0077), true); return; }
                BusyEquip = false;
                // 回包整体覆盖人物背包与装备栏:这两类此前发出、还没回来的读取到这里才作废,免得更旧的
                // 读回包盖掉写回包。正在看仓库 / 临时格时,那一类的在途读取与穿脱无关,不动它。
                ++_equipmentRequest;
                EquipmentLoading = false;
                if (ViewingEquipAffectedBag) { ++_bagRequest; BagLoading = false; BagError = string.Empty; }
                _bags[CharacterBagType] = bag;
                _bags[EquipmentBagType] = equipment;
                _equipActionError = _equipmentReadError = string.Empty;
                applied?.Invoke();
                // 操作开始时已清空,此刻非空只可能是 applied 刚写的这一次强化。
                var enhanced = LastEnhanceOutcome;
                OnChanged?.Invoke();
                // 强化结果单独通知一次。OnChanged 的监听者可能已经换了角色,或又发起了一次装备类操作:先复核。
                if (enhanced.HasValue && IsCurrent(epoch, playerId) && request == _equipActionRequest)
                    OnEnhanceResult?.Invoke(enhanced.Value);
                SendDeferredReads(epoch, playerId);
            }
            // 这一请求已经发出的次数。回调只认最近一次发出的那个:真实传输层每次调用恰好回调一次,
            // 这里再挡一道,重发之后前一次的迟到回调不能收掉这一次。
            int attempt = 0;
            bool resent = false;
            void Fail(string error)
            {
                if (!IsCurrent(epoch, playerId) || request != _equipActionRequest) return;
                // 带幂等键的请求(强化)结果不明时原样重发一次:服务端按 (玩家, 键) 去重,重发只会拿到首次的结果
                // 或首次执行,不会扣两次(client-request-idempotency.md §2.1)。只在同一条连接上重发:换了连接
                // IsCurrent 已经拦下。重发也不明就走下面的收尾,只重拉快照,让玩家看过结果再决定点不点。
                if (resendOnceOnUnknown && !resent && ClientRequestKeys.ShouldResendOnce(error))
                {
                    resent = true;
                    SendAttempt();
                    return;
                }
                // 重发过就说明首发结果不明:重发被 gate 层确定拒绝(限流、lane 满)只说明重发没执行,首发可能已经扣过。
                // 一律按结果不明收尾、重拉两份快照,不能当成这次操作确定没做(2026-11-19 评审补)。
                if (resent) { Reject($"{operation}:{NetworkErrorText}", true); return; }
                // 信封上的码(gate / 路由层)与响应体里的码走同一套文案、同一个判定;其余是传输层失败
                // (超时 / 断线 / 解析失败):内部英文串不上屏,而且服务器可能已经执行,要重新同步。
                // 不带键的操作绝不自动重发:再发一次就是再做一次。
                if (TryParseEnvelopeTip(error, out uint tipId))
                    Reject(DescribeEquipTip(operation, new TipInfoMessage { Id = tipId }), !isRuleRejection(tipId));
                else Reject($"{operation}:{NetworkErrorText}", true);
            }
            void SendAttempt()
            {
                int mine = ++attempt;
                send((tip, bag, equipment, applied) => { if (mine == attempt) Complete(tip, bag, equipment, applied); },
                    error => { if (mine == attempt) Fail(error); });
            }
            if (forge) _lastForgeSendMs = now;
            SendAttempt();
        }

        /// <summary>
        /// 穿脱收口后补发攒下的读取:在途期间被挡下的刷新,以及失败后的重新同步。
        /// 每发一个之前都重新确认 —— 前面的通知里可能又点了一次穿脱(留给它的收口),或已经换了角色(标记已清)。
        /// </summary>
        private void SendDeferredReads(int epoch, ulong playerId)
        {
            if (_bagReadDeferred && !BusyEquip && !BusyEquipmentCraft && !BusyMaterialReward && IsCurrent(epoch, playerId))
            { _bagReadDeferred = false; RequestBag(RequestedBagType); }
            if (_equipmentReadDeferred && !BusyEquip && !BusyEquipmentCraft && !BusyMaterialReward && IsCurrent(epoch, playerId))
            { _equipmentReadDeferred = false; ReadEquipment(playerId); }
        }

        /// <summary>Called only by the player's explicit arrange button, never on open.</summary>
        public void SortBag()
        {
            if (!PrepareRequest(out var playerId)) return;
            if (HasPendingEquipmentCraft) { FailBag(EquipmentCraftPendingText); return; }
            if (HasPendingMaterialReward) { FailBag(MaterialRewardPendingText); return; }
            if (BusyActivityReward) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0074)); return; }
            if (BusyMissionAction) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0075)); return; }
            if (BusyEquip) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0060)); return; }
            // 取回的回包整体覆盖人物背包并作废在途读取(_bagRequest),与整理共用这个序号:不能同时在途。
            if (BusyTemporary) { FailBag(TemporaryBusyText); return; }
            if (BusySort || BagLoading) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0078)); return; }
            if (Bag?.Layout == null) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0079)); return; }
            if (!Bag.Layout.CanSort || Bag.Layout.BagType > 1) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0080)); return; }

            int epoch = _epoch;
            int request = ++_bagRequest;
            uint bagType = Bag.Layout.BagType;
            BusySort = true;
            BagError = string.Empty;
            OnChanged?.Invoke();
            _net.Call(SceneBagClientPlayerRpc.SortBagMessageId,
                new SortBagRequest { BagType = bagType }, SortBagResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _bagRequest) return;
                    BusySort = false;
                    if (HasTip(response.ErrorMessage)) { FailBag(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0081), response.ErrorMessage)); return; }
                    if (!ValidBag(response.Bag, bagType)) { FailBag(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0082)); return; }
                    _bags[bagType] = response.Bag;
                    BagError = string.Empty;
                    OnChanged?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _bagRequest) return;
                    BusySort = false;
                    FailBag(error);
                });
        }

        public void RequestMissions()
        {
            if (!PrepareRequest(out var playerId)) return;
            if (BusyMissionAction) return;
            int epoch = _epoch;
            int request = ++_missionRequest;
            MissionsLoading = true;
            MissionsError = string.Empty;
            OnChanged?.Invoke();
            // 加载通知可重入换角、换连接、释放或更新读取；不能把外层旧意图发到新主体。
            if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
            _net.Call(SceneMissionClientPlayerRpc.GetMissionListMessageId,
                new GetMissionListRequest(), GetMissionListResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
                    MissionsLoading = false;
                    if (HasTip(response.ErrorMessage)) { FailMissions(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0083), response.ErrorMessage)); return; }
                    Missions = response;
                    MissionTracking.UpdateSnapshot(response);
                    MissionsError = string.Empty;
                    OnChanged?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
                    MissionsLoading = false;
                    FailMissions(error);
                });
        }

        public void RequestActivities()
        {
            if (!PrepareRequest(out var playerId)) return;
            if (BusyMissionAction) return;
            if (BusyActivityReward) return;
            int epoch = _epoch;
            int request = ++_activityRequest;
            ActivitiesLoading = true;
            ActivitiesError = string.Empty;
            OnChanged?.Invoke();
            _net.Call(SceneActivityClientPlayerRpc.GetActivityListMessageId,
                new GetActivityListRequest(), GetActivityListResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _activityRequest) return;
                    ActivitiesLoading = false;
                    if (HasTip(response.ErrorMessage)) { FailActivities(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0084), response.ErrorMessage)); return; }
                    Activities = response;
                    ActivitiesError = string.Empty;
                    OnChanged?.Invoke();
                    if (IsCurrent(epoch, playerId)) RecoverActivityReward();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _activityRequest) return;
                    ActivitiesLoading = false;
                    FailActivities(error);
                });
        }

        public void AcceptMission(uint scope, uint missionId) => PerformMissionAction(scope, missionId, false);

        public void ClaimMissionReward(uint scope, uint missionId) => PerformMissionAction(scope, missionId, true);

        private void PerformMissionAction(uint scope, uint missionId, bool claim)
        {
            if (!PrepareRequest(out var playerId)) return;
            if (HasPendingEquipmentCraft) { FailMissions(EquipmentCraftPendingText); return; }
            if (HasPendingMaterialReward) { FailMissions(MaterialRewardPendingText); return; }
            if (BusyMissionAction) return;
            if (BusyActivityReward) { FailMissions(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0074)); return; }
            if (BusySort) { FailMissions(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0059)); return; }
            if (BusyEquip) { FailMissions(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0060)); return; }
            PlayerMissionInfo mission = null;
            if (Missions != null)
                foreach (var entry in Missions.Missions)
                    if (entry.Scope == scope && entry.MissionId == missionId) { mission = entry; break; }
            bool allowed = mission != null && (claim ? mission.CanClaim : mission.CanAccept);
            if (!claim && mission == null && Activities != null)
                foreach (var activity in Activities.Activities)
                    if (activity.MissionScope == scope && activity.MissionId == missionId && activity.CanParticipate) { allowed = true; break; }
            if (missionId == 0 || !allowed)
            {
                FailMissions(!string.IsNullOrWhiteSpace(mission?.UnavailableReason) ? UiText.ResolveServerText(mission.UnavailableReason) :
                    claim ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0085) : UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0086));
                return;
            }

            int epoch = _epoch;
            int request = ++_missionRequest;
            ++_activityRequest;
            MissionsLoading = ActivitiesLoading = false;
            BusyMissionAction = true;
            MissionsError = string.Empty;
            OnChanged?.Invoke();
            if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
            _net.Call(claim ? SceneMissionClientPlayerRpc.ClaimMissionRewardMessageId :
                    SceneMissionClientPlayerRpc.AcceptMissionMessageId,
                new MissionActionRequest { Scope = scope, MissionId = missionId }, GetMissionListResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
                    BusyMissionAction = false;
                    if (HasTip(response.ErrorMessage))
                    { FailMissions(DescribeTip(claim ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0087) : UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0088), response.ErrorMessage)); return; }
                    Missions = response;
                    MissionTracking.UpdateSnapshot(response);
                    MissionsError = string.Empty;
                    OnChanged?.Invoke();
                    if (!IsCurrent(epoch, playerId)) return;
                    RequestActivities();
                    if (claim && IsCurrent(epoch, playerId)) RequestBag(RequestedBagType);
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId) || request != _missionRequest) return;
                    BusyMissionAction = false;
                    FailMissions(error);
                });
        }
        private bool PrepareRequest(out ulong playerId)
        {
            playerId = _net.PlayerId;
            if (_disposed) return false;
            if (!ReferenceEquals(_observedConnection, _connectionIdentity()))
            {
                _observedConnection = _connectionIdentity();
                ClearSnapshots();
            }
            if (_snapshotPlayerId != 0 && _snapshotPlayerId != playerId) ClearSnapshots();
            if (!_net.IsReady || playerId == 0)
            {
                string error = UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0089);
                BagError = _equipmentReadError = MissionsError = ActivitiesError = error;
                _equipActionError = string.Empty;
                // 临时格面板的状态行读 TemporaryError:不一起写的话,未就绪时点「取回」什么都不显示,像没点上(2026-11-26)。
                _temporaryReadError = error;
                _temporaryActionError = string.Empty;
                OnChanged?.Invoke();
                OnError?.Invoke(error);
                return false;
            }
            _snapshotPlayerId = playerId;
            // 任何资产入口都先发现磁盘未决意图，不能等主循环第一次恢复后才拦截。
            int preparedEpoch = _epoch;
            RestoreEquipmentCraft(playerId);
            if (!IsCurrent(preparedEpoch, playerId)) return false;
            RestoreMaterialReward(playerId);
            return IsCurrent(preparedEpoch, playerId);
        }

        private bool IsCurrent(int epoch, ulong playerId)
            => !_disposed && _epoch == epoch && _net.IsReady && _net.PlayerId == playerId
                && ReferenceEquals(_observedConnection, _connectionIdentity());

        private static bool ValidBag(BagInfo bag, uint bagType)
            => bag?.Layout != null && bag.Layout.BagType == bagType;

        private static bool HasTip(TipInfoMessage tip) => tip != null && tip.Id != 0;

        private static string DescribeTip(string operation, TipInfoMessage tip)
            => UiText.Format(UiTextIds.GAME_PLAYERFEATURES_0090,operation,tip.Id);

        // 发包前的本地拒绝与服务器的拒绝说的是同一件事,用同一句话:下面这几句各只写一处,
        // DescribeEquipTip 的对应码与本地拒绝都引用它(逐字镜像 Tip.xlsx,表改了改这里)。
        private static string ItemNotFoundText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0091);
        private static string EnhanceUnavailableText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0092);
        private static string EnhanceMaxLevelText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0093);
        private static string GemNotOwnedText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0094);
        private static string GemSocketInvalidText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0095);
        private static string GemSocketOccupiedText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0096);
        private static string GemSocketEmptyText => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0097);

        /// <summary>
        /// 装备域 tip 文案:逐字镜像服务端 data/tip/Tip.xlsx 的 //equip_error 组
        /// (docs/design/equipment-attributes.md §2.7、equipment-enhance-inlay.md §2.5),表改了要同步这里。
        /// 码只写生成枚举名、不抄数字(号由导表器发,下次导表可能变)。
        /// 未收录的码(别的域透传过来的,或表里新加的)退回本类既有的「操作（错误码 N）」口径。
        /// </summary>
        public static string DescribeEquipTip(string operation, TipInfoMessage tip)
        {
            if (!HasTip(tip)) return operation;
            string text = tip.Id switch
            {
                (uint)equip_error.KEquipItemNotFound => ItemNotFoundText,
                (uint)equip_error.KEquipNotEquipment => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0098),
                (uint)equip_error.KEquipLevelNotEnough => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0099),
                (uint)equip_error.KEquipClassMismatch => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0100),
                (uint)equip_error.KEquipNoSlot => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0101),
                (uint)equip_error.KEquipNotEquipped => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0102),
                (uint)equip_error.KEquipBagFull => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0103),
                (uint)equip_error.KEquipInBattle => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0104),
                (uint)equip_error.KEquipFrozen => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0105),
                (uint)equip_error.KEquipGrantInvalid => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0106),
                (uint)equip_error.KEquipInternalError => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0107),
                (uint)equip_error.KEquipEnhanceUnavailable => EnhanceUnavailableText,
                (uint)equip_error.KEquipEnhanceMaxLevel => EnhanceMaxLevelText,
                (uint)equip_error.KEquipEnhanceMaterialNotEnough => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0108),
                // 契约 §0-1 把 kCurrencyGold 叫「银两」(背包页、属性、宠物同口径)。Tip.xlsx 这一行若仍写「金币」,客户端先改叫法。
                (uint)equip_error.KEquipEnhanceGoldNotEnough => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0109),
                (uint)equip_error.KEquipGemNotGem => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0110),
                (uint)equip_error.KEquipGemNotOwned => GemNotOwnedText,
                (uint)equip_error.KEquipGemSocketInvalid => GemSocketInvalidText,
                (uint)equip_error.KEquipGemSocketOccupied => GemSocketOccupiedText,
                (uint)equip_error.KEquipGemSocketEmpty => GemSocketEmptyText,
                (uint)equip_error.KEquipGemTypeMismatch => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0111),
                (uint)equip_error.KEquipGemBagFull => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0112),
                // 发包时的期望等级与服务器的有效等级对不上(本地快照过期,或这是一次旧请求的重发):
                // 什么都没扣、没掷骰。两份快照随即重拉(IsRuleRejection 不收它),玩家看过新等级再决定点不点。
                (uint)equip_error.KEquipEnhanceLevelChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0113),
                (uint)equip_error.KEquipAffixAlreadyMaxQuality => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0114),
                (uint)equip_error.KEquipAffixPolishExempt => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0115),
                (uint)equip_error.KEquipAffixSlotEmpty => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0116),
                (uint)equip_error.KEquipAffixReforgeSame => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0117),
                (uint)equip_error.KEquipBindConfirmRequired => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0118),
                (uint)equip_error.KEquipPolishPityChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0119),
                (uint)equip_error.KEquipCraftGoldNotEnough => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0120),
                (uint)equip_error.KEquipProxyMasterUnavailable => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0121),
                (uint)equip_error.KEquipProxyFeeChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0186),
                (uint)equip_error.KEquipLoadoutSchemeInvalid => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0122),
                (uint)equip_error.KEquipLoadoutMaxUnlocked => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0123),
                (uint)equip_error.KEquipLoadoutVersionChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0124),
                (uint)equip_error.KEquipLoadoutDiamondNotEnough => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0125),
                (uint)equip_error.KEquipLoadoutNameInvalid => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0126),
                (uint)equip_error.KEquipLoadoutDuplicateItem => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0127),
                (uint)equip_error.KEquipLoadoutSlotUnavailable => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0128),
                (uint)equip_error.KEquipLoadoutUnlockCountChanged => UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0129),
                _ => null,
            };
            return text == null ? DescribeTip(operation, tip) : $"{operation}:{text}";
        }

        /// <summary>
        /// 这个拒绝码是否只说明「规则不允许」:服务器没有动过状态,本地快照也没有被证明过期,不必重新拉取。
        /// gate 限流同理(包没有到 scene)。其余的码一律按「需要重新同步」处理:物品不存在 / 未穿戴说明本地
        /// 快照已经过期;内部故障与别的域透传过来的码不知道服务器停在哪一步 —— 服务端 player_bag_handler.cpp
        /// 的 ReplyInventoryAndEquipment 在「穿脱已生效但快照建不出来」时就是回一个码,并约定客户端重新 GetBag。
        /// 强化 / 镶嵌 / 取下的码同一个判据:宝石类型不符、背包放不下取下的宝石,数据层没有在本地拦,
        /// 服务器这么说不代表快照过期,不拉;满级 / 强化未开放 / 孔位不存在 / 已占用 / 为空 / 没有这颗宝石
        /// 是发包前已经按本地快照拦过的情形(「不是宝石」则是候选列表本该排除的),服务器还这么说就是快照过期,要拉。
        /// </summary>
        /// <param name="knownAtSend">
        /// 强化发包那一刻,本地快照按 EquipBagModel.CheckEnhance 得出的判断(其它操作不传)。
        /// 金币 / 材料不足的两个码:服务器的说法与它一致 = 本来就知道不够,不拉;不一致 = 本地以为够
        /// (或以为缺的是另一样),快照已过期,拉。CheckEnhance 的检查顺序与服务器相同(先材料后金币),所以可以逐码比对。
        /// 「无法强化」同理:本地快照本来就没有下一级预览(实例未初始化,或下一级是必败的行 —— 这两种情形服务器
        /// 不给预览、也照样拒)= 与本地一致,不拉(否则每点一次都白拉两份一模一样的快照);本地带着预览却被这样拒 = 快照过期,拉。
        /// </param>
        private static bool IsRuleRejection(uint tipId, EquipEnhanceCheck knownAtSend = EquipEnhanceCheck.Unknown) => tipId switch
        {
            (uint)equip_error.KEquipNotEquipment => true,
            (uint)equip_error.KEquipLevelNotEnough => true,
            (uint)equip_error.KEquipClassMismatch => true,
            (uint)equip_error.KEquipNoSlot => true,
            (uint)equip_error.KEquipBagFull => true,
            (uint)equip_error.KEquipInBattle => true,
            (uint)equip_error.KEquipFrozen => true,
            (uint)common_error.KRateLimitExceeded => true,
            (uint)equip_error.KEquipGemTypeMismatch => true,
            (uint)equip_error.KEquipGemBagFull => true,
            (uint)equip_error.KEquipEnhanceMaterialNotEnough => knownAtSend == EquipEnhanceCheck.MaterialNotEnough,
            (uint)equip_error.KEquipEnhanceGoldNotEnough => knownAtSend == EquipEnhanceCheck.GoldNotEnough,
            (uint)equip_error.KEquipEnhanceUnavailable => knownAtSend == EquipEnhanceCheck.Unavailable,
            // 等级变了 = 本地快照已被证明过期:重拉两份快照(服务端 equipment-enhance-inlay.md §6.1)。
            (uint)equip_error.KEquipEnhanceLevelChanged => false,
            _ => false,
        };

        /// <summary>
        /// 传输层 onError 串里是不是信封上的错误码(gate / 路由层写的,GameClient.Call 折算成 "server tip=N")。
        /// 其余的串("rpc timeout" / "disconnected" / "send failed: …" / "parse response: …")是传输层失败。
        /// </summary>
        private static bool TryParseEnvelopeTip(string error, out uint tipId)
        {
            tipId = 0;
            return error != null && error.StartsWith(EnvelopeTipPrefix, StringComparison.Ordinal)
                && uint.TryParse(error.Substring(EnvelopeTipPrefix.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out tipId)
                && tipId != 0;
        }

        /// <summary>当前查看的那一类背包会不会被穿脱回包整体覆盖(人物背包 / 装备栏)。</summary>
        private bool ViewingEquipAffectedBag
            => RequestedBagType == CharacterBagType || RequestedBagType == EquipmentBagType;

        private void FailBag(string message)
        {
            BagError = string.IsNullOrWhiteSpace(message) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0130) : message;
            OnChanged?.Invoke();
            OnError?.Invoke(BagError);
        }

        /// <summary>装备栏读取失败。</summary>
        private void FailEquipment(string message)
        {
            _equipmentReadError = string.IsNullOrWhiteSpace(message) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0131) : message;
            OnChanged?.Invoke();
            OnError?.Invoke(_equipmentReadError);
        }

        private static long DefaultNowMs() => MonotonicClock.ElapsedMilliseconds;

        /// <summary>装备类操作(穿上 / 卸下 / 强化 / 镶嵌 / 取下)失败,含发包前的本地拒绝。</summary>
        private void FailEquipAction(string message)
        {
            _equipActionError = string.IsNullOrWhiteSpace(message) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0131) : message;
            OnChanged?.Invoke();
            OnError?.Invoke(_equipActionError);
        }

        private void FailMissions(string message)
        {
            MissionsError = string.IsNullOrWhiteSpace(message) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0132) : message;
            OnChanged?.Invoke();
            OnError?.Invoke(MissionsError);
        }

        private void FailActivities(string message)
        {
            ActivitiesError = string.IsNullOrWhiteSpace(message) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0133) : message;
            OnChanged?.Invoke();
            OnError?.Invoke(ActivitiesError);
        }

        /// <summary>
        /// 仓库扩容(仅仓库)。报价取仓库快照的 NextExpandPriceDiamond,原样回传。上一次没回包之前的连点不发包也不报错。
        /// 带幂等键:超时或 1003 时原样重发一次,服务端按 (玩家, 键) 去重,不会扣两次。
        /// 失败原因与装备类操作共用背包页的状态行(<see cref="EquipmentError"/>);本地格数可能已经过期时再重拉一次仓库。
        /// </summary>
        public bool ExpandWarehouseCapacity(uint expectedCapacity, ulong expectedPriceDiamond)
        {
            if (!PrepareRequest(out var playerId) || _expandingWarehouse) return false;
            if (!ClientRequestKeys.TryCreate(out ulong requestKey))
            {
                FailEquipAction(ClientRequestKeys.UnavailableText);
                return false;
            }
            var request = new ExpandBagCapacityRequest
            {
                ClientRequestId = requestKey,
                BagType = WarehouseBagType,
                ExpectedCapacity = expectedCapacity,
                ExpectedPriceDiamond = expectedPriceDiamond,
            };
            int epoch = _epoch;
            bool resent = false;
            _expandingWarehouse = true;
            _equipActionError = string.Empty;
            OnChanged?.Invoke();
            if (!IsCurrent(epoch, playerId)) return false;

            void Reject(string message, bool capacityMayHaveChanged)
            {
                _expandingWarehouse = false;
                FailEquipAction(message);
                if (capacityMayHaveChanged && RequestedBagType == WarehouseBagType && IsCurrent(epoch, playerId))
                    RequestBag(WarehouseBagType);
            }
            void RejectTip(uint tipId)
            {
                if (tipId == (uint)common_error.KInvalidParameter) ClientRequestKeys.ReportKeyReused("ExpandBagCapacity");
                Reject(DescribeTip(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0134), new TipInfoMessage { Id = tipId }),
                    tipId == (uint)bag_error.KBagExpandPriceChanged || tipId == (uint)bag_error.KBagExpandMaxReached
                    || tipId == (uint)common_error.KServiceUnavailable);
            }
            void Send() => _net.Call(MessageIds.ExpandBagCapacity, request, ExpandBagCapacityResponse.Parser,
                response =>
                {
                    if (!IsCurrent(epoch, playerId)) return;
                    if (HasTip(response.ErrorMessage)) { RejectTip(response.ErrorMessage.Id); return; }
                    // 没有 tip 却缺快照:扩容已经生效,只是没带回来。
                    if (!ValidBag(response.Bag, WarehouseBagType)) { Reject(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0062), true); return; }
                    _expandingWarehouse = false;
                    _bags[WarehouseBagType] = response.Bag;
                    OnChanged?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(epoch, playerId)) return;
                    if (!resent && ClientRequestKeys.ShouldResendOnce(error)) { resent = true; Send(); return; }
                    // 重发过说明首发结果不明:重发被限流之类确定拒绝,也不能当成这次没扩过。
                    if (!resent && TryParseEnvelopeTip(error, out uint tipId)) RejectTip(tipId);
                    else Reject(UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0135), true);
                });
            Send();
            return true;
        }

        private void HandleDisconnected()
        {
            if (_disposed) return;
            ClearSnapshots();
        }

        private void ClearSnapshots()
        {
            ++_epoch;
            ResetActivityRewardSession();
            ResetEquipmentCraftSession();
            ResetMaterialRewardSession();
            ResetEquipLoadoutSession();
            ResetTemporarySession();
            _snapshotPlayerId = 0;
            Array.Clear(_bags, 0, _bags.Length);
            Missions = null;
            MissionTracking.Clear();
            Activities = null;
            BagLoading = EquipmentLoading = MissionsLoading = ActivitiesLoading = false;
            BusySort = BusyEquip = BusyMissionAction = _expandingWarehouse = false;
            _bagReadDeferred = _equipmentReadDeferred = false;
            BagError = _equipmentReadError = _equipActionError = MissionsError = ActivitiesError = string.Empty;
            LastEnhanceOutcome = null;
            RequestedBagType = 0;
            OnChanged?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _net.Disconnected -= HandleDisconnected;
            ClearSnapshots();
            if (ReferenceEquals(Instance, this)) Instance = null;
            OnChanged = null;
            OnError = null;
            OnEnhanceResult = null;
            OnActivityRewardClaimed = null;
            OnEquipmentCraftApplied = null;
            OnMaterialRewardClaimed = null;
            OnEquipLoadoutSwitched = null;
            OnEquipLoadoutUnlocked = null;
        }
    }
}
