using System.IO;
using MmorpgClient.Game.Onboarding;
using MmorpgClient.Localization;
using MmorpgClient.Table;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 新手四步非阻塞情景弱引导与 8 条路牌任务一键直达纯 C# 确定性单元测试。
    /// 零 Unity 宿主对象依赖，支持 Unity EditMode Runner 与离线 Roslyn/.NET 反射测试双通道执行。
    /// </summary>
    public sealed class StarterOnboardingTests
    {
        private static readonly TableRowOverlay TableText = new TableRowOverlay();
        private string _localizationDir;

        [SetUp]
        public void SetUp()
        {
            _localizationDir = FindStreamingLocalizationDir();
            UiText.ResetForTests(disableAutoProbe: false);
            byte[] zhBytes = File.ReadAllBytes(
                Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            UiText.LoadPackBytes(zhBytes);
        }

        [TearDown]
        public void TearDown()
        {
            TableText.Restore();
            UiText.ResetForTests(disableAutoProbe: false);
        }

        [Test]
        public void AllOnboardingLocalizationEntriesResolveCleanlyInZhCnAndEn()
        {
            uint[] ids =
            {
                UiTextIds.GAME_ONBOARD_TAG,
                UiTextIds.GAME_ONBOARD_STEP1_TRIAL,
                UiTextIds.GAME_ONBOARD_BTN_GO_TRIAL,
                UiTextIds.GAME_ONBOARD_STEP2_CHAR_CMD,
                UiTextIds.GAME_ONBOARD_STEP2_PET_CMD,
                UiTextIds.GAME_ONBOARD_STEP3_QUICK_PARRY,
                UiTextIds.GAME_ONBOARD_BTN_GOT_IT,
                UiTextIds.GAME_ONBOARD_STEP4_CLAIM_MISSION,
                UiTextIds.GAME_ONBOARD_BTN_CLAIM_MISSION,
                UiTextIds.GAME_ONBOARD_STEP4_CLAIM_MAT_FMT,
                UiTextIds.GAME_ONBOARD_BTN_CLAIM_MAT,
                UiTextIds.GAME_ONBOARD_STEP4_NEED_MORE_FMT,
                UiTextIds.GAME_ONBOARD_BTN_NEXT_TRIAL,
                UiTextIds.GAME_ONBOARD_STEP4_CRAFT_WEAPON,
                UiTextIds.GAME_ONBOARD_BTN_CRAFT_WEAPON,
                UiTextIds.GAME_ONBOARD_STEP4_EQUIP_WEAPON_FMT,
                UiTextIds.GAME_ONBOARD_BTN_EQUIP_NOW,
                UiTextIds.GAME_ONBOARD_GRADUATED_TOAST,
                UiTextIds.GAME_ONBOARD_BTN_FILL_ALL_CRAFT,
                UiTextIds.GAME_ONBOARD_BTN_ROADSIGN_GO,
                UiTextIds.GAME_ONBOARD_PREP_RECOMMEND_TAG,
            };

            foreach (string lang in new[] { UiLanguageCatalog.ZhCn, UiLanguageCatalog.En })
            {
                byte[] pack = File.ReadAllBytes(
                    Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(lang)));
                UiText.LoadPackBytes(pack);
                foreach (uint id in ids)
                {
                    string value = UiText.Get(id);
                    Assert.That(value, Is.Not.Null.And.Not.Empty, $"Missing text for {id} in {lang}");
                    Assert.That(value.StartsWith("#"), Is.False, $"Unresolved placeholder {value} in {lang}");
                }
            }
        }

        [Test]
        public void BrandNewPlayerAutoAcceptsStarterMissionAndEntersStep1Trial()
        {
            var missions = FreshMissionsAllNotAccepted();
            var equipBag = EmptyBag(2u);
            var charBag = EmptyBag(0u);
            var matReward = StarterMaterialSnapshot(lifetimeEarned: 0u, batchUnits: 0u, canClaim: false);

            var decision = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: false,
                cityModalOpen: false,
                trackedMissionCount: 0,
                missions: missions,
                equipmentBag: equipBag,
                characterBag: charBag,
                materialReward: matReward,
                craftRules: StarterCraftRules(),
                battle: default,
                dismissBits: StarterDismissBits.None);

            Assert.That(decision.IsGraduated, Is.False);
            Assert.That(decision.ShouldAutoAcceptStarterMission, Is.True);
            Assert.That(decision.ShouldAutoTrackStarterMission, Is.False);
            Assert.That(decision.Stage, Is.EqualTo(StarterStage.EnterFirstBossTrial));
            Assert.That(decision.PromptText, Is.EqualTo(UiText.Get(UiTextIds.GAME_ONBOARD_STEP1_TRIAL)));
            Assert.That(decision.ActionLabel, Is.EqualTo(UiText.Get(UiTextIds.GAME_ONBOARD_BTN_GO_TRIAL)));

            // 接取成功后自动加入任务追踪，且不再重复自动接取
            missions.Missions[0].Status = PlayerMissionStatus.PlayerMissionActive;
            missions.Missions[0].CanAccept = false;
            var afterAccept = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: false,
                cityModalOpen: false,
                trackedMissionCount: 0,
                missions: missions,
                equipmentBag: equipBag,
                characterBag: charBag,
                materialReward: matReward,
                craftRules: StarterCraftRules(),
                battle: default,
                dismissBits: StarterDismissBits.None);

            Assert.That(afterAccept.ShouldAutoAcceptStarterMission, Is.False);
            Assert.That(afterAccept.ShouldAutoTrackStarterMission, Is.True);
            Assert.That(afterAccept.Stage, Is.EqualTo(StarterStage.EnterFirstBossTrial));
        }

        [Test]
        public void PendingDeepLinkOrOpenModalSuppressesCityPromptAndAutoAccept()
        {
            var missions = FreshMissionsAllNotAccepted();
            var equipBag = EmptyBag(2u);
            var charBag = EmptyBag(0u);
            var matReward = StarterMaterialSnapshot(lifetimeEarned: 0u, batchUnits: 0u, canClaim: false);

            var deepLinkDecision = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: true,
                cityModalOpen: false,
                trackedMissionCount: 0,
                missions: missions,
                equipmentBag: equipBag,
                characterBag: charBag,
                materialReward: matReward,
                craftRules: null,
                battle: default,
                dismissBits: StarterDismissBits.None);

            Assert.That(deepLinkDecision.ShouldAutoAcceptStarterMission, Is.False);
            Assert.That(deepLinkDecision.Stage, Is.EqualTo(StarterStage.None));
            Assert.That(deepLinkDecision.HasVisiblePrompt, Is.False);

            var modalDecision = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: false,
                cityModalOpen: true,
                trackedMissionCount: 1,
                missions: missions,
                equipmentBag: equipBag,
                characterBag: charBag,
                materialReward: matReward,
                craftRules: null,
                battle: default,
                dismissBits: StarterDismissBits.None);

            Assert.That(modalDecision.Stage, Is.EqualTo(StarterStage.None));
            Assert.That(modalDecision.HasVisiblePrompt, Is.False);
        }

        [Test]
        public void MissingSnapshotsFailClosedAndVeteransGraduateImmediatelyOnNewDevice()
        {
            // 快照尚未到齐：Fail-Closed 绝不误闪新手条
            var loadingDecision = StarterOnboardingModels.Evaluate(
                sessionReady: true,
                hasPendingDeepLink: false,
                cityModalOpen: false,
                trackedMissionCount: 0,
                missions: FreshMissionsAllNotAccepted(),
                equipmentBag: null,
                characterBag: EmptyBag(0u),
                materialReward: StarterMaterialSnapshot(0u, 0u, false),
                craftRules: null,
                battle: default,
                dismissBits: StarterDismissBits.None);
            Assert.That(loadingDecision.Stage, Is.EqualTo(StarterStage.None));

            // 毕业判据 1：装备栏已穿戴任意正式部位（11..16）
            var wornBag = EmptyBag(2u);
            wornBag.Items.Add(new BagItemInfo { ItemId = 5001ul, ConfigId = 1101u, Count = 1u, EquipKind = 11u, EquipProfile = 1u });
            var wornDecision = StarterOnboardingModels.Evaluate(
                true, false, false, 0, FreshMissionsAllNotAccepted(), wornBag, EmptyBag(0u),
                StarterMaterialSnapshot(0u, 0u, false), null, default, StarterDismissBits.None);
            Assert.That(wornDecision.IsGraduated, Is.True);
            Assert.That(wornDecision.Stage, Is.EqualTo(StarterStage.None));

            // 毕业判据 2：已进入周常软上限期或累计材料 >= 40
            var quotaVeteran = StarterOnboardingModels.Evaluate(
                true, false, false, 0, FreshMissionsAllNotAccepted(), EmptyBag(2u), EmptyBag(0u),
                StarterMaterialSnapshot(lifetimeEarned: 40u, batchUnits: 0u, canClaim: false), null, default, StarterDismissBits.None);
            Assert.That(quotaVeteran.IsGraduated, Is.True);

            // 毕业判据 3：后续路牌任务（如 19 四阵识途）已达可领或已完成
            var progressedMissions = FreshMissionsAllNotAccepted();
            progressedMissions.Missions[1].Status = PlayerMissionStatus.PlayerMissionCompleted;
            var missionVeteran = StarterOnboardingModels.Evaluate(
                true, false, false, 0, progressedMissions, EmptyBag(2u), EmptyBag(0u),
                StarterMaterialSnapshot(0u, 0u, false), null, default, StarterDismissBits.None);
            Assert.That(missionVeteran.IsGraduated, Is.True);
        }

        [Test]
        public void BattleRound1DualCommandAndQuickParryTelegraphProgressDeterministically()
        {
            var missions = FreshMissionsAllNotAccepted();
            missions.Missions[0].Status = PlayerMissionStatus.PlayerMissionActive;
            var equipBag = EmptyBag(2u);
            var charBag = EmptyBag(0u);
            var matReward = StarterMaterialSnapshot(0u, 0u, false);

            // 1. 第 1 回合：先为角色下令
            var round1Char = new StarterBattleContext(
                inPlayableBattle: true, battleId: 8801ul, roundIndex: 1u,
                waitingAction: true, isAuto: false, subPanelBlocking: false,
                hasControlledPet: true, actingIsPet: false,
                characterSubmitted: false, petSubmitted: false, quickParryVisible: false);
            var dChar = StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, round1Char, StarterDismissBits.None);
            Assert.That(dChar.Stage, Is.EqualTo(StarterStage.BattleDualCommandCharacter));
            Assert.That(dChar.IsBattlePrompt, Is.True);

            // 打开法术子面板时自动避让，不压技能列表
            var subPanelOpen = new StarterBattleContext(
                true, 8801ul, 1u, true, false, subPanelBlocking: true,
                true, false, false, false, false);
            Assert.That(StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, subPanelOpen, StarterDismissBits.None).Stage,
                Is.EqualTo(StarterStage.None));

            // 2. 角色已提交，切到灵宠下令
            var round1Pet = new StarterBattleContext(
                true, 8801ul, 1u, true, false, false,
                hasControlledPet: true, actingIsPet: true,
                characterSubmitted: true, petSubmitted: false, quickParryVisible: false);
            var dPet = StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, round1Pet, StarterDismissBits.None);
            Assert.That(dPet.Stage, Is.EqualTo(StarterStage.BattleDualCommandPet));

            // 3. 人宠双指令全部提交：自然标记 BattleDualCommandDone
            var round1Done = new StarterBattleContext(
                true, 8801ul, 1u, false, false, false,
                hasControlledPet: true, actingIsPet: true,
                characterSubmitted: true, petSubmitted: true, quickParryVisible: false);
            var dDone = StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, round1Done, StarterDismissBits.None);
            Assert.That(dDone.NewlyCompletedBits.Bits & StarterDismissBits.BattleDualCommandDone,
                Is.EqualTo(StarterDismissBits.BattleDualCommandDone));

            // 4. 第 2 回合首领蓄力重劈点名：一键化劲防御按钮亮起时触发 Step 3
            var bits = dDone.NewlyCompletedBits.Bits;
            var round2Parry = new StarterBattleContext(
                true, 8801ul, 2u, true, false, false,
                hasControlledPet: true, actingIsPet: false,
                characterSubmitted: false, petSubmitted: false, quickParryVisible: true);
            var dParry = StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, round2Parry, bits);
            Assert.That(dParry.Stage, Is.EqualTo(StarterStage.BattleQuickParry));

            // 5. 玩家点击一键化劲防御后（按钮收起且已提交）：自然标记 BattleQuickParryDone
            var round2Parried = new StarterBattleContext(
                true, 8801ul, 2u, true, false, false,
                hasControlledPet: true, actingIsPet: true,
                characterSubmitted: true, petSubmitted: false, quickParryVisible: false);
            var dParried = StarterOnboardingModels.Evaluate(
                true, false, true, 1, missions, equipBag, charBag, matReward, null, round2Parried,
                bits, sawQuickParryThisRound: true);
            Assert.That(dParried.NewlyCompletedBits.Bits & StarterDismissBits.BattleQuickParryDone,
                Is.EqualTo(StarterDismissBits.BattleQuickParryDone));
        }

        [Test]
        public void Step4MaterialClaimCraftAndEquipFirstWeaponClosesFullStarterLoop()
        {
            var missions = FreshMissionsAllNotAccepted();
            missions.Missions[0].Status = PlayerMissionStatus.PlayerMissionClaimable;
            missions.Missions[0].CanClaim = true;
            var equipBag = EmptyBag(2u);
            var charBag = EmptyBag(0u);
            var rules = StarterCraftRules();

            // 4A. 首胜回城：有 10 份待自选领取额度，优先引导去领打造材料
            var matClaimable = StarterMaterialSnapshot(lifetimeEarned: 10u, batchUnits: 10u, canClaim: true);
            var dClaimMat = StarterOnboardingModels.Evaluate(
                true, false, false, 1, missions, equipBag, charBag, matClaimable, rules, default, StarterDismissBits.None);
            Assert.That(dClaimMat.Stage, Is.EqualTo(StarterStage.ClaimMaterialQuota));
            Assert.That(dClaimMat.PromptText, Does.Contain("10"));

            // 4A-2. 材料领完（背包已有 10 份 3001），顺手提示领取首环任务「初试身手」奖励
            charBag.Items.Add(new BagItemInfo { ItemId = 701ul, ConfigId = 3001u, Count = 10u });
            var matAfterFirst = StarterMaterialSnapshot(lifetimeEarned: 10u, batchUnits: 0u, canClaim: false);
            var dClaimMission = StarterOnboardingModels.Evaluate(
                true, false, false, 1, missions, equipBag, charBag, matAfterFirst, rules, default, StarterDismissBits.None);
            Assert.That(dClaimMission.Stage, Is.EqualTo(StarterStage.ClaimStarterMission));

            // 4B. 首环任务已领完，打造材料 10/20，引导再胜 1 场首领试炼凑齐首把武器
            missions.Missions[0].Status = PlayerMissionStatus.PlayerMissionCompleted;
            missions.Missions[0].CanClaim = false;
            var dNeedMore = StarterOnboardingModels.Evaluate(
                true, false, false, 0, missions, equipBag, charBag, matAfterFirst, rules, default, StarterDismissBits.None);
            Assert.That(dNeedMore.Stage, Is.EqualTo(StarterStage.SecondTrialForWeapon));
            Assert.That(dNeedMore.PromptText, Does.Contain("10/20"));

            // 4C. 第二场打完再领 10 份（双堆叠合计 20 份），引导打造最低等级 1 级基础武器（1101）
            charBag.Items.Add(new BagItemInfo { ItemId = 702ul, ConfigId = 3001u, Count = 10u });
            var matAfterSecond = StarterMaterialSnapshot(lifetimeEarned: 20u, batchUnits: 0u, canClaim: false);
            var dCraft = StarterOnboardingModels.Evaluate(
                true, false, false, 0, missions, equipBag, charBag, matAfterSecond, rules, default, StarterDismissBits.None);
            Assert.That(dCraft.Stage, Is.EqualTo(StarterStage.CraftFirstWeapon));
            Assert.That(dCraft.TargetRecipeConfigId, Is.EqualTo(1101u));

            // 4D. 武器铸成落入人物背包（ItemId = 9001），引导一键穿戴
            TableText.Add(new ItemTable { Id = 1101u, Name = "青锋剑" });
            charBag.Items.Clear();
            charBag.Items.Add(new BagItemInfo
            {
                ItemId = 9001ul,
                ConfigId = 1101u,
                Count = 1u,
                EquipKind = StarterOnboardingModels.WeaponEquipKind,
                EquipProfile = 1u,
                EquipLevel = 1u,
            });
            var dEquip = StarterOnboardingModels.Evaluate(
                true, false, false, 0, missions, equipBag, charBag, matAfterSecond, rules, default, StarterDismissBits.None);
            Assert.That(dEquip.Stage, Is.EqualTo(StarterStage.EquipFirstWeapon));
            Assert.That(dEquip.TargetItemId, Is.EqualTo(9001ul));
            Assert.That(dEquip.PromptText, Does.Contain("青锋剑"));

            // 4E. 穿戴进装备栏：永久毕业，零残留打扰
            var equipped = charBag.Items[0];
            charBag.Items.Clear();
            equipBag.Items.Add(equipped);
            var dGraduated = StarterOnboardingModels.Evaluate(
                true, false, false, 0, missions, equipBag, charBag, matAfterSecond, rules, default, StarterDismissBits.None);
            Assert.That(dGraduated.IsGraduated, Is.True);
            Assert.That(dGraduated.Stage, Is.EqualTo(StarterStage.None));
            Assert.That(dGraduated.HasVisiblePrompt, Is.False);
        }

        [Test]
        public void AllEightRoadsignMissionsResolveToExactNavigationTargets()
        {
            // 18 初试身手 & 21..24 修为任务 -> 普通破阵首领（BossTrialKind = 1）
            foreach (uint id in new[] { 18u, 21u, 22u, 23u, 24u })
            {
                var m = ActiveRoadsign(id, conditionId: 30u);
                Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(m, out var nav), Is.True);
                Assert.That(nav.Kind, Is.EqualTo(MissionNavigationKind.OpenBossTrialNormal));
                Assert.That(nav.BossTrialKind, Is.EqualTo(1u));
            }

            // 19 四阵识途：按首个未完成目标（31..34）精准定位 4 大首领
            var fourArrays = new PlayerMissionInfo
            {
                Scope = 0u,
                MissionId = 19u,
                Status = PlayerMissionStatus.PlayerMissionActive,
            };
            fourArrays.Objectives.Add(new MissionObjectiveInfo { ObjectiveIndex = 0u, ConditionId = 31u, Completed = true });
            fourArrays.Objectives.Add(new MissionObjectiveInfo { ObjectiveIndex = 1u, ConditionId = 32u, Completed = true });
            fourArrays.Objectives.Add(new MissionObjectiveInfo { ObjectiveIndex = 2u, ConditionId = 33u, Completed = false });
            fourArrays.Objectives.Add(new MissionObjectiveInfo { ObjectiveIndex = 3u, ConditionId = 34u, Completed = false });
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(fourArrays, out var arrayNav), Is.True);
            Assert.That(arrayNav.Kind, Is.EqualTo(MissionNavigationKind.OpenBossTrialNormal));
            Assert.That(arrayNav.BossTrialKind, Is.EqualTo(3u));

            // 20 三境问首：按 35..37 精准定位试炼志卷四 401..403
            var wildBoss = ActiveRoadsign(20u, conditionId: 36u);
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(wildBoss, out var wildNav), Is.True);
            Assert.That(wildNav.Kind, Is.EqualTo(MissionNavigationKind.OpenTrialJournalWildBoss));
            Assert.That(wildNav.JournalEntryId, Is.EqualTo(402u));

            // 25 三境寻灵：按 42..44 定位栖息地地图 9000 / 30 / 34
            var wildPet = ActiveRoadsign(25u, conditionId: 44u);
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(wildPet, out var habitatNav), Is.True);
            Assert.That(habitatNav.Kind, Is.EqualTo(MissionNavigationKind.OpenWorldMapHabitat));
            Assert.That(habitatNav.SceneConfigId, Is.EqualTo(34u));

            // 可领奖状态 -> 打开对应任务详情领奖
            var claimable = ActiveRoadsign(18u, conditionId: 30u);
            claimable.Status = PlayerMissionStatus.PlayerMissionClaimable;
            claimable.CanClaim = true;
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(claimable, out var claimNav), Is.True);
            Assert.That(claimNav.Kind, Is.EqualTo(MissionNavigationKind.OpenMissionClaim));

            // 未知任务或非个人作用域绝不伪造导航按钮
            var unknown = ActiveRoadsign(990u, conditionId: 12u);
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(unknown, out _), Is.False);
            var guildMission = ActiveRoadsign(18u, conditionId: 30u);
            guildMission.Scope = 2u;
            Assert.That(StarterOnboardingModels.TryResolveMissionNavigation(guildMission, out _), Is.False);
        }

        private static GetMissionListResponse FreshMissionsAllNotAccepted()
        {
            var resp = new GetMissionListResponse { StatePersistent = true };
            foreach (uint id in new[] { 18u, 19u, 20u, 21u, 22u, 23u, 24u, 25u })
            {
                resp.Missions.Add(new PlayerMissionInfo
                {
                    Scope = 0u,
                    MissionId = id,
                    MissionType = 0u,
                    Status = PlayerMissionStatus.PlayerMissionNotAccepted,
                    CanAccept = true,
                    Configured = true,
                });
            }
            return resp;
        }

        private static PlayerMissionInfo ActiveRoadsign(uint missionId, uint conditionId)
        {
            var info = new PlayerMissionInfo
            {
                Scope = 0u,
                MissionId = missionId,
                Status = PlayerMissionStatus.PlayerMissionActive,
                Configured = true,
            };
            info.Objectives.Add(new MissionObjectiveInfo
            {
                ObjectiveIndex = 0u,
                ConditionId = conditionId,
                Progress = 0u,
                Target = 1u,
                Completed = false,
            });
            return info;
        }

        private static BagInfo EmptyBag(uint _) => new BagInfo();

        private static global::EquipmentMaterialRewardSnapshot StarterMaterialSnapshot(
            uint lifetimeEarned,
            uint batchUnits,
            bool canClaim)
            => new global::EquipmentMaterialRewardSnapshot
            {
                Available = true,
                CanClaim = canClaim,
                WeeklyPhaseActive = false,
                LifetimeEarned = lifetimeEarned,
                LifetimeLimit = 660u,
                TradableLifetimeLimit = 300u,
                AvailableUnits = batchUnits,
                BatchUnits = batchUnits,
                Revision = 1ul,
            };

        private static GetEquipmentCraftRulesResponse StarterCraftRules()
        {
            var resp = new GetEquipmentCraftRulesResponse();
            resp.Recipes.Add(new EquipmentCraftRecipe
            {
                Product = new BagItemInfo { ConfigId = 1130u, EquipKind = 11u, EquipProfile = 1u, EquipLevel = 30u },
                MaterialCount = 60u,
            });
            resp.Recipes.Add(new EquipmentCraftRecipe
            {
                Product = new BagItemInfo { ConfigId = 1101u, EquipKind = 11u, EquipProfile = 1u, EquipLevel = 1u },
                MaterialCount = 20u,
            });
            resp.Recipes.Add(new EquipmentCraftRecipe
            {
                Product = new BagItemInfo { ConfigId = 1201u, EquipKind = 12u, EquipProfile = 1u, EquipLevel = 1u },
                MaterialCount = 20u,
            });
            return resp;
        }

        private static string FindStreamingLocalizationDir()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                string direct = Path.Combine(dir, "Assets", "StreamingAssets", "Localization");
                if (Directory.Exists(direct)) return direct;
                string nested = Path.Combine(dir, "mmorpg-client", "Assets", "StreamingAssets", "Localization");
                if (Directory.Exists(nested)) return nested;
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new DirectoryNotFoundException("Could not locate Assets/StreamingAssets/Localization.");
        }
    }
}
