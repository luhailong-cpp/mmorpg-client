using System;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Season
{
    /// <summary>
    /// 赛季技能与赛季印客户端网络协调器（RPC 453–455，纯 C#，零 UnityEngine 依赖，WebGL2/IL2CPP 安全）。
    /// 负责拉取赛季快照、按 Revision 单调更新、切换赛季印与幂等追赶，以及断线/切角复位。
    /// </summary>
    public sealed class SeasonClient : IDisposable
    {
        public static SeasonClient Instance { get; private set; }

        public const float MinStateIntervalSeconds = 2.0f;
        public const float MinActionIntervalSeconds = 0.8f;

        public static string UnsupportedMessage => UiText.Get(UiTextIds.GAME_SEASON_0001);
        public static string NotConnectedMessage => UiText.Get(UiTextIds.GAME_AFKPASS_0032);
        public static string StateUnavailableMessage => UiText.Get(UiTextIds.GAME_SEASON_0002);
        public static string EquipPendingMessage => UiText.Get(UiTextIds.GAME_SEASON_0003);
        public static string EquippedMessage => UiText.Get(UiTextIds.GAME_SEASON_0004);
        public static string CatchupPendingMessage => UiText.Get(UiTextIds.GAME_SEASON_0005);
        public static string CatchupDoneMessage => UiText.Get(UiTextIds.GAME_SEASON_0006);
        public static string TooFastMessage => UiText.Get(UiTextIds.GAME_AFKPASS_0028);
        public static string RecoveryMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0122);

        private readonly IBattleTransport _net;
        private readonly SeasonMessageIds _messageIds;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<float> _clock;

        private object _observedConnection;
        private ulong _observedPlayerId;
        private bool _disposed;
        private int _generation;
        private float _nextStateAt = float.NegativeInfinity;
        private float _nextActionAt = float.NegativeInfinity;
        private bool _stateQueued;

        public event Action Changed;
        public event Action<string> Notice;
        public event Action<SeasonSealCatchupEvent> SealCatchupCompleted;

        public global::SeasonStateSnapshot Snapshot { get; private set; }
        public global::WuxingTowerStateSnapshot TowerSnapshot { get; private set; }
        public bool TowerStatePending { get; private set; }
        public uint EquippedFormationId => Snapshot?.EquippedFormationId ?? 0u;
        public uint WuxingElement => Snapshot?.WuxingElement ?? 0u;
        public uint YinYangStance => Snapshot != null && Snapshot.YinyangStance != 0u ? Snapshot.YinyangStance : CoreLoop.WuxingExpansionModels.StanceYang;
        public uint UnlockedWuxingMask => Snapshot?.UnlockedWuxingMask ?? 0u;
        public bool IsNewbieWuxingFree => Snapshot != null && Snapshot.WuxingUnlockCostGold == 0ul && Snapshot.WuxingFreeBelowLevel > 0u;
        public ulong WuxingUnlockCostGold => Snapshot != null
            ? (Snapshot.WuxingFreeBelowLevel > 0u ? Snapshot.WuxingUnlockCostGold : (Snapshot.WuxingUnlockCostGold > 0ul ? Snapshot.WuxingUnlockCostGold : CoreLoop.WuxingExpansionModels.UnlockCostGold))
            : CoreLoop.WuxingExpansionModels.UnlockCostGold;
        public uint WuxingFreeBelowLevel => Snapshot != null && Snapshot.WuxingFreeBelowLevel > 0u ? Snapshot.WuxingFreeBelowLevel : CoreLoop.WuxingExpansionModels.UnlockFreeBelowLevel;
        public ulong GoldWithBindBalance => Snapshot?.GoldWithBindBalance ?? 0ul;
        public bool IsWuxingElementUnlocked(uint element) =>
            IsNewbieWuxingFree || CoreLoop.WuxingExpansionModels.IsElementUnlocked(UnlockedWuxingMask, element);
        public System.Collections.Generic.IReadOnlyList<global::SavedBattleBuildBookmarkView> SavedBuilds =>
            Snapshot != null
                ? (System.Collections.Generic.IReadOnlyList<global::SavedBattleBuildBookmarkView>)Snapshot.SavedBuilds
                : System.Array.Empty<global::SavedBattleBuildBookmarkView>();
        public uint SavedBuildCapacity => Snapshot != null && Snapshot.SavedBuildCapacity > 0u ? Snapshot.SavedBuildCapacity : 12u;
        public uint MaxSavedBuildCapacity => Snapshot != null && Snapshot.MaxSavedBuildCapacity > 0u ? Snapshot.MaxSavedBuildCapacity : 48u;
        public ulong NextSavedBuildExpandPriceDiamond => Snapshot?.NextSavedBuildExpandPriceDiamond ?? 0ul;
        public bool StatePending { get; private set; }
        public bool ActionPending { get; private set; }
        public bool RequiresReconnect { get; private set; }
        public string Status { get; private set; } = "";
        public bool StatusIsError { get; private set; }

        public bool IsSupported => _messageIds.IsSupported;
        public bool Ready => IsSupported && !_disposed && _net.IsReady && _net.PlayerId != 0;

        public SeasonClient(
            IBattleTransport transport,
            Func<object> connectionIdentity,
            Func<float> clock,
            SeasonMessageIds? messageIds = null)
        {
            _net = transport ?? throw new ArgumentNullException(nameof(transport));
            _connectionIdentity = connectionIdentity ?? throw new ArgumentNullException(nameof(connectionIdentity));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _messageIds = messageIds ?? SeasonMessageIds.Generated;
            _observedConnection = _connectionIdentity();
            _observedPlayerId = _net.PlayerId;
            _net.Disconnected += HandleDisconnected;
            if (!IsSupported) SetStatus(UnsupportedMessage, false);
        }

        public static SeasonClient Attach(
            IBattleTransport transport,
            Func<object> connectionIdentity,
            Func<float> clock,
            SeasonMessageIds? messageIds = null)
        {
            Instance?.Dispose();
            var client = new SeasonClient(transport, connectionIdentity, clock, messageIds);
            Instance = client;
            return client;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _net.Disconnected -= HandleDisconnected;
            _disposed = true;
            ++_generation;
            StatePending = false;
            ActionPending = false;
            if (Instance == this) Instance = null;
        }

        public void RequestState(bool force = false)
        {
            if (_disposed) return;
            if (!IsSupported) { SetStatus(UnsupportedMessage, false); return; }
            ObserveConnection();
            if (!Ready) return;
            float now = _clock();
            if (StatePending)
            {
                if (force)
                {
                    _stateQueued = true;
                    _nextStateAt = now;
                }
                return;
            }
            if (!force && now < _nextStateAt)
            {
                _stateQueued = true;
                return;
            }
            SendGetState(now);
        }

        public bool EquipSeal(uint sealId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsSupported) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            if (Snapshot == null || !Snapshot.Available || Snapshot.SeasonId == 0)
                return RejectLocally(SeasonModels.DescribeTip((uint)season_error.KSeasonNotOpen));
            if (sealId == 0)
                return RejectLocally(SeasonModels.DescribeTip((uint)season_error.KSeasonSealInvalid));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(EquipPendingMessage, false);
            Changed?.Invoke();

            var request = new global::EquipSeasonSealRequest
            {
                SeasonId = Snapshot.SeasonId,
                SealId = sealId,
            };
            _net.Call(_messageIds.EquipSeal, request, global::EquipSeasonSealResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplySnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0;
                    if (tipId != 0)
                    {
                        HandleWriteTip("EquipSeasonSeal", tipId);
                        return;
                    }
                    SetStatus(EquippedMessage, false);
                    Notice?.Invoke(EquippedMessage);
                    Changed?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
                    SetStatus(tipId != 0 ? SeasonModels.DescribeTip(tipId) : StateUnavailableMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        /// <summary>幂等追赶赛季印进度；pointsToBuy 为 0 表示按服务端当前剩余上限一次性补满。</summary>
        public bool CatchupSeal(uint pointsToBuy = 0u)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsSupported) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (Snapshot == null || !Snapshot.Available || Snapshot.SeasonId == 0)
                return RejectLocally(SeasonModels.DescribeTip((uint)season_error.KSeasonNotOpen));
            uint remaining = SeasonModels.RemainingCatchupPoints(Snapshot);
            if (remaining == 0)
                return RejectLocally(SeasonModels.DescribeTip((uint)season_error.KSeasonSealAlreadyMax));
            if (!Snapshot.CanCatchup)
                return RejectLocally(string.IsNullOrEmpty(Snapshot.ActionUnavailableReason)
                    ? SeasonModels.DescribeTip((uint)season_error.KSeasonCatchupDisabled)
                    : UiText.ResolveServerText(Snapshot.ActionUnavailableReason));
            uint effectivePoints = pointsToBuy == 0 || pointsToBuy > remaining ? remaining : pointsToBuy;
            ulong expectedTotal = effectivePoints == remaining && Snapshot.CatchupRemainingTotalPrice != 0
                ? Snapshot.CatchupRemainingTotalPrice
                : Snapshot.CatchupPricePerPoint * effectivePoints;
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(CatchupPendingMessage, false);
            Changed?.Invoke();

            var request = new global::CatchupSeasonSealRequest
            {
                ClientRequestId = requestKey,
                SeasonId = Snapshot.SeasonId,
                PointsToBuy = effectivePoints,
                ExpectedCurrencyType = Snapshot.CatchupCurrencyType,
                ExpectedTotalPrice = expectedTotal,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.CatchupSeal, request, global::CatchupSeasonSealResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        if (response.State != null) ApplySnapshot(response.State);
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("CatchupSeasonSeal", tipId);
                            return;
                        }
                        string doneMsg = response.Replayed ? UiText.Get(UiTextIds.GAME_SEASON_0007) : CatchupDoneMessage;
                        SetStatus(doneMsg, false);
                        Notice?.Invoke(doneMsg);
                        SealCatchupCompleted?.Invoke(new SeasonSealCatchupEvent(
                            request.SeasonId,
                            response.AddedPoints,
                            response.SpentCurrency,
                            response.Replayed));
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleCatchupTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        public void HandleSceneEntered()
        {
            if (_disposed) return;
            ObserveConnection();
            if (Snapshot == null && !StatePending) RequestState();
        }

        public void HandleBattleSettled()
        {
            if (_disposed) return;
            ObserveConnection();
            if (Ready)
            {
                RequestState(force: true);
                if (TowerSnapshot != null && TowerSnapshot.RunActive)
                    RequestWuxingTowerState(force: true);
            }
        }

        public bool EquipFormation(uint formationId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.EquipWuxingFormation == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            if (formationId > 5u) return RejectLocally(UiText.Get(UiTextIds.GAME_SEASON_0008));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0009), false);
            Changed?.Invoke();

            var req = new global::EquipWuxingFormationRequest { FormationId = formationId };
            _net.Call(_messageIds.EquipWuxingFormation, req, global::EquipWuxingFormationResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplySnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("EquipWuxingFormation", tipId); return; }
                    string done = formationId == 0u ? UiText.Get(UiTextIds.GAME_SEASON_0010) : UiText.Get(UiTextIds.GAME_SEASON_0011);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(StateUnavailableMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        /// <summary>战外切换本命五行或拨动阴阳攻守拨片（&lt;30 级全免；&gt;=30 级参悟新五行一次性 2000 银两，已参悟五行与阴阳拨片 0 银两秒切）。</summary>
        public bool ConfigureWuxingAffinity(uint wuxingElement, uint yinyangStance)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.ConfigureWuxingAffinity == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            if (wuxingElement == 0u && yinyangStance == 0u)
                return RejectLocally(SeasonModels.DescribeTip((uint)common_error.KInvalidParameter));
            if (wuxingElement != 0u && !CoreLoop.WuxingExpansionModels.IsValidElement(wuxingElement))
                return RejectLocally(SeasonModels.DescribeTip((uint)common_error.KInvalidParameter));
            if (yinyangStance != 0u && !CoreLoop.WuxingExpansionModels.IsValidStance(yinyangStance))
                return RejectLocally(SeasonModels.DescribeTip((uint)common_error.KInvalidParameter));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0009), false);
            Changed?.Invoke();

            var req = new global::ConfigureWuxingAffinityRequest
            {
                WuxingElement = wuxingElement,
                YinyangStance = yinyangStance,
            };
            _net.Call(_messageIds.ConfigureWuxingAffinity, req, global::ConfigureWuxingAffinityResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplySnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("ConfigureWuxingAffinity", tipId); return; }
                    uint effElem = response.WuxingElement != 0u ? response.WuxingElement : WuxingElement;
                    uint effStance = response.YinyangStance != 0u ? response.YinyangStance : YinYangStance;
                    string stanceTitle = CoreLoop.WuxingExpansionModels.StanceFullName(effElem, effStance);
                    string done = response.GoldSpent > 0ul
                        ? UiText.Format(UiTextIds.GAME_WUXING_TOAST_UNLOCKED_FMT, stanceTitle, response.GoldSpent)
                        : UiText.Format(UiTextIds.GAME_WUXING_TOAST_SWITCHED_FMT, stanceTitle);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0u;
                    SetStatus(tipId != 0u ? SeasonModels.DescribeTip(tipId) : StateUnavailableMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        public void RequestWuxingTowerState(bool force = false)
        {
            if (_disposed || _messageIds.GetWuxingTowerState == 0u) return;
            ObserveConnection();
            if (!Ready || (TowerStatePending && !force)) return;
            TowerStatePending = true;
            int generation = _generation;
            Changed?.Invoke();
            _net.Call(_messageIds.GetWuxingTowerState, new global::GetWuxingTowerStateRequest(),
                global::GetWuxingTowerStateResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    TowerStatePending = false;
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId == 0u && response.State != null)
                        ApplyTowerSnapshot(response.State);
                    else if (tipId != 0u)
                        SetInfoStatus(SeasonModels.DescribeTip(tipId), true);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    TowerStatePending = false;
                    SetInfoStatus(UiText.Get(UiTextIds.GAME_SEASON_0012), true);
                    Changed?.Invoke();
                });
        }

        public bool StartWuxingTowerRun() => StartWuxingTowerRun(false, 0u, 0u);

        public bool StartWuxingTowerRun(bool useFreePreset, uint characterPresetId = 0u, uint petPresetId = 0u)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.StartWuxingTowerRun == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;

            ActionPending = true;
            int generation = _generation;
            var req = new global::StartWuxingTowerRunRequest
            {
                UseFreePreset = useFreePreset,
                CharacterPresetId = useFreePreset ? characterPresetId : 0u,
                PetPresetId = useFreePreset ? petPresetId : 0u,
            };
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0013), false);
            Changed?.Invoke();
            _net.Call(_messageIds.StartWuxingTowerRun, req,
                global::StartWuxingTowerRunResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplyTowerSnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("StartWuxingTowerRun", tipId); return; }
                    string done = useFreePreset
                        ? UiText.Get(UiTextIds.GAME_SEASON_0014)
                        : UiText.Get(UiTextIds.GAME_SEASON_0015);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0016), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool ChooseWuxingRealmBranch(uint branch)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.ChooseWuxingRealmBranch == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending || TowerSnapshot == null || !TowerSnapshot.RunActive) return false;
            if (branch != 1u && branch != 2u) return RejectLocally(UiText.Get(UiTextIds.GAME_SEASON_0017));

            ActionPending = true;
            int generation = _generation;
            var req = new global::ChooseWuxingRealmBranchRequest
            {
                ExpectedRunId = TowerSnapshot.RunId,
                Branch = branch,
            };
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0018), false);
            Changed?.Invoke();
            _net.Call(_messageIds.ChooseWuxingRealmBranch, req,
                global::ChooseWuxingRealmBranchResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplyTowerSnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("ChooseWuxingRealmBranch", tipId); return; }
                    string done = branch == 1u ? UiText.Get(UiTextIds.GAME_SEASON_0019) : UiText.Get(UiTextIds.GAME_SEASON_0020);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0021), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool ResolveWuxingRealmEvent(uint optionIndex, uint targetBoonId = 0u)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.ResolveWuxingRealmEvent == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending || TowerSnapshot == null || !TowerSnapshot.RunActive) return false;
            if (optionIndex != 1u && optionIndex != 2u) return RejectLocally(UiText.Get(UiTextIds.GAME_SEASON_0022));

            ActionPending = true;
            int generation = _generation;
            var req = new global::ResolveWuxingRealmEventRequest
            {
                ExpectedRunId = TowerSnapshot.RunId,
                OptionIndex = optionIndex,
                TargetBoonId = targetBoonId,
            };
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0023), false);
            Changed?.Invoke();
            _net.Call(_messageIds.ResolveWuxingRealmEvent, req,
                global::ResolveWuxingRealmEventResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplyTowerSnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("ResolveWuxingRealmEvent", tipId); return; }
                    string done = response.GrantedBoonId != 0u && CoreLoop.WuxingExpansionModels.TryFindSigil(response.GrantedBoonId, out var boon)
                        ? UiText.Format(UiTextIds.GAME_SEASON_0024,boon.Name)
                        : UiText.Get(UiTextIds.GAME_SEASON_0025);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0026), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool PickWuxingTowerSigil(uint sigilId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.PickWuxingTowerSigil == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending || TowerSnapshot == null || !TowerSnapshot.RunActive) return false;

            ActionPending = true;
            int generation = _generation;
            var req = new global::PickWuxingTowerSigilRequest
            {
                ExpectedRunId = TowerSnapshot.RunId,
                SigilId = sigilId,
            };
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0027), false);
            Changed?.Invoke();
            _net.Call(_messageIds.PickWuxingTowerSigil, req, global::PickWuxingTowerSigilResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplyTowerSnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("PickWuxingTowerSigil", tipId); return; }
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0028), false);
                    Notice?.Invoke(UiText.Get(UiTextIds.GAME_SEASON_0029));
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0030), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool AbandonWuxingTowerRun()
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.AbandonWuxingTowerRun == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending || TowerSnapshot == null) return false;

            ActionPending = true;
            int generation = _generation;
            var req = new global::AbandonWuxingTowerRunRequest { ExpectedRunId = TowerSnapshot.RunId };
            Changed?.Invoke();
            _net.Call(_messageIds.AbandonWuxingTowerRun, req, global::AbandonWuxingTowerRunResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplyTowerSnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("AbandonWuxingTowerRun", tipId); return; }
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0031), false);
                    Notice?.Invoke(UiText.Get(UiTextIds.GAME_SEASON_0032));
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0033), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool SaveBattleBuildBookmark(global::SavedBattleBuildBookmarkView bookmark)
        {
            if (_disposed || bookmark == null) return false;
            ObserveConnection();
            if (_messageIds.SaveBattleBuildBookmark == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;

            ActionPending = true;
            int generation = _generation;
            var req = new global::SaveBattleBuildBookmarkRequest { Bookmark = bookmark.Clone() };
            Changed?.Invoke();
            _net.Call(_messageIds.SaveBattleBuildBookmark, req, global::SaveBattleBuildBookmarkResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("SaveBattleBuildBookmark", tipId); return; }
                    ReplaceSavedBookmarks(response.AllBookmarks);
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0034), false);
                    Notice?.Invoke(UiText.Get(UiTextIds.GAME_SEASON_0035));
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0036), true);
                    Changed?.Invoke();
                });
            return true;
        }

        public bool DeleteBattleBuildBookmark(ulong bookmarkId)
        {
            if (_disposed || bookmarkId == 0ul) return false;
            ObserveConnection();
            if (_messageIds.DeleteBattleBuildBookmark == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;

            ActionPending = true;
            int generation = _generation;
            var req = new global::DeleteBattleBuildBookmarkRequest { BookmarkId = bookmarkId };
            Changed?.Invoke();
            _net.Call(_messageIds.DeleteBattleBuildBookmark, req, global::DeleteBattleBuildBookmarkResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("DeleteBattleBuildBookmark", tipId); return; }
                    ReplaceSavedBookmarks(response.AllBookmarks);
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0037), false);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0038), true);
                    Changed?.Invoke();
                });
            return true;
        }

        /// <summary>569 设定/清除「往季徽章追忆」指定目标（0=自动顺延首个未解锁往季；纯免费零收费）。</summary>
        public bool SetRetroHonorTarget(uint seasonId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.SetRetroHonorTarget == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0039), false);
            Changed?.Invoke();

            var req = new global::SetRetroHonorTargetRequest { SeasonId = seasonId };
            _net.Call(_messageIds.SetRetroHonorTarget, req, global::SetRetroHonorTargetResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplySnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("SetRetroHonorTarget", tipId); return; }
                    string msg = seasonId == 0u ? UiText.Get(UiTextIds.GAME_SEASON_0040) : UiText.Get(UiTextIds.GAME_SEASON_0041);
                    SetStatus(msg, false);
                    Notice?.Invoke(msg);
                    Changed?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0u;
                    SetStatus(tipId != 0u ? SeasonModels.DescribeTip(tipId) : StateUnavailableMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        private void ApplyTowerSnapshot(global::WuxingTowerStateSnapshot incoming)
        {
            if (incoming == null) return;
            if (TowerSnapshot != null && incoming.WeekKey == TowerSnapshot.WeekKey && incoming.Revision < TowerSnapshot.Revision)
                return;
            TowerSnapshot = incoming.Clone();
        }

        private void ReplaceSavedBookmarks(Google.Protobuf.Collections.RepeatedField<global::SavedBattleBuildBookmarkView> all)
        {
            if (all == null) return;
            if (Snapshot == null) Snapshot = new global::SeasonStateSnapshot();
            Snapshot.SavedBuilds.Clear();
            for (int i = 0; i < all.Count; ++i)
                Snapshot.SavedBuilds.Add(all[i].Clone());
        }

        public void HandleDisconnected()
        {
            if (_disposed) return;
            Reset();
            Changed?.Invoke();
        }

        public void Tick()
        {
            if (_disposed || !IsSupported) return;
            ObserveConnection();
            float now = _clock();
            if (_stateQueued && Ready && !StatePending && now >= _nextStateAt)
                SendGetState(now);
        }

        private void SendGetState(float now)
        {
            _stateQueued = false;
            StatePending = true;
            _nextStateAt = now + MinStateIntervalSeconds;
            int generation = _generation;
            Changed?.Invoke();

            _net.Call(_messageIds.GetState, new global::GetSeasonStateRequest(), global::GetSeasonStateResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    StatePending = false;
                    uint tipId = response.ErrorMessage?.Id ?? 0;
                    if (tipId != 0 || response.State == null)
                    {
                        SetInfoStatus(tipId != 0 ? SeasonModels.DescribeTip(tipId) : StateUnavailableMessage, true);
                    }
                    else
                    {
                        ApplySnapshot(response.State);
                        if (Status == StateUnavailableMessage) SetInfoStatus("", false);
                    }
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    StatePending = false;
                    SetInfoStatus(StateUnavailableMessage, true);
                    Changed?.Invoke();
                });
        }

        private void HandleWriteTip(string opName, uint tipId)
        {
            if (tipId == (uint)common_error.KInvalidParameter) ClientRequestKeys.ReportKeyReused(opName);
            if (tipId == (uint)common_error.KRateLimitExceeded) _nextActionAt = _clock() + MinStateIntervalSeconds;
            SetStatus(SeasonModels.DescribeTip(tipId), true);
            if (tipId == (uint)season_error.KSeasonMismatch
                || tipId == (uint)season_error.KSeasonCatchupPriceChanged
                || tipId == (uint)season_error.KSeasonSealAlreadyMax
                || tipId == (uint)season_error.KSeasonHonorAlreadyUnlocked
                || tipId == (uint)season_error.KSeasonHonorTargetInvalid
                || tipId == (uint)season_error.KSeasonBuildBookmarkPriceChanged)
            {
                RequestState(force: true);
            }
            Changed?.Invoke();
        }

        private void HandleCatchupTransportError(string error, bool resent)
        {
            ActionPending = false;
            uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
            if (!resent && tipId != 0 && tipId != (uint)common_error.KServiceUnavailable)
            {
                if (tipId == (uint)common_error.KRateLimitExceeded) _nextActionAt = _clock() + MinStateIntervalSeconds;
                SetStatus(SeasonModels.DescribeTip(tipId), true);
            }
            else
            {
                RequiresReconnect = true;
                SetStatus(RecoveryMessage, true);
            }
            Changed?.Invoke();
        }

        private void ApplySnapshot(global::SeasonStateSnapshot incoming)
        {
            if (incoming == null) return;
            if (Snapshot != null
                && incoming.SeasonId == Snapshot.SeasonId
                && incoming.SeasonTerm == Snapshot.SeasonTerm
                && incoming.Revision < Snapshot.Revision)
                return;
            Snapshot = incoming.Clone();
        }

        /// <summary>扩容战报与配装收藏夹容量（12 -> 24 -> 36 -> 48，每次 +12 条）。报价取 <see cref="NextSavedBuildExpandPriceDiamond"/>，原样回传。</summary>
        public bool ExpandSavedBuildSlots(uint expectedCapacity, ulong expectedPriceDiamond)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (_messageIds.ExpandSavedBuildSlots == 0u) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_SEASON_0042), false);
            Changed?.Invoke();
            var req = new global::ExpandSavedBuildSlotsRequest
            {
                ClientRequestId = requestKey,
                ExpectedCapacity = expectedCapacity,
                ExpectedPriceDiamond = expectedPriceDiamond,
            };
            _net.Call(_messageIds.ExpandSavedBuildSlots, req, global::ExpandSavedBuildSlotsResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    if (response.State != null) ApplySnapshot(response.State);
                    uint tipId = response.ErrorMessage?.Id ?? 0u;
                    if (tipId != 0u) { HandleWriteTip("ExpandSavedBuildSlots", tipId); return; }
                    string done = UiText.Format(UiTextIds.GAME_SEASON_0043,response.NewCapacity);
                    SetStatus(done, false);
                    Notice?.Invoke(done);
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    SetStatus(RecoveryMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        private void ObserveConnection()
        {
            var current = _connectionIdentity();
            ulong currentPlayerId = _net.PlayerId;
            if (ReferenceEquals(current, _observedConnection) && currentPlayerId == _observedPlayerId) return;
            _observedConnection = current;
            _observedPlayerId = currentPlayerId;
            Reset();
        }

        private void Reset()
        {
            ++_generation;
            Snapshot = null;
            TowerSnapshot = null;
            TowerStatePending = false;
            StatePending = false;
            ActionPending = false;
            RequiresReconnect = false;
            _stateQueued = false;
            SetStatus(IsSupported ? "" : UnsupportedMessage, false);
        }

        private bool IsCurrent(int generation)
        {
            if (_disposed) return false;
            ObserveConnection();
            return generation == _generation;
        }

        private bool RejectLocally(string message)
        {
            SetStatus(message, true);
            Changed?.Invoke();
            return false;
        }

        private void SetInfoStatus(string message, bool isError)
        {
            if (RequiresReconnect) return;
            SetStatus(message, isError);
        }

        private void SetStatus(string message, bool isError)
        {
            Status = message ?? "";
            StatusIsError = isError && Status.Length != 0;
        }
    }
}
