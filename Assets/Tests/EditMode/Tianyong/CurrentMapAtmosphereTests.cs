using System.Linq;
using System.Reflection;
using MmorpgClient.Game.CityNpc;
using MmorpgClient.World;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Occlusion;
using MmorpgClient.World.Tianyong;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    public sealed class CurrentMapAtmosphereTests
    {
        private Texture2D _testTex;

        [SetUp]
        public void SetUp()
        {
            CurrentMapCatalog.ReloadDeliveries();
            _testTex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        }

        [TearDown]
        public void TearDown()
        {
            MapOcclusionRenderer.ForegroundMaterialResolver = null;
            if (_testTex != null) Object.DestroyImmediate(_testTex);
        }

        [Test]
        public void WorldShaders_AllLoadAndAreSupported()
        {
            string[] shaderPaths = new[]
            {
                CurrentMapSurfaceMaterial.OpaqueCustomShaderResourcePath,
                CurrentMapSurfaceMaterial.TransparentShaderResourcePath,
                MapOcclusionRenderer.ActorSpriteMaterialResourcePath,
                CurrentMapAtmosphere.ActorForegroundShaderPath,
                CurrentMapAtmosphere.CloudShadowShaderPath,
                CurrentMapAtmosphere.WaterRippleShaderPath,
                CurrentMapAtmosphere.AmbientMotesShaderPath,
                "World/Shaders/BattleArenaAtmosphere"
            };

            foreach (string path in shaderPaths)
            {
                var shader = Resources.Load<Shader>(path);
                Assert.That(shader, Is.Not.Null, "Missing shader resource: " + path);
                Assert.That(shader.isSupported, Is.True, "Unsupported shader on current platform: " + path);
            }
        }

        [Test]
        public void SurfaceMaterial_AppliesGroundGradingOnlyToMapGround_AndLeavesGenericTransparentNeutral()
        {
            var genericMat = CurrentMapSurfaceMaterial.CreateTransparent("GenericFx", _testTex, 3000);
            try
            {
                Assert.That(genericMat.GetFloat("_GroundSaturation"), Is.EqualTo(1f).Within(0.001f));
                Assert.That(genericMat.GetFloat("_GroundContrast"), Is.EqualTo(1f).Within(0.001f));
                Assert.That(genericMat.GetFloat("_GroundBrightness"), Is.EqualTo(1f).Within(0.001f));
            }
            finally { Object.DestroyImmediate(genericMat); }

            var springMat = CurrentMapSurfaceMaterial.Create("SpringGround", _testTex, false, 2000);
            var autumnMat = CurrentMapSurfaceMaterial.Create("AutumnGround", _testTex, true, 2000);
            try
            {
                CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(springMat, "spring");
                CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(autumnMat, "mid-autumn");

                Assert.That(springMat.GetFloat("_GroundSaturation"), Is.LessThan(1f));
                Assert.That(springMat.GetFloat("_GroundContrast"), Is.LessThan(1f));
                Assert.That(springMat.GetFloat("_GroundBrightness"), Is.LessThan(1f));
                Assert.That(autumnMat.GetFloat("_GroundSaturation"), Is.LessThan(springMat.GetFloat("_GroundSaturation")));
                Assert.That(autumnMat.GetColor("_GroundTint").b, Is.GreaterThan(springMat.GetColor("_GroundTint").b));
            }
            finally
            {
                Object.DestroyImmediate(springMat);
                Object.DestroyImmediate(autumnMat);
            }
        }

        [Test]
        public void CurrentMapBuild_AttachesAtmosphereWithoutExtraColliders_AndDisposesCleanly()
        {
            var parent = new GameObject("AtmosphereBuildTestRoot");
            var camGo = new GameObject("AtmosphereTestCamera");
            TianyongMapInstance map = null;
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 24f;
                camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                var def = CurrentMapCatalog.Find("main")?.ForAppearance("spring");
                Assert.That(def, Is.Not.Null);
                map = CurrentMapBuilder.Build(parent.transform, def);
                map.Root.SetActive(true);

                var atmosphere = map.Root.GetComponent<CurrentMapAtmosphere>();
                Assert.That(atmosphere, Is.Not.Null);
                Assert.That(map.Root.transform.childCount, Is.EqualTo(2),
                    "构建完成时必须保持底图与导航碰撞两项，氛围层按首帧延迟挂接");
                Assert.That(map.Root.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(1));

                camGo.transform.position = def.Spawn + new Vector3(0f, 60f, 0f);
                atmosphere.RefreshAndStepForTest(cam, 0.5f);

                Assert.That(map.Root.transform.Find(CurrentMapAtmosphere.CloudShadowObjectName), Is.Not.Null);
                Assert.That(map.Root.transform.Find(CurrentMapAtmosphere.WaterGroupObjectName), Is.Not.Null);
                var motes = map.Root.transform.Find(CurrentMapAtmosphere.AmbientMotesObjectName);
                Assert.That(motes, Is.Not.Null);
                Assert.That(map.Root.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(1));

                var cloudMat = atmosphere.CloudShadowMaterial;
                var waterMat = atmosphere.WaterRippleMaterial;
                var motesMat = atmosphere.AmbientMotesMaterial;
                Assert.That(cloudMat, Is.Not.Null);
                Assert.That(waterMat, Is.Not.Null);
                Assert.That(motesMat, Is.Not.Null);

                map.Dispose();
                map = null;
                Assert.That(cloudMat == null, Is.True);
                Assert.That(waterMat == null, Is.True);
                Assert.That(motesMat == null, Is.True);
                Assert.That(MapOcclusionRenderer.ForegroundMaterialResolver, Is.Null);
            }
            finally
            {
                map?.Dispose();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void Atmosphere_SuppliesMissingContactShadowsForNpcAndPet_WithoutDuplicatingHeroShadow()
        {
            var root = new GameObject("ActorShadowSyncTestRoot");
            var camGo = new GameObject("ActorShadowTestCam");
            TianyongMapInstance map = null;
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 24f;
                camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                var def = CurrentMapCatalog.Find("main")?.ForAppearance("spring");
                map = CurrentMapBuilder.Build(root.transform, def);
                map.Root.SetActive(true);
                camGo.transform.position = def.Spawn + new Vector3(0f, 60f, 0f);

                var atmosphere = map.Root.GetComponent<CurrentMapAtmosphere>();
                Assert.That(atmosphere, Is.Not.Null);

                // 1) 主角已有自带 shadow，不能重复创建。
                var hero = new GameObject("TestHero");
                hero.transform.SetParent(root.transform, false);
                hero.transform.position = def.Spawn;
                QdaoBoySpriteAnimator.TryAttach(hero, "24_lu_dongbin");
                int heroShadowsBefore = hero.GetComponentsInChildren<Transform>(true)
                    .Count(t => t.name == "shadow");

                // 2) 归元城专属立绘 NPC 原本无 shadow，应自动补齐并升级为单图前景色阶材质（含克制轮廓）。
                var npcDef = CityNpcCatalog.Npcs.FirstOrDefault(n => n.Id == "guiyuan_elder") ?? CityNpcCatalog.Npcs.First();
                var npc = GuiyuanCityNpcActor.Create(root.transform, npcDef);
                var dedicatedSprite = Resources.Load<Sprite>(npcDef.DedicatedSpriteKey);
                Assert.That(dedicatedSprite, Is.Not.Null, "缺少归元城专属立绘资源: " + npcDef.DedicatedSpriteKey);
                typeof(GuiyuanCityNpcActor)
                    .GetMethod("AttachDedicatedSprite", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(npc, new object[] { npc.gameObject, dedicatedSprite });
                npc.transform.position = def.Spawn + new Vector3(2f, 0f, 0f);
                npc.RefreshDedicatedVisual(cam);

                // 3) 宠物原本无 shadow，应自动补齐。
                var petGo = new GameObject("TestPet");
                petGo.transform.SetParent(root.transform, false);
                petGo.transform.position = def.Spawn + new Vector3(-2f, 0f, 0f);
                var pet = petGo.AddComponent<QdaoPetSpriteAnimator>();
                pet.SetIdentity("21-chitu-horse");
                pet.Play("idle", "E");

                atmosphere.RefreshAndStepForTest(cam, 0.1f);

                int heroShadowsAfter = hero.GetComponentsInChildren<Transform>(true)
                    .Count(t => t.name == "shadow");
                Assert.That(heroShadowsAfter, Is.EqualTo(heroShadowsBefore));
                Assert.That(npc.transform.Find("shadow"), Is.Not.Null);
                Assert.That(petGo.transform.Find("shadow"), Is.Not.Null);

                var npcSr = npc.transform.Find("DedicatedNpcSprite")?.GetComponent<SpriteRenderer>();
                Assert.That(npcSr, Is.Not.Null);
                Assert.That(npcSr.sharedMaterial, Is.SameAs(atmosphere.WholeForegroundMaterial));
                Assert.That(npcSr.sharedMaterial.GetFloat("_ContourStrength"), Is.GreaterThan(0.1f));
                Assert.That(atmosphere.RigForegroundMaterial.GetFloat("_ContourStrength"), Is.EqualTo(0f));

                map.Dispose();
                map = null;
                // Dispose 后，仍存活角色不得残留已销毁材质。
                Assert.That(npcSr.sharedMaterial != null, Is.True);
            }
            finally
            {
                map?.Dispose();
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(root);
            }
        }
    }
}
