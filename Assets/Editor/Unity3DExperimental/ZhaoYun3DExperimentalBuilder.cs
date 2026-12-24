#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;

namespace MmorpgClient.Editor.Unity3DExperimental
{
    using Transform = UnityEngine.Transform;
    using Vector2 = UnityEngine.Vector2;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 导入 img2threejs 程序化生成的 3D 赵云（zhao_yun_img2threejs.dae），自动构建 URP 材质与 Prefab，
    /// 并一键生成「3D vs 2D 同屏对比场景」和「天墉城实机 3D 赵云试玩场景」。
    /// </summary>
    [InitializeOnLoad]
    public static class ZhaoYun3DExperimentalBuilder
    {
        private const string AssetRoot = "Assets/Art/Characters/3DExperimental/xl_02_zhao_yun_img2threejs";
        private const string ModelPath = AssetRoot + "/zhao_yun_img2threejs.dae";
        private const string ManifestPath = AssetRoot + "/materials_manifest.json";
        private const string TexturesFolder = AssetRoot + "/Textures";
        private const string MaterialsFolder = AssetRoot + "/Materials";
        private const string PrefabPath = "Assets/Resources/World/Characters/3DExperimental/xl_02_zhao_yun_3D.prefab";
        private const string CompareScenePath = "Assets/Scenes/World/Qdao3DExperimental_ZhaoYunCompare.unity";
        private const string Tianyong3DScenePath = "Assets/Scenes/World/TianyongSandbox_3DZhaoYunTest.unity";
        private const string BaseTianyongScenePath = "Assets/Scenes/World/GuiyuanCity.unity";
        private const string VerificationOutDir = "tools/experimental/img2threejs_zhao_yun/unity_screenshots";
        private const string ToonShaderName = "World/QdaoAnimeToon";

        static ZhaoYun3DExperimentalBuilder()
        {
            EditorApplication.delayCall += AutoSyncIfOutdated;
        }

        private static void AutoSyncIfOutdated()
        {
            if (Application.isBatchMode || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (!File.Exists(ManifestPath) || !File.Exists(ModelPath)) return;

            bool needsSync = !File.Exists(PrefabPath);
            if (!needsSync && File.GetLastWriteTimeUtc(ManifestPath) > File.GetLastWriteTimeUtc(PrefabPath))
                needsSync = true;
            if (!needsSync)
            {
                var mat0 = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/ZY_Mat_00.mat");
                if (mat0 == null || mat0.shader == null || mat0.shader.name != ToonShaderName)
                    needsSync = true;
            }
            if (!needsSync) return;

            string activeScenePath = SceneManager.GetActiveScene().path;
            try
            {
                BuildPrefabAndScenes();
                if (!string.IsNullOrEmpty(activeScenePath) && File.Exists(activeScenePath))
                    EditorSceneManager.OpenScene(activeScenePath, OpenSceneMode.Single);
                Debug.Log("[ZhaoYun3D] Auto-synced Pass 7 model + QdaoAnimeToon shader materials & Prefab.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZhaoYun3D] Auto-sync deferred: " + ex.Message);
            }
        }

        [MenuItem("Tools/Qdao/3D Experimental/1. Build img2threejs 3D Zhao Yun Prefab + Scenes (重建 3D 资产与场景)")]
        public static void BuildAllMenu()
        {
            BuildPrefabAndScenes();
            Debug.Log("[ZhaoYun3D] Built URP materials, 3D Prefab, 3D-vs-2D Compare Scene, and Tianyong 3D Test Scene.");
        }

        [MenuItem("Tools/Qdao/3D Experimental/2. Open 3D vs 2D Zhao Yun Compare Scene (360° 对比场景)")]
        public static void OpenCompareSceneMenu()
        {
            if (!File.Exists(CompareScenePath)) BuildPrefabAndScenes();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CompareScenePath, OpenSceneMode.Single);
            Debug.Log("[ZhaoYun3D] 已打开 3D vs 2D 赵云同屏对比场景 -> 点顶部 ▶ Play 即可 360° 旋转、切动作与 2D 骨骼实时对比！");
        }

        [MenuItem("Tools/Qdao/3D Experimental/3. Open Tianyong City 3D Zhao Yun Test (天墉城实机 3D 跑图对比)")]
        public static void OpenTianyong3DSceneMenu()
        {
            if (!File.Exists(Tianyong3DScenePath)) BuildPrefabAndScenes();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Tianyong3DScenePath, OpenSceneMode.Single);
            Debug.Log("[ZhaoYun3D] 已打开天墉城 3D 赵云实机测试场景 -> 点顶部 ▶ Play 用 WASD 360° 跑图、J/K/L 出招、Tab 切换 3D/2D 操控！");
        }

        /// <summary>Unity CLI batchmode entry: build materials, prefab, both scenes, and capture real camera screenshots.</summary>
        public static void BuildAndCaptureFromCommandLine()
        {
            try
            {
                BuildPrefabAndScenes();
                CaptureVerificationRenders();
                Debug.Log("[ZhaoYun3D] BuildAndCaptureFromCommandLine SUCCEEDED.");
            }
            catch (Exception ex)
            {
                Debug.LogError("[ZhaoYun3D] BuildAndCaptureFromCommandLine FAILED: " + ex);
                throw;
            }
        }

        public static GameObject BuildPrefabAndScenes()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (!File.Exists(ModelPath))
                throw new FileNotFoundException("Missing converted img2threejs model: " + ModelPath);

            EnsureFolder(MaterialsFolder);
            EnsureFolder(Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));

            // 1. Configure extracted PNG texture importers cleanly (sRGB, crisp filtering)
            if (Directory.Exists(TexturesFolder))
            {
                foreach (var texFile in Directory.GetFiles(TexturesFolder, "*.png"))
                {
                    string assetPath = texFile.Replace('\\', '/');
                    var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (ti != null)
                    {
                        ti.textureType = TextureImporterType.Default;
                        ti.sRGBTexture = true;
                        ti.wrapMode = TextureWrapMode.Repeat;
                        ti.filterMode = FilterMode.Bilinear;
                        ti.mipmapEnabled = true;
                        ti.maxTextureSize = 1024;
                        ti.SaveAndReimport();
                    }
                }
            }

            // 2. Build URP Lit materials from glb_to_unity_dae.py manifest (converting glTF linear colors -> Unity sRGB!)
            var matMap = BuildMaterialsFromManifest();

            // 3. Configure ModelImporter to use our URP materials & import clean normals/UVs
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException("ModelImporter not found for " + ModelPath);

            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importAnimation = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            foreach (var kv in matMap)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                importer.AddRemap(id, kv.Value);
            }
            importer.SaveAndReimport();

            // 4. Assemble clean 3D Prefab (Root -> VisualTiltPivot -> VisualYawPivot -> ImportedModel)
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (modelAsset == null)
                throw new InvalidOperationException("Failed to load imported 3D model asset: " + ModelPath);

            var root = new GameObject("xl_02_zhao_yun_3D");
            var tiltPivot = new GameObject("VisualTiltPivot");
            tiltPivot.transform.SetParent(root.transform, false);
            var yawPivot = new GameObject("VisualYawPivot");
            yawPivot.transform.SetParent(tiltPivot.transform, false);

            var modelInstance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            modelInstance.name = "ZhaoYun_MeshHierarchy";
            modelInstance.transform.SetParent(yawPivot.transform, false);
            modelInstance.transform.localPosition = Vector3.zero;
            modelInstance.transform.localRotation = Quaternion.identity;
            modelInstance.transform.localScale = Vector3.one;

            // Ensure every MeshRenderer has the exact remapped URP material (defensive against DAE fallback names)
            foreach (var mr in modelInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                var shared = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string clean = shared[i].name.Replace(" (Instance)", string.Empty).Trim();
                    if (matMap.TryGetValue(clean, out var mapped))
                    {
                        shared[i] = mapped;
                        changed = true;
                    }
                    else
                    {
                        foreach (var kv in matMap)
                        {
                            if (clean.Contains(kv.Key))
                            {
                                shared[i] = kv.Value;
                                changed = true;
                                break;
                            }
                        }
                    }
                }
                if (changed) mr.sharedMaterials = shared;
            }

            var ctrl = root.AddComponent<ZhaoYun3DActorController>();
            ctrl.ConfigurePivots(tiltPivot.transform, yawPivot.transform, topDownMode: false);

            var savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);

            // 5. Build both comparison & Tianyong playtest scenes
            BuildCompareScene(savedPrefab);
            BuildTianyong3DScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return savedPrefab;
        }

        private static Dictionary<string, Material> BuildMaterialsFromManifest()
        {
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            var toonShader = Shader.Find(ToonShaderName)
                ?? Resources.Load<Shader>("World/Shaders/QdaoAnimeToon")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            if (toonShader == null)
                throw new InvalidOperationException("Unable to locate QdaoAnimeToon or URP Lit shader.");
            bool usingToon = toonShader.name == ToonShaderName;

            var doc = JObject.Parse(File.ReadAllText(ManifestPath));
            var mats = doc["materials"] as JArray;
            if (mats == null) return result;

            foreach (var item in mats)
            {
                string id = item.Value<string>("id");
                string matName = item.Value<string>("name") ?? id;
                bool doubleSided = item.Value<bool>("doubleSided");
                var bcArr = item["baseColor"] as JArray;
                // glTF baseColorFactor is linear RGB -> convert to sRGB (.gamma) for Unity Color!
                Color linearCol = bcArr != null && bcArr.Count >= 4
                    ? new Color((float)bcArr[0], (float)bcArr[1], (float)bcArr[2], (float)bcArr[3])
                    : Color.white;
                Color srgbCol = linearCol.gamma;
                srgbCol.a = linearCol.a;

                float metallic = item.Value<float>("metallic");
                float roughness = item.Value<float>("roughness");
                string texFile = item.Value<string>("baseColorTex");
                var uvScaleArr = item["uvScale"] as JArray;
                Vector2 uvScale = uvScaleArr != null && uvScaleArr.Count >= 2
                    ? new Vector2((float)uvScaleArr[0], (float)uvScaleArr[1])
                    : Vector2.one;

                string matAssetPath = $"{MaterialsFolder}/{id}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
                if (mat == null)
                {
                    mat = new Material(toonShader);
                    AssetDatabase.CreateAsset(mat, matAssetPath);
                }
                else
                {
                    mat.shader = toonShader;
                }

                mat.SetColor("_BaseColor", srgbCol);
                mat.SetFloat("_Cull", doubleSided ? 0f : 2f); // 0=Off (Double-sided), 2=Back

                if (!string.IsNullOrEmpty(texFile))
                {
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/{texFile}");
                    if (tex != null)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        mat.SetTextureScale("_BaseMap", uvScale);
                    }
                }
                else
                {
                    mat.SetTexture("_BaseMap", null);
                }

                Color emCol = Color.black;
                var emArr = item["emissive"] as JArray;
                if (emArr != null && emArr.Count >= 3 && ((float)emArr[0] + (float)emArr[1] + (float)emArr[2]) > 0.001f)
                    emCol = new Color((float)emArr[0], (float)emArr[1], (float)emArr[2]).gamma * 1.15f;

                if (usingToon)
                {
                    ApplyAnimeToonPreset(mat, matName, doubleSided, emCol);
                }
                else
                {
                    mat.SetFloat("_Metallic", Mathf.Clamp(metallic * 0.42f, 0f, 0.50f));
                    mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - roughness) * 0.68f);
                    if (emCol.maxColorComponent > 0.001f)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", emCol);
                    }
                }

                EditorUtility.SetDirty(mat);
                result[id] = mat;
            }

            return result;
        }

        private static void ApplyAnimeToonPreset(Material mat, string matName, bool doubleSided, Color emission)
        {
            // Defaults tuned for GuoFeng watercolor cel-shading matching Style 7 2D art
            Color shadowTint = new Color(0.76f, 0.80f, 0.93f, 1f);
            float threshold = 0.06f;
            float feather = 0.16f;
            float faceFlatness = 0.20f;
            Color specColor = new Color(1.0f, 0.99f, 0.96f, 1f);
            float specPower = 24f;
            float specThreshold = 0.55f;
            float specStrength = 0.14f;
            Color rimColor = new Color(1.0f, 0.98f, 0.94f, 1f);
            float rimStrength = 0.15f;
            float innerInk = 0.10f;
            Color outlineColor = new Color(0.26f, 0.24f, 0.38f, 1f);
            float outlineWidth = doubleSided ? 0f : 1.35f;

            if (matName.Contains("Face"))
            {
                shadowTint = new Color(0.96f, 0.84f, 0.80f, 1f);
                threshold = -0.18f;
                feather = 0.28f;
                faceFlatness = 0.88f; // Bright porcelain anime face, zero grey sphere shadows!
                specStrength = 0f;
                rimStrength = 0.06f;
                innerInk = 0f;
                outlineColor = new Color(0.48f, 0.30f, 0.25f, 1f);
                outlineWidth = 1.35f;
            }
            else if (matName.Contains("Skin"))
            {
                shadowTint = new Color(0.93f, 0.79f, 0.75f, 1f);
                faceFlatness = 0.62f;
                specStrength = 0f;
                rimStrength = 0.08f;
                innerInk = 0.04f;
                outlineColor = new Color(0.48f, 0.30f, 0.25f, 1f);
                outlineWidth = 1.25f;
            }
            else if (matName.Contains("Hair"))
            {
                shadowTint = new Color(0.64f, 0.50f, 0.50f, 1f);
                faceFlatness = 0.24f;
                specColor = new Color(0.96f, 0.84f, 0.80f, 1f);
                specPower = 18f;
                specThreshold = 0.44f;
                specStrength = 0.20f;
                rimStrength = 0.14f;
                innerInk = 0.12f;
                outlineColor = new Color(0.21f, 0.13f, 0.13f, 1f);
                outlineWidth = 1.35f;
            }
            else if (matName.Contains("Silver") || matName.Contains("Blade"))
            {
                shadowTint = new Color(0.72f, 0.76f, 0.90f, 1f);
                faceFlatness = 0.18f;
                specColor = Color.white;
                specPower = 32f;
                specThreshold = 0.46f;
                specStrength = 0.34f;
                rimStrength = 0.22f;
                innerInk = 0.16f;
                outlineColor = new Color(0.26f, 0.25f, 0.38f, 1f);
                outlineWidth = 1.35f;
            }
            else if (matName.Contains("Scale"))
            {
                shadowTint = new Color(0.77f, 0.80f, 0.92f, 1f);
                faceFlatness = 0.28f;
                specPower = 26f;
                specStrength = 0.20f;
                rimStrength = 0.16f;
                innerInk = 0.16f;
                outlineColor = new Color(0.28f, 0.27f, 0.40f, 1f);
                outlineWidth = 0f; // Open double-sided tassets rely on crisp interior Fresnel ink
            }
            else if (matName.Contains("Gold"))
            {
                shadowTint = new Color(0.76f, 0.62f, 0.42f, 1f);
                specColor = new Color(1f, 0.96f, 0.82f, 1f);
                specPower = 30f;
                specStrength = 0.30f;
                rimStrength = 0.18f;
                outlineColor = new Color(0.36f, 0.27f, 0.16f, 1f);
                outlineWidth = 1.15f;
            }
            else if (matName.Contains("RoyalBlue") || matName.Contains("Tabard") || matName.Contains("CapeInner") || matName.Contains("Ribbon"))
            {
                shadowTint = new Color(0.58f, 0.65f, 0.88f, 1f);
                faceFlatness = 0.26f;
                specStrength = 0.06f;
                rimStrength = 0.14f;
                innerInk = 0.16f;
                outlineColor = new Color(0.18f, 0.22f, 0.44f, 1f);
                outlineWidth = (doubleSided || matName.Contains("CapeInner")) ? 0f : 1.25f;
            }
            else if (matName.Contains("Ivory") || matName.Contains("CapeOuter"))
            {
                shadowTint = new Color(0.79f, 0.82f, 0.93f, 1f);
                faceFlatness = 0.30f;
                specStrength = 0.04f;
                rimStrength = 0.10f;
                innerInk = 0.16f;
                outlineColor = new Color(0.30f, 0.28f, 0.40f, 1f);
                outlineWidth = 0f;
            }
            else if (matName.Contains("Crimson"))
            {
                shadowTint = new Color(0.65f, 0.20f, 0.24f, 1f);
                faceFlatness = 0.24f;
                specStrength = 0.14f;
                rimStrength = 0.20f;
                outlineColor = new Color(0.42f, 0.10f, 0.12f, 1f);
                outlineWidth = 1.20f;
            }
            else if (matName.Contains("Sapphire"))
            {
                shadowTint = new Color(0.45f, 0.66f, 1.0f, 1f);
                specStrength = 0.55f;
                rimStrength = 0.35f;
                outlineColor = new Color(0.14f, 0.24f, 0.52f, 1f);
                outlineWidth = 1.0f;
            }

            mat.SetColor("_ShadowTint", shadowTint);
            mat.SetFloat("_ShadowThreshold", threshold);
            mat.SetFloat("_ShadowFeather", feather);
            mat.SetFloat("_FaceFlatness", faceFlatness);
            mat.SetColor("_SpecColor", specColor);
            mat.SetFloat("_SpecPower", specPower);
            mat.SetFloat("_SpecThreshold", specThreshold);
            mat.SetFloat("_SpecStrength", specStrength);
            mat.SetColor("_RimColor", rimColor);
            mat.SetFloat("_RimStrength", rimStrength);
            mat.SetFloat("_InnerInkStrength", innerInk);
            mat.SetColor("_OutlineColor", outlineColor);
            mat.SetFloat("_OutlineWidth", outlineWidth);
            mat.SetColor("_EmissionColor", emission);
        }

        private static void BuildCompareScene(GameObject prefab3D)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Balanced daylight ambient + 3-point studio lighting (avoids blowing out white silk & silver armor)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.48f, 0.52f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.41f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.33f, 0.30f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.76f, 0.74f, 0.70f, 1f);
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            camGo.transform.position = new Vector3(0f, 6.0f, -12.5f);
            camGo.transform.LookAt(new Vector3(0f, 3.6f, 0f));

            // Natural unclipped key + soft fill + subtle rim lights
            CreateDirectionalLight("KeyLight", new Vector3(38f, 32f, 0f), new Color(1.0f, 0.96f, 0.90f), 0.85f);
            CreateDirectionalLight("FillLight", new Vector3(18f, -130f, 0f), new Color(0.84f, 0.90f, 1.0f), 0.28f);
            CreateDirectionalLight("RimLight", new Vector3(24f, 165f, 0f), new Color(1.0f, 0.93f, 0.84f), 0.24f);

            // Warm stone pedestal floor
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ComparisonFloor";
            floor.transform.position = Vector3.zero;
            floor.transform.localScale = new Vector3(3.0f, 1f, 3.0f);
            var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            floorMat.SetColor("_BaseColor", new Color(0.58f, 0.55f, 0.50f, 1f));
            floorMat.SetFloat("_Smoothness", 0.08f);
            AssetDatabase.CreateAsset(floorMat, $"{MaterialsFolder}/ComparisonFloor.mat");
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            // Left: Existing 2D Skeletal Rig Zhao Yun (xl_02_zhao_yun)
            Qdao2DSkeletalActorController actor2D = null;
            var prefab2D = Qdao2DSkeletalRigCatalog.TryLoadPrefab("xl_02_zhao_yun");
            if (prefab2D != null)
            {
                var inst2D = (GameObject)PrefabUtility.InstantiatePrefab(prefab2D);
                inst2D.name = "ZhaoYun_2D_SkeletalRig";
                inst2D.transform.position = new Vector3(-3.0f, 0f, 0f);
                inst2D.transform.rotation = Quaternion.identity;
                inst2D.transform.localScale = Vector3.one;
                actor2D = inst2D.GetComponent<Qdao2DSkeletalActorController>();
                if (actor2D != null) actor2D.SetDirection8(4); // S (front)
            }

            // Right: New img2threejs 3D Zhao Yun (matched to 2D skeletal height ~7.6 u)
            var inst3D = (GameObject)PrefabUtility.InstantiatePrefab(prefab3D);
            inst3D.name = "ZhaoYun_3D_img2threejs";
            inst3D.transform.position = new Vector3(3.0f, 0f, 0f);
            inst3D.transform.rotation = Quaternion.identity;
            inst3D.transform.localScale = Vector3.one * 4.2f;
            var actor3D = inst3D.GetComponent<ZhaoYun3DActorController>();
            if (actor3D != null)
            {
                actor3D.SetAlignToTopDownCamera(false);
                // yaw=0° faces camera (-Z) via 180 - yaw
                actor3D.SetFacingYawDegrees(0f, instant: true);
            }

            var driverGo = new GameObject("ZhaoYun3DCompareDriver");
            var driver = driverGo.AddComponent<ZhaoYun3DCompareDriver>();
            driver.ConfigureShowcase(actor2D, actor3D, cam);

            EditorSceneManager.SaveScene(scene, CompareScenePath);
        }

        private static void BuildTianyong3DScene()
        {
            if (!File.Exists(BaseTianyongScenePath))
                throw new FileNotFoundException("Missing base TianyongSandbox scene: " + BaseTianyongScenePath);

            var scene = EditorSceneManager.OpenScene(BaseTianyongScenePath, OpenSceneMode.Single);
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<TianyongSandboxBootstrap>();
            if (bootstrap != null)
            {
                var so = new SerializedObject(bootstrap);
                var prop = so.FindProperty("characterId");
                if (prop != null)
                {
                    prop.stringValue = "xl_02_zhao_yun";
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            var existing = UnityEngine.Object.FindAnyObjectByType<ZhaoYun3DCompareDriver>();
            var bridge = existing != null ? existing : new GameObject("ZhaoYun3DTianyongBridge").AddComponent<ZhaoYun3DCompareDriver>();
            bridge.ConfigureTianyongSandbox();

            EditorSceneManager.SaveScene(scene, Tianyong3DScenePath);
        }

        private static void CaptureVerificationRenders()
        {
            Directory.CreateDirectory(VerificationOutDir);

            // 1. Capture 3D vs 2D Comparison Scene (Front + 3/4 + Back angles!)
            EditorSceneManager.OpenScene(CompareScenePath, OpenSceneMode.Single);
            var cam = Camera.main;
            var actor3D = UnityEngine.Object.FindAnyObjectByType<ZhaoYun3DActorController>();
            var actor2D = UnityEngine.Object.FindAnyObjectByType<Qdao2DSkeletalActorController>();

            if (cam != null && actor3D != null)
            {
                // Warm up DX12 shader/texture uploads so frame 1 never shows uninitialized texture slots
                WarmupCamera(cam);

                // Front 3D vs 2D side-by-side
                actor2D?.SetDirection8(4);
                actor3D.SetFacingYawDegrees(0f, instant: true);
                RenderCameraToPng(cam, 1280, 720, Path.Combine(VerificationOutDir, "01_unity_compare_front.png"));

                // SE 3/4 3D vs 2D side-by-side
                actor2D?.SetDirection8(3);
                actor3D.SetFacingYawDegrees(40f, instant: true);
                RenderCameraToPng(cam, 1280, 720, Path.Combine(VerificationOutDir, "02_unity_compare_se.png"));

                // Back 3D vs 2D side-by-side
                actor2D?.SetDirection8(0);
                actor3D.SetFacingYawDegrees(180f, instant: true);
                RenderCameraToPng(cam, 1280, 720, Path.Combine(VerificationOutDir, "03_unity_compare_back.png"));

                // Close-up of 3D Zhao Yun alone in Unity URP
                actor3D.SetFacingYawDegrees(25f, instant: true);
                cam.transform.position = new Vector3(3.0f, 5.2f, -6.2f);
                cam.transform.LookAt(new Vector3(3.0f, 3.8f, 0f));
                RenderCameraToPng(cam, 1024, 1024, Path.Combine(VerificationOutDir, "04_unity_3d_closeup.png"));
            }

            // 2. Capture Tianyong City Real Map with 3D Zhao Yun standing beside 2D Zhao Yun!
            EditorSceneManager.OpenScene(Tianyong3DScenePath, OpenSceneMode.Single);
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<TianyongSandboxBootstrap>();
            if (bootstrap != null)
            {
                bootstrap.SetHelpVisible(false);
                bootstrap.BuildSandbox();

                var player = bootstrap.Player;
                var prefab3D = Resources.Load<GameObject>(ZhaoYun3DCompareDriver.ZhaoYun3DPrefabResourcePath);
                var prefab2D = Qdao2DSkeletalRigCatalog.TryLoadPrefab("xl_02_zhao_yun");
                if (player != null && prefab3D != null)
                {
                    float actorScale = player.transform.localScale.x;
                    Vector3 basePos = player.transform.position;

                    // Hide default runtime 2D player rig (whose billboard only aligns in PlayMode LateUpdate)
                    // and place a crisp top-down-aligned 2D Zhao Yun on the left beside our 3D Zhao Yun on the right.
                    foreach (var sr in player.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (sr.gameObject.name == QdaoBoySpriteAnimator.ShadowObjectName) continue;
                        sr.enabled = false;
                    }

                    if (prefab2D != null)
                    {
                        var preview2D = (GameObject)PrefabUtility.InstantiatePrefab(prefab2D);
                        preview2D.transform.SetParent(bootstrap.transform, true);
                        preview2D.transform.position = basePos + new Vector3(-2.6f * actorScale, 0.15f, 0f);
                        preview2D.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                        preview2D.transform.localScale = Vector3.one * actorScale;
                        var rig2D = preview2D.GetComponent<Qdao2DSkeletalActorController>();
                        rig2D?.SetDirection8(3); // SE 3/4
                    }

                    var preview3D = UnityEngine.Object.Instantiate(prefab3D, bootstrap.transform);
                    preview3D.transform.position = basePos + new Vector3(2.6f * actorScale, 6.0f, 0f);
                    preview3D.transform.localScale = Vector3.one * (ZhaoYun3DCompareDriver.Tianyong3DScale * actorScale);
                    var ctrl3D = preview3D.GetComponent<ZhaoYun3DActorController>();
                    if (ctrl3D != null)
                    {
                        ctrl3D.SetAlignToTopDownCamera(true, 24f);
                        ctrl3D.SetFacingYawDegrees(35f, instant: true);
                    }

                    // Keep natural daylight so neither painted map nor white silk cape overexposes
                    var sun = bootstrap.DirectionalLight;
                    if (sun != null)
                    {
                        sun.intensity = 0.85f;
                        sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
                    }
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                    RenderSettings.ambientSkyColor = new Color(0.50f, 0.54f, 0.60f);
                    RenderSettings.ambientEquatorColor = new Color(0.44f, 0.43f, 0.42f);
                    RenderSettings.ambientGroundColor = new Color(0.38f, 0.35f, 0.32f);

                    var worldCam = bootstrap.WorldCamera;
                    if (worldCam != null)
                    {
                        Vector3 mid = basePos + new Vector3(0f, 0f, 2.2f * actorScale);
                        worldCam.orthographicSize = 9.5f * actorScale;
                        worldCam.transform.position = new Vector3(mid.x, 110f, mid.z);
                        worldCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                        for (int tick = 0; tick < 20; tick++)
                        {
                            bootstrap.Map?.UpdateCityTiles(worldCam, mid);
                        }
                        WarmupCamera(worldCam);
                        RenderCameraToPng(worldCam, 1280, 720, Path.Combine(VerificationOutDir, "05_unity_tianyong_3d_vs_2d.png"));
                    }
                }
            }
        }

        private static void WarmupCamera(Camera cam)
        {
            var rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
            }
            finally
            {
                cam.targetTexture = prev;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void RenderCameraToPng(Camera cam, int width, int height, string outPath)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply(false, false);
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log("[ZhaoYun3D] Captured screenshot -> " + outPath);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void CreateDirectionalLight(string name, Vector3 euler, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        private static void EnsureFolder(string assetFolder)
        {
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            var parts = assetFolder.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
#endif
