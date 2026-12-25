using System.Linq;
using MmorpgClient.Game.WorldTravel;
using MmorpgClient.UI.Ugui;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class CityTravelWindowTests
    {
        private GameObject _root;
        private CityTravelWindow _window;

        [SetUp]
        public void SetUp()
        {
            CurrentMapCatalog.ReloadDeliveries();
            _root = new GameObject("TravelWindowTest", typeof(RectTransform));
            var design = QdaoUguiFactory.CreateCenteredRect("Design", _root.transform, 2560, 1080);
            _window = new CityTravelWindow(design);
            _window.SetDestinations(CityTravelUiRoot.CreateDestinations());
        }

        [TearDown]
        public void TearDown()
        {
            _window?.Hide();
            if (_root != null) Object.DestroyImmediate(_root);
            CurrentMapCatalog.ReloadDeliveries();
        }

        [Test]
        public void CurrentDualFestivalCity_SwitchesBetweenSpringAndMidAutumnAppearances()
        {
            _window.Show(2, "spring");
            Click("OpenCityTravelOptions");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(2));
            Assert.That(_window.SelectedAppearance, Is.EqualTo("spring"));
            Assert.That(_window.TravelEnabled, Is.False);
            Assert.That(FindButton("DayAppearance").gameObject.activeSelf, Is.False);
            ClickAppearance("mid-autumn");
            Assert.That(_window.SelectedAppearance, Is.EqualTo("mid-autumn"));
            Assert.That(_window.TravelEnabled, Is.True);
            _window.SetState(2, "mid-autumn", false, "");
            Assert.That(_window.TravelEnabled, Is.False);
        }

        [Test]
        public void CurrentMapTravel_EmitsChosenServerDestinationWithSpringAppearance()
        {
            uint scene = 0;
            string appearance = null;
            _window.AppearanceTravelRequested += (id, value) => { scene = id; appearance = value; };
            _window.Show(1, "spring");
            Click("OpenCityTravelOptions");
            Click("CityDestination_3");
            Click("TravelToSelectedCity");
            Assert.That(scene, Is.EqualTo(3));
            Assert.That(appearance, Is.EqualTo("spring"));
        }

        [Test]
        public void PendingTravel_DisablesDestinationAndAppearanceControls()
        {
            _window.Show(1, "spring");
            Click("OpenCityTravelOptions");
            Click("CityDestination_3");
            _window.SetState(1, "spring", true, "正在传送");
            Assert.That(_window.TravelEnabled, Is.False);
            Assert.That(FindButton("CityDestination_2").interactable, Is.False);
            Assert.That(FindButton("FestivalAppearance").interactable, Is.False);
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(3));
        }

        [Test]
        public void DynamicDestinations_OnlyListRegisteredModernIdentities()
        {
            var destinations = CityTravelUiRoot.CreateDestinations();
            Assert.That(destinations.Length, Is.EqualTo(CurrentMapCatalog.All.Count + (CurrentMapCatalog.Find(4u) == null ? 1 : 0)));
            Assert.That(destinations.Select(x => x.SceneConfigId).Distinct().Count(), Is.EqualTo(destinations.Length));
            Assert.That(destinations.Any(x => x.SceneConfigId == uint.MaxValue), Is.False);
            Assert.That(destinations.Any(x => x.SceneConfigId == 5000), Is.False);
            foreach (uint removedId in new uint[] { 2, 5, 7, 8, 9, 13, 26, 32, 8001, 11005, 19003, 33009 })
                Assert.That(destinations.Any(x => x.SceneConfigId == removedId), Is.False, "已删除地图不应出现：" + removedId);
            foreach (uint id in new uint[] { 1, 3, 4, 6, 10, 11, 12, 14, 15, 16, 22, 23, 24, 25, 27, 28, 29, 30, 31, 33, 34, 35, 1000, 1007, 2000, 3000, 4000, 6000, 7000, 7001, 8000, 8100, 8200, 9000, 10100, 11000, 15000, 18000, 19000, 19002, 20000, 23000, 23007, 24000, 40140, 41081, 50001, 60000 })
            {
                var destination = destinations.Single(x => x.SceneConfigId == id);
                Assert.That(destination.FestivalResourcePath, Does.StartWith(MapDeliveryContract.ResourceRoot));
                Assert.That(destination.HasFestival, Is.True);
                Assert.That(destination.OnlineAvailable, Is.True);
                Assert.That(destination.DefaultAppearance, Is.EqualTo("spring"));
            }
            Assert.That(destinations.All(x => x.OnlineAvailable), Is.True);
        }

        [Test]
        public void OfflineOnlyReplacementDisablesOnlineTravelWithoutLegacyFallback()
        {
            var sha = new string('a', 64);
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog { schemaVersion = 2, maps = new[] {
                new MapDeliveryRegistration {
                    key = "island", name = "Offline island fixture", sceneId = 2, revision = "online-policy-test",
                    clientOnly = true, defaultAppearance = "spring", appearances = new[] { new MapAppearanceDelivery {
                        id = "spring", artStatus = "formal_art_delivery", layoutSha256 = sha,
                        resourceRoot = MapDeliveryContract.ResourceRoot + "island/online-policy-test/spring/" + sha + "/"
                    } }
                }
            } });
            var destinations = CityTravelUiRoot.CreateDestinations();
            var island = destinations.Single(x => x.SceneConfigId == 2);
            Assert.That(island.OnlineAvailable, Is.False);
            Assert.That(island.DefaultAppearance, Is.EqualTo("spring"));
            _window.SetDestinations(destinations);
            _window.Show(1, "spring");
            Click("OpenCityTravelOptions");
            Click("CityDestination_2");
            uint requested = 0;
            _window.AppearanceTravelRequested += (id, _) => requested = id;
            Click("TravelToSelectedCity");
            Assert.That(requested, Is.Zero);
        }

        [Test]
        public void UndeliveredFourthMap_IsUnavailableEvenForDirectButtonCallbacks()
        {
            if (CurrentMapCatalog.Find(4u) != null) Assert.Ignore("地图 4 已正式注册。");
            _window.Show(1, false);
            Assert.That(FindButton("CityDestination_4").interactable, Is.False);
            Click("CityDestination_4");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(1));
            uint requested = 0;
            _window.TravelRequested += (scene, _) => requested = scene;
            Click("TravelToSelectedCity");
            Assert.That(requested, Is.Zero);
            var destination = CityTravelUiRoot.CreateDestinations().Single(x => x.SceneConfigId == 4);
            Assert.That(destination.Available, Is.False);
            Assert.That(destination.Name, Does.Contain("未开放"));
        }

        [Test]
        public void PendingTravel_RejectsDirectAppearanceCallbacksAndDestinationChanges()
        {
            _window.Show(1, "normal");
            Click("CityDestination_2");
            ClickAppearance("mid-autumn");
            _window.SetState(1, "normal", true, "正在传送");
            ClickAppearance("spring");
            Click("CityDestination_4");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(2));
            Assert.That(_window.SelectedAppearance, Is.EqualTo("mid-autumn"));
            Assert.That(FindAppearanceButton("mid-autumn").interactable, Is.False);
            Assert.That(_window.TravelEnabled, Is.False);
        }

        [Test]
        public void UndeliveredHolidayButton_CannotSelectAbsentAppearance()
        {
            _window.Show(1, "normal");
            Click("CityDestination_15000");
            var autumn = FindAppearanceButton("mid-autumn");
            Assert.That(autumn.gameObject.activeSelf, Is.False);
            autumn.onClick.Invoke();
            Assert.That(_window.SelectedAppearance, Is.EqualTo("spring"));
            Assert.That(_window.TravelEnabled, Is.True);
        }

        [Test]
        public void DynamicDestinationGrid_UsesPagedMultiColumnGridWithoutHorizontalScroll()
        {
            var destinations = Enumerable.Range(0, 25).Select(i => new CityTravelDestination
            {
                SceneConfigId = (uint)(100 + i), Name = "测试地图" + i,
                DayResourcePath = CurrentMapCatalog.Find(1u).TexturePath
            }).ToArray();
            _window.SetDestinations(destinations);
            _window.Show(100, "normal");
            Click("OpenCityTravelOptions");

            var grid = FindRect(_root.transform, "Destinations");
            Assert.That(grid.GetComponent<ScrollRect>(), Is.Null, "游历选图列表不应使用水平滑动 ScrollRect");
            Assert.That(_window.TotalPages, Is.EqualTo(2));
            Assert.That(_window.CurrentPageIndex, Is.EqualTo(0));
            Assert.That(FindText("TravelDestinationsPageLabel"), Is.EqualTo("第 1 / 2 页"));
            Assert.That(FindButton("TravelDestinationsPrevPage").interactable, Is.False);
            Assert.That(FindButton("TravelDestinationsNextPage").interactable, Is.True);
            AssertVisibleDestinations(destinations.Take(CityTravelWindow.DestinationsPerPage).ToArray());

            var firstRect = FindButton("CityDestination_100").GetComponent<RectTransform>();
            var secondRowRect = FindButton("CityDestination_105").GetComponent<RectTransform>();
            var lastOnPage0 = FindButton("CityDestination_119").GetComponent<RectTransform>();
            Assert.That(secondRowRect.anchoredPosition.y, Is.LessThan(firstRect.anchoredPosition.y));
            Assert.That(lastOnPage0.anchoredPosition.x + lastOnPage0.rect.width, Is.LessThanOrEqualTo(grid.rect.width));
            Assert.That(-lastOnPage0.anchoredPosition.y + lastOnPage0.rect.height, Is.LessThanOrEqualTo(grid.rect.height));

            Click("TravelDestinationsNextPage");
            Assert.That(_window.CurrentPageIndex, Is.EqualTo(1));
            Assert.That(FindText("TravelDestinationsPageLabel"), Is.EqualTo("第 2 / 2 页"));
            Assert.That(FindButton("TravelDestinationsPrevPage").interactable, Is.True);
            Assert.That(FindButton("TravelDestinationsNextPage").interactable, Is.False);
            AssertVisibleDestinations(destinations.Skip(CityTravelWindow.DestinationsPerPage).ToArray());

            _window.SetState(100, "normal", true, "正在传送");
            Assert.That(FindButton("TravelDestinationsPrevPage").interactable, Is.False);
            _window.SetState(100, "normal", false, "");
            Click("TravelDestinationsPrevPage");
            Assert.That(_window.CurrentPageIndex, Is.EqualTo(0));

            // 打开窗口位于第 2 页地图时自动定位到对应页
            _window.Show(122, "normal");
            Click("OpenCityTravelOptions");
            Assert.That(_window.CurrentPageIndex, Is.EqualTo(1));
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(122));
            Assert.That(FindButton("CityDestination_122").gameObject.activeInHierarchy, Is.True);

            // 单页目录自动隐藏翻页栏
            _window.SetDestinations(destinations.Take(6).ToArray());
            _window.Show(100, "normal");
            Click("OpenCityTravelOptions");
            Assert.That(_window.TotalPages, Is.EqualTo(1));
            Assert.That(FindButton("TravelDestinationsPrevPage").gameObject.activeSelf, Is.False);
            Assert.That(FindButton("TravelDestinationsNextPage").gameObject.activeSelf, Is.False);
        }

        [Test]
        public void OriginalMapEntrypoints_KeepTravelControlsReachableWithoutChangingTheirPurpose()
        {
            _window.Show(1, false);
            var options=FindButton("TravelToSelectedCity").transform.parent.gameObject;
            Assert.That(options.activeSelf, Is.False, "默认地图保持批准原稿构图");
            Click("OpenCityTravelOptions");
            Assert.That(options.activeSelf, Is.True);
            Click("CityDestination_3");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(3));
            Click("CloseCityTravelOptions");
            Assert.That(options.activeSelf, Is.False);
            int calls=0;_window.TravelRequested+=(id,festival)=>calls++;
            Click("WorldMapTrials");
            Assert.That(options.activeSelf, Is.True);
            Assert.That(calls, Is.Zero, "尚未开放的试炼入口不会假冒换景或发出错误传送");
        }

        [Test]
        public void TideBanner_UsesSnapshotAgeAndOnlyRaisesAvailableQuickTravel()
        {
            int quickTravelRequests = 0;
            _window.TideQuickTravelRequested += () => quickTravelRequests++;
            _window.Show(1, "normal");
            var banner = FindRect(_root.transform, "WorldMapTideBanner");
            var quickTravel = FindButton("WorldMapTideQuickTravel");
            Assert.That(banner.gameObject.activeInHierarchy, Is.False);

            _window.SetOverview(TideOverview(true), 10f);
            Assert.That(banner.gameObject.activeInHierarchy, Is.True);
            Assert.That(FindText("WorldMapTideHeadline"), Is.EqualTo("灵潮涌动 · 瀑布镇"));
            Assert.That(FindText("WorldMapTideCountdown"), Is.EqualTo("剩余 34:50"));
            Assert.That(quickTravel.interactable, Is.True);
            quickTravel.onClick.Invoke();
            _window.RefreshTideBanner(11f);
            Assert.That(FindText("WorldMapTideCountdown"), Is.EqualTo("剩余 34:49"));

            _window.SetState(1, "normal", true, "正在传送");
            Assert.That(quickTravel.interactable, Is.False);
            quickTravel.onClick.Invoke();
            _window.SetState(1, "normal", false, "");
            _window.SetOverview(TideOverview(false));
            Assert.That(banner.gameObject.activeInHierarchy, Is.True);
            Assert.That(FindText("WorldMapTideHeadline"), Is.EqualTo("灵潮休歇"));
            Assert.That(FindText("WorldMapTideCountdown"), Is.EqualTo("下轮倒计时 18:20"));
            Assert.That(quickTravel.gameObject.activeInHierarchy, Is.False);
            quickTravel.onClick.Invoke();

            _window.SetOverview(TideOverview(null));
            Assert.That(banner.gameObject.activeInHierarchy, Is.False);
            Assert.That(quickTravelRequests, Is.EqualTo(1));
        }

        [Test]
        public void MapPins_CoverAllNineOnlineCitiesAsIrregularButtonsAndOpenMapPreview()
        {
            _window.Show(1, "spring");
            _window.SetOverview(TideOverview(true));
            var onlinePins = _window.Root.GetComponentsInChildren<Button>(false)
                .Where(button => button.name.StartsWith("WorldMapPin_")).Select(button => button.name).ToArray();
            var expected = CurrentMapCatalog.All
                .Where(m => m.CanTravelOnline)
                .Select(m => "WorldMapPin_" + m.SceneConfigId)
                .ToArray();
            Assert.That(onlinePins, Is.EquivalentTo(expected));

            // 确认每个小城市按钮挂载了不规则多边形精确命中组件
            foreach (string pinName in expected)
            {
                var polyImage = FindButton(pinName).GetComponent<IrregularPolygonImage>();
                Assert.That(polyImage, Is.Not.Null, "小城市按钮应使用 IrregularPolygonImage：" + pinName);
                Assert.That(polyImage.NormalizedPolygon, Is.Not.Null.And.Length.GreaterThanOrEqualTo(6), pinName);
            }

            // 点击小城市不规则按钮 -> 直接打开该城市的「地图预览图」弹窗并展示预览贴图
            Click("WorldMapPin_34");
            Assert.That(_window.IsCityPreviewVisible, Is.True);
            Assert.That(_window.PreviewSceneConfigId, Is.EqualTo(34u));
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(34u));
            var previewImage = _root.GetComponentsInChildren<RawImage>(true).Single(r => r.name == "CityPreviewImage");
            Assert.That(previewImage.gameObject.activeInHierarchy, Is.True);
            Assert.That(previewImage.texture, Is.Not.Null, "点进小城市必须展示真实地图预览图");

            var pin = FindButton("WorldMapPin_34").transform;
            var badges = new[] { "WorldMapPinHeat", "WorldMapPinTide", "WorldMapPinHotspot", "WorldMapPinMerchant" };
            foreach (string badge in badges)
                Assert.That(FindRect(pin, badge).gameObject.activeInHierarchy, Is.True, badge);
            _window.SetOverview(TideOverview(null));
            foreach (string badge in badges)
                Assert.That(FindRect(pin, badge).gameObject.activeInHierarchy, Is.False, badge);
        }

        [Test]
        public void IrregularPolygonHitTest_DistinguishesInteriorAndTransparentCorners()
        {
            // 菱形不规则轮廓：中心 (0.5, 0.5) 命中，四个外接矩形透明角 (0.05, 0.05) 等必须穿透
            float[] diamond = { 0.5f, 0.05f, 0.95f, 0.5f, 0.5f, 0.95f, 0.05f, 0.5f };
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.5f, 0.5f, diamond), Is.True);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.65f, 0.5f, diamond), Is.True);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.05f, 0.05f, diamond), Is.False);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.95f, 0.05f, diamond), Is.False);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.95f, 0.95f, diamond), Is.False);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(0.05f, 0.95f, diamond), Is.False);
            Assert.That(WorldMapIrregularPolygonHitTest.ContainsPoint(-0.1f, 0.5f, diamond), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AncientCourtyardPin_FollowsCatalogOnlineAvailability(bool clientOnly)
        {
            string sha = new string('b', 64);
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog
            {
                schemaVersion = 2,
                maps = new[]
                {
                    new MapDeliveryRegistration
                    {
                        key = "map14-courtyard", name = "古庙庭院", sceneId = 30, revision = "pin-policy-test",
                        clientOnly = clientOnly, defaultAppearance = "spring", appearances = new[]
                        {
                            new MapAppearanceDelivery
                            {
                                id = "spring", artStatus = "formal_art_delivery", layoutSha256 = sha,
                                resourceRoot = MapDeliveryContract.ResourceRoot + "map14-courtyard/pin-policy-test/spring/" + sha + "/"
                            }
                        }
                    }
                }
            });
            _window.SetDestinations(CityTravelUiRoot.CreateDestinations());
            _window.Show(1, "normal");
            var pin = _root.GetComponentsInChildren<Button>(false).SingleOrDefault(button => button.name == "WorldMapPin_30");
            if (clientOnly)
                Assert.That(pin, Is.Null);
            else
                Assert.That(pin?.interactable, Is.True);
        }

        [Test]
        public void TravelDrawer_ShowsOnlyOnlineDestinationsWithoutGalleryTab()
        {
            _window.Show(1, "normal");
            Click("OpenCityTravelOptions");
            var all = CityTravelUiRoot.CreateDestinations();
            var online = CityTravelUiRoot.FilterOnlineDestinations(all);
            Assert.That(_root.GetComponentsInChildren<Button>(true).Any(button => button.name == "WorldMapGalleryTab"), Is.False);
            Assert.That(_window.TotalPages, Is.EqualTo((online.Length + CityTravelWindow.DestinationsPerPage - 1) / CityTravelWindow.DestinationsPerPage));
            for (int page = 0; page < _window.TotalPages; ++page)
            {
                _window.SetPage(page);
                AssertVisibleDestinations(online.Skip(page * CityTravelWindow.DestinationsPerPage).Take(CityTravelWindow.DestinationsPerPage).ToArray());
            }
            Assert.That(online.Any(d => d.SceneConfigId == _window.SelectedSceneConfigId), Is.True);
        }

        private static WorldMapOverviewSnapshot TideOverview(bool? active)
        {
            ulong nowMs = active == false ? 6_100_000UL : 3_900_000UL;
            WorldTideSnapshotModel tide = active.HasValue
                ? new WorldTideSnapshotModel(active.Value, 3600UL, 34u, 40001UL, 1u, 3_600_000UL, 6_000_000UL, 7_200_000UL)
                : null;
            return new WorldMapOverviewSnapshot(1, nowMs, nowMs, new[]
            {
                new WorldMapOverviewItem(1, 12, 1, global::WorldMapHeatLevel.Crowded, 10001, 1, false, false),
                new WorldMapOverviewItem(6, 0, 1, global::WorldMapHeatLevel.Quiet, 20001, 1, false, false),
                new WorldMapOverviewItem(34, 3, 1, global::WorldMapHeatLevel.Active, 40001, 1, active == true, true),
            }, tide, 34u);
        }

        private void AssertVisibleDestinations(CityTravelDestination[] expected)
        {
            var actual = _root.GetComponentsInChildren<Button>(false)
                .Where(button => button.name.StartsWith("CityDestination_")).Select(button => button.name);
            Assert.That(actual, Is.EquivalentTo(expected.Select(destination => "CityDestination_" + destination.SceneConfigId)));
        }

        private static RectTransform FindRect(UnityEngine.Transform root, string name) =>
            root.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == name);

        private string FindText(string name) =>
            _root.GetComponentsInChildren<TMP_Text>(true).Single(text => text.name == name).text;

        private void Click(string name) => FindButton(name).onClick.Invoke();

        private void ClickAppearance(string appearance) => FindAppearanceButton(appearance).onClick.Invoke();

        private Button FindAppearanceButton(string appearance)
        {
            if (appearance == "normal") return FindButton("DayAppearance");
            if (appearance == "spring") return FindButton("FestivalAppearance");
            string label = appearance == "mid-autumn" ? "中秋" : "元宵";
            return _root.GetComponentsInChildren<Button>(true)
                .Single(x => x.GetComponentInChildren<TMP_Text>(true)?.text == label);
        }

        private Button FindButton(string name)
        {
            foreach (var button in _root.GetComponentsInChildren<Button>(true))
                if (button.name == name) return button;
            Assert.Fail("未找到按钮：" + name);
            return null;
        }
    }
}
