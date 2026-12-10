using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 战斗技能面板纯逻辑:分组只看快照的 skill_table_ids 与 runtime_skills,
    /// 能否施放只认服务端回填的 skill_block_reasons,原因码到文案的映射不落空。
    /// </summary>
    public sealed class BattleSkillPanelLogicTests
    {
        private static readonly Dictionary<uint, SkillDefinition> Definitions = new()
        {
            [10001u] = new SkillDefinition { id = 10001u, type = "active", category = "attack", actionTags = 1u },
            [10002u] = new SkillDefinition { id = 10002u, type = "active", category = "obstacle" },
            [10003u] = new SkillDefinition { id = 10003u, type = "active", category = "support" },
            [13005u] = new SkillDefinition { id = 13005u, type = "passive" },
        };

        private static SkillDefinition Find(uint skillId) => Definitions.TryGetValue(skillId, out var definition) ? definition : null;

        [Test]
        public void BuildEntries_GroupsActivesAndListsRuntimeOnlySkillsAsReadOnly()
        {
            var actor = new BattleActorState { ActorId = 1001ul };
            actor.SkillTableIds.AddRange(new[] { 10003u, 10002u, 10001u, 10004u, 10001u });
            actor.RuntimeSkills.AddRange(new[] { 13006u, 10002u, 13005u }); // 10002 已在可施放列表里,不重复列为只读
            actor.SkillBlockReasons[10002u] = eBattleSkillBlockReason.BattleSkillBlockSealedActive;

            var entries = BattleSkillPanelLogic.BuildEntries(actor, Find);

            Assert.That(entries.Select(e => e.SkillId), Is.EqualTo(new[] { 10001u, 10004u, 10002u, 10003u, 13005u, 13006u }));
            Assert.That(entries.Select(e => e.Group), Is.EqualTo(new[]
            {
                BattleSkillPanelLogic.Group.Attack,
                BattleSkillPanelLogic.Group.Attack, // 查不到展示元数据的主动技能归攻击组
                BattleSkillPanelLogic.Group.Obstacle,
                BattleSkillPanelLogic.Group.Support,
                BattleSkillPanelLogic.Group.Passive,
                BattleSkillPanelLogic.Group.Passive,
            }));
            Assert.That(entries.Select(e => e.Castable), Is.EqualTo(new[] { true, true, false, true, false, false }));
            Assert.That(entries[2].BlockReason, Is.EqualTo(eBattleSkillBlockReason.BattleSkillBlockSealedActive));
            Assert.That(BattleSkillPanelLogic.BuildEntries(null, Find), Is.Empty);
        }

        [Test]
        public void BlockReasonText_ShowsServerReasonAndFallsBackForUnknownCodes()
        {
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockNone, 0u), Is.Empty);
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockMana, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0312)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockCooldown, 2u),
                Is.EqualTo(UiText.Format(UiTextIds.UI_BATTLE_0311, 2u)));
            // 旧技能按 cooldown_id 分组共享冷却,本技能自己的键上可能没有回合数
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockCooldown, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_GUILD_0095)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0306)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0519)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText((eBattleSkillBlockReason)99, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0521)));

            foreach (eBattleSkillBlockReason reason in Enum.GetValues(typeof(eBattleSkillBlockReason)))
            {
                if (reason == eBattleSkillBlockReason.BattleSkillBlockNone) continue;
                Assert.That(BattleSkillPanelLogic.BlockReasonText(reason, 1u), Is.Not.Empty, reason.ToString());
            }
        }

        [Test]
        public void IsRuleBan_OnlyForPrepBansAndNoControlRules()
        {
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockBanned), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockMana), Is.False);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockNone), Is.False);
        }
    }
}
