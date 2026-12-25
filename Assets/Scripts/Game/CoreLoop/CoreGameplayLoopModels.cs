using System;
using System.Collections.Generic;
using Match;
using MmorpgClient.Game.Ranked;
using MmorpgClient.Game.Season;
using MmorpgClient.Game.Team;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.CoreLoop
{
    /// <summary>首领试炼入口卡片视图（纯 C# 只读，零 UnityEngine 依赖）。</summary>
    public sealed class BossTrialCardView
    {
        public uint BossTrialKind { get; }
        public uint NormalDungeonId { get; }
        public uint HardDungeonId { get; }
        public string BossName { get; }
        public string GuardTag { get; }
        public string CoreMechanicSummary { get; }
        public string CounterHint { get; }
        public uint NormalRewardUnits { get; }
        public uint HardRewardUnits { get; }
        public bool HardUnlocked { get; }
        public string HardLockHint { get; }
        public bool IsHardOnly => NormalDungeonId == 0u && HardDungeonId != 0u;

        public BossTrialCardView(
            uint bossTrialKind,
            uint normalDungeonId,
            uint hardDungeonId,
            string bossName,
            string guardTag,
            string coreMechanicSummary,
            string counterHint,
            uint normalRewardUnits,
            uint hardRewardUnits,
            bool hardUnlocked,
            string hardLockHint)
        {
            BossTrialKind = bossTrialKind;
            NormalDungeonId = normalDungeonId;
            HardDungeonId = hardDungeonId;
            BossName = bossName ?? "";
            GuardTag = guardTag ?? "";
            CoreMechanicSummary = coreMechanicSummary ?? "";
            CounterHint = counterHint ?? "";
            NormalRewardUnits = normalRewardUnits;
            HardRewardUnits = hardRewardUnits;
            HardUnlocked = hardUnlocked;
            HardLockHint = hardLockHint ?? "";
        }
    }

    public enum PvpScaleSlotStatus
    {
        Open = 0,
        PrimaryUpcoming = 1,
        SpecialModeClosed = 2,
        SpecialModeOpen = 3,
    }

    /// <summary>正式人宠会武 1V1–5V5 规模档位视图（以服务端 AllowedTeamSizes / PrimaryTeamSizes / SpecialTeamSizes 为真源）。</summary>
    public sealed class PvpScaleSlotView
    {
        public uint TeamSize { get; }
        public string Label { get; }
        public PvpScaleSlotStatus Status { get; }
        public bool ServerOpen { get; }
        public bool IsSpecialMode { get; }
        public bool CanEnterWithCurrentParty { get; }
        public string BadgeText { get; }
        public string BlockedReason { get; }

        public PvpScaleSlotView(
            uint teamSize,
            string label,
            PvpScaleSlotStatus status,
            bool serverOpen,
            bool isSpecialMode,
            bool canEnterWithCurrentParty,
            string badgeText,
            string blockedReason)
        {
            TeamSize = teamSize;
            Label = label ?? "";
            Status = status;
            ServerOpen = serverOpen;
            IsSpecialMode = isSpecialMode;
            CanEnterWithCurrentParty = canEnterWithCurrentParty;
            BadgeText = badgeText ?? "";
            BlockedReason = blockedReason ?? "";
        }
    }

    /// <summary>首季轮换娱乐场卡片视图（全部免费 3×3 人宠，不计正式评分）。</summary>
    public sealed class RotationCardView
    {
        public string ModeKey { get; }
        public string Title { get; }
        public string WindowLabel { get; }
        public string RulesSummary { get; }
        public string RewardSummary { get; }
        public uint DungeonConfigId { get; }
        public bool IsPvp { get; }
        public uint FixedTeamSize { get; }
        public bool UsesFreePreset { get; }
        public bool ActiveNow { get; }

        public RotationCardView(
            string modeKey,
            string title,
            string windowLabel,
            string rulesSummary,
            string rewardSummary,
            uint dungeonConfigId,
            bool isPvp,
            uint fixedTeamSize,
            bool usesFreePreset,
            bool activeNow)
        {
            ModeKey = modeKey ?? "";
            Title = title ?? "";
            WindowLabel = windowLabel ?? "";
            RulesSummary = rulesSummary ?? "";
            RewardSummary = rewardSummary ?? "";
            DungeonConfigId = dungeonConfigId;
            IsPvp = isPvp;
            FixedTeamSize = fixedTeamSize;
            UsesFreePreset = usesFreePreset;
            ActiveNow = activeNow;
        }
    }

    /// <summary>战斗内单条公开预告视图（对应 BattleTelegraphEntry，兼容单目标与 3–5 人裂地双劈多目标）。</summary>
    public sealed class BattleTelegraphView
    {
        public ulong SourceActorId { get; }
        public ulong TargetActorId { get; }
        public IReadOnlyList<ulong> TargetActorIds { get; }
        public uint ExecuteRound { get; }
        public uint IntentKind { get; }
        public uint Status { get; }
        public string IntentTitle { get; }
        public string StatusTag { get; }
        public string DetailText { get; }
        public bool ExecutesThisRound => Status == 2u;
        public bool IsDualTarget => TargetActorIds != null && TargetActorIds.Count >= 2;

        public BattleTelegraphView(
            ulong sourceActorId,
            ulong targetActorId,
            uint executeRound,
            uint intentKind,
            uint status,
            string intentTitle,
            string statusTag,
            string detailText,
            IReadOnlyList<ulong> targetActorIds = null)
        {
            SourceActorId = sourceActorId;
            TargetActorId = targetActorId;
            if (targetActorIds != null && targetActorIds.Count > 0)
                TargetActorIds = targetActorIds;
            else if (targetActorId != 0ul)
                TargetActorIds = new[] { targetActorId };
            else
                TargetActorIds = Array.Empty<ulong>();
            ExecuteRound = executeRound;
            IntentKind = intentKind;
            Status = status;
            IntentTitle = intentTitle ?? "";
            StatusTag = statusTag ?? "";
            DetailText = detailText ?? "";
        }
    }

    /// <summary>BATTLE_EVENT_BOSS_MECHANIC(22) 的纯 C# 播报视图（供战斗演出横幅/飘字层直接消费）。</summary>
    public sealed class BossMechanicBannerView
    {
        public uint MechanicKind { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public ulong Value { get; }
        public bool IsPositiveForPlayer { get; }

        public BossMechanicBannerView(uint mechanicKind, string title, string subtitle, ulong value, bool isPositiveForPlayer)
        {
            MechanicKind = mechanicKind;
            Title = title ?? "";
            Subtitle = subtitle ?? "";
            Value = value;
            IsPositiveForPlayer = isPositiveForPlayer;
        }
    }

    /// <summary>首领试炼 V2 结算页战法高光徽章视图（严格派生自 BattleTrialJournalFacts）。</summary>
    public sealed class BossTrialHighlightBadge
    {
        public string Key { get; }
        public string Title { get; }
        public string Detail { get; }

        public BossTrialHighlightBadge(string key, string title, string detail)
        {
            Key = key ?? "";
            Title = title ?? "";
            Detail = detail ?? "";
        }
    }

    /// <summary>权威战后战术复盘视图：帮助玩家 3 秒看懂胜负原因与下一局能改变的一手（零本地推算）。</summary>
    public sealed class BattleTacticalReviewView
    {
        public bool IsVictory { get; }
        public string ModeTag { get; }
        public string ReasonHeadline { get; }
        public string NextMoveTip { get; }
        public bool HasContent => !string.IsNullOrEmpty(ReasonHeadline) || !string.IsNullOrEmpty(NextMoveTip);

        public BattleTacticalReviewView(bool isVictory, string modeTag, string reasonHeadline, string nextMoveTip)
        {
            IsVictory = isVictory;
            ModeTag = modeTag ?? "";
            ReasonHeadline = reasonHeadline ?? "";
            NextMoveTip = nextMoveTip ?? "";
        }
    }

    /// <summary>首领试炼「周常五行词缀」只读展示视图（纯 C# 零 UnityEngine 依赖；战前按服务端周历预览，战中严格读取 BattleStateS2C.BossWeeklyAffixId）。</summary>
    public sealed class BossTrialWeeklyAffixView
    {
        public uint AffixId { get; }
        public string ElementKey { get; }
        public string ElementTag { get; }
        public string Title { get; }
        public string BoonText { get; }
        public string ChallengeText { get; }
        public string RecommendedLoadoutHint { get; }
        public string ShortChipText { get; }
        public string ResetCountdownText { get; }

        public BossTrialWeeklyAffixView(
            uint affixId,
            string elementKey,
            string elementTag,
            string title,
            string boonText,
            string challengeText,
            string recommendedLoadoutHint,
            string shortChipText,
            string resetCountdownText = "")
        {
            AffixId = affixId;
            ElementKey = elementKey ?? "";
            ElementTag = elementTag ?? "";
            Title = title ?? "";
            BoonText = boonText ?? "";
            ChallengeText = challengeText ?? "";
            RecommendedLoadoutHint = recommendedLoadoutHint ?? "";
            ShortChipText = shortChipText ?? "";
            ResetCountdownText = resetCountdownText ?? "";
        }
    }

    /// <summary>首领试炼周常五行词缀纯目录与 UTC+8 周一 05:00 确定性映射（与 C++/Java 双服逐毫秒一致）。</summary>
    public static class BossTrialWeeklyAffixCatalog
    {
        public const ulong DayMs = 86_400_000UL;
        public const ulong WeekMs = 7UL * DayMs;
        public const ulong FirstMonday05Utc8Ms = 3UL * DayMs + 21UL * 3_600_000UL;
        public const uint MaxAffixId = 5u;

        public static uint AffixIdForTimestamp(ulong nowMs)
        {
            if (nowMs < FirstMonday05Utc8Ms) return 0u;
            ulong weekIndex = (nowMs - FirstMonday05Utc8Ms) / WeekMs;
            return (uint)((weekIndex % MaxAffixId) + 1UL);
        }

        public static ulong NextWeekResetAtMs(ulong nowMs)
        {
            if (nowMs < FirstMonday05Utc8Ms) return FirstMonday05Utc8Ms;
            ulong weekIndex = (nowMs - FirstMonday05Utc8Ms) / WeekMs;
            return FirstMonday05Utc8Ms + (weekIndex + 1UL) * WeekMs;
        }

        public static string FormatResetCountdown(ulong nowMs, ulong nextResetMs)
        {
            if (nextResetMs <= nowMs) return UiText.Get(UiTextIds.GAME_CORELOOP_0007);
            ulong remainSec = (nextResetMs - nowMs) / 1000UL;
            ulong days = remainSec / 86400UL;
            ulong hours = (remainSec % 86400UL) / 3600UL;
            if (days > 0UL) return UiText.Format(UiTextIds.GAME_CORELOOP_0008,days,hours);
            ulong mins = (remainSec % 3600UL) / 60UL;
            return hours > 0UL ? UiText.Format(UiTextIds.GAME_CORELOOP_0009,hours,mins) : UiText.Format(UiTextIds.GAME_CORELOOP_0010,Math.Max(1UL, mins));
        }

        public static BossTrialWeeklyAffixView Describe(uint affixId, ulong nowMs = 0ul, ulong explicitNextResetMs = 0ul)
        {
            if (affixId < 1u || affixId > MaxAffixId) return null;
            string countdown = "";
            if (nowMs >= FirstMonday05Utc8Ms)
            {
                ulong nextReset = explicitNextResetMs > nowMs ? explicitNextResetMs : NextWeekResetAtMs(nowMs);
                countdown = FormatResetCountdown(nowMs, nextReset);
            }
            return affixId switch
            {
                1u => new BossTrialWeeklyAffixView(
                    1u, "metal", UiText.Get(UiTextIds.GAME_CORELOOP_0011), UiText.Get(UiTextIds.GAME_CORELOOP_0012),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0013),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0014),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0015),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0016),
                    countdown),
                2u => new BossTrialWeeklyAffixView(
                    2u, "wood", UiText.Get(UiTextIds.GAME_CORELOOP_0017), UiText.Get(UiTextIds.GAME_CORELOOP_0018),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0019),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0020),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0021),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0022),
                    countdown),
                3u => new BossTrialWeeklyAffixView(
                    3u, "water", UiText.Get(UiTextIds.GAME_CORELOOP_0023), UiText.Get(UiTextIds.GAME_CORELOOP_0024),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0025),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0026),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0027),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0028),
                    countdown),
                4u => new BossTrialWeeklyAffixView(
                    4u, "fire", UiText.Get(UiTextIds.GAME_CORELOOP_0029), UiText.Get(UiTextIds.GAME_CORELOOP_0030),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0031),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0032),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0033),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0034),
                    countdown),
                5u => new BossTrialWeeklyAffixView(
                    5u, "earth", UiText.Get(UiTextIds.GAME_CORELOOP_0035), UiText.Get(UiTextIds.GAME_CORELOOP_0036),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0037),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0038),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0039),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0040),
                    countdown),
                _ => null,
            };
        }

        public static BossTrialWeeklyAffixView ForTimestamp(ulong nowMs, ulong explicitWeekStartMs = 0ul, ulong explicitNextResetMs = 0ul)
        {
            ulong anchorMs = explicitWeekStartMs >= FirstMonday05Utc8Ms ? explicitWeekStartMs : nowMs;
            uint id = AffixIdForTimestamp(anchorMs);
            return Describe(id, nowMs, explicitNextResetMs);
        }
    }

    /// <summary>战斗内核心玩法 HUD 派生视图（预告 + 首领试炼 V2 破绽/蓄势/护势/二阶段/周常词缀 + 物法易势换势条 + 护卫救援保全目标）。</summary>
    public sealed class BattleCoreHudView
    {
        public uint RoundIndex { get; }
        public IReadOnlyList<BattleTelegraphView> Telegraphs { get; }
        public uint ActivePolarity { get; }
        public uint NextPolaritySwitchRound { get; }
        public string PolarityBannerText { get; }
        public ulong ProtectedGuardActorId { get; }
        public string ProtectedGuardBannerText { get; }
        public uint BossPhase { get; }
        public uint BossMomentumStacks { get; }
        public uint BossStanceType { get; }
        public uint BossStanceRemainRounds { get; }
        public uint BossExposedPct { get; }
        public uint BossExposedUntilRound { get; }
        public uint BossTrialKind { get; }
        public uint BattleDifficulty { get; }
        public string BossPhaseBannerText { get; }
        public string BossStatusSummaryText { get; }
        public uint BossWeeklyAffixId { get; }
        public BossTrialWeeklyAffixView BossWeeklyAffix { get; }

        public bool HasTelegraphs => Telegraphs != null && Telegraphs.Count > 0;
        public bool HasPolarity => ActivePolarity != 0;
        public bool HasProtectedGuard => ProtectedGuardActorId != 0;
        public bool IsBossTrial => CoreGameplayLoopModels.IsBossTrialKind(BossTrialKind);
        public bool IsBossPhaseTwo => BossPhase >= 2u;
        public bool IsBossExposed => BossExposedPct > 0u;
        public bool HasBossStance => BossStanceType != 0u && BossStanceRemainRounds > 0u;
        public bool HasBossWeeklyAffix => BossWeeklyAffix != null && BossWeeklyAffixId != 0u;

        public BattleCoreHudView(
            uint roundIndex,
            IReadOnlyList<BattleTelegraphView> telegraphs,
            uint activePolarity,
            uint nextPolaritySwitchRound,
            string polarityBannerText,
            ulong protectedGuardActorId,
            string protectedGuardBannerText,
            uint bossPhase = 0u,
            uint bossMomentumStacks = 0u,
            uint bossStanceType = 0u,
            uint bossStanceRemainRounds = 0u,
            uint bossExposedPct = 0u,
            uint bossExposedUntilRound = 0u,
            uint bossTrialKind = 0u,
            uint battleDifficulty = 0u,
            string bossPhaseBannerText = "",
            string bossStatusSummaryText = "",
            uint bossWeeklyAffixId = 0u)
        {
            RoundIndex = roundIndex;
            Telegraphs = telegraphs;
            ActivePolarity = activePolarity;
            NextPolaritySwitchRound = nextPolaritySwitchRound;
            PolarityBannerText = polarityBannerText ?? "";
            ProtectedGuardActorId = protectedGuardActorId;
            ProtectedGuardBannerText = protectedGuardBannerText ?? "";
            BossPhase = bossPhase;
            BossMomentumStacks = bossMomentumStacks;
            BossStanceType = bossStanceType;
            BossStanceRemainRounds = bossStanceRemainRounds;
            BossExposedPct = bossExposedPct;
            BossExposedUntilRound = bossExposedUntilRound;
            BossTrialKind = bossTrialKind;
            BattleDifficulty = battleDifficulty;
            BossPhaseBannerText = bossPhaseBannerText ?? "";
            BossStatusSummaryText = bossStatusSummaryText ?? "";
            BossWeeklyAffixId = bossWeeklyAffixId;
            BossWeeklyAffix = BossTrialWeeklyAffixCatalog.Describe(bossWeeklyAffixId);
        }
    }

    /// <summary>单局结算材料收益视图（区分基础/加量、可交易/绑定、PVP 反挂机不发奖与阶段一/二账本）。</summary>
    public sealed class CoreSettlementRewardView
    {
        public uint TotalUnitsAdded { get; }
        public uint BaseUnitsAdded { get; }
        public uint BonusUnitsAdded { get; }
        public uint TradableUnitsAdded { get; }
        public uint BoundUnitsAdded { get; }
        public bool PvpLossIneligible { get; }
        public bool WeeklyPhaseActive { get; }
        public uint LifetimeEarned { get; }
        public uint LifetimeLimit { get; }
        public uint TradableEarnedTotal { get; }
        public uint TradableLifetimeLimit { get; }
        public uint EarnedThisWeek { get; }
        public uint WeeklyLimit { get; }
        public ulong ClaimableUnits { get; }
        public string Headline { get; }
        public string DetailNote { get; }

        public CoreSettlementRewardView(
            uint totalUnitsAdded,
            uint baseUnitsAdded,
            uint bonusUnitsAdded,
            uint tradableUnitsAdded,
            uint boundUnitsAdded,
            bool pvpLossIneligible,
            bool weeklyPhaseActive,
            uint lifetimeEarned,
            uint lifetimeLimit,
            uint tradableEarnedTotal,
            uint tradableLifetimeLimit,
            uint earnedThisWeek,
            uint weeklyLimit,
            ulong claimableUnits,
            string headline,
            string detailNote)
        {
            TotalUnitsAdded = totalUnitsAdded;
            BaseUnitsAdded = baseUnitsAdded;
            BonusUnitsAdded = bonusUnitsAdded;
            TradableUnitsAdded = tradableUnitsAdded;
            BoundUnitsAdded = boundUnitsAdded;
            PvpLossIneligible = pvpLossIneligible;
            WeeklyPhaseActive = weeklyPhaseActive;
            LifetimeEarned = lifetimeEarned;
            LifetimeLimit = lifetimeLimit;
            TradableEarnedTotal = tradableEarnedTotal;
            TradableLifetimeLimit = tradableLifetimeLimit;
            EarnedThisWeek = earnedThisWeek;
            WeeklyLimit = weeklyLimit;
            ClaimableUnits = claimableUnits;
            Headline = headline ?? "";
            DetailNote = detailNote ?? "";
        }
    }

    /// <summary>低打扰、零卖数值的小额消费/交易预留位视图（严禁每日打卡红点与弹窗）。</summary>
    public sealed class SmallSpendSlotView
    {
        public string SlotKey { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string StatusBadge { get; }
        public bool PaymentEnabled { get; }
        public bool ZeroStatGuarantee { get; }

        public SmallSpendSlotView(
            string slotKey,
            string title,
            string subtitle,
            string statusBadge,
            bool paymentEnabled,
            bool zeroStatGuarantee)
        {
            SlotKey = slotKey ?? "";
            Title = title ?? "";
            Subtitle = subtitle ?? "";
            StatusBadge = statusBadge ?? "";
            PaymentEnabled = paymentEnabled;
            ZeroStatGuarantee = zeroStatGuarantee;
        }
    }

    /// <summary>主城总览视图：只展示 3 个核心数字 + 4 个低打扰非数值预留位，无每日待清列表。</summary>
    public sealed class MainCityHubView
    {
        public string MaterialProgressLabel { get; }
        public string MaterialProgressValue { get; }
        public ulong ClaimableMaterialUnits { get; }
        public string FormalPvpLabel { get; }
        public string FormalPvpValue { get; }
        public string SeasonAndJournalLabel { get; }
        public string SeasonAndJournalValue { get; }
        public IReadOnlyList<SmallSpendSlotView> SmallSpendSlots { get; }

        public MainCityHubView(
            string materialProgressLabel,
            string materialProgressValue,
            ulong claimableMaterialUnits,
            string formalPvpLabel,
            string formalPvpValue,
            string seasonAndJournalLabel,
            string seasonAndJournalValue,
            IReadOnlyList<SmallSpendSlotView> smallSpendSlots)
        {
            MaterialProgressLabel = materialProgressLabel ?? "";
            MaterialProgressValue = materialProgressValue ?? "";
            ClaimableMaterialUnits = claimableMaterialUnits;
            FormalPvpLabel = formalPvpLabel ?? "";
            FormalPvpValue = formalPvpValue ?? "";
            SeasonAndJournalLabel = seasonAndJournalLabel ?? "";
            SeasonAndJournalValue = seasonAndJournalValue ?? "";
            SmallSpendSlots = smallSpendSlots;
        }
    }

    /// <summary>《五行奇谈》核心玩法 V1 纯 C# 视图推导工具（零 UnityEngine，EditMode 可直接单测）。</summary>
    public static class CoreGameplayLoopModels
    {
        public const uint Boss1RejuvenateNormalDungeonId = 101u;
        public const uint Boss1RejuvenateHardDungeonId = 102u;
        public const uint Boss1StanceNormalDungeonId = 103u;
        public const uint Boss1StanceHardDungeonId = 104u;
        public const uint Boss2ShieldNormalDungeonId = 105u;
        public const uint Boss2ShieldHardDungeonId = 106u;
        public const uint Boss3PoisonNormalDungeonId = 107u;
        public const uint Boss3PoisonHardDungeonId = 108u;
        public const uint GuardRescueDungeonId = 109u;
        public const uint Polarity5v5DungeonId = 110u;
        public const uint Boss1DualGuardHardDungeonId = 112u;
        public const uint SkillCloneGlobalDungeonId = 116u;
        public const uint SkillCloneTeamSplitDungeonId = 117u;
        public const uint SkillCloneSingleDungeonId = 118u;
        public const uint BossTrialKindDualGuard = 8u;
        public const uint BossTrialKindWildWind = 12u;
        public const uint BossTrialKindWildBell = 13u;
        public const uint BossTrialKindWildTide = 14u;
        public const uint BossTrialKindSkillCloneGlobal = 15u;
        public const uint BossTrialKindSkillCloneTeamSplit = 16u;
        public const uint BossTrialKindSkillCloneSingle = 17u;
        public const uint TelegraphKindWildWindGust = 10u;

        public static bool IsSkillCloneBossTrialKind(uint bossTrialKind) =>
            bossTrialKind >= BossTrialKindSkillCloneGlobal && bossTrialKind <= BossTrialKindSkillCloneSingle;

        public static string HardLockDefaultHint => UiText.Get(UiTextIds.GAME_CORELOOP_0041);

        public static bool IsWildBossTrialKind(uint bossTrialKind) =>
            bossTrialKind >= BossTrialKindWildWind && bossTrialKind <= BossTrialKindWildTide;

        public static bool IsBossTrialKind(uint bossTrialKind) =>
            (bossTrialKind >= 1u && bossTrialKind <= 4u)
            || bossTrialKind == BossTrialKindDualGuard
            || IsWildBossTrialKind(bossTrialKind);

        /// <summary>碧渊水宫·水镜钟鸣（kind=13）：与服务端 IsWildBellYangRound 同口径，第 1-2/5-6... 回合为阳钟（物伤+20%），3-4/7-8... 为阴鼓（法伤+20%）。</summary>
        public static bool IsWildBellYangRound(uint roundIndex)
        {
            uint r = roundIndex > 0u ? roundIndex : 1u;
            return (((r - 1u) / 2u) % 2u) == 0u;
        }

        /// <summary>月汐湾·涨退潮（kind=14）：与服务端 IsWildTideEbbRound 同口径，第 3-4/7-8... 回合为退潮窗口（首领承伤+20%）。</summary>
        public static bool IsWildTideEbbRound(uint roundIndex)
        {
            uint r = roundIndex > 0u ? roundIndex : 1u;
            return (((r - 1u) / 2u) % 2u) == 1u;
        }

        public static bool IsHardBossTrialDungeon(uint dungeonConfigId) =>
            dungeonConfigId == Boss1RejuvenateHardDungeonId
            || dungeonConfigId == Boss1StanceHardDungeonId
            || dungeonConfigId == Boss2ShieldHardDungeonId
            || dungeonConfigId == Boss3PoisonHardDungeonId
            || dungeonConfigId == Boss1DualGuardHardDungeonId;

        /// <summary>生成 3 只不同机制首领（4 组普通/困难变体，Dungeon 101–108）卡片列表。</summary>
        public static IReadOnlyList<BossTrialCardView> BuildBossTrialCards(global::TrialJournalSnapshot journal)
        {
            bool hardUnlocked = journal != null && journal.HardBossTrialUnlocked;
            string lockHint = hardUnlocked ? "" : HardLockDefaultHint;
            return new[]
            {
                new BossTrialCardView(
                    1u, Boss1RejuvenateNormalDungeonId, Boss1RejuvenateHardDungeonId,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0042), UiText.Get(UiTextIds.GAME_CORELOOP_0043),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0044),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0045),
                    10u, 15u, hardUnlocked, lockHint),
                new BossTrialCardView(
                    2u, Boss1StanceNormalDungeonId, Boss1StanceHardDungeonId,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0046), UiText.Get(UiTextIds.GAME_CORELOOP_0047),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0048),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0049),
                    10u, 15u, hardUnlocked, lockHint),
                new BossTrialCardView(
                    3u, Boss2ShieldNormalDungeonId, Boss2ShieldHardDungeonId,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0050), UiText.Get(UiTextIds.GAME_CORELOOP_0051),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0052),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0053),
                    10u, 15u, hardUnlocked, lockHint),
                new BossTrialCardView(
                    4u, Boss3PoisonNormalDungeonId, Boss3PoisonHardDungeonId,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0054), UiText.Get(UiTextIds.GAME_CORELOOP_0055),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0056),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0057),
                    10u, 15u, hardUnlocked, lockHint),
            };
        }

        /// <summary>生成困难专属「重甲首领 · 双卫同阵」（Dungeon 112，boss_trial_kind = 8）第 5 张高难卡片。</summary>
        public static BossTrialCardView BuildDualGuardBossTrialCard(global::TrialJournalSnapshot journal)
        {
            bool hardUnlocked = journal != null && journal.HardBossTrialUnlocked;
            string lockHint = hardUnlocked ? "" : HardLockDefaultHint;
            return new BossTrialCardView(
                BossTrialKindDualGuard, 0u, Boss1DualGuardHardDungeonId,
                UiText.Get(UiTextIds.GAME_CORELOOP_0058), UiText.Get(UiTextIds.GAME_CORELOOP_0059),
                UiText.Get(UiTextIds.GAME_CORELOOP_0060),
                UiText.Get(UiTextIds.GAME_CORELOOP_0061),
                0u, 15u, hardUnlocked, lockHint);
        }

        /// <summary>生成首领试炼 V2 完整 5 卡片列表（4 组常规普通/困难 + 第 5 张仅困难双卫同阵，供 V2 UI 使用）。</summary>
        public static IReadOnlyList<BossTrialCardView> BuildBossTrialCardsV2(global::TrialJournalSnapshot journal)
        {
            var baseCards = BuildBossTrialCards(journal);
            var list = new List<BossTrialCardView>(baseCards.Count + 1);
            for (int i = 0; i < baseCards.Count; i++) list.Add(baseCards[i]);
            list.Add(BuildDualGuardBossTrialCard(journal));
            return list;
        }

        /// <summary>生成正式人宠会武 1V1–5V5 五档规模卡片（严格读取服务端开放开关与主力/特殊玩法分类）。</summary>
        public static IReadOnlyList<PvpScaleSlotView> BuildFormalPvpScales(
            RankedProfileSnapshot profile,
            uint currentPartySize = 1u)
        {
            uint partySize = currentPartySize == 0 ? 1u : currentPartySize;
            var result = new List<PvpScaleSlotView>(5);
            for (uint size = 1u; size <= 5u; size++)
            {
                bool open = profile != null ? profile.IsTeamSizeOpen(size) : (size == 1u || size == 3u);
                bool special = profile != null ? profile.IsSpecialTeamSize(size) : (size == 2u || size == 4u);
                PvpScaleSlotStatus status;
                string badge;
                if (special)
                {
                    status = open ? PvpScaleSlotStatus.SpecialModeOpen : PvpScaleSlotStatus.SpecialModeClosed;
                    badge = open ? UiText.Get(UiTextIds.GAME_CORELOOP_0062) : UiText.Get(UiTextIds.GAME_CORELOOP_0063);
                }
                else
                {
                    status = open ? PvpScaleSlotStatus.Open : PvpScaleSlotStatus.PrimaryUpcoming;
                    badge = open ? UiText.Get(UiTextIds.GAME_CORELOOP_0064) : UiText.Get(UiTextIds.GAME_CORELOOP_0065);
                }

                string blocked = "";
                if (!open)
                    blocked = special ? UiText.Format(UiTextIds.GAME_CORELOOP_0066,size,size) : UiText.Format(UiTextIds.GAME_CORELOOP_0067,size,size);
                else if (size < partySize)
                    blocked = UiText.Format(UiTextIds.GAME_CORELOOP_0068,partySize);
                else if (TeamClient.PvpPartySizeForbidden(size, partySize))
                    blocked = UiText.Get(UiTextIds.GAME_BATTLE_0068);

                result.Add(new PvpScaleSlotView(
                    size,
                    $"{size}V{size}",
                    status,
                    open,
                    special,
                    blocked.Length == 0,
                    badge,
                    blocked));
            }
            return result;
        }

        /// <summary>
        /// 按服务端权威赛季起点与当前服务器时刻推导轮换周序号（1..8）；
        /// 当首测未锁定开季时间戳（StartsAtMs == 0）或赛季不可用时返回 false，调用方不得伪造当前周次。
        /// </summary>
        public static bool TryResolveAuthoritativeSeasonWeek(global::SeasonStateSnapshot seasonState, out uint week)
        {
            week = 0u;
            if (seasonState == null || !seasonState.Available || seasonState.StartsAtMs == 0ul
                || seasonState.ServerNowMs < seasonState.StartsAtMs)
                return false;
            const ulong weekMs = 7ul * 24ul * 3600ul * 1000ul;
            ulong index = (seasonState.ServerNowMs - seasonState.StartsAtMs) / weekMs;
            week = index >= 7ul ? 8u : (uint)(index + 1ul);
            return true;
        }

        /// <summary>生成首季八周轮换娱乐场两张卡片：护卫救援（PVE 免费人宠）与物法易势（仅 5V5 公平团战免费人宠）。</summary>
        public static IReadOnlyList<RotationCardView> BuildRotationCards(uint activeSeasonWeek = 1u)
        {
            bool rescueActive = activeSeasonWeek <= 4u;
            bool polarityActive = activeSeasonWeek >= 5u && activeSeasonWeek <= 8u;
            return new[]
            {
                new RotationCardView(
                    "guard_rescue",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0069),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0070),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0071),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0072),
                    GuardRescueDungeonId,
                    isPvp: false,
                    fixedTeamSize: 0u,
                    usesFreePreset: true,
                    activeNow: rescueActive),
                new RotationCardView(
                    "polarity_5v5",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0073),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0074),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0075),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0076),
                    Polarity5v5DungeonId,
                    isPvp: true,
                    fixedTeamSize: 5u,
                    usesFreePreset: true,
                    activeNow: polarityActive),
            };
        }

        /// <summary>从 BattleStateS2C 派生战斗内公开预告、首领试炼 V2 破绽/蓄势/护势/二阶段、物法易势横幅与护卫救援保全提示。</summary>
        public static BattleCoreHudView BuildBattleCoreHud(global::BattleStateS2C state)
        {
            if (state == null)
                return new BattleCoreHudView(0u, Array.Empty<BattleTelegraphView>(), 0u, 0u, "", 0ul, "");

            var telegraphs = new List<BattleTelegraphView>(state.Telegraphs.Count);
            for (int i = 0; i < state.Telegraphs.Count; i++)
            {
                var t = state.Telegraphs[i];
                if (t == null) continue;
                string title = TelegraphIntentTitle(t.IntentKind);
                string statusTag = TelegraphStatusLabel(t.Status);
                string detail = !string.IsNullOrEmpty(t.Label)
                    ? UiText.ResolveServerText(t.Label)
                    : UiText.Format(UiTextIds.GAME_CORELOOP_0077,t.ExecuteRound,title,statusTag);
                IReadOnlyList<ulong> multiTargets = null;
                if (t.TargetActorIds != null && t.TargetActorIds.Count > 0)
                {
                    var copied = new ulong[t.TargetActorIds.Count];
                    for (int k = 0; k < t.TargetActorIds.Count; k++) copied[k] = t.TargetActorIds[k];
                    multiTargets = copied;
                }
                telegraphs.Add(new BattleTelegraphView(
                    t.SourceActorId, t.TargetActorId, t.ExecuteRound, t.IntentKind, t.Status,
                    title, statusTag, detail, multiTargets));
            }

            string polarityBanner = "";
            if (state.ActivePolarity == 1u)
            {
                polarityBanner = state.NextPolaritySwitchRound > 0
                    ? UiText.Format(UiTextIds.GAME_CORELOOP_0078,state.NextPolaritySwitchRound)
                    : UiText.Get(UiTextIds.GAME_CORELOOP_0079);
            }
            else if (state.ActivePolarity == 2u)
            {
                polarityBanner = state.NextPolaritySwitchRound > 0
                    ? UiText.Format(UiTextIds.GAME_CORELOOP_0080,state.NextPolaritySwitchRound)
                    : UiText.Get(UiTextIds.GAME_CORELOOP_0081);
            }

            string guardBanner = state.ProtectedGuardActorId != 0
                ? UiText.Get(UiTextIds.GAME_CORELOOP_0082)
                : "";

            string bossPhaseBanner = "";
            string bossStatusSummary = "";
            if (IsWildBossTrialKind(state.BossTrialKind))
            {
                if (state.BossTrialKind == BossTrialKindWildWind)
                {
                    bossPhaseBanner = UiText.Get(UiTextIds.GAME_CORELOOP_0083);
                    bossStatusSummary = UiText.Get(UiTextIds.GAME_CORELOOP_0084);
                }
                else if (state.BossTrialKind == BossTrialKindWildBell)
                {
                    bool yang = IsWildBellYangRound(state.RoundIndex);
                    bossPhaseBanner = yang
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0085)
                        : UiText.Get(UiTextIds.GAME_CORELOOP_0086);
                    bossStatusSummary = yang
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0087)
                        : UiText.Get(UiTextIds.GAME_CORELOOP_0088);
                }
                else
                {
                    bool ebb = IsWildTideEbbRound(state.RoundIndex);
                    bossPhaseBanner = ebb
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0089)
                        : UiText.Get(UiTextIds.GAME_CORELOOP_0090);
                    bossStatusSummary = ebb
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0091)
                        : UiText.Get(UiTextIds.GAME_CORELOOP_0092);
                }
            }
            else if (IsBossTrialKind(state.BossTrialKind))
            {
                bossPhaseBanner = state.BossPhase >= 2u
                    ? UiText.Get(UiTextIds.GAME_CORELOOP_0093)
                    : UiText.Get(UiTextIds.GAME_CORELOOP_0094);
                var parts = new List<string>(4);
                if (state.BossExposedPct > 0u)
                {
                    parts.Add(state.BossExposedUntilRound > 0u
                        ? UiText.Format(UiTextIds.GAME_CORELOOP_0095,state.BossExposedPct,state.BossExposedUntilRound)
                        : UiText.Format(UiTextIds.GAME_CORELOOP_0096,state.BossExposedPct));
                }
                if (state.BossMomentumStacks > 0u)
                    parts.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0097,state.BossMomentumStacks,state.BossMomentumStacks * 12u));
                if (state.BossStanceType == 1u && state.BossStanceRemainRounds > 0u)
                    parts.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0098,state.BossStanceRemainRounds));
                else if (state.BossStanceType == 2u && state.BossStanceRemainRounds > 0u)
                    parts.Add(UiText.Format(UiTextIds.GAME_CORELOOP_0099,state.BossStanceRemainRounds));
                bossStatusSummary = parts.Count > 0 ? string.Join("  ·  ", parts) : "";
            }

            return new BattleCoreHudView(
                state.RoundIndex,
                telegraphs,
                state.ActivePolarity,
                state.NextPolaritySwitchRound,
                polarityBanner,
                state.ProtectedGuardActorId,
                guardBanner,
                state.BossPhase,
                state.BossMomentumStacks,
                state.BossStanceType,
                state.BossStanceRemainRounds,
                state.BossExposedPct,
                state.BossExposedUntilRound,
                state.BossTrialKind,
                state.BattleDifficulty,
                bossPhaseBanner,
                bossStatusSummary,
                state.BossWeeklyAffixId);
        }

        public static string TelegraphIntentTitle(uint intentKind) => intentKind switch
        {
            1u => UiText.Get(UiTextIds.GAME_CORELOOP_0100),
            2u => UiText.Get(UiTextIds.GAME_CORELOOP_0101),
            3u => UiText.Get(UiTextIds.GAME_CORELOOP_0102),
            4u => UiText.Get(UiTextIds.GAME_CORELOOP_0103),
            5u => UiText.Get(UiTextIds.GAME_CORELOOP_0104),
            6u => UiText.Get(UiTextIds.GAME_CORELOOP_0105),
            7u => UiText.Get(UiTextIds.GAME_CORELOOP_0106),
            8u => UiText.Get(UiTextIds.GAME_CORELOOP_0107),
            9u => UiText.Get(UiTextIds.GAME_CORELOOP_0108),
            TelegraphKindWildWindGust => UiText.Get(UiTextIds.GAME_CORELOOP_0109),
            _ => UiText.Get(UiTextIds.GAME_CORELOOP_0110),
        };

        /// <summary>预告目标头顶的短字角标(两字),比 <see cref="TelegraphIntentTitle"/> 短,放得进单位名牌。</summary>
        public static string TelegraphShortLabel(uint intentKind) => intentKind switch
        {
            1u => UiText.Get(UiTextIds.GAME_CORELOOP_0393),
            2u => UiText.Get(UiTextIds.GAME_CORELOOP_0394),
            3u => UiText.Get(UiTextIds.GAME_CORELOOP_0395),
            4u => UiText.Get(UiTextIds.GAME_CORELOOP_0396),
            5u => UiText.Get(UiTextIds.GAME_CORELOOP_0397),
            6u => UiText.Get(UiTextIds.GAME_CORELOOP_0398),
            7u => UiText.Get(UiTextIds.GAME_CORELOOP_0399),
            8u => UiText.Get(UiTextIds.GAME_CORELOOP_0400),
            9u => UiText.Get(UiTextIds.GAME_CORELOOP_0401),
            TelegraphKindWildWindGust => UiText.Get(UiTextIds.GAME_CORELOOP_0402),
            _ => UiText.Get(UiTextIds.UI_BATTLE_0221),
        };

        /// <summary>
        /// 预告目标 → 头顶短字角标。已发动(Status 3)、已取消(4、5)的预告不标;同一单位被多条预告点名时
        /// 按预告顺序以「·」连接并去重(如「重劈·回春」),一眼分清谁挨哪一招。
        /// </summary>
        public static Dictionary<ulong, string> CollectTelegraphTargetLabels(IReadOnlyList<BattleTelegraphView> telegraphs)
        {
            var labelsByTarget = new Dictionary<ulong, List<string>>();
            void Mark(ulong targetId, string label)
            {
                if (targetId == 0ul) return;
                if (!labelsByTarget.TryGetValue(targetId, out var labels)) labelsByTarget[targetId] = labels = new List<string>(2);
                if (!labels.Contains(label)) labels.Add(label);
            }
            if (telegraphs != null)
            {
                foreach (var telegraph in telegraphs)
                {
                    if (telegraph == null || telegraph.Status >= 3u) continue;
                    string label = TelegraphShortLabel(telegraph.IntentKind);
                    if (telegraph.TargetActorIds != null && telegraph.TargetActorIds.Count > 0)
                    {
                        foreach (var targetId in telegraph.TargetActorIds) Mark(targetId, label);
                    }
                    else
                    {
                        Mark(telegraph.TargetActorId, label);
                    }
                }
            }
            var result = new Dictionary<ulong, string>(labelsByTarget.Count);
            foreach (var pair in labelsByTarget) result[pair.Key] = string.Join("·", pair.Value);
            return result;
        }

        /// <summary>
        /// 收集本回合适合展示「一键化劲防御」快捷按钮的本人或本人存活出战宠 actor_id 列表：
        /// 仅当单位仍在 PendingActorIds 且被本回合发动的慢速重劈/法术重击/春禧重击点名时返回。
        /// </summary>
        public static IReadOnlyList<ulong> CollectQuickParryDefendActorIds(ulong myPlayerId, global::BattleStateS2C state)
        {
            if (myPlayerId == 0ul || state == null || state.Outcome != eBattleOutcome.BattleOutcomeOngoing)
                return Array.Empty<ulong>();
            if (state.Telegraphs == null || state.Telegraphs.Count == 0
                || state.PendingActorIds == null || state.PendingActorIds.Count == 0)
                return Array.Empty<ulong>();

            var pending = new HashSet<ulong>(state.PendingActorIds);
            var threatened = new HashSet<ulong>();
            bool allOwnedThreatened = false;
            for (int i = 0; i < state.Telegraphs.Count; i++)
            {
                var t = state.Telegraphs[i];
                if (t == null) continue;
                bool executingNow = t.Status == 2u || (t.ExecuteRound != 0u && t.ExecuteRound == state.RoundIndex);
                if (!executingNow) continue;
                if (t.IntentKind == 8u)
                {
                    allOwnedThreatened = true;
                    continue;
                }
                if (t.IntentKind != 1u && t.IntentKind != 7u && t.IntentKind != 9u && t.IntentKind != TelegraphKindWildWindGust) continue;
                if (t.TargetActorIds != null && t.TargetActorIds.Count > 0)
                {
                    for (int k = 0; k < t.TargetActorIds.Count; k++)
                    {
                        if (t.TargetActorIds[k] != 0ul) threatened.Add(t.TargetActorIds[k]);
                    }
                }
                else if (t.TargetActorId != 0ul)
                {
                    threatened.Add(t.TargetActorId);
                }
            }
            if (!allOwnedThreatened && threatened.Count == 0) return Array.Empty<ulong>();

            var result = new List<ulong>(2);
            for (int i = 0; i < state.Actors.Count; i++)
            {
                var a = state.Actors[i];
                if (a == null || a.IsDead || a.Fled) continue;
                bool isOwned = a.ActorId == myPlayerId
                    || (a.ActorType == eBattleActorType.BattleActorTypePet && a.OwnerPlayerId == myPlayerId);
                if (!isOwned) continue;
                if (pending.Contains(a.ActorId) && (allOwnedThreatened || threatened.Contains(a.ActorId)))
                    result.Add(a.ActorId);
            }
            return result;
        }

        /// <summary>当前技能在目标选择预览时是否应展示首领试炼 V2「聚火 100% / 溅射 60%」角标。</summary>
        public static bool IsSplashFocusApplicable(global::BattleStateS2C state, uint skillMaxTargets) =>
            state != null && IsBossTrialKind(state.BossTrialKind) && skillMaxTargets > 1u;

        /// <summary>将 BATTLE_EVENT_BOSS_MECHANIC(22) 转换为 UI 演出横幅与飘字文案。</summary>
        public static BossMechanicBannerView DescribeBossMechanicEvent(global::BattleEventItem ev)
        {
            if (ev == null || ev.EventType != eBattleEventType.BattleEventBossMechanic) return null;
            return ev.MechanicKind switch
            {
                1u => new BossMechanicBannerView(1u, UiText.Format(UiTextIds.GAME_CORELOOP_0111,ev.Value), UiText.Get(UiTextIds.GAME_CORELOOP_0112), ev.Value, true),
                2u => new BossMechanicBannerView(2u, UiText.Get(UiTextIds.GAME_CORELOOP_0113), UiText.Format(UiTextIds.GAME_CORELOOP_0114,ev.Value), ev.Value, true),
                3u => new BossMechanicBannerView(3u, UiText.Format(UiTextIds.GAME_CORELOOP_0115,ev.Value),
                    ev.Value >= 35ul ? UiText.Get(UiTextIds.GAME_CORELOOP_0116) : UiText.Get(UiTextIds.GAME_CORELOOP_0117), ev.Value, true),
                4u => new BossMechanicBannerView(4u, UiText.Get(UiTextIds.GAME_CORELOOP_0118), ev.Value > 1ul ? UiText.Format(UiTextIds.GAME_CORELOOP_0119,ev.Value) : UiText.Get(UiTextIds.GAME_CORELOOP_0120), ev.Value, true),
                5u => new BossMechanicBannerView(5u, UiText.Get(UiTextIds.GAME_CORELOOP_0121), UiText.Get(UiTextIds.GAME_CORELOOP_0122), ev.Value, false),
                6u => new BossMechanicBannerView(6u, UiText.Format(UiTextIds.GAME_CORELOOP_0123,ev.Value), UiText.Format(UiTextIds.GAME_CORELOOP_0124,ev.Value * 12ul), ev.Value, false),
                7u => new BossMechanicBannerView(7u, UiText.Get(UiTextIds.GAME_CORELOOP_0125), UiText.Get(UiTextIds.GAME_CORELOOP_0126), ev.Value, false),
                8u => new BossMechanicBannerView(8u, UiText.Get(UiTextIds.GAME_CORELOOP_0127), UiText.Get(UiTextIds.GAME_CORELOOP_0128), ev.Value, false),
                9u => new BossMechanicBannerView(9u, UiText.Get(UiTextIds.GAME_CORELOOP_0129), UiText.Get(UiTextIds.GAME_CORELOOP_0130), ev.Value, true),
                10u => new BossMechanicBannerView(10u, UiText.Get(UiTextIds.GAME_CORELOOP_0131),
                    ev.Value > 0ul ? UiText.Format(UiTextIds.GAME_CORELOOP_0132,ev.Value) : UiText.Get(UiTextIds.GAME_CORELOOP_0133),
                    ev.Value, true),
                _ => new BossMechanicBannerView(ev.MechanicKind, UiText.Get(UiTextIds.GAME_CORELOOP_0134), "", ev.Value, false),
            };
        }

        /// <summary>从终局权威 BattleSettlementData 派生首领试炼 V2 结算战法高光徽章列表。</summary>
        public static IReadOnlyList<BossTrialHighlightBadge> BuildBossTrialHighlightBadges(global::BattleSettlementData settlement)
        {
            if (settlement == null || settlement.TrialFacts == null) return Array.Empty<BossTrialHighlightBadge>();
            var facts = settlement.TrialFacts;
            var badges = new List<BossTrialHighlightBadge>(5);
            if (facts.CleaveParryCount > 0u)
                badges.Add(new BossTrialHighlightBadge("cleave_parry", UiText.Format(UiTextIds.GAME_CORELOOP_0135,facts.CleaveParryCount), UiText.Get(UiTextIds.GAME_CORELOOP_0136)));
            if (facts.HealInterruptBacklashCount > 0u)
                badges.Add(new BossTrialHighlightBadge("heal_backlash", UiText.Format(UiTextIds.GAME_CORELOOP_0137,facts.HealInterruptBacklashCount), UiText.Get(UiTextIds.GAME_CORELOOP_0138)));
            if (facts.StanceBreakCount > 0u)
                badges.Add(new BossTrialHighlightBadge("stance_break", UiText.Format(UiTextIds.GAME_CORELOOP_0139,facts.StanceBreakCount), UiText.Get(UiTextIds.GAME_CORELOOP_0140)));
            if (facts.AllSelfCleavesParried)
                badges.Add(new BossTrialHighlightBadge("parry_master", UiText.Get(UiTextIds.GAME_CORELOOP_0141), UiText.Get(UiTextIds.GAME_CORELOOP_0142)));
            bool won = (settlement.Outcome == eBattleOutcome.BattleOutcomeSideAWin && settlement.PlayerTeamIndex == 0u)
                || (settlement.Outcome == eBattleOutcome.BattleOutcomeSideBWin && settlement.PlayerTeamIndex == 1u);
            if (won && facts.InitialHumanCount == 1u && !settlement.Fled)
                badges.Add(new BossTrialHighlightBadge("solo_clear", UiText.Get(UiTextIds.GAME_CORELOOP_0143), UiText.Get(UiTextIds.GAME_CORELOOP_0144)));
            return badges;
        }

        /// <summary>
        /// 从终局权威 BattleEndS2C + BattleSettlementData + BattleTrialJournalFacts 派生战后复盘卡：
        /// 明确交代胜负关键原因与「下一局可立即改变的一手」；非核心循环战斗返回 null 避免干扰。
        /// </summary>
        public static BattleTacticalReviewView BuildTacticalReview(global::BattleEndS2C end)
        {
            if (end == null) return null;
            var s = end.Settlement;
            if (s == null)
            {
                return end.MaterialPvpLossIneligible
                    ? new BattleTacticalReviewView(
                        false,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0145),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0146),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0147))
                    : null;
            }

            eBattleOutcome outcome = s.Outcome != eBattleOutcome.BattleOutcomeOngoing ? s.Outcome : end.Outcome;
            if (outcome == eBattleOutcome.BattleOutcomeVoid)
            {
                return new BattleTacticalReviewView(
                    false,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0148),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0149),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0150));
            }
            if (s.Fled)
            {
                return new BattleTacticalReviewView(
                    false,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0151),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0152),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0153));
            }

            bool won = (outcome == eBattleOutcome.BattleOutcomeSideAWin && s.PlayerTeamIndex == 0u)
                || (outcome == eBattleOutcome.BattleOutcomeSideBWin && s.PlayerTeamIndex == 1u);
            bool draw = outcome == eBattleOutcome.BattleOutcomeDraw;
            var f = s.TrialFacts;
            uint bossKind = s.BossTrialKind;
            uint matchMode = s.MatchMode;

            // 1. 首领试炼（1..4、8 困难·双卫同阵、12..14 卷四三境明雷）
            if (IsBossTrialKind(bossKind))
            {
                if (IsWildBossTrialKind(bossKind))
                {
                    string wildTag = bossKind == BossTrialKindWildWind ? UiText.Get(UiTextIds.GAME_CORELOOP_0154)
                        : (bossKind == BossTrialKindWildBell ? UiText.Get(UiTextIds.GAME_CORELOOP_0155) : UiText.Get(UiTextIds.GAME_CORELOOP_0156));
                    if (won)
                    {
                        string wildReason = bossKind == BossTrialKindWildWind
                            ? (f != null && !f.BossWindHitUnprotectedDeath ? UiText.Get(UiTextIds.GAME_CORELOOP_0157) : UiText.Format(UiTextIds.GAME_CORELOOP_0158,s.TotalRounds))
                            : (bossKind == BossTrialKindWildBell
                                ? (f != null && f.DealtYangBellPhysicalDamage && f.DealtYinDrumMagicDamage ? UiText.Get(UiTextIds.GAME_CORELOOP_0159) : UiText.Format(UiTextIds.GAME_CORELOOP_0160,s.TotalRounds))
                                : (f != null && f.FinishedInEbbTide ? UiText.Get(UiTextIds.GAME_CORELOOP_0161) : UiText.Format(UiTextIds.GAME_CORELOOP_0162,s.TotalRounds)));
                        return new BattleTacticalReviewView(true, wildTag, wildReason,
                            UiText.Get(UiTextIds.GAME_CORELOOP_0163));
                    }
                    var wildDiag = TryBuildCounterplayDefeatDiagnosis(wildTag, f);
                    if (wildDiag != null) return wildDiag;
                    string wildTip = bossKind == BossTrialKindWildWind
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0164)
                        : (bossKind == BossTrialKindWildBell
                            ? UiText.Get(UiTextIds.GAME_CORELOOP_0165)
                            : UiText.Get(UiTextIds.GAME_CORELOOP_0166));
                    return new BattleTacticalReviewView(false, wildTag, UiText.Format(UiTextIds.GAME_CORELOOP_0167,s.TotalRounds), wildTip);
                }
                string tag = s.BattleDifficulty >= 2u ? UiText.Get(UiTextIds.GAME_CORELOOP_0168) : UiText.Get(UiTextIds.GAME_CORELOOP_0169);
                if (won)
                {
                    string reason;
                    if (f != null && f.AllSelfCleavesParried && f.CleaveParryCount > 0u)
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0170,f.CleaveParryCount);
                    else if (f != null && f.HealInterruptBacklashCount > 0u)
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0171,f.HealInterruptBacklashCount);
                    else if (f != null && f.StanceBreakCount > 0u)
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0172,f.StanceBreakCount);
                    else if (f != null && f.CleaveParryCount > 0u)
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0173,f.CleaveParryCount);
                    else if (f != null && !f.SelfOrPetEverDied)
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0174,s.TotalRounds);
                    else
                        reason = UiText.Format(UiTextIds.GAME_CORELOOP_0175,s.TotalRounds);

                    string next = s.BattleDifficulty <= 1u
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0176)
                        : (bossKind != 8u
                            ? UiText.Get(UiTextIds.GAME_CORELOOP_0177)
                            : UiText.Get(UiTextIds.GAME_CORELOOP_0178));
                    return new BattleTacticalReviewView(true, tag, reason, next);
                }

                var diag = TryBuildCounterplayDefeatDiagnosis(tag, f);
                if (diag != null) return diag;

                if ((bossKind == 1u || bossKind == 8u) && f != null && f.BossGuardHealTotal > 0ul && f.HealInterruptBacklashCount == 0u)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Format(UiTextIds.GAME_CORELOOP_0179,f.BossGuardHealTotal),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0180));
                }
                if ((bossKind == 2u || bossKind == 8u) && f != null && !f.GuardStanceDispelled && f.StanceBreakCount == 0u)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0181),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0182));
                }
                if (bossKind == 3u && f != null && !f.SelfTriggeredShieldBreak)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0183),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0184));
                }
                if (bossKind == 4u && f != null && !f.SelfTriggeredAntiControlOrSeasonSkill)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0185),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0186));
                }
                if (f != null && f.CleaveParryCount == 0u)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0187),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0188));
                }
                if (s.TotalRounds >= 12u)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Format(UiTextIds.GAME_CORELOOP_0189,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0190));
                }
                if (f != null && f.SelfOrPetEverDied)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0191),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0192));
                }
                return new BattleTacticalReviewView(
                    false,
                    tag,
                    UiText.Format(UiTextIds.GAME_CORELOOP_0193,s.TotalRounds),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0194));
            }

            // 2. 娱乐轮换：护卫救援（109，boss_trial_kind = 5）
            if (bossKind == 5u)
            {
                if (won)
                {
                    return new BattleTacticalReviewView(
                        true,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0195),
                        UiText.Format(UiTextIds.GAME_CORELOOP_0196,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0197));
                }
                if (f != null && !f.GuardSurvived)
                {
                    return new BattleTacticalReviewView(
                        false,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0195),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0198),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0199));
                }
                return new BattleTacticalReviewView(
                    false,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0195),
                    UiText.Format(UiTextIds.GAME_CORELOOP_0200,s.TotalRounds),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0201));
            }

            // 3. 娱乐轮换：物法易势 5V5（110，boss_trial_kind = 6 或 MatchMode.Polarity5V5）
            if (bossKind == 6u || matchMode == (uint)MatchMode.Polarity5V5)
            {
                if (end.MaterialPvpLossIneligible)
                {
                    return new BattleTacticalReviewView(
                        false,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0202),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0203),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0204));
                }
                if (s.Surrendered)
                {
                    return new BattleTacticalReviewView(
                        false,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0202),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0205),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0206));
                }
                if (won)
                {
                    return new BattleTacticalReviewView(
                        true,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0202),
                        UiText.Format(UiTextIds.GAME_CORELOOP_0207,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0208));
                }
                if (f != null && !(f.TeamDealtPhysicalDirectDamage && f.TeamDealtMagicDirectDamage))
                {
                    return new BattleTacticalReviewView(
                        false,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0202),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0209),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0210));
                }
                return new BattleTacticalReviewView(
                    false,
                    UiText.Get(UiTextIds.GAME_CORELOOP_0202),
                    draw ? UiText.Format(UiTextIds.GAME_CORELOOP_0211,s.TotalRounds) : UiText.Format(UiTextIds.GAME_CORELOOP_0212,s.TotalRounds),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0213));
            }

            // 4. 正式人宠会武 / 竞技 PVP
            bool isFormalPvp = matchMode == (uint)MatchMode.PvpTeam
                || matchMode == (uint)MatchMode._1V1
                || matchMode == (uint)MatchMode._3V3
                || matchMode == (uint)MatchMode._5V5
                || matchMode == (uint)MatchMode.PvpChallenge
                || matchMode == (uint)MatchMode.GuildWarPvp
                || matchMode == (uint)MatchMode.SeasonTournament;
            if (isFormalPvp)
            {
                string tag = matchMode == (uint)MatchMode.GuildWarPvp ? UiText.Get(UiTextIds.GAME_CORELOOP_0214)
                    : matchMode == (uint)MatchMode.SeasonTournament ? UiText.Get(UiTextIds.GAME_CORELOOP_0215)
                    : UiText.Get(UiTextIds.GAME_CORELOOP_0216);
                if (end.MaterialPvpLossIneligible)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Get(UiTextIds.GAME_CORELOOP_0217),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0218));
                }
                if (s.Surrendered)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Format(UiTextIds.GAME_CORELOOP_0219,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0220));
                }
                if (won)
                {
                    if (s.HighlightKind == BattleHighlightKind.BattleHighlightUnderdogReversal || s.UnderdogDeficitPct >= 12u)
                    {
                        uint gap = s.UnderdogDeficitPct >= 12u ? s.UnderdogDeficitPct : 12u;
                        return new BattleTacticalReviewView(
                            true,
                            tag,
                            UiText.Format(UiTextIds.GAME_UNDERDOG_STAMP_FMT, gap),
                            UiText.Get(UiTextIds.GAME_CORELOOP_0223));
                    }
                    return new BattleTacticalReviewView(
                        true,
                        tag,
                        s.TotalRounds >= 12u
                            ? UiText.Format(UiTextIds.GAME_CORELOOP_0221,s.TotalRounds)
                            : UiText.Format(UiTextIds.GAME_CORELOOP_0222,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0223));
                }
                if (draw)
                {
                    return new BattleTacticalReviewView(
                        false,
                        tag,
                        UiText.Format(UiTextIds.GAME_CORELOOP_0224,s.TotalRounds),
                        UiText.Get(UiTextIds.GAME_CORELOOP_0225));
                }
                return new BattleTacticalReviewView(
                    false,
                    tag,
                    s.TotalRounds >= 12u
                        ? UiText.Format(UiTextIds.GAME_CORELOOP_0226,s.TotalRounds)
                        : UiText.Format(UiTextIds.GAME_CORELOOP_0227,s.TotalRounds),
                    (f != null && !f.SelfTriggeredAntiControlOrSeasonSkill)
                        ? UiText.Get(UiTextIds.GAME_CORELOOP_0228)
                        : UiText.Get(UiTextIds.GAME_CORELOOP_0229));
            }

            return null;
        }

        /// <summary>
        /// 以弱胜强方案 A：按权威 BattleTrialJournalFacts 输出四类精准「破招诊断书」，彻底消除新手“卡关=逼氪刷数值”误解。
        /// 优先级：慢速重劈未防御倒地 → 回春护卫回血 ≥15% 未断疗 → 灵障未破吃强法重击 → 被封控跳过 ≥2 次行动且零解控。
        /// </summary>
        public static BattleTacticalReviewView TryBuildCounterplayDefeatDiagnosis(string modeTag, global::BattleTrialJournalFacts f)
        {
            if (f == null) return null;
            if (f.DiedToUnparriedCleave)
            {
                return new BattleTacticalReviewView(
                    false,
                    modeTag,
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_CLEAVE_HEAD),
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_CLEAVE_TIP));
            }
            if (f.BossGuardHealTotal > 0ul
                && f.HealInterruptBacklashCount == 0u
                && f.BossMaxHealth > 0ul
                && f.BossGuardHealTotal * 100ul >= f.BossMaxHealth * 15ul)
            {
                return new BattleTacticalReviewView(
                    false,
                    modeTag,
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_HEAL_HEAD),
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_HEAL_TIP));
            }
            if (f.HitByUnbrokenBarrierBlast)
            {
                return new BattleTacticalReviewView(
                    false,
                    modeTag,
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_BARRIER_HEAD),
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_BARRIER_TIP));
            }
            if (f.AllyControlledTurns >= 2u && !f.SelfTriggeredAntiControlOrSeasonSkill)
            {
                return new BattleTacticalReviewView(
                    false,
                    modeTag,
                    UiText.Format(UiTextIds.GAME_UNDERDOG_DIAG_CONTROL_HEAD, f.AllyControlledTurns),
                    UiText.Get(UiTextIds.GAME_UNDERDOG_DIAG_CONTROL_TIP));
            }
            return null;
        }

        public static string TelegraphStatusLabel(uint status) => status switch
        {
            1u => UiText.Get(UiTextIds.GAME_CORELOOP_0230),
            2u => UiText.Get(UiTextIds.GAME_CORELOOP_0231),
            3u => UiText.Get(UiTextIds.GAME_CORELOOP_0232),
            4u => UiText.Get(UiTextIds.GAME_CORELOOP_0233),
            5u => UiText.Get(UiTextIds.GAME_CORELOOP_0234),
            _ => UiText.Get(UiTextIds.GAME_CORELOOP_0235),
        };

        /// <summary>从终局推送与材料账本快照生成结算页材料拆解视图。</summary>
        public static CoreSettlementRewardView BuildSettlementRewardView(
            global::BattleEndS2C end,
            global::EquipmentMaterialRewardSnapshot ledger)
        {
            uint total = end?.MaterialCreditUnitsAdded ?? 0u;
            uint tradable = end?.MaterialTradableUnitsAdded ?? 0u;
            if (tradable > total) tradable = total;
            uint bound = total - tradable;
            uint baseUnits = total > 10u ? 10u : total;
            uint bonusUnits = total > 10u ? total - 10u : 0u;
            bool ineligible = end != null && end.MaterialPvpLossIneligible;

            bool weeklyActive = ledger != null && ledger.WeeklyPhaseActive;
            uint lifetimeEarned = ledger?.LifetimeEarned ?? 0u;
            uint lifetimeLimit = ledger != null && ledger.LifetimeLimit != 0 ? ledger.LifetimeLimit : 660u;
            uint tradableTotal = ledger?.TradableEarnedTotal ?? 0u;
            uint tradableLimit = ledger?.TradableLifetimeLimit ?? 0u;
            uint earnedWeek = ledger?.EarnedThisWeek ?? 0u;
            uint weeklyLimit = ledger != null && ledger.WeeklyLimit != 0 ? ledger.WeeklyLimit : 150u;
            ulong claimable = ledger?.AvailableUnits ?? 0ul;

            string headline;
            string detail;
            if (ineligible)
            {
                headline = UiText.Get(UiTextIds.GAME_CORELOOP_0236);
                detail = UiText.Get(UiTextIds.GAME_CORELOOP_0237);
            }
            else if (total == 0u)
            {
                headline = UiText.Get(UiTextIds.GAME_CORELOOP_0238);
                if (weeklyActive && earnedWeek >= weeklyLimit)
                    headline = UiText.Format(UiTextIds.GAME_CORELOOP_0239,earnedWeek,weeklyLimit);
                else if (!weeklyActive && lifetimeEarned >= lifetimeLimit)
                    headline = UiText.Format(UiTextIds.GAME_CORELOOP_0240,lifetimeEarned,lifetimeLimit);
                detail = UiText.Get(UiTextIds.GAME_CORELOOP_0241);
            }
            else
            {
                headline = bonusUnits > 0u
                    ? UiText.Format(UiTextIds.GAME_CORELOOP_0242,total,baseUnits,bonusUnits)
                    : UiText.Format(UiTextIds.GAME_CORELOOP_0243,total);
                detail = tradable > 0u
                    ? UiText.Format(UiTextIds.GAME_CORELOOP_0244,tradable,bound)
                    : UiText.Format(UiTextIds.GAME_CORELOOP_0245,bound);
            }

            return new CoreSettlementRewardView(
                total, baseUnits, bonusUnits, tradable, bound, ineligible,
                weeklyActive, lifetimeEarned, lifetimeLimit,
                tradableTotal, tradableLimit, earnedWeek, weeklyLimit, claimable,
                headline, detail);
        }

        /// <summary>生成主城核心 3 数字与 4 个低打扰非数值商业化预留位（严禁每日打卡清单与卖数值）。</summary>
        public static MainCityHubView BuildMainCityHub(
            global::EquipmentMaterialRewardSnapshot materialLedger,
            RankedProfileSnapshot rankedProfile,
            global::SeasonStateSnapshot seasonState,
            global::TrialJournalSnapshot trialJournal,
            bool paymentEnabled = false,
            bool hasAfkPass = false,
            uint unlockedLoadoutSlots = 2u)
        {
            string matLabel;
            string matValue;
            ulong claimable = materialLedger?.AvailableUnits ?? 0ul;
            if (materialLedger != null && materialLedger.WeeklyPhaseActive)
            {
                uint weekLimit = materialLedger.WeeklyLimit != 0 ? materialLedger.WeeklyLimit : 150u;
                matLabel = UiText.Get(UiTextIds.GAME_CORELOOP_0246);
                matValue = UiText.Format(UiTextIds.GAME_CORELOOP_0247,materialLedger.EarnedThisWeek,weekLimit,claimable);
            }
            else
            {
                uint lifeLimit = materialLedger != null && materialLedger.LifetimeLimit != 0 ? materialLedger.LifetimeLimit : 660u;
                uint lifeEarned = materialLedger?.LifetimeEarned ?? 0u;
                matLabel = UiText.Get(UiTextIds.GAME_CORELOOP_0248);
                matValue = UiText.Format(UiTextIds.GAME_CORELOOP_0247,lifeEarned,lifeLimit,claimable);
            }

            string pvpValue = rankedProfile?.CurrentProgress != null
                ? UiText.Format(UiTextIds.GAME_CORELOOP_0249,RankedFormatting.TierDisplayName(rankedProfile.CurrentProgress.CurrentTier, rankedProfile.CurrentProgress.Qualified),RankedFormatting.FormatRating(rankedProfile.CurrentProgress.RatingCenti))
                : UiText.Get(UiTextIds.GAME_CORELOOP_0250);

            var equippedSeal = SeasonModels.FindEquippedSeal(seasonState);
            string sealPart = seasonState != null && seasonState.Available
                ? $"{(equippedSeal != null ? equippedSeal.Name : UiText.Get(UiTextIds.GAME_CORELOOP_0251))} {seasonState.ProgressPoints}/{seasonState.MaxPoints}"
                : UiText.Get(UiTextIds.GAME_CORELOOP_0252);
            int claimableMilestones = TrialJournalModels.CountClaimableMilestones(trialJournal);
            string journalPart = claimableMilestones > 0 ? UiText.Format(UiTextIds.GAME_CORELOOP_0253,claimableMilestones) : "";

            string payTag = paymentEnabled ? UiText.Get(UiTextIds.GAME_CORELOOP_0254) : UiText.Get(UiTextIds.GAME_CORELOOP_0255);
            var slots = new[]
            {
                new SmallSpendSlotView(
                    "wardrobe",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0256),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0257),
                    payTag,
                    paymentEnabled,
                    zeroStatGuarantee: true),
                new SmallSpendSlotView(
                    "season_journal",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0258),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0259),
                    payTag,
                    paymentEnabled,
                    zeroStatGuarantee: true),
                new SmallSpendSlotView(
                    "convenience_loadouts",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0260),
                    hasAfkPass
                        ? UiText.Format(UiTextIds.GAME_CORELOOP_0261,unlockedLoadoutSlots)
                        : UiText.Format(UiTextIds.GAME_CORELOOP_0262,unlockedLoadoutSlots),
                    hasAfkPass ? UiText.Get(UiTextIds.GAME_CORELOOP_0263) : payTag,
                    paymentEnabled,
                    zeroStatGuarantee: true),
                new SmallSpendSlotView(
                    "material_market",
                    UiText.Get(UiTextIds.GAME_CORELOOP_0264),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0265),
                    UiText.Get(UiTextIds.GAME_CORELOOP_0266),
                    paymentEnabled,
                    zeroStatGuarantee: true),
            };

            return new MainCityHubView(
                matLabel, matValue, claimable,
                UiText.Get(UiTextIds.GAME_CORELOOP_0216), pvpValue,
                UiText.Get(UiTextIds.GAME_CORELOOP_0267), sealPart + journalPart,
                slots);
        }
    }
}
