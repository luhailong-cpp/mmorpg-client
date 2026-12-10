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
        public void InstalledBajingBodySharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(2u);
            Assert.That(spring.Revision, Is.EqualTo("bajing-continuous-20261127-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(205, 0, 70)));
            Assert.That(spring.EffectiveWorldRect.width, Is.EqualTo(420f));
            Assert.That(spring.EffectiveWorldRect.height, Is.EqualTo(420f));
            var navigation = spring.CreateNavigation();
            var centralTaiji = new Vector3(166.66667f, 0f, 200.41667f);
            Assert.That(navigation.FindPath(spring.Spawn, centralTaiji).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.IsWalkable(new Vector3(-12.5f, 0f, 198.33333f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(8184));
                Assert.That(layout.height, Is.EqualTo(5952));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/r08_c11");
                Assert.That(tile, Is.Not.Null);
                Assert.That(tile.width, Is.EqualTo(1024));
                Assert.That(tile.height, Is.EqualTo(1024));
            }

            var online = CurrentMapCatalog.FindForOnline(2u);
            Assert.That(online, Is.SameAs(spring));
            Assert.That(online.IsModern, Is.True);
            Assert.That(online.CanTravelOnline, Is.True);
            Assert.That(online.ForAppearance("spring"), Is.Not.Null);
        }

        [Test]
        public void InstalledMainCityUsesDedicatedGuiyuanAssetsAndIndependentNavigation()
        {
            var main = CurrentMapCatalog.Find(1u);
            var biyuan = CurrentMapCatalog.Find(5u);
            Assert.That(main, Is.Not.Null);
            Assert.That(biyuan, Is.Not.Null);
            Assert.That(main.Key, Is.EqualTo("main"));
            Assert.That(main.Name, Is.EqualTo("归元城"));
            Assert.That(main.Revision, Is.EqualTo("rebuild-20261204-hd4x-pure-q"));
            Assert.That(main.AssetKey, Is.EqualTo("main"));
            Assert.That(main.AssetSceneConfigId, Is.EqualTo(1u));
            Assert.That(main.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(1u), Is.SameAs(main));
            Assert.That(CurrentMapCatalog.FindForOnline("main"), Is.SameAs(main));
            Assert.That(main.SharesNavigationWith(biyuan), Is.False);
            Assert.That(main.Spawn, Is.EqualTo(new Vector3(150f, 0f, 64f)));
        }

        [Test]
        public void InstalledBiyuanBodySharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(5u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("biyuan-water-palace"));
            Assert.That(spring.Revision, Is.EqualTo("biyuan-body-20261127-v2"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(5u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("biyuan-water-palace"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(222.5f, 0f, 58.5f)));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 320f, 256f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 8f, 320f, 240f)));

            var navigation = spring.CreateNavigation();
            var mainHallDoor = new Vector3(116.25f, 0f, 186f);
            var gongPavilion = new Vector3(261.25f, 0f, 185.375f);
            var teaPavilion = new Vector3(80f, 0f, 53.5f);
            Assert.That(navigation.FindPath(spring.Spawn, mainHallDoor).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.FindPath(spring.Spawn, gongPavilion).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.FindPath(spring.Spawn, teaPavilion).Count, Is.GreaterThanOrEqualTo(2));
            // 上下 128px 衬边、荷花池、东廊边水岸、茶亭屋檐、主殿屋顶均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(160f, 0f, 252f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(160f, 0f, 4f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(200f, 0f, 143.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(245.625f, 0f, 144.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(80f, 0f, 74.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(112.5f, 0f, 216f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(5120));
                Assert.That(layout.height, Is.EqualTo(4096));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/r04_c05");
                Assert.That(tile, Is.Not.Null);
                Assert.That(tile.width, Is.EqualTo(1024));
                Assert.That(tile.height, Is.EqualTo(1024));
            }
        }

        [Test]
        public void InstalledQinglanTownSharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(4u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("qinglan-town"));
            Assert.That(spring.Revision, Is.EqualTo("qinglan-20261127-v002"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(4u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("qinglan-town"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(-83.6923828125f, 0f, -65.1943359375f)));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(-154f, -154f, 308f, 308f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(-154f, -95.197265625f, 308f, 190.39453125f)));

            var navigation = spring.CreateNavigation();
            var centralStoneBridge = new Vector3(-22.7841796875f, 0f, -14.0615234375f);
            var neCourtyard = new Vector3(82.865234375f, 0f, 40.455078125f);
            var nwWoodBridge = new Vector3(-81.4365234375f, 0f, 40.0791015625f);
            var seWoodBridge = new Vector3(64.4423828125f, 0f, -62.9384765625f);
            Assert.That(navigation.FindPath(spring.Spawn, centralStoneBridge).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.FindPath(spring.Spawn, neCourtyard).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.FindPath(spring.Spawn, nwWoodBridge).Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(navigation.FindPath(spring.Spawn, seWoodBridge).Count, Is.GreaterThanOrEqualTo(2));
            // 上下透明留白、溪流、西南牌坊屋顶、西市桌摊、北圃菜地、东北主殿屋顶均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(0f, 0f, 123.921875f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(0f, 0f, -124.22265625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(-17.14453125f, 0f, -27.97265625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(-108.8828125f, 0f, -57.298828125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(-63.765625f, 0f, -11.8056640625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(-23.912109375f, 0f, 56.998046875f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(97.15234375f, 0f, 68.27734375f)), Is.False);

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
                new Vector3(196.266330985f, 0f, 44.4445403606f), // 船厂前场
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
        public void InstalledLingheFerrySharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(7u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("linghe-ferry"));
            Assert.That(spring.Name, Is.EqualTo("灵禾渡"));
            Assert.That(spring.Revision, Is.EqualTo("linghe-ferry-20261128-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(7u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("linghe-ferry"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(56.667327880859375f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(134.8682403564453f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, -56.2139892578125f, 348.1640625f, 464.21875f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 0f, 340.00396728515625f, 408.0047607421875f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(41.08381271362305f, 0f, 92.93441772460938f),  // 西南太极牌坊
                new Vector3(129.20150756835938f, 0f, 155.2684783935547f), // 西渡口栈桥
                new Vector3(55.53398132324219f, 0f, 268.03646087646484f), // 双粮仓西前场
                new Vector3(138.26828002929688f, 0f, 307.1369171142578f), // 西北农舍石阶
                new Vector3(170.00198364257812f, 0f, 240.26947021484375f),// 主木桥桥面
                new Vector3(279.9365997314453f, 0f, 270.8698272705078f),  // 东主屋月台
                new Vector3(250.46958923339844f, 0f, 336.3205909729004f), // 东北水车坊门前
                new Vector3(248.20289611816406f, 0f, 173.68535995483398f),// 东渡口栈桥
                new Vector3(285.60333251953125f, 0f, 194.65227127075195f),// 东岸小屋前
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 河道、乌篷船、粮仓木车、主桥护栏、东渡口凉亭以及右/底/右下透明填充边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(164.3352508544922f, 0f, 323.00376892089844f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(173.4020233154297f, 0f, 156.40182495117188f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(70.83415985107422f, 0f, 264.0697479248047f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(170.00198364257812f, 0f, 248.76956939697266f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(170.00198364257812f, 0f, 232.33604431152344f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(249.33624267578125f, 0f, 184.16881561279297f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(344.0840148925781f, 0f, 204.00238037109375f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(170.00198364257812f, 0f, -28.333663940429688f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(344.0840148925781f, 0f, -28.333663940429688f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(6144));
                Assert.That(layout.height, Is.EqualTo(8192));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                foreach (var tileId in new[] { "r01_c01", "r01_c06", "r08_c01", "r08_c06" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                }
            }
        }

        [Test]
        public void InstalledYunxiaoPalaceSharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(8u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("yunxiao-palace"));
            Assert.That(spring.Name, Is.EqualTo("云霄天宫"));
            Assert.That(spring.Revision, Is.EqualTo("yunxiao-palace-20261128-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(8u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("yunxiao-palace"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(80f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(73f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 192f, 192f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 0f, 192f, 192f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(20f, 0f, 6f),          // 西南入山石道
                new Vector3(33.25f, 0f, 24f),      // 西南山门门洞
                new Vector3(57.5f, 0f, 93.5f),     // 练功场中庭
                new Vector3(37.5f, 0f, 117f),      // 练功房后露台
                new Vector3(51f, 0f, 149.75f),     // 荷池拱桥
                new Vector3(33f, 0f, 147.75f),     // 荷亭前露台
                new Vector3(96f, 0f, 152.25f),     // 上跨崖桥
                new Vector3(159f, 0f, 151f),       // 主殿东前场
                new Vector3(158.25f, 0f, 109.75f), // 钟亭前平台
                new Vector3(108f, 0f, 77.75f),     // 下跨崖桥
                new Vector3(145f, 0f, 54f),        // 东南工坊庭院
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 战鼓、木人桩、荷花池水面、云海悬崖、主殿铜香炉、双节主殿侧边装饰、大钟亭内与工坊木箱均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(42f, 0f, 94.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(63f, 0f, 99f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(62f, 0f, 150f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(100f, 0f, 104.5f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(147.5f, 0f, 153f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(169f, 0f, 156f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(168.5f, 0f, 113f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(169.5f, 0f, 51f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(222.5f, 0f, 58.5f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(6144));
                Assert.That(layout.height, Is.EqualTo(6144));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                foreach (var tileId in new[] { "r01_c01", "r01_c06", "r06_c01", "r06_c06" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                }
            }
        }

        [Test]
        public void InstalledXuanyuanTombF1SharesNavigationAcrossFestivalsAndEnablesOnlineTravel()
        {
            var spring = CurrentMapCatalog.Find(10u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("xuanyuan-tomb-f1"));
            Assert.That(spring.Name, Is.EqualTo("轩辕坟一层"));
            Assert.That(spring.Revision, Is.EqualTo("xuanyuan-tomb-f1-hd4x-20261202-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(10u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("xuanyuan-tomb-f1"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(90f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(55f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 200f, 120f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 8.9453125f, 172.9296875f, 111.0546875f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(71.68f, 0f, 101.25f),   // 北侧供台门廊
                new Vector3(107.42f, 0f, 92.27f),   // 东北高台
                new Vector3(51.56f, 0f, 71.95f),    // 左侧石阶中段
                new Vector3(130.86f, 0f, 76.05f),   // 右侧石阶中段
                new Vector3(137.5f, 0f, 68.83f),    // 东侧下层平台
                new Vector3(21.88f, 0f, 56.72f),    // 西侧深坑南通道
                new Vector3(56.64f, 0f, 37.58f),    // 西南长沟外通道
                new Vector3(143.75f, 0f, 32.89f),   // 东南洞口通道
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 双节供台、左坑、中央巨骨、前后长沟、东南双节道具、石柱与右底填充边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(51.56f, 0f, 91.48f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(22.46f, 0f, 66.88f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(96.88f, 0f, 67.66f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(54.69f, 0f, 50.08f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(119.53f, 0f, 47.73f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(150f, 0f, 45.78f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(146.88f, 0f, 39.53f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(158.79f, 0f, 34.45f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(183.59f, 0f, 61.41f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(78.125f, 0f, 4.375f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(3840));
                Assert.That(layout.height, Is.EqualTo(2304));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                foreach (var tileId in new[] { "r01_c01", "r01_c10", "r06_c01", "r06_c10" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null);
                    Assert.That(tile.width, Is.EqualTo(1024));
                    Assert.That(tile.height, Is.EqualTo(1024));
                }
            }
        }

        [Test]
        public void InstalledMap19002SharesNavigationAcrossFestivalsAndCoversBridgesCourtyardsAndEntries()
        {
            var spring = CurrentMapCatalog.Find(19002u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("map19002"));
            Assert.That(spring.Name, Is.EqualTo("地图 19002"));
            Assert.That(spring.Revision, Is.EqualTo("pc19002-hd8-20261128"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(19002u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("map19002"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(177.5f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(117.5f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 280f, 200f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 12.5f, 265.625f, 187.5f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(175.78f, 0f, 150f),          // 望星阁圆台
                new Vector3(201.56f, 0f, 150.78f),       // 望星阁石阶
                new Vector3(259.375f, 0f, 123.4375f),    // 东侧大道末端
                new Vector3(129.6875f, 0f, 116.015625f), // 中央石拱桥
                new Vector3(75.78125f, 0f, 176.171875f), // 西北山门上院
                new Vector3(40.625f, 0f, 120.3125f),     // 西岸商街中庭
                new Vector3(46.09375f, 0f, 95.3125f),    // 月洞门门洞
                new Vector3(60.15625f, 0f, 61.71875f),   // 西南木桥
                new Vector3(134.375f, 0f, 21.875f),      // 南侧主入口大道
                new Vector3(209.375f, 0f, 67.96875f),    // 东南作坊圆庭
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 望星阁本体、太湖石花坛、莲池水面、瀑布深潭、水井及右/底填充边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(210.9375f, 0f, 170.3125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(219.53125f, 0f, 134.375f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(117.1875f, 0f, 78.90625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(37.5f, 0f, 37.890625f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(232.421875f, 0f, 57.8125f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(273.4375f, 0f, 106.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(132.8125f, 0f, 5.46875f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(3584));
                Assert.That(layout.height, Is.EqualTo(2560));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                foreach (var tileId in new[] { "r01_c01", "r01_c07", "r05_c01", "r05_c07" })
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
        public void InstalledMap10100SharesNavigationAcrossFestivalsAndPreservesAlpha()
        {
            var spring = CurrentMapCatalog.Find(10100u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("map10100"));
            Assert.That(spring.Name, Is.EqualTo("地图 10100"));
            Assert.That(spring.Revision, Is.EqualTo("pc10100-hd8-20261128"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(10100u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("map10100"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn.x, Is.EqualTo(113.75f).Within(0.001f));
            Assert.That(spring.Spawn.y, Is.EqualTo(0f));
            Assert.That(spring.Spawn.z, Is.EqualTo(83.75f).Within(0.001f));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 200f, 120f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 15.234375f, 183.3203125f, 104.765625f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(34.25f, 0f, 36.25f),    // 左下阶梯北侧平台
                new Vector3(33.25f, 0f, 30.25f),    // 左下阶梯南侧平台
                new Vector3(7.25f, 0f, 52.25f),     // 西端外弯
                new Vector3(43.25f, 0f, 45.25f),    // 西南鞭炮下方通道
                new Vector3(56.25f, 0f, 64.25f),    // 西侧主岔口
                new Vector3(97.75f, 0f, 106.25f),   // 北端山顶主弯
                new Vector3(146.75f, 0f, 69.25f),   // 东侧折返北端
                new Vector3(148.75f, 0f, 58.75f),   // 东侧折返弯头
                new Vector3(82.25f, 0f, 26.75f),    // 南端底部大弯
                new Vector3(175.25f, 0f, 80.25f),   // 东端石门洞口内廊
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), "Path did not reach " + target);
            }
            // 下沉阶梯、西谷尖峰、深谷裂隙、春节地面鞭炮/福垫、石门双柱与右/底透明补边均应阻挡。
            Assert.That(navigation.IsWalkable(new Vector3(34.25f, 0f, 33.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(44.25f, 0f, 64.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(80.25f, 0f, 83.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(78.25f, 0f, 38.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(46.25f, 0f, 32.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(42.75f, 0f, 47.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(96.25f, 0f, 80.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(116.75f, 0f, 50.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(171.25f, 0f, 82.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(179.75f, 0f, 80.25f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(191.25f, 0f, 74.75f)), Is.False);
            Assert.That(navigation.IsWalkable(new Vector3(90.25f, 0f, 7.75f)), Is.False);

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(2560));
                Assert.That(layout.height, Is.EqualTo(1536));
                Assert.That(layout.mipmapCount, Is.EqualTo(1));
                Assert.That(layout.format, Is.EqualTo(TextureFormat.RGBA32));
                foreach (var tileId in new[] { "r01_c01", "r01_c05", "r03_c01", "r03_c05" })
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
        public void InstalledBatch20261129MapsShareNavigationAcrossFestivalsAndTingzhuSupports144AlphaTiles()
        {
            var specs = new[]
            {
                (id: 11u, key: "xuanyuan-tomb-f2", name: "轩辕坟二层", rev: "xuanyuan-tomb-f2-hd4x-20261202-v002", alpha: false,
                    lw: 3072, lh: 2048, cornerTile: "r06_c09", tilePx: 1024,
                    walk: new[] { new Vector3(96.25f, 0f, 95.75f), new Vector3(21.25f, 0f, 59.25f), new Vector3(75.25f, 0f, 54.25f), new Vector3(73.25f, 0f, 23.75f), new Vector3(154.25f, 0f, 56.75f) },
                    block: new[] { new Vector3(96.25f, 0f, 102.75f), new Vector3(115.75f, 0f, 99.75f), new Vector3(96.25f, 0f, 68.25f), new Vector3(70.25f, 0f, 34.75f), new Vector3(187.75f, 0f, 61.25f) }),
                (id: 12u, key: "hefeng-water-pavilion", name: "荷风水榭", rev: "hefeng-water-pavilion-20261128-v002", alpha: false,
                    lw: 3072, lh: 2560, cornerTile: "r05_c06", tilePx: 1024,
                    walk: new[] { new Vector3(131.25f, 0f, 197.25f), new Vector3(66.25f, 0f, 157.75f), new Vector3(74.25f, 0f, 123.75f), new Vector3(145.25f, 0f, 61.25f), new Vector3(133.75f, 0f, 53.75f), new Vector3(227.25f, 0f, 70.25f) },
                    block: new[] { new Vector3(33.75f, 0f, 175.75f), new Vector3(36.75f, 0f, 117.75f), new Vector3(179.75f, 0f, 114.25f), new Vector3(158.25f, 0f, 78.75f), new Vector3(237.75f, 0f, 102.25f) }),
                (id: 13u, key: "xuanchao-marsh", name: "玄潮泽", rev: "xuanchao-marsh-20261128-v001", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r04_c04", tilePx: 1024,
                    walk: new[] { new Vector3(20.5f, 0f, 9.5f), new Vector3(86.5f, 0f, 127.5f), new Vector3(172.5f, 0f, 154.5f), new Vector3(235.5f, 0f, 184.5f), new Vector3(186.5f, 0f, 261.5f) },
                    block: new[] { new Vector3(64.5f, 0f, 264.5f), new Vector3(162.5f, 0f, 238.5f), new Vector3(108.5f, 0f, 127.5f), new Vector3(267.5f, 0f, 201.5f), new Vector3(227.5f, 0f, 94.5f) }),
                (id: 14u, key: "tingzhu-village", name: "听竹里", rev: "tingzhu-village-20261128-v001", alpha: true,
                    lw: 3072, lh: 3072, cornerTile: "r12_c12", tilePx: 1024,
                    walk: new[] { new Vector3(77.25f, 0f, 5.147705f), new Vector3(56.25f, 0f, 38.147705f), new Vector3(75.75f, 0f, 109.147705f), new Vector3(127.75f, 0f, 114.647705f), new Vector3(137.75f, 0f, 130.147705f), new Vector3(106.25f, 0f, 56.147705f), new Vector3(141.25f, 0f, 39.647705f) },
                    block: new[] { new Vector3(78.75f, 0f, 129.147705f), new Vector3(124.25f, 0f, 82.647705f), new Vector3(66.25f, 0f, 17.647705f), new Vector3(132.25f, 0f, 100.647705f), new Vector3(154.25f, 0f, 72.147705f) }),
                (id: 19000u, key: "map19000", name: "地图 19000", rev: "pc19000-hd4x-20261202-v001", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r07_c07", tilePx: 1024,
                    walk: new[] { new Vector3(46.25f, 0f, 117.75f), new Vector3(32.25f, 0f, 84.75f), new Vector3(126.75f, 0f, 96.75f), new Vector3(133.75f, 0f, 45.25f) },
                    block: new[] { new Vector3(39.25f, 0f, 135.75f), new Vector3(76.75f, 0f, 122.25f), new Vector3(99.25f, 0f, 127.75f), new Vector3(124.25f, 0f, 115.25f), new Vector3(78.25f, 0f, 34.75f) }),
                (id: 15u, key: "yunyin-estate", name: "云隐仙府", rev: "yunyin-estate-20261128-v001", alpha: true,
                    lw: 4096, lh: 2048, cornerTile: "r02_c04", tilePx: 1024,
                    walk: new[] { new Vector3(64.25f, 0f, 18.25f), new Vector3(53.25f, 0f, 76.75f), new Vector3(69.75f, 0f, 89.25f), new Vector3(118.25f, 0f, 98.25f), new Vector3(156.25f, 0f, 91.25f), new Vector3(180.25f, 0f, 50.25f), new Vector3(196.25f, 0f, 82.25f) },
                    block: new[] { new Vector3(54.25f, 0f, 58.25f), new Vector3(53.25f, 0f, 82.25f), new Vector3(68.25f, 0f, 96.25f), new Vector3(156.25f, 0f, 100.25f), new Vector3(184.25f, 0f, 92.25f), new Vector3(232.25f, 0f, 64.25f), new Vector3(120.25f, 0f, 2.25f) }),
                (id: 8000u, key: "map08000", name: "地图 08000", rev: "pc08000-taiji-hd4x-20261202", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r06_c08", tilePx: 1024,
                    walk: new[] { new Vector3(96.25f, 0f, 28.25f), new Vector3(13.25f, 0f, 96.25f), new Vector3(52.25f, 0f, 52.25f), new Vector3(65.25f, 0f, 72.25f), new Vector3(166.25f, 0f, 62.25f), new Vector3(176.25f, 0f, 115.25f), new Vector3(166.25f, 0f, 138.25f), new Vector3(33.25f, 0f, 96.25f), new Vector3(70.75f, 0f, 133.25f) },
                    block: new[] { new Vector3(32.25f, 0f, 55.25f), new Vector3(98.25f, 0f, 82.25f), new Vector3(132.25f, 0f, 95.25f), new Vector3(167.25f, 0f, 123.25f), new Vector3(159.25f, 0f, 28.25f), new Vector3(176.25f, 0f, 28.25f), new Vector3(112.25f, 0f, 64.25f), new Vector3(70.25f, 0f, 139.25f) }),
                (id: 16u, key: "palace-gallery", name: "宫观阶台", rev: "palace-gallery-hd4-20261202-v001", alpha: false,
                    lw: 2560, lh: 1536, cornerTile: "r06_c10", tilePx: 1024,
                    walk: new[] { new Vector3(20.25f, 0f, 36.25f), new Vector3(58.25f, 0f, 31.25f), new Vector3(62.25f, 0f, 76.25f), new Vector3(37.25f, 0f, 90.25f), new Vector3(74.25f, 0f, 111.25f), new Vector3(93.25f, 0f, 102.25f), new Vector3(126.25f, 0f, 104.25f), new Vector3(138.25f, 0f, 76.25f), new Vector3(134.25f, 0f, 28.25f) },
                    block: new[] { new Vector3(36.25f, 0f, 16.25f), new Vector3(124.25f, 0f, 19.25f), new Vector3(38.25f, 0f, 35.25f), new Vector3(77.25f, 0f, 35.25f), new Vector3(93.25f, 0f, 112.25f), new Vector3(156.25f, 0f, 76.25f), new Vector3(186.25f, 0f, 60.25f), new Vector3(100.25f, 0f, 4.25f) }),
                (id: 8200u, key: "map08200", name: "地图 08200", rev: "pc08200-hd4x-20261202", alpha: true,
                    lw: 5120, lh: 3072, cornerTile: "r06_c10", tilePx: 1024,
                    walk: new[] { new Vector3(19.25f, 0f, 58.25f), new Vector3(96.25f, 0f, 98.25f), new Vector3(86.25f, 0f, 56.25f), new Vector3(118.25f, 0f, 60.25f), new Vector3(48.25f, 0f, 36.25f), new Vector3(72.25f, 0f, 22.25f), new Vector3(140.25f, 0f, 48.25f), new Vector3(158.25f, 0f, 55.25f) },
                    block: new[] { new Vector3(10.25f, 0f, 60.25f), new Vector3(27.25f, 0f, 62.25f), new Vector3(98.25f, 0f, 86.25f), new Vector3(90.25f, 0f, 66.25f), new Vector3(134.25f, 0f, 70.25f), new Vector3(134.25f, 0f, 56.25f), new Vector3(156.25f, 0f, 62.25f), new Vector3(70.25f, 0f, 33.25f), new Vector3(188.25f, 0f, 60.25f), new Vector3(65.25f, 0f, 71.75f), new Vector3(93.25f, 0f, 32.75f), new Vector3(115.75f, 0f, 69.25f), new Vector3(156.25f, 0f, 54.75f) }),
                (id: 22u, key: "xuanyuan-tomb-f3", name: "轩辕坟三层", rev: "xuanyuan-tomb-f3-hd4x-20261202-v004", alpha: true,
                    lw: 4095, lh: 2457, cornerTile: "r06_c10", tilePx: 1024,
                    walk: new[] { new Vector3(88.25f, 0f, 22.25f), new Vector3(50.25f, 0f, 43.25f), new Vector3(16.25f, 0f, 56.25f), new Vector3(54.25f, 0f, 64.25f), new Vector3(88.25f, 0f, 81.25f), new Vector3(98.25f, 0f, 102.25f), new Vector3(108.25f, 0f, 65.25f), new Vector3(144.25f, 0f, 82.25f), new Vector3(160.25f, 0f, 64.25f), new Vector3(124.25f, 0f, 42.25f) },
                    block: new[] { new Vector3(44.25f, 0f, 80.25f), new Vector3(68.25f, 0f, 22.25f), new Vector3(80.25f, 0f, 88.25f), new Vector3(94.25f, 0f, 74.25f), new Vector3(56.25f, 0f, 56.25f), new Vector3(76.25f, 0f, 40.25f), new Vector3(136.25f, 0f, 64.25f), new Vector3(136.25f, 0f, 78.25f), new Vector3(186.25f, 0f, 60.25f) }),
                (id: 23u, key: "beihai-beach", name: "北海沙滩", rev: "beihai-beach-hd4x-20261202-v001", alpha: false,
                    lw: 4096, lh: 4096, cornerTile: "r08_c08", tilePx: 1024,
                    walk: new[] { new Vector3(78.25f, 0f, 122.25f), new Vector3(88.25f, 0f, 36.25f), new Vector3(14.25f, 0f, 48.25f), new Vector3(108.25f, 0f, 132.25f), new Vector3(144.25f, 0f, 136.25f), new Vector3(118.25f, 0f, 106.25f), new Vector3(128.25f, 0f, 76.25f), new Vector3(102.25f, 0f, 53.25f), new Vector3(139.25f, 0f, 67.25f), new Vector3(148.25f, 0f, 94.25f) },
                    block: new[] { new Vector3(28.25f, 0f, 124.25f), new Vector3(24.25f, 0f, 82.25f), new Vector3(16.25f, 0f, 58.25f), new Vector3(44.25f, 0f, 54.25f), new Vector3(62.25f, 0f, 96.25f), new Vector3(68.25f, 0f, 28.25f), new Vector3(132.25f, 0f, 102.25f), new Vector3(158.25f, 0f, 80.25f), new Vector3(80.25f, 0f, 10.25f) }),
                (id: 24u, key: "wuming-town", name: "无名小镇", rev: "wuming-town-1to1-20261204", alpha: false,
                    lw: 3072, lh: 3584, cornerTile: "r14_c12", tilePx: 1024,
                    walk: new[] { new Vector3(55.25f, 0f, 55.25f), new Vector3(32.25f, 0f, 45.25f), new Vector3(62.25f, 0f, 42.25f), new Vector3(124.25f, 0f, 48.25f), new Vector3(174.25f, 0f, 30.25f), new Vector3(166.25f, 0f, 150.25f), new Vector3(184.25f, 0f, 166.25f), new Vector3(105.25f, 0f, 138.25f), new Vector3(134.25f, 0f, 204.25f), new Vector3(124.25f, 0f, 232.25f), new Vector3(56.25f, 0f, 198.25f) },
                    block: new[] { new Vector3(54.25f, 0f, 222.25f), new Vector3(84.25f, 0f, 204.25f), new Vector3(136.25f, 0f, 196.25f), new Vector3(150.25f, 0f, 160.25f), new Vector3(34.25f, 0f, 136.25f), new Vector3(142.25f, 0f, 90.25f), new Vector3(148.25f, 0f, 48.25f), new Vector3(24.25f, 0f, 24.25f), new Vector3(196.25f, 0f, 120.25f), new Vector3(100.25f, 0f, 0.25f) }),
                (id: 26u, key: "yunqi-island", name: "云栖仙岛", rev: "yunqi-island-hd8x-20261127", alpha: false,
                    lw: 4608, lh: 4096, cornerTile: "r08_c09", tilePx: 1024,
                    walk: new[] { new Vector3(148.125f, 0f, 177.25f), new Vector3(63.75f, 0f, 206.3125f), new Vector3(52.5f, 0f, 229.125f), new Vector3(70.0f, 0f, 56.625f), new Vector3(202.65625f, 0f, 229.4375f), new Vector3(244.0625f, 0f, 246.0f), new Vector3(254.6875f, 0f, 204.4375f), new Vector3(234.0625f, 0f, 150.375f), new Vector3(200.3125f, 0f, 97.09375f), new Vector3(241.875f, 0f, 70.6875f) },
                    block: new[] { new Vector3(65.625f, 0f, 171.625f), new Vector3(127.5f, 0f, 179.125f), new Vector3(253.4375f, 0f, 193.65625f), new Vector3(262.5f, 0f, 67.875f), new Vector3(285.625f, 0f, 143.5f), new Vector3(140.625f, 0f, 15.375f) }),
                (id: 1u, key: "main", name: "归元城", rev: "rebuild-20261204-hd4x-pure-q", alpha: false,
                    lw: 8192, lh: 4096, cornerTile: "r10_c20", tilePx: 2048,
                    walk: new[] { new Vector3(35f, 0f, 132.5f), new Vector3(40f, 0f, 103.75f), new Vector3(208f, 0f, 96f), new Vector3(273.75f, 0f, 140.625f), new Vector3(65f, 0f, 70.625f), new Vector3(240f, 0f, 28f), new Vector3(266f, 0f, 21f), new Vector3(131f, 0f, 11f), new Vector3(29f, 0f, 20f) },
                    block: new[] { new Vector3(56f, 0f, 96f), new Vector3(32f, 0f, 48f), new Vector3(140f, 0f, 103.75f), new Vector3(208f, 0f, 122.5f), new Vector3(240f, 0f, 120f), new Vector3(144f, 0f, 35f), new Vector3(240f, 0f, 72f), new Vector3(53.125f, 0f, 24f) }),
                (id: 2000u, key: "map02000", name: "地图 02000", rev: "map09-02000-1to1-20261204", alpha: false,
                    lw: 2816, lh: 3072, cornerTile: "r12_c11", tilePx: 1024,
                    walk: new[] { new Vector3(225f, 0f, 356f), new Vector3(80f, 0f, 256f), new Vector3(80f, 0f, 224f), new Vector3(164f, 0f, 168f), new Vector3(84f, 0f, 126f), new Vector3(50f, 0f, 134f), new Vector3(104f, 0f, 84f), new Vector3(256f, 0f, 56f) },
                    block: new[] { new Vector3(64f, 0f, 336f), new Vector3(184f, 0f, 272f), new Vector3(168f, 0f, 216f), new Vector3(168f, 0f, 96f), new Vector3(32f, 0f, 224f), new Vector3(200f, 0f, 184f), new Vector3(56f, 0f, 72f), new Vector3(208f, 0f, 72f), new Vector3(160f, 0f, 16f) }),
                (id: 4000u, key: "map04000", name: "地图 04000", rev: "pc04000-hd4x-20261202-v001", alpha: false,
                    lw: 3584, lh: 4096, cornerTile: "r08_c07", tilePx: 2048,
                    walk: new[] { new Vector3(170f, 0f, 246f), new Vector3(72f, 0f, 192f), new Vector3(104f, 0f, 192f), new Vector3(168f, 0f, 118f), new Vector3(192f, 0f, 80f), new Vector3(104f, 0f, 88f), new Vector3(48f, 0f, 80f), new Vector3(114f, 0f, 8f), new Vector3(168f, 0f, 24f) },
                    block: new[] { new Vector3(64f, 0f, 240f), new Vector3(160f, 0f, 208f), new Vector3(176f, 0f, 160f), new Vector3(104f, 0f, 124f), new Vector3(122f, 0f, 200f), new Vector3(88f, 0f, 64f), new Vector3(32f, 0f, 24f), new Vector3(208f, 0f, 60f) }),
                (id: 6000u, key: "map06000", name: "地图 06000", rev: "pc06000-lindi-hd4x-nearfix-20261205", alpha: false,
                    lw: 2560, lh: 1536, cornerTile: "r06_c10", tilePx: 1024,
                    walk: new[] { new Vector3(80f, 0f, 86f), new Vector3(40f, 0f, 74f), new Vector3(127f, 0f, 72f), new Vector3(80f, 0f, 50f), new Vector3(112f, 0f, 40f), new Vector3(80f, 0f, 26f), new Vector3(64f, 0f, 19f), new Vector3(18f, 0f, 8f) },
                    block: new[] { new Vector3(20f, 0f, 84f), new Vector3(80f, 0f, 64f), new Vector3(104f, 0f, 60f), new Vector3(80f, 0f, 40f), new Vector3(96f, 0f, 38f), new Vector3(128f, 0f, 10f), new Vector3(4f, 0f, 48f), new Vector3(156f, 0f, 48f) }),
                (id: 11005u, key: "map11005", name: "回潮埠", rev: "pc11005-full-density-20261204-v001", alpha: false,
                    lw: 2560, lh: 1792, cornerTile: "r07_c10", tilePx: 2048,
                    walk: new[] { new Vector3(39.9547f, 0f, 80.9815f), new Vector3(80.4547f, 0f, 133.9815f), new Vector3(167.4547f, 0f, 148.4815f), new Vector3(163.4547f, 0f, 80.9815f), new Vector3(150.4547f, 0f, 35.9815f), new Vector3(271.9547f, 0f, 151.9815f), new Vector3(258.4547f, 0f, 55.9815f), new Vector3(258.9547f, 0f, 42.9815f) },
                    block: new[] { new Vector3(146.4547f, 0f, 189.9815f), new Vector3(169.9547f, 0f, 23.4815f), new Vector3(166.4547f, 0f, 119.9815f), new Vector3(316.4547f, 0f, 119.9815f) }),
                (id: 24000u, key: "map24000", name: "地图 24000", rev: "festival24000hd4xnf1s499m496", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r07_c07", tilePx: 2048,
                    walk: new[] { new Vector3(-63.25f, 0f, 60.5f), new Vector3(-38.5f, 0f, 37.125f), new Vector3(12.375f, 0f, 11f), new Vector3(4.125f, 0f, -19.25f), new Vector3(22f, 0f, -50.875f), new Vector3(0f, 0f, -64.625f) },
                    block: new[] { new Vector3(-16.5f, 0f, 55f), new Vector3(33f, 0f, 11f), new Vector3(-44f, 0f, 22f), new Vector3(-38.5f, 0f, -33f), new Vector3(33f, 0f, 35.75f), new Vector3(44f, 0f, -22f), new Vector3(-60.5f, 0f, -44f), new Vector3(0f, 0f, 72.875f), new Vector3(0f, 0f, -72.875f) }),
                (id: 27u, key: "taixuan-temple", name: "太玄道观", rev: "taixuan-temple-dual-20261127-v001", alpha: true,
                    lw: 4096, lh: 4096, cornerTile: "r04_c04", tilePx: 1024,
                    walk: new[] { new Vector3(22.5f, 0f, 15f), new Vector3(45f, 0f, 27.5f), new Vector3(80f, 0f, 32.5f), new Vector3(77.5f, 0f, 50f), new Vector3(47.5f, 0f, 117.5f), new Vector3(117.5f, 0f, 72.5f), new Vector3(115f, 0f, 92.5f), new Vector3(116.25f, 0f, 116.25f) },
                    block: new[] { new Vector3(55f, 0f, 50f), new Vector3(105f, 0f, 50f), new Vector3(62.5f, 0f, 46.25f), new Vector3(93.75f, 0f, 46.25f), new Vector3(32.5f, 0f, 45f), new Vector3(87.5f, 0f, 100f), new Vector3(121.25f, 0f, 125f), new Vector3(3.90625f, 0f, 80f) }),
                (id: 60000u, key: "map60000", name: "地图 60000", rev: "pc60000-double-halls-hd4x-close-detail-20261204", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r06_c08", tilePx: 1024,
                    walk: new[] { new Vector3(112.5f, 0f, 42.5f), new Vector3(130f, 0f, 50f), new Vector3(30f, 0f, 35f), new Vector3(68.75f, 0f, 52.5f), new Vector3(75f, 0f, 62.5f), new Vector3(100f, 0f, 61.25f), new Vector3(47.5f, 0f, 77.5f), new Vector3(106.25f, 0f, 76.25f), new Vector3(80f, 0f, 97.5f) },
                    block: new[] { new Vector3(90f, 0f, 75f), new Vector3(87.5f, 0f, 47.5f), new Vector3(32.5f, 0f, 80f), new Vector3(52.5f, 0f, 90f), new Vector3(135f, 0f, 80f), new Vector3(25f, 0f, 55f), new Vector3(70f, 0f, 77.5f), new Vector3(70f, 0f, 10f), new Vector3(130f, 0f, 25f) }),
                (id: 11000u, key: "map11000", name: "地图 11000", rev: "map03-festivals-v001", alpha: false,
                    lw: 1792, lh: 1280, cornerTile: "r05_c07", tilePx: 1024,
                    walk: new[] { new Vector3(16f, 0f, 145f), new Vector3(144f, 0f, 135f), new Vector3(42f, 0f, 92f), new Vector3(142f, 0f, 93f), new Vector3(174f, 0f, 50f), new Vector3(168f, 0f, 27f), new Vector3(24f, 0f, 24f), new Vector3(92f, 0f, 38f) },
                    block: new[] { new Vector3(110f, 0f, 156f), new Vector3(200f, 0f, 70f), new Vector3(78f, 0f, 128f), new Vector3(108f, 0f, 90f), new Vector3(156f, 0f, 104f), new Vector3(72f, 0f, 20f), new Vector3(216f, 0f, 80f), new Vector3(110f, 0f, 4f) }),
                (id: 28u, key: "wulong-cavern", name: "五龙窟", rev: "map20-wulong-hd-20261202-v003", alpha: false,
                    lw: 5120, lh: 3072, cornerTile: "r06_c10", tilePx: 1024,
                    walk: new[] { new Vector3(12f, 0f, 43f), new Vector3(68f, 0f, 22.5f), new Vector3(114f, 0f, 46f), new Vector3(53f, 0f, 72f), new Vector3(68f, 0f, 81.5f), new Vector3(138f, 0f, 62f) },
                    block: new[] { new Vector3(32f, 0f, 44f), new Vector3(66f, 0f, 44f), new Vector3(88f, 0f, 82f), new Vector3(88f, 0f, 68f), new Vector3(136f, 0f, 32f), new Vector3(152f, 0f, 48f), new Vector3(80f, 0f, 6f), new Vector3(56f, 0f, 52f), new Vector3(68f, 0f, 84f), new Vector3(70f, 0f, 72f), new Vector3(102f, 0f, 48f) }),
                (id: 1000u, key: "map01000", name: "地图 01000", rev: "pc01000-lowland-near-detail-v2-20261204", alpha: false,
                    lw: 5120, lh: 3328, cornerTile: "r13_c20", tilePx: 2048,
                    walk: new[] { new Vector3(-2f, 0f, -33f), new Vector3(118f, 0f, 4f), new Vector3(146f, 0f, 2f), new Vector3(102f, 0f, 23f), new Vector3(-22f, 0f, 82f), new Vector3(-126f, 0f, -58f), new Vector3(-114f, 0f, -86f), new Vector3(-144f, 0f, -18f), new Vector3(82f, 0f, -30f) },
                    block: new[] { new Vector3(0f, 0f, -8f), new Vector3(-80f, 0f, 0f), new Vector3(60f, 0f, 8f), new Vector3(-64f, 0f, 52f), new Vector3(36f, 0f, 68f), new Vector3(4f, 0f, -64f), new Vector3(-72f, 0f, -78f), new Vector3(0f, 0f, 97f), new Vector3(0f, 0f, -97f) }),
                (id: 29u, key: "fenghuang-mountain", name: "凤凰山", rev: "map04-fenghuang-hd8000-20261128", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r08_c08", tilePx: 1024,
                    walk: new[] { new Vector3(104f, 0f, 20f), new Vector3(34f, 0f, 36f), new Vector3(92f, 0f, 66f), new Vector3(56f, 0f, 138f), new Vector3(156f, 0f, 130f), new Vector3(110f, 0f, 154f), new Vector3(110f, 0f, 199f), new Vector3(202f, 0f, 214f), new Vector3(242f, 0f, 224.5f) },
                    block: new[] { new Vector3(102f, 0f, 174f), new Vector3(110f, 0f, 120f), new Vector3(88f, 0f, 80f), new Vector3(233.5f, 0f, 224.5f), new Vector3(168f, 0f, 78f), new Vector3(62f, 0f, 212f), new Vector3(24f, 0f, 220f), new Vector3(253f, 0f, 128f), new Vector3(128f, 0f, 2f) }),
                (id: 40140u, key: "map40140", name: "地图 40140", rev: "pc40140-hd4x-20261202", alpha: false,
                    lw: 1536, lh: 1024, cornerTile: "r06_c09", tilePx: 1024,
                    walk: new[] { new Vector3(14f, 0f, 63.5f), new Vector3(37.5f, 0f, 73.5f), new Vector3(68.5f, 0f, 87.5f), new Vector3(118f, 0f, 44f), new Vector3(83f, 0f, 80.5f), new Vector3(58f, 0f, 17.5f), new Vector3(46f, 0f, 10.5f), new Vector3(90f, 0f, 30f) },
                    block: new[] { new Vector3(24f, 0f, 66f), new Vector3(14f, 0f, 36f), new Vector3(42f, 0f, 60f), new Vector3(110f, 0f, 34f), new Vector3(116f, 0f, 74f), new Vector3(148f, 0f, 48f), new Vector3(80f, 0f, 2f) }),
                (id: 30u, key: "map14-courtyard", name: "古庙庭院", rev: "pc08000-map14-courtyard-hd-v001", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r06_c08", tilePx: 1024,
                    walk: new[] { new Vector3(5.25f, 0f, 136.75f), new Vector3(185.25f, 0f, 6.75f), new Vector3(47.25f, 0f, 6.75f), new Vector3(139.25f, 0f, 132.75f), new Vector3(111.25f, 0f, 56.75f), new Vector3(5.25f, 0f, 64.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 142.75f), new Vector3(189.25f, 0f, 2.75f), new Vector3(147.25f, 0f, 142.75f), new Vector3(43.25f, 0f, 2.75f), new Vector3(73.25f, 0f, 88.75f), new Vector3(189.25f, 0f, 78.75f) }),
                (id: 3000u, key: "map03000", name: "地图 03000", rev: "pc03000-festivals-hd8-20261205-v001", alpha: false,
                    lw: 2048, lh: 2048, cornerTile: "r07_c07", tilePx: 2048,
                    walk: new[] { new Vector3(89.25f, 0f, 150.75f), new Vector3(5.25f, 0f, 32.75f), new Vector3(133.25f, 0f, 54.75f), new Vector3(17.25f, 0f, 112.75f), new Vector3(65.25f, 0f, 64.75f), new Vector3(133.25f, 0f, 112.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 158.75f), new Vector3(157.25f, 0f, 2.75f), new Vector3(157.25f, 0f, 158.75f), new Vector3(1.25f, 0f, 2.75f), new Vector3(79.25f, 0f, 80.75f), new Vector3(79.25f, 0f, 158.75f) }),
                (id: 7001u, key: "map07001", name: "地图 07001", rev: "pc07001-festivals-20261123-v001", alpha: false,
                    lw: 3072, lh: 2560, cornerTile: "r05_c06", tilePx: 1024,
                    walk: new[] { new Vector3(79.25f, 0f, 148.75f), new Vector3(15.25f, 0f, 12.75f), new Vector3(183.25f, 0f, 42.75f), new Vector3(95.25f, 0f, 54.75f), new Vector3(165.25f, 0f, 128.75f), new Vector3(27.25f, 0f, 92.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 158.75f), new Vector3(189.25f, 0f, 2.75f), new Vector3(161.25f, 0f, 158.75f), new Vector3(29.25f, 0f, 2.75f), new Vector3(109.25f, 0f, 68.75f), new Vector3(81.25f, 0f, 150.75f) }),
                (id: 8001u, key: "map08001", name: "地图 08001", rev: "pc08001-hd4x-20261124-v001", alpha: true,
                    lw: 3584, lh: 2560, cornerTile: "r05_c07", tilePx: 1024,
                    walk: new[] { new Vector3(105.25f, 0f, 104.75f), new Vector3(177.25f, 0f, 60.75f), new Vector3(105.25f, 0f, 22.75f), new Vector3(39.25f, 0f, 60.75f), new Vector3(129.25f, 0f, 64.75f), new Vector3(81.25f, 0f, 58.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 158.75f), new Vector3(221.25f, 0f, 2.75f), new Vector3(167.25f, 0f, 158.75f), new Vector3(55.25f, 0f, 2.75f), new Vector3(85.25f, 0f, 98.75f), new Vector3(221.25f, 0f, 90.75f) }),
                (id: 33009u, key: "map33009", name: "地图 33009", rev: "pc33009-festivals-20261123-v001", alpha: true,
                    lw: 2560, lh: 2048, cornerTile: "r04_c05", tilePx: 1024,
                    walk: new[] { new Vector3(71.25f, 0f, 120.75f), new Vector3(133.25f, 0f, 40.75f), new Vector3(19.25f, 0f, 46.75f), new Vector3(135.25f, 0f, 106.75f), new Vector3(77.25f, 0f, 60.75f), new Vector3(25.25f, 0f, 104.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 126.75f), new Vector3(157.25f, 0f, 2.75f), new Vector3(129.25f, 0f, 126.75f), new Vector3(29.25f, 0f, 2.75f), new Vector3(93.25f, 0f, 52.75f), new Vector3(65.25f, 0f, 112.75f) }),
                (id: 41081u, key: "map41081", name: "地图 41081", rev: "pc41081-festivals-20261123-v001", alpha: false,
                    lw: 2048, lh: 1536, cornerTile: "r03_c04", tilePx: 1024,
                    walk: new[] { new Vector3(81.25f, 0f, 88.75f), new Vector3(3.25f, 0f, 34.75f), new Vector3(69.25f, 0f, 18.75f), new Vector3(119.25f, 0f, 52.75f), new Vector3(31.25f, 0f, 78.75f), new Vector3(61.25f, 0f, 56.75f) },
                    block: new[] { new Vector3(1.25f, 0f, 94.75f), new Vector3(125.25f, 0f, 2.75f), new Vector3(97.25f, 0f, 94.75f), new Vector3(29.25f, 0f, 2.75f), new Vector3(79.25f, 0f, 38.75f), new Vector3(49.25f, 0f, 80.75f) }),
                (id: 31u, key: "dieyun-pass", name: "叠云关", rev: "dieyun-pass-hd4x-20261203", alpha: true,
                    lw: 2304, lh: 2048, cornerTile: "r08_c09", tilePx: 1024,
                    walk: new[] { new Vector3(91.192109f, 0f, 37.13579f), new Vector3(114.838313f, 0f, 48.760011f), new Vector3(85.743206f, 0f, 53.080512f), new Vector3(56.236843f, 0f, 58.944064f), new Vector3(44.824989f, 0f, 71.802709f), new Vector3(73.406048f, 0f, 85.690057f), new Vector3(74.022903f, 0f, 94.228201f) },
                    block: new[] { new Vector3(4f, 0f, 110f), new Vector3(140f, 0f, 110f), new Vector3(72f, 0f, 106f), new Vector3(34f, 0f, 58f), new Vector3(24f, 0f, 30f), new Vector3(118f, 0f, 26f), new Vector3(118f, 0f, 58f), new Vector3(72f, 0f, -6f) }),
                (id: 7000u, key: "map07000", name: "地图 07000", rev: "pc07000-hd4x-20261202", alpha: false,
                    lw: 2304, lh: 1792, cornerTile: "r07_c09", tilePx: 2048,
                    walk: new[] { new Vector3(62.25f, 0f, 45.75f), new Vector3(85.25f, 0f, 85.75f), new Vector3(38.25f, 0f, 148.75f), new Vector3(72.25f, 0f, 144.75f), new Vector3(118.25f, 0f, 199.75f), new Vector3(173.25f, 0f, 190.75f), new Vector3(187.25f, 0f, 166.75f), new Vector3(208.25f, 0f, 125.75f), new Vector3(251.25f, 0f, 105.75f), new Vector3(185.25f, 0f, 51.75f), new Vector3(233.25f, 0f, 47.75f), new Vector3(136.25f, 0f, 31.75f) },
                    block: new[] { new Vector3(45.25f, 0f, 201.75f), new Vector3(140.25f, 0f, 211.75f), new Vector3(36.25f, 0f, 123.75f), new Vector3(120.25f, 0f, 80.75f), new Vector3(192.25f, 0f, 118.75f), new Vector3(66.25f, 0f, 165.75f), new Vector3(175.25f, 0f, 205.75f), new Vector3(195.25f, 0f, 78.75f), new Vector3(145.25f, 0f, 118.75f), new Vector3(276.25f, 0f, 123.75f), new Vector3(130.25f, 0f, 1.75f) }),
                (id: 32u, key: "luting-ferry", name: "鹭汀渡", rev: "luting-ferry-v003-20261204", alpha: false,
                    lw: 2048, lh: 1280, cornerTile: "r05_c08", tilePx: 1024,
                    walk: new[] { new Vector3(12.375f, 0f, 45.6875f), new Vector3(21.75f, 0f, 26.625f), new Vector3(32.375f, 0f, 32.625f), new Vector3(44.125f, 0f, 38.875f), new Vector3(53.25f, 0f, 46.8125f), new Vector3(67.5f, 0f, 53.25f), new Vector3(80.3125f, 0f, 56.375f), new Vector3(83.125f, 0f, 57.125f), new Vector3(84.375f, 0f, 63.9375f), new Vector3(110f, 0f, 50.4375f), new Vector3(115.3125f, 0f, 74f), new Vector3(50.5f, 0f, 60.2875f), new Vector3(60.375f, 0f, 58.66625f) },
                    block: new[] { new Vector3(59.9375f, 0f, 37.9375f), new Vector3(33.8125f, 0f, 61.25f), new Vector3(82.25f, 0f, 30.9375f), new Vector3(103.75f, 0f, 23.6875f), new Vector3(19.5625f, 0f, 31.625f), new Vector3(87.625f, 0f, 67.25f), new Vector3(82.6875f, 0f, 59.8125f), new Vector3(55.0625f, 0f, 54.5725f), new Vector3(124f, 0f, 45f), new Vector3(60f, 0f, 6f) }),
                (id: 33u, key: "chitao-market", name: "赤陶集", rev: "chitao-market-hd4x-20261204", alpha: true,
                    lw: 2560, lh: 2048, cornerTile: "r08_c10", tilePx: 1024,
                    walk: new[] { new Vector3(23.3125f, 0f, 50.828125f), new Vector3(30.65625f, 0f, 79.71875f), new Vector3(36.46875f, 0f, 98.578125f), new Vector3(73.546875f, 0f, 107.171875f), new Vector3(92.203125f, 0f, 98.265625f), new Vector3(128.875f, 0f, 87.1875f), new Vector3(130.3125f, 0f, 54.140625f), new Vector3(114.15625f, 0f, 57.765625f), new Vector3(76.140625f, 0f, 61.90625f), new Vector3(72.203125f, 0f, 28.140625f) },
                    block: new[] { new Vector3(75.625f, 0f, 74.125f), new Vector3(39.578125f, 0f, 106.03125f), new Vector3(104f, 0f, 108.734375f), new Vector3(111.984375f, 0f, 69.46875f), new Vector3(122.65625f, 0f, 86.046875f), new Vector3(11.078125f, 0f, 69.265625f), new Vector3(142.125f, 0f, 51.03125f), new Vector3(155f, 0f, 64f), new Vector3(75f, 0f, 7.5f) }),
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
        public void InstalledMap23000SharesNavigationAcrossFestivalsAndPreservesFull11320x14150PixelsIn2048Tiles()
        {
            var spring = CurrentMapCatalog.Find(23000u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("map23000"));
            Assert.That(spring.Name, Is.EqualTo("地图 23000"));
            Assert.That(spring.Revision, Is.EqualTo("pc23000-hd-20261202-v003"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.FindForOnline(23000u), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            var nav = spring.CreateNavigation();
            foreach (var target in new[]
            {
                new Vector3(64.5f, 0f, 30.5f), new Vector3(30f, 0f, 61.5f), new Vector3(144f, 0f, 18f),
                new Vector3(74f, 0f, 68f), new Vector3(35.5f, 0f, 106f), new Vector3(18.5f, 0f, 212f),
                new Vector3(125f, 0f, 46f), new Vector3(135f, 0f, 77f), new Vector3(88f, 0f, 132f),
                new Vector3(124f, 0f, 118.5f), new Vector3(112.5f, 0f, 144f), new Vector3(133f, 0f, 152f),
                new Vector3(72f, 0f, 182.5f), new Vector3(140f, 0f, 184f),
            })
            {
                var path = nav.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), $"map23000 path missing to {target}");
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(2f), $"map23000 did not reach {target}");
            }
            foreach (var blocked in new[]
            {
                new Vector3(96f, 0f, 6f), new Vector3(93.5f, 0f, 22f), new Vector3(22f, 0f, 110f),
                new Vector3(62f, 0f, 146.5f), new Vector3(108f, 0f, 96f), new Vector3(155f, 0f, 86f),
                new Vector3(136f, 0f, 200f), new Vector3(184f, 0f, 112f), new Vector3(96f, 0f, 1f),
            })
                Assert.That(nav.IsWalkable(blocked), Is.False, $"map23000 expected blocked at {blocked}");

            foreach (var appearance in new[] { spring, midAutumn })
            {
                var layout = appearance.LoadTexture();
                Assert.That(layout.width, Is.EqualTo(3072));
                Assert.That(layout.height, Is.EqualTo(3584));
                Assert.That(layout.format, Is.EqualTo(TextureFormat.RGB24));
                foreach (var tileId in new[] { "r01_c01", "r14_c12" })
                {
                    var tile = Resources.Load<Texture2D>(appearance.ResourceFolder + "tiles/" + tileId);
                    Assert.That(tile, Is.Not.Null, $"map23000/{tileId}");
                    Assert.That(tile.width, Is.EqualTo(2048));
                    Assert.That(tile.height, Is.EqualTo(2048));
                    Assert.That(tile.format, Is.EqualTo(TextureFormat.RGB24));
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
        public void InstalledGuidengMarketSharesNavigationAcrossFestivalsAndCoversBridgeStreetsAndAlley()
        {
            var spring = CurrentMapCatalog.Find(9u);
            Assert.That(spring, Is.Not.Null);
            Assert.That(spring.Key, Is.EqualTo("guideng-market"));
            Assert.That(spring.Name, Is.EqualTo("桂灯集"));
            Assert.That(spring.Revision, Is.EqualTo("guideng-market-20261128-v001"));
            Assert.That(spring.Appearance, Is.EqualTo("spring"));
            Assert.That(spring.CanTravelOnline, Is.True);
            Assert.That(CurrentMapCatalog.Find("guideng-market"), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline(9u), Is.SameAs(spring));
            Assert.That(CurrentMapCatalog.FindForOnline("guideng-market"), Is.SameAs(spring));

            var midAutumn = spring.ForAppearance("mid-autumn");
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(midAutumn.CanTravelOnline, Is.True);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True);
            Assert.That(spring.ForAppearance("normal"), Is.Null);
            Assert.That(spring.Spawn, Is.EqualTo(new Vector3(85.15625f, 0f, 62.96875f)));
            Assert.That(spring.WorldRect, Is.EqualTo(new Rect(0f, 0f, 160f, 120f)));
            Assert.That(spring.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 13.3203125f, 160f, 106.6796875f)));

            var navigation = spring.CreateNavigation();
            var destinations = new[]
            {
                new Vector3(10.3515625f, 0f, 24.8828125f), // 西南石桥桥面
                new Vector3(57.03125f, 0f, 54.9609375f),   // 丝绸铺门前
                new Vector3(84.765625f, 0f, 98.90625f),    // 北巷民居庭院
                new Vector3(115.625f, 0f, 73.7109375f),    // 茶楼门前街道
                new Vector3(150.0f, 0f, 102.03125f),       // 东北木牌坊入口
                new Vector3(71.09375f, 0f, 18.828125f),    // 陶铺南街
                new Vector3(127.34375f, 0f, 32.890625f),   // 糕点铺南侧广场
            };
            foreach (var target in destinations)
            {
                var path = navigation.FindPath(spring.Spawn, target);
                Assert.That(path.Count, Is.GreaterThanOrEqualTo(2), "Path missing to " + target);
                Assert.That(Vector3.Distance(path[path.Count - 1], target), Is.LessThan(1.5f), "Path did not reach " + target);
            }

            var blocked = new[]
            {
                new Vector3(111.71875f, 0f, 41.484375f),   // 糕点铺门前木推车
                new Vector3(111.71875f, 0f, 86.40625f),    // 茶楼双节装饰内部
                new Vector3(125.0f, 0f, 46.5625f),         // 糕点铺柜台双节编辑区
                new Vector3(17.96875f, 0f, 26.25f),        // 西南石桥东南护栏
                new Vector3(87.5f, 0f, 84.0625f),          // 中央桂花树干
                new Vector3(80.0f, 0f, 6.71875f),          // 底部 341px 填充区
            };
            foreach (var point in blocked)
                Assert.That(navigation.IsWalkable(point), Is.False, "Expected blocked: " + point);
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
        [TestCase("island", 2u)]
        [TestCase("village", 3u)]
        [TestCase("biyuan-water-palace", 5u)]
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
                Assert.That(map.Root.transform.childCount, Is.EqualTo(2));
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
        [TestCase("island", true)]
        [TestCase("village", true)]
        [TestCase("biyuan-water-palace", true)]
        [TestCase("main", false)]
        [TestCase("island", false)]
        [TestCase("village", false)]
        [TestCase("biyuan-water-palace", false)]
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
                foreach (uint scene in new[] { 1u, 2u, 3u, 4u, 5u, 6u, 18000u, 20000u, 1u })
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

        [TestCase(10u)]
        [TestCase(14u)]
        [TestCase(15u)]
        [TestCase(22u)]
        [TestCase(27u)]
        [TestCase(31u)]
        [TestCase(33u)]
        [TestCase(8001u)]
        [TestCase(8100u)]
        [TestCase(8200u)]
        [TestCase(10100u)]
        [TestCase(15000u)]
        [TestCase(33009u)]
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
            Assert.That(TianyongCameraController.ResolveSceneBackgroundColorOverride(8200u), Is.Null);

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
                    TianyongCameraController.ResolveSceneBackgroundColorOverride(8200u));
                Assert.That(cam.backgroundColor, Is.EqualTo(cityColor));
            }
            finally { Object.DestroyImmediate(camGo); }
        }

        private static void Invoke(TianyongMapRuntime runtime, string name, params object[] arguments)
            => typeof(TianyongMapRuntime).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runtime, arguments);
    }
}
