using System.Collections.Generic;
using System.Linq;
using MmorpgClient.World;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class QdaoClassicsPureQIntegrationTests
    {
        private static readonly string[] ExpectedSkeletalHeroIds =
        {
            "01_sun_wukong",
            "02_zhao_yun",
            "03_wu_song",
            "04_nezha",
            "05_tieshan_gongzhu",
            "06_diao_chan",
            "07_hu_sanniang",
            "08_daji",
        };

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
        };

        [Test]
        public void PureQClassicsSkeletalHeroes_ExposePortraitsAndPrefabsWithoutChangingStarterWhitelist()
        {
            Assert.That(QdaoCharacterCatalog.CreationOriginalAll.Select(d => d.Id),
                Is.EquivalentTo(new[] { "00_reference_topright_boy", "01_ice_sword_girl" }));

            foreach (var id in ExpectedSkeletalHeroIds)
            {
                Assert.That(Qdao2DSkeletalRigCatalog.IsPureSkeletalCharacter(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.Find(id), Is.Not.Null, id);
                Assert.That(QdaoCharacterCatalog.IsReleasedAppearance(id), Is.True, id);
                Assert.That(QdaoCharacterCatalog.IsCreatableAppearance(id), Is.False, id);

                var prefab = Qdao2DSkeletalRigCatalog.TryLoadPrefab(id);
                Assert.That(prefab, Is.Not.Null, "Missing 2D rig prefab: " + id);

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
        public void PureQClassicsPets_Have20DistinctAppearancesWithNativeEastAndWestIdleViews()
        {
            Assert.That(QdaoPetCatalog.PureQEntries.Count, Is.EqualTo(20));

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
                }
            }
        }
    }
}
