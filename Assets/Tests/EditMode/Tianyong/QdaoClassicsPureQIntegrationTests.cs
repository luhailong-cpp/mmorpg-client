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

                    using var east = QdaoPetCatalog.Acquire(artId, "idle", "E");
                    using var west = QdaoPetCatalog.Acquire(artId, "idle", "W");
                    Assert.That(east?.IsValid, Is.True, artId + " idle/E");
                    Assert.That(west?.IsValid, Is.True, artId + " idle/W");
                    Assert.That(east.Frames[0].texture, Is.Not.SameAs(west.Frames[0].texture), artId + " E/W must be distinct");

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
                Assert.That(clipNames.Length, Is.EqualTo(4), "Battle pet should have 4 battle clips: " + petId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.False, "Battle pet must not include run clip: " + petId);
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
                Assert.That(clipNames.Length, Is.EqualTo(4), "Battle monster should have 4 battle clips: " + monId);
                Assert.That(clipNames.Any(n => n.EndsWith("_run_30fps")), Is.False, "Battle monster must not include run clip: " + monId);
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
    }
}
