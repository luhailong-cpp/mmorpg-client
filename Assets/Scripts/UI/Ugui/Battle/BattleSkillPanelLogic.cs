using System;
using System.Collections.Generic;
using System.Text;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Skills;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>目标选择阶段的来源操作类型，用于取消时精确回退到上一层。</summary>
    public enum BattleCancelActionOrigin
    {
        None = 0,
        Attack = 1,
        Skill = 2,
        Item = 3,
        Capture = 4,
        RecallPet = 5,
    }

    /// <summary>取消目标选择后应回退的界面层级。</summary>
    public enum BattleCancelReturnLayer
    {
        CommandRing = 0,
        SkillPanel = 1,
        ItemPanel = 2,
    }

    /// <summary>技能详情卡的当前施放状态档位（决定状态胶囊底色与文字色）。</summary>
    public enum BattleSkillDetailStatusSeverity
    {
        Ready = 0,
        Cooldown = 1,
        Blocked = 2,
        Passive = 3,
    }

    /// <summary>选目标态下技能详情卡应避让的可选目标阵营方向（永远停靠在非目标侧，零遮挡可选单位）。</summary>
    public enum BattleSkillDetailTargetSide
    {
        None = 0,
        Enemy = 1,
        Ally = 2,
        Both = 3,
    }

    /// <summary>战斗技能详情卡的不可变纯展示快照，脱离 UnityEngine 以便 EditMode 直接断言。</summary>
    public sealed class BattleSkillDetailSnapshot
    {
        public uint SkillId { get; }
        public string Name { get; }
        public string CategoryBadge { get; }
        public string StatusBadge { get; }
        public BattleSkillDetailStatusSeverity StatusSeverity { get; }
        public string ManaCostValue { get; }
        public string CooldownValue { get; }
        public string TargetValue { get; }
        public string Description { get; }
        public string ActionHint { get; }
        public bool IsCastable { get; }
        public bool IsPassive { get; }
        public bool IsRuleBan { get; }
        public bool IsSeasonal { get; }
        public bool IsLastUsed { get; }

        public BattleSkillDetailSnapshot(
            uint skillId,
            string name,
            string categoryBadge,
            string statusBadge,
            BattleSkillDetailStatusSeverity statusSeverity,
            string manaCostValue,
            string cooldownValue,
            string targetValue,
            string description,
            string actionHint,
            bool isCastable,
            bool isPassive,
            bool isRuleBan,
            bool isSeasonal,
            bool isLastUsed)
        {
            SkillId = skillId;
            Name = name ?? string.Empty;
            CategoryBadge = categoryBadge ?? string.Empty;
            StatusBadge = statusBadge ?? string.Empty;
            StatusSeverity = statusSeverity;
            ManaCostValue = manaCostValue ?? string.Empty;
            CooldownValue = cooldownValue ?? string.Empty;
            TargetValue = targetValue ?? string.Empty;
            Description = description ?? string.Empty;
            ActionHint = actionHint ?? string.Empty;
            IsCastable = isCastable;
            IsPassive = isPassive;
            IsRuleBan = isRuleBan;
            IsSeasonal = isSeasonal;
            IsLastUsed = isLastUsed;
        }
    }

    /// <summary>
    /// 战斗技能面板的分组、禁用原因、详情投影与取消回退层级(纯逻辑,不建对象,EditMode 直接测)。
    /// 能不能放只认服务端按提交校验同一条判定链回填的 skill_block_reasons(服务端仓
    /// docs/design/battle-skill-cast-verdict.md),客户端不再自己推断耗蓝、封印、受控,两边不会各说各话。
    /// </summary>
    public static class BattleSkillPanelLogic
    {
        /// <summary>取消选目标时返回上一层：施法回技能列表、用道具回道具列表，其余回命令环。</summary>
        public static BattleCancelReturnLayer ResolveCancelReturnLayer(BattleCancelActionOrigin origin) => origin switch
        {
            BattleCancelActionOrigin.Skill => BattleCancelReturnLayer.SkillPanel,
            BattleCancelActionOrigin.Item => BattleCancelReturnLayer.ItemPanel,
            _ => BattleCancelReturnLayer.CommandRing,
        };

        /// <summary>判定技能在选目标阶段可点击的阵营侧，供详情卡自动停靠到对侧且零遮挡任意可选单位。</summary>
        public static BattleSkillDetailTargetSide ResolveTargetSide(uint skillId, SkillDefinition definition, SkillTable tableRow = null)
        {
            if (skillId == TurnPlan.MirrorCopySkillId) return BattleSkillDetailTargetSide.Enemy;
            string team = definition?.targetTeam;
            if (string.IsNullOrEmpty(team) && tableRow != null)
            {
                team = tableRow.TargetTeam switch
                {
                    1u => "enemy",
                    2u => "ally",
                    3u => "self",
                    _ => string.Empty,
                };
            }
            if (string.Equals(team, "enemy", StringComparison.OrdinalIgnoreCase))
                return BattleSkillDetailTargetSide.Enemy;
            if (string.Equals(team, "ally", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(team, "self", StringComparison.OrdinalIgnoreCase))
                return BattleSkillDetailTargetSide.Ally;
            return BattleSkillDetailTargetSide.Both;
        }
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

        /// <summary>点中禁用技能时的完整提示语（复用服务端判定码，与 OnSkillPicked 保持单口径）。</summary>
        public static string BlockHintText(eBattleSkillBlockReason reason, uint cooldownRounds) => reason switch
        {
            eBattleSkillBlockReason.BattleSkillBlockNone => string.Empty,
            eBattleSkillBlockReason.BattleSkillBlockBanned => UiText.Get(UiTextIds.GAME_BATTLE_0054),
            eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl => UiText.Get(UiTextIds.UI_BATTLE_0249),
            _ => BlockReasonText(reason, cooldownRounds),
        };

        /// <summary>
        /// 组装战斗技能详情卡的纯展示快照：
        /// 仅做快照/元数据格式化，不自行裁决能否施放（是否可施放仍唯一采信服务端 skill_block_reasons）。
        /// </summary>
        public static BattleSkillDetailSnapshot BuildSkillDetail(
            BattleActorState actor,
            uint skillId,
            SkillDefinition definition,
            SkillTable tableRow,
            bool isPassiveEntry,
            eBattleSkillBlockReason blockReason,
            bool isLastUsed,
            bool isSeasonal,
            bool inTargetMode)
        {
            bool isPassive = isPassiveEntry || (definition?.IsPassive == true);
            bool isRuleBan = !isPassive && IsRuleBan(blockReason);
            bool isCastable = !isPassive && blockReason == eBattleSkillBlockReason.BattleSkillBlockNone;
            uint remainingCooldown = 0u;
            if (actor != null) actor.SkillCooldownRounds.TryGetValue(skillId, out remainingCooldown);
            bool isMirrorCopy = skillId == TurnPlan.MirrorCopySkillId;

            string name = !string.IsNullOrWhiteSpace(definition?.name)
                ? definition.name
                : !string.IsNullOrWhiteSpace(tableRow?.Name)
                    ? tableRow.Name
                    : UiText.Format(UiTextIds.GAME_BATTLE_0169, skillId);

            Group group = isPassive ? Group.Passive : ActiveGroupOf(definition);
            string categoryBadge = isPassive
                ? (definition?.CategoryLabel ?? UiText.Get(UiTextIds.UI_ATTRIBUTE_0065))
                : $"{UiText.Get(UiTextIds.UI_SKILLS_0050)} · {GroupTitle(group)}";
            if (isSeasonal)
                categoryBadge = $"{categoryBadge} · {UiText.Get(UiTextIds.UI_SKILLS_0352)}";

            BattleSkillDetailStatusSeverity severity;
            string statusBadge;
            if (isPassive)
            {
                severity = BattleSkillDetailStatusSeverity.Passive;
                statusBadge = UiText.Get(UiTextIds.UI_BATTLE_0310);
            }
            else if (!isCastable)
            {
                severity = blockReason == eBattleSkillBlockReason.BattleSkillBlockCooldown
                    ? BattleSkillDetailStatusSeverity.Cooldown
                    : BattleSkillDetailStatusSeverity.Blocked;
                statusBadge = BlockReasonText(blockReason, remainingCooldown);
            }
            else
            {
                severity = BattleSkillDetailStatusSeverity.Ready;
                statusBadge = isLastUsed && !isRuleBan
                    ? $"{UiText.Get(UiTextIds.UI_BATTLE_0307)} · {UiText.Get(UiTextIds.UI_BATTLE_0308)}"
                    : UiText.Get(UiTextIds.UI_BATTLE_0308);
            }

            // 1. 法力消耗（百分比 + 按当前最大法力估算的消耗值，遵循 catalog.json 向上取整规则）
            double manaPct = definition != null && definition.manaPercent > 0.0
                ? definition.manaPercent
                : (tableRow != null && tableRow.ManaPercent > 0.0 ? tableRow.ManaPercent : 0.0);
            string manaCostValue;
            if (isPassive || manaPct <= 0.0)
            {
                manaCostValue = UiText.Get(UiTextIds.UI_PET_0167);
            }
            else
            {
                string pctLabel = UiText.Format(UiTextIds.UI_PET_0168, manaPct * 100.0);
                if (actor != null && actor.MaxMana > 0UL)
                {
                    ulong estMana = (ulong)Math.Max(1.0, Math.Ceiling(actor.MaxMana * manaPct));
                    manaCostValue = $"{pctLabel} ({estMana})";
                }
                else
                {
                    manaCostValue = pctLabel;
                }
            }

            // 2. 冷却回合（基础冷却 + 若正在冷却则标出剩余回合）
            uint baseCooldown = definition != null && definition.cooldownRounds > 0u
                ? definition.cooldownRounds
                : (tableRow?.CooldownRounds ?? 0u);
            string cooldownValue;
            if (remainingCooldown > 0u)
            {
                string remainText = UiText.Format(UiTextIds.UI_BATTLE_0311, remainingCooldown);
                cooldownValue = baseCooldown > 0u
                    ? $"{UiText.Format(UiTextIds.UI_BATTLE_0272, baseCooldown)} / {remainText}"
                    : remainText;
            }
            else if (baseCooldown > 0u)
            {
                cooldownValue = UiText.Format(UiTextIds.UI_BATTLE_0272, baseCooldown);
            }
            else
            {
                cooldownValue = UiText.Get(UiTextIds.GAME_BATTLE_0175);
            }

            // 3. 作用目标与目标数（宠物配置技能优先读取 pet_max_targets）
            bool isPet = actor?.ActorType == eBattleActorType.BattleActorTypePet;
            string teamLabel = isMirrorCopy
                ? UiText.Get(UiTextIds.UI_SKILLS_0054)
                : definition != null
                    ? definition.TargetLabel
                    : (isPassive ? UiText.Get(UiTextIds.UI_SKILLS_0052) : "—");
            bool isSelfTarget = isPassive ||
                string.Equals(definition?.targetTeam, "self", StringComparison.OrdinalIgnoreCase);
            uint maxTargets = 0u;
            if (!isPassive && !isSelfTarget)
            {
                if (isPet && tableRow != null && tableRow.BattleModel == 1u && tableRow.PetMaxTargets > 0u)
                    maxTargets = tableRow.PetMaxTargets;
                else if (definition != null && definition.maxTargets > 0u)
                    maxTargets = definition.maxTargets;
                else if (tableRow != null && tableRow.MaxTargets > 0u)
                    maxTargets = tableRow.MaxTargets;
            }
            string targetValue = maxTargets > 0u
                ? $"{teamLabel} · {UiText.Format(UiTextIds.UI_GAMEPLAY_1011, maxTargets)}"
                : teamLabel;

            // 4. 完整效果说明（正文 + 副目标策略 / 玄镜首领限制 / 宠物限招 / 禁用原因补充）
            var descBuilder = new StringBuilder(160);
            string rawDesc = !string.IsNullOrWhiteSpace(definition?.description)
                ? definition.description.Trim()
                : (!string.IsNullOrWhiteSpace(tableRow?.Description) ? tableRow.Description.Trim() : string.Empty);
            if (!string.IsNullOrEmpty(rawDesc))
                descBuilder.Append(rawDesc);
            else
                descBuilder.Append(isPassive ? UiText.Get(UiTextIds.UI_BATTLE_0310) : UiText.Get(UiTextIds.UI_BATTLE_0308));

            string secondaryLabel = definition?.SecondaryTargetLabel;
            if (!string.IsNullOrEmpty(secondaryLabel))
                descBuilder.Append('\n').Append(secondaryLabel);
            if (isMirrorCopy)
                descBuilder.Append('\n').Append(UiText.Get(UiTextIds.UI_BATTLE_0289));
            if (isPet && !isPassive)
                descBuilder.Append('\n').Append(UiText.Get(UiTextIds.UI_BATTLE_0177));
            if (!isPassive && !isCastable)
            {
                string blockHint = BlockHintText(blockReason, remainingCooldown);
                if (!string.IsNullOrEmpty(blockHint))
                    descBuilder.Append('\n').Append(blockHint);
            }

            // 5. 底部操作指引
            string actionHint;
            if (inTargetMode)
            {
                if (isMirrorCopy) actionHint = UiText.Get(UiTextIds.UI_BATTLE_0251);
                else if (isSelfTarget) actionHint = UiText.Format(UiTextIds.UI_BATTLE_0252, name);
                else actionHint = UiText.Format(UiTextIds.UI_BATTLE_0253, name);
            }
            else if (isPassive)
            {
                actionHint = UiText.Get(UiTextIds.UI_BATTLE_0310);
            }
            else if (!isCastable)
            {
                actionHint = BlockHintText(blockReason, remainingCooldown);
            }
            else
            {
                actionHint = UiText.Get(UiTextIds.UI_BATTLE_0308);
            }

            return new BattleSkillDetailSnapshot(
                skillId,
                name,
                categoryBadge,
                statusBadge,
                severity,
                manaCostValue,
                cooldownValue,
                targetValue,
                descBuilder.ToString(),
                actionHint,
                isCastable,
                isPassive,
                isRuleBan,
                isSeasonal,
                !isPassive && !isRuleBan && isLastUsed);
        }
    }
}
