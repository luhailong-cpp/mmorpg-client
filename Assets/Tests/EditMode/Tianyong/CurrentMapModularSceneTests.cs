using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    public sealed class CurrentMapModularSceneTests
    {
        [TestCase("yunyin-estate", 20)]
        [TestCase("qinglan-town", 40)]
        [TestCase("canglan-harbor", 40)]
        public void ModularMapAttachesSharedTerrainSortedPropsAndSwapsFestivals(string mapKey, int minProps)
        {
            var definition = CurrentMapCatalog.Find(mapKey)?.ForAppearance("spring");
            Assert.That(definition, Is.Not.Null, $"缺少正式地图注册：{mapKey}");

            var parent = new GameObject($"CurrentMapModularSceneTest_{mapKey}");
            TianyongMapInstance map = null;
            try
            {
                map = CurrentMapBuilder.Build(parent.transform, definition);

                var modular = map.Root.GetComponent<CurrentMapModularScene>();
                Assert.That(modular, Is.Not.Null);
                Assert.That(modular.SpawnedPropCount, Is.GreaterThanOrEqualTo(minProps));
                Assert.That(modular.ActiveAppearance, Is.EqualTo("spring"));

                // 旧平面底图与分片流式加载必须关闭，避免叠加渲染
                var legacyGround = map.Root.transform.Find(CurrentMapBuilder.GroundName);
                Assert.That(legacyGround, Is.Not.Null);
                Assert.That(legacyGround.gameObject.activeSelf, Is.False);
                var legacyStreaming = map.Root.GetComponent<CurrentMapTileStreaming>();
                Assert.That(legacyStreaming == null || !legacyStreaming.enabled, Is.True);

                // 地表材质与贴图校验（支持 HD-2D 手绘底盘与 4 层无缝 SplatMap 两种模式）
                var modularRoot = map.Root.transform.Find(CurrentMapModularScene.ModularRootName);
                Assert.That(modularRoot, Is.Not.Null);
                var terrain = modularRoot.Find("CurrentMapModularTerrain");
                Assert.That(terrain, Is.Not.Null);
                var terrainMat = terrain.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.That(terrainMat, Is.Not.Null);
                Assert.That(terrainMat.shader.name, Is.Not.EqualTo("Sprites/Default"));
                if (terrainMat.shader.name == CurrentMapModularScene.TerrainShaderName)
                {
                    Assert.That(terrainMat.GetTexture("_SplatMap"), Is.Not.Null);
                    Assert.That(terrainMat.GetTexture("_PlazaTex"), Is.Not.Null);
                    Assert.That(terrainMat.GetTexture("_PathTex"), Is.Not.Null);
                    Assert.That(terrainMat.GetTexture("_GrassTex"), Is.Not.Null);
                    Assert.That(terrainMat.GetTexture("_WaterTex"), Is.Not.Null);
                }
                else
                {
                    Assert.That(terrainMat.mainTexture, Is.Not.Null);
                }

                // 脚底 Pivot、Z 排序（-z*10 同轨）及低层桥/码头与接触投影高度校验
                var propsRoot = modularRoot.Find("[ModularProps]");
                Assert.That(propsRoot, Is.Not.Null);
                Transform tallProp = null, lowProp = null, springProp = null, midAutumnProp = null;
                int minMapOrder = Mathf.RoundToInt(-definition.WorldRect.yMax * 10f);
                for (int i = 0; i < propsRoot.childCount; i++)
                {
                    var child = propsRoot.GetChild(i);
                    var sr = child.GetComponent<SpriteRenderer>();
                    if (sr == null) continue;
                    if (child.name.Contains("spring_") && springProp == null) springProp = child;
                    if (child.name.Contains("midautumn_") && midAutumnProp == null) midAutumnProp = child;
                    if ((child.name.Contains("bridge") || child.name.Contains("pier")) && lowProp == null) lowProp = child;
                    else if (!child.name.Contains("bridge") && !child.name.Contains("pier") && !child.name.Contains("platform") && !child.name.Contains("stairs") && !child.name.Contains("decal_") && tallProp == null) tallProp = child;
                }

                Assert.That(tallProp, Is.Not.Null);
                var tallSr = tallProp.GetComponent<SpriteRenderer>();
                Assert.That(tallSr.spriteSortPoint, Is.EqualTo(SpriteSortPoint.Pivot));
                Assert.That(tallSr.sortingOrder, Is.EqualTo(Mathf.RoundToInt(-tallProp.position.z * 10f)));

                var shadow = tallProp.Find("ContactShadow");
                Assert.That(shadow, Is.Not.Null);
                Assert.That(shadow.position.y, Is.GreaterThan(-0.044f).And.LessThan(0.0f));
                Assert.That(shadow.GetComponent<SpriteRenderer>().sortingOrder, Is.LessThan(minMapOrder - 300));

                if (lowProp != null)
                {
                    var lowSr = lowProp.GetComponent<SpriteRenderer>();
                    Assert.That(lowSr.sortingOrder, Is.LessThan(minMapOrder), "桥面/码头必须永远位于角色脚下");
                    Assert.That(shadow.GetComponent<SpriteRenderer>().sortingOrder, Is.LessThan(lowSr.sortingOrder));
                }

                // 双节原地热切换校验
                Assert.That(springProp, Is.Not.Null);
                Assert.That(midAutumnProp, Is.Not.Null);
                Assert.That(springProp.gameObject.activeSelf, Is.True);
                Assert.That(midAutumnProp.gameObject.activeSelf, Is.False);
                modular.SetAppearance("mid-autumn");
                Assert.That(modular.ActiveAppearance, Is.EqualTo("mid-autumn"));
                Assert.That(springProp.gameObject.activeSelf, Is.False);
                Assert.That(midAutumnProp.gameObject.activeSelf, Is.True);
            }
            finally
            {
                map?.Dispose();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void YunyinEstateMeets8xClarityAnd80PercentWalkableAreaTarget()
        {
            var spring = CurrentMapCatalog.Find("yunyin-estate")?.ForAppearance("spring");
            var midAutumn = CurrentMapCatalog.Find("yunyin-estate")?.ForAppearance("mid-autumn");
            Assert.That(spring, Is.Not.Null);
            Assert.That(midAutumn, Is.Not.Null);
            Assert.That(spring.SharesNavigationWith(midAutumn), Is.True, "双节必须共用同一份 320x200 导航网格");

            Assert.That(spring.WorldRect.width, Is.GreaterThanOrEqualTo(320f));
            Assert.That(spring.WorldRect.height, Is.GreaterThanOrEqualTo(200f));
            Assert.That(spring.PixelsPerWorldUnit, Is.GreaterThanOrEqualTo(128f));
            Assert.That(TianyongCameraController.ResolveMapMinimumZoom(spring.SceneConfigId, spring.PixelsPerWorldUnit),
                Is.EqualTo(8f), "128 PPU 模块化场景必须解锁 8m 近景推镜");

            int walkable = 0, total = 0;
            for (int z = 0; z < 208; z += 2)
            {
                for (int x = 0; x < 320; x += 2)
                {
                    total++;
                    if (spring.IsWalkable(new Vector3(x + 0.5f, 0f, z + 0.5f))) walkable++;
                }
            }
            float ratio = (float)walkable / total;
            Assert.That(ratio, Is.GreaterThanOrEqualTo(0.80f), $"云隐仙府可跑面积占比 {ratio:P1} 未达 80%");
            Assert.That(spring.IsWalkable(spring.Spawn), Is.True);
            Assert.That(spring.IsWalkable(new Vector3(94.5f, 0f, 134.75f)), Is.True, "高台礼仪大台阶必须可通行");
            Assert.That(spring.IsWalkable(new Vector3(225.5f, 0f, 140.75f)), Is.True, "汉白玉石拱桥必须可通行");
            Assert.That(spring.IsWalkable(new Vector3(236f, 0f, 64f)), Is.True, "东南牌楼山门门洞必须可通行");
            Assert.That(spring.IsWalkable(new Vector3(75f, 0f, 57.5f)), Is.True, "西南演武高台必须可通行");
            Assert.That(spring.IsWalkable(new Vector3(296f, 0f, 118f)), Is.False, "翡翠荷花水湾深水必须阻挡");
        }
    }
}
