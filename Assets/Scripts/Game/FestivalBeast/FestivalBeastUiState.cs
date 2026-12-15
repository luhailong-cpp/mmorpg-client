using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.FestivalBeast
{
    /// <summary>瑞兽迎春主面板底部主按钮语义（严格按需求第三节优先级收敛）。</summary>
    public enum FestivalBeastPrimaryButtonKind
    {
        Hidden = 0,
        ConfirmingClaim = 1,
        ClaimReward = 2,
        ContinueChallenge = 3,
        StartChallenge = 4,
        Blocked = 5,
    }

    /// <summary>瑞兽迎春主面板只读视图模型（纯 C#，零 UnityEngine 依赖，UI 仅绑定展示）。</summary>
    public sealed class FestivalBeastMainPanelViewModel
    {
        public string ActivityTitle { get; }
        public string PhaseBadgeText { get; }
        public string TimeWindowText { get; }
        public string CountdownText { get; }
        public string GoalSummaryText { get; }
        public uint CurrentWins { get; }
        public uint RequiredWins { get; }
        public string ProgressText { get; }
        public float ProgressRatio { get; }
        public bool IsLoadingInitial { get; }
        public bool ShowRefreshButton { get; }
        public string StatusBannerText { get; }
        public bool StatusBannerIsError { get; }

        public string ActivePetLabel { get; }
        public string ActivePetHintText { get; }
        public string CombatTipText { get; }

        public string EarnableMaterialText { get; }
        public string AvailableMaterialText { get; }
        public bool CanJumpMaterialClaim { get; }

        public FestivalBeastPrimaryButtonKind PrimaryButtonKind { get; }
        public string PrimaryButtonText { get; }
        public bool PrimaryButtonEnabled { get; }
        public string PrimarySubtext { get; }

        public bool ShowClaimedPetReceipt { get; }
        public string ClaimedPetReceiptText { get; }
        public bool ShowAppearanceEntry { get; }
        public bool IsDemoPreview { get; }

        public FestivalBeastMainPanelViewModel(
            string activityTitle,
            string phaseBadgeText,
            string timeWindowText,
            string countdownText,
            string goalSummaryText,
            uint currentWins,
            uint requiredWins,
            string progressText,
            float progressRatio,
            bool isLoadingInitial,
            bool showRefreshButton,
            string statusBannerText,
            bool statusBannerIsError,
            string activePetLabel,
            string activePetHintText,
            string combatTipText,
            string earnableMaterialText,
            string availableMaterialText,
            bool canJumpMaterialClaim,
            FestivalBeastPrimaryButtonKind primaryButtonKind,
            string primaryButtonText,
            bool primaryButtonEnabled,
            string primarySubtext,
            bool showClaimedPetReceipt,
            string claimedPetReceiptText,
            bool showAppearanceEntry,
            bool isDemoPreview)
        {
            ActivityTitle = activityTitle;
            PhaseBadgeText = phaseBadgeText;
            TimeWindowText = timeWindowText;
            CountdownText = countdownText;
            GoalSummaryText = goalSummaryText;
            CurrentWins = currentWins;
            RequiredWins = requiredWins;
            ProgressText = progressText;
            ProgressRatio = progressRatio;
            IsLoadingInitial = isLoadingInitial;
            ShowRefreshButton = showRefreshButton;
            StatusBannerText = statusBannerText;
            StatusBannerIsError = statusBannerIsError;
            ActivePetLabel = activePetLabel;
            ActivePetHintText = activePetHintText;
            CombatTipText = combatTipText;
            EarnableMaterialText = earnableMaterialText;
            AvailableMaterialText = availableMaterialText;
            CanJumpMaterialClaim = canJumpMaterialClaim;
            PrimaryButtonKind = primaryButtonKind;
            PrimaryButtonText = primaryButtonText;
            PrimaryButtonEnabled = primaryButtonEnabled;
            PrimarySubtext = primarySubtext;
            ShowClaimedPetReceipt = showClaimedPetReceipt;
            ClaimedPetReceiptText = claimedPetReceiptText;
            ShowAppearanceEntry = showAppearanceEntry;
            IsDemoPreview = isDemoPreview;
        }
    }

    /// <summary>瑞兽迎春战斗重击预告只读视图模型。</summary>
    public sealed class FestivalBeastBattleHudViewModel
    {
        public bool Visible { get; }
        public string RoundDisplayText { get; }
        public string HeadlineText { get; }
        public string HintText { get; }
        public bool IsWarningActive { get; }
        public bool IsExecutingRound { get; }
        public bool IsCancelled { get; }
        public ulong MarkedTargetActorId { get; }
        public string TargetMarkerText { get; }

        public FestivalBeastBattleHudViewModel(
            bool visible,
            string roundDisplayText,
            string headlineText,
            string hintText,
            bool isWarningActive,
            bool isExecutingRound,
            bool isCancelled,
            ulong markedTargetActorId,
            string targetMarkerText)
        {
            Visible = visible;
            RoundDisplayText = roundDisplayText;
            HeadlineText = headlineText;
            HintText = hintText;
            IsWarningActive = isWarningActive;
            IsExecutingRound = isExecutingRound;
            IsCancelled = isCancelled;
            MarkedTargetActorId = markedTargetActorId;
            TargetMarkerText = targetMarkerText;
        }
    }

    /// <summary>瑞兽迎春结算区块只读视图模型（嵌入现有结算界面）。</summary>
    public sealed class FestivalBeastSettlementViewModel
    {
        public string HeadlineText { get; }
        public string ProgressLineText { get; }
        public string MaterialGainLineText { get; }
        public string MaterialBalanceLineText { get; }
        public string SubNoteText { get; }
        public bool ShowClaimBeastButton { get; }
        public bool ClaimBeastButtonEnabled { get; }
        public string ClaimBeastButtonText { get; }
        public bool ShowRetryButton { get; }
        public bool ShowMaterialJumpButton { get; }
        public bool IsSettlingOrUnknown { get; }

        public FestivalBeastSettlementViewModel(
            string headlineText,
            string progressLineText,
            string materialGainLineText,
            string materialBalanceLineText,
            string subNoteText,
            bool showClaimBeastButton,
            bool claimBeastButtonEnabled,
            string claimBeastButtonText,
            bool showRetryButton,
            bool showMaterialJumpButton,
            bool isSettlingOrUnknown)
        {
            HeadlineText = headlineText;
            ProgressLineText = progressLineText;
            MaterialGainLineText = materialGainLineText;
            MaterialBalanceLineText = materialBalanceLineText;
            SubNoteText = subNoteText;
            ShowClaimBeastButton = showClaimBeastButton;
            ClaimBeastButtonEnabled = claimBeastButtonEnabled;
            ClaimBeastButtonText = claimBeastButtonText;
            ShowRetryButton = showRetryButton;
            ShowMaterialJumpButton = showMaterialJumpButton;
            IsSettlingOrUnknown = isSettlingOrUnknown;
        }
    }

    /// <summary>
    /// 瑞兽迎春纯 C# UI 状态推导器（零 UnityEngine 依赖，严格只读服务端权威快照，不自行计算资格、胜场或发奖）。
    /// </summary>
    public static class FestivalBeastUiState
    {
        public static string DefaultActivityName => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0040);
        public static string DefaultBossName => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0151);
        public static string DefaultGoalCopy => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0041);
        public static string DefaultCombatPrepTip => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0042);
        public static string BattleDefendHint => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0043);

        private static readonly UiLocalizationCache<IReadOnlyList<string>> __RulesLinesLocCache = new UiLocalizationCache<IReadOnlyList<string>>(() => new[]
        {
            UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0044),
            UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0045),
            UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0046),
            UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0047),
        });
        public static IReadOnlyList<string> RulesLines => __RulesLinesLocCache.Value;

        /// <summary>推导主面板展示模型，覆盖加载、失败、五阶段、在途恢复、满栏领宠、跨日材料与主按钮优先级。</summary>
        public static FestivalBeastMainPanelViewModel BuildMainPanel(
            FestivalBeastDetailSnapshot detail,
            bool detailLoading,
            bool launchBusy,
            bool claimBusy,
            bool hasPendingLaunch,
            bool hasPendingClaim,
            string statusMessage,
            bool statusIsError,
            ulong remainingMs,
            string activePetName,
            bool hasActivePet,
            bool activePetAlive,
            bool isDemoPreview = false)
        {
            string petLabel = BuildActivePetLabel(activePetName, hasActivePet, activePetAlive);
            string petHint = !hasActivePet
                ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0048)
                : !activePetAlive
                    ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0049)
                    : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0050);

            if (detail == null)
            {
                bool initial = detailLoading;
                string banner = initial
                    ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0051)
                    : !string.IsNullOrEmpty(statusMessage)
                        ? statusMessage
                        : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0052);
                return new FestivalBeastMainPanelViewModel(
                    DefaultActivityName,
                    initial ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0053) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0054),
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0055),
                    string.Empty,
                    DefaultGoalCopy,
                    0u, 3u, "—/3", 0f,
                    initial,
                    !initial,
                    banner,
                    !initial,
                    petLabel,
                    petHint,
                    DefaultCombatPrepTip,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0056),
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0057),
                    false,
                    FestivalBeastPrimaryButtonKind.Blocked,
                    initial ? UiText.Get(UiTextIds.COMMON_LOADING) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0058),
                    false,
                    banner,
                    false,
                    string.Empty,
                    false,
                    isDemoPreview);
            }

            string title = string.IsNullOrWhiteSpace(detail.ActivityName) ? DefaultActivityName : detail.ActivityName;
            string bossName = string.IsNullOrWhiteSpace(detail.BossName) ? DefaultBossName : detail.BossName;
            uint required = detail.RequiredWins == 0u ? 3u : detail.RequiredWins;
            uint current = detail.CurrentWins > required ? required : detail.CurrentWins;
            string goalCopy = UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0059,required,bossName);
            string progressText = $"{current}/{required}";
            float progressRatio = required == 0u ? 0f : Math.Min(1f, (float)current / required);

            string phaseBadge = FormatPhaseBadge(detail.Phase, detail.HasPermanentEligibility && !detail.RewardClaimed);
            string timeWindow = detail.EffectiveStartAtMs > 0UL && detail.EffectiveEndAtMs > detail.EffectiveStartAtMs
                ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0060,FestivalBeastModels.FormatBeijingDateTime(detail.EffectiveStartAtMs),FestivalBeastModels.FormatBeijingDateTime(detail.EffectiveEndAtMs))
                : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0061);
            string countdown = FormatCountdown(detail.Phase, remainingMs);

            string earnableText = FormatEarnableMaterialText(detail.MaterialSummary);
            string availableText = FormatAvailableMaterialText(detail.MaterialSummary);
            bool canJumpMaterial = detail.MaterialSummary != null && detail.MaterialSummary.AvailableUnits > 0UL;

            ResolvePrimaryAction(
                detail, launchBusy, claimBusy, hasPendingLaunch, hasPendingClaim, bossName,
                out var btnKind, out string btnText, out bool btnEnabled, out string btnSubtext);

            bool showClaimedReceipt = detail.RewardClaimed && detail.RewardClaimDurable && detail.ClaimedPetId != 0UL;
            string claimedReceiptText = showClaimedReceipt
                ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0062,bossName,detail.ClaimedPetIdText)
                : string.Empty;

            // 低优先级「人物外观」仅在正常闲置态显示，绝不在失败提示、领奖确认或待领奖时推销。
            bool showAppearance = btnKind != FestivalBeastPrimaryButtonKind.ClaimReward
                && btnKind != FestivalBeastPrimaryButtonKind.ConfirmingClaim
                && !statusIsError;

            string bannerText = statusMessage ?? string.Empty;
            bool bannerErr = statusIsError;
            if (string.IsNullOrEmpty(bannerText) && detail.PendingLaunch != null && detail.PendingLaunch.HasInFlight)
            {
                bannerText = detail.PendingLaunch.LaunchState == global::FestivalBeastLaunchState.FestivalBeastLaunchAdmitted
                    ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0063,detail.PendingLaunch.BattleIdText)
                    : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0064);
            }

            return new FestivalBeastMainPanelViewModel(
                title,
                phaseBadge,
                timeWindow,
                countdown,
                goalCopy,
                current,
                required,
                progressText,
                progressRatio,
                false,
                !detailLoading,
                bannerText,
                bannerErr,
                petLabel,
                petHint,
                DefaultCombatPrepTip,
                earnableText,
                availableText,
                canJumpMaterial,
                btnKind,
                btnText,
                btnEnabled,
                btnSubtext,
                showClaimedReceipt,
                claimedReceiptText,
                showAppearance,
                isDemoPreview);
        }

        /// <summary>推导战斗内点名预告条与目标单位标记（严格只认服务端状态，不凭控制图标自行取消）。</summary>
        public static FestivalBeastBattleHudViewModel BuildBattleHud(
            uint currentRound,
            uint roundLimit,
            FestivalBeastTelegraphSnapshot activeTelegraph,
            FestivalBeastTelegraphSnapshot lastResolvedTelegraph,
            Func<ulong, string> resolveActorName,
            string bossName = null)
        {
            uint effectiveLimit = roundLimit == 0u ? 12u : roundLimit;
            uint effectiveRound = currentRound == 0u ? 1u : currentRound;
            string roundText = UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0065,effectiveRound,effectiveLimit);
            string effectiveBoss = string.IsNullOrWhiteSpace(bossName) ? DefaultBossName : bossName;

            if (activeTelegraph != null)
            {
                string targetName = ResolveTargetName(activeTelegraph.TargetActorId, resolveActorName);
                if (activeTelegraph.IsUpcoming)
                {
                    return new FestivalBeastBattleHudViewModel(
                        true,
                        roundText,
                        UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0066,effectiveBoss,targetName),
                        BattleDefendHint,
                        true,
                        false,
                        false,
                        activeTelegraph.TargetActorId,
                        UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0067));
                }
                if (activeTelegraph.IsExecuting)
                {
                    return new FestivalBeastBattleHudViewModel(
                        true,
                        roundText,
                        UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0068,targetName),
                        BattleDefendHint,
                        true,
                        true,
                        false,
                        activeTelegraph.TargetActorId,
                        UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0069));
                }
            }

            if (lastResolvedTelegraph != null && lastResolvedTelegraph.ExecuteRound == effectiveRound)
            {
                string resolvedText = lastResolvedTelegraph.IsCancelledByControl
                    ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0070,effectiveBoss)
                    : lastResolvedTelegraph.IsCancelledTargetInvalid
                        ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0071,effectiveBoss)
                        : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0072,effectiveBoss);
                return new FestivalBeastBattleHudViewModel(
                    true,
                    roundText,
                    resolvedText,
                    string.Empty,
                    false,
                    false,
                    lastResolvedTelegraph.IsCancelled,
                    0UL,
                    string.Empty);
            }

            return new FestivalBeastBattleHudViewModel(
                false, roundText, string.Empty, string.Empty, false, false, false, 0UL, string.Empty);
        }

        /// <summary>推导结算界面的瑞兽迎春进度、新增材料额度与领奖按钮态。</summary>
        public static FestivalBeastSettlementViewModel BuildSettlement(
            FestivalBeastSettlementSnapshot settlement,
            FestivalBeastDetailSnapshot detail,
            bool claimBusy,
            bool hasPendingClaim,
            string bossName = null)
        {
            string effectiveBoss = string.IsNullOrWhiteSpace(bossName) ? DefaultBossName : bossName;
            if (settlement == null)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0073),
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0074),
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0075),
                    string.Empty,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0076),
                    false, false, string.Empty, false, false, true);
            }

            uint reqWins = settlement.RequiredWins == 0u ? 3u : settlement.RequiredWins;
            string materialGain = settlement.IsVictory
                ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0077,settlement.MaterialUnitsAdded)
                : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0078);
            string materialBalance = UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0079,settlement.MaterialAvailableUnitsAfter,settlement.MaterialEarnableRemainingAfter);
            bool showMaterialJump = settlement.MaterialAvailableUnitsAfter > 0UL;

            if (settlement.IsVoid)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0080),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0081,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0082),
                    false, false, string.Empty, detail?.CanStartChallenge == true, showMaterialJump, false);
            }

            if (!settlement.IsVictory)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0083),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0084,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0085),
                    false, false, string.Empty, detail?.CanStartChallenge == true, showMaterialJump, false);
            }

            bool claimedDurable = detail != null && detail.RewardClaimed && detail.RewardClaimDurable;
            bool claimConfirming = claimBusy || hasPendingClaim || (detail != null && detail.IsClaimConfirming);
            bool hasUnclaimedEligibility = !claimedDurable && (settlement.NewlyEligible || (detail != null && detail.HasPermanentEligibility));

            if (claimConfirming)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0086),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0087,settlement.WinsBefore,reqWins,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0088),
                    true, false, UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0089), false, showMaterialJump, false);
            }

            if (settlement.NewlyEligible && !claimedDurable)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0090,reqWins,effectiveBoss),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0087,settlement.WinsBefore,reqWins,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0091),
                    true, true, UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0092), false, showMaterialJump, false);
            }

            if (hasUnclaimedEligibility)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0093,effectiveBoss),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0094,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0095),
                    true, true, UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0092), false, showMaterialJump, false);
            }

            if (claimedDurable)
            {
                return new FestivalBeastSettlementViewModel(
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0096,effectiveBoss),
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0097,settlement.WinsAfter,reqWins),
                    materialGain,
                    materialBalance,
                    UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0098),
                    false, false, string.Empty, detail?.CanStartChallenge == true, showMaterialJump, false);
            }

            return new FestivalBeastSettlementViewModel(
                UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0099),
                UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0087,settlement.WinsBefore,reqWins,settlement.WinsAfter,reqWins),
                materialGain,
                materialBalance,
                UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0100,Math.Max(0, (int)reqWins - (int)settlement.WinsAfter),effectiveBoss),
                false, false, string.Empty, detail?.CanStartChallenge == true, showMaterialJump, false);
        }

        private static void ResolvePrimaryAction(
            FestivalBeastDetailSnapshot detail,
            bool launchBusy,
            bool claimBusy,
            bool hasPendingLaunch,
            bool hasPendingClaim,
            string bossName,
            out FestivalBeastPrimaryButtonKind kind,
            out string text,
            out bool enabled,
            out string subtext)
        {
            if (claimBusy || hasPendingClaim || detail.IsClaimConfirming
                || detail.ClaimBlockCode == global::FestivalBeastActionBlockCode.FestivalBeastBlockClaimConfirming)
            {
                kind = FestivalBeastPrimaryButtonKind.ConfirmingClaim;
                text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0089);
                enabled = false;
                subtext = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0101);
                return;
            }

            if (detail.CanClaimReward)
            {
                kind = FestivalBeastPrimaryButtonKind.ClaimReward;
                text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0092);
                enabled = true;
                subtext = detail.CurrentWins < detail.RequiredWins
                    ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0102,bossName)
                    : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0103,bossName);
                return;
            }

            if (launchBusy || hasPendingLaunch
                || (detail.PendingLaunch != null && detail.PendingLaunch.HasInFlight)
                || detail.StartBlockCode == global::FestivalBeastActionBlockCode.FestivalBeastBlockLaunchInFlight)
            {
                kind = FestivalBeastPrimaryButtonKind.Blocked;
                text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0104);
                enabled = false;
                subtext = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0105);
                return;
            }

            if (detail.StartBlockCode == global::FestivalBeastActionBlockCode.FestivalBeastBlockInBattle)
            {
                kind = FestivalBeastPrimaryButtonKind.Blocked;
                text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0106);
                enabled = false;
                subtext = string.IsNullOrEmpty(detail.StartBlockReason) ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0107) : detail.StartBlockReason;
                return;
            }

            if (detail.RewardClaimed && detail.RewardClaimDurable)
            {
                if (detail.Phase == global::FestivalBeastPhase.Open)
                {
                    if (detail.CanStartChallenge)
                    {
                        kind = FestivalBeastPrimaryButtonKind.ContinueChallenge;
                        text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0108);
                        enabled = true;
                        subtext = UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0109,bossName);
                    }
                    else
                    {
                        kind = FestivalBeastPrimaryButtonKind.Blocked;
                        text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0110);
                        enabled = false;
                        subtext = string.IsNullOrEmpty(detail.StartBlockReason) ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0111) : detail.StartBlockReason;
                    }
                    return;
                }
                // 需求第六节硬约束：已结束且已领取，不显示「继续挑战」按钮。
                kind = FestivalBeastPrimaryButtonKind.Hidden;
                text = string.Empty;
                enabled = false;
                subtext = UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0112,bossName);
                return;
            }

            if (detail.Phase == global::FestivalBeastPhase.Open && detail.CanStartChallenge)
            {
                kind = FestivalBeastPrimaryButtonKind.StartChallenge;
                text = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0113);
                enabled = true;
                subtext = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0114);
                return;
            }

            kind = FestivalBeastPrimaryButtonKind.Blocked;
            text = detail.Phase == global::FestivalBeastPhase.Open ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0110) : FormatPhaseBadge(detail.Phase, false);
            enabled = false;
            subtext = !string.IsNullOrEmpty(detail.StartBlockReason)
                ? detail.StartBlockReason
                : detail.Phase switch
                {
                    global::FestivalBeastPhase.Unscheduled => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0115),
                    global::FestivalBeastPhase.Upcoming => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0116),
                    global::FestivalBeastPhase.ClaimShowcase => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0117),
                    global::FestivalBeastPhase.History => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0118),
                    _ => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0119),
                };
        }

        private static string FormatPhaseBadge(global::FestivalBeastPhase phase, bool hasUnclaimed) => phase switch
        {
            global::FestivalBeastPhase.Unscheduled => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0022),
            global::FestivalBeastPhase.Upcoming => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0120),
            global::FestivalBeastPhase.Open => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0121),
            global::FestivalBeastPhase.ClaimShowcase => hasUnclaimed ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0122) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0123),
            global::FestivalBeastPhase.History => hasUnclaimed ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0124) : UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125),
            _ => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0054),
        };

        private static string FormatCountdown(global::FestivalBeastPhase phase, ulong remainingMs)
        {
            if (remainingMs == 0UL) return string.Empty;
            ulong totalSec = remainingMs / 1000UL;
            ulong days = totalSec / 86400UL;
            ulong hours = (totalSec % 86400UL) / 3600UL;
            ulong mins = (totalSec % 3600UL) / 60UL;
            string prefix = phase switch
            {
                global::FestivalBeastPhase.Upcoming => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0126),
                global::FestivalBeastPhase.Open => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0127),
                global::FestivalBeastPhase.ClaimShowcase => UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0128),
                _ => string.Empty,
            };
            if (string.IsNullOrEmpty(prefix)) return string.Empty;
            return days > 0UL
                ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0129,prefix,days,hours,mins)
                : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0130,prefix,hours,mins);
        }

        private static string FormatEarnableMaterialText(FestivalBeastMaterialSummarySnapshot summary)
        {
            if (summary == null) return UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0131);
            string suffix = summary.EarnableRemainingUnits == 0u
                ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0132)
                : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0133,summary.ExpectedWinUnits);
            return summary.QuotaMode switch
            {
                global::FestivalBeastMaterialQuotaMode.FestivalMaterialQuotaDailyLegacy =>
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0134,summary.EarnableRemainingUnits,summary.DailyLimit,suffix),
                global::FestivalBeastMaterialQuotaMode.FestivalMaterialQuotaStage2Weekly =>
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0135,summary.EarnableRemainingUnits,summary.WeeklyLimit,suffix),
                global::FestivalBeastMaterialQuotaMode.FestivalMaterialQuotaStage1Lifetime =>
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0136,summary.EarnableRemainingUnits,summary.LifetimeEarned,summary.LifetimeLimit,suffix),
                _ =>
                    UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0137,summary.EarnableRemainingUnits,suffix),
            };
        }

        private static string FormatAvailableMaterialText(FestivalBeastMaterialSummarySnapshot summary)
        {
            if (summary == null) return UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0138);
            return UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0139,summary.AvailableUnits);
        }

        private static string BuildActivePetLabel(string petName, bool hasPet, bool alive)
        {
            if (!hasPet) return UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0140);
            string displayName = string.IsNullOrWhiteSpace(petName) ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0141) : petName.Trim();
            return alive ? UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0142,displayName) : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0143,displayName);
        }

        private static string ResolveTargetName(ulong actorId, Func<ulong, string> resolveActorName)
        {
            string resolved = resolveActorName != null ? resolveActorName(actorId) : null;
            if (!string.IsNullOrWhiteSpace(resolved)) return resolved.Trim();
            return actorId == 0UL ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0144) : UiText.Format(UiTextIds.GAME_FESTIVALBEAST_0145,actorId.ToString(CultureInfo.InvariantCulture));
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// 仅限开发/编辑器预览的只读演示状态集合（绝不连接真实写接口、不改动玩家资产）。
        /// 完整覆盖第六节全部状态以便无服或编辑器下自检布局与文案。
        /// </summary>
        public static FestivalBeastDetailSnapshot CreateDemoSnapshot(string scenarioKey)
        {
            const ulong baseStart = 1795564800000UL;
            const ulong baseEnd = baseStart + 14UL * 86400000UL;
            const ulong showcaseEnd = baseEnd + 7UL * 86400000UL;
            var resp = new global::GetFestivalBeastDetailResponse
            {
                ServerNowMs = baseStart + 2UL * 86400000UL,
                Phase = global::FestivalBeastPhase.Open,
                ActivityInstanceId = 202601u,
                ConfigRevision = 1u,
                ActivityName = DefaultActivityName,
                BossName = DefaultBossName,
                EffectiveStartAtMs = baseStart,
                EffectiveEndAtMs = baseEnd,
                ClaimShowcaseEndAtMs = showcaseEnd,
                CurrentWins = 2u,
                RequiredWins = 3u,
                RewardIdentity = "festival_beast_chunxishou_v1",
                RewardDefinitionVersion = 1u,
                RewardPetTableId = 101u,
                RewardPetModelId = 1012u,
                RewardPetName = DefaultBossName,
                CanStartChallenge = true,
                MatchedTierId = 3u,
                RoundLimit = 12u,
                HeavyDamagePercent = 180u,
                MaterialSummary = new global::FestivalBeastMaterialSummary
                {
                    QuotaMode = global::FestivalBeastMaterialQuotaMode.FestivalMaterialQuotaDailyLegacy,
                    ExpectedWinUnits = 10u,
                    EarnableRemainingUnits = 10u,
                    AvailableUnits = 30UL,
                    EarnedToday = 10u,
                    DailyLimit = 20u,
                },
            };

            switch (scenarioKey)
            {
                case "unscheduled":
                    resp.Phase = global::FestivalBeastPhase.Unscheduled;
                    resp.EffectiveStartAtMs = 0UL; resp.EffectiveEndAtMs = 0UL;
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockNotOpen;
                    resp.StartBlockReason = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0146);
                    break;
                case "upcoming":
                    resp.Phase = global::FestivalBeastPhase.Upcoming;
                    resp.ServerNowMs = baseStart - 3600_000UL;
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockNotOpen;
                    resp.StartBlockReason = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0147);
                    break;
                case "claimable_showcase":
                    resp.Phase = global::FestivalBeastPhase.ClaimShowcase;
                    resp.ServerNowMs = baseEnd + 86400000UL;
                    resp.CurrentWins = 3u;
                    resp.HasPermanentEligibility = true;
                    resp.CanStartChallenge = false;
                    resp.CanClaimReward = true;
                    break;
                case "history_claimable":
                    resp.Phase = global::FestivalBeastPhase.History;
                    resp.ServerNowMs = showcaseEnd + 86400000UL;
                    resp.CurrentWins = 0u;
                    resp.HasPermanentEligibility = true;
                    resp.CanStartChallenge = false;
                    resp.CanClaimReward = true;
                    break;
                case "new_period_zero_old_eligible":
                    resp.Phase = global::FestivalBeastPhase.Open;
                    resp.ActivityInstanceId = 202701u;
                    resp.CurrentWins = 0u;
                    resp.HasPermanentEligibility = true;
                    resp.CanStartChallenge = true;
                    resp.CanClaimReward = true;
                    break;
                case "no_pet":
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockPetRequired;
                    resp.StartBlockReason = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0148);
                    break;
                case "dead_pet":
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockPetDead;
                    resp.StartBlockReason = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0149);
                    break;
                case "in_battle":
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockInBattle;
                    resp.StartBlockReason = UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0150);
                    break;
                case "launch_unknown":
                    resp.CanStartChallenge = false;
                    resp.StartBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockLaunchInFlight;
                    resp.PendingLaunch = new global::FestivalBeastPendingLaunchInfo
                    {
                        ClientRequestId = "demo-launch-uuid-0001",
                        LaunchState = global::FestivalBeastLaunchState.FestivalBeastLaunchUnknown,
                    };
                    break;
                case "claim_confirming":
                    resp.CurrentWins = 3u;
                    resp.HasPermanentEligibility = true;
                    resp.RewardClaimed = true;
                    resp.RewardClaimDurable = false;
                    resp.ClaimRequestId = "demo-claim-uuid-0001";
                    resp.ClaimBlockCode = global::FestivalBeastActionBlockCode.FestivalBeastBlockClaimConfirming;
                    break;
                case "claimed_open":
                    resp.CurrentWins = 3u;
                    resp.HasPermanentEligibility = true;
                    resp.RewardClaimed = true;
                    resp.RewardClaimDurable = true;
                    resp.ClaimedPetId = 96000001UL;
                    resp.CanStartChallenge = true;
                    break;
                case "claimed_ended":
                    resp.Phase = global::FestivalBeastPhase.History;
                    resp.CurrentWins = 3u;
                    resp.HasPermanentEligibility = true;
                    resp.RewardClaimed = true;
                    resp.RewardClaimDurable = true;
                    resp.ClaimedPetId = 96000001UL;
                    resp.CanStartChallenge = false;
                    break;
                case "daily_cap_full_carryover_balance":
                    resp.MaterialSummary.EarnedToday = 20u;
                    resp.MaterialSummary.EarnableRemainingUnits = 0u;
                    resp.MaterialSummary.AvailableUnits = 50UL;
                    break;
            }
            return new FestivalBeastDetailSnapshot(resp, 0L);
        }
#endif
    }
}
