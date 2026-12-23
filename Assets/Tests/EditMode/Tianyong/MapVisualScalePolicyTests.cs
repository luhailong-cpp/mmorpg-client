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
        [TestCase("waterfall-town", 34u, 4.8f)]
        [TestCase("map40140", 40140u, 2.2f)]
        [TestCase("map14-courtyard", 30u, 4.3f)]
        [TestCase("map23007", 23007u, 7.0f)]
        [TestCase("summit-snow", 18000u, 9.0f)]
        [TestCase("map19000", 19000u, 11.5f)]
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
            string[] mapKeys =
            {
                "yunyin-estate", "main", "waterfall-town", "map40140",
                "map14-courtyard", "map23007", "summit-snow", "map19000", "map09000",
            };

            var baseline = MapVisualScalePolicy.ResolveZoomWindow("yunyin-estate", isMobile);
            float baseMinFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Min);
            float baseDefaultFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Default);
            float baseMaxFraction = MapVisualScalePolicy.BaseCharacterFigureHeight / (2f * baseline.Max);

            Assert.That(baseMinFraction, Is.InRange(0.20f, 0.25f));
            Assert.That(baseDefaultFraction, Is.InRange(0.13f, 0.17f));
            Assert.That(baseMaxFraction, Is.InRange(0.095f, 0.125f));

            foreach (var key in mapKeys)
            {
                float actorScale = MapVisualScalePolicy.ResolveActorVisualScale(key);
                var win = MapVisualScalePolicy.ResolveZoomWindow(key, isMobile);
                Assert.That(win.Min, Is.GreaterThanOrEqualTo(1f), key);
                Assert.That(win.Default, Is.InRange(win.Min, win.Max), key);
                Assert.That(win.Max, Is.GreaterThan(win.Min), key);

                float charH = MapVisualScalePolicy.BaseCharacterFigureHeight * actorScale;
                Assert.That(charH / (2f * win.Min), Is.EqualTo(baseMinFraction).Within(0.0005f), key);
                Assert.That(charH / (2f * win.Default), Is.EqualTo(baseDefaultFraction).Within(0.0005f), key);
                Assert.That(charH / (2f * win.Max), Is.EqualTo(baseMaxFraction).Within(0.0005f), key);
            }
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

                Assert.That(ctrl.MinimumZoom, Is.EqualTo(9f).Within(0.001f));
                Assert.That(ctrl.MaximumZoom, Is.EqualTo(20f).Within(0.001f));
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(14f).Within(0.001f));

                ctrl.SetZoom(1f);
                Assert.That(ctrl.RequestedZoom, Is.EqualTo(9f).Within(0.001f), "不能放大超过问道最近下限");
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
    }
}
