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

    public sealed class MapVisualScalePolicyTests
    {
        [TestCase("yunyin-estate", 15u, 10.0f)]
        [TestCase("main", 1u, 5.0f)]
        [TestCase("waterfall-town", 34u, 6.8f)]
        [TestCase("map40140", 40140u, 2.2f)]
        [TestCase("map14-courtyard", 30u, 4.5f)]
        [TestCase("summit-snow", 18000u, 8.0f)]
        [TestCase("island", 2u, 19f)]
        [TestCase("map41081", 41081u, 3.7f)]
        [TestCase("map09000", 9000u, 9.4f)]
        public void BuildingToCharacterRatio_IsLockedAcrossAllActiveMaps(string mapKey, uint sceneId, float measuredDoorwayHeight)
        {
            float scaleByKey = MapVisualScalePolicy.ResolveActorVisualScale(mapKey);
            float scaleById = MapVisualScalePolicy.ResolveActorVisualScale(sceneId);
            Assert.That(scaleById, Is.EqualTo(scaleByKey).Within(0.0001f));

            float lockedCharHeight = MapVisualScalePolicy.BaseCharacterFigureHeight * scaleByKey;
            float ratio = lockedCharHeight / measuredDoorwayHeight;
            Assert.That(ratio, Is.InRange(0.68f, 0.86f),
                $"地图 {mapKey} 人物/门洞高度比偏离问道标准区间：char={lockedCharHeight:0.##}u door={measuredDoorwayHeight:0.##}u ratio={ratio:0.##}");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WendaoZoomWindow_KeepsIdenticalCharacterScreenFractionAcrossAllMaps(bool isMobile)
        {
            Assert.That(CurrentMapCatalog.All.Count, Is.EqualTo(49));

            var baseline = MapVisualScalePolicy.ResolveZoomWindow("yunyin-estate", isMobile);
            float baseMinFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Min);
            float baseDefaultFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Default);
            float baseMaxFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Max);

            Assert.That(baseMinFraction, Is.InRange(0.26f, 0.31f));
            Assert.That(baseDefaultFraction, Is.InRange(0.13f, 0.17f));
            Assert.That(baseMaxFraction, Is.InRange(0.095f, 0.125f));

            foreach (var map in CurrentMapCatalog.All)
            {
                string key = map.Key;
                float actorScale = MapVisualScalePolicy.ResolveActorVisualScale(key);
                Assert.That(MapVisualScalePolicy.ResolveActorVisualScale(map.SceneConfigId),
                    Is.EqualTo(actorScale).Within(0.0001f), key);
                var win = MapVisualScalePolicy.ResolveZoomWindow(key, isMobile);
                float defaultHalfHeight = win.Default * (isMobile ? (16f / 9f) * 0.62f / (9f / 16f) : 1f);
                var rect = map.EffectiveWorldRect;
                Assert.That(2f * defaultHalfHeight, Is.LessThanOrEqualTo(rect.height), key);
                Assert.That(2f * defaultHalfHeight * (isMobile ? 9f / 16f : 16f / 9f), Is.LessThanOrEqualTo(rect.width), key);
                Assert.That(win.Min, Is.GreaterThanOrEqualTo(1f), key);
                Assert.That(win.Default, Is.InRange(win.Min, win.Max), key);
                Assert.That(win.Max, Is.GreaterThan(win.Min), key);

                float charH = MapVisualScalePolicy.BaseCharacterFigureHeight * actorScale;
                Assert.That(charH / (2f * win.Min), Is.EqualTo(baseMinFraction).Within(0.0005f), key);
                Assert.That(charH / (2f * win.Default), Is.EqualTo(baseDefaultFraction).Within(0.0005f), key);
                Assert.That(charH / (2f * win.Max), Is.EqualTo(baseMaxFraction).Within(0.0005f), key);
            }
        }

        [TestCase("map01007", 4.6f)]
        [TestCase("waterfall-town", 8.8f)]
        [TestCase("map14-courtyard", 4.2f)]
        [TestCase("map09000", 11.3f)]
        [TestCase("summit-snow", 9.3f)]
        [TestCase("map19000", 5.3f)]
        [TestCase("map23007", 11.3f)]
        public void OfflineVersion_UsesItsOwnLandmarksAtEitherPreviewDensity(string key, float doorway)
        {
            foreach (float density in new[] { 1f, 2f })
            {
                float scale = MapVisualScalePolicy.ResolveActorVisualScale(key, density, offlineVariant: true);
                Assert.That(scale / density, Is.EqualTo(doorway / 10f).Within(0.0001f));
            }
        }

        [TestCase("island", 1f)]
        [TestCase("map41081", 1f)]
        [TestCase("waterfall-town", 0.5f)]
        public void VisualCalibration_PreservesMovementAndCollision(string key, float oldScale)
        {
            var go = new GameObject("MapScaleMotor");
            try
            {
                var controller = go.AddComponent<TianyongPlayerController>();
                var map = CurrentMapCatalog.FindForOnline(key);
                var navigation = map.CreateNavigation();
                go.transform.position = map.Spawn;
                go.transform.localScale = Vector3.one * oldScale;
                controller.Initialize(null, navigation, null, null, map.Spawn);
                var motor = controller.Motor;
                float height = motor.height * oldScale;
                float radius = motor.radius * oldScale;
                float step = motor.stepOffset;
                float Read(string field) => (float)typeof(TianyongPlayerController)
                    .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller);
                float speed = Read("_moveSpeed"), arrival = Read("_arrivalDistance");
                float scale = MapVisualScalePolicy.ResolveActorVisualScale(key);
                motor.stepOffset = 0f;
                go.transform.localScale = Vector3.one * scale;
                controller.Initialize(null, navigation, null, null, map.Spawn, MapVisualScalePolicy.ResolveMovementScale(key));
                Assert.That(motor.height * scale, Is.EqualTo(height).Within(0.0001f));
                Assert.That(motor.radius * scale, Is.EqualTo(radius).Within(0.0001f));
                Assert.That(motor.stepOffset, Is.EqualTo(step).Within(0.0001f));
                Assert.That(Read("_moveSpeed"), Is.EqualTo(speed).Within(0.0001f));
                Assert.That(Read("_arrivalDistance"), Is.EqualTo(arrival).Within(0.0001f));
                Assert.That(controller.FeetPosition, Is.EqualTo(map.Spawn));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CameraController_SetZoomRange_ClampsStrictlyAndRestoresOnRollback()
        {
            var camGo = new GameObject("ScaleZoomCam", typeof(Camera));
            try
            {
                var cam = camGo.GetComponent<Camera>();
                cam.aspect = 16f / 9f;
                var ctrl = new TianyongCameraController(cam, 18f, 40f, 28f);
                ctrl.SetTheme(TianyongTheme.City, paintedCity: true);
                ctrl.SetWorldBounds(new Rect(0f, 0f, 320f, 160f));

                var captureMethod = typeof(TianyongCameraController).GetMethod("CaptureMapBinding", BindingFlags.Instance | BindingFlags.NonPublic);
                var snapshot = (System.Action)captureMethod.Invoke(ctrl, null);
                var mainWin = MapVisualScalePolicy.ResolveZoomWindow("main", isMobile: false);
                ctrl.SetZoomRange(mainWin.Min, mainWin.Max, mainWin.Default, mainWin.ScrollStep);

                Assert.That(ctrl.MinimumZoom, Is.EqualTo(7f).Within(0.001f));
                Assert.That(ctrl.MaximumZoom, Is.EqualTo(20f).Within(0.001f));
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(14f).Within(0.001f));

                ctrl.SetZoom(1f);
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(7f).Within(0.001f), "不能放大超过问道最近下限");
                ctrl.SetZoom(200f);
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(20f).Within(0.001f), "不能缩小超过问道最远上限");

                snapshot();
                Assert.That(ctrl.MinimumZoom, Is.EqualTo(18f).Within(0.001f));
                Assert.That(ctrl.MaximumZoom, Is.EqualTo(40f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [TestCase("main", CurrentMapPlan2Scene.Plan2_32KCharStyleRootPrefix)]
        [TestCase("map40140", CurrentMapPlan2Scene.Plan2_32KCharStyleRootPrefix)]
        [TestCase("waterfall-town", CurrentMapPlan2Scene.Plan2_32KCharStyleRootPrefix)]
        [TestCase("yunyin-estate", CurrentMapPlan2Scene.Plan2_16KCharStyleRootPrefix)]
        [TestCase("map09000", CurrentMapPlan2Scene.Plan2_16KCharStyleRootPrefix)]
        public void FormalGameLoader_NeverLoadsPureQAndPrefers32KWhenPresent(string mapKey, string expectedRootPrefix)
        {
            Assert.That(CurrentMapPlan2Scene.TryResolveTier(mapKey, out var rootPrefix, out var mapPrefix, out var sceneAsset), Is.True, mapKey);
            Assert.That(sceneAsset, Is.Not.Null, mapKey);
            Assert.That(rootPrefix, Is.EqualTo(expectedRootPrefix), mapKey);
            StringAssert.DoesNotContain("PureQ", rootPrefix);
            StringAssert.DoesNotContain("PureQ", mapPrefix);
        }

        [Test]
        public void ActorWorld_SetActorVisualScale_ScalesActorsWithoutScalingWorldRoot()
        {
            var world = new ActorWorld("[TestScaledActorWorld]");
            try
            {
                world.SpawnActor(1UL, ActorKind.Player, 0UL, new Vector3(12f, 0f, 34f), Vector3.zero, 100UL);
                world.SetActorVisualScale(0.5f);
                world.SpawnActor(2UL, ActorKind.Npc, 1UL, new Vector3(20f, 0f, 40f), Vector3.zero, 0UL);

                Assert.That(world.Root.localScale, Is.EqualTo(Vector3.one), "世界根节点必须保持 1× 服务端坐标系");
                Assert.That(world.Actors[1UL].Go.transform.localScale, Is.EqualTo(Vector3.one * 0.5f));
                Assert.That(world.Actors[2UL].Go.transform.localScale, Is.EqualTo(Vector3.one * 0.5f));
                Assert.That(world.Actors[1UL].Go.transform.localPosition, Is.EqualTo(new Vector3(12f, 0f, 34f)));
            }
            finally
            {
                world.Clear();
                if (world.Root != null) Object.DestroyImmediate(world.Root.gameObject);
            }
        }

        [Test]
        public void WorldLabelBillboard_ScalesFootOffsetWithActorVisualScale()
        {
            var camGo = new GameObject("ScaledLabelCam", typeof(Camera));
            var actor = new GameObject("ScaledActor");
            try
            {
                var cam = camGo.GetComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 14f;
                cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                cam.transform.position = new Vector3(10f, 110f, 20f);

                actor.transform.position = new Vector3(10f, 0f, 20f);
                actor.transform.localScale = Vector3.one * 0.5f;

                var labelGo = new GameObject("Label");
                labelGo.transform.SetParent(actor.transform, false);
                var billboard = WorldLabelBillboard.Attach(labelGo);
                var refresh = typeof(WorldLabelBillboard).GetMethod("RefreshForCamera", BindingFlags.Instance | BindingFlags.NonPublic);
                refresh.Invoke(billboard, new object[] { cam });

                float footToLabel = Vector3.Dot(actor.transform.position - labelGo.transform.position, cam.transform.up);
                Assert.That(footToLabel, Is.EqualTo(WorldLabelBillboard.DefaultOffsetBelowFeet * 0.5f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void YunyinEstate_UsesFormalSignedNavigationInsteadOfRetiredModularOverride()
        {
            var yunyin = CurrentMapCatalog.Find("yunyin-estate");
            Assert.That(yunyin, Is.Not.Null);
            Assert.That(yunyin.EffectiveWorldRect, Is.EqualTo(new Rect(0f, 6.5f, 216f, 121.5f)));
            Assert.That(yunyin.Spawn, Is.EqualTo(new Vector3(125.25f, 0f, 65.25f)));
            Assert.That(yunyin.IsWalkable(yunyin.Spawn), Is.True);
            Assert.That(yunyin.IsWalkable(new Vector3(54.25f, 0f, 58.25f)), Is.False, "莲池不可走");
            Assert.That(yunyin.IsWalkable(new Vector3(156.25f, 0f, 100.25f)), Is.False, "主殿墙内不可走");
            Assert.That(yunyin.IsWalkable(new Vector3(232.25f, 0f, 64.25f)), Is.False, "有效区外不可走");
        }

        [Test]
        public void PortraitCompensationFactor_AndFallbackMapKeys_CoverAll49MapsWithoutMidRangePlateau()
        {
            Assert.That(TianyongCameraController.ResolvePortraitCompensationFactor(16f / 9f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(TianyongCameraController.ResolvePortraitCompensationFactor(21f / 9f), Is.EqualTo(1f).Within(0.0001f));
            float f9x16 = TianyongCameraController.ResolvePortraitCompensationFactor(9f / 16f);
            Assert.That(f9x16, Is.EqualTo((16f / 9f) * 0.62f / (9f / 16f)).Within(0.0001f));
            float fTall = TianyongCameraController.ResolvePortraitCompensationFactor(9f / 19.5f);
            Assert.That(fTall, Is.EqualTo(2.2f).Within(0.0001f));

            // Strict monotonicity across [13.5, 35] on 9:19.5 portrait (no flat plateau at 35).
            float prev = 0f;
            for (float req = 13.5f; req <= 35.01f; req += 0.5f)
            {
                float compensated = req * fTall;
                Assert.That(compensated, Is.GreaterThan(prev), $"plateau at req={req}");
                prev = compensated;
            }

            (uint Id, string Key)[] expected =
            {
                (1u, "main"), (2u, "island"), (3u, "village"), (6u, "canglan-harbor"), (7u, "linghe-ferry"),
                (10u, "xuanyuan-tomb-f1"), (11u, "xuanyuan-tomb-f2"), (12u, "hefeng-water-pavilion"),
                (13u, "xuanchao-marsh"), (14u, "tingzhu-village"), (15u, "yunyin-estate"), (16u, "palace-gallery"),
                (22u, "xuanyuan-tomb-f3"), (23u, "beihai-beach"), (24u, "wuming-town"), (25u, "taoliu-forest"),
                (27u, "taixuan-temple"), (28u, "wulong-cavern"), (29u, "fenghuang-mountain"), (30u, "map14-courtyard"),
                (31u, "dieyun-pass"), (33u, "chitao-market"), (34u, "waterfall-town"), (35u, "windmoon-garden"),
                (1000u, "map01000"), (1007u, "map01007"), (2000u, "map02000"), (3000u, "map03000"),
                (4000u, "map04000"), (6000u, "map06000"), (7000u, "map07000"), (7001u, "map07001"),
                (8000u, "map08000"), (8100u, "map08100"), (8200u, "map08200"), (9000u, "map09000"),
                (10100u, "map10100"), (11000u, "map11000"), (15000u, "map15000"), (18000u, "summit-snow"),
                (19000u, "map19000"), (19002u, "map19002"), (23000u, "map23000"), (23007u, "map23007"),
                (33009u, "map33009"), (40140u, "map40140"), (41081u, "map41081"), (50001u, "map50001"),
                (60000u, "map60000"),
            };
            Assert.That(expected.Length, Is.EqualTo(49));
            foreach (var (id, key) in expected)
            {
                string resolved = MapVisualScalePolicy.ResolveFallbackMapKey(id);
                Assert.That(resolved, Is.EqualTo(key), $"sceneId={id}");
                Assert.That(MapVisualScalePolicy.ResolveActorVisualScale(resolved),
                    Is.EqualTo(MapVisualScalePolicy.ResolveActorVisualScale(key)).Within(0.0001f), key);
            }
        }

        [Test]
        public void CameraController_InteractiveScrollAndPinch_StopAtMapBoundsWithoutDeadReturnZone()
        {
            var camGo = new GameObject("DeadZoneCam", typeof(Camera));
            try
            {
                var cam = camGo.GetComponent<Camera>();
                var tombBounds = new Rect(0f, 0f, 177f, 108.5f); // xuanyuan-tomb-f2

                // 21:9 ultrawide scroll zoom-out / zoom-in
                cam.aspect = 21f / 9f;
                var winPc = MapVisualScalePolicy.ResolveZoomWindow("xuanyuan-tomb-f2", isMobile: false);
                var ctrl = new TianyongCameraController(cam, winPc.Min, winPc.Max, winPc.Default);
                ctrl.SetTheme(TianyongTheme.City, paintedCity: true);
                ctrl.SetZoomRange(winPc.Min, winPc.Max, winPc.Default, winPc.ScrollStep);
                ctrl.SetWorldBounds(tombBounds);
                for (int i = 0; i < 10; i++) ctrl.ApplyScrollZoomDelta(-1f);
                ctrl.Snap();
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(ctrl.EffectiveMaximumZoom).Within(0.001f));
                float maxRenderedWide = cam.orthographicSize;
                ctrl.ApplyScrollZoomDelta(1f);
                ctrl.Snap();
                Assert.That(cam.orthographicSize, Is.LessThan(maxRenderedWide - 0.1f), "21:9 回拉 1 格必须立刻拉近");

                // 9:19.5 tall portrait pinch zoom-out / zoom-in
                cam.aspect = 9f / 19.5f;
                var winMob = MapVisualScalePolicy.ResolveZoomWindow("xuanyuan-tomb-f2", isMobile: true);
                ctrl.SetZoomRange(winMob.Min, winMob.Max, winMob.Default, winMob.ScrollStep);
                ctrl.SetWorldBounds(tombBounds);
                ctrl.ApplyPinchZoomRatio(2.0f);
                ctrl.Snap();
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(ctrl.EffectiveMaximumZoom).Within(0.001f));
                float maxRenderedTall = cam.orthographicSize;
                ctrl.ApplyPinchZoomRatio(0.9f);
                ctrl.Snap();
                Assert.That(cam.orthographicSize, Is.LessThan(maxRenderedTall - 0.1f), "竖屏触顶后回捏必须立刻拉近");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }
    }
}
