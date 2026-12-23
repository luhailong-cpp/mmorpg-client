using System.Linq;
using MmorpgClient.World;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class QdaoClassicsPureQIntegrationTests
    {
        private static readonly (string id, uint petTableId, uint modelId)[] ExpectedPureQBasePets =
        {
            ("21-chitu-horse", 21u, 1021u),
            ("22-dilu-horse", 22u, 1022u),
            ("23-jingyang-tiger", 23u, 1023u),
            ("24-white-dragon-horse", 24u, 1024u),
            ("25-xiaotian-dog", 25u, 1025u),
            ("26-nine-tailed-fox", 26u, 1026u),
            ("27-jade-qilin", 27u, 1027u),
            ("28-sibuxiang", 28u, 1028u),
            ("29-zhubajie", 29u, 1029u),
            ("30-yutujing", 30u, 1030u),
            ("31-zodiac-rat", 31u, 1031u),
            ("32-zodiac-ox", 32u, 1032u),
            ("33-zodiac-tiger", 33u, 1033u),
            ("34-zodiac-rabbit", 34u, 1034u),
            ("35-zodiac-dragon", 35u, 1035u),
            ("36-zodiac-snake", 36u, 1036u),
            ("37-zodiac-horse", 37u, 1037u),
            ("38-zodiac-goat", 38u, 1038u),
            ("39-zodiac-monkey", 39u, 1039u),
            ("40-zodiac-rooster", 40u, 1040u),
            ("41-zodiac-dog", 41u, 1041u),
            ("42-zodiac-pig", 42u, 1042u),
        };

        [Test]
        public void PureQClassicsSkeletalHeroes_All32ExposePortraitsAndPrefabsWithoutChangingStarterWhitelist()
        {
            Assert.That(QdaoCharacterCatalog.CreationOriginalAll.Select(d => d.Id),
                Is.EquivalentTo(new[] { "00_reference_topright_boy", "01_ice_sword_girl" }));

            var all32 = Qdao2DSkeletalRigCatalog.PureSkeletalCharacterIds;
            Assert.That(all32.Length, Is.EqualTo(32), "16 base Classics + 16 Spring Fortune Classics");

            foreach (var id in all32)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);
                Assert.That(QdaoCharacterCatalog.IsReleasedAppearance(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.IsCreatableAppearance(id), Is.False, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing 2D rig prefab: " + id);
                Assert.That(prefab.GetComponent<Qdao2DSkeletalActorController>(), Is.Not.Null, "Missing controller: " + id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing 2D rig portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);

                using var lease = QdaoCharacterCatalog.AcquireCreationPortrait(id);
                Assert.That(lease, Is.Not.Null, id);
                Assert.That(lease.Sprite, Is.Not.Null, id);
            }
        }

        [Test]
        public void PureQClassicsAndZodiacPets_Have44DistinctAppearancesWithNativeEastWestViewsAnd2DSkeletalRigs()
        {
            Assert.That(QdaoPetCatalog.PureQEntries.Count, Is.EqualTo(44));
            Assert.That(Qdao2DSkeletalRigCatalog.RegisteredPetRigIds.Length, Is.EqualTo(44));

            foreach (var (baseId, tableId, modelId) in ExpectedPureQBasePets)
            {
                var resolvedByTable = QdaoPetCatalog.Resolve(tableId, modelId);
                Assert.That(resolvedByTable, Is.Not.Null, baseId);
                Assert.That(resolvedByTable.id, Is.EqualTo(baseId));

                foreach (var artId in new[] { baseId, baseId + "-spring" })
                {
                    Assert.That(QdaoPetCatalog.Find(artId), Is.Not.Null, artId);
                    var portrait = QdaoPetCatalog.LoadPortrait(artId);
                    Assert.That(portrait, Is.Not.Null, "Missing pet portrait: " + artId);
                    Assert.That(portrait.texture.width, Is.EqualTo(1024), artId);
                    Assert.That(portrait.texture.height, Is.EqualTo(1024), artId);

                    Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(artId), Is.True, "Pet rig not registered: " + artId);
                    var petPrefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(artId);
                    Assert.That(petPrefab, Is.Not.Null, "Missing 2D skeletal pet prefab: " + artId);
                    var ctrl = petPrefab.GetComponent<Qdao2DSkeletalActorController>();
                    Assert.That(ctrl, Is.Not.Null, "Missing Qdao2DSkeletalActorController on pet prefab: " + artId);
                    Assert.That(ctrl.RigAnimator, Is.Not.Null, "Missing Animator on pet prefab: " + artId);
                    Assert.That(ctrl.RigAnimator.runtimeAnimatorController, Is.Not.Null, "Missing AnimatorController on pet prefab: " + artId);
                }
            }
        }

        [Test]
        public void Wave3ThreeKingdomsWaterMargin_32HeroesWithRun_8BattlePets_8BattleMonsters_And12CityNpcs_AreReady()
        {
            var wave3HeroGroups = new[]
            {
                Qdao2DSkeletalRigCatalog.Wave3D3CharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3JadeQCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3ClassicGuofengCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3WuxiaJadeCharacterIds,
            };
            int heroCount = 0;
            foreach (var group in wave3HeroGroups)
            {
                Assert.That(group.Length, Is.EqualTo(8));
                foreach (var id in group)
                {
                    heroCount++;
                    Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                    Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);
                    var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                    Assert.That(prefab, Is.Not.Null, "Missing Wave 3 hero prefab: " + id);
                    var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                    Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                    var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                    Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Hero must include 30fps run clip: " + id);

                    var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                    Assert.That(portrait, Is.Not.Null, "Missing Wave 3 hero portrait: " + id);
                    Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                    Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
                }
            }
            Assert.That(heroCount, Is.EqualTo(32));

            Assert.That(Qdao2DSkeletalRigCatalog.Wave3BattlePetRigIds.Length, Is.EqualTo(8));
            foreach (var petId in Qdao2DSkeletalRigCatalog.Wave3BattlePetRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(petId), Is.True, petId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petId);
                Assert.That(prefab, Is.Not.Null, "Missing Wave 3 battle pet prefab: " + petId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, petId);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Battle pet should have 5 clips (idle/run/attack/cast/hit): " + petId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Battle pet must include 30fps run clip: " + petId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.RegisteredMonsterRigIds.Length, Is.EqualTo(8));
            foreach (var monId in Qdao2DSkeletalRigCatalog.RegisteredMonsterRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMonsterRig(monId), Is.True, monId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monId);
                Assert.That(prefab, Is.Not.Null, "Missing Wave 3 battle monster prefab: " + monId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, monId);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Battle monster should have 5 clips (idle/run/attack/cast/hit): " + monId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Battle monster must include 30fps run clip: " + monId);
            }

            string[] wave3Npcs =
            {
                "21-tk-huatuo", "22-tk-caiwenji", "23-tk-daqiao", "24-tk-xiaoqiao",
                "25-tk-simahui", "26-tk-huangyueying", "27-wm-chaijin", "28-wm-sunerniang",
                "29-wm-andaoquan", "30-wm-daizong", "31-wm-peixuan", "32-wm-tanglong",
            };
            foreach (var npcId in wave3Npcs)
            {
                var tex = Resources.Load<Texture2D>($"World/Tianyong/Npcs/Sprites/{npcId}");
                Assert.That(tex, Is.Not.Null, "Missing Wave 3 City NPC sprite: " + npcId);
            }
        }

        [Test]
        public void Wave4ThreeKingdomsWaterMargin_32HeroesWithRun_8BattlePets_8BattleMonsters_And12CityNpcs_AreReady()
        {
            var wave4HeroGroups = new[]
            {
                Qdao2DSkeletalRigCatalog.Wave4D3CharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4JadeQCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4ClassicGuofengCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4WuxiaJadeCharacterIds,
            };
            int heroCount = 0;
            foreach (var group in wave4HeroGroups)
            {
                Assert.That(group.Length, Is.EqualTo(8));
                foreach (var id in group)
                {
                    heroCount++;
                    Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                    Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);
                    var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                    Assert.That(prefab, Is.Not.Null, "Missing Wave 4 hero prefab: " + id);
                    var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                    Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                    var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                    Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Hero must include 30fps run clip: " + id);

                    var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                    Assert.That(portrait, Is.Not.Null, "Missing Wave 4 hero portrait: " + id);
                    Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                    Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
                }
            }
            Assert.That(heroCount, Is.EqualTo(32));

            Assert.That(Qdao2DSkeletalRigCatalog.Wave4BattlePetRigIds.Length, Is.EqualTo(8));
            foreach (var petId in Qdao2DSkeletalRigCatalog.Wave4BattlePetRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(petId), Is.True, petId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petId);
                Assert.That(prefab, Is.Not.Null, "Missing Wave 4 battle pet prefab: " + petId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, petId);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Battle pet should have 5 clips (idle/run/attack/cast/hit): " + petId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Battle pet must include 30fps run clip: " + petId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Wave4MonsterRigIds.Length, Is.EqualTo(8));
            foreach (var monId in Qdao2DSkeletalRigCatalog.Wave4MonsterRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMonsterRig(monId), Is.True, monId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monId);
                Assert.That(prefab, Is.Not.Null, "Missing Wave 4 battle monster prefab: " + monId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, monId);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Battle monster should have 5 clips (idle/run/attack/cast/hit): " + monId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Battle monster must include 30fps run clip: " + monId);
            }

            string[] wave4Npcs =
            {
                "33-tk-sunquan", "34-tk-guojia", "35-tk-xunyu", "36-tk-luxun",
                "37-tk-dianwei", "38-tk-zhenji", "39-wm-gudasao", "40-wm-huyanzhuo",
                "41-wm-xiaorang", "42-wm-jindajian", "43-wm-lingzhen", "44-wm-lizhong",
            };
            foreach (var npcId in wave4Npcs)
            {
                var tex = Resources.Load<Texture2D>($"World/Tianyong/Npcs/Sprites/{npcId}");
                Assert.That(tex, Is.Not.Null, "Missing Wave 4 City NPC sprite: " + npcId);
            }
        }

        [Test]
        public void Style5SoftPastelGuofeng_All32HeroesWithRunAnd1024Portraits_AreReady()
        {
            var all32 = Qdao2DSkeletalRigCatalog.Style5SoftPastelCharacterIds;
            Assert.That(all32.Length, Is.EqualTo(32), "All 32 Wave 1-4 heroes in Style 5 Soft Pastel");

            foreach (var id in all32)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(Qdao2DSkeletalRigCatalog.IsSoftPastelCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing Style 5 hero prefab: " + id);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Style 5 hero must include 5 clips: " + id);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Style 5 hero must include 30fps run clip: " + id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing Style 5 hero portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
            }
        }

        [Test]
        public void Style5Mounts_All6RideableMountsWithIdleRunClips_AndDynamicHeroMounting_AreReady()
        {
            var mounts = Qdao2DSkeletalRigCatalog.Style5MountRigIds;
            Assert.That(mounts.Length, Is.EqualTo(6), "6 Style 5 Soft Pastel rideable mounts");

            foreach (var mountId in mounts)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMountRig(mountId), Is.True, mountId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMountPrefab(mountId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 5 mount prefab: " + mountId);

                var rigCtrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                var mountCtrl = prefab.GetComponent<Qdao2DMountController>();
                Assert.That(rigCtrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, mountId);
                Assert.That(mountCtrl, Is.Not.Null, "Missing Qdao2DMountController on mount: " + mountId);
                Assert.That(mountCtrl.SeatAnchor, Is.Not.Null, "Missing Bone_Seat anchor on mount: " + mountId);

                var clipNames = rigCtrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(2), "Overworld mount should have 2 clips (idle+run): " + mountId);
                Assert.That(clipNames.Any(n => n.EndsWith("_idle_30fps")), Is.True, mountId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, mountId);

                var portraitTex = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.MountPortraitResourcePath(mountId));
                Assert.That(portraitTex, Is.Not.Null, "Missing mount portrait: " + mountId);
                Assert.That(portraitTex.width, Is.EqualTo(1024), mountId);
                Assert.That(portraitTex.height, Is.EqualTo(1024), mountId);
            }

            // 动态骑乘全链路验证：青衣画师上奶白玉驹 -> 挂到 Bone_Seat + 嵌套排序层 70 + 收腿姿态 -> 骑乘中切换主角保持在马背 -> 下马还原
            var playerGo = new GameObject("MountTestPlayer");
            try
            {
                Assert.That(QdaoBoySpriteAnimator.TryAttachSkeletalRig(playerGo, "pb_33_qingyi_huashi"), Is.True);
                var anim = playerGo.GetComponent<QdaoBoySpriteAnimator>();
                Assert.That(anim.TryMount("mt01_jade_pony"), Is.True);
                Assert.That(anim.IsMounted, Is.True);
                Assert.That(anim.ActiveMountId, Is.EqualTo("mt01_jade_pony"));
                Assert.That(anim.SkeletalRig.transform.parent, Is.EqualTo(anim.ActiveMount.SeatAnchor));
                Assert.That(anim.SkeletalRig.IsMountedPose, Is.True);
                var riderSg = anim.SkeletalRig.GetComponent<UnityEngine.Rendering.SortingGroup>();
                Assert.That(riderSg.sortingOrder, Is.EqualTo(70));

                // 骑乘中切换其他角色（如 Style 5 周瑜），应无缝留在马背上
                Assert.That(QdaoBoySpriteAnimator.TryAttachSkeletalRig(playerGo, "sp_25_zhou_yu"), Is.True);
                Assert.That(anim.IsMounted, Is.True);
                Assert.That(anim.CharacterId, Is.EqualTo("sp_25_zhou_yu"));
                Assert.That(anim.SkeletalRig.IsMountedPose, Is.True);

                // 下马后恢复至地面步行状态
                anim.Dismount();
                Assert.That(anim.IsMounted, Is.False);
                Assert.That(anim.SkeletalRig.IsMountedPose, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void Style6PainterlyStorybook_All32HeroesWithRunAnd1024Portraits_AreReady()
        {
            var allStyle6 = Qdao2DSkeletalRigCatalog.Style6PainterlyStorybookCharacterIds;
            Assert.That(allStyle6.Length, Is.EqualTo(33), "All 32 Wave 1-4 heroes + pb_33_qingyi_huashi in Style 6 Painterly Storybook");

            foreach (var id in allStyle6)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(Qdao2DSkeletalRigCatalog.IsPainterlyStorybookCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing Style 6 hero prefab: " + id);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Style 6 hero must include 5 clips: " + id);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, "Style 6 hero must include 30fps run clip: " + id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing Style 6 hero portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
            }
        }

        [Test]
        public void LegacyOriginal_11HeroesAnd7HumanoidPets_AllHave30fps2DRigsAnd1024Portraits()
        {
            var legacyHeroes = Qdao2DSkeletalRigCatalog.LegacyOriginalCharacterIds;
            Assert.That(legacyHeroes.Length, Is.EqualTo(11));
            foreach (var id in legacyHeroes)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(Qdao2DSkeletalRigCatalog.IsLegacyOriginalCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing legacy hero 2DRig prefab: " + id);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Legacy hero must include 5 30fps clips: " + id);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing legacy hero portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
            }

            var legacyPets = Qdao2DSkeletalRigCatalog.LegacyHumanoidPetRigIds;
            Assert.That(legacyPets.Length, Is.EqualTo(7));
            foreach (var petId in legacyPets)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(petId), Is.True, petId);
                Assert.That(Qdao2DSkeletalRigCatalog.IsLegacyHumanoidPet(petId), Is.True, petId);
                Assert.That(QdaoPetCatalog.Find(petId), Is.Not.Null, petId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petId);
                Assert.That(prefab, Is.Not.Null, "Missing legacy humanoid pet 2DRig prefab: " + petId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, petId);
                var portrait = QdaoPetCatalog.LoadPortrait(petId);
                Assert.That(portrait, Is.Not.Null, "Missing legacy humanoid pet portrait: " + petId);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), petId);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), petId);
            }

            // P0：确认 07-cangzhanglin 苍嶂麟 (tableId=12, modelId=1012) 已恢复独立四足 2D 骨骼映射（不再借用 27-jade-qilin）
            var cangzhanglin = QdaoPetCatalog.Resolve(12u, 1012u);
            Assert.That(cangzhanglin, Is.Not.Null);
            Assert.That(cangzhanglin.id, Is.EqualTo("07-cangzhanglin"));
            Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig("07-cangzhanglin"), Is.True);
            var cangPrefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab("07-cangzhanglin");
            Assert.That(cangPrefab, Is.Not.Null, "Missing 07-cangzhanglin 2DRig prefab");
            var cangCtrl = cangPrefab.GetComponent<Qdao2DSkeletalActorController>();
            Assert.That(cangCtrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, "07-cangzhanglin AnimatorController");
            var cangClips = cangCtrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
            Assert.That(cangClips.Length, Is.EqualTo(5), "07-cangzhanglin must have 5 clips (idle/run/attack/cast/hit)");
            Assert.That(cangClips.Any(n => n.EndsWith("_run_30fps")), Is.True, "07-cangzhanglin must include 30fps run clip");
            var cangPortrait = QdaoPetCatalog.LoadPortrait("07-cangzhanglin");
            Assert.That(cangPortrait, Is.Not.Null, "Missing 07-cangzhanglin portrait");
            Assert.That(cangPortrait.texture.width, Is.EqualTo(1024));
            Assert.That(cangPortrait.texture.height, Is.EqualTo(1024));
        }

        [Test]
        public void P1BattleLegacyMonsters_All8Have30fps2DRigs_AndAll67MonsterTableIdsMapWithoutSilhouettes()
        {
            var legacyMonsters = Qdao2DSkeletalRigCatalog.BattleLegacyMonsterRigIds;
            Assert.That(legacyMonsters.Length, Is.EqualTo(8));
            foreach (var monId in legacyMonsters)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMonsterRig(monId), Is.True, monId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monId);
                Assert.That(prefab, Is.Not.Null, "Missing P1 battle monster 2DRig prefab: " + monId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, monId);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Battle legacy monster must have 5 clips: " + monId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, "Battle legacy monster must have 30fps run clip: " + monId);
                var portraitTex = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.MonsterPortraitResourcePath(monId));
                Assert.That(portraitTex, Is.Not.Null, "Missing P1 battle monster portrait: " + monId);
                Assert.That(portraitTex.width, Is.EqualTo(1024), monId);
                Assert.That(portraitTex.height, Is.EqualTo(1024), monId);
            }

            // 校验 monster.json 全部 67 行表 ID 均已映射至有效 30fps 2D 骨骼怪物（1..6 & 109..110 为专属一对一；
            // 17/18 是抓宠本 D4 抄自 1/2 的怪，117/118 是护卫救援抄自 101/102 的怪，2026-12-21 加）
            uint[] all67MonsterIds =
            {
                1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
                101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118,
                201, 202, 203, 204, 205, 206, 207, 208, 209,
                211, 212, 213, 214, 215, 216, 217, 218, 219,
                301, 302, 303, 304,
                311, 312, 313, 314, 315, 316,
                321, 322, 323,
            };
            Assert.That(all67MonsterIds.Length, Is.EqualTo(67));
            Assert.That(Qdao2DSkeletalRigCatalog.MappedMonsterTableIds.Count, Is.EqualTo(67));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(1u, out var r1) ? r1 : null, Is.EqualTo("bm01_wild_wolf"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(2u, out var r2) ? r2 : null, Is.EqualTo("bm02_mountain_imp"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(3u, out var r3) ? r3 : null, Is.EqualTo("bm03_fox_demon"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(4u, out var r4) ? r4 : null, Is.EqualTo("bm04_stone_golem"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(5u, out var r5) ? r5 : null, Is.EqualTo("bm05_serpent_demon"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(6u, out var r6) ? r6 : null, Is.EqualTo("bm06_mountain_bandit"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(109u, out var r109) ? r109 : null, Is.EqualTo("bm109_vanguard_pojun"));
            Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(110u, out var r110) ? r110 : null, Is.EqualTo("bm110_drummer_guzao"));

            foreach (var monsterTableId in all67MonsterIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.TryResolveMonsterRigId(monsterTableId, out var rigId), Is.True, $"MonsterTableId {monsterTableId} missing 2DRig mapping");
                Assert.That(Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(rigId), Is.Not.Null, $"MonsterTableId {monsterTableId} -> {rigId} prefab missing");
            }
        }

        [Test]
        public void P2LegacyRemaining13Heroes_AllHave30fps2DRigsAnd1024Portraits()
        {
            var p2Heroes = Qdao2DSkeletalRigCatalog.LegacyRemainingCharacterIds;
            Assert.That(p2Heroes.Length, Is.EqualTo(13), "8 remaining OriginalEntries + 5 SocialV1 Entries");
            foreach (var id in p2Heroes)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(Qdao2DSkeletalRigCatalog.IsLegacyRemainingCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing P2 legacy hero 2DRig prefab: " + id);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "P2 legacy hero must have 5 30fps clips: " + id);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, "P2 legacy hero must include 30fps run clip: " + id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing P2 legacy hero portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
            }
        }

        [Test]
        public void P3Style6PainterlyEcosystem_8Pets_8Monsters_6Mounts_8Npcs_AllReady()
        {
            Assert.That(Qdao2DSkeletalRigCatalog.Style6PainterlyPetRigIds.Length, Is.EqualTo(8));
            foreach (var petId in Qdao2DSkeletalRigCatalog.Style6PainterlyPetRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(petId), Is.True, petId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 6 pet prefab: " + petId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, petId);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Style 6 pet must have 5 clips: " + petId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, petId);
                var port = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.PetPortraitResourcePath(petId));
                Assert.That(port, Is.Not.Null, "Missing Style 6 pet portrait: " + petId);
                Assert.That(port.width, Is.EqualTo(1024), petId);
                Assert.That(port.height, Is.EqualTo(1024), petId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Style6PainterlyMonsterRigIds.Length, Is.EqualTo(8));
            foreach (var monId in Qdao2DSkeletalRigCatalog.Style6PainterlyMonsterRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMonsterRig(monId), Is.True, monId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 6 monster prefab: " + monId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, monId);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Style 6 monster must have 5 clips: " + monId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, monId);
                var port = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.MonsterPortraitResourcePath(monId));
                Assert.That(port, Is.Not.Null, "Missing Style 6 monster portrait: " + monId);
                Assert.That(port.width, Is.EqualTo(1024), monId);
                Assert.That(port.height, Is.EqualTo(1024), monId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Style6MountRigIds.Length, Is.EqualTo(6));
            foreach (var mountId in Qdao2DSkeletalRigCatalog.Style6MountRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMountRig(mountId), Is.True, mountId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMountPrefab(mountId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 6 mount prefab: " + mountId);
                var rigCtrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                var mountCtrl = prefab.GetComponent<Qdao2DMountController>();
                Assert.That(rigCtrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, mountId);
                Assert.That(mountCtrl?.SeatAnchor, Is.Not.Null, "Missing Bone_Seat on Style 6 mount: " + mountId);
                var clips = rigCtrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(2), "Style 6 mount must have 2 clips (idle+run): " + mountId);
                Assert.That(clips.Any(n => n.EndsWith("_idle_30fps")), Is.True, mountId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, mountId);
                var port = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.MountPortraitResourcePath(mountId));
                Assert.That(port, Is.Not.Null, "Missing Style 6 mount portrait: " + mountId);
                Assert.That(port.width, Is.EqualTo(1024), mountId);
                Assert.That(port.height, Is.EqualTo(1024), mountId);
            }

            // 动态骑乘验证：青衣画师上 Style 6 绘卷云白驹
            var playerGo = new GameObject("Style6MountTestPlayer");
            try
            {
                Assert.That(QdaoBoySpriteAnimator.TryAttachSkeletalRig(playerGo, "pb_33_qingyi_huashi"), Is.True);
                var anim = playerGo.GetComponent<QdaoBoySpriteAnimator>();
                Assert.That(anim.TryMount("pb_mt01_cloud_pony"), Is.True);
                Assert.That(anim.IsMounted, Is.True);
                Assert.That(anim.ActiveMountId, Is.EqualTo("pb_mt01_cloud_pony"));
                anim.Dismount();
                Assert.That(anim.IsMounted, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Style6TianyongNpcIds.Length, Is.EqualTo(8));
            foreach (var npcId in Qdao2DSkeletalRigCatalog.Style6TianyongNpcIds)
            {
                var tex = Resources.Load<Texture2D>($"World/Tianyong/Npcs/Sprites/{npcId}");
                Assert.That(tex, Is.Not.Null, "Missing Style 6 City NPC sprite: " + npcId);
            }
        }

        [Test]
        public void P3Style5SoftPastelEcosystem_8Pets_8Monsters_8Npcs_AllReady()
        {
            Assert.That(Qdao2DSkeletalRigCatalog.Style5SoftPastelPetRigIds.Length, Is.EqualTo(8));
            foreach (var petId in Qdao2DSkeletalRigCatalog.Style5SoftPastelPetRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasPetRig(petId), Is.True, petId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPetPrefab(petId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 5 pet prefab: " + petId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, petId);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Style 5 pet must have 5 clips: " + petId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, petId);
                var port = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.PetPortraitResourcePath(petId));
                Assert.That(port, Is.Not.Null, "Missing Style 5 pet portrait: " + petId);
                Assert.That(port.width, Is.EqualTo(1024), petId);
                Assert.That(port.height, Is.EqualTo(1024), petId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Style5SoftPastelMonsterRigIds.Length, Is.EqualTo(8));
            foreach (var monId in Qdao2DSkeletalRigCatalog.Style5SoftPastelMonsterRigIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.HasMonsterRig(monId), Is.True, monId);
                var prefab = Qdao2DSkeletalRigCatalog.TryLoadMonsterPrefab(monId);
                Assert.That(prefab, Is.Not.Null, "Missing Style 5 monster prefab: " + monId);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl?.RigAnimator?.runtimeAnimatorController, Is.Not.Null, monId);
                var clips = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clips.Length, Is.EqualTo(5), "Style 5 monster must have 5 clips: " + monId);
                Assert.That(clips.Any(n => n.EndsWith("_run_30fps")), Is.True, monId);
                var port = Resources.Load<Texture2D>(Qdao2DSkeletalRigCatalog.MonsterPortraitResourcePath(monId));
                Assert.That(port, Is.Not.Null, "Missing Style 5 monster portrait: " + monId);
                Assert.That(port.width, Is.EqualTo(1024), monId);
                Assert.That(port.height, Is.EqualTo(1024), monId);
            }

            Assert.That(Qdao2DSkeletalRigCatalog.Style5TianyongNpcIds.Length, Is.EqualTo(8));
            foreach (var npcId in Qdao2DSkeletalRigCatalog.Style5TianyongNpcIds)
            {
                var tex = Resources.Load<Texture2D>($"World/Tianyong/Npcs/Sprites/{npcId}");
                Assert.That(tex, Is.Not.Null, "Missing Style 5 City NPC sprite: " + npcId);
            }
        }

        [Test]
        public void SkeletalActorController_EightDirectionMapping_CoversAll8DirectionsAndMirrorsWestViews()
        {
            var expected = new (int dir8, int slot, bool flipX)[]
            {
                (0, 0, false), // N
                (1, 1, false), // NE
                (2, 2, false), // E
                (3, 3, false), // SE
                (4, 4, false), // S
                (5, 3, true),  // SW -> mirror SE
                (6, 2, true),  // W  -> mirror E
                (7, 1, true),  // NW -> mirror NE
            };

            var rootGo = new GameObject("Test8DirActor");
            try
            {
                var flipRoot = new GameObject("RigFlipRoot").transform;
                flipRoot.SetParent(rootGo.transform, false);
                var views = new UnityEngine.Transform[5];
                for (int i = 0; i < 5; i++)
                {
                    views[i] = new GameObject($"View_{i}").transform;
                    views[i].SetParent(flipRoot, false);
                }
                var ctrl = rootGo.AddComponent<Qdao2DSkeletalActorController>();
                ctrl.ConfigureBindings(null, flipRoot, null, null, null);
                ctrl.ConfigureEightDirectionViews(views);
                Assert.That(ctrl.SupportsEightDirections, Is.True);

                foreach (var (dir8, slot, flipX) in expected)
                {
                    Qdao2DSkeletalActorController.ResolveCanonicalDirectionView(dir8, out int actualSlot, out bool actualFlip);
                    Assert.That(actualSlot, Is.EqualTo(slot), $"dir8={dir8}");
                    Assert.That(actualFlip, Is.EqualTo(flipX), $"dir8={dir8}");

                    ctrl.SetDirection8(dir8);
                    Assert.That(ctrl.CurrentDirection8, Is.EqualTo(dir8));
                    Assert.That(flipRoot.localScale.x < 0f, Is.EqualTo(flipX), $"flip dir8={dir8}");
                    for (int i = 0; i < 5; i++)
                        Assert.That(views[i].gameObject.activeSelf, Is.EqualTo(i == slot), $"view[{i}] dir8={dir8}");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void Style7XianlingThreeClassics_AllRegisteredHeroesHaveEightDirectionsAnd1024Portraits_AreReady()
        {
            var ids = Qdao2DSkeletalRigCatalog.Style7XianlingCharacterIds;
            Assert.That(ids.Length, Is.EqualTo(200), "50 Journey to the West + 50 Fengshen + 50 Three Kingdoms + 50 Water Margin");

            foreach (var id in ids)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(Qdao2DSkeletalRigCatalog.IsStyle7XianlingCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing Style 7 8-dir prefab: " + id);
                var ctrl = prefab.GetComponent<Qdao2DSkeletalActorController>();
                Assert.That(ctrl, Is.Not.Null, id);
                Assert.That(ctrl.SupportsEightDirections, Is.True, "Style 7 prefab must support all 8 directions: " + id);
                Assert.That(ctrl.RigAnimator?.runtimeAnimatorController, Is.Not.Null, id);
                var clipNames = ctrl.RigAnimator.runtimeAnimatorController.animationClips.Select(c => c.name).ToArray();
                Assert.That(clipNames.Length, Is.EqualTo(5), "Style 7 hero must have 5 clips: " + id);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.True, id);

                var portrait = QdaoCharacterCatalog.LoadPortrait(id);
                Assert.That(portrait, Is.Not.Null, "Missing Style 7 1024 portrait: " + id);
                Assert.That(portrait.texture.width, Is.EqualTo(1024), id);
                Assert.That(portrait.texture.height, Is.EqualTo(1024), id);
            }
        }
    }
}
