using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Jubaozhai;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using TradePb = Trade;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Skills
{
    /// <summary>
    /// 率土式分卷宗技能制书、未学书架研习/拆页与主城名匠代打摊位的客户端业务适配器。
    /// 严格遵守服务端权威原则：材料余额、卷宗池、书架、熟练度与摊位列表全部以服务端快照为准；
    /// 写请求携带幂等键与 expected_revision，弱网结果未知时保留原请求字节重放，不换键重扣。
    /// </summary>
    public sealed class SkillCraftClient : IDisposable
    {
        public static SkillCraftClient Instance { get; private set; }

        public static string NotInGameMessage => UiText.Get(UiTextIds.GAME_SKILLS_0091);
        public static string LoadingMessage => UiText.Get(UiTextIds.GAME_SKILLS_0092);
        public static string DisconnectedMessage => UiText.Get(UiTextIds.GAME_SKILLS_0093);
        public static string PendingWriteText => UiText.Get(UiTextIds.GAME_SKILLS_0094);
        public static string BattleBlockedText => UiText.Get(UiTextIds.GAME_SKILLS_0095);
        private const int MaxAutoRecoveryAttempts = 3;
        private const long MinWriteIntervalMs = 800;
        private const uint WantedListPageSize = 50;          // trade 一页上限 50
        private const long WantedFollowUpIntervalMs = 2000;
        private const int MaxWantedFollowUpPolls = 15;        // 约 30 秒仍没结论就停,提示稍后刷新

        private enum PendingKind
        {
            None = 0, Craft = 1, Learn = 2, Dismantle = 3, Seal = 4, Unseal = 5,
            ClaimMilestone = 6, BatchDismantle = 7, PostWanted = 8, CancelWanted = 9, FulfillWanted = 10,
        }

        private sealed class PendingRequest
        {
            public PendingKind Kind;
            public CraftSkillBookRequest Craft;
            public LearnSkillBookRequest Learn;
            public DismantleSkillBookRequest Dismantle;
            public SealSkillBookRequest Seal;
            public UnsealSkillBookRequest Unseal;
            public ClaimScrollCollectionMilestoneRequest ClaimMilestone;
            public BatchDismantleSkillBooksRequest BatchDismantle;
            // 悬赏求书三种走 trade 求购单(kind 7):发榜、揭榜的请求号是字符串;撤单只带订单号,CancelCommerceOrder 按订单幂等。
            public TradePb.CreateWantedSkillBookOrderRequest PostWanted;
            public TradePb.CancelCommerceOrderRequest CancelWanted;
            public TradePb.FulfillWantedSkillBookOrderRequest FulfillWanted;
            public string EncodedRecord;
            public ulong ClientRequestId => Kind switch
            {
                PendingKind.Craft => Craft?.ClientRequestId ?? 0,
                PendingKind.Learn => Learn?.ClientRequestId ?? 0,
                PendingKind.Dismantle => Dismantle?.ClientRequestId ?? 0,
                PendingKind.Seal => Seal?.ClientRequestId ?? 0,
                PendingKind.Unseal => Unseal?.ClientRequestId ?? 0,
                PendingKind.ClaimMilestone => ClaimMilestone?.ClientRequestId ?? 0,
                PendingKind.BatchDismantle => BatchDismantle?.ClientRequestId ?? 0,
                _ => 0,
            };
            // 恢复记录按种类核对身份字段齐全;trade 的三种没有 64 位键。
            public bool HasIdentity => Kind switch
            {
                PendingKind.PostWanted => !string.IsNullOrEmpty(PostWanted?.ClientRequestId),
                PendingKind.CancelWanted => !string.IsNullOrEmpty(CancelWanted?.OrderId),
                PendingKind.FulfillWanted => !string.IsNullOrEmpty(FulfillWanted?.ClientRequestId)
                    && !string.IsNullOrEmpty(FulfillWanted.OrderId) && FulfillWanted.SealedItemId != 0,
                _ => ClientRequestId != 0,
            };
            public string Label => Kind switch
            {
                PendingKind.Craft => UiText.Get(UiTextIds.GAME_SKILLS_0096),
                PendingKind.Learn => UiText.Get(UiTextIds.GAME_SKILLS_0097),
                PendingKind.Dismantle => UiText.Get(UiTextIds.GAME_SKILLS_0098),
                PendingKind.Seal => UiText.Get(UiTextIds.GAME_SKILLS_0099),
                PendingKind.Unseal => UiText.Get(UiTextIds.GAME_SKILLS_0100),
                PendingKind.ClaimMilestone => UiText.Get(UiTextIds.GAME_SKILLS_0101),
                PendingKind.BatchDismantle => UiText.Get(UiTextIds.GAME_SKILLS_0102),
                PendingKind.PostWanted => UiText.Get(UiTextIds.GAME_SKILLS_0103),
                PendingKind.CancelWanted => UiText.Get(UiTextIds.GAME_SKILLS_0104),
                PendingKind.FulfillWanted => UiText.Get(UiTextIds.GAME_SKILLS_0105),
                _ => UiText.Get(UiTextIds.GAME_SKILLS_0106),
            };
        }

        // 发榜之后等托管有结论、揭榜之后等交书有结论:按同一请求号重发原请求查(trade 对同号重发回当前结果,不会再扣一次)。
        // 只在内存里跟,不占待确认写槽:交付可能要等发榜人腾出背包,不能因此锁住制书写操作;
        // 客户端重启后不再跟,服务端照常办完,刷新悬赏榜与背包即可看到结果。
        private sealed class WantedFollowUp
        {
            public TradePb.CreateWantedSkillBookOrderRequest Post;
            public TradePb.FulfillWantedSkillBookOrderRequest Fulfill;
            public int Polls;
            public long NextPollAtMs;
        }

        // 书架书揭榜 = 先在 scene 免费封卷,封卷回包带回道具号后立刻揭榜。
        private sealed class SealThenFulfill
        {
            public ulong SealRequestId;
            public string OrderId;
        }

        private readonly struct RequestStamp
        {
            public readonly long Epoch, Id;
            public readonly ulong Player;
            public readonly object Connection;
            public RequestStamp(long epoch, long id, ulong player, object connection)
            { Epoch = epoch; Id = id; Player = player; Connection = connection; }
        }

        private static readonly System.Diagnostics.Stopwatch MonotonicClock = System.Diagnostics.Stopwatch.StartNew();

        private readonly IBattleTransport _net;
        private readonly IRpcChannel _rpc;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<bool> _writesBlocked;
        private Func<long> _nowMs = () => MonotonicClock.ElapsedMilliseconds;
        private object _connection;
        private ulong _player;
        private long _epoch, _serial, _activeRead, _activeWrite, _activeStallRead, _activeWantedRead, _activeMyWantedRead, _activeFollowUp;
        private bool _disposed;

        private SkillCraftingStateSnapshot _state;
        private readonly List<CraftProxyStallInfo> _proxyStalls = new();
        private readonly List<TradePb.WantedSkillBookOrderView> _wantedOrders = new();
        private readonly List<TradePb.WantedSkillBookOrderView> _myWantedOrders = new();
        private string _wantedOrdersNextCursor = string.Empty;
        private WantedFollowUp _followUp;
        private SealThenFulfill _sealThenFulfill;
        private PendingRequest _pending;
        private ulong _recoveryPlayer;
        private bool _recoveryBlocked;
        private int _autoRecoveryAttempts;
        private long _nextAutoRecoveryAtMs;
        private long? _lastWriteSendMs;

        public DurableRequestFileStore RecoveryStore { get; set; }
        public Func<long> NowMs
        {
            get => _nowMs;
            set => _nowMs = value ?? (() => MonotonicClock.ElapsedMilliseconds);
        }

        public SkillCraftingStateSnapshot State => _state?.Clone();
        public IReadOnlyList<CraftProxyStallInfo> ProxyStalls
        {
            get
            {
                var copy = new List<CraftProxyStallInfo>(_proxyStalls.Count);
                foreach (var stall in _proxyStalls) copy.Add(stall.Clone());
                return copy;
            }
        }
        /// <summary>公开悬赏榜(trade 全服,只列挂榜中的单,悬赏额从高到低)。</summary>
        public IReadOnlyList<TradePb.WantedSkillBookOrderView> WantedOrders => CloneOrders(_wantedOrders);
        /// <summary>本人还没结案的悬赏单(含托管中、交易中、交付中)。</summary>
        public IReadOnlyList<TradePb.WantedSkillBookOrderView> MyWantedOrders => CloneOrders(_myWantedOrders);
        public bool HasMoreWantedOrders => !string.IsNullOrEmpty(_wantedOrdersNextCursor);
        /// <summary>发榜或揭榜之后还在等服务端给出结论。</summary>
        public bool WantedFollowUpActive => _followUp != null || _sealThenFulfill != null;

        public bool IsConnected => !_disposed && _net.IsReady && _net.PlayerId != 0;
        public ulong SelfPlayerId => IsConnected ? _net.PlayerId : 0;
        public bool IsLoading => _activeRead != 0;
        public bool IsBusy => _activeWrite != 0;
        public bool ProxyStallsLoading => _activeStallRead != 0;
        public bool WantedOrdersLoading => _activeWantedRead != 0 || _activeMyWantedRead != 0;
        public bool HasPendingWrite => _pending != null || _recoveryBlocked;
        public bool HasUnreadProxyDigest => _state?.UnreadProxyDigest != null &&
            (_state.UnreadProxyDigest.OrdersCompleted > 0
             || _state.UnreadProxyDigest.NetGoldEarned > 0
             || _state.UnreadProxyDigest.NewlyUnlockedTitleMask != 0);
        public string PendingWriteLabel => _pending?.Label ?? string.Empty;
        public string Message { get; private set; } = NotInGameMessage;
        public string Error { get; private set; } = string.Empty;

        public event Action Changed;
        public event Action<CraftSkillBookResponse> BookCrafted;
        public event Action<LearnSkillBookResponse> BookLearned;
        public event Action<DismantleSkillBookResponse> BookDismantled;
        public event Action<SealSkillBookResponse> BookSealed;
        public event Action<UnsealSkillBookResponse> BookUnsealed;
        public event Action<ClaimScrollCollectionMilestoneResponse> ScrollMilestoneClaimed;
        public event Action<BatchDismantleSkillBooksResponse> BooksBatchDismantled;
        public event Action<TradePb.WantedSkillBookOrderView> WantedOrderPosted;
        public event Action<TradePb.CommerceOrderView> WantedOrderCanceled;
        /// <summary>这一次揭榜有了结论(成交、书不符已退回、书没扣到):背包与银两以服务端为准,订阅方重拉。</summary>
        public event Action WantedFulfillConcluded;
        public event Action<AckCraftProxyDigestResponse> ProxyDigestAcked;

        public SkillCraftClient(IBattleTransport transport, IRpcChannel rpc,
            Func<object> connectionIdentity = null, Func<bool> writesBlocked = null)
        {
            _net = transport ?? throw new ArgumentNullException(nameof(transport));
            _rpc = rpc ?? throw new ArgumentNullException(nameof(rpc));
            _connectionIdentity = connectionIdentity ?? (() => transport);
            _writesBlocked = writesBlocked;
            _connection = _connectionIdentity();
            _player = _net.PlayerId;
            _net.Disconnected += HandleDisconnected;
        }

        public static SkillCraftClient Attach(IBattleTransport transport, IRpcChannel rpc,
            Func<object> connectionIdentity = null, Func<bool> writesBlocked = null)
        {
            Instance?.Dispose();
            var client = new SkillCraftClient(transport, rpc, connectionIdentity, writesBlocked);
            Instance = client;
            return client;
        }

        public void RefreshState()
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            RestorePending(_net.PlayerId);
            if (_activeRead != 0 || _activeWrite != 0) return;

            var stamp = Capture();
            _activeRead = stamp.Id;
            Error = string.Empty;
            Message = LoadingMessage;
            Changed?.Invoke();

            SceneSkillClientPlayerRpc.GetSkillCraftingState(_rpc, new GetSkillCraftingStateRequest(),
                (status, response) =>
                {
                    if (!CurrentRead(stamp)) return;
                    _activeRead = 0;
                    if (!status.IsOk)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0107) + DescribeFailure(status));
                        return;
                    }
                    if (response == null)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0108));
                        return;
                    }
                    if (HasTip(response.ErrorMessage))
                    {
                        Fail(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0109), response.ErrorMessage));
                        return;
                    }
                    if (response.State == null)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0110));
                        return;
                    }
                    _state = response.State.Clone();
                    Error = string.Empty;
                    Message = HasPendingWrite ? PendingWriteText : string.Empty;
                    Changed?.Invoke();
                });
        }

        public void RefreshProxyStalls()
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            if (_activeStallRead != 0) return;

            var stamp = Capture();
            _activeStallRead = stamp.Id;
            Changed?.Invoke();

            SceneSkillClientPlayerRpc.ListCraftProxyStalls(_rpc, new ListCraftProxyStallsRequest(),
                (status, response) =>
                {
                    if (!CurrentStallRead(stamp)) return;
                    _activeStallRead = 0;
                    if (!status.IsOk)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0111) + DescribeFailure(status));
                        return;
                    }
                    if (response == null)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0112));
                        return;
                    }
                    if (HasTip(response.ErrorMessage))
                    {
                        Fail(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0113), response.ErrorMessage));
                        return;
                    }
                    _proxyStalls.Clear();
                    foreach (var stall in response.Stalls)
                        if (stall != null && stall.MasterPlayerId != 0) _proxyStalls.Add(stall.Clone());
                    Error = string.Empty;
                    Changed?.Invoke();
                });
        }

        /// <summary>
        /// 摊位列表里这位宗师此刻给本人的代制报价:同队免费为 0;亲自制书、或列表里没有这位宗师也是 0。
        /// 界面显示和下单时带给服务器的「愿付上限」都取这里:服务器实际收得比它贵就拒绝,不会多扣。
        /// </summary>
        public ulong QuotedScrollProxyFee(ulong masterPlayerId)
        {
            if (masterPlayerId == 0) return 0;
            foreach (var stall in _proxyStalls)
                if (stall.MasterPlayerId == masterPlayerId)
                    return stall.ViewerGetsFreeProxy ? 0UL : stall.ProxyScrollFeeGold;
            return 0;
        }

        public void CraftRegularRandom(uint scrollId, ulong proxyMasterPlayerId = 0)
            => SubmitCraft(CraftSkillBookRequest.Types.CraftMode.RandomRegular, scrollId, 0, proxyMasterPlayerId);

        public void CraftRegularTargeted(uint scrollId, uint targetSkillTableId, ulong proxyMasterPlayerId = 0)
            => SubmitCraft(CraftSkillBookRequest.Types.CraftMode.TargetedRegular, scrollId, targetSkillTableId, proxyMasterPlayerId);

        public void CraftRareTargeted(uint scrollId, uint targetSkillTableId, ulong proxyMasterPlayerId = 0)
            => SubmitCraft(CraftSkillBookRequest.Types.CraftMode.TargetedRare, scrollId, targetSkillTableId, proxyMasterPlayerId);

        public void LearnBook(ulong bookId, ulong petId = 0)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (bookId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0114)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new LearnSkillBookRequest
            {
                BookId = bookId,
                PetId = petId,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.Learn, Learn = request });
        }

        public void DismantleBook(ulong bookId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (bookId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0115)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new DismantleSkillBookRequest
            {
                BookId = bookId,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.Dismantle, Dismantle = request });
        }

        public void SealBook(ulong bookId) => SubmitSeal(bookId, null);

        private void SubmitSeal(ulong bookId, string fulfillOrderId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (bookId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0116)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new SealSkillBookRequest
            {
                BookId = bookId,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            // 先记下「封卷后揭榜」再发送:回包可能在发送调用里同步回来。
            _sealThenFulfill = fulfillOrderId == null ? null : new SealThenFulfill { SealRequestId = key, OrderId = fulfillOrderId };
            if (!StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.Seal, Seal = request }))
                _sealThenFulfill = null;
        }

        public void UnsealBook(ulong itemId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (itemId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0117)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new UnsealSkillBookRequest
            {
                ItemId = itemId,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.Unseal, Unseal = request });
        }

        public void SetProxyStall(bool open, ulong forgeFeeGold, ulong scrollFeeGold,
            uint masterShowcaseTag = 0, uint equippedCraftTitleId = 0, bool teamFreeProxy = false)
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            if (_writesBlocked?.Invoke() == true) { Notice(BattleBlockedText); return; }
            if (_activeWrite != 0 || _activeRead != 0) return;

            var stamp = Capture();
            _activeWrite = stamp.Id;
            Error = string.Empty;
            Message = open ? UiText.Get(UiTextIds.GAME_SKILLS_0118) : UiText.Get(UiTextIds.GAME_SKILLS_0119);
            Changed?.Invoke();

            var request = new SetCraftProxyStallRequest
            {
                Open = open,
                ProxyForgeFeeGold = open ? forgeFeeGold : 0,
                ProxyScrollFeeGold = open ? scrollFeeGold : 0,
                MasterShowcaseTag = masterShowcaseTag,
                EquippedCraftTitleId = equippedCraftTitleId,
                TeamFreeProxy = teamFreeProxy,
            };
            SceneSkillClientPlayerRpc.SetCraftProxyStall(_rpc, request,
                (status, response) =>
                {
                    if (!CurrentWrite(stamp)) return;
                    _activeWrite = 0;
                    if (!status.IsOk)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0120) + DescribeFailure(status));
                        return;
                    }
                    if (response == null)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0121));
                        return;
                    }
                    if (response.State != null) _state = response.State.Clone();
                    if (HasTip(response.ErrorMessage))
                    {
                        Fail(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0122), response.ErrorMessage));
                        return;
                    }
                    Error = string.Empty;
                    Message = open
                        ? UiText.Get(UiTextIds.GAME_SKILLS_0123)
                        : UiText.Get(UiTextIds.GAME_SKILLS_0124);
                    Changed?.Invoke();
                });
        }

        public void AckProxyDigest()
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            if (_writesBlocked?.Invoke() == true) { Notice(BattleBlockedText); return; }
            if (_activeWrite != 0 || _activeRead != 0) return;

            var stamp = Capture();
            _activeWrite = stamp.Id;
            Error = string.Empty;
            Message = UiText.Get(UiTextIds.GAME_SKILLS_0125);
            Changed?.Invoke();

            SceneSkillClientPlayerRpc.AckCraftProxyDigest(_rpc, new AckCraftProxyDigestRequest(),
                (status, response) =>
                {
                    if (!CurrentWrite(stamp)) return;
                    _activeWrite = 0;
                    if (!status.IsOk)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0126) + DescribeFailure(status));
                        return;
                    }
                    if (response == null)
                    {
                        Fail(UiText.Get(UiTextIds.GAME_SKILLS_0127));
                        return;
                    }
                    if (response.State != null) _state = response.State.Clone();
                    if (HasTip(response.ErrorMessage))
                    {
                        Fail(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0128), response.ErrorMessage));
                        return;
                    }
                    Error = string.Empty;
                    Message = UiText.Get(UiTextIds.GAME_SKILLS_0129);
                    Changed?.Invoke();
                    if (Current(stamp)) ProxyDigestAcked?.Invoke(response.Clone());
                });
        }

        public void ClaimScrollMilestone(uint scrollId, uint milestoneTier)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (scrollId == 0 || (milestoneTier != 1 && milestoneTier != 2))
            { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0130)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new ClaimScrollCollectionMilestoneRequest
            {
                ScrollId = scrollId,
                MilestoneTier = milestoneTier,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.ClaimMilestone, ClaimMilestone = request });
        }

        public void BatchDismantleBooks(IEnumerable<ulong> bookIds)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            var ids = new List<ulong>();
            if (bookIds != null)
            {
                var seen = new HashSet<ulong>();
                foreach (ulong id in bookIds)
                    if (id != 0 && seen.Add(id)) ids.Add(id);
            }
            if (ids.Count == 0 || ids.Count > 20)
            { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0131)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new BatchDismantleSkillBooksRequest
            {
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
            };
            request.BookIds.AddRange(ids);
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.BatchDismantle, BatchDismantle = request });
        }

        /// <summary>刷新悬赏榜:公开榜从第一页取(nextPage = true 按游标续取下一页);取第一页时一并刷新本人的悬赏单。</summary>
        public void RefreshWantedOrders(bool nextPage = false)
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            if (!nextPage) RefreshMyWantedOrders();
            if (_activeWantedRead != 0 || (nextPage && !HasMoreWantedOrders)) return;

            var stamp = Capture();
            _activeWantedRead = stamp.Id;
            Changed?.Invoke();
            // 技能筛选是服务端页内过滤、一页可能不满;这里不筛,按悬赏额从高到低整页取,空游标表示没有下一页。
            var request = new TradePb.ListWantedSkillBookOrdersRequest
            {
                Cursor = nextPage ? _wantedOrdersNextCursor : string.Empty,
                Limit = WantedListPageSize,
            };
            ClientPlayerJubaozhaiRpc.ListWantedSkillBookOrders(_rpc, request, (status, response) =>
            {
                if (!CurrentWantedRead(stamp)) return;
                _activeWantedRead = 0;
                if (!ReadWantedList(UiText.Get(UiTextIds.GAME_SKILLS_0132), status, response)) return;
                if (!nextPage) _wantedOrders.Clear();
                AppendOrders(_wantedOrders, response.Orders);
                _wantedOrdersNextCursor = response.NextCursor ?? string.Empty;
                Error = string.Empty;
                Changed?.Invoke();
            });
        }

        public void RefreshMyWantedOrders()
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            if (_activeMyWantedRead != 0) return;

            var stamp = Capture();
            _activeMyWantedRead = stamp.Id;
            Changed?.Invoke();
            // 每人同时至多 3 张没结案的单,一页取完。
            var request = new TradePb.ListWantedSkillBookOrdersRequest { OnlyMine = true, Limit = WantedListPageSize };
            ClientPlayerJubaozhaiRpc.ListWantedSkillBookOrders(_rpc, request, (status, response) =>
            {
                if (!Current(stamp) || stamp.Id != _activeMyWantedRead) return;
                _activeMyWantedRead = 0;
                if (!ReadWantedList(UiText.Get(UiTextIds.GAME_SKILLS_0133), status, response)) return;
                _myWantedOrders.Clear();
                AppendOrders(_myWantedOrders, response.Orders);
                Error = string.Empty;
                Changed?.Invoke();
            });
        }

        /// <summary>发榜:trade 建单后从流通银两里托管悬赏;回包通常是「托管中」,之后按同一请求号跟到挂榜或撤单结案。</summary>
        public void PostWantedOrder(uint skillTableId, ulong rewardGold, bool requireMasterSignature = false)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (skillTableId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0134)); return; }
            if (rewardGold < 100 || rewardGold > 50000) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0135)); return; }

            var request = new TradePb.CreateWantedSkillBookOrderRequest
            {
                ClientRequestId = NewTradeRequestId(),
                SkillTableId = skillTableId,
                RequireMasterSignature = requireMasterSignature,
                RewardGold = rewardGold,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.PostWanted, PostWanted = request });
        }

        /// <summary>撤单:只有发榜人、只在托管中与挂榜中可撤(有人交书时回「交易中」),托管的悬赏银两全额退回。</summary>
        public void CancelWantedOrder(string orderId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (string.IsNullOrEmpty(orderId)) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0136)); return; }
            var request = new TradePb.CancelCommerceOrderRequest { OrderId = orderId };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.CancelWanted, CancelWanted = request });
        }

        public void FulfillWantedOrderWithSealedItem(string orderId, ulong sealedItemId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (string.IsNullOrEmpty(orderId) || sealedItemId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0137)); return; }
            StartFulfillWanted(playerId, orderId, sealedItemId);
        }

        /// <summary>书架书揭榜:先免费封卷,拿到道具号立刻揭榜(界面上一键)。揭榜没成交时书以封卷道籍留在背包,可再开卷,不丢。</summary>
        public void FulfillWantedOrderWithBookshelfBook(string orderId, ulong bookshelfBookId)
        {
            if (string.IsNullOrEmpty(orderId) || bookshelfBookId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0137)); return; }
            SubmitSeal(bookshelfBookId, orderId);
        }

        private void StartFulfillWanted(ulong playerId, string orderId, ulong sealedItemId)
        {
            var request = new TradePb.FulfillWantedSkillBookOrderRequest
            {
                OrderId = orderId,
                ClientRequestId = NewTradeRequestId(),
                SealedItemId = sealedItemId,
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.FulfillWanted, FulfillWanted = request });
        }

        // trade 的请求号 8..80 字符;与交易行(CommerceClient)同一写法。
        private static string NewTradeRequestId() => Guid.NewGuid().ToString("N");

        public void RetryPendingWrite()
        {
            if (_disposed) return;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return; }
            RestorePending(_net.PlayerId);
            if (_pending == null || _recoveryBlocked || _activeWrite != 0) return;
            if (_writesBlocked?.Invoke() == true) { Notice(BattleBlockedText); return; }
            if (!CanSendWrite()) { Notice(UiText.Get(UiTextIds.GAME_SKILLS_0138)); return; }
            SendPending(_net.PlayerId);
        }

        public void TickRecovery()
        {
            if (_disposed || !IsConnected) return;
            ObserveSession();
            TickWantedFollowUp();
            RestorePending(_net.PlayerId);
            if (_pending == null || _recoveryBlocked || _activeWrite != 0) return;
            if (_autoRecoveryAttempts >= MaxAutoRecoveryAttempts) return;
            if (_writesBlocked?.Invoke() == true) return;
            if (_nowMs() < _nextAutoRecoveryAtMs || !CanSendWrite()) return;
            ++_autoRecoveryAttempts;
            SendPending(_net.PlayerId);
        }

        private void SubmitCraft(CraftSkillBookRequest.Types.CraftMode mode, uint scrollId,
            uint targetSkillTableId, ulong proxyMasterPlayerId)
        {
            if (!PrepareWrite(out ulong playerId)) return;
            if (scrollId == 0) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0139)); return; }
            if (mode == CraftSkillBookRequest.Types.CraftMode.RandomRegular && targetSkillTableId != 0)
            { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0140)); return; }
            if (mode != CraftSkillBookRequest.Types.CraftMode.RandomRegular && targetSkillTableId == 0)
            { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0141)); return; }
            if (!ClientRequestKeys.TryCreate(out ulong key)) { Fail(ClientRequestKeys.UnavailableText); return; }

            var request = new CraftSkillBookRequest
            {
                Mode = mode,
                ScrollId = scrollId,
                TargetSkillTableId = targetSkillTableId,
                ExpectedRevision = _state.ScrollCraftRevision,
                ClientRequestId = key,
                ProxyMasterPlayerId = proxyMasterPlayerId,
                MaxProxyFeeGold = QuotedScrollProxyFee(proxyMasterPlayerId),
            };
            StartIdempotentWrite(playerId, new PendingRequest { Kind = PendingKind.Craft, Craft = request });
        }

        private bool PrepareWrite(out ulong playerId)
        {
            playerId = 0;
            if (_disposed) return false;
            ObserveSession();
            if (!IsConnected) { Fail(NotInGameMessage); return false; }
            playerId = _net.PlayerId;
            RestorePending(playerId);
            if (HasPendingWrite) { Fail(PendingWriteText); return false; }
            if (_writesBlocked?.Invoke() == true) { Notice(BattleBlockedText); return false; }
            if (_activeWrite != 0 || _activeRead != 0) return false;
            if (_state == null) { Fail(UiText.Get(UiTextIds.GAME_SKILLS_0142)); return false; }
            if (!CanSendWrite()) { Notice(UiText.Get(UiTextIds.GAME_SKILLS_0138)); return false; }
            return true;
        }

        private bool StartIdempotentWrite(ulong playerId, PendingRequest pending)
        {
            string encoded = EncodePending(pending);
            if (RecoveryStore != null)
            {
                try { RecoveryStore.Save(playerId, encoded); }
                catch (Exception)
                {
                    _recoveryPlayer = 0;
                    RestorePending(playerId);
                    Fail(UiText.Get(UiTextIds.GAME_SKILLS_0143));
                    return false;
                }
            }
            pending.EncodedRecord = encoded;
            _pending = pending;
            _autoRecoveryAttempts = 0;
            _nextAutoRecoveryAtMs = 0;
            SendPending(playerId);
            return true;
        }

        private void SendPending(ulong playerId)
        {
            var pending = _pending;
            if (pending == null) return;
            var stamp = Capture();
            _activeWrite = stamp.Id;
            _activeRead = 0;
            _lastWriteSendMs = _nowMs();
            Error = string.Empty;
            Message = UiText.Format(UiTextIds.GAME_SKILLS_0144,pending.Label);
            Changed?.Invoke();

            switch (pending.Kind)
            {
                case PendingKind.Craft:
                    SceneSkillClientPlayerRpc.CraftSkillBook(_rpc, pending.Craft.Clone(),
                        (status, response) => HandleCraftReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.Learn:
                    SceneSkillClientPlayerRpc.LearnSkillBook(_rpc, pending.Learn.Clone(),
                        (status, response) => HandleLearnReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.Dismantle:
                    SceneSkillClientPlayerRpc.DismantleSkillBook(_rpc, pending.Dismantle.Clone(),
                        (status, response) => HandleDismantleReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.Seal:
                    SceneSkillClientPlayerRpc.SealSkillBook(_rpc, pending.Seal.Clone(),
                        (status, response) => HandleSealReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.Unseal:
                    SceneSkillClientPlayerRpc.UnsealSkillBook(_rpc, pending.Unseal.Clone(),
                        (status, response) => HandleUnsealReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.ClaimMilestone:
                    SceneSkillClientPlayerRpc.ClaimScrollCollectionMilestone(_rpc, pending.ClaimMilestone.Clone(),
                        (status, response) => HandleClaimMilestoneReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.BatchDismantle:
                    SceneSkillClientPlayerRpc.BatchDismantleSkillBooks(_rpc, pending.BatchDismantle.Clone(),
                        (status, response) => HandleBatchDismantleReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.PostWanted:
                    ClientPlayerJubaozhaiRpc.CreateWantedSkillBookOrder(_rpc, pending.PostWanted.Clone(),
                        (status, response) => HandlePostWantedReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.CancelWanted:
                    ClientPlayerJubaozhaiRpc.CancelCommerceOrder(_rpc, pending.CancelWanted.Clone(),
                        (status, response) => HandleCancelWantedReply(stamp, playerId, pending, status, response));
                    break;
                case PendingKind.FulfillWanted:
                    ClientPlayerJubaozhaiRpc.FulfillWantedSkillBookOrder(_rpc, pending.FulfillWanted.Clone(),
                        (status, response) => HandleFulfillWantedReply(stamp, playerId, pending, status, response));
                    break;
            }
        }

        private void HandleCraftReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, CraftSkillBookResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0146), response.ErrorMessage));
                // 找宗师代制被拒,多半是摊位变了(收费高过看到的报价、收摊、已经不同队):重拉列表,界面上的报价跟着更新。
                if (pending.Craft != null && pending.Craft.ProxyMasterPlayerId != 0) RefreshProxyStalls();
                return;
            }
            Error = string.Empty;
            string bonus = response.BonusFragmentsGranted > 0
                ? UiText.Format(UiTextIds.GAME_SKILLS_0147,response.BonusFragmentsGranted) : string.Empty;
            Message = response.Replayed ? UiText.Format(UiTextIds.GAME_SKILLS_0148,bonus) : UiText.Format(UiTextIds.GAME_SKILLS_0149,bonus);
            Changed?.Invoke();
            if (Current(stamp)) BookCrafted?.Invoke(response.Clone());
        }

        private void HandleLearnReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, LearnSkillBookResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0150), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = response.Replayed ? UiText.Get(UiTextIds.GAME_SKILLS_0151) : UiText.Get(UiTextIds.GAME_SKILLS_0152);
            Changed?.Invoke();
            if (Current(stamp)) BookLearned?.Invoke(response.Clone());
        }

        private void HandleDismantleReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, DismantleSkillBookResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0153), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = UiText.Format(UiTextIds.GAME_SKILLS_0154,response.RefundedFragments);
            Changed?.Invoke();
            if (Current(stamp)) BookDismantled?.Invoke(response.Clone());
        }

        private void HandleSealReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, SealSkillBookResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            var chained = TakeSealThenFulfill(pending.Seal.ClientRequestId);
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(chained != null ? UiText.Get(UiTextIds.GAME_SKILLS_0155) : UiText.Get(UiTextIds.GAME_SKILLS_0156), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = response.Replayed ? UiText.Get(UiTextIds.GAME_SKILLS_0157) : UiText.Get(UiTextIds.GAME_SKILLS_0158);
            Changed?.Invoke();
            if (Current(stamp)) BookSealed?.Invoke(response.Clone());
            if (chained != null && response.ItemId != 0 && Current(stamp))
                StartFulfillWanted(playerId, chained.OrderId, response.ItemId);
        }

        private SealThenFulfill TakeSealThenFulfill(ulong sealRequestId)
        {
            var chained = _sealThenFulfill;
            if (chained == null || chained.SealRequestId != sealRequestId) return null;
            _sealThenFulfill = null;
            return chained;
        }

        private void HandleUnsealReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, UnsealSkillBookResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0159), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = response.Replayed ? UiText.Get(UiTextIds.GAME_SKILLS_0160) : UiText.Get(UiTextIds.GAME_SKILLS_0161);
            Changed?.Invoke();
            if (Current(stamp)) BookUnsealed?.Invoke(response.Clone());
        }

        private void HandleClaimMilestoneReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, ClaimScrollCollectionMilestoneResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0162), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = response.Replayed
                ? UiText.Format(UiTextIds.GAME_SKILLS_0163,response.RewardedFragments)
                : UiText.Format(UiTextIds.GAME_SKILLS_0164,response.RewardedFragments);
            Changed?.Invoke();
            if (Current(stamp)) ScrollMilestoneClaimed?.Invoke(response.Clone());
        }

        private void HandleBatchDismantleReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, BatchDismantleSkillBooksResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            if (response == null || response.ClientRequestId != pending.ClientRequestId)
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0145,pending.Label)); return; }
            if (response.State != null) _state = response.State.Clone();
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            if (HasTip(response.ErrorMessage))
            {
                Notice(SkillBookMapper.DescribeTip(UiText.Get(UiTextIds.GAME_SKILLS_0165), response.ErrorMessage));
                return;
            }
            Error = string.Empty;
            Message = UiText.Format(UiTextIds.GAME_SKILLS_0166,response.DismantledCount,response.RefundedFragments);
            Changed?.Invoke();
            if (Current(stamp)) BooksBatchDismantled?.Invoke(response.Clone());
        }

        // trade 回包与交易行(CommerceClient)同口径:故障码、缺少订单的空成功都证明不了没提交,保留原请求按同一请求号重发。
        private static bool TradeReplyUncertain(uint tip, bool hasOrder) => TipFaults.IsFault(tip) || (tip == 0 && !hasOrder);

        private void HandlePostWantedReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, TradePb.WantedSkillBookOrderResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            uint tip = response?.ErrorMessage?.Id ?? 0;
            if (response == null || TradeReplyUncertain(tip, response.Order != null))
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0167,pending.Label)); return; }
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            ObservePost(pending.PostWanted, tip, response.Order);
            if (tip == 0 && Current(stamp)) WantedOrderPosted?.Invoke(response.Order.Clone());
        }

        private void HandleCancelWantedReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, TradePb.CommerceOrderResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            uint tip = response?.ErrorMessage?.Id ?? 0;
            if (response == null || TradeReplyUncertain(tip, response.Order != null)
                || (response.Order != null && response.Order.OrderId != pending.CancelWanted.OrderId))
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0167,pending.Label)); return; }
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            RefreshMyWantedOrders();
            if (tip != 0)
            {
                Notice(UiText.Get(UiTextIds.GAME_SKILLS_0168) + DescribeWantedTip(tip));
                return;
            }
            Notice(response.Order.State == TradePb.CommerceOrderState.Cancelled
                ? UiText.Get(UiTextIds.GAME_SKILLS_0169)
                : UiText.Get(UiTextIds.GAME_SKILLS_0170));
            if (Current(stamp)) WantedOrderCanceled?.Invoke(response.Order.Clone());
        }

        private void HandleFulfillWantedReply(RequestStamp stamp, ulong playerId, PendingRequest pending,
            RpcStatus status, TradePb.WantedSkillBookOrderResponse response)
        {
            if (!CurrentWrite(stamp)) return;
            _activeWrite = 0;
            if (!status.IsOk) { HandleTransportFailure(playerId, pending, status); return; }
            uint tip = response?.ErrorMessage?.Id ?? 0;
            if (response == null || TradeReplyUncertain(tip, response.Order != null))
            { DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0167,pending.Label)); return; }
            if (!ClearPending(playerId, pending.EncodedRecord)) return;
            ObserveFulfill(pending.FulfillWanted, tip, response.Order);
        }

        // 发榜回包与按同一请求号重发的查询回包同一套判读。
        private void ObservePost(TradePb.CreateWantedSkillBookOrderRequest request, uint tip, TradePb.WantedSkillBookOrderView order)
        {
            if (tip != 0)
            {
                _followUp = null;
                Notice(UiText.Get(UiTextIds.GAME_SKILLS_0171) + DescribeWantedTip(tip));
                return;
            }
            if (order.Phase == TradePb.WantedSkillBookOrderPhase.Escrowing)
            {
                Notice(ScheduleFollowUp(request, null)
                    ? UiText.Format(UiTextIds.GAME_SKILLS_0172,order.RewardGold)
                    : UiText.Get(UiTextIds.GAME_SKILLS_0173));
                return;
            }
            _followUp = null;
            Notice(order.Phase switch
            {
                TradePb.WantedSkillBookOrderPhase.Cancelled => UiText.Get(UiTextIds.GAME_SKILLS_0174),
                TradePb.WantedSkillBookOrderPhase.Manual => UiText.Get(UiTextIds.GAME_SKILLS_0175),
                _ => UiText.Format(UiTextIds.GAME_SKILLS_0176,order.RewardGold),
            });
            RefreshMyWantedOrders();
        }

        // 揭榜回包与按同一请求号重发的查询回包同一套判读:交易中、交付中回订单;书没扣到、书不符已退回回 tip。
        private void ObserveFulfill(TradePb.FulfillWantedSkillBookOrderRequest request, uint tip, TradePb.WantedSkillBookOrderView order)
        {
            if (tip == 0 && (order.Phase == TradePb.WantedSkillBookOrderPhase.Fulfilling
                             || order.Phase == TradePb.WantedSkillBookOrderPhase.Delivering))
            {
                if (ScheduleFollowUp(null, request))
                {
                    Notice(order.Phase == TradePb.WantedSkillBookOrderPhase.Delivering
                        ? UiText.Format(UiTextIds.GAME_SKILLS_0177,order.SellerNetGold)
                        : UiText.Get(UiTextIds.GAME_SKILLS_0178));
                    return;
                }
                Notice(UiText.Format(UiTextIds.GAME_SKILLS_0179,order.SellerNetGold));
            }
            else
            {
                _followUp = null;
                if (tip != 0) Notice(UiText.Get(UiTextIds.GAME_SKILLS_0180) + DescribeWantedTip(tip));
                else if (order.Phase == TradePb.WantedSkillBookOrderPhase.Settled)
                    Notice(UiText.Format(UiTextIds.GAME_SKILLS_0181,order.SellerNetGold));
                else Notice(UiText.Get(UiTextIds.GAME_SKILLS_0182));
            }
            RefreshWantedOrders();
            WantedFulfillConcluded?.Invoke();
        }

        // 继续跟同一请求;跟满次数返回 false 并停。换了请求就从头数。
        private bool ScheduleFollowUp(TradePb.CreateWantedSkillBookOrderRequest post, TradePb.FulfillWantedSkillBookOrderRequest fulfill)
        {
            bool same = _followUp != null && (post != null
                ? _followUp.Post?.ClientRequestId == post.ClientRequestId
                : _followUp.Fulfill?.ClientRequestId == fulfill.ClientRequestId);
            if (!same) _followUp = new WantedFollowUp { Post = post?.Clone(), Fulfill = fulfill?.Clone() };
            if (++_followUp.Polls > MaxWantedFollowUpPolls)
            {
                _followUp = null;
                return false;
            }
            _followUp.NextPollAtMs = _nowMs() + WantedFollowUpIntervalMs;
            return true;
        }

        private void TickWantedFollowUp()
        {
            var followUp = _followUp;
            if (followUp == null || _activeFollowUp != 0 || _nowMs() < followUp.NextPollAtMs) return;
            var stamp = Capture();
            _activeFollowUp = stamp.Id;
            if (followUp.Post != null)
            {
                ClientPlayerJubaozhaiRpc.CreateWantedSkillBookOrder(_rpc, followUp.Post.Clone(), (status, response) =>
                {
                    if (!CurrentFollowUp(stamp, followUp)) return;
                    _activeFollowUp = 0;
                    uint tip = response?.ErrorMessage?.Id ?? 0;
                    if (!status.IsOk || response == null || TradeReplyUncertain(tip, response.Order != null))
                    { RetryFollowUp(followUp); return; }
                    ObservePost(followUp.Post, tip, response.Order);
                });
                return;
            }
            ClientPlayerJubaozhaiRpc.FulfillWantedSkillBookOrder(_rpc, followUp.Fulfill.Clone(), (status, response) =>
            {
                if (!CurrentFollowUp(stamp, followUp)) return;
                _activeFollowUp = 0;
                uint tip = response?.ErrorMessage?.Id ?? 0;
                if (!status.IsOk || response == null || TradeReplyUncertain(tip, response.Order != null))
                { RetryFollowUp(followUp); return; }
                ObserveFulfill(followUp.Fulfill, tip, response.Order);
            });
        }

        // 查询本身没结论(断线、故障码)只算一次跟进,满次数就停,不改原结论。
        private void RetryFollowUp(WantedFollowUp followUp)
        {
            if (++followUp.Polls > MaxWantedFollowUpPolls)
            {
                _followUp = null;
                Notice(UiText.Get(UiTextIds.GAME_SKILLS_0183));
                return;
            }
            followUp.NextPollAtMs = _nowMs() + WantedFollowUpIntervalMs;
        }

        private bool CurrentFollowUp(RequestStamp stamp, WantedFollowUp followUp)
            => Current(stamp) && stamp.Id == _activeFollowUp && ReferenceEquals(followUp, _followUp);

        private bool ReadWantedList(string what, RpcStatus status, TradePb.ListWantedSkillBookOrdersResponse response)
        {
            if (!status.IsOk) { Fail(UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, what, DescribeFailure(status))); return false; }
            if (response == null) { Fail(UiText.Format(UiTextIds.GAME_SKILLS_0184,what)); return false; }
            if (HasTip(response.ErrorMessage)) { Fail(UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, what, DescribeWantedTip(response.ErrorMessage.Id))); return false; }
            return true;
        }

        private static void AppendOrders(List<TradePb.WantedSkillBookOrderView> target,
            IEnumerable<TradePb.WantedSkillBookOrderView> orders)
        {
            foreach (var order in orders)
                if (order != null && !string.IsNullOrEmpty(order.OrderId)) target.Add(order.Clone());
        }

        private static IReadOnlyList<TradePb.WantedSkillBookOrderView> CloneOrders(List<TradePb.WantedSkillBookOrderView> source)
        {
            var copy = new List<TradePb.WantedSkillBookOrderView>(source.Count);
            foreach (var order in source) copy.Add(order.Clone());
            return copy;
        }

        private static string DescribeWantedTip(uint tip) => tip switch
        {
            (uint)trade_error.KTradeWantedBookMismatch => UiText.Get(UiTextIds.GAME_SKILLS_0185),
            (uint)trade_error.KTradeWantedOrderLimitReached => UiText.Get(UiTextIds.GAME_SKILLS_0186),
            (uint)trade_error.KTradeAssetNotTradable => UiText.Get(UiTextIds.GAME_SKILLS_0187),
            (uint)trade_error.KTradeOrderStateConflict => UiText.Get(UiTextIds.GAME_SKILLS_0188),
            _ => JubaozhaiClient.DescribeTip(tip),
        };

        private void HandleTransportFailure(ulong playerId, PendingRequest pending, RpcStatus status)
        {
            // 明确未发到服务端（断线/未就绪/网关明确信封拒绝）才安全清除原请求；超时与未知故障必须原样保留幂等键。
            if (status.Code == RpcStatusCode.NotSent || status.Code == RpcStatusCode.ServerTip)
            {
                if (!ClearPending(playerId, pending.EncodedRecord)) return;
                if (pending.Kind == PendingKind.Seal) TakeSealThenFulfill(pending.Seal.ClientRequestId);
                string prefix = status.Code == RpcStatusCode.NotSent ? UiText.Format(UiTextIds.GAME_SKILLS_0189,pending.Label) : UiText.Format(UiTextIds.GAME_SKILLS_0190,pending.Label);
                Fail(prefix + DescribeFailure(status));
                return;
            }
            DeferPending(UiText.Format(UiTextIds.GAME_SKILLS_0191,pending.Label,DescribeFailure(status)));
        }

        private void DeferPending(string error)
        {
            _nextAutoRecoveryAtMs = _nowMs() + 2000 * (1L << Math.Min(_autoRecoveryAttempts, 2));
            Fail(error);
        }

        private bool ClearPending(ulong playerId, string record)
        {
            if (RecoveryStore != null && !string.IsNullOrEmpty(record))
            {
                try { RecoveryStore.Clear(playerId, record); }
                catch (Exception)
                {
                    DeferPending(UiText.Get(UiTextIds.GAME_SKILLS_0192));
                    return false;
                }
            }
            _pending = null;
            _nextAutoRecoveryAtMs = 0;
            return true;
        }

        private void RestorePending(ulong playerId)
        {
            if (_recoveryPlayer == playerId || RecoveryStore == null || playerId == 0) return;
            _recoveryPlayer = playerId;
            try
            {
                string record = RecoveryStore.Load(playerId);
                if (string.IsNullOrEmpty(record)) return;
                var parsed = DecodePending(record);
                if (parsed == null || !parsed.HasIdentity) throw new InvalidOperationException();
                parsed.EncodedRecord = record;
                _pending = parsed;
                Error = PendingWriteText;
            }
            catch (Exception)
            {
                _recoveryBlocked = true;
                Error = UiText.Get(UiTextIds.GAME_SKILLS_0193);
            }
        }

        private static string EncodePending(PendingRequest pending) => pending.Kind switch
        {
            PendingKind.Craft => "craft:" + Convert.ToBase64String(pending.Craft.ToByteArray()),
            PendingKind.Learn => "learn:" + Convert.ToBase64String(pending.Learn.ToByteArray()),
            PendingKind.Dismantle => "dismantle:" + Convert.ToBase64String(pending.Dismantle.ToByteArray()),
            PendingKind.Seal => "seal:" + Convert.ToBase64String(pending.Seal.ToByteArray()),
            PendingKind.Unseal => "unseal:" + Convert.ToBase64String(pending.Unseal.ToByteArray()),
            PendingKind.ClaimMilestone => "milestone:" + Convert.ToBase64String(pending.ClaimMilestone.ToByteArray()),
            PendingKind.BatchDismantle => "batchdismantle:" + Convert.ToBase64String(pending.BatchDismantle.ToByteArray()),
            // 悬赏三种 2026-11-27 改走 trade,换了前缀:旧 scene 格式的记录读不出,按损坏处理(上线前清档,不读旧格式)。
            PendingKind.PostWanted => "tradewantedpost:" + Convert.ToBase64String(pending.PostWanted.ToByteArray()),
            PendingKind.CancelWanted => "tradewantedcancel:" + Convert.ToBase64String(pending.CancelWanted.ToByteArray()),
            PendingKind.FulfillWanted => "tradewantedfulfill:" + Convert.ToBase64String(pending.FulfillWanted.ToByteArray()),
            _ => string.Empty,
        };

        private static PendingRequest DecodePending(string record)
        {
            int sep = record.IndexOf(':');
            if (sep <= 0 || sep + 1 >= record.Length) return null;
            string kind = record.Substring(0, sep);
            byte[] bytes = Convert.FromBase64String(record.Substring(sep + 1));
            return kind switch
            {
                "craft" => new PendingRequest { Kind = PendingKind.Craft, Craft = CraftSkillBookRequest.Parser.ParseFrom(bytes) },
                "learn" => new PendingRequest { Kind = PendingKind.Learn, Learn = LearnSkillBookRequest.Parser.ParseFrom(bytes) },
                "dismantle" => new PendingRequest { Kind = PendingKind.Dismantle, Dismantle = DismantleSkillBookRequest.Parser.ParseFrom(bytes) },
                "seal" => new PendingRequest { Kind = PendingKind.Seal, Seal = SealSkillBookRequest.Parser.ParseFrom(bytes) },
                "unseal" => new PendingRequest { Kind = PendingKind.Unseal, Unseal = UnsealSkillBookRequest.Parser.ParseFrom(bytes) },
                "milestone" => new PendingRequest { Kind = PendingKind.ClaimMilestone, ClaimMilestone = ClaimScrollCollectionMilestoneRequest.Parser.ParseFrom(bytes) },
                "batchdismantle" => new PendingRequest { Kind = PendingKind.BatchDismantle, BatchDismantle = BatchDismantleSkillBooksRequest.Parser.ParseFrom(bytes) },
                "tradewantedpost" => new PendingRequest { Kind = PendingKind.PostWanted, PostWanted = TradePb.CreateWantedSkillBookOrderRequest.Parser.ParseFrom(bytes) },
                "tradewantedcancel" => new PendingRequest { Kind = PendingKind.CancelWanted, CancelWanted = TradePb.CancelCommerceOrderRequest.Parser.ParseFrom(bytes) },
                "tradewantedfulfill" => new PendingRequest { Kind = PendingKind.FulfillWanted, FulfillWanted = TradePb.FulfillWantedSkillBookOrderRequest.Parser.ParseFrom(bytes) },
                _ => null,
            };
        }

        private bool CanSendWrite() => !_lastWriteSendMs.HasValue || _nowMs() < _lastWriteSendMs.Value
            || _nowMs() - _lastWriteSendMs.Value >= MinWriteIntervalMs;

        private void Notice(string text)
        {
            Error = string.Empty;
            Message = text ?? string.Empty;
            Changed?.Invoke();
        }

        private void Fail(string error)
        {
            Error = string.IsNullOrWhiteSpace(error) ? UiText.Get(UiTextIds.GAME_SKILLS_0194) : error;
            Changed?.Invoke();
        }

        private void ObserveSession()
        {
            var connection = _connectionIdentity();
            ulong player = _net.PlayerId;
            if (ReferenceEquals(connection, _connection) && player == _player) return;
            _connection = connection;
            _player = player;
            ResetSession(NotInGameMessage);
        }

        private void HandleDisconnected()
        {
            if (_disposed) return;
            _connection = _connectionIdentity();
            _player = _net.PlayerId;
            ResetSession(DisconnectedMessage);
        }

        private void ResetSession(string message)
        {
            ++_epoch;
            _activeRead = _activeWrite = _activeStallRead = _activeWantedRead = _activeMyWantedRead = _activeFollowUp = 0;
            _state = null;
            _proxyStalls.Clear();
            ClearWantedState();
            _pending = null;
            _recoveryPlayer = 0;
            _recoveryBlocked = false;
            _autoRecoveryAttempts = 0;
            _nextAutoRecoveryAtMs = 0;
            Error = string.Empty;
            Message = message;
            Changed?.Invoke();
        }

        private void ClearWantedState()
        {
            _wantedOrders.Clear();
            _myWantedOrders.Clear();
            _wantedOrdersNextCursor = string.Empty;
            _followUp = null;
            _sealThenFulfill = null;
        }

        private RequestStamp Capture() => new(_epoch, ++_serial, _net.PlayerId, _connectionIdentity());
        private bool Current(RequestStamp stamp) => !_disposed && stamp.Epoch == _epoch && IsConnected
            && stamp.Player == _net.PlayerId && ReferenceEquals(stamp.Connection, _connectionIdentity());
        private bool CurrentRead(RequestStamp stamp) => Current(stamp) && stamp.Id == _activeRead;
        private bool CurrentWrite(RequestStamp stamp) => Current(stamp) && stamp.Id == _activeWrite;
        private bool CurrentStallRead(RequestStamp stamp) => Current(stamp) && stamp.Id == _activeStallRead;
        private bool CurrentWantedRead(RequestStamp stamp) => Current(stamp) && stamp.Id == _activeWantedRead;

        private static bool HasTip(TipInfoMessage tip) => tip != null && tip.Id != 0;

        private static string DescribeFailure(RpcStatus status) => status.Code switch
        {
            RpcStatusCode.NotSent => UiText.Get(UiTextIds.GAME_SKILLS_0049),
            RpcStatusCode.Timeout => UiText.Get(UiTextIds.GAME_SKILLS_0051),
            RpcStatusCode.Disconnected => UiText.Get(UiTextIds.GAME_SKILLS_0050),
            RpcStatusCode.ParseError => UiText.Get(UiTextIds.GAME_SKILLS_0052),
            RpcStatusCode.ServerTip => SkillBookMapper.DescribeTip(status.TipId),
            _ => string.IsNullOrEmpty(status.Detail) ? UiText.Get(UiTextIds.GAME_SKILLS_0195) : status.Detail,
        };

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _net.Disconnected -= HandleDisconnected;
            ++_epoch;
            _activeRead = _activeWrite = _activeStallRead = _activeWantedRead = _activeMyWantedRead = _activeFollowUp = 0;
            _state = null;
            _proxyStalls.Clear();
            ClearWantedState();
            _pending = null;
            if (ReferenceEquals(Instance, this)) Instance = null;
            Changed = null;
            BookCrafted = null;
            BookLearned = null;
            BookDismantled = null;
            BookSealed = null;
            BookUnsealed = null;
            ScrollMilestoneClaimed = null;
            BooksBatchDismantled = null;
            WantedOrderPosted = null;
            WantedOrderCanceled = null;
            WantedFulfillConcluded = null;
            ProxyDigestAcked = null;
        }
    }
}
