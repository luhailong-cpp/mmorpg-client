using System.Collections.Generic;
using System.IO;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 战斗道具背包纯 C# 模型、友方目标（角色+灵宠）规则、V4 1920×1080 1:1 层级与 TeamStyle + 8 枚 128×128 图集切片单测。
    /// </summary>
    public sealed class BattleItemBagTests
    {
        private static Dictionary<uint, ItemTable> CreateSampleItemTable() => new Dictionary<uint, ItemTable>
        {
            [1u] = new ItemTable { Id = 1u, EquipKind = 1u, BattleUsable = 0u, Name = "木剑" },
            [10u] = new ItemTable { Id = 10u, BattleUsable = 1u, BattleHealHp = 300UL, BattleHealMp = 0UL },
            [11u] = new ItemTable { Id = 11u, BattleUsable = 1u, BattleHealHp = 0UL, BattleHealMp = 120UL },
            [12u] = new ItemTable
            {
                Id = 12u, BattleUsable = 1u, BattleHealHp = 350UL, BattleHealMp = 150UL,
                Name = "培元丹", Description = "双补气血与法力", IconKey = "UI/Ugui/Battle/ItemBag/Icons/icon_item_peiyuandan",
            },
            [13u] = new ItemTable { Id = 13u, BattleUsable = 1u, BattleHealHp = 0UL, BattleHealMp = 0UL, Name = "半填表废药" },
            [2001u] = new ItemTable { Id = 2001u, BattleUsable = 0u, Name = "强化石" },
        };

        [Test]
        public void BuildUsableItems_FiltersNonBattleAndZeroEffectItems_AndCategorizesCorrectly()
        {
            var table = CreateSampleItemTable();
            ItemTable Find(uint id) => table.TryGetValue(id, out var row) ? row : null;

            var state = new BattleStateS2C();
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 1u, Count = 1u });     // 装备不可用
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 12u, Count = 3u });    // 双补
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 10u, Count = 5u });    // 回血（重复堆叠应合并）
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 10u, Count = 7u });
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 11u, Count = 8u });    // 回蓝
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 13u, Count = 4u });    // 效果双 0 应拒绝
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 2001u, Count = 10u }); // 强化石不可用
            state.SelfItems.Add(new BattleItemEntry { ItemTableId = 11u, Count = 0u });    // 0 数量忽略

            var all = BattleItemBagModel.BuildUsableItems(state, Find, BattleItemCategory.All);
            Assert.That(all.Count, Is.EqualTo(3));
            Assert.That(all[0].ItemTableId, Is.EqualTo(10u));
            Assert.That(all[0].Count, Is.EqualTo(12UL));
            Assert.That(all[0].Category, Is.EqualTo(BattleItemCategory.HealHp));
            Assert.That(all[0].IconResourcePath, Is.EqualTo(BattleItemBagModel.DefaultHpIconPath));
            Assert.That(all[0].DisplayName, Is.Not.Empty);

            Assert.That(all[1].ItemTableId, Is.EqualTo(11u));
            Assert.That(all[1].Count, Is.EqualTo(8UL));
            Assert.That(all[1].Category, Is.EqualTo(BattleItemCategory.HealMp));
            Assert.That(all[1].IconResourcePath, Is.EqualTo(BattleItemBagModel.DefaultMpIconPath));

            Assert.That(all[2].ItemTableId, Is.EqualTo(12u));
            Assert.That(all[2].Category, Is.EqualTo(BattleItemCategory.Dual));
            Assert.That(all[2].DisplayName, Is.EqualTo("培元丹"));

            Assert.That(BattleItemBagModel.BuildUsableItems(state, Find, BattleItemCategory.HealHp).Count, Is.EqualTo(1));
            Assert.That(BattleItemBagModel.BuildUsableItems(state, Find, BattleItemCategory.HealMp).Count, Is.EqualTo(1));
            Assert.That(BattleItemBagModel.BuildUsableItems(state, Find, BattleItemCategory.Dual).Count, Is.EqualTo(1));
        }

        [Test]
        public void BuildAllyTargets_IncludesSelfPetsAndTeammates_ExcludesEnemiesDeadAndFled()
        {
            const ulong myId = 1001UL;
            const ulong myPetId = 1002UL;
            const ulong mateId = 1003UL;
            const ulong matePetId = 1004UL;
            const ulong deadAllyId = 1005UL;
            const ulong fledAllyId = 1006UL;
            const ulong enemyId = 2001UL;
            const ulong enemyPetId = 2002UL;

            var state = new BattleStateS2C();
            state.Actors.Add(new BattleActorState { ActorId = enemyId, TeamIndex = 1u, ActorType = eBattleActorType.BattleActorTypeMonster, MaxHealth = 500, Attributes = new BaseAttributesComp { Health = 500 } });
            state.Actors.Add(new BattleActorState { ActorId = matePetId, TeamIndex = 0u, OwnerPlayerId = mateId, ActorType = eBattleActorType.BattleActorTypePet, MaxHealth = 600, Attributes = new BaseAttributesComp { Health = 300, Mana = 100 }, MaxMana = 200 });
            state.Actors.Add(new BattleActorState { ActorId = mateId, TeamIndex = 0u, ActorType = eBattleActorType.BattleActorTypePlayer, MaxHealth = 1200, Attributes = new BaseAttributesComp { Health = 1000, Mana = 400 }, MaxMana = 500 });
            state.Actors.Add(new BattleActorState { ActorId = myPetId, TeamIndex = 0u, OwnerPlayerId = myId, ActorType = eBattleActorType.BattleActorTypePet, MaxHealth = 980, Attributes = new BaseAttributesComp { Health = 620, Mana = 240 }, MaxMana = 420 });
            state.Actors.Add(new BattleActorState { ActorId = myId, TeamIndex = 0u, ActorType = eBattleActorType.BattleActorTypePlayer, MaxHealth = 1648, Attributes = new BaseAttributesComp { Health = 1280, Mana = 420 }, MaxMana = 680 });
            state.Actors.Add(new BattleActorState { ActorId = deadAllyId, TeamIndex = 0u, ActorType = eBattleActorType.BattleActorTypePlayer, IsDead = true, MaxHealth = 1000 });
            state.Actors.Add(new BattleActorState { ActorId = fledAllyId, TeamIndex = 0u, ActorType = eBattleActorType.BattleActorTypePet, Fled = true, MaxHealth = 500 });
            state.Actors.Add(new BattleActorState { ActorId = enemyPetId, TeamIndex = 1u, ActorType = eBattleActorType.BattleActorTypePet, MaxHealth = 500 });

            var targets = BattleItemBagModel.BuildAllyTargets(state, myId, 0u, id => "U" + id);
            Assert.That(targets.Count, Is.EqualTo(4));
            Assert.That(targets[0].ActorId, Is.EqualTo(myId), "本人角色应排第 1");
            Assert.That(targets[0].RoleKind, Is.EqualTo(BattleAllyRoleKind.SelfHero));
            Assert.That(targets[1].ActorId, Is.EqualTo(myPetId), "本人出战灵宠应紧随第 2");
            Assert.That(targets[1].RoleKind, Is.EqualTo(BattleAllyRoleKind.AllyPet));
            Assert.That(targets[1].IsPet, Is.True);
            Assert.That(targets[2].ActorId, Is.EqualTo(mateId), "队友角色排第 3");
            Assert.That(targets[2].RoleKind, Is.EqualTo(BattleAllyRoleKind.TeammateHero));
            Assert.That(targets[3].ActorId, Is.EqualTo(matePetId), "队友灵宠排第 4");
            Assert.That(targets[3].RoleKind, Is.EqualTo(BattleAllyRoleKind.AllyPet));

            // 同步核对战场点选模式：仅放行同队存活角色与灵宠，严禁敌方与阵亡/逃跑单位
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, myId, 0u, false, false), Is.True);
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, myPetId, 0u, false, false), Is.True);
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, matePetId, 0u, false, false), Is.True);
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, enemyId, 1u, false, false), Is.False);
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, deadAllyId, 0u, true, false), Is.False);
            Assert.That(BattleTargetPresentation.AllowsTarget(BattleItemBagModel.TargetTeamAlly, myId, 0u, fledAllyId, 0u, false, true), Is.False);
        }

        [Test]
        public void PvpLimitAndSelectionResolution_WorkAsExpected()
        {
            Assert.That(BattleItemBagModel.RemainingPvpUses(0u), Is.EqualTo(5u));
            Assert.That(BattleItemBagModel.RemainingPvpUses(3u), Is.EqualTo(2u));
            Assert.That(BattleItemBagModel.RemainingPvpUses(9u), Is.EqualTo(0u));
            Assert.That(BattleItemBagModel.FormatUseLimitPill(true, 3u), Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0546)));
            Assert.That(BattleItemBagModel.FormatUseLimitPill(false, 2u), Is.EqualTo(UiText.Format(UiTextIds.UI_BATTLE_0547, 3u, 5u)));
        }

        [Test]
        public void ImportedMaster1to1AssetsAndLayoutManifest_AreCompleteWithMeta()
        {
            string projectRoot = Directory.GetCurrentDirectory();
            string resourcesRoot = Path.Combine(projectRoot, "Assets", "Resources");
            string itemBagRoot = Path.Combine(resourcesRoot, "UI", "Ugui", "Battle", "ItemBag");

            Assert.That(Directory.Exists(itemBagRoot), Is.True, "Missing ItemBag directory");
            Assert.That(File.Exists(itemBagRoot + ".meta"), Is.True, "Missing ItemBag.meta");

            // 1. 冗余整屏死图 shell_empty.png、24 张重复控件散图与 layout.json 必须已彻底清除且零孤儿 .meta
            Assert.That(File.Exists(Path.Combine(itemBagRoot, "shell_empty.png")), Is.False, "Redundant shell_empty.png should be deleted");
            Assert.That(File.Exists(Path.Combine(itemBagRoot, "layout.json")), Is.False, "Redundant ItemBag/layout.json should be deleted");
            string[] topFiles = Directory.GetFiles(itemBagRoot);
            Assert.That(topFiles.Length, Is.EqualTo(1), "ItemBag top-level should only contain Icons.meta");
            Assert.That(Path.GetFileName(topFiles[0]), Is.EqualTo("Icons.meta"));

            // 2. 6 枚 128×128 透明战斗丹药图标 + 2 枚 V4 详情点睛贴片及 .meta 完整，统一登记入 UI_Icons_Items SpriteAtlas V2
            string[] itemBagAtlasSprites =
            {
                BattleItemBagModel.DefaultHpIconPath,
                BattleItemBagModel.DefaultMpIconPath,
                BattleItemBagModel.DefaultHpMidIconPath,
                BattleItemBagModel.DefaultMpMidIconPath,
                BattleItemBagModel.DefaultDualIconPath,
                BattleItemBagModel.DefaultHpHighIconPath,
                BattleItemBagPanel.DetailPedestalResourcePath,
                BattleItemBagPanel.DetailCloudMotifResourcePath,
            };
            foreach (string resPath in itemBagAtlasSprites)
            {
                string pngPath = Path.Combine(resourcesRoot, resPath.Replace('/', Path.DirectorySeparatorChar) + ".png");
                Assert.That(File.Exists(pngPath), Is.True, "Missing battle item bag sprite: " + pngPath);
                Assert.That(File.Exists(pngPath + ".meta"), Is.True, "Missing battle item bag .meta: " + pngPath + ".meta");
                Assert.That(File.ReadAllText(pngPath + ".meta"), Does.Contain("textureType: 8"), "Sprite must import as Sprite: " + pngPath);

                ReadPngDimensions(pngPath, out int width, out int height);
                Assert.That(width, Is.EqualTo(128), "Sprite width must be 128px: " + pngPath);
                Assert.That(height, Is.EqualTo(128), "Sprite height must be 128px: " + pngPath);
            }

            // 3. QdaoTeamWindowShell + UI_Common_TeamStyle / WorldHudV3 共享图集切片与 .meta 完整
            string teamCommonRoot = Path.Combine(resourcesRoot, "UI", "Ugui", "TeamStyleCommon");
            string[] requiredTeamCommonSlices =
            {
                "win_frame_9slice",
                "win_paper_grain_tile",
                "win_title_plaque",
                "win_close_btn",
                "win_close_tassel",
                "win_corner_tl_tassel",
                "win_blossom_bl",
                "win_blossom_br",
                "win_mountain_strip",
                "win_card_9slice",
                "win_card_selected_9slice",
                "win_slot_normal",
                "win_slot_selected",
                "win_btn_primary",
                "win_btn_secondary",
                "win_section_header",
                "win_input_field",
                "win_divider_cloud",
            };
            foreach (string slice in requiredTeamCommonSlices)
            {
                string pngPath = Path.Combine(teamCommonRoot, slice + ".png");
                Assert.That(File.Exists(pngPath), Is.True, "Missing shared TeamStyleCommon sprite: " + pngPath);
                Assert.That(File.Exists(pngPath + ".meta"), Is.True, "Missing shared TeamStyleCommon .meta: " + pngPath + ".meta");
            }

            string hudRoot = Path.Combine(resourcesRoot, "UI", "Ugui", "WorldHudV3");
            string[] requiredHudSlices =
            {
                "bar_track",
                "bar_fill_hp",
                "bar_fill_mp",
                "pill_btn_jade",
                "merchant_pill",
                "side_collapse_btn",
                "gold_dot_badge",
                "icon_level_taiji",
            };
            foreach (string slice in requiredHudSlices)
            {
                string pngPath = Path.Combine(hudRoot, slice + ".png");
                Assert.That(File.Exists(pngPath), Is.True, "Missing shared WorldHudV3 sprite: " + pngPath);
                Assert.That(File.Exists(pngPath + ".meta"), Is.True, "Missing shared WorldHudV3 .meta: " + pngPath + ".meta");
            }

            string atlasGenPath = Path.Combine(projectRoot, "Assets", "Editor", "SpriteAtlas", "UiSpriteAtlasPrebuildGenerator.cs");
            Assert.That(File.Exists(atlasGenPath), Is.True, "Missing UiSpriteAtlasPrebuildGenerator.cs");
            string atlasGenSource = File.ReadAllText(atlasGenPath);
            Assert.That(atlasGenSource, Does.Contain("Assets/Resources/UI/Ugui/Battle/ItemBag/Icons"));
            Assert.That(atlasGenSource, Does.Contain("UI_Icons_Items.spriteatlasv2"));
            Assert.That(atlasGenSource, Does.Contain("UI_Common_TeamStyle.spriteatlasv2"));

            // 4. V4 1:1 窗口缩放护栏与源码零硬编码/零伪粗体/零回合误清 PVP 计数契约核验
            Assert.That(QdaoMaster1to1Fit.ComputeScale(1920f, 1080f, 1552f, 916f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(QdaoMaster1to1Fit.ComputeScale(2560f, 1080f, 1552f, 916f), Is.EqualTo(1f).Within(1e-5f));

            string panelSource = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Scripts", "UI", "Ugui", "Battle", "BattleItemBagPanel.cs"));
            Assert.That(panelSource, Does.Contain("DetailPedestalResourcePath"));
            Assert.That(panelSource, Does.Contain("DetailCloudMotifResourcePath"));
            Assert.That(panelSource, Does.Contain("AttachContactShadow"));
            Assert.That(panelSource, Does.Not.Contain("FontStyles.Bold"));
            Assert.That(panelSource, Does.Not.Contain(".font ="));

            string battleScreenSource = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Scripts", "UI", "Ugui", "Battle", "BattleScreen.cs"));
            Assert.That(battleScreenSource, Does.Contain("BattleItemBagModalCanvas"));
        }

        [Test]
        public void BattleItemBagPanel_V4Hierarchy_Mounts1to1AndConfirmsUseOnAllyPet()
        {
            var hostGo = new GameObject("BattleItemBagV4TestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            try
            {
                var rt = (RectTransform)hostGo.transform;
                rt.sizeDelta = new Vector2(QdaoMaster1to1.WindowCanvasWidth, QdaoMaster1to1.WindowCanvasHeight);

                ulong confirmedTarget = 0UL;
                var panel = new BattleItemBagPanel(
                    hostGo.transform,
                    (_, targetId) => confirmedTarget = targetId,
                    (_, _) => { });

                const ulong myHeroId = 101UL;
                const ulong myPetId = 102UL;
                var state = new BattleStateS2C();
                state.Actors.Add(new BattleActorState
                {
                    ActorId = myHeroId, TeamIndex = 0u, ActorType = eBattleActorType.BattleActorTypePlayer,
                    MaxHealth = 1600, MaxMana = 600, Attributes = new BaseAttributesComp { Health = 1200, Mana = 400 }
                });
                state.Actors.Add(new BattleActorState
                {
                    ActorId = myPetId, TeamIndex = 0u, OwnerPlayerId = myHeroId, ActorType = eBattleActorType.BattleActorTypePet,
                    MaxHealth = 980, MaxMana = 420, Attributes = new BaseAttributesComp { Health = 620, Mana = 240 }
                });

                panel.Show(state, myHeroId, 0u, isPve: true, pvpUsedCount: 0u, _ => default, id => id == myPetId ? "Pet" : "Hero");
                Assert.That(panel.IsVisible, Is.True);
                Assert.That(panel.Frame.localScale, Is.EqualTo(UnityEngine.Vector3.one), "1920×1080 视口必须锁定 scale=1.000");

                var well = panel.Frame.Find("BattleItemBagFrame/InnerChamberWell");
                var pedestal = panel.Frame.Find("BattleItemBagFrame/BattleItemBagContent/DetailPedestal")?.GetComponent<Image>();
                var cloud = panel.Frame.Find("BattleItemBagFrame/BattleItemBagContent/DetailCloudMotif")?.GetComponent<Image>();
                Assert.That(well, Is.Not.Null, "V4 内腔微沉分区底槽必须挂载");
                Assert.That(pedestal != null && pedestal.sprite != null, Is.True, "详情圆玉丹托必须加载成功");
                Assert.That(cloud != null && cloud.sprite != null, Is.True, "详情祥云暗纹必须加载成功");

                var petRowBtn = panel.Frame.Find("BattleItemBagFrame/BattleItemBagContent/TargetViewport/TargetContent/TargetRow_1")?.GetComponent<Button>();
                Assert.That(petRowBtn, Is.Not.Null, "友方灵宠目标行必须渲染");
                petRowBtn.onClick.Invoke();
                Assert.That(panel.SelectedTargetId, Is.EqualTo(myPetId), "点击灵宠目标行后必须选中友方灵宠");
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }

        private static void ReadPngDimensions(string path, out int width, out int height)
        {
            byte[] header = new byte[24];
            using (var fs = File.OpenRead(path))
            {
                int read = fs.Read(header, 0, header.Length);
                Assert.That(read, Is.EqualTo(24), "Invalid PNG header length: " + path);
            }
            Assert.That(header[0], Is.EqualTo(0x89), "Invalid PNG signature: " + path);
            Assert.That(header[1], Is.EqualTo(0x50), "Invalid PNG signature: " + path);
            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        }
    }
}
