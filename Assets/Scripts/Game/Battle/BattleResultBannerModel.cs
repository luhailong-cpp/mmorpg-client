using System;
using System.Collections.Generic;
using MmorpgClient.Game.Common;

namespace MmorpgClient.Game.Battle
{
    /// <summary>场景轻量战果浮条的胜负视觉分类（脱离 UnityEngine，便于纯逻辑单测）。</summary>
    public enum BattleResultBannerOutcomeKind : byte
    {
        Victory,
        Defeat,
        Draw,
        Void,
        Neutral,
    }

    /// <summary>场景轻量战果浮条的可选快捷入口（点击才触发，不点 3 秒后自动淡出）。</summary>
    public enum BattleResultQuickActionKind : byte
    {
        None,
        AllocateAttributes,
        OpenTrialJournal,
        OpenDetailForPuzzle,
        OpenDetailForFestival,
    }

    /// <summary>不可变的场景战果浮条展示快照（纯 C# 只读视图模型）。</summary>
    public sealed class BattleResultBannerSummary
    {
        public ulong BattleId { get; }
        public BattleResultBannerOutcomeKind OutcomeKind { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string SummaryLine { get; }
        public BattleResultQuickActionKind QuickActionKind { get; }
        public string QuickActionLabel { get; }
        public uint TrialJournalEntryId { get; }

        public BattleResultBannerSummary(
            ulong battleId,
            BattleResultBannerOutcomeKind outcomeKind,
            string title,
            string subtitle,
            string summaryLine,
            BattleResultQuickActionKind quickActionKind,
            string quickActionLabel,
            uint trialJournalEntryId)
        {
            BattleId = battleId;
            OutcomeKind = outcomeKind;
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            SummaryLine = summaryLine ?? string.Empty;
            QuickActionKind = quickActionKind;
            QuickActionLabel = quickActionLabel ?? string.Empty;
            TrialJournalEntryId = trialJournalEntryId;
        }
    }

    /// <summary>
    /// 场景非阻断战果浮条的纯 C# 推导模型：
    /// 只消费服务端权威 <see cref="BattleEndS2C"/>，不引用 UnityEngine，不改动任何战斗状态。
    /// </summary>
    public static class BattleResultBannerModel
    {
        public const string VoidTitle = "本局作废";
        public const string VoidSubtitle = "不计胜负";
        public const string VoidSummaryLine = "没有奖励，也没有消耗，可重新发起战斗";

        public static BattleResultBannerSummary Build(
            BattleEndS2C end,
            uint fallbackTeamIndex,
            bool isFestivalBeast = false)
        {
            if (end == null)
            {
                return new BattleResultBannerSummary(
                    0UL,
                    BattleResultBannerOutcomeKind.Neutral,
                    "战斗结束",
                    string.Empty,
                    "已返回场景",
                    BattleResultQuickActionKind.None,
                    string.Empty,
                    0u);
            }

            var settlement = end.Settlement;
            bool voided = BattleClient.IsVoidEnd(end);
            eBattleOutcome outcome = settlement != null ? settlement.Outcome : end.Outcome;
            uint myTeam = settlement != null ? settlement.PlayerTeamIndex : fallbackTeamIndex;

            ResolveOutcome(outcome, myTeam, voided, out var outcomeKind, out string title);
            string subtitle = voided
                ? VoidSubtitle
                : settlement != null ? $"共 {settlement.TotalRounds} 回合" : string.Empty;

            if (voided)
            {
                return new BattleResultBannerSummary(
                    end.BattleId,
                    outcomeKind,
                    title,
                    subtitle,
                    VoidSummaryLine,
                    BattleResultQuickActionKind.None,
                    string.Empty,
                    0u);
            }

            string summaryLine = BuildSummaryLine(end, settlement);
            ResolveQuickAction(end, settlement, isFestivalBeast,
                out var quickKind, out string quickLabel, out uint journalEntryId);

            return new BattleResultBannerSummary(
                end.BattleId,
                outcomeKind,
                title,
                subtitle,
                summaryLine,
                quickKind,
                quickLabel,
                journalEntryId);
        }

        private static void ResolveOutcome(
            eBattleOutcome outcome,
            uint myTeam,
            bool voided,
            out BattleResultBannerOutcomeKind kind,
            out string title)
        {
            if (voided)
            {
                kind = BattleResultBannerOutcomeKind.Void;
                title = VoidTitle;
                return;
            }
            if (outcome == eBattleOutcome.BattleOutcomeDraw)
            {
                kind = BattleResultBannerOutcomeKind.Draw;
                title = "平 局";
                return;
            }
            if ((outcome == eBattleOutcome.BattleOutcomeSideAWin && myTeam == 0u) ||
                (outcome == eBattleOutcome.BattleOutcomeSideBWin && myTeam == 1u))
            {
                kind = BattleResultBannerOutcomeKind.Victory;
                title = "胜 利";
                return;
            }
            if (outcome == eBattleOutcome.BattleOutcomeOngoing)
            {
                kind = BattleResultBannerOutcomeKind.Neutral;
                title = "战斗结束";
                return;
            }
            kind = BattleResultBannerOutcomeKind.Defeat;
            title = "失 败";
        }

        private static string BuildSummaryLine(BattleEndS2C end, BattleSettlementData settlement)
        {
            var parts = new List<string>(6);

            if (end.LevelAfter > end.LevelBefore && end.LevelBefore > 0u)
                parts.Add($"升级 Lv.{end.LevelBefore}→Lv.{end.LevelAfter}");

            ulong expGain = settlement != null ? Math.Max(end.ExpGain, settlement.ExpGain) : end.ExpGain;
            if (expGain > 0UL)
                parts.Add($"经验 +{expGain}");

            AppendCurrencyParts(parts, end, settlement);

            if (settlement != null && settlement.ItemsGained != null && settlement.ItemsGained.Count > 0)
            {
                ulong totalItems = 0UL;
                for (int i = 0; i < settlement.ItemsGained.Count; i++)
                    totalItems += settlement.ItemsGained[i].Count;
                string itemText = totalItems > 0UL ? $"道具 ×{totalItems}" : $"道具 {settlement.ItemsGained.Count} 项";
                if (end.ItemsMailed) itemText += "(邮件)";
                parts.Add(itemText);
            }

            if (end.MaterialCreditUnitsAdded > 0u)
            {
                string matText = end.MaterialTradableUnitsAdded > 0u
                    ? $"材料 +{end.MaterialCreditUnitsAdded}(含可交易{end.MaterialTradableUnitsAdded})"
                    : $"材料 +{end.MaterialCreditUnitsAdded}";
                parts.Add(matText);
            }

            if (end.SeasonSealPointsAdded > 0u)
                parts.Add($"赛季印 +{end.SeasonSealPointsAdded}");

            if (settlement != null)
            {
                if (settlement.Fled) parts.Add("中途逃离");
                else if (settlement.IsDead) parts.Add("战后阵亡");
            }

            if (parts.Count == 0)
                return "已返回场景，可点「详情」查看完整战果";

            return string.Join(" · ", parts);
        }

        private static void AppendCurrencyParts(List<string> parts, BattleEndS2C end, BattleSettlementData settlement)
        {
            if (settlement != null && settlement.CurrencyGains.Count > 0)
            {
                int added = 0;
                for (int i = 0; i < settlement.CurrencyGains.Count && added < 2; i++)
                {
                    var gain = settlement.CurrencyGains[i];
                    if (gain == null || gain.Amount == 0UL) continue;
                    string name = CurrencyLabels.Name(gain.CurrencyType, $"货币{gain.CurrencyType}");
                    parts.Add($"{name} +{gain.Amount}");
                    added++;
                }
                if (end.BattleSilverDiminished) parts.Add("银两衰减");
                return;
            }

            ulong silver = settlement != null ? Math.Max(end.SilverGain, settlement.GoldGain) : end.SilverGain;
            if (silver > 0UL)
            {
                parts.Add(end.BattleSilverDiminished ? $"银两 +{silver}(衰减)" : $"银两 +{silver}");
            }
            else if (end.BattleSilverDiminished)
            {
                parts.Add("银两衰减");
            }
        }

        private static void ResolveQuickAction(
            BattleEndS2C end,
            BattleSettlementData settlement,
            bool isFestivalBeast,
            out BattleResultQuickActionKind kind,
            out string label,
            out uint journalEntryId)
        {
            journalEntryId = settlement?.TrialFacts?.JournalEntryId ?? 0u;
            bool hasPuzzle = settlement?.TacticalPuzzleContext != null && settlement.TacticalPuzzleContext.PuzzleId != 0UL;
            if (hasPuzzle)
            {
                kind = BattleResultQuickActionKind.OpenDetailForPuzzle;
                label = "残局操作";
                return;
            }
            if (isFestivalBeast)
            {
                kind = BattleResultQuickActionKind.OpenDetailForFestival;
                label = "活动领奖";
                return;
            }
            if (journalEntryId != 0u)
            {
                kind = BattleResultQuickActionKind.OpenTrialJournal;
                label = "看试炼志";
                return;
            }
            if (end.LevelAfter > end.LevelBefore && end.LevelBefore > 0u)
            {
                kind = BattleResultQuickActionKind.AllocateAttributes;
                label = "前往加点";
                return;
            }

            kind = BattleResultQuickActionKind.None;
            label = string.Empty;
        }
    }
}
