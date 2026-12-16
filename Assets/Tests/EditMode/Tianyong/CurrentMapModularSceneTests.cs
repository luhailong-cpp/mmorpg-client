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
        [TestCase("canglan-harbor", 15)]
        [TestCase("waterfall-town", 15)]
        public void Plan2MapAttachesStreamingTilesSortedQStylePropsAndSwapsFestivalsInPlace(string mapKey, int minProps)
        {
            var definition = CurrentMapCatalog.Find(mapKey)?.ForAppearance("spring");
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
                Assert.That(plan2.SpawnedPropCount, Is.GreaterThanOrEqualTo(minProps));
                Assert.That(plan2.ActiveAppearance, Is.EqualTo("spring"));

                // 旧平面底图与分片流式加载必须关闭，避免叠加渲染
                var legacyGround = map.Root.transform.Find(CurrentMapBuilder.GroundName);
                Assert.That(legacyGround, Is.Not.Null);
                Assert.That(legacyGround.gameObject.activeSelf, Is.False);
                var legacyStreaming = map.Root.GetComponent<CurrentMapTileStreaming>();
                Assert.That(legacyStreaming == null || !legacyStreaming.enabled, Is.True);

                // 39 件道家 Q 版节庆摆件：无文字镜像，且支持 0ms 春节/中秋/常态原地切换
                var plan2Root = map.Root.transform.Find(CurrentMapPlan2Scene.Plan2RootName);
                Assert.That(plan2Root, Is.Not.Null);
                var propsRoot = plan2Root.Find("[Plan2Props]");
                Assert.That(propsRoot, Is.Not.Null);
                Transform springProp = null, midAutumnProp = null;
                for (int i = 0; i < propsRoot.childCount; i++)
                {
                    var child = propsRoot.GetChild(i);
                    var sr = child.GetComponent<SpriteRenderer>();
                    if (sr == null) continue;
                    Assert.That(sr.flipX, Is.False, $"节庆/生肖摆件严禁镜像翻转：{child.name}");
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
