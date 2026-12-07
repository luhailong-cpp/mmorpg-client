using System;
using System.Collections.Generic;
using System.IO;
using MmorpgClient.World;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D.Animation;

namespace MmorpgClient.Editor.Unity2DRig
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 《五行奇谈》通用多角色 Unity 2D 骨骼动画一键装配器（读取 Assets/Art/Characters/2DRig/<characterId>/rig_blueprint.json）：
    /// 1. 批量校准全部拆件 PNG 的 Sprite Pivot（关节旋转点）与 PPU；
    /// 2. 动态依据 layout.expressionSwaps 生成 SpriteLibraryAsset 与 SpriteResolver（常态/受击表情换脸）；
    /// 3. 生成 30fps ClampedAuto 平滑 Hermite 关键帧 AnimationClip（含循环衔接与命中/释放事件）；
    /// 4. 生成 AnimatorController（含 0.04–0.10s 平滑过渡融合）；
    /// 5. 输出开箱即用的 2D 骨骼 Prefab（含 SortingGroup、完整骨骼层级与运行时控制器）。
    /// </summary>
    public static class Qdao2DSkeletalRigBuilder
    {
        public const string RigArtBaseRoot = "Assets/Art/Characters/2DRig";
        public const string PrefabOutputFolder = "Assets/Prefabs/World/Characters";
        public const string ResourcesPrefabOutputFolder = "Assets/Resources/World/Characters/2DRig";
        public const string PetRigArtBaseRoot = "Assets/Art/Pets/2DRig";
        public const string PetPrefabOutputFolder = "Assets/Prefabs/World/Pets";
        public const string ResourcesPetPrefabOutputFolder = "Assets/Resources/World/Pets/2DRig";
        public const string MonsterRigArtBaseRoot = "Assets/Art/Monsters/2DRig";
        public const string MonsterPrefabOutputFolder = "Assets/Prefabs/World/Monsters";
        public const string ResourcesMonsterPrefabOutputFolder = "Assets/Resources/World/Monsters/2DRig";

#pragma warning disable 0649
        [Serializable]
        private sealed class Blueprint
        {
            public int schemaVersion;
            public string characterId;
            public int targetFps = 30;
            public RigLayout layout;
            public List<PartAssetRecord> partAssets;
            public Dictionary<string, ClipSpec> clips;
        }

        [Serializable]
        private sealed class RigLayout
        {
            public int canvasSize = 1024;
            public float pixelsPerUnit = 104f;
            public float feetGroundY = 926f;
            public float rootX = 512f;
            public List<BoneSpec> bones;
            public List<PartSpec> parts;
            public Dictionary<string, ExpressionSwapSpec> expressionSwaps;
        }

        [Serializable]
        private sealed class ExpressionSwapSpec
        {
            public string category = "Face";
            public Dictionary<string, string> entries;
        }

        [Serializable]
        private sealed class BoneSpec
        {
            public string name;
            public string parent;
            public float[] pos;
            public float length;
        }

        [Serializable]
        private sealed class PartSpec
        {
            public string id;
            public string bone;
            public int order;
            public float[] pivot;
            public float targetHeight;
            public float restAngle;
            public float[] offset;
        }

        [Serializable]
        private sealed class PartAssetRecord
        {
            public string id;
            public string file;
            public int width;
            public int height;
            public float[] pivot;
        }

        [Serializable]
        private sealed class ClipSpec
        {
            public int fps = 30;
            public float durationSec;
            public bool loop;
            public string eventName;
            public float eventTimeSec = -1f;
            public string expression = "Normal";
            public List<KeyframeSpec> keyframes;
        }

        [Serializable]
        private sealed class KeyframeSpec
        {
            public float t;
            public float[] pelvisPos;
            public Dictionary<string, float> rot;
        }
#pragma warning restore 0649

        [MenuItem("Tools/Qdao/2D Rig/Build All 2D Skeletal Rigs (30fps)")]
        public static void BuildAllMenu()
        {
            BuildAllCharacterRigs();
        }

        [MenuItem("Tools/Qdao/2D Rig/Build 01_sun_wukong 2D Skeletal Rig (30fps)")]
        public static void BuildSunWukongMenu()
        {
            BuildCharacterRig("01_sun_wukong");
        }

        private static readonly string[] Style1D3HeroIds =
        {
            "01_sun_wukong", "02_zhao_yun", "03_wu_song", "04_nezha",
            "05_tieshan_gongzhu", "06_diao_chan", "07_hu_sanniang", "08_daji",
            "09_lv_bu", "10_guan_yu", "11_zhuge_liang", "12_lin_chong",
            "13_lu_zhishen", "14_li_kui", "15_erlangshen", "16_sha_wujing",
        };

        private static readonly string[] FourStyleCompareIds =
        {
            "01_sun_wukong", "jq_01_sun_wukong", "cg_01_sun_wukong", "wxq_01_sun_wukong",
            "06_diao_chan", "jq_06_diao_chan", "cg_06_diao_chan", "wxq_06_diao_chan",
            "02_zhao_yun", "jq_02_zhao_yun", "cg_02_zhao_yun", "wxq_02_zhao_yun",
            "09_lv_bu", "jq_09_lv_bu", "cg_09_lv_bu", "wxq_09_lv_bu",
        };

        [MenuItem("Tools/Qdao/2D Rig/Open 2D Rig Showcase Scene (Play Preview)")]
        public static void OpenShowcaseSceneMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase.unity",
                FourStyleCompareIds,
                4,
                "四风格同屏对照（孙悟空/貂蝉/赵云/吕布）");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/1. Style 1 D3-CRISP HD (16角)")]
        public static void OpenStyle1D3ShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style1_D3.unity",
                Style1D3HeroIds,
                4,
                "Style 1 · D3-CRISP HD 超萌高定娃娃 Q 版 (16角)");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/2. Style 2 Jade-Q 清雅翠玉 (16角)")]
        public static void OpenStyle2JadeQShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style2_JadeQ.unity",
                Qdao2DSkeletalRigCatalog.JadeQCharacterIds,
                4,
                "Style 2 · Jade-Q 清雅翠玉国风 Q 版 (16角)");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/3. Style 3 Classic Guofeng 古韵墨青 (16角)")]
        public static void OpenStyle3ClassicGuofengShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style3_ClassicGuofeng.unity",
                Qdao2DSkeletalRigCatalog.ClassicGuofengCharacterIds,
                4,
                "Style 3 · Classic Guofeng 古韵墨青文雅 Q 版 (16角)");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/4. Style 4 Wuxia Jade 武侠青玉 (16角)")]
        public static void OpenStyle4WuxiaJadeShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style4_WuxiaJade.unity",
                Qdao2DSkeletalRigCatalog.WuxiaJadeCharacterIds,
                4,
                "Style 4 · Wuxia Jade 武侠青玉清朗手绘 Q 版 (16角)");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/5. Four-Style Compare (四风格同屏对照 · 孙悟空/貂蝉/赵云/吕布)")]
        public static void OpenFourStyleCompareShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_FourStyleCompare.unity",
                FourStyleCompareIds,
                4,
                "四风格同屏对照（每行同角色 4 风格：D3-CRISP / Jade-Q / Classic Guofeng / Wuxia Jade）");
        }

        private static readonly string[] Wave3FourStyleCompareIds =
        {
            "17_liu_bei", "jq_17_liu_bei", "cg_17_liu_bei", "wxq_17_liu_bei",
            "18_zhang_fei", "jq_18_zhang_fei", "cg_18_zhang_fei", "wxq_18_zhang_fei",
            "19_cao_cao", "jq_19_cao_cao", "cg_19_cao_cao", "wxq_19_cao_cao",
            "20_sun_shangxiang", "jq_20_sun_shangxiang", "cg_20_sun_shangxiang", "wxq_20_sun_shangxiang",
            "21_song_jiang", "jq_21_song_jiang", "cg_21_song_jiang", "wxq_21_song_jiang",
            "22_wu_yong", "jq_22_wu_yong", "cg_22_wu_yong", "wxq_22_wu_yong",
            "23_lu_junyi", "jq_23_lu_junyi", "cg_23_lu_junyi", "wxq_23_lu_junyi",
            "24_yan_qing", "jq_24_yan_qing", "cg_24_yan_qing", "wxq_24_yan_qing",
        };

        [MenuItem("Tools/Qdao/2D Rig/Showcase/6. Wave 3 三国水浒主角 四风格同屏对照 (8角×4风格=32套 · 含跑步)")]
        public static void OpenWave3HeroesShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Heroes.unity",
                Wave3FourStyleCompareIds,
                8,
                "Wave 3 三国水浒主角四风格对照（32 套 · 含 30fps 跑步与战斗 5 动作）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/7. Wave 3 三国水浒灵宠 战斗验收 (8宠 · 纯战斗4动作)")]
        public static void OpenWave3PetsShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Pets.unity",
                Qdao2DSkeletalRigCatalog.Wave3BattlePetRigIds,
                4,
                "Wave 3 三国水浒灵宠战斗验收（8 只 · idle/attack/cast/hit 4 动作）",
                PetPrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/8. Wave 3 三国水浒怪物Boss 战斗验收 (8怪 · 纯战斗4动作)")]
        public static void OpenWave3MonstersShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave3_Monsters.unity",
                Qdao2DSkeletalRigCatalog.RegisteredMonsterRigIds,
                4,
                "Wave 3 三国水浒怪物与 Boss 战斗验收（8 只 · idle/attack/cast/hit 4 动作）",
                MonsterPrefabOutputFolder);
        }

        private static void OpenShowcaseSceneForIds(
            string showcaseScenePath,
            IReadOnlyList<string> preferredOrder,
            int colsPerRow,
            string title,
            string prefabFolder = PrefabOutputFolder)
        {
            EnsureFolder("Assets/Scenes/World");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var actors = new List<Qdao2DSkeletalActorController>();
            var loadedPrefabs = new List<(string id, GameObject prefab)>();
            foreach (var id in preferredOrder)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{prefabFolder}/{id}_2DRig.prefab");
                if (prefab != null) loadedPrefabs.Add((id, prefab));
            }

            int total = loadedPrefabs.Count;
            int cols = Mathf.Max(1, colsPerRow);
            int rows = Mathf.Max(1, Mathf.CeilToInt(total / (float)cols));
            const float rowStep = 9.2f;
            float topGroundY = (rows - 1) * 0.5f * rowStep - 1.4f;
            var rowGroundYs = new float[rows];
            for (int r = 0; r < rows; r++) rowGroundYs[r] = topGroundY - r * rowStep;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = rows >= 4 ? 19.2f : (rows == 3 ? 13.8f : 9.4f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.918f, 0.890f, 0.839f, 1f);
            camGo.transform.position = new Vector3(0f, rows >= 4 ? 2.8f : 3.2f, -10f);

            // 地面基准红棕细线（核验全员靴底 Root 贴地零悬空）
            var defaultSpriteMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            var baselineColor = new Color(0.68f, 0.28f, 0.20f, 0.55f);
            float spacing = cols <= 4 ? 7.8f : (cols <= 6 ? 7.0f : 6.2f);
            float lineHalfSpan = Mathf.Max(16.5f, (cols * 0.5f) * spacing + 2.5f);
            for (int r = 0; r < rows; r++)
            {
                var lineGo = new GameObject($"GroundBaseline_Row{r + 1}");
                var lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.05f;
                lr.endWidth = 0.05f;
                lr.startColor = baselineColor;
                lr.endColor = baselineColor;
                lr.SetPosition(0, new Vector3(-lineHalfSpan, rowGroundYs[r], 0.2f));
                lr.SetPosition(1, new Vector3(lineHalfSpan, rowGroundYs[r], 0.2f));
                if (defaultSpriteMat != null) lr.sharedMaterial = defaultSpriteMat;
            }

            // 动态摆放全部目标 2D 骨骼角色（整齐网格同屏对照）
            for (int i = 0; i < total; i++)
            {
                int row = Mathf.Min(rows - 1, i / cols);
                int rowStart = row * cols;
                int rowCount = Mathf.Min(cols, total - rowStart);
                int col = i - rowStart;
                float x = (col - (rowCount - 1) * 0.5f) * spacing;
                float y = rowGroundYs[row];

                var (id, prefab) = loadedPrefabs[i];
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.name = $"{id}_Showcase";
                inst.transform.position = new Vector3(x, y, 0f);
                var ctrl = inst.GetComponent<Qdao2DSkeletalActorController>();
                if (ctrl != null)
                {
                    ctrl.SetFacingEast(true);
                    actors.Add(ctrl);
                }
            }

            var driverGo = new GameObject("Qdao2DRigShowcaseDriver");
            var driver = driverGo.AddComponent<Qdao2DRigShowcaseDriver>();
            driver.SetActors(actors);
            Selection.activeGameObject = driverGo;

            EditorSceneManager.SaveScene(scene, showcaseScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[Qdao2DRig] 验收场景 [{title}] 已生成并打开 -> {showcaseScenePath}（共摆放 {actors.Count} 个角色）。请直接点击 Unity 顶部 ▶ Play 按钮，在 Game 视图测试 5 套 30fps 动作！");
        }

        [MenuItem("Tools/Qdao/2D Rig/Play Sun Wukong in Tianyong City (天墉城实机预览)")]
        public static void PreviewSunWukongInTianyongMenu()
        {
            const string sandboxScenePath = "Assets/Scenes/World/TianyongSandbox.unity";
            if (!File.Exists(sandboxScenePath))
            {
                Debug.LogError("[Qdao2DRig] Missing TianyongSandbox scene: " + sandboxScenePath);
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.OpenScene(sandboxScenePath, OpenSceneMode.Single);
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<MmorpgClient.World.Tianyong.TianyongSandboxBootstrap>();
            if (bootstrap != null)
            {
                var so = new SerializedObject(bootstrap);
                var prop = so.FindProperty("characterId");
                if (prop != null)
                {
                    prop.stringValue = "01_sun_wukong";
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                Selection.activeGameObject = bootstrap.gameObject;
            }
            Debug.Log($"[Qdao2DRig] 已打开天墉城实机场景 {scene.path} 并预设 01_sun_wukong（孙悟空 30fps 2D 骨骼）。请直接点 Unity 顶部 ▶ Play，用 WASD/鼠标跑图，按 J/K/L 测试攻击/施法/受击，按 F6 随时切换孙悟空/冰剑少女！");
        }

        public static void BuildAllFromCommandLine()
        {
            BuildAllCharacterRigs();
            BuildAllPetRigs();
            BuildAllMonsterRigs();
        }

        public static void BuildWave3FromCommandLine()
        {
            int built = 0;
            foreach (var group in new[]
            {
                Qdao2DSkeletalRigCatalog.Wave3D3CharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3JadeQCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3ClassicGuofengCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave3WuxiaJadeCharacterIds,
            })
            {
                foreach (var id in group)
                {
                    if (BuildCharacterRig(id) != null) built++;
                }
            }
            foreach (var petId in Qdao2DSkeletalRigCatalog.Wave3BattlePetRigIds)
            {
                if (BuildPetRig(petId) != null) built++;
            }
            foreach (var monId in Qdao2DSkeletalRigCatalog.RegisteredMonsterRigIds)
            {
                if (BuildMonsterRig(monId) != null) built++;
            }
            OpenWave3HeroesShowcaseMenu();
            OpenWave3PetsShowcaseMenu();
            OpenWave3MonstersShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Wave 3 batch build complete: {built}/48 prefabs + 3 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Build All Pet 2D Skeletal Rigs (30fps)")]
        public static void BuildAllPetsMenu()
        {
            BuildAllPetRigs();
        }

        [MenuItem("Tools/Qdao/2D Rig/Build All Monster 2D Skeletal Rigs (30fps)")]
        public static void BuildAllMonstersMenu()
        {
            BuildAllMonsterRigs();
        }

        public static List<GameObject> BuildAllCharacterRigs()
            => BuildAllRigsUnder(RigArtBaseRoot, PrefabOutputFolder, ResourcesPrefabOutputFolder, "character");

        public static List<GameObject> BuildAllPetRigs()
            => BuildAllRigsUnder(PetRigArtBaseRoot, PetPrefabOutputFolder, ResourcesPetPrefabOutputFolder, "pet");

        public static List<GameObject> BuildAllMonsterRigs()
            => BuildAllRigsUnder(MonsterRigArtBaseRoot, MonsterPrefabOutputFolder, ResourcesMonsterPrefabOutputFolder, "monster");

        private static List<GameObject> BuildAllRigsUnder(
            string artBaseRoot,
            string prefabOutputFolder,
            string resourcesPrefabOutputFolder,
            string kindLabel)
        {
            var results = new List<GameObject>();
            if (!Directory.Exists(artBaseRoot))
            {
                Debug.LogWarning($"[Qdao2DRig] No {kindLabel} 2DRig directory found at {artBaseRoot}");
                return results;
            }

            var dirs = Directory.GetDirectories(artBaseRoot);
            Array.Sort(dirs, StringComparer.Ordinal);
            foreach (var dir in dirs)
            {
                var bpPath = Path.Combine(dir, "rig_blueprint.json");
                if (!File.Exists(bpPath)) continue;
                var rigId = Path.GetFileName(dir);
                var prefab = BuildRigFromRoot(rigId, artBaseRoot, prefabOutputFolder, resourcesPrefabOutputFolder);
                if (prefab != null) results.Add(prefab);
            }

            Debug.Log($"[Qdao2DRig] Batch {kindLabel} build complete: {results.Count} 2D skeletal rig prefab(s) @ 30fps.");
            return results;
        }

        public static GameObject BuildCharacterRig(string characterId)
            => BuildRigFromRoot(characterId, RigArtBaseRoot, PrefabOutputFolder, ResourcesPrefabOutputFolder);

        public static GameObject BuildPetRig(string petId)
            => BuildRigFromRoot(petId, PetRigArtBaseRoot, PetPrefabOutputFolder, ResourcesPetPrefabOutputFolder);

        public static GameObject BuildMonsterRig(string monsterId)
            => BuildRigFromRoot(monsterId, MonsterRigArtBaseRoot, MonsterPrefabOutputFolder, ResourcesMonsterPrefabOutputFolder);

        private static GameObject BuildRigFromRoot(
            string characterId,
            string artBaseRoot,
            string prefabOutputFolder,
            string resourcesPrefabOutputFolder)
        {
            if (string.IsNullOrWhiteSpace(characterId))
                throw new ArgumentException("characterId must not be empty.", nameof(characterId));

            var rigArtRoot = $"{artBaseRoot}/{characterId}";
            var blueprintAssetPath = $"{rigArtRoot}/rig_blueprint.json";
            var partsFolder = $"{rigArtRoot}/Parts";
            var animFolder = $"{rigArtRoot}/Animations30fps";
            var spriteLibraryPath = $"{rigArtRoot}/{characterId}_SpriteLibrary.asset";
            var controllerPath = $"{animFolder}/{characterId}_2DRig.controller";
            var prefabOutputPath = $"{prefabOutputFolder}/{characterId}_2DRig.prefab";
            var resourcesPrefabOutputPath = $"{resourcesPrefabOutputFolder}/{characterId}_2DRig.prefab";

            if (!File.Exists(blueprintAssetPath))
                throw new FileNotFoundException("Missing rig blueprint: " + blueprintAssetPath);

            var bp = JsonConvert.DeserializeObject<Blueprint>(File.ReadAllText(blueprintAssetPath));
            if (bp == null || bp.layout == null || bp.layout.bones == null || bp.layout.parts == null)
                throw new InvalidOperationException("Invalid rig_blueprint.json payload for " + characterId);

            var effectiveId = string.IsNullOrWhiteSpace(bp.characterId) ? characterId : bp.characterId;
            EnsureFolder(animFolder);
            EnsureFolder(prefabOutputFolder);
            EnsureFolder(resourcesPrefabOutputFolder);

            // 1. 校准每个部件的 Sprite 导入设置（关节 Pivot + PPU + Tight Mesh）
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            if (bp.partAssets != null)
            {
                foreach (var rec in bp.partAssets)
                {
                    var assetPath = $"{partsFolder}/{rec.id}.png";
                    ConfigurePartSpriteImporter(assetPath, rec.pivot, bp.layout.pixelsPerUnit);
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                    if (sprite != null) sprites[rec.id] = sprite;
                }
            }

            // 2. 创建 Unity 2D Animation 原生 SpriteLibraryAsset（依据 expressionSwaps 动态注册）
            var spriteLib = BuildOrUpdateSpriteLibrary(spriteLibraryPath, bp.layout.expressionSwaps, sprites);

            // 3. 在临时根下搭建完整 2D 骨骼层级与排序部件
            var ppu = Mathf.Max(1f, bp.layout.pixelsPerUnit);
            var rootGo = new GameObject($"{effectiveId}_2DRig");
            try
            {
                var sortingGroup = rootGo.AddComponent<SortingGroup>();
                sortingGroup.sortingOrder = 0;

                var flipRoot = new GameObject("RigFlipRoot").transform;
                flipRoot.SetParent(rootGo.transform, false);

                var bonesByName = new Dictionary<string, Transform>(StringComparer.Ordinal);
                var boneSpecByName = new Dictionary<string, BoneSpec>(StringComparer.Ordinal);
                var bonePaths = new Dictionary<string, string>(StringComparer.Ordinal);
                var restLocalPos = new Dictionary<string, Vector3>(StringComparer.Ordinal);

                foreach (var b in bp.layout.bones) boneSpecByName[b.name] = b;

                foreach (var b in bp.layout.bones)
                {
                    var bGo = new GameObject(b.name);
                    var parentTf = string.IsNullOrEmpty(b.parent) ? flipRoot : bonesByName[b.parent];
                    bGo.transform.SetParent(parentTf, false);

                    Vector3 localPos;
                    if (string.IsNullOrEmpty(b.parent))
                    {
                        // Root 锚定在脚底世界原点 (0, 0, 0)
                        localPos = Vector3.zero;
                    }
                    else
                    {
                        var pSpec = boneSpecByName[b.parent];
                        float dx = (b.pos[0] - pSpec.pos[0]) / ppu;
                        float dy = (pSpec.pos[1] - b.pos[1]) / ppu; // 像素 Y 向下 → Unity Y 向上
                        localPos = new Vector3(dx, dy, 0f);
                    }
                    bGo.transform.localPosition = localPos;
                    bGo.transform.localRotation = Quaternion.identity;
                    bonesByName[b.name] = bGo.transform;
                    restLocalPos[b.name] = localPos;
                    bonePaths[b.name] = AnimationUtility.CalculateTransformPath(bGo.transform, rootGo.transform);
                }

                SpriteRenderer headRenderer = null;
                Sprite normalHeadSprite = null;
                Sprite hitHeadSprite = null;

                foreach (var p in bp.layout.parts)
                {
                    if (!sprites.TryGetValue(p.id, out var sprite)) continue;
                    var partGo = new GameObject($"Part_{p.id}");
                    partGo.transform.SetParent(bonesByName[p.bone], false);
                    float ox = (p.offset != null && p.offset.Length > 0 ? p.offset[0] : 0f) / ppu;
                    float oy = -(p.offset != null && p.offset.Length > 1 ? p.offset[1] : 0f) / ppu;
                    partGo.transform.localPosition = new Vector3(ox, oy, 0f);
                    partGo.transform.localRotation = Quaternion.Euler(0f, 0f, p.restAngle);

                    var sr = partGo.AddComponent<SpriteRenderer>();
                    sr.sprite = sprite;
                    sr.sortingOrder = p.order;

                    if (bp.layout.expressionSwaps != null && bp.layout.expressionSwaps.TryGetValue(p.id, out var swapSpec))
                    {
                        var category = string.IsNullOrEmpty(swapSpec.category) ? "Face" : swapSpec.category;
                        var resolver = partGo.AddComponent<SpriteResolver>();
                        resolver.SetCategoryAndLabel(category, "Normal");
                        if (headRenderer == null)
                        {
                            headRenderer = sr;
                            if (swapSpec.entries != null)
                            {
                                if (swapSpec.entries.TryGetValue("Normal", out var normId))
                                    sprites.TryGetValue(normId, out normalHeadSprite);
                                if (swapSpec.entries.TryGetValue("Hit", out var hitId))
                                    sprites.TryGetValue(hitId, out hitHeadSprite);
                            }
                        }
                    }
                    else if (headRenderer == null && p.id == "head_normal")
                    {
                        headRenderer = sr;
                        normalHeadSprite = sprite;
                        sprites.TryGetValue("head_hit", out hitHeadSprite);
                    }
                }

                var libComp = rootGo.AddComponent<SpriteLibrary>();
                libComp.spriteLibraryAsset = spriteLib;

                // 4. 生成全部 30fps 平滑 Hermite 关键帧 AnimationClip 与 AnimatorController
                var builtClips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
                if (bp.clips != null)
                {
                    foreach (var kv in bp.clips)
                    {
                        var clip = BuildSmooth30FpsClip(effectiveId, animFolder, kv.Key, kv.Value, bonePaths, restLocalPos, ppu);
                        builtClips[kv.Key] = clip;
                    }
                }
                var controller = BuildAnimatorController(controllerPath, builtClips);

                var animator = rootGo.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.updateMode = AnimatorUpdateMode.Normal;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                var actorCtrl = rootGo.AddComponent<Qdao2DSkeletalActorController>();
                if (normalHeadSprite == null) sprites.TryGetValue("head_normal", out normalHeadSprite);
                if (hitHeadSprite == null) sprites.TryGetValue("head_hit", out hitHeadSprite);
                actorCtrl.ConfigureBindings(animator, flipRoot, headRenderer, normalHeadSprite, hitHeadSprite);

                var prefab = PrefabUtility.SaveAsPrefabAsset(rootGo, prefabOutputPath);
                PrefabUtility.SaveAsPrefabAsset(rootGo, resourcesPrefabOutputPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"[Qdao2DRig] Built 30fps Unity 2D Skeletal Rig Prefab -> {prefabOutputPath} & {resourcesPrefabOutputPath} ({builtClips.Count} clips @ 30fps)");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        private static void ConfigurePartSpriteImporter(string assetPath, float[] pivot, float ppu)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            float px = pivot != null && pivot.Length > 0 ? pivot[0] : 0.5f;
            float py = pivot != null && pivot.Length > 1 ? pivot[1] : 0.5f;
            settings.spritePivot = new Vector2(px, py);
            settings.spriteMeshType = SpriteMeshType.Tight;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static SpriteLibraryAsset BuildOrUpdateSpriteLibrary(
            string spriteLibraryPath,
            Dictionary<string, ExpressionSwapSpec> expressionSwaps,
            Dictionary<string, Sprite> sprites)
        {
            var lib = AssetDatabase.LoadAssetAtPath<SpriteLibraryAsset>(spriteLibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SpriteLibraryAsset>();
                AssetDatabase.CreateAsset(lib, spriteLibraryPath);
            }

            if (expressionSwaps != null && expressionSwaps.Count > 0)
            {
                foreach (var swap in expressionSwaps.Values)
                {
                    if (swap == null || swap.entries == null) continue;
                    var category = string.IsNullOrEmpty(swap.category) ? "Face" : swap.category;
                    foreach (var entry in swap.entries)
                    {
                        if (sprites.TryGetValue(entry.Value, out var sp))
                            lib.AddCategoryLabel(sp, category, entry.Key);
                    }
                }
            }
            else
            {
                if (sprites.TryGetValue("head_normal", out var normal))
                    lib.AddCategoryLabel(normal, "Face", "Normal");
                if (sprites.TryGetValue("head_hit", out var hit))
                    lib.AddCategoryLabel(hit, "Face", "Hit");
            }

            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static AnimationClip BuildSmooth30FpsClip(
            string characterId,
            string animFolder,
            string clipName,
            ClipSpec spec,
            Dictionary<string, string> bonePaths,
            Dictionary<string, Vector3> restLocalPos,
            float ppu)
        {
            var clipPath = $"{animFolder}/{characterId}_{clipName}_30fps.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, clipPath);
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = spec.fps > 0 ? spec.fps : 30f;
            var clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = spec.loop;
            clipSettings.cycleOffset = 0f;
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);

            // Pelvis 平移曲线（像素位移 → Unity 世界单位）
            if (bonePaths.TryGetValue("Bone_Pelvis", out var pelvisPath) && restLocalPos.TryGetValue("Bone_Pelvis", out var pelvisRest))
            {
                var curveX = new AnimationCurve();
                var curveY = new AnimationCurve();
                foreach (var kf in spec.keyframes)
                {
                    float dx = (kf.pelvisPos != null && kf.pelvisPos.Length > 0 ? kf.pelvisPos[0] : 0f) / ppu;
                    float dy = (kf.pelvisPos != null && kf.pelvisPos.Length > 1 ? kf.pelvisPos[1] : 0f) / ppu;
                    curveX.AddKey(kf.t, pelvisRest.x + dx);
                    curveY.AddKey(kf.t, pelvisRest.y + dy);
                }
                ApplySmoothTangents(curveX);
                ApplySmoothTangents(curveY);
                clip.SetCurve(pelvisPath, typeof(Transform), "localPosition.x", curveX);
                clip.SetCurve(pelvisPath, typeof(Transform), "localPosition.y", curveY);
            }

            // 全部驱动骨骼的 Z 轴平滑旋转曲线（ClampedAuto Hermite，30fps 下平滑无顿挫）
            if (spec.keyframes != null && spec.keyframes.Count > 0 && spec.keyframes[0].rot != null)
            {
                foreach (var boneName in spec.keyframes[0].rot.Keys)
                {
                    if (!bonePaths.TryGetValue(boneName, out var path)) continue;
                    var curveZ = new AnimationCurve();
                    foreach (var kf in spec.keyframes)
                    {
                        float deg = kf.rot != null && kf.rot.TryGetValue(boneName, out var v) ? v : 0f;
                        curveZ.AddKey(kf.t, deg);
                    }
                    ApplySmoothTangents(curveZ);
                    clip.SetCurve(path, typeof(Transform), "localEulerAnglesRaw.z", curveZ);
                }
            }

            // 注入命中/释放与受击切脸 AnimationEvent
            var events = new List<AnimationEvent>();
            if (!string.IsNullOrEmpty(spec.eventName) && spec.eventTimeSec >= 0f)
                events.Add(new AnimationEvent { time = spec.eventTimeSec, functionName = spec.eventName });
            if (string.Equals(spec.expression, "Hit", StringComparison.OrdinalIgnoreCase))
            {
                events.Add(new AnimationEvent { time = 0.01f, functionName = "SetExpressionHit" });
                events.Add(new AnimationEvent { time = Mathf.Max(0.02f, spec.durationSec - 0.02f), functionName = "SetExpressionNormal" });
            }
            AnimationUtility.SetAnimationEvents(clip, events.ToArray());
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static void ApplySmoothTangents(AnimationCurve curve)
        {
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }
        }

        private static AnimatorController BuildAnimatorController(string controllerPath, Dictionary<string, AnimationClip> clips)
        {
            if (File.Exists(controllerPath)) AssetDatabase.DeleteAsset(controllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("TriggerAttack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerCast", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerHit", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;
            var idle = sm.AddState("Idle", new Vector3(240f, 120f, 0f));
            bool hasRun = clips.TryGetValue("run", out var runClip) && runClip != null;
            var run = hasRun ? sm.AddState("Run", new Vector3(520f, 120f, 0f)) : null;
            var attack = sm.AddState("Attack", new Vector3(240f, -20f, 0f));
            var cast = sm.AddState("Cast", new Vector3(480f, -20f, 0f));
            var hit = sm.AddState("Hit", new Vector3(360f, 240f, 0f));

            if (clips.TryGetValue("idle", out var idleClip)) idle.motion = idleClip;
            if (hasRun) run.motion = runClip;
            if (clips.TryGetValue("attack", out var atkClip)) attack.motion = atkClip;
            if (clips.TryGetValue("cast", out var castClip)) cast.motion = castClip;
            if (clips.TryGetValue("hit", out var hitClip)) hit.motion = hitClip;
            sm.defaultState = idle;

            // 仅含跑步曲线的角色/灵宠才建立 Idle <-> Run 0.10s 平滑融合；纯战斗宠/怪保持 4 态零空状态
            if (hasRun)
            {
                var toRun = idle.AddTransition(run);
                toRun.hasExitTime = false;
                toRun.duration = 0.10f;
                toRun.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");

                var toIdle = run.AddTransition(idle);
                toIdle.hasExitTime = false;
                toIdle.duration = 0.10f;
                toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
            }

            // AnyState -> Attack / Cast / Hit，播完平滑过渡回 Idle
            BindOneShotTrigger(sm, attack, idle, "TriggerAttack", 0.06f);
            BindOneShotTrigger(sm, cast, idle, "TriggerCast", 0.08f);
            BindOneShotTrigger(sm, hit, idle, "TriggerHit", 0.04f);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void BindOneShotTrigger(
            AnimatorStateMachine sm,
            AnimatorState state,
            AnimatorState returnTo,
            string triggerParam,
            float enterBlendSec)
        {
            var enter = sm.AddAnyStateTransition(state);
            enter.hasExitTime = false;
            enter.duration = enterBlendSec;
            enter.canTransitionToSelf = true;
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerParam);

            var exit = state.AddTransition(returnTo);
            exit.hasExitTime = true;
            exit.exitTime = 0.92f;
            exit.duration = 0.08f;
        }

        private static void EnsureFolder(string assetPath)
        {
            var parts = assetPath.Split('/');
            var current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
