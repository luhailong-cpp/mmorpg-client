using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Skills;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 装备页的纯展示模型。数值和可用操作来自服务器，只整理文字、语义对比与实例数量，
    /// 不计算战斗结果或打造资格。返回纯文本，调用方须关闭富文本；所有方法均不修改快照。
    /// </summary>
    public static class EquipmentScreenModel
    {
        private const string IconRoot = "UI/Ugui/Equipment20261117/Icons/";
        private const string CraftIconRoot = "UI/Ugui/CraftQualitySkill/Icons/";

        public static IReadOnlyList<string> DetailLines(BagItemInfo item, bool highEnhanceUnlocked = true)
        {
            var lines = new List<string>();
            if (item == null) return lines;
            if (!string.IsNullOrWhiteSpace(item.Description)) lines.Add(item.Description);
            if (item.EquipKind != 0)
            {
                lines.Add(EquipBagModel.LevelRequirement(item));
                lines.Add(EquipBagModel.ClassRequirement(item));
            }

            // 旧装备的基础、随机属性及宝石继续使用既有格式，不能把旧整数百分数再除以100。
            foreach (var line in EquipDisplay.LinesOf(item)) lines.Add(EquipDisplay.FormatLine(line));
            foreach (var slot in item.FixedAffixSlots.OrderBy(entry => entry.Slot).ThenBy(entry => entry.Pool))
            {
                string label = $"{PoolName(slot.Pool)} {Number(slot.Slot)}";
                if (slot.Selected == null)
                {
                    lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0442,label));
                    continue;
                }
                var affix = slot.Selected;
                string cap = affix.SourceCapBps == 0 ? string.Empty :
                    UiText.Format(UiTextIds.UI_GAMEPLAY_0443,FixedAmount(affix.SourceCapBps, affix.Unit));
                string quality = FormatAffixQualityTag(affix);
                lines.Add(UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, label, $"{AffixName(affix)} {AffixValue(affix)}{quality}{cap}"));
                string pity = FormatPolishPity(affix);
                if (!string.IsNullOrEmpty(pity)) lines.Add(pity);
                if (!string.IsNullOrWhiteSpace(affix.Description)) lines.Add(affix.Description);
            }

            if (item.Artifact != null)
            {
                lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0444,ArtifactName(item.Artifact)));
                if (!string.IsNullOrWhiteSpace(item.Artifact.Description)) lines.Add(item.Artifact.Description);
                lines.Add(ArtifactLimits(item.Artifact));
            }
            if (item.EquipKind != 0) AddEnhanceLines(item, lines, highEnhanceUnlocked);
            foreach (var socket in EquipDisplay.SocketsOf(item)) lines.Add(EquipDisplay.FormatSocketLine(socket));
            if (item.GemAttr != null) lines.Add(EquipDisplay.FormatGemAttr(item.GemAttr));
            if (item.SealedSkillBook != null)
            {
                var sb = item.SealedSkillBook;
                string skillName = string.IsNullOrWhiteSpace(sb.SkillName) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0445,sb.SkillTableId) : sb.SkillName;
                string scrollName = string.IsNullOrWhiteSpace(sb.ScrollName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0446) : sb.ScrollName;
                lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0447,skillName,scrollName));
                lines.Add(item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0448) : UiText.Get(UiTextIds.UI_GAMEPLAY_0449));
            }
            if (item.CrafterPlayerId != 0) lines.Add(FormatCrafterLine(item));
            return lines;
        }

        /// <summary>署名行：封卷道籍是「… 亲手撰」，装备是「… 亲手铸造」；没有署名返回空串。</summary>
        public static string FormatCrafterLine(BagItemInfo item)
        {
            if (item.CrafterPlayerId == 0) return string.Empty;
            string verb = UiText.Get(item.SealedSkillBook != null ? UiTextIds.UI_GAMEPLAY_0450 : UiTextIds.UI_GAMEPLAY_0451);
            return $"{SkillCraftModels.CrafterSignature(item.CrafterTitleId, item.CrafterName, item.CrafterPlayerId)} {verb}";
        }

        /// <summary>
        /// 按属性身份与单位对齐；旧属性认 attr_id/percent，固定词条认 effect/effect_param/unit。
        /// 名称只用于展示，同名不同效果不合并。只比较这两件的贡献，不推算角色面板或全身封顶后的收益。
        /// </summary>
        public static IReadOnlyList<string> CompareLines(BagItemInfo current, BagItemInfo candidate)
        {
            var lines = new List<string>();
            if (current == null && candidate == null) return lines;
            var rows = new Dictionary<(uint Source, uint Id, uint Parameter, uint Unit), ComparisonRow>();
            AddComparisonValues(current, false, rows);
            AddComparisonValues(candidate, true, rows);
            foreach (var entry in rows.OrderBy(pair => pair.Key.Source).ThenBy(pair => pair.Key.Id)
                .ThenBy(pair => pair.Key.Parameter).ThenBy(pair => pair.Key.Unit))
            {
                var row = entry.Value;
                bool fixedValue = entry.Key.Source != 0;
                string before = ComparisonAmount(row.Current, fixedValue, entry.Key.Unit);
                string after = ComparisonAmount(row.Candidate, fixedValue, entry.Key.Unit);
                decimal difference = row.Candidate - row.Current;
                string delta = difference == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0453) :
                    (difference > 0 ? "+" : string.Empty) + ComparisonAmount(difference, fixedValue, entry.Key.Unit);
                lines.Add(UiText.Format(UiTextIds.COMMON_NAME_NOTE_FMT,
                    UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, row.Name, $"{before} → {after}"), delta));
            }

            var pools = new SortedSet<uint>();
            if (current != null) foreach (var slot in current.FixedAffixSlots) pools.Add(slot.Pool);
            if (candidate != null) foreach (var slot in candidate.FixedAffixSlots) pools.Add(slot.Pool);
            foreach (uint pool in pools)
            {
                int before = EmptySlots(current, pool), after = EmptySlots(candidate, pool);
                if (before != 0 || after != 0)
                    lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0454,PoolName(pool),Number(before),Number(after)));
            }

            if (current?.Artifact != null || candidate?.Artifact != null)
            {
                lines.Add(current?.Artifact == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0455) :
                    UiText.Format(UiTextIds.UI_GAMEPLAY_0456,ArtifactName(current.Artifact),ArtifactLimits(current.Artifact)));
                lines.Add(candidate?.Artifact == null ? UiText.Get(UiTextIds.UI_GAMEPLAY_0457) :
                    UiText.Format(UiTextIds.UI_GAMEPLAY_0458,ArtifactName(candidate.Artifact),ArtifactLimits(candidate.Artifact)));
            }
            if ((current?.EnhanceMaxLevel ?? 0) != 0 || (candidate?.EnhanceMaxLevel ?? 0) != 0 ||
                (current?.EnhanceLevel ?? 0) != 0 || (candidate?.EnhanceLevel ?? 0) != 0)
                lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0459,Number(current?.EnhanceLevel ?? 0),Number(candidate?.EnhanceLevel ?? 0)));
            return lines;
        }

        public static string PoolName(uint pool) => pool switch
        {
            1 => UiText.Get(UiTextIds.UI_GAMEPLAY_0460),
            2 => UiText.Get(UiTextIds.UI_GAMEPLAY_0461),
            3 => UiText.Get(UiTextIds.UI_GAMEPLAY_0462),
            _ => UiText.Format(UiTextIds.UI_GAMEPLAY_0463,Number(pool)),
        };

        /// <summary>万分比转换为相对百分数或百分点；减耗显示负号，不把未知单位猜成百分数。</summary>
        public static string AffixValue(EquipFixedAffixInfo affix)
        {
            if (affix == null) return string.Empty;
            string sign = affix.Effect == 13 && affix.Unit == 1 ? "-" : "+";
            return sign + FixedAmount(affix.ValueBps, affix.Unit);
        }

        /// <summary>词条满值显示文本；无满值配置时回落现值。</summary>
        public static string AffixMaxValue(EquipFixedAffixInfo affix)
        {
            if (affix == null) return string.Empty;
            uint maxBps = affix.MaxValueBps != 0 ? affix.MaxValueBps : affix.ValueBps;
            string sign = affix.Effect == 13 && affix.Unit == 1 ? "-" : "+";
            return sign + FixedAmount(maxBps, affix.Unit);
        }

        public static string QualityTierName(uint tier, string serverName = null)
        {
            if (!string.IsNullOrWhiteSpace(serverName)) return UiText.ResolveServerText(serverName);
            return tier switch
            {
                1 => UiText.Get(UiTextIds.GAME_CORELOOP_0349),
                2 => UiText.Get(UiTextIds.UI_GAMEPLAY_0464),
                3 => UiText.Get(UiTextIds.UI_GAMEPLAY_0465),
                4 => UiText.Get(UiTextIds.UI_GAMEPLAY_0466),
                5 => UiText.Get(UiTextIds.UI_GAMEPLAY_0467),
                _ => string.Empty,
            };
        }

        /// <summary>词条品相附加标签；旧快照未下发品相字段时返回空串；控辅词条经强化超过基础满值时改标强化增益。</summary>
        public static string FormatAffixQualityTag(EquipFixedAffixInfo affix)
        {
            if (affix == null) return string.Empty;
            if (affix.PolishExempt) return UiText.Get(UiTextIds.UI_GAMEPLAY_0468);
            if (affix.QualityTier == 0) return string.Empty;
            string name = QualityTierName(affix.QualityTier, affix.QualityName);
            if (affix.MaxValueBps != 0 && affix.ValueBps > affix.MaxValueBps)
            {
                if (affix.QualityTier >= 5)
                    return UiText.Format(UiTextIds.UI_GAMEPLAY_0469,name,FixedAmount(affix.ValueBps - affix.MaxValueBps, affix.Unit));
                return UiText.Format(UiTextIds.UI_GAMEPLAY_0470,name,AffixMaxValue(affix));
            }
            string maxPart = affix.MaxValueBps != 0 && affix.ValueBps < affix.MaxValueBps
                ? UiText.Format(UiTextIds.UI_GAMEPLAY_0471,AffixMaxValue(affix)) : string.Empty;
            return $" [{name}{maxPart}]";
        }

        /// <summary>
        /// V1 基础装控辅强化公平受益展示行：奶盾词条(effect 5/6)享 50% 强化幅度，控场命中(effect 11)享 25% 强化幅度；
        /// 速度与输出词条不生成该行，数值均基于服务端权威快照字段。
        /// </summary>
        public static IReadOnlyList<string> EnhanceAffixBenefitLines(BagItemInfo item)
        {
            var lines = new List<string>();
            if (item == null || item.EquipProfile != 1) return lines;
            var next = item.EnhanceNext;
            foreach (var slot in item.FixedAffixSlots.OrderBy(entry => entry.Slot).ThenBy(entry => entry.Pool))
            {
                var affix = slot?.Selected;
                if (affix == null) continue;
                uint sharePct = affix.Effect == 5 || affix.Effect == 6 ? 50u : affix.Effect == 11 ? 25u : 0u;
                if (sharePct == 0) continue;
                if (next != null)
                {
                    decimal nextShareBps = next.BonusPermyriad * (sharePct / 100m);
                    lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0472,AffixName(affix),AffixValue(affix),Number(sharePct),Number(next.NextLevel),FixedAmount(nextShareBps, 1)));
                }
                else if (item.EnhanceBonusPermyriad > 0)
                {
                    decimal curShareBps = item.EnhanceBonusPermyriad * (sharePct / 100m);
                    lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0473,AffixName(affix),AffixValue(affix),Number(sharePct),FixedAmount(curShareBps, 1)));
                }
            }
            return lines;
        }

        /// <summary>单条词条的打磨保底进度提示；豁免或已满极品返回空串。</summary>
        public static string FormatPolishPity(EquipFixedAffixInfo affix)
        {
            if (affix == null || affix.PolishExempt || affix.QualityTier == 0 || affix.QualityTier >= 5 || affix.PolishPityLimit == 0)
                return string.Empty;
            if (affix.PolishPityCount + 1 >= affix.PolishPityLimit)
                return UiText.Format(UiTextIds.UI_GAMEPLAY_0474,Number(affix.PolishPityCount),Number(affix.PolishPityLimit));
            return UiText.Format(UiTextIds.UI_GAMEPLAY_0475,Number(affix.PolishPityCount),Number(affix.PolishPityLimit));
        }

        /// <summary>合规概率公示行（全取服务端 quality_tiers，不本地硬编码权重）。</summary>
        public static IReadOnlyList<string> FormatQualityOddsLines(GetEquipmentCraftRulesResponse rules)
        {
            var lines = new List<string>();
            if (rules == null || rules.QualityTiers.Count == 0)
            {
                lines.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0476));
                return lines;
            }
            uint masteryTier = rules.ForgeMastery?.Tier ?? 1;
            foreach (var row in rules.QualityTiers.OrderBy(t => t.QualityTier))
            {
                uint activeRate = masteryTier >= 3 ? row.MasterRateBps : masteryTier == 2 ? row.ArtisanRateBps : row.ApprenticeRateBps;
                string name = QualityTierName(row.QualityTier, row.Name);
                lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0477,name,Number(row.RatioPct),EquipDisplay.FormatSuccessRate(activeRate),EquipDisplay.FormatSuccessRate(row.ApprenticeRateBps),EquipDisplay.FormatSuccessRate(row.ArtisanRateBps),EquipDisplay.FormatSuccessRate(row.MasterRateBps)));
            }
            lines.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0478));
            return lines;
        }

        /// <summary>铸器手艺轻徽章文案（无体力条、无日常红点）。</summary>
        public static string FormatForgeMastery(CraftMasteryInfo mastery)
        {
            if (mastery == null || mastery.Tier == 0) return UiText.Get(UiTextIds.UI_GAMEPLAY_0479);
            string name = string.IsNullOrWhiteSpace(mastery.TierName) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0480,Number(mastery.Tier)) : UiText.ResolveServerText(mastery.TierName);
            string progress = mastery.NextTierExp == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0481) : $"{Number(mastery.Exp)}/{Number(mastery.NextTierExp)}";
            return UiText.Format(UiTextIds.UI_GAMEPLAY_0482,name,EquipDisplay.FormatSuccessRate(mastery.TopQualityRateBps),progress);
        }

        /// <summary>打磨 / 换词条预览成本汇总（含可选定星保底符、银两、名匠手工费与防染毒提示）。</summary>
        public static string FormatCraftPreviewSummary(EquipmentCraftPreview preview)
        {
            if (preview == null) return UiText.Get(UiTextIds.UI_GAMEPLAY_0483);
            var parts = new List<string>();
            if (preview.Material != null && preview.Material.Count != 0)
            {
                string mat = UiText.Format(UiTextIds.UI_GAMEPLAY_0484,preview.Material.Name,Number(preview.Material.Count),Number(preview.Material.Owned),Number(preview.Material.Available));
                if (preview.Material.Available < preview.Material.Count)
                    mat += UiText.Format(UiTextIds.UI_GAMEPLAY_0485,Number(preview.Material.Count - preview.Material.Available));
                parts.Add(mat);
            }
            if (preview.ExtraMaterial != null && preview.ExtraMaterial.Count != 0)
            {
                string extra = UiText.Format(UiTextIds.UI_GAMEPLAY_0486,preview.ExtraMaterial.Name,Number(preview.ExtraMaterial.Count),Number(preview.ExtraMaterial.Available));
                parts.Add(extra);
            }
            if (preview.GoldCost != 0 || preview.ProxyFeeGold != 0 || preview.TeamFreeProxyApplied)
            {
                string gold = preview.MaxPolishAttempts > 1
                    ? UiText.Format(UiTextIds.UI_GAMEPLAY_0487,Number(preview.GoldCost))
                    : UiText.Format(UiTextIds.GAME_PLAYERFEATURES_0001,Number(preview.GoldCost));
                if (preview.TeamFreeProxyApplied)
                {
                    string master = ProxyMasterName(preview, UiTextIds.UI_GAMEPLAY_0488);
                    gold += UiText.Format(UiTextIds.UI_GAMEPLAY_0489,master);
                }
                else if (preview.ProxyFeeGold != 0)
                {
                    string master = ProxyMasterName(preview, UiTextIds.UI_GAMEPLAY_0490);
                    gold += UiText.Format(UiTextIds.UI_GAMEPLAY_0491,master,Number(preview.ProxyFeeGold));
                }
                parts.Add(gold);
            }
            if (preview.Choice?.Operation == EquipmentCraftChoice.Types.Operation.PolishAffix && preview.MaxPolishAttempts > 1)
            {
                string targetLabel = QualityTierName(preview.Choice.TargetQualityTier != 0 ? preview.Choice.TargetQualityTier : 5u);
                parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0492,targetLabel,Number(preview.MaxPolishAttempts),Number(preview.MaxPolishSandCost),Number(preview.MaxPolishGoldCost)));
            }
            if (preview.WillBindItem)
                parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0493));
            return string.Join("\n", parts);
        }

        public readonly struct EquipmentQualityAudit
        {
            public readonly int PolishableSlots;
            public readonly int SupremeSlots;
            public readonly int ExemptSpeedSlots;
            public readonly uint WorstCaseSandNeeded;
            public readonly ulong WorstCaseGoldNeeded;
            public readonly ulong LowestItemId;
            public readonly uint LowestSlot;
            public readonly uint LowestQualityTier;

            public EquipmentQualityAudit(int polishableSlots, int supremeSlots, int exemptSpeedSlots,
                uint worstCaseSandNeeded, ulong worstCaseGoldNeeded, ulong lowestItemId, uint lowestSlot, uint lowestQualityTier)
            {
                PolishableSlots = polishableSlots;
                SupremeSlots = supremeSlots;
                ExemptSpeedSlots = exemptSpeedSlots;
                WorstCaseSandNeeded = worstCaseSandNeeded;
                WorstCaseGoldNeeded = worstCaseGoldNeeded;
                LowestItemId = lowestItemId;
                LowestSlot = lowestSlot;
                LowestQualityTier = lowestQualityTier;
            }
        }

        /// <summary>V3 全身品相工坊健检：汇总已穿戴/背包可打磨槽位极品度与最坏保底预算，定位最低品相槽位。</summary>
        public static EquipmentQualityAudit BuildQualityAudit(IEnumerable<BagItemInfo> items)
        {
            int polishable = 0, supreme = 0, exempt = 0;
            uint worstSand = 0;
            ulong lowestItem = 0;
            uint lowestSlot = 0, lowestTier = uint.MaxValue;
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item == null || item.ItemId == 0 || item.Artifact != null || item.FixedAffixSlots.Count == 0) continue;
                    foreach (var slot in item.FixedAffixSlots.OrderBy(s => s.Slot))
                    {
                        var affix = slot?.Selected;
                        if (affix == null) continue;
                        if (affix.PolishExempt) { ++exempt; continue; }
                        ++polishable;
                        uint tier = affix.QualityTier == 0 ? 5u : affix.QualityTier;
                        if (tier >= 5u) { ++supreme; continue; }
                        uint pityLimit = affix.PolishPityLimit != 0 ? affix.PolishPityLimit : 8u;
                        uint remain = affix.PolishPityCount < pityLimit ? pityLimit - affix.PolishPityCount : 1u;
                        worstSand += remain;
                        if (tier < lowestTier)
                        {
                            lowestTier = tier;
                            lowestItem = item.ItemId;
                            lowestSlot = slot.Slot;
                        }
                    }
                }
            }
            return new EquipmentQualityAudit(polishable, supreme, exempt, worstSand, worstSand * 20UL,
                lowestItem, lowestSlot, lowestTier == uint.MaxValue ? 0u : lowestTier);
        }

        public static string FormatPolishReceiptSummary(CommitEquipmentCraftResponse receipt)
        {
            if (receipt == null || receipt.Outcome != CommitEquipmentCraftResponse.Types.Outcome.Applied) return string.Empty;
            if (receipt.PolishAttemptsUsed == 0 && receipt.PolishSteps.Count == 0) return string.Empty;
            uint attempts = receipt.PolishAttemptsUsed != 0 ? receipt.PolishAttemptsUsed : (uint)receipt.PolishSteps.Count;
            string tierName = QualityTierName(receipt.ResultQualityTier);
            string pityTag = receipt.GuaranteedByPity ? UiText.Get(UiTextIds.UI_GAMEPLAY_0494) : string.Empty;
            string trace = receipt.PolishSteps.Count > 0
                ? UiText.Get(UiTextIds.UI_GAMEPLAY_0495) + string.Join(" → ", receipt.PolishSteps.Select(s => $"{QualityTierName(s.TierAfter)}{(s.GuaranteedByPity ? "★" : string.Empty)}"))
                : string.Empty;
            return UiText.Format(UiTextIds.UI_GAMEPLAY_0496,Number(attempts),Number(receipt.ActualGoldSpent),tierName,pityTag,trace);
        }

        /// <summary>
        /// 只展示单件效果。条件由法宝类型定义，数值、有效窗口与限次始终读取服务器字段，
        /// 不在目录中把两件同名法宝的次数或收益推导成一件。
        /// </summary>
        public static string ArtifactLimits(EquipArtifactInfo artifact)
        {
            if (artifact == null) return string.Empty;
            string percent = FixedAmount(artifact.BonusBps, 1);
            string points = FixedAmount(artifact.BonusBps, 2);
            var parts = new List<string>();
            switch (artifact.EffectId)
            {
                case 1:
                case 2:
                    string type = artifact.EffectId == 1 ? UiText.Get(UiTextIds.UI_CORELOOP_0213) : UiText.Get(UiTextIds.UI_BATTLE_0002);
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0497,type,percent));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0498));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0499));
                    break;
                case 3:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0500,points));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0501));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0502));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0503));
                    break;
                case 4:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0504,FixedAmount(artifact.HealthThresholdBps, 1),points));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0505));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0506));
                    break;
                case 5:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0507,points));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0508));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0509));
                    break;
                case 6:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0510,percent,FixedAmount(artifact.CapBps, 1)));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0511));
                    break;
                case 7:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0512,percent));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0513));
                    break;
                case 8:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0514,points));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0515));
                    parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0516));
                    break;
                default:
                    parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0517,Number(artifact.EffectId),Number(artifact.BonusBps),Number(artifact.CapBps),Number(artifact.HealthThresholdBps)));
                    break;
            }
            if (artifact.PerRoundLimit != 0)
                parts.Add(artifact.EffectId == 3 ? UiText.Format(UiTextIds.UI_GAMEPLAY_0518,Number(artifact.PerRoundLimit)) :
                    UiText.Format(UiTextIds.UI_GAMEPLAY_0519,Number(artifact.PerRoundLimit)));
            if (artifact.BattleLimit != 0)
                parts.Add(artifact.EffectId == 3 ? UiText.Format(UiTextIds.UI_GAMEPLAY_0520,Number(artifact.BattleLimit)) :
                    UiText.Format(UiTextIds.UI_GAMEPLAY_0521,Number(artifact.BattleLimit)));
            if (artifact.ActiveRounds != 0)
                parts.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0522,Number(artifact.ActiveRounds),Number(artifact.ActiveRounds)));
            if ((artifact.EffectId >= 1 && artifact.EffectId <= 5) || artifact.EffectId == 8)
                parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0523));
            parts.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0524));
            return UiText.Format(UiTextIds.COMMON_SENTENCE_FMT, string.Join(UiText.Get(UiTextIds.COMMON_CLAUSE_SEPARATOR), parts));
        }

        /// <summary>仅列出服务器下发配方；同名不同模板保留，不根据已拥有数量隐藏再次打造。</summary>
        public static List<EquipmentCraftRecipe> RecipeList(GetEquipmentCraftRulesResponse rules, uint equipKind = 0)
        {
            if (rules == null || (rules.ErrorMessage != null && rules.ErrorMessage.Id != 0))
                return new List<EquipmentCraftRecipe>();
            return rules.Recipes.Where(recipe => recipe.Product != null && recipe.Product.ConfigId != 0 &&
                    recipe.Product.EquipKind != 0 && (equipKind == 0 || recipe.Product.EquipKind == equipKind))
                .OrderBy(recipe => recipe.Product.EquipKind).ThenBy(recipe => recipe.Product.EquipLevel)
                .ThenBy(recipe => recipe.Product.ConfigId).ToList();
        }

        /// <summary>仅 V1 基础四部位与首饰（低于 80 级）支持纯银两原地无损升档。</summary>
        public static bool CanUpgradeTier(BagItemInfo item) =>
            item != null && item.ItemId != 0 && item.Count != 0
            && (item.EquipProfile == 1u || item.EquipProfile == 2u)
            && item.EquipKind != 0 && item.EquipLevel < 80u;

        /// <summary>解封只认原胚可交易、后来才绑定的装备;原胚就是绑定的,服务端一律不受理。</summary>
        public static bool CanUnseal(BagItemInfo item) => item != null && item.Bound && item.BoundFromTradable;

        /// <summary>从服务端打造规则中筛出同类型、同部位且等级高于当前装备的可升档目标模板。</summary>
        public static List<BagItemInfo> FindUpgradeTierTargets(BagItemInfo item, GetEquipmentCraftRulesResponse rules)
        {
            if (!CanUpgradeTier(item) || rules == null || (rules.ErrorMessage != null && rules.ErrorMessage.Id != 0))
                return new List<BagItemInfo>();
            var seen = new HashSet<uint>();
            return rules.Recipes
                .Select(recipe => recipe?.Product)
                .Where(product => product != null && product.ConfigId != 0
                    && product.EquipProfile == item.EquipProfile
                    && product.EquipKind == item.EquipKind
                    && product.EquipLevel > item.EquipLevel
                    && seen.Add(product.ConfigId))
                .OrderBy(product => product.EquipLevel)
                .ThenBy(product => product.ConfigId)
                .ToList();
        }

        /// <summary>默认选中不超过角色当前等级的最高档位；若全部高于角色等级则选中下一档。</summary>
        public static BagItemInfo PickDefaultUpgradeTarget(IReadOnlyList<BagItemInfo> targets, uint playerLevel)
        {
            if (targets == null || targets.Count == 0) return null;
            BagItemInfo best = null;
            for (int i = 0; i < targets.Count; i++)
            {
                var candidate = targets[i];
                if (candidate == null) continue;
                if (playerLevel > 0 && candidate.EquipLevel <= playerLevel)
                    best = candidate;
            }
            return best ?? targets[0];
        }

        /// <summary>人物背包与装备栏的独立实例数；同 GUID 的两份快照只计一次，不把堆数量当装备件数。</summary>
        public static int OwnedCount(BagInfo bag, BagInfo worn, uint configId)
        {
            var ids = new HashSet<ulong>();
            CollectInstances(worn, configId, ids);
            CollectInstances(bag, configId, ids);
            return ids.Count;
        }

        /// <summary>装备容器中的独立实例数；布局的重复占位不产生第二件物品。</summary>
        public static int EquippedCount(BagInfo worn, uint configId)
        {
            var ids = new HashSet<ulong>();
            CollectInstances(worn, configId, ids);
            return ids.Count;
        }

        /// <summary>本批独立图标的 Resources 路径。未知或旧装备返回 null，由旧图标路径兜底。</summary>
        public static string IconKey(BagItemInfo item)
        {
            if (item == null) return null;
            if (item.EquipKind == 0)
            {
                if (item.ConfigId == 3001) return IconRoot + "material_crafting";
                if (item.ConfigId == 3002) return IconRoot + "material_enhancement";
                if (item.ConfigId == 3403) return "UI/Icons/item_reforge_sand";
                if (item.ConfigId == 3404) return "UI/Icons/item_bound_artifact_voucher";
                if (item.ConfigId == 3405) return CraftIconRoot + "item_star_guarantee_charm";
                if (item.ConfigId == 3406) return CraftIconRoot + "item_enlightenment_page";
                if (item.ConfigId == 3407) return CraftIconRoot + "item_rare_scroll_fragment";
                if (item.ConfigId == 3408) return CraftIconRoot + "item_celestial_ink";
                if (item.ConfigId == 3409) return SeasonEconomyUiArt.EconomyTradeRoot + "icon_unseal_talisman";
                if (item.ConfigId == 3410) return SeasonEconomyUiArt.EconomyTradeV2Root + "icon_inherit_talisman";
                if (item.ConfigId == 3413) return EquipLoadoutModel.ExpandTalismanIconKey;
                if (item.ConfigId == 3414) return "UI/Icons/item_sealed_skill_book";
                return IsIcon(item.IconKey, "reward_choice") ? IconRoot + "reward_choice" : null;
            }
            if (item.EquipProfile == 1)
                return item.EquipKind switch
                {
                    11 => IconRoot + "equip_weapon",
                    12 => IconRoot + "equip_hat",
                    13 => IconRoot + "equip_robe",
                    14 => IconRoot + "equip_boots",
                    _ => null,
                };
            if (item.EquipProfile == 2 && item.EquipKind == 15)
                return IconRoot + (IsIcon(item.IconKey, "jewelry_jade_knot") ? "jewelry_jade_knot" : "jewelry_jade_pendant");
            if (item.EquipProfile != 3 || item.EquipKind != 16 || item.Artifact == null) return null;
            return item.Artifact.EffectId switch
            {
                1 => IconRoot + "artifact_pozhen",
                2 => IconRoot + "artifact_zhaoying",
                3 => IconRoot + "artifact_huixiang",
                4 => IconRoot + "artifact_jisheng",
                5 => IconRoot + "artifact_guyuan",
                6 => IconRoot + "artifact_huxin",
                7 => IconRoot + "artifact_guiyuan",
                8 => IconRoot + "artifact_qingxin",
                _ => null,
            };
        }

        private static void AddEnhanceLines(BagItemInfo item, List<string> lines, bool highEnhanceUnlocked = true)
        {
            uint displayMax = EquipBagModel.EffectiveDisplayEnhanceMaxLevel(item, highEnhanceUnlocked);
            if (displayMax == 0)
            {
                lines.Add(item.EquipProfile == 2 || item.EquipProfile == 3 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0525) : UiText.Get(UiTextIds.UI_GAMEPLAY_0526));
                // 不丢弃旧服务器可能带来的已有等级。
                if (item.EnhanceLevel != 0) lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0527,Number(item.EnhanceLevel)));
                return;
            }
            bool maximum = item.EnhanceLevel >= displayMax;
            lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0528,Number(item.EnhanceLevel),Number(displayMax)) + (maximum ? UiText.Get(UiTextIds.UI_GAMEPLAY_0529) : string.Empty));
            lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0530,FixedAmount(item.EnhanceBonusPermyriad, 1)));
            var next = maximum ? null : item.EnhanceNext;
            if (next == null)
            {
                foreach (string affixLine in EnhanceAffixBenefitLines(item)) lines.Add(affixLine);
                if (!maximum) lines.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0531));
                return;
            }
            lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0532,Number(next.NextLevel),FixedAmount(next.BonusPermyriad, 1)));
            foreach (string preview in EquipDisplay.EnhancePreviewLines(item)) lines.Add(preview);
            foreach (string affixLine in EnhanceAffixBenefitLines(item)) lines.Add(affixLine);
            lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0533,EquipDisplay.FormatSuccessRate(next.SuccessRate)));
            lines.Add(UiText.Format(UiTextIds.UI_GAMEPLAY_0534,EquipDisplay.FormatEnhanceCost(next)));
            if (next.SuccessRate < 10000)
            {
                lines.Add(next.FailLevelLoss == 0 ? UiText.Get(UiTextIds.UI_GAMEPLAY_0535) : UiText.Format(UiTextIds.UI_GAMEPLAY_0536,Number(next.FailLevelLoss)));
                lines.Add(UiText.Get(UiTextIds.UI_GAMEPLAY_0537));
            }
        }

        private sealed class ComparisonRow
        {
            public string Name;
            public decimal Current;
            public decimal Candidate;
        }

        private static void AddComparisonValues(BagItemInfo item, bool candidate,
            Dictionary<(uint Source, uint Id, uint Parameter, uint Unit), ComparisonRow> rows)
        {
            if (item == null) return;
            foreach (var attr in EquipDisplay.LinesOf(item))
                AddComparisonValue(rows, (0, attr.AttrId, 0, attr.Percent ? 1u : 0u), EquipDisplay.AttrName(attr), attr.Value, candidate);
            foreach (var socket in EquipDisplay.SocketsOf(item))
                if (socket.GemConfigId != 0 && socket.Attr != null)
                {
                    var attr = socket.Attr;
                    AddComparisonValue(rows, (0, attr.AttrId, 0, attr.Percent ? 1u : 0u), EquipDisplay.AttrName(attr), attr.Value, candidate);
                }
            foreach (var slot in item.FixedAffixSlots)
            {
                var affix = slot.Selected;
                if (affix == null) continue;
                // 未识别 effect=0 的旧/缺配条目只按 affix_id 对齐，不能把它们全并到“未知效果”。
                var key = (affix.Effect == 0 ? 2u : 1u, affix.Effect == 0 ? affix.AffixId : affix.Effect, affix.EffectParam, affix.Unit);
                decimal value = affix.ValueBps;
                if (affix.Effect == 13 && affix.Unit == 1) value = -value;
                AddComparisonValue(rows, key, AffixName(affix), value, candidate);
            }
        }

        private static void AddComparisonValue(Dictionary<(uint Source, uint Id, uint Parameter, uint Unit), ComparisonRow> rows,
            (uint Source, uint Id, uint Parameter, uint Unit) key, string name, decimal value, bool candidate)
        {
            if (!rows.TryGetValue(key, out var row)) rows.Add(key, row = new ComparisonRow { Name = name });
            if (candidate) row.Candidate += value;
            else row.Current += value;
        }

        private static string ComparisonAmount(decimal value, bool fixedValue, uint unit)
            => fixedValue ? FixedAmount(value, unit) : Number(value) + (unit == 1 ? "%" : string.Empty);

        private static string FixedAmount(decimal value, uint unit) => unit switch
        {
            1 => Number(value / 100m) + "%",
            2 => Number(value / 100m) + UiText.Get(UiTextIds.UI_GAMEPLAY_0538),
            _ => UiText.Format(UiTextIds.UI_GAMEPLAY_0539,Number(value),Number(unit)),
        };

        private static int EmptySlots(BagItemInfo item, uint pool)
            => item == null ? 0 : item.FixedAffixSlots.Count(slot => slot.Pool == pool && slot.Selected == null);

        private static string AffixName(EquipFixedAffixInfo affix)
            => string.IsNullOrWhiteSpace(affix.Name) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0540,Number(affix.AffixId)) : affix.Name;

        private static string ArtifactName(EquipArtifactInfo artifact)
            => string.IsNullOrWhiteSpace(artifact.Name) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0541,Number(artifact.EffectId)) : artifact.Name;

        private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        private static bool IsIcon(string key, string name)
            => string.Equals(key, name, StringComparison.Ordinal) || string.Equals(key, IconRoot + name, StringComparison.Ordinal);

        public enum TooltipLineTone : byte { Muted, Normal, Rare, Precious, Supreme }

        /// <summary>供普通背包悬浮卡复用的 V1 固定词条品相、保底、法宝与宗师署名行；旧装备返回空列表。</summary>
        public static IReadOnlyList<(string Text, TooltipLineTone Tone)> BagTooltipV1Lines(BagItemInfo item)
        {
            var lines = new List<(string Text, TooltipLineTone Tone)>();
            if (item == null) return lines;
            foreach (var slot in item.FixedAffixSlots.OrderBy(entry => entry.Slot).ThenBy(entry => entry.Pool))
            {
                string label = $"{PoolName(slot.Pool)} {Number(slot.Slot)}";
                if (slot.Selected == null)
                {
                    lines.Add((UiText.Format(UiTextIds.UI_GAMEPLAY_0442,label), TooltipLineTone.Muted));
                    continue;
                }
                var affix = slot.Selected;
                var tone = affix.QualityTier >= 5 ? TooltipLineTone.Supreme
                    : affix.QualityTier == 4 ? TooltipLineTone.Precious
                    : TooltipLineTone.Rare;
                lines.Add((UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, label, $"{AffixName(affix)} {AffixValue(affix)}{FormatAffixQualityTag(affix)}"), tone));
                string pity = FormatPolishPity(affix);
                if (!string.IsNullOrEmpty(pity))
                    lines.Add((pity, TooltipLineTone.Muted));
            }
            if (item.Artifact != null)
            {
                lines.Add((UiText.Format(UiTextIds.UI_GAMEPLAY_0444,ArtifactName(item.Artifact)), TooltipLineTone.Supreme));
                if (!string.IsNullOrWhiteSpace(item.Artifact.Description))
                    lines.Add((item.Artifact.Description, TooltipLineTone.Normal));
            }
            if (item.SealedSkillBook != null)
            {
                var sb = item.SealedSkillBook;
                string skillName = string.IsNullOrWhiteSpace(sb.SkillName) ? UiText.Format(UiTextIds.UI_GAMEPLAY_0445,sb.SkillTableId) : sb.SkillName;
                string scrollName = string.IsNullOrWhiteSpace(sb.ScrollName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0446) : sb.ScrollName;
                lines.Add((UiText.Format(UiTextIds.UI_GAMEPLAY_0447,skillName,scrollName), TooltipLineTone.Rare));
                lines.Add((item.Bound ? UiText.Get(UiTextIds.UI_GAMEPLAY_0542) : UiText.Get(UiTextIds.UI_GAMEPLAY_0543), TooltipLineTone.Muted));
            }
            if (item.CrafterPlayerId != 0) lines.Add((FormatCrafterLine(item), TooltipLineTone.Supreme));
            return lines;
        }

        private static string ProxyMasterName(EquipmentCraftPreview preview, uint anonymousTextId)
            => preview.ProxyMasterPlayerId == 0
                ? UiText.Get(anonymousTextId)
                : SkillCraftModels.MasterDisplayName(preview.ProxyMasterTitleId, preview.ProxyMasterName, preview.ProxyMasterPlayerId);

        private static void CollectInstances(BagInfo bag, uint configId, HashSet<ulong> ids)
        {
            if (bag == null || configId == 0) return;
            foreach (var item in bag.Items)
                if (item.ItemId != 0 && item.Count != 0 && item.ConfigId == configId) ids.Add(item.ItemId);
        }
    }
}
