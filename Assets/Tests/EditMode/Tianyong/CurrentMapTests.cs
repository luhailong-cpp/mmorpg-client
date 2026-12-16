using System;
using System.Reflection;
using MmorpgClient.World;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Object = UnityEngine.Object;
    using Vector3 = UnityEngine.Vector3;

    public sealed class CurrentMapTests
    {
        private static readonly string Sha = new('a', 64);
        private static readonly string Source = "{\"schemaVersion\":2,\"key\":\"main\",\"sceneId\":1," +
            "\"revision\":\"test-v2\",\"appearance\":\"spring\",\"artStatus\":\"formal_tiles_overview\"," +
            "\"layoutSha256\":\"" + Sha + "\"," +
            "\"layoutPixels\":{\"width\":4096,\"height\":4096},\"walkmaskColumns\":150,\"walkmaskRows\":150,\"cellSize\":2," +
            "\"worldRect\":{\"x\":50,\"y\":0,\"width\":300,\"height\":300}," +
            "\"effectiveWorldRect\":{\"x\":50,\"y\":0,\"width\":300,\"height\":300}," +
            "\"spawnWorld\":{\"x\":51,\"y\":0,\"z\":299}}";

        [TearDown]
        public void RestoreInstalledCatalog() => CurrentMapCatalog.ReloadDeliveries();

        private static MapDeliveryRegistration Registration(string key, uint scene, bool clientOnly)
        {
            var sha = new string('a', 64);
            return new MapDeliveryRegistration
            {
                key = key, sceneId = scene, name = "Offline navigation fixture", revision = "online-policy-test",
                clientOnly = clientOnly, defaultAppearance = "spring",
                appearances = new[] { new MapAppearanceDelivery {
                    id = "spring", artStatus = "formal_art_delivery", layoutSha256 = sha,
                    resourceRoot = MapDeliveryContract.ResourceRoot + key + "/online-policy-test/spring/" + sha + "/"
                } }
            };
        }

        [Test]
        public void OfflineOnlyMapRemainsDiscoverableWithoutOnlineFallback()
        {
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2,
                maps = new[] { Registration("island", 2u, true), Registration("unpublished-test", 42002u, true) } });

            Assert.That(CurrentMapCatalog.Find(2u).IsModern, Is.True);
            Assert.That(CurrentMapCatalog.Find(2u).Appearance, Is.EqualTo("spring"));
            Assert.That(CurrentMapCatalog.FindForOnline(2u), Is.Null);
            Assert.That(CurrentMapCatalog.FindForOnline("island"), Is.Null);
            Assert.That(CurrentMapCatalog.FindForOnline(42002u), Is.Null);
            Assert.That(CurrentMapCatalog.FindForOnline("unpublished-test"), Is.Null);
        }

        [Test]
        public void InstalledMainCityUsesDedicatedGuiyuanAssetsAndIndependentNavigation()
        {
            var main = CurrentMapCatalog.Find(1u);
            var waterfall = CurrentMapCatalog.Find(34u);
            Assert.That(main, Is.Not.Null);
            Assert.That(waterfall, Is.Not.Null);
            Assert.That(main.Key, Is.EqualTo("main"));
            Assert.That(main.Name, Is.EqualTo("归元城"));
            Assert.That(main.Revision, Is.EqualTo("rebuild-20261204-hd4x-pure-q"));
            Assert.That(main.AssetKey, Is.EqualTo("main"));
            Assert.That(main.AssetSceneConfigId, Is.EqualTo(1u));
            Assert.That(main.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(1u), Is.SameAs(main));
            Assert.That(CurrentMapCatalog.FindForOnline("main"), Is.SameAs(main));
            Assert.That(main.SharesNavigationWith(waterfall), Is.False);
            Assert.That(main.Spawn, Is.EqualTo(new Vector3(150f, 0f, 64f)));
            foreach (uint removedId in new[] { 2u, 4u, 5u, 7u, 8u, 9u, 10u, 13u, 26u, 27u, 32u, 8001u, 11005u, 19003u, 33009u })
                Assert.That(CurrentMapCatalog.Find(removedId), Is.Null);
        }

        [Test]
        public void InstalledCanglanHarborSharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(6u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("canglan-harbor"));
            Assert.That(spring.Name, Is.EqualTo("沧澜港"));
            Assert.That(spring.Revision, Is.EqualTo("canglan-harbor-20261128-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(6u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("canglan-harbor"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(23.110906512290242f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(129.4218017965555f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, -49.52916717529297f, 369.52911376953125f, 369.52911376953125f)));
            Assert.That(spring.EffectiveWorldRect.xMin, Is.EqualTo(0f));
            Assert.That(spring.EffectiveWorldRect.yMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(spring.EffectiveWorldRect.xMax, Is.LessThanOrEqualTo(320f));
            Assert.That(spring.EffectiveWorldRect.yMax, Is.LessThanOrEqualTo(320f));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(120.889067839f, 0f, 126.221802367f), // 中央石阶
                new Vector3(148.266339535f, 0f, 120.533616179f), // 中央码头
                new Vector3(239.644502001f, 0f, 242.844505022f), // 北鱼市
                new Vector3(288.710859205f, 0f, 247.466325457f), // 北码头
                new Vector3(180f, 0f, 50f), // 船厂前场
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 水面、北鱼市货摊、官署室内、船体与右/下填充边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(270.22177312672136f, 0f, 159.99997509270906f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(195.55542048290374f, 0f, 230.75541780441995f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(142.22179592549801f, 0f, 99.19998592212798f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(145.0663401044905f, 0f, 190.2217909671366f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(331.99881315231323f, 0f, 256.84799844026566f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(72.17365503311157f, 0f, -15.60754930973053f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(4096));
                Assert.That(layout.height, Is.EqualTo(4096));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                foreach (var tileId in new[] { "r01_c01", "r04_c04" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                }
            }
        }

        [Test]
        public void InstalledMap08100SharesNavigationAcrossFestivalsAndCoversStairsChambersAndPortals()
        {
            var spring = CurrentMapCatalog.Find(8100u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("map08100"));
            Assert.That(spring.Name, Is.EqualTo("地图 08100"));
            Assert.That(spring.Revision, Is.EqualTo("pc08100-hd4x-20261202"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(8100u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("map08100"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(102.5f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(47.5f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 200f, 120f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(13.3984375f, 4.453125f, 173.1640625f, 111.1328125f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(85f, 0f, 98.125f),       // 北洞口门廊
                new Vector3(65f, 0f, 85.625f),       // 北殿西翼
                new Vector3(120f, 0f, 87.5f),        // 东北供台前
                new Vector3(65f, 0f, 67.5f),         // 左侧宽石阶中段
                new Vector3(145f, 0f, 72.5f),        // 右侧石阶中段
                new Vector3(35f, 0f, 52.5f),         // 西侧弯道
                new Vector3(72.5f, 0f, 33.125f),     // 西南外道中段
                new Vector3(110f, 0f, 20f),          // 南侧路口
                new Vector3(145f, 0f, 32.5f),        // 东南大厅中央
                new Vector3(170f, 0f, 33.75f),       // 东南洞口前
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 左右石台、双节供台并集、中央石雕、西小坑、左右长沟、洞口灯笼与四向留边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(78.75f, 0f, 93.125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(93.125f, 0f, 97.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(118.75f, 0f, 95f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(116.25f, 0f, 96.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(130.625f, 0f, 92.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(110f, 0f, 63.125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(37.5f, 0f, 61.875f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(80f, 0f, 42.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(135f, 0f, 45f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(172.5f, 0f, 30.625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(7.5f, 0f, 60f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(192.5f, 0f, 60f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(100f, 0f, 118.125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(100f, 0f, 1.875f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(5120));
                Assert.That(layout.height, Is.EqualTo(3072));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                Assert.That(layout.format, Is.EqualTo(TextureFormat.RGBA32));
                foreach (var tileId in new[] { "r01_c01", "r01_c10", "r06_c01", "r06_c10" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                    Assert.That(tile.format, Is.EqualTo(TextureFormat.RGBA32));
                }
            }
        }

        [Test]
        public void InstalledKeptBatchMapsShareNavigationAcrossFestivals()
        {
            var specs = new[]
            {
                (id: 19000u, key: "map19000", name: "地图 19000", rev: "pc19000-hd4x-20261202-v001", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r07_c07", tilePx: 1024,
                    walk: new[] { new Vector3(46.25f, 0f, 117.75f), new Vector3(32.25f, 0f, 84.75f), new Vector3(126.75f, 0f, 96.75f), new Vector3(133.75f, 0f, 45.25f) },
                    block: new[] { new Vector3(39.25f, 0f, 135.75f), new Vector3(76.75f, 0f, 122.25f), new Vector3(99.25f, 0f, 127.75f), new Vector3(124.25f, 0f, 115.25f), new Vector3(78.25f, 0f, 34.75f) }),
                (id: 15u, key: "yunyin-estate", name: "云隐仙府", rev: "yunyin-estate-20261128-v001", alpha: true,
                    lw: 4096, lh: 2048, cornerTile: "r02_c04", tilePx: 1024,
                    walk: new[] { new Vector3(64.25f, 0f, 18.25f), new Vector3(53.25f, 0f, 72.0f), new Vector3(69.75f, 0f, 89.25f), new Vector3(118.25f, 0f, 98.25f), new Vector3(156.25f, 0f, 91.25f), new Vector3(180.25f, 0f, 50.25f), new Vector3(196.25f, 0f, 82.25f) },
                    block: new[] { new Vector3(54.25f, 0f, 58.25f), new Vector3(53.25f, 0f, 82.25f), new Vector3(68.25f, 0f, 96.25f), new Vector3(156.25f, 0f, 100.25f), new Vector3(184.25f, 0f, 92.25f), new Vector3(232.25f, 0f, 64.25f), new Vector3(120.25f, 0f, 2.25f) }),
                (id: 8000u, key: "map08000", name: "地图 08000", rev: "pc08000-taiji-hd4x-20261202", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r06_c08", tilePx: 1024,
                    walk: new[] { new Vector3(96.25f, 0f, 28.25f), new Vector3(13.25f, 0f, 96.25f), new Vector3(52.25f, 0f, 52.25f), new Vector3(65.25f, 0f, 72.25f), new Vector3(166.25f, 0f, 62.25f), new Vector3(176.25f, 0f, 115.25f), new Vector3(166.25f, 0f, 138.25f), new Vector3(33.25f, 0f, 96.25f), new Vector3(70.75f, 0f, 133.25f) },
                    block: new[] { new Vector3(32.25f, 0f, 55.25f), new Vector3(98.25f, 0f, 82.25f), new Vector3(132.25f, 0f, 95.25f), new Vector3(167.25f, 0f, 123.25f), new Vector3(159.25f, 0f, 28.25f), new Vector3(176.25f, 0f, 28.25f), new Vector3(112.25f, 0f, 64.25f), new Vector3(70.25f, 0f, 139.25f) }),
                (id: 1u, key: "main", name: "归元城", rev: "rebuild-20261204-hd4x-pure-q", alpha: false,
                    lw: 8192, lh: 4096, cornerTile: "r10_c20", tilePx: 2048,
                    walk: new[] { new Vector3(35f, 0f, 132.5f), new Vector3(40f, 0f, 103.75f), new Vector3(208f, 0f, 96f), new Vector3(273.75f, 0f, 140.625f), new Vector3(65f, 0f, 70.625f), new Vector3(240f, 0f, 28f), new Vector3(266f, 0f, 21f), new Vector3(131f, 0f, 11f), new Vector3(29f, 0f, 20f), new Vector3(252f, 0f, 70f) },
                    block: new[] { new Vector3(56f, 0f, 96f), new Vector3(32f, 0f, 48f), new Vector3(140f, 0f, 103.75f), new Vector3(208f, 0f, 122.5f), new Vector3(240f, 0f, 120f), new Vector3(95f, 0f, 76f), new Vector3(252f, 0f, 99f), new Vector3(53.125f, 0f, 24f) }),
                (id: 40140u, key: "map40140", name: "地图 40140", rev: "pc40140-hd4x-20261202", alpha: false,
                    lw: 1536, lh: 1024, cornerTile: "r06_c09", tilePx: 1024,
                    walk: new[] { new Vector3(14f, 0f, 63.5f), new Vector3(37.5f, 0f, 73.5f), new Vector3(68.5f, 0f, 87.5f), new Vector3(118f, 0f, 44f), new Vector3(83f, 0f, 80.5f), new Vector3(58f, 0f, 17.5f), new Vector3(46f, 0f, 10.5f), new Vector3(90f, 0f, 30f) },
                    block: new[] { new Vector3(24f, 0f, 66f), new Vector3(14f, 0f, 36f), new Vector3(36f, 0f, 44f), new Vector3(92f, 0f, 46f), new Vector3(116f, 0f, 74f), new Vector3(148f, 0f, 48f), new Vector3(80f, 0f, 2f) }),
                (id: 30u, key: "map14-courtyard", name: "古庙庭院", rev: "pc08000-map14-courtyard-hd-v001", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r06_c08", tilePx: 1024,
                    walk: new[] { new Vector3(5.25f, 0f, 136.75f), new Vector3(185.25f, 0f, 6.75f), new Vector3(47.25f, 0f, 6.75f), new Vector3(139.25f, 0f, 132.75f), new Vector3(111.25f, 0f, 56.75f), new Vector3(5.25f, 0f, 64.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 142.75f), new Vector3(189.25f, 0f, 2.75f), new Vector3(147.25f, 0f, 142.75f), new Vector3(43.25f, 0f, 2.75f), new Vector3(73.25f, 0f, 88.75f), new Vector3(189.25f, 0f, 78.75f) }),
                (id: 3000u, key: "map03000", name: "地图 03000", rev: "pc03000-festivals-hd8-20261205-v001", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r07_c07", tilePx: 2048,
                    walk: new[] { new Vector3(89.25f, 0f, 150.75f), new Vector3(5.25f, 0f, 32.75f), new Vector3(133.25f, 0f, 54.75f), new Vector3(17.25f, 0f, 112.75f), new Vector3(65.25f, 0f, 64.75f), new Vector3(133.25f, 0f, 112.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 158.75f), new Vector3(157.25f, 0f, 2.75f), new Vector3(157.25f, 0f, 158.75f), new Vector3(1.25f, 0f, 2.75f), new Vector3(79.25f, 0f, 80.75f), new Vector3(79.25f, 0f, 158.75f) }),
                (id: 7000u, key: "map07000", name: "地图 07000", rev: "pc07000-hd4x-20261202", alpha: false,
                    lw: 2304, lh: 1792, cornerTile: "r07_c09", tilePx: 2048,
                    walk: new[] { new Vector3(62.25f, 0f, 45.75f), new Vector3(85.25f, 0f, 85.75f), new Vector3(38.25f, 0f, 148.75f), new Vector3(72.25f, 0f, 144.75f), new Vector3(118.25f, 0f, 199.75f), new Vector3(173.25f, 0f, 190.75f), new Vector3(187.25f, 0f, 166.75f), new Vector3(208.25f, 0f, 125.75f), new Vector3(251.25f, 0f, 105.75f), new Vector3(185.25f, 0f, 51.75f), new Vector3(233.25f, 0f, 47.75f), new Vector3(136.25f, 0f, 31.75f) },
                    block: new[] { new Vector3(45.25f, 0f, 201.75f), new Vector3(140.25f, 0f, 211.75f), new Vector3(36.25f, 0f, 123.75f), new Vector3(120.25f, 0f, 80.75f), new Vector3(192.25f, 0f, 118.75f), new Vector3(66.25f, 0f, 165.75f), new Vector3(175.25f, 0f, 205.75f), new Vector3(195.25f, 0f, 78.75f), new Vector3(145.25f, 0f, 118.75f), new Vector3(276.25f, 0f, 123.75f), new Vector3(130.25f, 0f, 1.75f) }),
                (id: 34u, key: "waterfall-town", name: "瀑布镇", rev: "pc01000-map01-native-20261204", alpha: false,
                    lw: 2560, lh: 1792, cornerTile: "r07_c10", tilePx: 1024,
                    walk: new[] { new Vector3(176f, 0f, 220f), new Vector3(181f, 0f, 171f), new Vector3(92f, 0f, 168f), new Vector3(62f, 0f, 203f), new Vector3(179f, 0f, 134f), new Vector3(244f, 0f, 154f), new Vector3(250f, 0f, 195f), new Vector3(280f, 0f, 173f), new Vector3(284f, 0f, 104f), new Vector3(286f, 0f, 69f), new Vector3(236f, 0f, 56f), new Vector3(248f, 0f, 44f), new Vector3(132f, 0f, 126f), new Vector3(50f, 0f, 88f), new Vector3(58f, 0f, 47f), new Vector3(26f, 0f, 137f) },
                    block: new[] { new Vector3(25f, 0f, 186.5f), new Vector3(200f, 0f, 127.125f), new Vector3(260f, 0f, 80.25f), new Vector3(105f, 0f, 184f), new Vector3(210f, 0f, 166f), new Vector3(215f, 0f, 134f), new Vector3(170f, 0f, 76f), new Vector3(188f, 0f, 92f), new Vector3(300f, 0f, 84f), new Vector3(316f, 0f, 130f), new Vector3(156.5f, 0f, 16f) }),
            };

            foreach (var s in specs)
            {
                var spring = CurrentMapCatalog.Find(s.id);
                Assert.That(spring, Is.Not.Null, s.key);
                Assert.That(spring.Key, Is.EqualTo(s.key));
                Assert.That(spring.Name, Is.EqualTo(s.name));
                Assert.That(spring.Revision, Is.EqualTo(s.rev));
                Assert.That(spring.CanTravelOnline, Is.True);
                Assert.That(CurrentMapCatalog.FindForOnline(s.id), Is.SameAs(spring));

                var midAutumn = spring.ForAppearance("mid-autumn");
                Assert.That(midAutumn, Is.Not.Null, s.key);
                Assert.That(spring.SharesNavigationWith(midAutumn), Is.True, s.key);
                var nav = spring.CreateNavigation();
                foreach (var target in s.walk)
                {
                    var path = nav.FindPath(spring.Spawn, target);
                    Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), $"{s.key} path missing to {target}");
                    Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), $"{s.key} did not reach {target}");
                }
                foreach (var blocked in s.block)
                    Assert.That(nav.IsWalkable(blocked), Is.False, $"{s.key} expected blocked at {blocked}");

                var expectedFmt = s.alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24;
                foreach (var appearance in new[] { spring, midAutumn })
                {
                    var layout = appearance.LoadTexture();
                    Assert.That(layout.width, Is.EqualTo(s.lw), s.key);
                    Assert.That(layout.height, Is.EqualTo(s.lh), s.key);
                    Assert.That(layout.format, Is.EqualTo(expectedFmt), s.key);
                    foreach (var tileId in new[] { "r01_c01", s.cornerTile })
                    {
                        var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                        Assert.That(tile, Is.Not.Null, $"{s.key}/{tileId}");
                        Assert.That(tile.width, Is.EqualTo(s.tilePx));
                        Assert.That(tile.height, Is.EqualTo(s.tilePx));
                        Assert.That(tile.format, Is.EqualTo(expectedFmt), $"{s.key}/{tileId}");
                    }
                }
            }
        }

        [Test]
        public void InstalledMap50001SpringNavigationAndTilesContract()
        {
            var spring = CurrentMapCatalog.Find(50001u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("map50001"));
            Assert.That(spring.Name, Is.EqualTo("地图 50001"));
            Assert.That(spring.Revision, Is.EqualTo("pc50001-spring-hd4x-20261204-v004"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(50001u), Is.SameAs(spring));
            Assert.That(spring.ForAppearance("mid-autumn"), Is.Null);
            Assert.That(spring.ForAppearance("normal"), Is.Null);

            var nav = spring.CreateNavigation();
            foreach (var target in new[]
            {
                new Vector3(10f, 0f, 12f), new Vector3(26f, 0f, 24f), new Vector3(20.5f, 0f, 72.5f),
                new Vector3(113f, 0f, 20.5f), new Vector3(110f, 0f, 70f), new Vector3(102f, 0f, 96f),
                new Vector3(142f, 0f, 74f),
            })
            {
                var path = nav.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), $"map50001 path missing to {target}");
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), $"map50001 did not reach {target}");
            }
            foreach (var blocked in new[]
            {
                new Vector3(40f, 0f, 100f), new Vector3(146f, 0f, 40f), new Vector3(68f, 0f, 8f),
                new Vector3(122f, 0f, 94f), new Vector3(176f, 0f, 64f), new Vector3(80f, 0f, 2f),
            })
                Assert.That(nav.IsWalkable(blocked), Is.False, $"map50001 expected blocked at {blocked}");

            var layout = spring.LoadTexture();
            Assert.That(layout.width, Is.EqualTo(1536));
            Assert.That(layout.height, Is.EqualTo(1024));
            Assert.That(layout.format, Is.EqualTo(TextureFormat.RGB24));
            foreach (var tileId in new[] { "r01_c01", "r02_c04", "r03_c01", "r08_c12" })
            {
                var tile = Resources.Load<Texture2D>(spring.ResourceFolder + "tiles/" + tileId);
                Assert.That(tile, Is.Not.Null, $"map50001/{tileId}");
                Assert.That(tile.width, Is.EqualTo(1024));
                Assert.That(tile.height, Is.EqualTo(1024));
                Assert.That(tile.format, Is.EqualTo(TextureFormat.RGB24));
            }
        }

        [Test]
        public void InstalledWaterwheelCourtyardSharesNavigationAcrossFestivalsAndCoversBridgeStairsAndRoads()
        {
            var spring = CurrentMapCatalog.Find(20000u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("waterwheel-courtyard"));
            Assert.That(spring.Name, Is.EqualTo("水车庭院"));
            Assert.That(spring.Revision, Is.EqualTo("waterwheel-hd8-20261128"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.Find("waterwheel-courtyard"), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline(20000u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("waterwheel-courtyard"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(160f, 0f, 140f)));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 320f, 320f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 32.578125f, 297.1484375f, 287.421875f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(196.09375f, 0f, 237.1875f), // 主殿台阶顶月台
                new Vector3(126.5625f, 0f, 314.53125f), // 北上山道石阶顶
                new Vector3(79.6875f, 0f, 176.25f),     // 西铺石阶
                new Vector3(225.78125f, 0f, 132.5f),    // 东侧主路
                new Vector3(236.71875f, 0f, 87.96875f), // 东南小殿台阶顶
                new Vector3(148.4375f, 0f, 87.1875f),   // 石拱桥桥顶
                new Vector3(80.46875f, 0f, 80.546875f), // 临水亭通道
                new Vector3(42.1875f, 0f, 80.15625f),   // 西侧临水观景台
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(1.5f), "Path did not reach " + target);
            }

            // 瀑布、水车、西侧河流、南侧荷池、主殿屋顶、桥北栏杆、石灯笼、临水亭玉兔灯与右/下填充边均应阻挡。
            var blocked = new[]
            {
                new Vector3(22.65625f, 0f, 273.125f),   // 瀑布
                new Vector3(52.34375f, 0f, 261.40625f), // 水车
                new Vector3(11.71875f, 0f, 124.6875f),  // 西侧河流
                new Vector3(146.484375f, 0f, 54.375f),  // 南侧荷池
                new Vector3(203.125f, 0f, 277.03125f),  // 主殿屋顶
                new Vector3(148.4375f, 0f, 94.21875f),  // 石拱桥北栏杆
                new Vector3(200.78125f, 0f, 86.40625f), // 东南石灯笼
                new Vector3(80.6640625f, 0f, 74.296875f), // 临水亭中秋玉兔灯
                new Vector3(308.59375f, 0f, 163.75f),   // 右侧有效画幅外填充区
                new Vector3(156.25f, 0f, 15.3125f),     // 下侧有效画幅外填充区
            };
            foreach (var point in blocked)
                Assert.That(navigation.IsWalkable(point), Is.False, "Expected blocked: " + point);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(4096));
                Assert.That(layout.height, Is.EqualTo(4096));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                Assert.That(layout.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
                foreach (var tileId in new[] { "r01_c01", "r01_c02", "r02_c01", "r08_c08" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null, tileId);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                    Assert.That(tile.mipmapCount, Is.EqualTo(1));
                }
            }
        }

        [Test]
        public void InstalledSummitSnowSharesNavigationAcrossFestivalsAndCoversStairsTerraceShrineAndLowerPoolRim()
        {
            var spring = CurrentMapCatalog.Find(18000u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("summit-snow"));
            Assert.That(spring.Name, Is.EqualTo("山顶雪区"));
            Assert.That(spring.Revision, Is.EqualTo("pc18000-summit-hd8-20261128"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.Find("summit-snow"), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline(18000u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("summit-snow"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(148.4375f, 0f, 249.84375f)));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 320f, 360f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 6.484375f, 282.8125f, 353.515625f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(9.375f, 0f, 352.96875f),      // 西北浮空石阶顶端
                new Vector3(121.09375f, 0f, 323.28125f),  // 山顶雪祠前院西侧
                new Vector3(153.125f, 0f, 335.0f),        // 山顶雪祠前院东侧
                new Vector3(169.53125f, 0f, 259.21875f),  // 圆台广场中心
                new Vector3(213.28125f, 0f, 269.375f),    // 圆台东侧雪台
                new Vector3(58.59375f, 0f, 212.34375f),   // 长雪道西南端
                new Vector3(127.34375f, 0f, 189.6875f),   // 中层雪台
                new Vector3(142.1875f, 0f, 133.4375f),    // 下中弯道平台
                new Vector3(146.875f, 0f, 52.1875f),      // 双石像下层雪台西侧
                new Vector3(197.65625f, 0f, 35.78125f),   // 双石像下层雪台南侧
                new Vector3(254.6875f, 0f, 61.5625f),     // 双石像下层雪台东侧
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(1.5f), "Path did not reach " + target);
            }

            // 填充边、道祠主体、中秋圆台玉兔月饼案台、树干、冰瀑、双石像与雪池及左下角秋径均应阻挡。
            var blocked = new[]
            {
                new Vector3(300.78125f, 0f, 184.21875f),  // 右侧 952px 填充区
                new Vector3(140.625f, 0f, 3.359375f),     // 下侧 166px 填充区
                new Vector3(121.09375f, 0f, 346.71875f),  // 山顶道祠屋顶
                new Vector3(182.8125f, 0f, 268.59375f),   // 中秋圆台玉兔月饼案台
                new Vector3(174.609375f, 0f, 285.78125f), // 圆台北侧雪树干
                new Vector3(203.125f, 0f, 203.75f),       // 上段冰瀑
                new Vector3(203.125f, 0f, 133.4375f),     // 下段冰瀑
                new Vector3(184.375f, 0f, 70.9375f),      // 左侧石像
                new Vector3(219.53125f, 0f, 84.21875f),   // 右侧石像
                new Vector3(203.125f, 0f, 58.4375f),      // 雪池水面
                new Vector3(31.25f, 0f, 43.59375f),       // 左下未连通秋区土路
            };
            foreach (var point in blocked)
                Assert.That(navigation.IsWalkable(point), Is.False, "Expected blocked: " + point);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(4096));
                Assert.That(layout.height, Is.EqualTo(4608));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                Assert.That(layout.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
                foreach (var tileId in new[] { "r01_c01", "r01_c08", "r05_c04", "r09_c08" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null, tileId);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                    Assert.That(tile.mipmapCount, Is.EqualTo(1));
                }
            }
        }

        [TestCase("http://127.0.0.1:18286", "127.0.0.1:28200", true, true)]
        [TestCase("http://[::1]:18286", "[::1]:28200", true, true)]
        [TestCase("http://127.0.0.1:18286", "127.0.0.1:28200", false, false)]
        [TestCase("http://127.0.0.1:18285", "127.0.0.1:28200", true, false)]
        [TestCase("http://127.0.0.1:18286", "127.0.0.1:28201", true, false)]
        [TestCase("http://192.0.2.1:18286", "127.0.0.1:28200", true, false)]
        [TestCase("http://127.0.0.1:18286", "192.0.2.1:28200", true, false)]
        public void YuexiBayRequiresExactIsolatedLoopbackEndpoints(string gateway, string gate, bool development, bool expected)
        {
            var arguments = new[] { "-yuexiBayLocalTest", "-yuexiBayGatewayPort", "18286", "-yuexiBayGatePort", "28200" };
            Assert.That(FestivalMapLocalTestPolicy.CanUseYuexiBay(development, arguments, gateway, gate), Is.EqualTo(expected));
        }

        [Test]
        public void YuexiBayRejectsSharedPortsAndIncompleteOrAmbiguousOptIn()
        {
            foreach (string gatewayPort in new[] { "8081", "18086" })
            {
                var arguments = new[] { "-yuexiBayLocalTest", "-yuexiBayGatewayPort", gatewayPort, "-yuexiBayGatePort", "28200" };
                Assert.That(FestivalMapLocalTestPolicy.CanUseYuexiBay(true, arguments, $"http://127.0.0.1:{gatewayPort}", "127.0.0.1:28200"), Is.False);
            }
            var sharedGate = new[] { "-yuexiBayLocalTest", "-yuexiBayGatewayPort", "18286", "-yuexiBayGatePort", "28000" };
            Assert.That(FestivalMapLocalTestPolicy.CanUseYuexiBay(true, sharedGate, "http://127.0.0.1:18286", "127.0.0.1:28000"), Is.False);
            foreach (var arguments in new[] {
                new[] { "-festivalMapLocalTest", "-yuexiBayGatewayPort", "18286", "-yuexiBayGatePort", "28200" },
                new[] { "-yuexiBayLocalTest", "-yuexiBayGatewayPort", "18286", "-yuexiBayGatePort" },
                new[] { "-yuexiBayLocalTest", "-yuexiBayGatewayPort", "18286", "-yuexiBayGatePort", "28200", "-yuexiBayGatePort", "28200" }
            })
                Assert.That(FestivalMapLocalTestPolicy.CanUseYuexiBay(true, arguments, "http://127.0.0.1:18286", "127.0.0.1:28200"), Is.False);
        }

        [Test]
        public void YuexiBayLocalTargetDoesNotAcceptOtherVillageRevisionsOrUnregisteredAppearances()
        {
            var registration = Registration("village", 3u, true);
            var catalog = new MapDeliveryCatalog { schemaVersion = 2, maps = new[] { registration } };
            CurrentMapCatalog.ApplyDeliveries(catalog);
            Assert.That(FestivalMapLocalTestPolicy.IsYuexiBayTarget(CurrentMapCatalog.Find(3u), "spring"), Is.False);
            registration.appearances[0].resourceRoot = registration.appearances[0].resourceRoot.Replace(registration.revision, "yuexi-bay-20261115");
            registration.revision = "yuexi-bay-20261115";
            CurrentMapCatalog.ApplyDeliveries(catalog);
            Assert.That(FestivalMapLocalTestPolicy.IsYuexiBayTarget(CurrentMapCatalog.Find(3u), "spring"), Is.True);
            Assert.That(FestivalMapLocalTestPolicy.IsYuexiBayTarget(CurrentMapCatalog.Find(3u), "mid-autumn"), Is.False);
            Assert.That(CurrentMapCatalog.FindForOnline(3u), Is.Null);
            Assert.That(FestivalMapLocalTestPolicy.IsYuexiBayTarget(CurrentMapCatalog.FindForOnline(3u), "spring"), Is.False);
        }

        [Test]
        public void YuexiBayUsesStandardOnlineNavigationAcrossNorthDock()
        {
            var catalog = JsonUtility.FromJson<MapDeliveryCatalog>(Resources.Load<TextAsset>(MapDeliveryContract.CatalogPath).text);
            var registration = Array.Find(catalog.maps, entry => entry.sceneId == 3 && entry.revision == "yuexi-hd8x-20261128-v001");
            Assert.That(registration, Is.Not.Null);
            var from = new Vector3(178.0f, 0f, 169.75f);
            var to = new Vector3(181.25f, 0f, 169.75f);

            registration.clientOnly = true;
            CurrentMapCatalog.ApplyDeliveries(catalog);
            var installed = CurrentMapCatalog.Find(3u);
            var installedNav = installed.CreateNavigation();
            Assert.That(installedNav.PreciseNetworkMovement, Is.False);
            Assert.That(installedNav.IsSegmentWalkable(from, to), Is.True);

            registration.clientOnly = false;
            CurrentMapCatalog.ApplyDeliveries(catalog);
            var online = CurrentMapCatalog.FindForOnline(3u);
            var onlineNav = online.CreateNavigation();
            Assert.That(onlineNav.PreciseNetworkMovement, Is.False);
            Assert.That(onlineNav.IsSegmentWalkable(from, to), Is.True);
            Assert.That(FestivalMapLocalTestPolicy.IsYuexiBayTarget(online, "spring"), Is.False);

            // Narrow 1-cell corridors still require preciseNetworkMovement to bypass clearance inflation.
            var narrowBounds = new Rect(0f, 0f, 4f, 4f);
            bool NarrowWalkable(Vector3 p) => p.x >= 0f && p.x < 4f && p.z >= 1f && p.z < 1.5f;
            var narrowFrom = new Vector3(0.5f, 0f, 1.25f);
            var narrowTo = new Vector3(3.5f, 0f, 1.25f);
            Assert.That(new TianyongNavigationGrid(0.5f, NarrowWalkable, narrowBounds, narrowBounds, false).IsSegmentWalkable(narrowFrom, narrowTo), Is.False);
            Assert.That(new TianyongNavigationGrid(0.5f, NarrowWalkable, narrowBounds, narrowBounds, true).IsSegmentWalkable(narrowFrom, narrowTo), Is.True);
        }

        [Test]
        public void PublishedReplacementAndNewSceneUseTheirPublishedDefinitions()
        {
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2,
                maps = new[] { Registration("island", 2u, false), Registration("published-test", 42002u, false) } });
            foreach (uint id in new[] { 2u, 42002u })
            {
                Assert.That(CurrentMapCatalog.FindForOnline(id), Is.SameAs(CurrentMapCatalog.Find(id)));
                Assert.That(CurrentMapCatalog.FindForOnline(id).Appearance, Is.EqualTo("spring"));
                Assert.That(CurrentMapCatalog.FindForOnline(id).IsModern, Is.True);
            }
        }

        [Test]
        public void FirstServerEntryCannotInstallOfflineOnlyDelivery()
        {
            var root = new GameObject("OfflineReplacementFirstServerEntry");
            var runtime = root.AddComponent<TianyongMapRuntime>();
            try
            {
                runtime.Initialize(null, null, null, null);
                CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2,
                    maps = new[] { Registration("island", 2u, true) } });
                Invoke(runtime, "HandleSceneEntered", new SceneInfoComp { SceneConfigId = 2u });
                Assert.That(runtime.Map, Is.Null);
                Assert.That(runtime.ActiveSceneConfigId, Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ServerEntryForUnpublishedSceneWithoutLegacyLeavesNoMap()
        {
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2,
                maps = new[] { Registration("unpublished-test", 42002u, true) } });
            var root = new GameObject("UnpublishedServerScene");
            var runtime = root.AddComponent<TianyongMapRuntime>();
            try
            {
                runtime.Initialize(null, null, null, null);
                Invoke(runtime, "HandleSceneEntered", new SceneInfoComp { SceneConfigId = 42002u });
                Assert.That(runtime.Map, Is.Null);
                Assert.That(runtime.ActiveSceneConfigId, Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void MaskUsesNorthWestOriginMostSignificantBitAndBlockedExterior()
        {
            var bytes = new byte[2813];
            bytes[0] = 0x80;
            bytes[2812] = 0x10;
            var data = CurrentMapData.Parse("main", 1u, Source, Convert.ToBase64String(bytes));
            Assert.That(data.IsWalkable(new Vector3(51, 0, 299)), Is.True);
            Assert.That(data.IsWalkable(new Vector3(349, 0, 1)), Is.True);
            Assert.That(data.IsWalkable(new Vector3(349, 0, 0)), Is.True);
            foreach (var point in new[] { new Vector3(53, 0, 299), new Vector3(51, 0, 297),
                         new Vector3(49, 0, 299), new Vector3(350, 0, 1), new Vector3(51, 0, 300),
                         new Vector3(349, 0, -.01f), new Vector3(float.NaN, 0, 299) })
                Assert.That(data.IsWalkable(point), Is.False, point.ToString());
        }

        [Test]
        public void CellBoundariesMatchControllerGridWithOnlyNorthWestCellWalkable()
        {
            var bytes = new byte[2813];
            bytes[0] = 0x80;
            var data = CurrentMapData.Parse("main", 1u, Source, Convert.ToBase64String(bytes));
            var navigation = new TianyongNavigationGrid(2f, data.IsWalkable);
            foreach (var point in new[] { new Vector3(50, 0, 298), new Vector3(51, 0, 298),
                         new Vector3(51, 0, 297.99f), new Vector3(52, 0, 299), new Vector3(49.99f, 0, 299) })
                Assert.That(data.IsWalkable(point), Is.EqualTo(navigation.IsWalkable(point)), point.ToString());
            Assert.That(data.IsWalkable(new Vector3(51, 0, 298)), Is.True,
                "The south edge belongs to the north cell, even though mask rows run top to bottom.");
            Assert.That(data.IsWalkable(new Vector3(51, 0, 297.99f)), Is.False);
            Assert.That(data.IsWalkable(new Vector3(52, 0, 299)), Is.False);
        }

        [TestCase("version")]
        [TestCase("identity")]
        [TestCase("layout-size")]
        [TestCase("mask-size")]
        [TestCase("cell-size")]
        [TestCase("world-bounds")]
        [TestCase("spawn-outside")]
        [TestCase("blocked-spawn")]
        [TestCase("base64")]
        [TestCase("length")]
        [TestCase("padding")]
        public void InvalidDeliveriesFailBeforeWorldConstruction(string problem)
        {
            string json = Source;
            var bytes = new byte[2813];
            bytes[0] = 0x80;
            if (problem == "version") json = json.Replace("schemaVersion\":2", "schemaVersion\":1");
            if (problem == "identity") json = json.Replace("sceneId\":1", "sceneId\":2");
            if (problem == "layout-size") json = json.Replace("4096", "9000");
            if (problem == "mask-size") json = json.Replace("walkmaskColumns\":150", "walkmaskColumns\":149");
            if (problem == "cell-size") json = json.Replace("cellSize\":2", "cellSize\":4");
            if (problem == "world-bounds") json = json.Replace("\"worldRect\":{\"x\":50,\"y\":0,\"width\":300", "\"worldRect\":{\"x\":50,\"y\":0,\"width\":400");
            if (problem == "spawn-outside") json = json.Replace("x\":51", "x\":400");
            if (problem == "blocked-spawn") bytes[0] = 0;
            if (problem == "length") bytes = new byte[5];
            if (problem == "padding") bytes[2812] = 1;
            string mask = problem == "base64" ? "not:base64" : Convert.ToBase64String(bytes);
            var exception = Assert.Throws<InvalidOperationException>(() => CurrentMapData.Parse("main", 1u, json, mask));
            Assert.That(exception.Message, Does.Contain("main"));
        }

        [TestCase("main", 1u)]
        [TestCase("canglan-harbor", 6u)]
        [TestCase("village", 3u)]
        [TestCase("waterfall-town", 34u)]
        public void DeliveredMapBuildsMatchingTextureNavigationAndNoLegacyLayers(string key, uint scene)
        {
            var definition = CurrentMapCatalog.FindForOnline(key);
            Assert.That(definition, Is.Not.Null);
            Assert.That(CurrentMapCatalog.FindForOnline(scene), Is.SameAs(definition));
            var texture = definition.LoadTexture();
            Assert.That(texture.width, Is.GreaterThanOrEqualTo(1024));
            Assert.That(texture.height, Is.GreaterThanOrEqualTo(1024));
            Assert.That(texture.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(texture.mipmapCount, Is.EqualTo(1));
            var parent = new GameObject("CurrentMapResourceTest");
            TianyongMapInstance map = null;
            try
            {
                map = CurrentMapBuilder.Build(parent.transform, definition);
                Assert.That(map.Navigation.IsWalkable(definition.Spawn), Is.True);
                var hasEnhanced = map.Root.GetComponent<CurrentMapPlan2Scene>() != null
                    || map.Root.GetComponent<CurrentMapModularScene>() != null;
                Assert.That(map.Root.transform.childCount, Is.EqualTo(hasEnhanced ? 3 : 2));
                var ground = map.Root.transform.Find(CurrentMapBuilder.GroundName);
                Assert.That(ground.GetComponent<MeshRenderer>().sharedMaterial.mainTexture, Is.SameAs(texture));
                Assert.That(ground.GetComponent<MeshRenderer>().sharedMaterial.renderQueue,
                    Is.EqualTo((int)UnityEngine.Rendering.RenderQueue.Geometry),
                    "Even a sprite shader fallback must render the ground before character transparency.");
                Assert.That(ground.localScale, Is.EqualTo(new Vector3(definition.WorldRect.width, definition.WorldRect.height, 1)));
                Assert.That(ground.GetComponent<Collider>(), Is.Null);
                Assert.That(map.Root.GetComponentsInChildren<BoxCollider>().Length, Is.EqualTo(1));
                Assert.That(map.Root.GetComponent<CurrentMapTileStreaming>(), Is.Not.Null);
                Assert.That(map.Root.GetComponentInChildren<TianyongPaintedForeground>(), Is.Null);
                Assert.That(map.Root.GetComponentInChildren<TianyongCityNpcs>(), Is.Null);
            }
            finally { map?.Dispose(); Object.DestroyImmediate(parent); }
        }

        [Test]
        public void MissingResourceLeavesNoPartialMapUnderParent()
        {
            var registration = Registration("missing-delivery", 999u, false);
            var constructor = typeof(CurrentMapDefinition).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(MapDeliveryRegistration), typeof(string) }, null);
            var missing = (CurrentMapDefinition)constructor.Invoke(new object[] { registration, "spring" });
            var parent = new GameObject("MissingCurrentMapTest");
            try
            {
                var error = Assert.Throws<InvalidOperationException>(() => CurrentMapBuilder.Build(parent.transform, missing));
                Assert.That(error.Message, Does.Contain(missing.TexturePath));
                Assert.That(parent.transform.childCount, Is.Zero);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [TestCase("main", true)]
        [TestCase("canglan-harbor", true)]
        [TestCase("village", true)]
        [TestCase("waterfall-town", true)]
        [TestCase("main", false)]
        [TestCase("canglan-harbor", false)]
        [TestCase("village", false)]
        [TestCase("waterfall-town", false)]
        public void FarOffMapServerCorrectionRecoversToThisMapsWalkableSpawn(string key, bool explicitSpawn)
        {
            var definition = CurrentMapCatalog.FindForOnline(key);
            var navigation = definition.CreateNavigation();
            var invalid = new Vector3(-500f, 0f, -500f);
            Assert.That(navigation.TryFindNearestWalkable(invalid, out _), Is.False,
                "Exercise the recovery fallback, not the nearby-cell path.");
            var actor = new GameObject("CurrentMapRecoveryTest");
            try
            {
                actor.transform.position = explicitSpawn ? invalid : definition.Spawn;
                var controller = actor.AddComponent<TianyongPlayerController>();
                controller.Initialize(null, navigation, null, null, explicitSpawn ? definition.Spawn : (Vector3?)null);
                Assert.That(Vector3.Distance(controller.FeetPosition, definition.Spawn), Is.LessThan(.001f));
                Assert.That(controller.WarpFromServer(invalid), Is.True);
                Assert.That(navigation.IsWalkable(controller.FeetPosition), Is.True);
                Assert.That(Vector3.Distance(controller.FeetPosition, definition.Spawn), Is.LessThan(.001f));
            }
            finally { Object.DestroyImmediate(actor); }
        }

        [Test]
        public void RuntimeSceneRoundTripRebindsNavigationAndCannotRestoreOldArt()
        {
            var root = new GameObject("CurrentMapRuntimeTest");
            var actor = new GameObject("CurrentMapActorTest");
            var runtime = root.AddComponent<TianyongMapRuntime>();
            var view = new ActorView { Go = actor, Kind = ActorKind.Player, Entity = 41 };
            try
            {
                runtime.Initialize(null, null, null, null);
                GameObject previous = null;
                foreach (uint scene in new[] { 1u, 3u, 6u, 34u, 18000u, 20000u, 1u })
                {
                    Invoke(runtime, "HandleLocalPlayerChanged", (object)null);
                    Invoke(runtime, "EnterScene", scene);
                    Assert.That(previous == null, Is.True);
                    actor.transform.position = runtime.CurrentSpawn;
                    Invoke(runtime, "HandleLocalPlayerChanged", view);
                    var controller = actor.GetComponent<TianyongPlayerController>();
                    Assert.That(controller.Navigation, Is.SameAs(runtime.Map.Navigation));
                    Assert.That(controller.Navigation.IsWalkable(controller.FeetPosition), Is.True);
                    var map = runtime.Map;
                    runtime.SetTheme(TianyongTheme.Snow);
                    Assert.That(runtime.Map, Is.SameAs(map));
                    Assert.That(runtime.Appearance, Is.EqualTo("spring"));
                    Assert.That(runtime.Theme, Is.EqualTo(TianyongTheme.City));
                    previous = map.Root;
                }
                Invoke(runtime, "HandleDisconnected");
                Assert.That(runtime.Map, Is.Null);
                Assert.That(actor.GetComponent<TianyongPlayerController>().enabled, Is.False);
                Invoke(runtime, "EnterScene", 21003u);
                Assert.That(runtime.Map, Is.Null);
                Assert.That(CurrentMapCatalog.FindForOnline(21003u), Is.Null);
                Invoke(runtime, "EnterScene", 999u);
                Assert.That(runtime.Map, Is.Null);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(actor); }
        }

        [TestCase(15u)]
        [TestCase(8100u)]
        [TestCase(15000u)]
        public void AlphaDeliveredMapsAvoidSpritesDefaultOnGroundQuadAndKeepWalkableSpawn(uint sceneId)
        {
            var definition = CurrentMapCatalog.FindForOnline(sceneId);
            Assert.That(definition, Is.Not.Null);
            var parent = new GameObject($"AlphaMapGroundShaderTest_{sceneId}");
            TianyongMapInstance map = null;
            try
            {
                map = CurrentMapBuilder.Build(parent.transform, definition);
                Assert.That(map.Navigation.IsWalkable(definition.Spawn), Is.True);
                var ground = map.Root.transform.Find(CurrentMapBuilder.GroundName).GetComponent<MeshRenderer>();
                Assert.That(ground, Is.Not.Null);
                Assert.That(ground.sharedMaterial, Is.Not.Null);
                Assert.That(ground.sharedMaterial.shader.name, Is.Not.EqualTo("Sprites/Default"),
                    "Unity 7 + URP 下 MeshRenderer 使用 Sprites/Default 会因 unity_SpriteColor=(0,0,0,0) 全透明隐形。");
                Assert.That(ground.sharedMaterial.renderQueue, Is.EqualTo((int)UnityEngine.Rendering.RenderQueue.Geometry));
            }
            finally { map?.Dispose(); Object.DestroyImmediate(parent); }
        }

        [Test]
        public void Scene8100AppliesDeepRockClearColorAndResetsWhenSwitchingAway()
        {
            Assert.That(TianyongCameraController.ResolveSceneBackgroundColorOverride(8100u),
                Is.EqualTo(TianyongCameraController.Map08100DeepRockClearColor));
            Assert.That(TianyongCameraController.ResolveSceneBackgroundColorOverride(1u), Is.Null);

            var camGo = new GameObject("Map08100ClearColorTestCamera");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                var controller = new TianyongCameraController(cam);
                controller.SetTheme(TianyongTheme.City, true);
                var cityColor = cam.backgroundColor;

                controller.SetSceneBackgroundColorOverride(
                    TianyongCameraController.ResolveSceneBackgroundColorOverride(8100u));
                Color32 actual = cam.backgroundColor;
                Assert.That(actual.r, Is.EqualTo(14));
                Assert.That(actual.g, Is.EqualTo(12));
                Assert.That(actual.b, Is.EqualTo(16));

                controller.SetTheme(TianyongTheme.City, true);
                controller.SetSceneBackgroundColorOverride(
                    TianyongCameraController.ResolveSceneBackgroundColorOverride(1u));
                Assert.That(cam.backgroundColor, Is.EqualTo(cityColor));
            }
            finally { Object.DestroyImmediate(camGo); }
        }

        private static void Invoke(TianyongMapRuntime runtime, string name, params object[] arguments)
            => typeof(TianyongMapRuntime).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runtime, arguments);
    }
}
