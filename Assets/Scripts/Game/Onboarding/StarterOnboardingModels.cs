using System;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Onboarding
{
    /// <summary>新手非阻塞情景弱引导当前激活阶段（纯权威状态推导，无锁屏步骤表）。</summary>
    public enum StarterStage
    {
        None = 0,
        EnterFirstBossTrial = 1,
        BattleDualCommandCharacter = 2,
        BattleDualCommandPet = 3,
        BattleQuickParry = 4,
        ClaimMaterialQuota = 5,
        ClaimStarterMission = 6,
        SecondTrialForWeapon = 7,
        CraftFirstWeapon = 8,
        EquipFirstWeapon = 9,
    }

    /// <summary>客户端按角色隔离记住的轻量瞬态气泡已读位（权威毕业仍由服务端装备/材料/任务快照决定）。</summary>
    [Flags]
    public enum StarterDismissBits : uint
    {
        None = 0u,
        BattleDualCommandDone = 1u << 0,
        BattleQuickParryDone = 1u << 1,
        CityGuideDismissed = 1u << 2,
        GraduationToastShown = 1u << 3,
    }

    /// <summary>8 条一次性路牌任务（Mission 18..25）的一键前往目标类型。</summary>
    public enum MissionNavigationKind
    {
        None = 0,
        OpenBossTrialNormal = 1,
        OpenTrialJournalWildBoss = 2,
        OpenWorldMapHabitat = 3,
        OpenMissionClaim = 4,
    }

    /// <summary>路牌任务一键直达的不可变路由意图。</summary>
    public readonly struct MissionNavigationTarget : IEquatable<MissionNavigationTarget>
    {
        public MissionNavigationKind Kind { get; }
        public uint Scope { get; }
        public uint MissionId { get; }
        public uint BossTrialKind { get; }
        public uint JournalEntryId { get; }
        public uint SceneConfigId { get; }

        public bool IsValid => Kind != MissionNavigationKind.None;

        public MissionNavigationTarget(
            MissionNavigationKind kind,
            uint scope,
            uint missionId,
            uint bossTrialKind = 0u,
            uint journalEntryId = 0u,
            uint sceneConfigId = 0u)
        {
            Kind = kind;
            Scope = scope;
            MissionId = missionId;
            BossTrialKind = bossTrialKind;
            JournalEntryId = journalEntryId;
            SceneConfigId = sceneConfigId;
        }

        public bool Equals(MissionNavigationTarget other)
            => Kind == other.Kind
               && Scope == other.Scope
               && MissionId == other.MissionId
               && BossTrialKind == other.BossTrialKind
               && JournalEntryId == other.JournalEntryId
               && SceneConfigId == other.SceneConfigId;

        public override bool Equals(object obj) => obj is MissionNavigationTarget other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Kind;
                hash = (hash * 397) ^ (int)Scope;
                hash = (hash * 397) ^ (int)MissionId;
                hash = (hash * 397) ^ (int)BossTrialKind;
                hash = (hash * 397) ^ (int)JournalEntryId;
                hash = (hash * 397) ^ (int)SceneConfigId;
                return hash;
            }
        }
    }

    /// <summary>由战斗表现层单向导出的只读回合上下文快照（Actor/事件不可变消息边界，不泄漏可变引用）。</summary>
    public readonly struct StarterBattleContext
    {
        public bool InPlayableBattle { get; }
        public ulong BattleId { get; }
        public uint RoundIndex { get; }
        public bool WaitingAction { get; }
        public bool IsAuto { get; }
        public bool SubPanelBlocking { get; }
        public bool HasControlledPet { get; }
        public bool ActingIsPet { get; }
        public bool CharacterSubmitted { get; }
        public bool PetSubmitted { get; }
        public bool QuickParryVisible { get; }

        public StarterBattleContext(
            bool inPlayableBattle,
            ulong battleId,
            uint roundIndex,
            bool waitingAction,
            bool isAuto,
            bool subPanelBlocking,
            bool hasControlledPet,
            bool actingIsPet,
            bool characterSubmitted,
            bool petSubmitted,
            bool quickParryVisible)
        {
            InPlayableBattle = inPlayableBattle;
            BattleId = battleId;
            RoundIndex = roundIndex;
            WaitingAction = waitingAction;
            IsAuto = isAuto;
            SubPanelBlocking = subPanelBlocking;
            HasControlledPet = hasControlledPet;
            ActingIsPet = actingIsPet;
            CharacterSubmitted = characterSubmitted;
            PetSubmitted = petSubmitted;
            QuickParryVisible = quickParryVisible;
        }
    }

    /// <summary>单次纯函数评估输出的不可变引导决策。</summary>
    public readonly struct StarterOnboardingDecision
    {
        public StarterStage Stage { get; }
        public bool IsGraduated { get; }
        public bool ShouldAutoAcceptStarterMission { get; }
        public bool ShouldAutoTrackStarterMission { get; }
        public StarterDismissBitsNewlyCompleted NewlyCompletedBits { get; }
        public string PromptText { get; }
        public string ActionLabel { get; }
        public ulong TargetItemId { get; }
        public uint TargetRecipeConfigId { get; }

        public bool HasVisiblePrompt => Stage != StarterStage.None && !string.IsNullOrEmpty(PromptText);
        public bool IsBattlePrompt =>
            Stage == StarterStage.BattleDualCommandCharacter ||
            Stage == StarterStage.BattleDualCommandPet ||
            Stage == StarterStage.BattleQuickParry;

        public StarterOnboardingDecision(
            StarterStage stage,
            bool isGraduated,
            bool shouldAutoAcceptStarterMission,
            bool shouldAutoTrackStarterMission,
            StarterDismissBitsNewlyCompleted newlyCompletedBits,
            string promptText,
            string actionLabel,
            ulong targetItemId = 0ul,
            uint targetRecipeConfigId = 0u)
        {
            Stage = stage;
            IsGraduated = isGraduated;
            ShouldAutoAcceptStarterMission = shouldAutoAcceptStarterMission;
            ShouldAutoTrackStarterMission = shouldAutoTrackStarterMission;
            NewlyCompletedBits = newlyCompletedBits;
            PromptText = promptText ?? string.Empty;
            ActionLabel = actionLabel ?? string.Empty;
            TargetItemId = targetItemId;
            TargetRecipeConfigId = targetRecipeConfigId;
        }
    }

    /// <summary>当帧自然达成的战斗引导完成位（供协调器持久化，避免同一步重复弹出）。</summary>
    public readonly struct StarterDismissBitsNewlyCompleted
    {
        public StarterDismissBits Bits { get; }
        public bool HasAny => Bits != StarterDismissBits.None;

        public StarterDismissBitsNewlyCompleted(StarterDismissBits bits) => Bits = bits;
    }

    /// <summary>
    /// 新手四步非阻塞情景弱引导与 8 任务路牌跳转的纯 C# 规格/状态推导模型（零 UnityEngine 依赖）。
    /// 采用规格模式（Specification）+ 状态推导模式替代传统锁屏脚本：每帧从服务端权威快照纯函数计算下一步，
    /// 天然兼容跳步、断线重连、换机登录与微信/抖音小游戏 DeepLink 分享冷启动礼让。
    /// </summary>
    public static class StarterOnboardingModels
    {
        public const uint PlayerMissionScope = 0u;
        public const uint StarterMissionId = 18u;
        public const uint FourArraysMissionId = 19u;
        public const uint ThreeWildBossesMissionId = 20u;
        public const uint LevelMission10Id = 21u;
        public const uint LevelMission30Id = 22u;
        public const uint LevelMission60Id = 23u;
        public const uint LevelMission85Id = 24u;
        public const uint WildPetHuntMissionId = 25u;

        public const uint CraftingMaterialConfigId = 3001u;
        public const uint WeaponEquipKind = 11u;
        public const uint MinFormalEquipKind = 11u;
        public const uint MaxFormalEquipKind = 16u;
        public const uint DefaultStarterWeaponMaterialCost = 20u;
        public const uint GraduationLifetimeEarnedThreshold = 40u;

        /// <summary>装备栏（bag_type = 2）是否已穿戴任意正式八部位装备（11..16）。</summary>
        public static bool HasWornFormalEquipment(BagInfo equipmentBag)
        {
            if (equipmentBag?.Items == null) return false;
            for (int i = 0; i < equipmentBag.Items.Count; i++)
            {
                var item = equipmentBag.Items[i];
                if (item != null && item.ItemId != 0ul && item.Count > 0u &&
                    item.EquipKind >= MinFormalEquipKind && item.EquipKind <= MaxFormalEquipKind)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>从人物背包（bag_type = 0）查找已铸造但尚未穿戴的 V1 正式武器实例。</summary>
        public static bool TryFindUnequippedFormalWeapon(BagInfo characterBag, out BagItemInfo weapon)
        {
            weapon = null;
            if (characterBag?.Items == null) return false;
            for (int i = 0; i < characterBag.Items.Count; i++)
            {
                var item = characterBag.Items[i];
                if (item == null || item.ItemId == 0ul || item.Count == 0u) continue;
                if (item.EquipKind != WeaponEquipKind || item.EquipProfile == 0u) continue;
                if (weapon == null || item.EquipLevel < weapon.EquipLevel ||
                    (item.EquipLevel == weapon.EquipLevel && item.ConfigId < weapon.ConfigId))
                {
                    weapon = item;
                }
            }
            return weapon != null;
        }

        /// <summary>统计人物背包中打造材料（3001）的总持有量（绑定 + 可交易）。</summary>
        public static ulong CountOwnedCraftingMaterials(BagInfo characterBag)
        {
            if (characterBag?.Items == null) return 0ul;
            ulong total = 0ul;
            for (int i = 0; i < characterBag.Items.Count; i++)
            {
                var item = characterBag.Items[i];
                if (item != null && item.ConfigId == CraftingMaterialConfigId && item.Count > 0u)
                    total += item.Count;
            }
            return total;
        }

        /// <summary>从打造规则快照解析最低等级正式武器的配方 ID 与所需打造材料份数。</summary>
        public static uint ResolveStarterWeaponRecipe(
            GetEquipmentCraftRulesResponse craftRules,
            out uint requiredMaterialCount)
        {
            requiredMaterialCount = DefaultStarterWeaponMaterialCost;
            if (craftRules == null || (craftRules.ErrorMessage != null && craftRules.ErrorMessage.Id != 0u))
                return 0u;

            EquipmentCraftRecipe best = null;
            for (int i = 0; i < craftRules.Recipes.Count; i++)
            {
                var recipe = craftRules.Recipes[i];
                var product = recipe?.Product;
                if (product == null || product.ConfigId == 0u || product.EquipKind != WeaponEquipKind || product.EquipProfile == 0u)
                    continue;
                if (best == null ||
                    product.EquipLevel < best.Product.EquipLevel ||
                    (product.EquipLevel == best.Product.EquipLevel && product.ConfigId < best.Product.ConfigId))
                {
                    best = recipe;
                }
            }

            if (best == null) return 0u;
            if (best.MaterialCount > 0u)
                requiredMaterialCount = best.MaterialCount;
            return best.Product.ConfigId;
        }

        /// <summary>查找指定个人任务。</summary>
        public static PlayerMissionInfo FindPlayerMission(GetMissionListResponse missions, uint missionId)
        {
            if (missions?.Missions == null) return null;
            for (int i = 0; i < missions.Missions.Count; i++)
            {
                var m = missions.Missions[i];
                if (m != null && m.Scope == PlayerMissionScope && m.MissionId == missionId)
                    return m;
            }
            return null;
        }

        /// <summary>任务进度是否已越过新手首环（19/20/22..25 任一已达可领或已完成）。</summary>
        public static bool HasProgressedBeyondStarterMissions(GetMissionListResponse missions)
        {
            if (missions?.Missions == null) return false;
            for (int i = 0; i < missions.Missions.Count; i++)
            {
                var m = missions.Missions[i];
                if (m == null || m.Scope != PlayerMissionScope) continue;
                if (m.MissionId == StarterMissionId || m.MissionId == LevelMission10Id) continue;
                if (m.Status == PlayerMissionStatus.PlayerMissionCompleted ||
                    m.Status == PlayerMissionStatus.PlayerMissionClaimable)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>是否为从未接取、未完成过任何任务的纯新角色，且首环 18 号可合法接取。</summary>
        public static bool CanAutoAcceptFirstStepsMission(GetMissionListResponse missions)
        {
            if (missions?.Missions == null || missions.Missions.Count == 0) return false;
            PlayerMissionInfo firstSteps = null;
            for (int i = 0; i < missions.Missions.Count; i++)
            {
                var m = missions.Missions[i];
                if (m == null) continue;
                if (m.Status != PlayerMissionStatus.PlayerMissionNotAccepted)
                    return false;
                if (m.Scope == PlayerMissionScope && m.MissionId == StarterMissionId)
                    firstSteps = m;
            }
            return firstSteps != null && firstSteps.CanAccept;
        }

        /// <summary>将 8 个路牌任务（18..25）解析为具体的一键直达路由意图。</summary>
        public static bool TryResolveMissionNavigation(PlayerMissionInfo mission, out MissionNavigationTarget target)
        {
            target = default;
            if (mission == null || mission.Scope != PlayerMissionScope) return false;

            if (mission.Status == PlayerMissionStatus.PlayerMissionClaimable && mission.CanClaim)
            {
                target = new MissionNavigationTarget(MissionNavigationKind.OpenMissionClaim, mission.Scope, mission.MissionId);
                return true;
            }

            if (mission.Status != PlayerMissionStatus.PlayerMissionActive)
                return false;

            switch (mission.MissionId)
            {
                case StarterMissionId:
                case LevelMission10Id:
                case LevelMission30Id:
                case LevelMission60Id:
                case LevelMission85Id:
                    target = new MissionNavigationTarget(
                        MissionNavigationKind.OpenBossTrialNormal,
                        mission.Scope,
                        mission.MissionId,
                        bossTrialKind: 1u);
                    return true;

                case FourArraysMissionId:
                {
                    uint condId = FirstUncompletedConditionId(mission);
                    uint bossKind = condId switch
                    {
                        31u => 1u,
                        32u => 2u,
                        33u => 3u,
                        34u => 4u,
                        _ => 1u,
                    };
                    target = new MissionNavigationTarget(
                        MissionNavigationKind.OpenBossTrialNormal,
                        mission.Scope,
                        mission.MissionId,
                        bossTrialKind: bossKind);
                    return true;
                }

                case ThreeWildBossesMissionId:
                {
                    uint condId = FirstUncompletedConditionId(mission);
                    uint entryId = condId switch
                    {
                        35u => 401u,
                        36u => 402u,
                        37u => 403u,
                        _ => 401u,
                    };
                    target = new MissionNavigationTarget(
                        MissionNavigationKind.OpenTrialJournalWildBoss,
                        mission.Scope,
                        mission.MissionId,
                        journalEntryId: entryId);
                    return true;
                }

                case WildPetHuntMissionId:
                {
                    uint condId = FirstUncompletedConditionId(mission);
                    uint sceneId = condId switch
                    {
                        42u => 9000u,
                        43u => 30u,
                        44u => 34u,
                        _ => 9000u,
                    };
                    target = new MissionNavigationTarget(
                        MissionNavigationKind.OpenWorldMapHabitat,
                        mission.Scope,
                        mission.MissionId,
                        sceneConfigId: sceneId);
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>主评估入口：输入权威快照与只读上下文，输出当前新手引导决策（纯函数、无副作用）。</summary>
        public static StarterOnboardingDecision Evaluate(
            bool sessionReady,
            bool hasPendingDeepLink,
            bool cityModalOpen,
            int trackedMissionCount,
            GetMissionListResponse missions,
            BagInfo equipmentBag,
            BagInfo characterBag,
            global::EquipmentMaterialRewardSnapshot materialReward,
            GetEquipmentCraftRulesResponse craftRules,
            StarterBattleContext battle,
            StarterDismissBits dismissBits,
            bool sawQuickParryThisRound = false)
        {
            if (!sessionReady)
                return default;

            bool graduated = HasWornFormalEquipment(equipmentBag)
                || (materialReward != null && (materialReward.WeeklyPhaseActive || materialReward.LifetimeEarned >= GraduationLifetimeEarnedThreshold))
                || HasProgressedBeyondStarterMissions(missions);

            if (graduated)
            {
                return new StarterOnboardingDecision(
                    StarterStage.None,
                    isGraduated: true,
                    shouldAutoAcceptStarterMission: false,
                    shouldAutoTrackStarterMission: false,
                    default,
                    string.Empty,
                    string.Empty);
            }

            // 权威快照尚未拉齐前绝不盲弹引导，杜绝老号进城首帧误闪新手条。
            bool coreSnapshotsReady = equipmentBag != null && missions != null && materialReward != null;

            StarterDismissBits newlyCompleted = StarterDismissBits.None;
            if (battle.InPlayableBattle)
            {
                if (battle.RoundIndex == 1u &&
                    (dismissBits & StarterDismissBits.BattleDualCommandDone) == 0u &&
                    battle.CharacterSubmitted &&
                    (!battle.HasControlledPet || battle.PetSubmitted))
                {
                    newlyCompleted |= StarterDismissBits.BattleDualCommandDone;
                }
                else if (battle.RoundIndex > 1u &&
                         (dismissBits & StarterDismissBits.BattleDualCommandDone) == 0u)
                {
                    newlyCompleted |= StarterDismissBits.BattleDualCommandDone;
                }

                if ((dismissBits & StarterDismissBits.BattleQuickParryDone) == 0u &&
                    sawQuickParryThisRound &&
                    !battle.QuickParryVisible &&
                    (battle.CharacterSubmitted || battle.PetSubmitted))
                {
                    newlyCompleted |= StarterDismissBits.BattleQuickParryDone;
                }
            }

            StarterDismissBits effectiveBits = dismissBits | newlyCompleted;
            var newlyWrapped = new StarterDismissBitsNewlyCompleted(newlyCompleted);

            // 局内战斗弱引导（仅首套早期阶段生效，且打开技能/道具面板时自动避让）
            if (battle.InPlayableBattle)
            {
                bool starterEligibleInBattle = materialReward == null
                    ? (missions != null && !HasProgressedBeyondStarterMissions(missions))
                    : (!materialReward.WeeklyPhaseActive && materialReward.LifetimeEarned < DefaultStarterWeaponMaterialCost);

                if (!starterEligibleInBattle || !battle.WaitingAction || battle.IsAuto || battle.SubPanelBlocking)
                {
                    return new StarterOnboardingDecision(
                        StarterStage.None,
                        isGraduated: false,
                        shouldAutoAcceptStarterMission: false,
                        shouldAutoTrackStarterMission: false,
                        newlyWrapped,
                        string.Empty,
                        string.Empty);
                }

                if (battle.QuickParryVisible && (effectiveBits & StarterDismissBits.BattleQuickParryDone) == 0u)
                {
                    return new StarterOnboardingDecision(
                        StarterStage.BattleQuickParry,
                        isGraduated: false,
                        shouldAutoAcceptStarterMission: false,
                        shouldAutoTrackStarterMission: false,
                        newlyWrapped,
                        UiText.Get(UiTextIds.GAME_ONBOARD_STEP3_QUICK_PARRY),
                        UiText.Get(UiTextIds.GAME_ONBOARD_BTN_GOT_IT));
                }

                if (battle.RoundIndex == 1u && (effectiveBits & StarterDismissBits.BattleDualCommandDone) == 0u)
                {
                    if (battle.ActingIsPet && !battle.PetSubmitted)
                    {
                        return new StarterOnboardingDecision(
                            StarterStage.BattleDualCommandPet,
                            isGraduated: false,
                            shouldAutoAcceptStarterMission: false,
                            shouldAutoTrackStarterMission: false,
                            newlyWrapped,
                            UiText.Get(UiTextIds.GAME_ONBOARD_STEP2_PET_CMD),
                            UiText.Get(UiTextIds.GAME_ONBOARD_BTN_GOT_IT));
                    }

                    if (!battle.ActingIsPet && !battle.CharacterSubmitted)
                    {
                        return new StarterOnboardingDecision(
                            StarterStage.BattleDualCommandCharacter,
                            isGraduated: false,
                            shouldAutoAcceptStarterMission: false,
                            shouldAutoTrackStarterMission: false,
                            newlyWrapped,
                            UiText.Get(UiTextIds.GAME_ONBOARD_STEP2_CHAR_CMD),
                            UiText.Get(UiTextIds.GAME_ONBOARD_BTN_GOT_IT));
                    }
                }

                return new StarterOnboardingDecision(
                    StarterStage.None,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: false,
                    shouldAutoTrackStarterMission: false,
                    newlyWrapped,
                    string.Empty,
                    string.Empty);
            }

            // 主城侧：首先计算首环自动接取与自动追踪（无 DeepLink 抢焦点时）
            bool autoAccept = !hasPendingDeepLink && CanAutoAcceptFirstStepsMission(missions);
            var firstSteps = FindPlayerMission(missions, StarterMissionId);
            bool autoTrack = trackedMissionCount == 0 && firstSteps != null &&
                (firstSteps.Status == PlayerMissionStatus.PlayerMissionActive ||
                 firstSteps.Status == PlayerMissionStatus.PlayerMissionClaimable);

            if (!coreSnapshotsReady || characterBag == null || hasPendingDeepLink || cityModalOpen ||
                (effectiveBits & StarterDismissBits.CityGuideDismissed) != 0u)
            {
                return new StarterOnboardingDecision(
                    StarterStage.None,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    string.Empty,
                    string.Empty);
            }

            // Step 4D：背包里已有打造好的正式武器，一键穿戴即毕业
            if (TryFindUnequippedFormalWeapon(characterBag, out var readyWeapon))
            {
                string weaponName = string.IsNullOrWhiteSpace(readyWeapon.Name)
                    ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0131)
                    : readyWeapon.Name;
                return new StarterOnboardingDecision(
                    StarterStage.EquipFirstWeapon,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    UiText.Format(UiTextIds.GAME_ONBOARD_STEP4_EQUIP_WEAPON_FMT, weaponName),
                    UiText.Get(UiTextIds.GAME_ONBOARD_BTN_EQUIP_NOW),
                    targetItemId: readyWeapon.ItemId);
            }

            uint weaponRecipeId = ResolveStarterWeaponRecipe(craftRules, out uint requiredCraftCount);
            ulong ownedCraftCount = CountOwnedCraftingMaterials(characterBag);

            // Step 4C：打造材料已攒够首把 1 级武器
            if (ownedCraftCount >= requiredCraftCount)
            {
                return new StarterOnboardingDecision(
                    StarterStage.CraftFirstWeapon,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    UiText.Get(UiTextIds.GAME_ONBOARD_STEP4_CRAFT_WEAPON),
                    UiText.Get(UiTextIds.GAME_ONBOARD_BTN_CRAFT_WEAPON),
                    targetRecipeConfigId: weaponRecipeId);
            }

            // Step 4A：有待自选领取的材料额度
            if (materialReward.Available && materialReward.CanClaim && materialReward.BatchUnits > 0u)
            {
                ulong units = materialReward.AvailableUnits > 0ul ? materialReward.AvailableUnits : materialReward.BatchUnits;
                return new StarterOnboardingDecision(
                    StarterStage.ClaimMaterialQuota,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    UiText.Format(UiTextIds.GAME_ONBOARD_STEP4_CLAIM_MAT_FMT, units),
                    UiText.Get(UiTextIds.GAME_ONBOARD_BTN_CLAIM_MAT));
            }

            // Step 4（支线顺手领奖）：首环「初试身手」已达可领
            if (firstSteps != null && firstSteps.Status == PlayerMissionStatus.PlayerMissionClaimable && firstSteps.CanClaim)
            {
                return new StarterOnboardingDecision(
                    StarterStage.ClaimStarterMission,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    UiText.Get(UiTextIds.GAME_ONBOARD_STEP4_CLAIM_MISSION),
                    UiText.Get(UiTextIds.GAME_ONBOARD_BTN_CLAIM_MISSION));
            }

            // Step 4B：已打赢过首场（已有部分材料或累计产出 > 0），还差 1 场试炼凑齐首把武器
            if (ownedCraftCount > 0ul || materialReward.LifetimeEarned > 0u)
            {
                return new StarterOnboardingDecision(
                    StarterStage.SecondTrialForWeapon,
                    isGraduated: false,
                    shouldAutoAcceptStarterMission: autoAccept,
                    shouldAutoTrackStarterMission: autoTrack,
                    newlyWrapped,
                    UiText.Format(UiTextIds.GAME_ONBOARD_STEP4_NEED_MORE_FMT, ownedCraftCount, requiredCraftCount),
                    UiText.Get(UiTextIds.GAME_ONBOARD_BTN_NEXT_TRIAL));
            }

            // Step 1：纯新号首次进城，引路前往首场首领试炼
            return new StarterOnboardingDecision(
                StarterStage.EnterFirstBossTrial,
                isGraduated: false,
                shouldAutoAcceptStarterMission: autoAccept,
                shouldAutoTrackStarterMission: autoTrack,
                newlyWrapped,
                UiText.Get(UiTextIds.GAME_ONBOARD_STEP1_TRIAL),
                UiText.Get(UiTextIds.GAME_ONBOARD_BTN_GO_TRIAL));
        }

        private static uint FirstUncompletedConditionId(PlayerMissionInfo mission)
        {
            if (mission?.Objectives == null || mission.Objectives.Count == 0) return 0u;
            MissionObjectiveInfo best = null;
            for (int i = 0; i < mission.Objectives.Count; i++)
            {
                var goal = mission.Objectives[i];
                if (goal == null || goal.Completed) continue;
                if (best == null || goal.ObjectiveIndex < best.ObjectiveIndex)
                    best = goal;
            }
            return best?.ConditionId ?? mission.Objectives[0]?.ConditionId ?? 0u;
        }
    }
}
