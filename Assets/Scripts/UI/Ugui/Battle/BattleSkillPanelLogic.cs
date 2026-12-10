using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Skills;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 战斗技能面板的分组与禁用原因(纯逻辑,不建对象,EditMode 直接测)。
    /// 能不能放只认服务端按提交校验同一条判定链回填的 skill_block_reasons(服务端仓
    /// docs/design/battle-skill-cast-verdict.md),客户端不再自己推断耗蓝、封印、受控,两边不会各说各话。
    /// </summary>
    public static class BattleSkillPanelLogic
    {
        /// <summary>面板分组,按枚举值从上到下排列。</summary>
        public enum Group
        {
            Attack = 0,
            Obstacle = 1,
            Support = 2,
            /// <summary>被动、条件追击、开场技能:只读展示说明,不可施放。</summary>
            Passive = 3,
        }

        public readonly struct Entry
        {
            public Entry(uint skillId, Group group, eBattleSkillBlockReason blockReason)
            {
                SkillId = skillId;
                Group = group;
                BlockReason = blockReason;
            }

            public uint SkillId { get; }
            public Group Group { get; }
            public eBattleSkillBlockReason BlockReason { get; }
            public bool Castable => Group != Group.Passive && BlockReason == eBattleSkillBlockReason.BattleSkillBlockNone;
        }

        /// <summary>
        /// 可施放列表 skill_table_ids 按展示分类归入攻击 / 障碍 / 辅助;本局生效却不在可施放列表里的配置技能
        /// (runtime_skills 多出来的被动、条件追击、开场)归入只读组。组内按技能 id 排序。
        /// </summary>
        public static List<Entry> BuildEntries(BattleActorState actor, Func<uint, SkillDefinition> findPresentation)
        {
            var entries = new List<Entry>();
            if (actor == null) return entries;
            var listed = new HashSet<uint>();
            foreach (var skillId in actor.SkillTableIds)
            {
                if (!listed.Add(skillId)) continue;
                actor.SkillBlockReasons.TryGetValue(skillId, out var reason);
                entries.Add(new Entry(skillId, ActiveGroupOf(findPresentation?.Invoke(skillId)), reason));
            }
            foreach (var skillId in actor.RuntimeSkills)
            {
                if (listed.Add(skillId))
                    entries.Add(new Entry(skillId, Group.Passive, eBattleSkillBlockReason.BattleSkillBlockNone));
            }
            entries.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group) : a.SkillId.CompareTo(b.SkillId));
            return entries;
        }

        private static Group ActiveGroupOf(SkillDefinition definition) =>
            definition?.IsObstacle == true ? Group.Obstacle : definition?.IsSupport == true ? Group.Support : Group.Attack;

        public static string GroupTitle(Group group) => group switch
        {
            Group.Obstacle => UiText.Get(UiTextIds.UI_BATTLE_0176),
            Group.Support => UiText.Get(UiTextIds.GAME_BATTLE_0167),
            Group.Passive => UiText.Get(UiTextIds.UI_BATTLE_0310),
            _ => UiText.Get(UiTextIds.UI_PET_0157),
        };

        /// <summary>
        /// 禁用原因短文案。冷却显示快照里的剩余回合;旧技能按 cooldown_id 分组共享冷却,
        /// 本技能自己的键可能没有回合数,这时只写「冷却中」。未知原因按不可施放显示。
        /// </summary>
        public static string BlockReasonText(eBattleSkillBlockReason reason, uint cooldownRounds) => reason switch
        {
            eBattleSkillBlockReason.BattleSkillBlockNone => string.Empty,
            eBattleSkillBlockReason.BattleSkillBlockActionLocked => UiText.Get(UiTextIds.UI_BATTLE_0313),
            eBattleSkillBlockReason.BattleSkillBlockSealedActive => UiText.Get(UiTextIds.UI_BATTLE_0314),
            eBattleSkillBlockReason.BattleSkillBlockSealedPhysical => UiText.Get(UiTextIds.UI_BATTLE_0316),
            eBattleSkillBlockReason.BattleSkillBlockSealedMagic => UiText.Get(UiTextIds.UI_BATTLE_0315),
            eBattleSkillBlockReason.BattleSkillBlockSilenced => UiText.Get(UiTextIds.UI_BATTLE_0515),
            eBattleSkillBlockReason.BattleSkillBlockMana => UiText.Get(UiTextIds.UI_BATTLE_0312),
            eBattleSkillBlockReason.BattleSkillBlockHealth => UiText.Get(UiTextIds.UI_BATTLE_0516),
            eBattleSkillBlockReason.BattleSkillBlockCooldown => cooldownRounds > 0u
                ? UiText.Format(UiTextIds.UI_BATTLE_0311, cooldownRounds)
                : UiText.Get(UiTextIds.UI_GUILD_0095),
            eBattleSkillBlockReason.BattleSkillBlockUsesExhausted => UiText.Get(UiTextIds.UI_BATTLE_0517),
            eBattleSkillBlockReason.BattleSkillBlockCharging => UiText.Get(UiTextIds.UI_BATTLE_0518),
            eBattleSkillBlockReason.BattleSkillBlockBanned => UiText.Get(UiTextIds.UI_BATTLE_0305),
            eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl => UiText.Get(UiTextIds.UI_BATTLE_0519),
            eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl => UiText.Get(UiTextIds.UI_BATTLE_0306),
            eBattleSkillBlockReason.BattleSkillBlockNoTarget => UiText.Get(UiTextIds.UI_BATTLE_0520),
            _ => UiText.Get(UiTextIds.UI_BATTLE_0521),
        };

        /// <summary>战前禁招与规则禁控:技能图标盖禁用戳,也不标「上回合」。</summary>
        public static bool IsRuleBan(eBattleSkillBlockReason reason) =>
            reason == eBattleSkillBlockReason.BattleSkillBlockBanned ||
            reason == eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl ||
            reason == eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl;
    }
}
