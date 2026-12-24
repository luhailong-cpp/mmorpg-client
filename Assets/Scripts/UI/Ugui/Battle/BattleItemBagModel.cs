using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.Table;

namespace MmorpgClient.UI.Ugui.Battle
{
    public enum BattleItemCategory
    {
        All = 0,
        HealHp = 1,
        HealMp = 2,
        Dual = 3,
    }

    public enum BattleAllyRoleKind
    {
        SelfHero = 0,
        AllyPet = 1,
        TeammateHero = 2,
    }

    /// <summary>不可变的战斗道具展示条目（纯 C# 推导快照，不持有表行引用）。</summary>
    public sealed class BattleItemViewEntry
    {
        public uint ItemTableId;
        public ulong Count;
        public BattleItemCategory Category;
        public ulong HealHp;
        public ulong HealMp;
        public string DisplayName;
        public string CategoryTag;
        public string EffectSummary;
        public string Description;
        public string IconResourcePath;
    }

    /// <summary>不可变的友方可用道具目标快照（覆盖己方角色、己方灵宠、队友角色与队友灵宠）。</summary>
    public sealed class BattleAllyTargetEntry
    {
        public ulong ActorId;
        public eBattleActorType ActorType;
        public BattleAllyRoleKind RoleKind;
        public bool IsSelf;
        public bool IsPet;
        public string DisplayName;
        public string RoleTag;
        public ulong Health;
        public ulong MaxHealth;
        public ulong Mana;
        public ulong MaxMana;
        public float HealthRatio;
        public float ManaRatio;
    }

    /// <summary>
    /// 战斗道具背包纯 C# 推导模型（零 UnityEngine 依赖，与服务端 TurnBattleEngine::CheckItemUse 同口径）：
    /// - 仅纳入 BattleStateS2C.SelfItems 中 count &gt; 0、ItemTable.BattleUsable != 0 且至少回血或回蓝的消耗品；
    /// - 友方目标严格限定同队存活未逃跑单位（包含自己、队友角色、自己灵宠与队友灵宠），绝不包含敌方；
    /// - 表行只按 id 现查现用，绝不缓存 ItemTable 引用。
    /// </summary>
    public static class BattleItemBagModel
    {
        /// <summary>与服务端 turn_battle_constants.h kMaxItemUsesPerBattlePvp 保持一致。</summary>
        public const uint MaxItemUsesPerBattlePvp = 5u;

        public const string TargetTeamAlly = "ally";
        public const string DefaultHpIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_10_jinchuangdan";
        public const string DefaultMpIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_11_ningqilu";
        public const string DefaultHpMidIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_huoxuedan";
        public const string DefaultMpMidIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_qingxinlu";
        public const string DefaultDualIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_peiyuandan";
        public const string DefaultHpHighIconPath = BattleItemBagPanel.ArtRoot + "/Icons/icon_item_huichunwan";

        public static BattleItemCategory Classify(ulong healHp, ulong healMp)
        {
            if (healHp > 0UL && healMp > 0UL) return BattleItemCategory.Dual;
            if (healHp > 0UL) return BattleItemCategory.HealHp;
            if (healMp > 0UL) return BattleItemCategory.HealMp;
            return BattleItemCategory.All;
        }

        public static bool IsBattleUsableRow(ItemTable row)
            => row != null && row.BattleUsable != 0u && (row.BattleHealHp > 0UL || row.BattleHealMp > 0UL);

        public static List<BattleItemViewEntry> BuildUsableItems(
            BattleStateS2C state,
            Func<uint, ItemTable> findItem,
            BattleItemCategory filter = BattleItemCategory.All)
        {
            var result = new List<BattleItemViewEntry>();
            if (state == null || state.SelfItems == null || state.SelfItems.Count == 0) return result;
            var lookup = findItem ?? ItemTableManager.Instance.FindById;

            var merged = new Dictionary<uint, ulong>();
            for (int i = 0; i < state.SelfItems.Count; i++)
            {
                var entry = state.SelfItems[i];
                if (entry == null || entry.ItemTableId == 0u || entry.Count == 0UL) continue;
                var row = lookup(entry.ItemTableId);
                if (!IsBattleUsableRow(row)) continue;
                merged.TryGetValue(entry.ItemTableId, out ulong prev);
                merged[entry.ItemTableId] = prev + entry.Count;
            }

            var ids = new List<uint>(merged.Keys);
            ids.Sort();
            for (int i = 0; i < ids.Count; i++)
            {
                uint id = ids[i];
                var row = lookup(id);
                if (!IsBattleUsableRow(row)) continue;
                var category = Classify(row.BattleHealHp, row.BattleHealMp);
                if (filter != BattleItemCategory.All && category != filter) continue;

                result.Add(new BattleItemViewEntry
                {
                    ItemTableId = id,
                    Count = merged[id],
                    Category = category,
                    HealHp = row.BattleHealHp,
                    HealMp = row.BattleHealMp,
                    DisplayName = ResolveItemName(id, row, category),
                    CategoryTag = ResolveCategoryTag(category),
                    EffectSummary = FormatEffectSummary(row.BattleHealHp, row.BattleHealMp),
                    Description = ResolveItemDescription(row, category),
                    IconResourcePath = ResolveIconPath(id, row, category),
                });
            }
            return result;
        }

        public static int CountAllUsableItemKinds(BattleStateS2C state, Func<uint, ItemTable> findItem)
            => BuildUsableItems(state, findItem, BattleItemCategory.All).Count;

        /// <summary>
        /// 构造本回合可选友方目标列表：仅同队存活且未逃跑单位（自己角色、自己灵宠、队友角色、队友灵宠）。
        /// 排序规则：本人角色置顶，本人出战灵宠紧随其后，其余队友角色与队友灵宠依次排列。
        /// </summary>
        public static List<BattleAllyTargetEntry> BuildAllyTargets(
            BattleStateS2C state,
            ulong myId,
            uint myTeam,
            Func<ulong, string> resolveName)
        {
            var list = new List<BattleAllyTargetEntry>();
            if (state == null || state.Actors == null) return list;

            var candidates = new List<(int Priority, ulong ActorId, BattleActorState Actor)>();
            for (int i = 0; i < state.Actors.Count; i++)
            {
                var actor = state.Actors[i];
                if (actor == null || actor.IsDead || actor.Fled || actor.TeamIndex != myTeam) continue;
                int priority;
                if (actor.ActorId == myId && myId != 0UL)
                    priority = 0;
                else if (actor.ActorType == eBattleActorType.BattleActorTypePet && actor.OwnerPlayerId == myId && myId != 0UL)
                    priority = 1;
                else if (actor.ActorType == eBattleActorType.BattleActorTypePlayer)
                    priority = 2;
                else if (actor.ActorType == eBattleActorType.BattleActorTypePet)
                    priority = 3;
                else
                    priority = 4;
                candidates.Add((priority, actor.ActorId, actor));
            }

            candidates.Sort((a, b) =>
            {
                int p = a.Priority.CompareTo(b.Priority);
                return p != 0 ? p : a.ActorId.CompareTo(b.ActorId);
            });

            for (int i = 0; i < candidates.Count; i++)
            {
                var actor = candidates[i].Actor;
                bool isSelf = actor.ActorId == myId && myId != 0UL;
                bool isPet = actor.ActorType == eBattleActorType.BattleActorTypePet;
                BattleAllyRoleKind roleKind = isPet
                    ? BattleAllyRoleKind.AllyPet
                    : isSelf ? BattleAllyRoleKind.SelfHero : BattleAllyRoleKind.TeammateHero;

                ulong hp = actor.Attributes?.Health ?? 0UL;
                ulong maxHp = actor.MaxHealth > 0UL ? actor.MaxHealth : hp;
                ulong mp = actor.Attributes?.Mana ?? 0UL;
                ulong maxMp = actor.MaxMana > 0UL ? actor.MaxMana : mp;

                list.Add(new BattleAllyTargetEntry
                {
                    ActorId = actor.ActorId,
                    ActorType = actor.ActorType,
                    RoleKind = roleKind,
                    IsSelf = isSelf,
                    IsPet = isPet,
                    DisplayName = resolveName != null ? resolveName(actor.ActorId) : actor.Name ?? string.Empty,
                    RoleTag = ResolveRoleTag(roleKind),
                    Health = hp,
                    MaxHealth = maxHp,
                    Mana = mp,
                    MaxMana = maxMp,
                    HealthRatio = maxHp > 0UL ? Clamp01((float)hp / maxHp) : 0f,
                    ManaRatio = maxMp > 0UL ? Clamp01((float)mp / maxMp) : 0f,
                });
            }
            return list;
        }

        public static uint ResolveSelectedItemId(IReadOnlyList<BattleItemViewEntry> items, uint previousItemId)
        {
            if (items == null || items.Count == 0) return 0u;
            if (previousItemId != 0u)
            {
                for (int i = 0; i < items.Count; i++)
                    if (items[i].ItemTableId == previousItemId) return previousItemId;
            }
            return items[0].ItemTableId;
        }

        public static ulong ResolveSelectedTargetId(IReadOnlyList<BattleAllyTargetEntry> targets, ulong previousTargetId, ulong myId)
        {
            if (targets == null || targets.Count == 0) return 0UL;
            if (previousTargetId != 0UL)
            {
                for (int i = 0; i < targets.Count; i++)
                    if (targets[i].ActorId == previousTargetId) return previousTargetId;
            }
            if (myId != 0UL)
            {
                for (int i = 0; i < targets.Count; i++)
                    if (targets[i].ActorId == myId) return myId;
            }
            return targets[0].ActorId;
        }

        public static uint RemainingPvpUses(uint usedInBattle)
            => usedInBattle >= MaxItemUsesPerBattlePvp ? 0u : MaxItemUsesPerBattlePvp - usedInBattle;

        public static string FormatUseLimitPill(bool isPve, uint usedInBattle)
            => isPve
                ? UiText.Get(UiTextIds.UI_BATTLE_0546)
                : UiText.Format(UiTextIds.UI_BATTLE_0547, RemainingPvpUses(usedInBattle), MaxItemUsesPerBattlePvp);

        public static string ResolveItemDisplayName(uint itemTableId, Func<uint, ItemTable> findItem = null)
        {
            var row = (findItem ?? ItemTableManager.Instance.FindById)(itemTableId);
            if (row == null) return UiText.Format(UiTextIds.GAME_BATTLE_0169, itemTableId);
            return ResolveItemName(itemTableId, row, Classify(row.BattleHealHp, row.BattleHealMp));
        }

        public static string ResolveItemName(uint itemTableId, ItemTable row, BattleItemCategory category)
        {
            if (row != null && !string.IsNullOrWhiteSpace(row.Name))
                return UiText.ResolveServerText(row.Name);
            return category switch
            {
                BattleItemCategory.HealHp => UiText.Get(UiTextIds.UI_BATTLE_0570),
                BattleItemCategory.HealMp => UiText.Get(UiTextIds.UI_BATTLE_0571),
                BattleItemCategory.Dual => UiText.Get(UiTextIds.UI_BATTLE_0572),
                _ => UiText.Format(UiTextIds.GAME_BATTLE_0169, itemTableId),
            };
        }

        public static string ResolveItemDescription(ItemTable row, BattleItemCategory category)
        {
            if (row != null && !string.IsNullOrWhiteSpace(row.Description))
                return UiText.ResolveServerText(row.Description);
            return category switch
            {
                BattleItemCategory.HealHp => UiText.Get(UiTextIds.UI_BATTLE_0573),
                BattleItemCategory.HealMp => UiText.Get(UiTextIds.UI_BATTLE_0574),
                BattleItemCategory.Dual => UiText.Get(UiTextIds.UI_BATTLE_0575),
                _ => string.Empty,
            };
        }

        public static string ResolveCategoryTag(BattleItemCategory category) => category switch
        {
            BattleItemCategory.HealHp => UiText.Get(UiTextIds.UI_BATTLE_0552),
            BattleItemCategory.HealMp => UiText.Get(UiTextIds.UI_BATTLE_0553),
            BattleItemCategory.Dual => UiText.Get(UiTextIds.UI_BATTLE_0554),
            _ => UiText.Get(UiTextIds.UI_GAMEPLAY_0971),
        };

        public static string FormatEffectSummary(ulong healHp, ulong healMp)
        {
            if (healHp > 0UL && healMp > 0UL)
                return UiText.Format(UiTextIds.UI_BATTLE_0555, healHp) + " / " + UiText.Format(UiTextIds.UI_BATTLE_0556, healMp);
            if (healHp > 0UL) return UiText.Format(UiTextIds.UI_BATTLE_0555, healHp);
            if (healMp > 0UL) return UiText.Format(UiTextIds.UI_BATTLE_0556, healMp);
            return string.Empty;
        }

        public static string ResolveRoleTag(BattleAllyRoleKind kind) => kind switch
        {
            BattleAllyRoleKind.SelfHero => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0129),
            BattleAllyRoleKind.AllyPet => UiText.Get(UiTextIds.GAME_BATTLE_0168),
            _ => UiText.Get(UiTextIds.UI_BATTLE_0561),
        };

        public static string ResolveIconPath(uint itemTableId, ItemTable row, BattleItemCategory category)
        {
            if (row != null && !string.IsNullOrWhiteSpace(row.IconKey))
                return row.IconKey.Trim();
            return category switch
            {
                BattleItemCategory.Dual => DefaultDualIconPath,
                BattleItemCategory.HealMp => row != null && row.BattleHealMp >= 200UL ? DefaultMpMidIconPath : DefaultMpIconPath,
                BattleItemCategory.HealHp => row != null && row.BattleHealHp >= 800UL
                    ? DefaultHpHighIconPath
                    : row != null && row.BattleHealHp >= 500UL ? DefaultHpMidIconPath : DefaultHpIconPath,
                _ => itemTableId == 11u ? DefaultMpIconPath : DefaultHpIconPath,
            };
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
