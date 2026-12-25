using System;
using System.Collections.Generic;
using Google.Protobuf;
using Guildpb;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Guild
{
    /// <summary>
    /// 帮会全天帮战 V2 纯 C# 客户端状态与 RPC 协调层（零 UnityEngine 依赖，WebGL2/IL2CPP 安全）：
    /// - 覆盖 GuildService 485–494、499 全部 10 条 RPC 与 1 条推送；
    /// - 全部异步回调按 (connectionIdentity, playerId, generation) 三重围栏校验；
    /// - 所有倒计时统一由 EstimatedServerNowMs（服务端时间戳 + 本机单调时钟增量）锚定，绝不信任本机墙钟；
    /// - 并发抢点返回 kGuildWarTargetInBattle + offender_battle_id != 0 时触发 TargetAlreadyInBattle 供一键观战；
    /// - 结算未落账（settled=false）时按 [2, 3, 5, 8, 10, 12]s 有界退避轮询，通过 Tick() 在主线程推进。
    /// </summary>
    public sealed class GuildWarClient : IDisposable
    {
        public static GuildWarClient Instance { get; private set; }

        public static readonly double[] SettlementBackoffSeconds = { 2d, 3d, 5d, 8d, 10d, 12d };
        public const int MaxFieldInspectPlayers = 30;
        /// <summary>附近还是那些人时,隔这么久才重问一次他们的状态(战斗中、和平、追杀令会变)。</summary>
        public const long FieldRefreshIntervalMs = 15_000;

        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<long> _monotonicMs;
        private readonly Func<global::BattleEndS2C> _lastBattleEnd;
        private readonly Func<ulong, string> _guildMateName;

        private object _observedConnection;
        private ulong _observedPlayer;
        private int _generation;
        private bool _disposed;

        private ulong _serverAnchorMs;
        private long _serverAnchorMonoMs;

        private ulong _pollingBattleId;
        private int _pollAttemptIndex;
        private long _nextPollMonoMs;
        private bool _pollRequestInFlight;
        // 最近一局帮战的终局包(见 ObserveFinishedBattle)。留着它,结算晚到时不会被后面的对局盖掉;Reset 也不清,清了会把同一局再取一遍。
        private global::BattleEndS2C _warBattleEnd;
        // 已经问过的附近玩家,和下一次该重问的时刻(见 ObserveFieldPlayers)。
        private readonly HashSet<ulong> _askedFieldPlayers = new HashSet<ulong>();
        private long _nextFieldRefreshMonoMs;
        // 重拉总览期间要留住的提示(重拉开始与成功时都会改 Status):追杀令托管的后台结局。
        private string _pendingNotice;

        public ulong PlayerId => _net.PlayerId;
        public GuildWarOverviewSnapshot Overview { get; private set; }
        public GuildWarBattleSettlementSnapshot ActiveSettlement { get; private set; }
        public IReadOnlyList<GuildWarFieldTargetSnapshot> FieldTargets { get; private set; } = Array.Empty<GuildWarFieldTargetSnapshot>();
        public ulong LastConflictBattleId { get; private set; }
        public bool OverviewLoading { get; private set; }
        /// <summary>
        /// 缓存的总览可能已过时:帮战变动推送到了而当时没有重拉(窗口关着,省掉不看的人的请求;或者正有一次在拉,
        /// 那一次可能读在变动之前)。下次打开帮战窗口据此重拉(GuildWarWindow.Show)。
        /// </summary>
        public bool OverviewStale { get; private set; }
        public bool ActionInFlight { get; private set; }
        public bool SettlementPolling => _pollingBattleId != 0;
        public bool FeatureUnavailable { get; private set; }
        public string Status { get; private set; } = UiText.Get(UiTextIds.GAME_GUILD_0206);
        public string LastError { get; private set; } = string.Empty;
        public uint LastErrorTipId { get; private set; }

        public ulong EstimatedServerNowMs
        {
            get
            {
                if (_serverAnchorMs == 0) return 0;
                long delta = _monotonicMs() - _serverAnchorMonoMs;
                return delta > 0 ? _serverAnchorMs + (ulong)delta : _serverAnchorMs;
            }
        }

        public event Action Changed;
        /// <summary>领取 / 发追杀令的回包说这一笔已经结算(发了或扣了银两、物品):scene 没有余额推送,界面层据此重拉背包。</summary>
        public event Action AssetsChanged;
        public event Action<GuildWarAlertSnapshot> AlertReceived;
        public event Action<GuildWarBattleSettlementSnapshot> SettlementOpened;
        public event Action<ulong> TargetAlreadyInBattle;
        /// <summary>野外动作条上也能点的动作(开战、切换和平)没做成,参数是原因:帮战窗口关着就看不到 Status,由界面层飘字。</summary>
        public event Action<string> ActionRefused;

        /// <param name="lastBattleEnd">客户端收到的最近一局 BattleEndS2C:是帮战就去取结算,本人打哪一方、拿到多少 660 材料也取自它。</param>
        public GuildWarClient(
            IBattleTransport net,
            Func<object> connectionIdentity = null,
            Func<long> monotonicMs = null,
            Func<global::BattleEndS2C> lastBattleEnd = null,
            Func<ulong, string> guildMateName = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _lastBattleEnd = lastBattleEnd;
            _guildMateName = guildMateName ?? (id => GuildClient.DisplayName(id, null));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            if (monotonicMs == null)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _monotonicMs = () => sw.ElapsedMilliseconds;
            }
            else
            {
                _monotonicMs = monotonicMs;
            }
            _observedConnection = _connectionIdentity();
            _observedPlayer = _net.PlayerId;
            _net.Disconnected += HandleDisconnected;
            _net.RegisterNotify(GuildServiceRpc.NotifyGuildWarAlertMessageId, HandleAlertMessage);
            Instance = this;
        }

        public void ObserveConnection()
        {
            if (_disposed) return;
            object conn = _connectionIdentity();
            ulong player = _net.PlayerId;
            if (!ReferenceEquals(conn, _observedConnection) || player != _observedPlayer)
            {
                _observedConnection = conn;
                _observedPlayer = player;
                Reset();
            }
        }

        public void Reset()
        {
            unchecked { _generation++; }
            Overview = null;
            ActiveSettlement = null;
            FieldTargets = Array.Empty<GuildWarFieldTargetSnapshot>();
            _askedFieldPlayers.Clear();
            _nextFieldRefreshMonoMs = 0;
            LastConflictBattleId = 0;
            OverviewLoading = false;
            OverviewStale = false;
            _pendingNotice = null;
            ActionInFlight = false;
            FeatureUnavailable = false;
            StopSettlementPolling();
            _serverAnchorMs = 0;
            _serverAnchorMonoMs = 0;
            Status = UiText.Get(UiTextIds.GAME_GUILD_0206);
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();
        }

        public void ClearSettlement()
        {
            StopSettlementPolling();
            ActiveSettlement = null;
            Changed?.Invoke();
        }

        public void RefreshOverview()
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0207))) return;
            if (OverviewLoading) return;
            OverviewLoading = true;
            OverviewStale = false;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Status = UiText.Get(UiTextIds.GAME_GUILD_0208);
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            _net.Call(GuildServiceRpc.GetGuildWarOverviewMessageId,
                new GetGuildWarOverviewRequest(),
                GetGuildWarOverviewResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    OverviewLoading = false;
                    if (HasError(resp?.ErrorMessage))
                    {
                        OverviewStale = true;
                        _pendingNotice = null;
                        ApplyError(resp.ErrorMessage);
                        return;
                    }
                    FeatureUnavailable = false;
                    AnchorServerTime(resp.ServerTimeMs);
                    Overview = new GuildWarOverviewSnapshot(resp);
                    Status = _pendingNotice ?? UiText.Get(UiTextIds.GAME_GUILD_0209);
                    _pendingNotice = null;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    OverviewLoading = false;
                    OverviewStale = true;
                    _pendingNotice = null;
                    ApplyTransportError(err);
                });
        }

        /// <summary>帮战变动推送到了而当时没有重拉:下次打开帮战窗口重拉(见 OverviewStale)。</summary>
        public void MarkOverviewStale() => OverviewStale = true;

        /// <summary>
        /// 本人发的追杀令,托管银两在后台循环里有了结局(帮会推送 WAR_BOUNTY_ACTIVATED / WAR_BOUNTY_ESCROW_FAILED,只发给发布人;
        /// 当场结算的结局在发单回包里,不会走到这里)。发单回包报的是"扣款确认中":这里把结局告诉他,并重拉总览 ——
        /// 生效的那张换成"追杀中",作废的从追杀榜上消失。背包由界面层另行重拉(GuildClient.AssetsChanged)。
        /// </summary>
        public void NoteBountyEscrowSettled(bool activated)
        {
            if (_disposed) return;
            _pendingNotice = UiText.Get(activated ? UiTextIds.GAME_GUILD_0230 : UiTextIds.GAME_GUILD_0328);
            Status = _pendingNotice;
            OverviewStale = true;
            if (!OverviewLoading) RefreshOverview();
            Changed?.Invoke();
        }

        /// <summary>
        /// 本人的一笔帮战入账(战功宝箱 / 灵脉分红 / 战后奖励 / 追杀令赏金与本金退还)没有全部到账:帮会推送 WAR_CREDIT_NOT_DELIVERED,
        /// 只发给收款人,只在他手上没有回包时发(后台循环补发的,或帮战结算当场发的)。与领取回包报异常同一句话;
        /// 留在 _pendingNotice 里,下一次重拉总览成功也不被"总览已更新"盖掉。总览本身没有变化,不重拉。
        /// </summary>
        public void NoteWarCreditNotDelivered()
        {
            if (_disposed) return;
            _pendingNotice = RewardNotDeliveredText();
            Status = _pendingNotice;
            Changed?.Invoke();
        }

        /// <summary>
        /// 领取回包的状态文案。服务端只在这一次当场投递真的终结时才报终态,其余一律报 PENDING(交给后台补发,到账另有推送):
        /// APPLIED = 已到账;部分到账、被拒、中止都是异常 —— 东西没有全部到,转人工处理。
        /// </summary>
        private static string ClaimStatusText(GuildAssetOrderStatus status, string pendingText, string appliedText)
        {
            switch (status)
            {
                case GuildAssetOrderStatus.Pending: return pendingText;
                case GuildAssetOrderStatus.Applied: return appliedText;
                default: return RewardNotDeliveredText();
            }
        }

        // 帮战入账没有全部到账(领取回包报部分到账 / 被拒 / 中止,或推送 WAR_CREDIT_NOT_DELIVERED)时的同一句提示。
        private static string RewardNotDeliveredText() => UiText.Get(UiTextIds.GAME_GUILD_0320);

        public void SetPeaceMode(bool enabled)
        {
            var req = new SetGuildWarStanceRequest { SetPeaceMode = enabled };
            SendStance(req, enabled ? UiText.Get(UiTextIds.GAME_GUILD_0210) : UiText.Get(UiTextIds.GAME_GUILD_0211));
        }

        public void SetOpenChallenge(bool enabled)
        {
            var req = new SetGuildWarStanceRequest { SetOpenChallenge = enabled };
            SendStance(req, enabled ? UiText.Get(UiTextIds.GAME_GUILD_0212) : UiText.Get(UiTextIds.GAME_GUILD_0213));
        }

        private void SendStance(SetGuildWarStanceRequest req, string successText)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0214))) return;
            if (ActionInFlight) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            _net.Call(GuildServiceRpc.SetGuildWarStanceMessageId, req, SetGuildWarStanceResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); ActionRefused?.Invoke(LastError); return; }
                    AnchorServerTime(resp.ServerTimeMs);
                    if (Overview != null && resp.MyStance != null)
                        Overview = Overview.WithStance(resp.MyStance);
                    Status = successText;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                    ActionRefused?.Invoke(LastError);
                });
        }

        public void RegisterMyGarrison() => SendGarrison(1u, 0UL, UiText.Get(UiTextIds.GAME_GUILD_0215));
        public void RemoveGarrison(ulong targetPlayerId = 0) => SendGarrison(2u, targetPlayerId, UiText.Get(UiTextIds.GAME_GUILD_0216));
        public void PromoteGarrison(ulong targetPlayerId) => SendGarrison(3u, targetPlayerId, UiText.Get(UiTextIds.GAME_GUILD_0217));

        private void SendGarrison(uint action, ulong targetPlayerId, string successText)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0218))) return;
            if (ActionInFlight) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new RegisterGuildWarGarrisonRequest { Action = action, TargetPlayerId = targetPlayerId };
            _net.Call(GuildServiceRpc.RegisterGuildWarGarrisonMessageId, req, RegisterGuildWarGarrisonResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null) Overview = Overview.WithGarrisons(resp.GarrisonSlots);
                    Status = successText;
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void StartQuickBattle(uint preferredLeylineId = 0) =>
            StartBattle(new StartGuildWarBattleRequest
            {
                TargetKind = GuildWarTargetKind.QuickAuto,
                LeylineId = preferredLeylineId,
            });

        /// <summary>约战直打:只打正在约战的那个帮。先打他们挂牌的人,没有就攻他们占着的灵脉,都没有就不开。</summary>
        public void StartFeudBattle() =>
            StartBattle(new StartGuildWarBattleRequest { TargetKind = GuildWarTargetKind.FeudOpponent });

        public void StartLivePvpBattle(ulong targetPlayerId, uint leylineId = 0) =>
            StartBattle(new StartGuildWarBattleRequest
            {
                TargetKind = GuildWarTargetKind.LivePlayer,
                TargetPlayerId = targetPlayerId,
                LeylineId = leylineId,
            });

        public void StartLeylineSiege(uint leylineId) =>
            StartBattle(new StartGuildWarBattleRequest
            {
                TargetKind = GuildWarTargetKind.LeylineGarrison,
                LeylineId = leylineId,
            });

        public void StartBountyBattle(ulong bountyId, ulong targetPlayerId) =>
            StartBattle(new StartGuildWarBattleRequest
            {
                TargetKind = GuildWarTargetKind.Bounty,
                BountyId = bountyId,
                TargetPlayerId = targetPlayerId,
            });

        public void AttackFieldPlayer(ulong targetPlayerId, ulong bountyId = 0) =>
            StartBattle(new StartGuildWarBattleRequest
            {
                TargetKind = GuildWarTargetKind.FieldPlayer,
                TargetPlayerId = targetPlayerId,
                BountyId = bountyId,
            });

        private void StartBattle(StartGuildWarBattleRequest req)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0219))) return;
            if (ActionInFlight) return;
            ActionInFlight = true;
            LastConflictBattleId = 0;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Status = UiText.Get(UiTextIds.GAME_GUILD_0220);
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            _net.Call(GuildServiceRpc.StartGuildWarBattleMessageId, req, StartGuildWarBattleResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage))
                    {
                        if (resp.ErrorMessage.Id == (uint)guild_error.KGuildWarTargetInBattle && resp.OffenderBattleId != 0)
                        {
                            LastConflictBattleId = resp.OffenderBattleId;
                            ApplyError(resp.ErrorMessage);
                            TargetAlreadyInBattle?.Invoke(resp.OffenderBattleId);
                            return;
                        }
                        ApplyError(resp.ErrorMessage, resp.OffenderPlayerId);
                        ActionRefused?.Invoke(LastError);
                        return;
                    }
                    Status = UiText.Format(UiTextIds.GAME_GUILD_0340, GuildWarText.BattleKindLabel(resp.WarBattleKind));
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                    ActionRefused?.Invoke(LastError);
                });
        }

        public void ClaimMilestone(uint milestoneId)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0222))) return;
            if (ActionInFlight || milestoneId == 0) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new ClaimGuildWarMilestoneRequest { MilestoneId = milestoneId };
            _net.Call(GuildServiceRpc.ClaimGuildWarMilestoneMessageId, req, ClaimGuildWarMilestoneResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null && resp.Milestone != null) Overview = Overview.WithMilestone(resp.Milestone);
                    Status = ClaimStatusText(resp.AssetOrderStatus,
                        UiText.Get(UiTextIds.GAME_GUILD_0223), UiText.Get(UiTextIds.GAME_GUILD_0224));
                    if (resp.AssetOrderStatus != GuildAssetOrderStatus.Pending) AssetsChanged?.Invoke();
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void ClaimDividend()
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0225))) return;
            if (ActionInFlight) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new ClaimGuildWarDividendRequest();
            _net.Call(GuildServiceRpc.ClaimGuildWarDividendMessageId, req, ClaimGuildWarDividendResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null && resp.Dividend != null) Overview = Overview.WithDividend(resp.Dividend);
                    Status = ClaimStatusText(resp.AssetOrderStatus,
                        UiText.Format(UiTextIds.GAME_GUILD_0226, resp.ClaimedCount), UiText.Format(UiTextIds.GAME_GUILD_0227, resp.ClaimedCount));
                    if (resp.AssetOrderStatus != GuildAssetOrderStatus.Pending) AssetsChanged?.Invoke();
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void PostBounty(ulong targetPlayerId, GuildWarBountyTier tier, bool publicBoard)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0228))) return;
            if (ActionInFlight || targetPlayerId == 0 || tier == GuildWarBountyTier.Unspecified) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new PostGuildWarBountyRequest
            {
                TargetPlayerId = targetPlayerId,
                Tier = tier,
                PublicBoard = publicBoard,
            };
            _net.Call(GuildServiceRpc.PostGuildWarBountyMessageId, req, PostGuildWarBountyResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null && resp.Bounty != null)
                        Overview = Overview.WithUpsertedBounty(new GuildWarBountySnapshot(resp.Bounty));
                    // 服务端回读了当场投递之后的追杀令:扣款确认中 = 还在结算,结局另有推送(NoteBountyEscrowSettled);
                    // 扣款未成 = 托管没扣成、追杀令作废;其余(追杀中;公费档发单即生效)= 已发布。
                    var bountyStatus = resp.Bounty?.Status ?? GuildWarBountyStatus.Unspecified;
                    if (bountyStatus == GuildWarBountyStatus.EscrowPending) Status = UiText.Get(UiTextIds.GAME_GUILD_0229);
                    else if (bountyStatus == GuildWarBountyStatus.EscrowFailed) Status = UiText.Get(UiTextIds.GAME_GUILD_0328);
                    else Status = UiText.Get(UiTextIds.GAME_GUILD_0230);
                    if (bountyStatus != GuildWarBountyStatus.EscrowPending) AssetsChanged?.Invoke();
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void TrackBounty(ulong bountyId)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0231))) return;
            if (ActionInFlight || bountyId == 0) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new TrackGuildWarBountyRequest { BountyId = bountyId };
            _net.Call(GuildServiceRpc.TrackGuildWarBountyMessageId, req, TrackGuildWarBountyResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null)
                    {
                        for (int i = 0; i < Overview.Bounties.Count; i++)
                        {
                            if (Overview.Bounties[i].BountyId == bountyId)
                            {
                                Overview = Overview.WithUpsertedBounty(Overview.Bounties[i].WithTrackResult(resp));
                                break;
                            }
                        }
                    }
                    Status = !resp.TargetOnline
                        ? UiText.Get(UiTextIds.GAME_GUILD_0232)
                        : resp.InSafeZone
                            ? UiText.Get(UiTextIds.GAME_GUILD_0233)
                            : UiText.Format(UiTextIds.GAME_GUILD_0234,GuildWarText.SceneName(resp.SceneConfigId),resp.ChannelNo);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        /// <summary>
        /// 刚打完的一局若是帮战就去取结算。看终局包里的模式,不看是谁发起的:被打的一方和同队的人也有结算页,
        /// 输的人要在那里发追杀令。终局包可能晚到,所以界面每帧来问;同一局只取一次。
        /// </summary>
        public void ObserveFinishedBattle()
        {
            ObserveConnection();
            var end = _lastBattleEnd?.Invoke();
            if (end == null || end.BattleId == 0 || end.BattleId == _warBattleEnd?.BattleId) return;
            if (!_net.IsReady || PlayerId == 0 || BattleClient.IsVoidEnd(end)) return;
            var mode = (Match.MatchMode)(end.Settlement?.MatchMode ?? 0u);
            if (mode != Match.MatchMode.GuildWarPvp && mode != Match.MatchMode.GuildWarSiege) return;
            _warBattleEnd = end;
            _pollingBattleId = end.BattleId;
            _pollAttemptIndex = 0;
            _nextPollMonoMs = _monotonicMs();
            _pollRequestInFlight = false;
            SendBattleResultQuery(end.BattleId);
        }

        /// <summary>
        /// 界面每隔几秒报一次附近有哪些人。走开的人当场从 FieldTargets 去掉;只有来了没问过的人、刚点选了人
        /// (MarkFieldTargetsStale)或隔满 FieldRefreshIntervalMs 才去问帮会服务 —— 站在野外的每个人都在报,
        /// 人没变也次次都问,帮会服务收到的几乎全是重复请求。没问成也等下一轮:服务端忙的时候不加倍地问。
        /// </summary>
        public void ObserveFieldPlayers(IReadOnlyList<ulong> nearby)
        {
            ObserveConnection();
            var present = new HashSet<ulong>(nearby);
            _askedFieldPlayers.IntersectWith(present); // 走开又回来的算新来的
            var remaining = new List<GuildWarFieldTargetSnapshot>(FieldTargets.Count);
            foreach (var target in FieldTargets)
                if (present.Contains(target.PlayerId)) remaining.Add(target);
            if (remaining.Count != FieldTargets.Count)
            {
                FieldTargets = remaining.AsReadOnly();
                Changed?.Invoke();
            }
            if (_monotonicMs() >= _nextFieldRefreshMonoMs || !present.IsSubsetOf(_askedFieldPlayers))
                InspectFieldWarTargets(nearby);
        }

        /// <summary>刚点选了野外的一个人:下一次 ObserveFieldPlayers 就重问,挑战 / 观战按钮按最新状态给。</summary>
        public void MarkFieldTargetsStale() => _nextFieldRefreshMonoMs = 0;

        public void InspectFieldWarTargets(IReadOnlyList<ulong> playerIds)
        {
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0 || playerIds == null || playerIds.Count == 0) return;
            var req = new InspectFieldWarTargetsRequest();
            int count = Math.Min(MaxFieldInspectPlayers, playerIds.Count);
            for (int i = 0; i < count; i++)
                if (playerIds[i] != 0) req.PlayerIds.Add(playerIds[i]);
            if (req.PlayerIds.Count == 0) return;
            _askedFieldPlayers.Clear();
            _askedFieldPlayers.UnionWith(req.PlayerIds);
            _nextFieldRefreshMonoMs = _monotonicMs() + FieldRefreshIntervalMs;

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            _net.Call(GuildServiceRpc.InspectFieldWarTargetsMessageId, req, InspectFieldWarTargetsResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    if (HasError(resp?.ErrorMessage)) return;
                    var list = new List<GuildWarFieldTargetSnapshot>(resp.Targets.Count);
                    for (int i = 0; i < resp.Targets.Count; i++)
                        list.Add(new GuildWarFieldTargetSnapshot(resp.Targets[i]));
                    FieldTargets = list.AsReadOnly();
                    Changed?.Invoke();
                },
                _ => { });
        }

        public void IssueFeud(ulong targetGuildId)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0236))) return;
            if (ActionInFlight || targetGuildId == 0) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new IssueGuildWarFeudRequest { TargetGuildId = targetGuildId };
            _net.Call(GuildServiceRpc.IssueGuildWarFeudMessageId, req, IssueGuildWarFeudResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null) Overview = Overview.WithFeud(resp.Feud, resp.NextIssueAtMs);
                    Status = UiText.Get(UiTextIds.GAME_GUILD_0237);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void RespondFeud(ulong feudId, bool accept)
        {
            ObserveConnection();
            if (!EnsureReady(UiText.Get(UiTextIds.GAME_GUILD_0238))) return;
            if (ActionInFlight || feudId == 0) return;
            ActionInFlight = true;
            LastError = string.Empty;
            LastErrorTipId = 0;
            Changed?.Invoke();

            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            var req = new RespondGuildWarFeudRequest { FeudId = feudId, Accept = accept };
            _net.Call(GuildServiceRpc.RespondGuildWarFeudMessageId, req, RespondGuildWarFeudResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    if (HasError(resp?.ErrorMessage)) { ApplyError(resp.ErrorMessage); return; }
                    if (Overview != null) Overview = Overview.WithFeud(resp.Feud);
                    Status = accept ? UiText.Get(UiTextIds.GAME_GUILD_0239) : UiText.Get(UiTextIds.GAME_GUILD_0240);
                    Changed?.Invoke();
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    ActionInFlight = false;
                    ApplyTransportError(err);
                });
        }

        public void Tick()
        {
            if (_disposed) return;
            ObserveConnection();
            if (_pollingBattleId == 0 || _pollRequestInFlight) return;
            if (!_net.IsReady || PlayerId == 0) return;
            if (_monotonicMs() < _nextPollMonoMs) return;
            SendBattleResultQuery(_pollingBattleId);
        }

        private void SendBattleResultQuery(ulong battleId)
        {
            if (_pollRequestInFlight) return;
            _pollRequestInFlight = true;
            int gen = _generation;
            ulong player = PlayerId;
            object conn = _connectionIdentity();
            _net.Call(GuildServiceRpc.GetGuildWarBattleResultMessageId,
                new GetGuildWarBattleResultRequest { BattleId = battleId },
                GetGuildWarBattleResultResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player, conn) || _pollingBattleId != battleId) return;
                    _pollRequestInFlight = false;
                    if (HasError(resp?.ErrorMessage))
                    {
                        StopSettlementPolling();
                        ApplyError(resp.ErrorMessage);
                        return;
                    }
                    var snap = new GuildWarBattleSettlementSnapshot(resp, _warBattleEnd);
                    ActiveSettlement = snap;
                    if (snap.Settled)
                    {
                        StopSettlementPolling();
                        Status = UiText.Get(UiTextIds.GAME_GUILD_0241);
                        Changed?.Invoke();
                        SettlementOpened?.Invoke(snap);
                    }
                    else
                    {
                        ScheduleNextSettlementPoll();
                        Status = UiText.Get(UiTextIds.GAME_GUILD_0242);
                        Changed?.Invoke();
                        if (_pollAttemptIndex == 1) SettlementOpened?.Invoke(snap);
                    }
                },
                err =>
                {
                    if (!IsCurrent(gen, player, conn)) return;
                    _pollRequestInFlight = false;
                    ScheduleNextSettlementPoll();
                    ApplyTransportError(err);
                });
        }

        private void ScheduleNextSettlementPoll()
        {
            if (_pollAttemptIndex >= SettlementBackoffSeconds.Length)
            {
                StopSettlementPolling();
                Status = UiText.Get(UiTextIds.GAME_GUILD_0243);
                return;
            }
            long delayMs = (long)(SettlementBackoffSeconds[_pollAttemptIndex] * 1000d);
            _pollAttemptIndex++;
            _nextPollMonoMs = _monotonicMs() + delayMs;
        }

        private void StopSettlementPolling()
        {
            _pollingBattleId = 0;
            _pollAttemptIndex = 0;
            _nextPollMonoMs = 0;
            _pollRequestInFlight = false;
        }

        private void HandleAlertMessage(MessageContent content)
        {
            if (_disposed || content == null || content.SerializedMessage == null) return;
            GuildWarAlertS2C msg;
            try { msg = GuildWarAlertS2C.Parser.ParseFrom(content.SerializedMessage); }
            catch (InvalidProtocolBufferException) { return; }
            var snap = new GuildWarAlertSnapshot(msg);
            Status = GuildWarText.FormatAlert(snap);
            Changed?.Invoke();
            AlertReceived?.Invoke(snap);
        }

        private void HandleDisconnected()
        {
            if (_disposed) return;
            Reset();
        }

        private void AnchorServerTime(ulong serverTimeMs)
        {
            if (serverTimeMs == 0) return;
            _serverAnchorMs = serverTimeMs;
            _serverAnchorMonoMs = _monotonicMs();
        }

        private bool EnsureReady(string notReadyMessage)
        {
            if (_disposed) return false;
            if (!_net.IsReady || PlayerId == 0)
            {
                LastError = notReadyMessage;
                Status = notReadyMessage;
                Changed?.Invoke();
                return false;
            }
            return true;
        }

        private bool IsCurrent(int generation, ulong player, object connection) =>
            !_disposed
            && generation == _generation
            && _net.IsReady
            && PlayerId == player
            && ReferenceEquals(connection, _connectionIdentity());

        private static bool HasError(TipInfoMessage tip) => tip != null && tip.Id != 0;

        private void ApplyError(TipInfoMessage tip, ulong offenderPlayerId = 0)
        {
            LastErrorTipId = tip.Id;
            FeatureUnavailable = tip.Id == (uint)common_error.KFeatureUnavailable
                || tip.Id == (uint)guild_error.KGuildWarNotOpen;
            LastError = GuildWarText.DescribeError(tip);
            // 队里有人不合格:只说原因,队长不知道该找谁。
            if (tip.Id == (uint)guild_error.KGuildWarTeamInvalid && offenderPlayerId != 0)
                LastError += $" ({NearbyOrGuildMateName(offenderPlayerId)})";
            Status = LastError;
            Changed?.Invoke();
        }

        private string NearbyOrGuildMateName(ulong playerId)
        {
            foreach (var target in FieldTargets)
                if (target.PlayerId == playerId) return target.PlayerName;
            return _guildMateName(playerId);
        }

        private void ApplyTransportError(string error)
        {
            LastErrorTipId = 0;
            LastError = string.IsNullOrWhiteSpace(error) ? UiText.Get(UiTextIds.GAME_GUILD_0244) : UiText.Get(UiTextIds.GAME_GUILD_0245) + error;
            Status = LastError;
            Changed?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopSettlementPolling();
            _net.Disconnected -= HandleDisconnected;
            if (ReferenceEquals(Instance, this)) Instance = null;
        }
    }
}
