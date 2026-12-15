using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Attribute
{
    /// <summary>人物辅助展示只整理权威快照,不重算战斗数值或把缺失来源补成零。</summary>
    public static class CharacterSupportModel
    {
        public const uint HealingSkillId = 10010;
        public const uint ShieldSkillId = 10040;
        public const string Unknown = "—";
        public sealed class SourceLine
        {
            public string Name;
            public string Value;
            public string Detail;
            public SourceLine(string name, string value, string detail = null) { Name = name; Value = value; Detail = detail; }
        }
        public static string Number(ulong value) => value.ToString(CultureInfo.InvariantCulture);
        public static string Percent(uint basisPoints) => (basisPoints / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        public static string Percent(double basisPoints) => double.IsNaN(basisPoints) || double.IsInfinity(basisPoints) ? Unknown :
            (basisPoints / 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        public static string[] Attributes(AttributePanelInfo panel)
        {
            var d = panel?.Derived;
            return d == null ? Enumerable.Repeat(Unknown, 6).ToArray() : new[]
            {
                Number(d.Health) + " / " + Number(d.MaxHealth), Number(d.Mana) + " / " + Number(d.MaxMana),
                Number(d.PhysicalAttack), Number(d.MagicAttack), Number(d.Defense), Number(d.Speed)
            };
        }
        private static SupportEffectBreakdown Part(AttributePanelInfo panel, bool shield, SupportEffectSummary current, bool battle)
        {
            var summary = battle ? current : current ?? panel?.SupportEffects;
            return shield ? summary?.Shield : summary?.Healing;
        }
        public static string TotalBonus(AttributePanelInfo panel, bool shield, SupportEffectSummary current = null, bool battle = false)
        {
            var part = Part(panel, shield, current, battle);
            return part?.Complete == true ? Percent(part.TotalBonusBps) : Unknown;
        }
        public static string EquipmentBonus(AttributePanelInfo panel, bool shield) => panel?.EquipmentEffects == null
            ? Unknown : Percent(shield ? panel.EquipmentEffects.ShieldCapacityBps : panel.EquipmentEffects.OutgoingHealBps);
        public static IReadOnlyList<SourceLine> Sources(AttributePanelInfo panel, BagInfo equipment, bool shield,
            SupportEffectSummary current = null, bool battle = false)
        {
            var lines = new List<SourceLine>();
            var part = Part(panel, shield, current, battle);
            if (part != null)
            {
                foreach (var source in part.Sources)
                {
                    string kind = source.Kind == 1 ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0064) : source.Kind == 2 ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0065) : source.Kind == 3 ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0066) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0067);
                    string value = Percent(source.Conditional ? source.RawBonusBps : source.EffectiveBonusBps);
                    string detail = UiText.ResolveServerText(source.Reason);
                    if (!source.Conditional && source.RawBonusBps != source.EffectiveBonusBps)
                    {
                        string rawText = UiText.Get(UiTextIds.UI_ATTRIBUTE_0068) + Percent(source.RawBonusBps);
                        detail = string.IsNullOrEmpty(detail) ? rawText : rawText + UiText.Get(UiTextIds.COMMON_CLAUSE_SEPARATOR) + detail;
                    }
                    if (source.Kind == 3 && !source.Infinite)
                    {
                        string roundsText = UiText.Get(UiTextIds.GAME_AFKPASS_0014) + Number(source.RemainRounds) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0069);
                        detail = string.IsNullOrEmpty(detail) ? roundsText : roundsText + UiText.Get(UiTextIds.COMMON_CLAUSE_SEPARATOR) + detail;
                    }
                    lines.Add(new SourceLine(kind + " · " + UiText.ResolveServerText(source.Name), value, detail));
                }
                lines.Add(new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0070), part.EquipmentCapBps > 0 ? Percent(part.EquipmentCapBps) : Unknown, UiText.Get(UiTextIds.UI_ATTRIBUTE_0071)));
                if (!part.Complete) lines.Add(new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0072), UiText.Get(UiTextIds.UI_ATTRIBUTE_0073)));
                else if (part.Sources.Count == 0) lines.Insert(0, new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0074), "0%"));
                return lines;
            }
            if (battle) return new[] { new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0075), UiText.Get(UiTextIds.UI_ATTRIBUTE_0073)) };
            uint effect = shield ? 6u : 5u;
            if (equipment != null)
                foreach (var item in equipment.Items.OrderBy(i => i.ItemId))
                    foreach (var slot in item.FixedAffixSlots.OrderBy(s => s.Slot))
                    {
                        var affix = slot.Selected;
                        if (affix == null || affix.Effect != effect || affix.Unit != 1) continue;
                        string name = string.IsNullOrWhiteSpace(item.Name) ? UiText.Get(UiTextIds.GAME_PLAYERFEATURES_0007) + Number(item.ItemId) : item.Name;
                        lines.Add(new SourceLine(name + " · " + affix.Name, Percent(affix.ValueBps)));
                    }
            lines.Add(new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0076), EquipmentBonus(panel, shield)));
            lines.Add(new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0065), UiText.Get(UiTextIds.UI_ATTRIBUTE_0073)));
            lines.Add(new SourceLine(UiText.Get(UiTextIds.UI_ATTRIBUTE_0077), UiText.Get(UiTextIds.UI_ATTRIBUTE_0073)));
            return lines;
        }
        public static SkillEntryState FindSkill(SkillBookViewState state, uint id) =>
            state != null && state.IsConnected && !state.IsReadOnly && state.Context != null &&
            !state.Context.IsPet && string.IsNullOrEmpty(state.Error) ? state.Snapshot?.Find(id) : null;
        public static string[] SkillValues(SkillBookViewState state, uint id, SupportEffectSummary current = null, bool battle = false)
        {
            var entry = FindSkill(state, id);
            var skill = entry?.Definition;
            if (skill == null) return new[] { Unknown, Unknown, Unknown, Unknown };
            string targets = skill.maxTargets == 0 || skill.TargetLabel == Unknown ? Unknown :
                UiText.Format(UiTextIds.UI_ATTRIBUTE_0078, skill.TargetLabel, Number(skill.maxTargets));
            string mana = (skill.manaPercent * 100).ToString("0.##", CultureInfo.InvariantCulture) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0080);
            string cooldown = Number(skill.cooldownRounds) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0069);
            var preview = current?.Previews.FirstOrDefault(p => p.SkillTableId == id);
            if (!battle && preview == null) preview = skill.supportPreview;
            bool known = preview?.Complete == true && preview.SkillTableId == id &&
                !double.IsNaN(preview.BaseValue) && !double.IsInfinity(preview.BaseValue);
            if (known) mana = Number(preview.ManaCost) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0081);
            string amount = known ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0082, Number(preview.ReferenceValue),
                preview.BaseValue.ToString("0.##", CultureInfo.InvariantCulture)) : Unknown;
            if (id == ShieldSkillId)
                return new[] { known && !preview.Learned ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0083) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0084), targets, (known ? amount : UiText.Get(UiTextIds.UI_ATTRIBUTE_0085)) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0086),
                    (skill.durationRounds == 0 ? Unknown : Number(skill.durationRounds) + UiText.Get(UiTextIds.UI_ATTRIBUTE_0069)) + " / " + mana + " / " + cooldown };
            return new[] { known ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0087) + amount : UiText.Get(UiTextIds.UI_ATTRIBUTE_0088), targets,
                known ? preview.Learned ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0089, Number(preview.ReferenceRank)) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0090) :
                    entry.Rank == 0 ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0091) : UiText.Format(UiTextIds.UI_ATTRIBUTE_0092, Number(entry.Rank)), mana + " / " + cooldown };
        }
    }
}
