using System.Collections.Generic;
using System.IO;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Skills
{
    public sealed class SkillLoadoutDraftTests
    {
        [Test]
        public void FullDestinationKeepsAnEquippedConflictInAnotherCategory()
        {
            var snapshot = new SkillBookSnapshot { Loadout = new SkillLoadoutView() };
            var scheme = new SkillLoadoutSchemeView { SchemeId = 1 };
            scheme.OpeningSkillIds.Add(10);
            scheme.PassiveSkillIds.Add(20);
            snapshot.Loadout.Schemes.Add(scheme);
            snapshot.Entries.Add(Entry(10, 4, 0));
            snapshot.Entries.Add(Entry(20, 2, 8));
            var next = Entry(30, 4, 8);
            snapshot.Entries.Add(next);
            var draft = new SkillLoadoutDraft();
            draft.Reset(snapshot.Loadout, 1);

            Assert.That(draft.GetConflict(snapshot, next), Is.EqualTo(20u));
            Assert.That(draft.Toggle(snapshot, next, out uint replaced), Is.EqualTo(SkillLoadoutDraft.Change.SlotsFull));
            Assert.That(replaced, Is.Zero);
            Assert.That(draft.Opening, Is.EqualTo(new uint[] { 10 }));
            Assert.That(draft.Passive, Is.EqualTo(new uint[] { 20 }));
            Assert.That(draft.IsDirty, Is.False);
        }

        [Test]
        public void SameCategoryConflictUsesTheExistingSlotEvenAtCapacity()
        {
            var snapshot = new SkillBookSnapshot { Loadout = new SkillLoadoutView() };
            var scheme = new SkillLoadoutSchemeView { SchemeId = 1 };
            scheme.PursuitSkillIds.Add(10);
            snapshot.Loadout.Schemes.Add(scheme);
            snapshot.Entries.Add(Entry(10, 3, 8));
            var next = Entry(20, 3, 8);
            snapshot.Entries.Add(next);
            var draft = new SkillLoadoutDraft();
            draft.Reset(snapshot.Loadout, 1);

            Assert.That(draft.Toggle(snapshot, next, out uint replaced), Is.EqualTo(SkillLoadoutDraft.Change.Replaced));
            Assert.That(replaced, Is.EqualTo(10u));
            Assert.That(draft.Pursuit, Is.EqualTo(new uint[] { 20 }));
            Assert.That(draft.IsDirty, Is.True);
        }

        [Test]
        public void BuildTemplatesDistributeAllPointsAndAssignRemainderToPrimaryStat()
        {
            var loadout = new SkillLoadoutView { UnlockedSchemes = 2 };
            var scheme = new SkillLoadoutSchemeView { SchemeId = 1, AttributeTotalPoints = 53, AttributeRemaining = 53 };
            loadout.Schemes.Add(scheme);
            var draft = new SkillLoadoutDraft();
            draft.Reset(loadout, 1);

            Assert.That(draft.ApplyTemplate(0), Is.True); // 4力1体: 53 -> 力43 体10
            Assert.That(draft.GetAttribute(SkillBuildTemplates.DimStr), Is.EqualTo(43u));
            Assert.That(draft.GetAttribute(SkillBuildTemplates.DimCon), Is.EqualTo(10u));
            Assert.That(draft.AttributeUsedPoints, Is.EqualTo(53u));
            Assert.That(draft.AttributeRemaining, Is.Zero);
            Assert.That(draft.RoleTag, Is.EqualTo(1u));
            Assert.That(draft.AttributesDirty, Is.True);

            for (int i = 0; i < SkillBuildTemplates.All.Length; i++)
            {
                Assert.That(draft.ApplyTemplate(i), Is.True);
                Assert.That(draft.AttributeUsedPoints, Is.EqualTo(53u), SkillBuildTemplates.All[i].Label);
            }
        }

        /// <summary>前四套模板就是四个门派的推荐加点，用随包的真实表核对，免得表改了模板还是旧的。</summary>
        [Test]
        public void ClassTemplatesMatchTheRecommendedAllocationTable()
        {
            AttributeAutoPlanTableManager.Instance.Load(
                Path.Combine(UnityEngine.Application.streamingAssetsPath, ClientTableBootstrap.StreamingTablesFolder), useBinary: true);
            uint[] classIds = { 1u, 2u, 4u, 3u }; // 模板的排列顺序：破军、玄霄、逐风、丹心
            for (int i = 0; i < classIds.Length; i++)
            {
                var template = SkillBuildTemplates.All[i];
                var weights = new Dictionary<uint, uint>
                {
                    [SkillBuildTemplates.DimCon] = template.WeightCon,
                    [SkillBuildTemplates.DimMag] = template.WeightMag,
                    [SkillBuildTemplates.DimStr] = template.WeightStr,
                    [SkillBuildTemplates.DimAgi] = template.WeightAgi,
                };
                var plan = AttributeAutoPlanTableManager.Instance.GetByClassId(classIds[i])[0];
                for (int slot = 0; slot < plan.Dimension.Count; slot++)
                {
                    uint dimension = plan.Dimension[slot];
                    if (dimension == 0u) continue;
                    Assert.That(weights[dimension], Is.EqualTo(plan.Weight[slot]), template.Label);
                    weights[dimension] = 0u;
                }
                Assert.That(weights.Values, Is.All.EqualTo(0u), template.Label);
            }
        }

        [Test]
        public void AdjustAttributeDetectsResetRequirementAndCopyWorksFromExpiredScheme()
        {
            var loadout = new SkillLoadoutView { UnlockedSchemes = 2 };
            var s1 = new SkillLoadoutSchemeView { SchemeId = 1, AttributeTotalPoints = 40, AttributeRemaining = 10 };
            s1.AttributeAllocated[SkillBuildTemplates.DimStr] = 30;
            loadout.Schemes.Add(s1);

            var expired5 = new SkillLoadoutSchemeView { SchemeId = 5, Name = "封系旧案", RoleTag = 2, AttributeTotalPoints = 40 };
            expired5.PassiveSkillIds.Add(12001u);
            expired5.AttributeAllocated[SkillBuildTemplates.DimAgi] = 35;
            expired5.AttributeAllocated[SkillBuildTemplates.DimCon] = 5;
            loadout.Schemes.Add(expired5);

            var draft = new SkillLoadoutDraft();
            draft.Reset(loadout, 1);
            Assert.That(draft.NeedsAttributeReset, Is.False);
            Assert.That(draft.AdjustAttribute(SkillBuildTemplates.DimStr, -10), Is.True);
            Assert.That(draft.NeedsAttributeReset, Is.True);
            Assert.That(draft.AdjustAttribute(SkillBuildTemplates.DimStr, 10), Is.True);
            Assert.That(draft.NeedsAttributeReset, Is.False);

            // 从已到期只读方案 5 一键复制到方案 1 草稿
            Assert.That(draft.CopyFromScheme(loadout, 5), Is.True);
            Assert.That(draft.RoleTag, Is.EqualTo(2u));
            Assert.That(draft.Passive, Is.EqualTo(new[] { 12001u }));
            Assert.That(draft.GetAttribute(SkillBuildTemplates.DimAgi), Is.EqualTo(35u));
            Assert.That(draft.GetAttribute(SkillBuildTemplates.DimCon), Is.EqualTo(5u));
            Assert.That(draft.NeedsAttributeReset, Is.True, "力量从 30 变为 0 必须识别为需洗点");
        }

        [Test]
        public void RentPlannerMatchesServerProrateCeilAntiExploitAntiOverbuyAndStackCap()
        {
            // 默认 95:5 时间保值口径：period_days == 0 单套 60 真实灵石永久买断（永不过期、仅补新增套数差额）
            var fresh = new SkillLoadoutView { ServerNowSec = 1000UL, LightCardBonusSchemes = 0, RentUnitPriceDiamond = 60UL };
            Assert.That(fresh.IsPermanentBuyoutMode, Is.True);
            var qNew = SkillLoadoutRentPlanner.Plan(fresh, 2u, 0u);
            Assert.That(qNew.Valid, Is.True);
            Assert.That(qNew.ProrateCost, Is.Zero);
            Assert.That(qNew.RenewCost, Is.EqualTo(120UL));
            Assert.That(qNew.TotalCost, Is.EqualTo(120UL));
            Assert.That(qNew.NewExpiresAtSec, Is.Zero);
            Assert.That(qNew.NewUnlockedSchemes, Is.EqualTo(4u));
            fresh.RentUnitPriceDiamond = 0UL;
            Assert.That(SkillLoadoutRentPlanner.Plan(fresh, 2u, 0u).Valid, Is.False, "服务端没给单价 = 当前不卖");

            // 已有 2 套永久买断，扩容到 4 套只付新增 2 套差额 120 真实灵石
            var owned2 = new SkillLoadoutView { ServerNowSec = 1000UL, RentedExtraSlots = 2u, RentUnitPriceDiamond = 60UL };
            var qExpand = SkillLoadoutRentPlanner.Plan(owned2, 4u, 0u);
            Assert.That(qExpand.Valid, Is.True);
            Assert.That(qExpand.ProrateCost, Is.Zero);
            Assert.That(qExpand.TotalCost, Is.EqualTo(120UL));
            Assert.That(qExpand.NewUnlockedSchemes, Is.EqualTo(6u));

            // 永久买断不可缩减、不可重复买同套数、不可叠加多期
            Assert.That(SkillLoadoutRentPlanner.Plan(owned2, 1u, 0u).Valid, Is.False);
            Assert.That(SkillLoadoutRentPlanner.Plan(owned2, 2u, 0u).Valid, Is.False);
            var qBadPeriods = SkillLoadoutRentPlanner.Plan(owned2, 3u, 2u);
            Assert.That(qBadPeriods.Valid, Is.False);
            Assert.That(qBadPeriods.ExceedsStackCap, Is.True);

            // 轻享卡激活时最多可永久买断 3 套（防多买）；85 级满级免费 3 套时上限同步收紧至无卡 4 套 / 轻享卡 2 套
            var card = new SkillLoadoutView { ServerNowSec = 1000UL, LightCardBonusSchemes = 2u, RentUnitPriceDiamond = 60UL };
            Assert.That(SkillLoadoutRentPlanner.Plan(card, 4u, 0u).Valid, Is.False);
            Assert.That(SkillLoadoutRentPlanner.Plan(card, 3u, 0u).NewUnlockedSchemes, Is.EqualTo(7u));

            Assert.That(SkillLoadoutRentPlanner.FreeSchemesForLevel(84u), Is.EqualTo(2u));
            Assert.That(SkillLoadoutRentPlanner.FreeSchemesForLevel(85u), Is.EqualTo(3u));
            var lv85Free = new SkillLoadoutView { ServerNowSec = 1000UL, FreeSchemes = 3u, RentUnitPriceDiamond = 60UL };
            Assert.That(lv85Free.MaxRentableExtraSlots, Is.EqualTo(4u));
            Assert.That(SkillLoadoutRentPlanner.Plan(lv85Free, 5u, 0u).Valid, Is.False);
            Assert.That(SkillLoadoutRentPlanner.Plan(lv85Free, 4u, 0u).NewUnlockedSchemes, Is.EqualTo(7u));

            var lv85Card = new SkillLoadoutView { ServerNowSec = 1000UL, FreeSchemes = 3u, LightCardBonusSchemes = 2u, RentUnitPriceDiamond = 60UL };
            Assert.That(lv85Card.MaxRentableExtraSlots, Is.EqualTo(2u));
            Assert.That(SkillLoadoutRentPlanner.Plan(lv85Card, 3u, 0u).Valid, Is.False);
            var qLv85Card = SkillLoadoutRentPlanner.Plan(lv85Card, 2u, 0u);
            Assert.That(qLv85Card.Valid, Is.True);
            Assert.That(qLv85Card.TotalCost, Is.EqualTo(120UL));
            Assert.That(qLv85Card.NewUnlockedSchemes, Is.EqualTo(7u));

            // 兼容旧服下发按期租用参数（RentPeriodDays=30）时的按天补差价与 180 天堆叠上限保护
            ulong day = SkillLoadoutRentPlanner.SecondsPerDay;
            var legacyMid = new SkillLoadoutView
            {
                ServerNowSec = 1000UL,
                RentedExtraSlots = 2u,
                RentExpiresAtSec = 1000UL + 15UL * day,
                RentUnitPriceDiamond = 30UL,
                RentPeriodDays = 30u,
                RentMaxRemainingDays = 180u,
            };
            Assert.That(SkillLoadoutRentPlanner.Plan(legacyMid, 4u, 0u).ProrateCost, Is.EqualTo(30UL));
            var legacyEdge = new SkillLoadoutView
            {
                ServerNowSec = 1000UL,
                RentedExtraSlots = 1u,
                RentExpiresAtSec = 1001UL,
                RentUnitPriceDiamond = 30UL,
                RentPeriodDays = 30u,
                RentMaxRemainingDays = 180u,
            };
            Assert.That(SkillLoadoutRentPlanner.Plan(legacyEdge, 2u, 0u).ProrateCost, Is.EqualTo(1UL));
            var legacyCap = new SkillLoadoutView
            {
                ServerNowSec = 1000UL,
                RentedExtraSlots = 1u,
                RentExpiresAtSec = 1000UL + 151UL * day,
                RentUnitPriceDiamond = 30UL,
                RentPeriodDays = 30u,
                RentMaxRemainingDays = 180u,
            };
            Assert.That(SkillLoadoutRentPlanner.Plan(legacyCap, 1u, 1u).ExceedsStackCap, Is.True);

            // 名称合规校验
            Assert.That(SkillLoadoutRentPlanner.ValidateDraftName("清怪爆发", out _), Is.True);
            Assert.That(SkillLoadoutRentPlanner.ValidateDraftName("一二三四五六七八九十甲乙丙", out _), Is.False);
            Assert.That(SkillLoadoutRentPlanner.ValidateDraftName("   ", out _), Is.False);
            Assert.That(SkillLoadoutRentPlanner.ValidateDraftName("<b>富文本</b>", out _), Is.False);
            Assert.That(SkillLoadoutRentPlanner.ValidateDraftName("官方GM", out _), Is.False);
        }

        private static SkillEntryState Entry(uint id, uint kind, uint group) =>
            new SkillEntryState { Id = id, Rank = 1, Definition = new SkillDefinition { id = id, abilityKind = kind, exclusiveGroup = group } };
    }
}
