using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;

    public sealed class CurrentMapModularSceneTests
    {
        [TestCase("main", 30)]
        [TestCase("yunyin-estate", 15)]
        [TestCase("map09000", 15)]
        [TestCase("waterfall-town", 15)]
        [TestCase("map40140", 15)]
        [TestCase("map14-courtyard", 15)]
        public void Plan2MapAttachesStreamingTilesSortedQStylePropsAndSwapsFestivalsInPlace(string mapKey, int minProps)
        {
            var definition = CurrentMapCatalog.FindForOnline(mapKey);
            Assert.That(definition, Is.Not.Null, $"缺少正式地图注册：{mapKey}");

            var parent = new GameObject($"CurrentMapPlan2SceneTest_{mapKey}");
            TianyongMapInstance map = null;
            try
            {
                map = CurrentMapBuilder.Build(parent.transform, definition);

                var plan2 = map.Root.GetComponent<CurrentMapPlan2Scene>();
                Assert.That(plan2, Is.Not.Null);
                Assert.That(map.Plan2Scene, Is.SameAs(plan2));
                Assert.That(plan2.TotalTileCount, Is.GreaterThan(0));
                Assert.That(plan2.ActiveAppearance, Is.EqualTo(definition.Appearance));

                // 旧平面底图与分片流式加载必须关闭，避免叠加渲染
                var legacyGround = map.Root.transform.Find(CurrentMapBuilder.GroundName);
                Assert.That(legacyGround, Is.Not.Null);
                Assert.That(legacyGround.gameObject.activeSelf, Is.False);
                var legacyStreaming = map.Root.GetComponent<CurrentMapTileStreaming>();
                Assert.That(legacyStreaming == null || !legacyStreaming.enabled, Is.True);

                // 47 件道家 Q 版节庆摆件：无文字镜像、比例对齐人物身高，且支持 0ms 春节/中秋/常态原地切换
                var plan2Root = map.Root.transform.Find(CurrentMapPlan2Scene.Plan2RootName);
                Assert.That(plan2Root, Is.Not.Null);
                if (definition.Appearance == "normal")
                {
                    Assert.That(plan2.ActiveAppearance, Is.EqualTo("normal"));
                    Assert.That(definition.ForAppearance("mid-autumn"), Is.Null);
                    Assert.That(map.Navigation.IsWalkable(definition.Spawn), Is.True);
                    return;
                }
                Assert.That(plan2.ActiveAppearance, Is.EqualTo("spring"));
                Assert.That(plan2.SpawnedPropCount, Is.GreaterThanOrEqualTo(minProps));
                var propsRoot = plan2Root.Find("[Plan2Props]");
                Assert.That(propsRoot, Is.Not.Null);
                float actorHeight = MapVisualScalePolicy.BaseCharacterFigureHeight *
                    MapVisualScalePolicy.ResolveActorVisualScale(mapKey);
                Transform springProp = null, midAutumnProp = null;
                for (int i = 0; i < propsRoot.childCount; i++)
                {
                    var child = propsRoot.GetChild(i);
                    var sr = child.GetComponent<SpriteRenderer>();
                    if (sr == null) continue;
                    Assert.That(sr.flipX, Is.False, $"节庆/生肖摆件严禁镜像翻转：{child.name}");
                    if (sr.sprite != null)
                    {
                        float worldHeight = sr.sprite.bounds.size.y * child.localScale.y;
                        float ratio = worldHeight / actorHeight;
                        Assert.That(ratio, Is.InRange(0.50f, 1.50f),
                            $"地图 {mapKey} 摆件 {child.name} 相对人物身高比例异常：{ratio:0.##}x (prop={worldHeight:0.##}m, actor={actorHeight:0.##}m)");
                    }
                    if (child.name.Contains("q_spring_") && springProp == null) springProp = child;
                    if (child.name.Contains("q_midautumn_") && midAutumnProp == null) midAutumnProp = child;
                }

                Assert.That(springProp, Is.Not.Null);
                Assert.That(midAutumnProp, Is.Not.Null);
                Assert.That(springProp.gameObject.activeSelf, Is.True);
                Assert.That(midAutumnProp.gameObject.activeSelf, Is.False);

                plan2.SetAppearance("mid-autumn");
                Assert.That(plan2.ActiveAppearance, Is.EqualTo("mid-autumn"));
                Assert.That(springProp.gameObject.activeSelf, Is.False);
                Assert.That(midAutumnProp.gameObject.activeSelf, Is.True);

                plan2.SetAppearance("normal");
                Assert.That(plan2.ActiveAppearance, Is.EqualTo("normal"));
                Assert.That(springProp.gameObject.activeSelf, Is.False);
                Assert.That(midAutumnProp.gameObject.activeSelf, Is.False);
            }
            finally
            {
                map?.Dispose();
                Object.DestroyImmediate(parent);
            }
        }
    }
}
