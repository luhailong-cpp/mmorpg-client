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
            _window.Show(15, "spring");
            Click("OpenCityTravelOptions");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(15));
            Assert.That(_window.SelectedAppearance, Is.EqualTo("spring"));
            Assert.That(_window.TravelEnabled, Is.False);
            Assert.That(FindButton("DayAppearance").gameObject.activeSelf, Is.False);
            ClickAppearance("mid-autumn");
            Assert.That(_window.SelectedAppearance, Is.EqualTo("mid-autumn"));
            Assert.That(_window.TravelEnabled, Is.True);
            _window.SetState(15, "mid-autumn", false, "");
            Assert.That(_window.TravelEnabled, Is.False);
        }

        [Test]
        public void CurrentMapTravel_EmitsChosenServerDestinationWithDeliveredDefaultAppearance()
        {
            uint scene = 0;
            string appearance = null;
            _window.AppearanceTravelRequested += (id, value) => { scene = id; appearance = value; };
            _window.Show(1, "spring");
            Click("OpenCityTravelOptions");
            Click("CityDestination_34");
            Click("TravelToSelectedCity");
            Assert.That(scene, Is.EqualTo(34));
            Assert.That(appearance, Is.EqualTo(CurrentMapCatalog.FindForOnline(34u).Appearance));
        }

        [Test]
        public void PendingTravel_DisablesDestinationAndAppearanceControls()
        {
            _window.Show(1, "spring");
            Click("OpenCityTravelOptions");
            Click("CityDestination_34");
            _window.SetState(1, "spring", true, "正在传送");
            Assert.That(_window.TravelEnabled, Is.False);
            Assert.That(FindButton("CityDestination_9000").interactable, Is.False);
            var activeAppearance = FindAppearanceButton(CurrentMapCatalog.FindForOnline(34u).Appearance);
            Assert.That(activeAppearance.gameObject.activeInHierarchy, Is.True);
            Assert.That(activeAppearance.interactable, Is.False);
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(34));
        }

        [Test]
        public void DynamicDestinations_OnlyListRegisteredModernIdentities()
        {
            // 期望值取自地图目录而不是手写编号：增删地图时目的地必须跟着变，这条用例不用改。
            var destinations = CityTravelUiRoot.CreateDestinations();
            Assert.That(destinations, Is.Not.Empty);
            Assert.That(destinations.Select(x => x.SceneConfigId),
                Is.EquivalentTo(CurrentMapCatalog.All.Select(x => x.SceneConfigId)));
            foreach (var destination in destinations)
            {
                var map = CurrentMapCatalog.FindForOnline(destination.SceneConfigId);
                Assert.That(destination.Map, Is.SameAs(map), destination.Name);
                Assert.That(destination.DefaultAppearance, Is.EqualTo(map.Appearance), destination.Name);
                Assert.That(destination.TexturePath(map.Appearance), Is.EqualTo(map.TexturePath), destination.Name);
                Assert.That(map.TexturePath, Does.StartWith(MapDeliveryContract.ResourceRoot), destination.Name);
                Assert.That(destination.HasFestival, Is.EqualTo(map.ForAppearance("spring") != null), destination.Name);
                Assert.That(destination.OnlineAvailable, Is.True, destination.Name);
                Assert.That(destination.Name, Is.EqualTo(WorldPortalCatalog.Graph.FindSceneMeta(map.SceneConfigId).DisplayName));
            }
        }

        [Test]
        public void OfflineOnlyReplacementDisablesOnlineTravelWithoutLegacyFallback()
        {
            InstallSpringOnlyMap("island", 2, clientOnly: true);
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
        public void UnavailableDestination_IgnoresEvenDirectButtonCallbacks()
        {
            var destinations = CityTravelUiRoot.CreateDestinations();
            destinations.Single(x => x.SceneConfigId == 34).Available = false;
            _window.SetDestinations(destinations);
            _window.Show(1, false);
            Assert.That(FindButton("CityDestination_34").interactable, Is.False);
            Click("CityDestination_34");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(1));
            uint requested = 0;
            _window.TravelRequested += (scene, _) => requested = scene;
            Click("TravelToSelectedCity");
            Assert.That(requested, Is.Zero);
        }

        [Test]
        public void PendingTravel_RejectsDirectAppearanceCallbacksAndDestinationChanges()
        {
            _window.Show(1, "normal");
            Click("CityDestination_15");
            ClickAppearance("mid-autumn");
            _window.SetState(1, "normal", true, "正在传送");
            ClickAppearance("spring");
            Click("CityDestination_9000");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(15));
            Assert.That(_window.SelectedAppearance, Is.EqualTo("mid-autumn"));
            Assert.That(FindAppearanceButton("mid-autumn").interactable, Is.False);
            Assert.That(_window.TravelEnabled, Is.False);
        }

        [Test]
        public void UndeliveredHolidayButton_CannotSelectAbsentAppearance()
        {
            // 使用独立的仅春节外观样本。
            InstallSpringOnlyMap("map14-courtyard", 30, clientOnly: false);
            _window.SetDestinations(CityTravelUiRoot.CreateDestinations());
            _window.Show(1, "normal");
            Click("CityDestination_30");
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
            Click("CityDestination_34");
            Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(34));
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
            Assert.That(FindText("WorldMapTideHeadline"), Is.EqualTo("灵潮涌动 · " + CurrentMapCatalog.FindForOnline(34u).Name));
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
        public void MapPins_CoverOnlineV3HotspotsAsIrregularButtonsAndOpenMapPreview()
        {
            _window.Show(1, "spring");
            _window.SetOverview(TideOverview(true));
            var onlinePins = _window.Root.GetComponentsInChildren<Button>(false)
                .Where(button => button.name.StartsWith("WorldMapPin_")).Select(button => button.name).ToArray();
            var expected = V3Hotspots()
                .Where(id => CurrentMapCatalog.FindForOnline(id) != null)
                .Select(id => "WorldMapPin_" + id)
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
            InstallSpringOnlyMap("map14-courtyard", 30, clientOnly);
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
                if (page > 0) Click("TravelDestinationsNextPage");
                Assert.That(_window.CurrentPageIndex, Is.EqualTo(page));
                var visible = online.Skip(page * CityTravelWindow.DestinationsPerPage).Take(CityTravelWindow.DestinationsPerPage).ToArray();
                AssertVisibleDestinations(visible);
                foreach (var entry in visible)
                {
                    var button = FindButton("CityDestination_" + entry.SceneConfigId);
                    Assert.That(button.interactable, Is.True, entry.Name);
                    Assert.That(button.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(entry.Name));
                    button.onClick.Invoke();
                    Assert.That(_window.SelectedSceneConfigId, Is.EqualTo(entry.SceneConfigId));
                    Assert.That(_window.SelectedAppearance, Is.EqualTo(entry.DefaultAppearance));
                    Assert.That(_window.TravelEnabled, Is.EqualTo(entry.SceneConfigId != 1u));
                    Assert.That(FindText("SelectedDestinationName"), Does.StartWith(entry.Name));
                    var preview = FindRect(_root.transform, "SelectedMapPreview").GetComponent<RawImage>();
                    Assert.That(preview.texture, Is.Not.Null, entry.Name);
                    if (entry.DefaultAppearance == "normal")
                    {
                        Assert.That(CurrentMapPlan2Scene.TryResolveTier(entry.Map.Key, out _, out var prefix, out _), Is.True);
                        Assert.That(preview.texture, Is.SameAs(Resources.Load<Texture2D>(prefix + "plates/overview_4k")), entry.Name);
                    }
                }
            }
            Assert.That(online.Any(d => d.SceneConfigId == _window.SelectedSceneConfigId), Is.True);
        }

        internal static uint[] V3Hotspots()
        {
            var layout = Resources.Load<TextAsset>("UI/Ugui/WorldMapV3/world_map_v3_layout");
            Assert.That(layout, Is.Not.Null);
            var ids = JsonUtility.FromJson<WorldMapV3LayoutDoc>(layout.text).cities.Select(c => c.sceneConfigId).ToArray();
            Assert.That(ids, Is.EquivalentTo(new uint[] { 1, 15, 30, 34, 9000, 18000, 40140 }));
            return ids;
        }

        /// <summary>把地图目录换成只有这一张、且只交付了春景的测试图；TearDown 会装回正式目录。</summary>
        private static void InstallSpringOnlyMap(string key, uint sceneId, bool clientOnly)
        {
            string sha = new string('a', 64);
            CurrentMapCatalog.ApplyDeliveries(new MapDeliveryCatalog
            {
                schemaVersion = 2,
                maps = new[]
                {
                    new MapDeliveryRegistration
                    {
                        key = key, name = "Spring only fixture", sceneId = sceneId, revision = "travel-window-test",
                        clientOnly = clientOnly, defaultAppearance = "spring", appearances = new[]
                        {
                            new MapAppearanceDelivery
                            {
                                id = "spring", artStatus = "formal_art_delivery", layoutSha256 = sha,
                                resourceRoot = MapDeliveryContract.ResourceRoot + key + "/travel-window-test/spring/" + sha + "/"
                            }
                        }
                    }
                }
            });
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
            // 只在选图抽屉里找：城市预览弹窗里另有一组同名的景色按钮。
            string label = appearance == "mid-autumn" ? "中秋" : "元宵";
            return FindRect(_root.transform, "WorldTravelOptions").GetComponentsInChildren<Button>(true)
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
