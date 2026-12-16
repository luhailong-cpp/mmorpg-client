using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using MmorpgClient.Game.CityNpc;
using MmorpgClient.World;
using MmorpgClient.World.CurrentMaps;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    using Object = UnityEngine.Object;
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>基准/改造对比专用离屏 Unity 渲染截图工具（仅 Editor 测试集使用，不写入运行期代码）。</summary>
    public static class SceneBenchmarkCapture
    {
        public static void CaptureBaselineFromCommandLine() => CaptureAll("baseline", neutralPreEditMode: true);
        public static void CaptureAfterFromCommandLine() => CaptureAll("after", neutralPreEditMode: false);

        public static void CaptureModularYunyinFromCommandLine()
        {
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../.codex-artifacts/modular-yunyin"));
            Directory.CreateDirectory(outDir);
            CaptureMapView("modular", "yunyin-estate", "spring", 64f, new Vector3(108f, 0f, 67.25f), 1920, 1080,
                Path.Combine(outDir, "yunyin_spring_full.png"), includeCast: false, neutralPreEditMode: false);
            CaptureMapView("modular", "yunyin-estate", "mid-autumn", 64f, new Vector3(108f, 0f, 67.25f), 1920, 1080,
                Path.Combine(outDir, "yunyin_midautumn_full.png"), includeCast: false, neutralPreEditMode: false);
            CaptureMapView("modular", "yunyin-estate", "spring", 22f, null, 1920, 1080,
                Path.Combine(outDir, "yunyin_spring_closeup_cast.png"), includeCast: true, neutralPreEditMode: false);
            Debug.Log("[SceneBenchmarkCapture] Saved modular yunyin-estate captures to " + outDir);
        }

        public static void CaptureBeforeAndAfterFromCommandLine()
        {
            CaptureAll("baseline", neutralPreEditMode: true);
            CaptureAll("after", neutralPreEditMode: false);

            // 按 craft-game-floors visual-scorecard 要求，切换至移动端最低默认档位（Medium / index 2）补采一帧校验。
            int savedQuality = QualitySettings.GetQualityLevel();
            try
            {
                QualitySettings.SetQualityLevel(2, true);
                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../.codex-artifacts/scene-benchmark"));
                CaptureMapView("after_medium", "main", "spring", 24f, null, 1920, 1080,
                    Path.Combine(outDir, "after_main_24_medium.png"), includeCast: true, neutralPreEditMode: false);
                Debug.Log("[SceneBenchmarkCapture] Lower-tier check qualityIndex=" + QualitySettings.GetQualityLevel() +
                          " (" + QualitySettings.names[QualitySettings.GetQualityLevel()] + ")");
            }
            finally
            {
                QualitySettings.SetQualityLevel(savedQuality, true);
            }
        }

        public static void CaptureAll(string stageTag, bool neutralPreEditMode = false)
        {
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../.codex-artifacts/scene-benchmark"));
            Directory.CreateDirectory(outDir);

            CaptureMapView(stageTag, "main", "spring", 24f, null, 1920, 1080,
                Path.Combine(outDir, stageTag + "_main_24.png"), includeCast: true, neutralPreEditMode);
            CaptureMapView(stageTag, "main", "spring", 12f, null, 1920, 1080,
                Path.Combine(outDir, stageTag + "_main_12.png"), includeCast: true, neutralPreEditMode);
            CaptureMapView(stageTag, "main", "spring", 16f, new Vector3(68f, 0f, 94f), 1920, 1080,
                Path.Combine(outDir, stageTag + "_main_canal_16.png"), includeCast: false, neutralPreEditMode);
            CaptureMapView(stageTag, "waterfall-town", "spring", 24f, null, 1920, 1080,
                Path.Combine(outDir, stageTag + "_waterfall_24.png"), includeCast: true, neutralPreEditMode);

            Debug.Log("[SceneBenchmarkCapture] Saved screenshots for stage=" + stageTag + " to " + outDir);
        }

        private static void CaptureMapView(
            string stageTag,
            string mapKey,
            string appearance,
            float orthoSize,
            Vector3? focusOverride,
            int width,
            int height,
            string outputPath,
            bool includeCast,
            bool neutralPreEditMode)
        {
            var root = new GameObject("SceneBenchmarkRoot_" + mapKey);
            TianyongMapInstance map = null;
            RenderTexture rt = null;
            Texture2D tex = null;
            GameObject camGo = null;

            try
            {
                var def = CurrentMapCatalog.Find(mapKey)?.ForAppearance(appearance) ?? CurrentMapCatalog.Find(mapKey);
                if (def == null) throw new InvalidOperationException("Missing map in catalog: " + mapKey);

                map = CurrentMapBuilder.Build(root.transform, def);
                map.Root.SetActive(true);
                TianyongLighting.Apply(TianyongTheme.City, null);

                camGo = new GameObject("BenchmarkCamera");
                camGo.tag = "MainCamera";
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = orthoSize;
                cam.aspect = (float)width / height;
                cam.nearClipPlane = -200f;
                cam.farClipPlane = 400f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = TianyongCameraController.ResolveSceneBackgroundColorOverride(def.SceneConfigId)
                    ?? new Color(0.08f, 0.10f, 0.12f, 1f);

                Vector3 focus = focusOverride ?? def.Spawn;
                Quaternion rot = Quaternion.Euler(90f, 0f, 0f);
                camGo.transform.SetPositionAndRotation(focus + rot * (Vector3.back * 60f), rot);

                var streaming = map.Root.GetComponent<CurrentMapTileStreaming>();
                if (streaming != null)
                {
                    float deadline = Time.realtimeSinceStartup + 8f;
                    int lastCount = -1;
                    while (Time.realtimeSinceStartup < deadline)
                    {
                        streaming.Tick(cam, focus);
                        int loaded = streaming.LoadedVisibleTilePaths.Length;
                        if (loaded >= 6 && loaded == lastCount) break;
                        lastCount = loaded;
                        Thread.Sleep(20);
                    }
                    streaming.Tick(cam, focus);
                }

                if (includeCast)
                    SpawnRepresentativeCast(root.transform, focus, cam);

                if (neutralPreEditMode)
                    ApplyNeutralPreEditBaseline(map.Root);

                InvokeAtmosphereAndActors(map.Root, root.transform, cam, !neutralPreEditMode);

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.targetTexture = rt;
                // Render one warm-up pass before ReadPixels per craft-game-floors visual-scorecard.
                cam.Render();
                cam.Render();

                RenderTexture prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;

                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
                Debug.Log($"[SceneBenchmarkCapture] {stageTag} {mapKey} ortho={orthoSize} tiles={streaming?.LoadedVisibleTilePaths.Length ?? 0} -> {outputPath}");
            }
            finally
            {
                if (camGo != null)
                {
                    var c = camGo.GetComponent<Camera>();
                    if (c != null) c.targetTexture = null;
                    Object.DestroyImmediate(camGo);
                }
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                if (tex != null) Object.DestroyImmediate(tex);
                map?.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        private static void ApplyNeutralPreEditBaseline(GameObject mapRoot)
        {
            foreach (var r in mapRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mat = r != null ? r.sharedMaterial : null;
                if (mat == null) continue;
                if (mat.HasProperty("_GroundSaturation")) mat.SetFloat("_GroundSaturation", 1f);
                if (mat.HasProperty("_GroundContrast")) mat.SetFloat("_GroundContrast", 1f);
                if (mat.HasProperty("_GroundBrightness")) mat.SetFloat("_GroundBrightness", 1f);
                if (mat.HasProperty("_GroundTint")) mat.SetColor("_GroundTint", Color.white);
            }
            var atmo = mapRoot.GetComponent<CurrentMapAtmosphere>();
            if (atmo != null) atmo.enabled = false;
            var cloud = mapRoot.transform.Find(CurrentMapAtmosphere.CloudShadowObjectName);
            if (cloud != null) cloud.gameObject.SetActive(false);
            var water = mapRoot.transform.Find(CurrentMapAtmosphere.WaterGroupObjectName);
            if (water != null) water.gameObject.SetActive(false);
        }

        private static void SpawnRepresentativeCast(Transform parent, Vector3 focus, Camera cam)
        {
            var hero = new GameObject("BenchHero");
            hero.transform.SetParent(parent, false);
            hero.transform.position = focus + new Vector3(-4.5f, 0f, -1.5f);
            QdaoBoySpriteAnimator.TryAttach(hero, "24_lu_dongbin");
            var heroAnim = hero.GetComponent<QdaoBoySpriteAnimator>();
            if (heroAnim != null) heroAnim.EnsureDirectionFrames(0);

            var npcDef = CityNpcCatalog.Npcs.FirstOrDefault(n => n.Id == "guiyuan_elder") ?? CityNpcCatalog.Npcs.FirstOrDefault();
            if (npcDef != null)
            {
                var npc = GuiyuanCityNpcActor.Create(parent, npcDef);
                if (npc != null)
                {
                    var dedicated = Resources.Load<Sprite>(npcDef.DedicatedSpriteKey);
                    if (dedicated != null)
                    {
                        typeof(GuiyuanCityNpcActor)
                            .GetMethod("AttachDedicatedSprite", BindingFlags.Instance | BindingFlags.NonPublic)
                            ?.Invoke(npc, new object[] { npc.gameObject, dedicated });
                    }
                    npc.transform.position = focus + new Vector3(1.5f, 0f, 1.0f);
                    npc.RefreshDedicatedVisual(cam);
                }
            }

            var spritePetGo = new GameObject("BenchSpritePet");
            spritePetGo.transform.SetParent(parent, false);
            spritePetGo.transform.position = focus + new Vector3(-1.5f, 0f, -3.5f);
            var spritePet = spritePetGo.AddComponent<QdaoPetSpriteAnimator>();
            spritePet.SetIdentity("21-chitu-horse");
            spritePet.Play("idle", "E");

            var rigPetGo = new GameObject("BenchRigPet");
            rigPetGo.transform.SetParent(parent, false);
            rigPetGo.transform.position = focus + new Vector3(5.5f, 0f, -2.2f);
            var rigPet = rigPetGo.AddComponent<QdaoPetSpriteAnimator>();
            rigPet.SetIdentity("02-jiangling");
            rigPet.Play("idle", "E");
        }

        private static void InvokeAtmosphereAndActors(GameObject mapRoot, Transform benchRoot, Camera cam, bool enableAtmosphere)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            foreach (var mb in benchRoot.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var t = mb.GetType();
                if (t.Name == "CurrentMapAtmosphere")
                {
                    if (enableAtmosphere)
                        t.GetMethod("RefreshAndStepForTest", flags)?.Invoke(mb, new object[] { cam, 1.25f });
                    continue;
                }
                if (t.Name == "QdaoBoySpriteAnimator" || t.Name == "QdaoPetSpriteAnimator" || t.Name == "GuiyuanCityNpcActor")
                {
                    t.GetMethod("LateUpdate", flags)?.Invoke(mb, null);
                }
            }
            if (enableAtmosphere)
            {
                foreach (var mb in mapRoot.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb != null && mb.GetType().Name == "CurrentMapAtmosphere")
                        mb.GetType().GetMethod("RefreshAndStepForTest", flags)?.Invoke(mb, new object[] { cam, 0.016f });
                }
            }
        }
    }
}
