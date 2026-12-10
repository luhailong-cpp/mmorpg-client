using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MmorpgClient.World;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;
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
        public const string MountRigArtBaseRoot = "Assets/Art/Mounts/2DRig";
        public const string MountPrefabOutputFolder = "Assets/Prefabs/World/Mounts";
        public const string ResourcesMountPrefabOutputFolder = "Assets/Resources/World/Mounts/2DRig";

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
            public MountSeatSpec mountSeat;
        }

        [Serializable]
        private sealed class MountSeatSpec
        {
            public string bone = "Bone_Seat";
            public float riderScale = 0.84f;
            public int riderSortingOrder = 70;
            public float[] riderOffset;
            public float riderLegFrontAngle = 34f;
            public float riderLegBackAngle = 26f;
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
            public Dictionary<string, float[]> bonePos;
            public Dictionary<string, float> rot;
        }
#pragma warning restore 0649

        private const float BipedKneeNormY = 0.48f;
        private const float BipedKneeBlendHalf = 0.12f;
        private const int LegSkinGridCols = 5;
        private const int LegSkinGridRows = 11;

        [MenuItem("Tools/Qdao/2D Rig/Build All 2D Skeletal Rigs (30fps)")]
        public static void BuildAllMenu()
        {
            BuildAllCharacterRigs();
        }

        [MenuItem("Tools/Qdao/2D Rig/Rebuild All Character Rigs (Plan A+B 屈膝跑步全量重建)")]
        public static void RebuildAllCharacterRigsPlanABMenu()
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

        private static readonly string[] Wave4FourStyleCompareIds =
        {
            "25_zhou_yu", "jq_25_zhou_yu", "cg_25_zhou_yu", "wxq_25_zhou_yu",
            "26_ma_chao", "jq_26_ma_chao", "cg_26_ma_chao", "wxq_26_ma_chao",
            "27_huang_zhong", "jq_27_huang_zhong", "cg_27_huang_zhong", "wxq_27_huang_zhong",
            "28_sima_yi", "jq_28_sima_yi", "cg_28_sima_yi", "wxq_28_sima_yi",
            "29_hua_rong", "jq_29_hua_rong", "cg_29_hua_rong", "wxq_29_hua_rong",
            "30_shi_jin", "jq_30_shi_jin", "cg_30_shi_jin", "wxq_30_shi_jin",
            "31_qin_ming", "jq_31_qin_ming", "cg_31_qin_ming", "wxq_31_qin_ming",
            "32_ruan_xiaoqi", "jq_32_ruan_xiaoqi", "cg_32_ruan_xiaoqi", "wxq_32_ruan_xiaoqi",
        };

        [MenuItem("Tools/Qdao/2D Rig/Showcase/9. Wave 4 三国水浒主角 四风格同屏对照 (8角×4风格=32套 · 含跑步)")]
        public static void OpenWave4HeroesShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Heroes.unity",
                Wave4FourStyleCompareIds,
                8,
                "Wave 4 三国水浒主角四风格对照（32 套 · 含 30fps 跑步与战斗 5 动作）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/10. Wave 4 三国水浒灵宠 战斗验收 (8宠 · 纯战斗4动作)")]
        public static void OpenWave4PetsShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Pets.unity",
                Qdao2DSkeletalRigCatalog.Wave4BattlePetRigIds,
                4,
                "Wave 4 三国水浒灵宠战斗验收（8 只 · idle/attack/cast/hit 4 动作）",
                PetPrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/11. Wave 4 三国水浒怪物Boss 战斗验收 (8怪 · 纯战斗4动作)")]
        public static void OpenWave4MonstersShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Wave4_Monsters.unity",
                Qdao2DSkeletalRigCatalog.Wave4MonsterRigIds,
                4,
                "Wave 4 三国水浒怪物与 Boss 战斗验收（8 只 · idle/attack/cast/hit 4 动作）",
                MonsterPrefabOutputFolder);
        }

        private static readonly string[] FiveStyleCompareIds =
        {
            "06_diao_chan", "jq_06_diao_chan", "cg_06_diao_chan", "wxq_06_diao_chan", "sp_06_diao_chan",
            "02_zhao_yun", "jq_02_zhao_yun", "cg_02_zhao_yun", "wxq_02_zhao_yun", "sp_02_zhao_yun",
            "11_zhuge_liang", "jq_11_zhuge_liang", "cg_11_zhuge_liang", "wxq_11_zhuge_liang", "sp_11_zhuge_liang",
            "17_liu_bei", "jq_17_liu_bei", "cg_17_liu_bei", "wxq_17_liu_bei", "sp_17_liu_bei",
            "25_zhou_yu", "jq_25_zhou_yu", "cg_25_zhou_yu", "wxq_25_zhou_yu", "sp_25_zhou_yu",
        };

        [MenuItem("Tools/Qdao/2D Rig/Showcase/12. Style 5 温润古彩手绘 Q 版全员 (32角 · 含跑步)")]
        public static void OpenStyle5SoftPastelShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style5_SoftPastel.unity",
                Qdao2DSkeletalRigCatalog.Style5SoftPastelCharacterIds,
                8,
                "Style 5 · 温润古彩手绘 Q 版全量 32 主角（含 30fps 跑步与战斗 5 动作）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/13. Five-Style Compare (五风格同屏对照 · 貂蝉/赵云/诸葛亮/刘备/周瑜)")]
        public static void OpenFiveStyleCompareShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_FiveStyleCompare.unity",
                FiveStyleCompareIds,
                5,
                "五风格同屏对照（每行同角色 5 风格：D3-CRISP / Jade-Q / Classic Guofeng / Wuxia Jade / Style 5 温润古彩）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/14. Style 5 古彩坐骑骑乘验收 (6坐骑 × 6名著主角同屏跑图)")]
        public static void OpenStyle5MountsShowcaseMenu()
        {
            OpenMountsShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style5_Mounts.unity",
                Qdao2DSkeletalRigCatalog.Style5MountRigIds,
                "Style 5 古彩坐骑");
        }

        private static void OpenMountsShowcaseSceneForIds(string showcaseScenePath, string[] ids, string label)
        {
            EnsureFolder("Assets/Scenes/World");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var mounts = new List<Qdao2DMountController>();
            const int cols = 3;
            const int rows = 2;
            const float spacingX = 11.2f;
            const float rowStepY = 10.6f;
            float[] rowGroundYs = { 2.8f, 2.8f - rowStepY };

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 11.8f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.918f, 0.890f, 0.839f, 1f);
            camGo.transform.position = new Vector3(0f, 1.0f, -10f);

            var defaultSpriteMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
            var baselineColor = new Color(0.68f, 0.28f, 0.20f, 0.55f);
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
                lr.SetPosition(0, new Vector3(-18.5f, rowGroundYs[r], 0.2f));
                lr.SetPosition(1, new Vector3(18.5f, rowGroundYs[r], 0.2f));
                if (defaultSpriteMat != null) lr.sharedMaterial = defaultSpriteMat;
            }

            for (int i = 0; i < ids.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{MountPrefabOutputFolder}/{ids[i]}_2DRig.prefab");
                if (prefab == null) continue;
                int row = i / cols;
                int col = i % cols;
                float x = (col - (cols - 1) * 0.5f) * spacingX;
                float y = rowGroundYs[row];
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.name = $"{ids[i]}_Showcase";
                inst.transform.position = new Vector3(x, y, 0f);
                var mc = inst.GetComponent<Qdao2DMountController>();
                if (mc != null)
                {
                    mc.MountRig?.SetFacingEast(true);
                    mounts.Add(mc);
                }
            }

            var driverGo = new GameObject("Qdao2DMountShowcaseDriver");
            var driver = driverGo.AddComponent<Qdao2DMountShowcaseDriver>();
            driver.SetMounts(mounts);
            Selection.activeGameObject = driverGo;

            EditorSceneManager.SaveScene(scene, showcaseScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[Qdao2DRig] 坐骑骑乘验收场景 [{label}] 已生成 -> {showcaseScenePath}（共摆放 {mounts.Count} 只坐骑，点 Play 自动上马演示 30fps 待机/奔跑/上下马/换骑手）。");
        }

        private static readonly string[] SixStyleCompareIds =
        {
            "06_diao_chan", "jq_06_diao_chan", "cg_06_diao_chan", "wxq_06_diao_chan", "sp_06_diao_chan", "pb_06_diao_chan",
            "02_zhao_yun", "jq_02_zhao_yun", "cg_02_zhao_yun", "wxq_02_zhao_yun", "sp_02_zhao_yun", "pb_02_zhao_yun",
            "11_zhuge_liang", "jq_11_zhuge_liang", "cg_11_zhuge_liang", "wxq_11_zhuge_liang", "sp_11_zhuge_liang", "pb_11_zhuge_liang",
            "17_liu_bei", "jq_17_liu_bei", "cg_17_liu_bei", "wxq_17_liu_bei", "sp_17_liu_bei", "pb_17_liu_bei",
            "25_zhou_yu", "jq_25_zhou_yu", "cg_25_zhou_yu", "wxq_25_zhou_yu", "sp_25_zhou_yu", "pb_25_zhou_yu",
        };

        [MenuItem("Tools/Qdao/2D Rig/Showcase/15. Style 6 精致厚涂绘本 Q 版全员 (33角 · 含青衣画师与跑步)")]
        public static void OpenStyle6PainterlyStorybookShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style6_PainterlyStorybook.unity",
                Qdao2DSkeletalRigCatalog.Style6PainterlyStorybookCharacterIds,
                8,
                "Style 6 · 精致厚涂绘本国风 Q 版全量 33 主角（32 名著主角 + 青衣画师 · 30fps 跑步与战斗 5 动作）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/16. Six-Style Compare (六风格同屏对照 · 貂蝉/赵云/诸葛亮/刘备/周瑜)")]
        public static void OpenSixStyleCompareShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_SixStyleCompare.unity",
                SixStyleCompareIds,
                6,
                "六风格同屏对照（每行同角色 6 风格：D3-CRISP / Jade-Q / Classic Guofeng / Wuxia Jade / Style 5 古彩 / Style 6 厚涂绘本）",
                PrefabOutputFolder);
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
            cam.orthographicSize = rows >= 5 ? 24.0f : (rows == 4 ? 19.2f : (rows == 3 ? 13.8f : 9.4f));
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

        public static void BuildWave4FromCommandLine()
        {
            int built = 0;
            foreach (var group in new[]
            {
                Qdao2DSkeletalRigCatalog.Wave4D3CharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4JadeQCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4ClassicGuofengCharacterIds,
                Qdao2DSkeletalRigCatalog.Wave4WuxiaJadeCharacterIds,
            })
            {
                foreach (var id in group)
                {
                    if (BuildCharacterRig(id) != null) built++;
                }
            }
            foreach (var petId in Qdao2DSkeletalRigCatalog.Wave4BattlePetRigIds)
            {
                if (BuildPetRig(petId) != null) built++;
            }
            foreach (var monId in Qdao2DSkeletalRigCatalog.Wave4MonsterRigIds)
            {
                if (BuildMonsterRig(monId) != null) built++;
            }
            OpenWave4HeroesShowcaseMenu();
            OpenWave4PetsShowcaseMenu();
            OpenWave4MonstersShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Wave 4 batch build complete: {built}/48 prefabs + 3 showcase scenes saved.");
        }

        public static void BuildStyle5FromCommandLine()
        {
            int built = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style5SoftPastelCharacterIds)
            {
                if (BuildCharacterRig(id) != null) built++;
            }
            OpenStyle5SoftPastelShowcaseMenu();
            OpenFiveStyleCompareShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Style 5 Soft Pastel batch build complete: {built}/32 prefabs + 2 showcase scenes saved.");
        }

        public static void BuildStyle5MountsFromCommandLine()
        {
            int built = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style5MountRigIds)
            {
                if (BuildMountRig(id) != null) built++;
            }
            OpenStyle5MountsShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Style 5 Mounts batch build complete: {built}/6 prefabs + mount showcase scene saved.");
        }

        public static void BuildStyle6FromCommandLine()
        {
            int built = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style6PainterlyStorybookCharacterIds)
            {
                if (BuildCharacterRig(id) != null) built++;
            }
            OpenStyle6PainterlyStorybookShowcaseMenu();
            OpenSixStyleCompareShowcaseMenu();
            OpenStyle5MountsShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Style 6 Painterly Storybook batch build complete: {built}/{Qdao2DSkeletalRigCatalog.Style6PainterlyStorybookCharacterIds.Length} prefabs + 3 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Build pb_33_qingyi_huashi (青衣画师 · 30fps + 刷新场景)")]
        public static void BuildPb33HeroFromCommandLine()
        {
            var prefab = BuildCharacterRig("pb_33_qingyi_huashi");
            if (prefab == null) throw new InvalidOperationException("Failed to build pb_33_qingyi_huashi_2DRig.prefab");
            OpenStyle6PainterlyStorybookShowcaseMenu();
            OpenStyle5MountsShowcaseMenu();
            Debug.Log("[Qdao2DRig] pb_33_qingyi_huashi built + Style 6 & Mounts showcase scenes updated.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/17. 原版经典 11 主角 + 7 人形灵宠 2D 骨骼全员验收")]
        public static void OpenLegacyOriginalShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_LegacyOriginal_Heroes.unity",
                Qdao2DSkeletalRigCatalog.LegacyOriginalCharacterIds,
                6,
                "原版经典 11 主角 2D 骨骼（原画风还原 · 30fps 跑步与战斗 5 动作）",
                PrefabOutputFolder);
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_LegacyOriginal_HumanoidPets.unity",
                Qdao2DSkeletalRigCatalog.LegacyHumanoidPetRigIds,
                4,
                "原版 7 只人形灵宠 2D 骨骼（原绘本画风还原 · 30fps 待机/跑/战 5 动作）",
                PetPrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Build Legacy Original 11 Heroes + 7 Humanoid Pets (30fps)")]
        public static void BuildLegacyOriginalFromCommandLine()
        {
            int builtChars = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.LegacyOriginalCharacterIds)
            {
                if (BuildCharacterRig(id) != null) builtChars++;
            }
            int builtPets = 0;
            foreach (var petId in Qdao2DSkeletalRigCatalog.LegacyHumanoidPetRigIds)
            {
                if (BuildPetRig(petId) != null) builtPets++;
            }
            OpenLegacyOriginalShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Legacy Original batch build complete: {builtChars}/{Qdao2DSkeletalRigCatalog.LegacyOriginalCharacterIds.Length} heroes + {builtPets}/{Qdao2DSkeletalRigCatalog.LegacyHumanoidPetRigIds.Length} humanoid pets + 2 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/18. P0 苍嶂麟 + P1 旧战斗 8 怪物 2D 骨骼全员验收")]
        public static void OpenBattleLegacyMonstersShowcaseMenu()
        {
            var legacyAllPets = new List<string>(Qdao2DSkeletalRigCatalog.LegacyHumanoidPetRigIds);
            legacyAllPets.AddRange(Qdao2DSkeletalRigCatalog.LegacyQuadrupedPetRigIds);
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_LegacyOriginal_HumanoidPets.unity",
                legacyAllPets,
                4,
                "原版 8 只经典灵宠 2D 骨骼（7 人形 + 07-cangzhanglin 苍嶂麟四足 · 30fps 5 动作）",
                PetPrefabOutputFolder);
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_P1_BattleLegacyMonsters.unity",
                Qdao2DSkeletalRigCatalog.BattleLegacyMonsterRigIds,
                4,
                "P1 旧战斗 8 只怪物 2D 骨骼全员（野狼/山鬼/狐妖/石灵/蛇妖/山贼/破军/鼓噪 · 30fps 5 动作）",
                MonsterPrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Build P0 Cangzhanglin + P1 8 Battle Legacy Monsters (30fps)")]
        public static void BuildP0P1FromCommandLine()
        {
            int builtPets = 0;
            foreach (var petId in Qdao2DSkeletalRigCatalog.LegacyQuadrupedPetRigIds)
            {
                if (BuildPetRig(petId) != null) builtPets++;
            }
            int builtMonsters = 0;
            foreach (var monId in Qdao2DSkeletalRigCatalog.BattleLegacyMonsterRigIds)
            {
                if (BuildMonsterRig(monId) != null) builtMonsters++;
            }
            OpenBattleLegacyMonstersShowcaseMenu();
            Debug.Log($"[Qdao2DRig] P0+P1 batch build complete: {builtPets}/{Qdao2DSkeletalRigCatalog.LegacyQuadrupedPetRigIds.Length} quadruped pets + {builtMonsters}/{Qdao2DSkeletalRigCatalog.BattleLegacyMonsterRigIds.Length} battle legacy monsters + 2 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/19. P2 剩余 13 位历史角色 2D 骨骼全员验收")]
        public static void OpenP2LegacyRemainingShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_P2_LegacyRemaining13.unity",
                Qdao2DSkeletalRigCatalog.LegacyRemainingCharacterIds,
                5,
                "P2 剩余 13 位历史角色 2D 骨骼（8 位 OriginalEntries + 5 位 SocialV1 · 原画风还原 30fps 5 动作）",
                PrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Build P2 Remaining 13 Legacy Characters (30fps)")]
        public static void BuildP2FromCommandLine()
        {
            int builtChars = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.LegacyRemainingCharacterIds)
            {
                if (BuildCharacterRig(id) != null) builtChars++;
            }
            OpenP2LegacyRemainingShowcaseMenu();
            Debug.Log($"[Qdao2DRig] P2 batch build complete: {builtChars}/{Qdao2DSkeletalRigCatalog.LegacyRemainingCharacterIds.Length} legacy characters + 1 showcase scene saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/20. P3 Style 6 厚涂绘本生态全员 (8灵宠 + 8怪物 + 6坐骑)")]
        public static void OpenP3Style6EcosystemShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style6_Pets.unity",
                Qdao2DSkeletalRigCatalog.Style6PainterlyPetRigIds,
                4,
                "Style 6 精致厚涂绘本 · 首批 8 只灵宠 2D 骨骼（30fps 5 动作）",
                PetPrefabOutputFolder);
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style6_Monsters.unity",
                Qdao2DSkeletalRigCatalog.Style6PainterlyMonsterRigIds,
                4,
                "Style 6 精致厚涂绘本 · 首批 8 只怪物/Boss 2D 骨骼（30fps 5 动作）",
                MonsterPrefabOutputFolder);
            OpenMountsShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style6_Mounts.unity",
                Qdao2DSkeletalRigCatalog.Style6MountRigIds,
                "Style 6 精致厚涂绘本坐骑");
        }

        [MenuItem("Tools/Qdao/2D Rig/Build P3 Style 6 Ecosystem (8 Pets + 8 Monsters + 6 Mounts @ 30fps)")]
        public static void BuildP3Style6FromCommandLine()
        {
            int pets = 0, monsters = 0, mounts = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style6PainterlyPetRigIds)
                if (BuildPetRig(id) != null) pets++;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style6PainterlyMonsterRigIds)
                if (BuildMonsterRig(id) != null) monsters++;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style6MountRigIds)
                if (BuildMountRig(id) != null) mounts++;
            OpenP3Style6EcosystemShowcaseMenu();
            Debug.Log($"[Qdao2DRig] P3 Style 6 ecosystem batch build complete: pets={pets}/8, monsters={monsters}/8, mounts={mounts}/6 + 3 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Showcase/21. P3 Style 5 温润古彩生态全员 (8灵宠 + 8怪物)")]
        public static void OpenP3Style5EcosystemShowcaseMenu()
        {
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style5_Pets.unity",
                Qdao2DSkeletalRigCatalog.Style5SoftPastelPetRigIds,
                4,
                "Style 5 温润古彩 · 首批 8 只灵宠 2D 骨骼（30fps 5 动作）",
                PetPrefabOutputFolder);
            OpenShowcaseSceneForIds(
                "Assets/Scenes/World/Qdao2DRigShowcase_Style5_Monsters.unity",
                Qdao2DSkeletalRigCatalog.Style5SoftPastelMonsterRigIds,
                4,
                "Style 5 温润古彩 · 首批 8 只怪物/Boss 2D 骨骼（30fps 5 动作）",
                MonsterPrefabOutputFolder);
        }

        [MenuItem("Tools/Qdao/2D Rig/Build P3 Style 5 Ecosystem (8 Pets + 8 Monsters @ 30fps)")]
        public static void BuildP3Style5FromCommandLine()
        {
            int pets = 0, monsters = 0;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style5SoftPastelPetRigIds)
                if (BuildPetRig(id) != null) pets++;
            foreach (var id in Qdao2DSkeletalRigCatalog.Style5SoftPastelMonsterRigIds)
                if (BuildMonsterRig(id) != null) monsters++;
            OpenP3Style5EcosystemShowcaseMenu();
            Debug.Log($"[Qdao2DRig] P3 Style 5 ecosystem batch build complete: pets={pets}/8, monsters={monsters}/8 + 2 showcase scenes saved.");
        }

        [MenuItem("Tools/Qdao/2D Rig/Build All Mount 2D Skeletal Rigs (30fps)")]
        public static void BuildAllMountsMenu()
        {
            BuildAllMountRigs();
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

        public static List<GameObject> BuildAllMountRigs()
            => BuildAllRigsUnder(MountRigArtBaseRoot, MountPrefabOutputFolder, ResourcesMountPrefabOutputFolder, "mount");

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
            int sinceSave = 0;
            foreach (var dir in dirs)
            {
                var bpPath = Path.Combine(dir, "rig_blueprint.json");
                if (!File.Exists(bpPath)) continue;
                var rigId = Path.GetFileName(dir);
                var prefab = BuildRigFromRoot(rigId, artBaseRoot, prefabOutputFolder, resourcesPrefabOutputFolder, saveAndRefresh: false);
                if (prefab != null) results.Add(prefab);
                if (++sinceSave >= 15)
                {
                    AssetDatabase.SaveAssets();
                    sinceSave = 0;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Qdao2DRig] Batch {kindLabel} build complete: {results.Count} 2D skeletal rig prefab(s) @ 30fps.");
            return results;
        }

        public static void BuildAllCharactersFromCommandLine()
        {
            BuildAllCharacterRigs();
        }

        public static void BuildPetsMonstersAndMissingCharactersFromCommandLine()
        {
            int missingCharBuilt = 0;
            if (Directory.Exists(RigArtBaseRoot))
            {
                var dirs = Directory.GetDirectories(RigArtBaseRoot);
                Array.Sort(dirs, StringComparer.Ordinal);
                foreach (var dir in dirs)
                {
                    if (!File.Exists(Path.Combine(dir, "rig_blueprint.json"))) continue;
                    var rigId = Path.GetFileName(dir);
                    var p1 = $"{PrefabOutputFolder}/{rigId}_2DRig.prefab";
                    var p2 = $"{ResourcesPrefabOutputFolder}/{rigId}_2DRig.prefab";
                    var runAnim = $"{RigArtBaseRoot}/{rigId}/Animations30fps/{rigId}_run_30fps.anim";
                    bool needsBuild = !File.Exists(p1) || !File.Exists(p2) || !File.Exists(runAnim);
                    if (!needsBuild)
                    {
                        var animText = File.ReadAllText(runAnim);
                        if (!animText.Contains("Bone_LegFrontKnee") || !animText.Contains("Bone_ArmFront"))
                            needsBuild = true;
                    }
                    if (needsBuild)
                    {
                        if (BuildRigFromRoot(rigId, RigArtBaseRoot, PrefabOutputFolder, ResourcesPrefabOutputFolder, saveAndRefresh: false) != null)
                            missingCharBuilt++;
                    }
                }
                if (missingCharBuilt > 0)
                {
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }
            }
            var pets = BuildAllPetRigs();
            var monsters = BuildAllMonsterRigs();
            OpenLegacyOriginalShowcaseMenu();
            OpenStyle6PainterlyStorybookShowcaseMenu();
            OpenStyle5MountsShowcaseMenu();
            Debug.Log($"[Qdao2DRig] Batch missing-chars/pets/monsters build complete: missingChars={missingCharBuilt}, pets={pets.Count}, monsters={monsters.Count} + Legacy/Style6/Mounts showcase scenes saved.");
        }

        public static GameObject BuildCharacterRig(string characterId)
            => BuildRigFromRoot(characterId, RigArtBaseRoot, PrefabOutputFolder, ResourcesPrefabOutputFolder);

        public static GameObject BuildPetRig(string petId)
            => BuildRigFromRoot(petId, PetRigArtBaseRoot, PetPrefabOutputFolder, ResourcesPetPrefabOutputFolder);

        public static GameObject BuildMonsterRig(string monsterId)
            => BuildRigFromRoot(monsterId, MonsterRigArtBaseRoot, MonsterPrefabOutputFolder, ResourcesMonsterPrefabOutputFolder);

        public static GameObject BuildMountRig(string mountId)
            => BuildRigFromRoot(mountId, MountRigArtBaseRoot, MountPrefabOutputFolder, ResourcesMountPrefabOutputFolder);

        private static GameObject BuildRigFromRoot(
            string characterId,
            string artBaseRoot,
            string prefabOutputFolder,
            string resourcesPrefabOutputFolder,
            bool saveAndRefresh = true)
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
            bool usesKneeBones = BlueprintUsesKneeBones(bp);
            EnsureFolder(animFolder);
            EnsureFolder(prefabOutputFolder);
            EnsureFolder(resourcesPrefabOutputFolder);

            // 1. 校准每个部件的 Sprite 导入设置（关节 Pivot + PPU + Tight Mesh；双足角色腿部额外写入 2 节屈膝 SpriteSkin 网格权重）
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            if (bp.partAssets != null)
            {
                foreach (var rec in bp.partAssets)
                {
                    var assetPath = $"{partsFolder}/{rec.id}.png";
                    string kneeBoneName = usesKneeBones ? ResolveKneeBoneName(rec.id) : null;
                    ConfigurePartSpriteImporter(assetPath, rec.pivot, bp.layout.pixelsPerUnit, kneeBoneName);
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

                    string kneeBoneName = usesKneeBones ? ResolveKneeBoneName(p.id) : null;
                    if (!string.IsNullOrEmpty(kneeBoneName))
                    {
                        var spriteBones = sprite.GetBones();
                        var bindPoses = sprite.GetBindPoses();
                        if (spriteBones != null && spriteBones.Length == 2 && bindPoses.Length == 2)
                        {
                            var thighGo = new GameObject("SkinBone_Thigh");
                            thighGo.transform.SetParent(partGo.transform, false);
                            thighGo.transform.localPosition = spriteBones[0].position;
                            thighGo.transform.localRotation = spriteBones[0].rotation;
                            thighGo.transform.localScale = Vector3.one;

                            var kneeGo = new GameObject(kneeBoneName);
                            kneeGo.transform.SetParent(thighGo.transform, false);
                            kneeGo.transform.localPosition = spriteBones[1].position;
                            kneeGo.transform.localRotation = spriteBones[1].rotation;
                            kneeGo.transform.localScale = Vector3.one;

                            var skin = partGo.AddComponent<SpriteSkin>();
                            skin.alwaysUpdate = true;
                            skin.SetRootTransform(partGo.transform);
                            skin.SetBoneTransforms(new[] { thighGo.transform, kneeGo.transform });

                            bonesByName[kneeBoneName] = kneeGo.transform;
                            restLocalPos[kneeBoneName] = kneeGo.transform.localPosition;
                            bonePaths[kneeBoneName] = AnimationUtility.CalculateTransformPath(kneeGo.transform, rootGo.transform);
                        }
                    }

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

                if (bp.layout.mountSeat != null)
                {
                    var seatBoneName = string.IsNullOrEmpty(bp.layout.mountSeat.bone) ? "Bone_Seat" : bp.layout.mountSeat.bone;
                    if (bonesByName.TryGetValue(seatBoneName, out var seatTf))
                    {
                        var mountCtrl = rootGo.AddComponent<Qdao2DMountController>();
                        var off = bp.layout.mountSeat.riderOffset;
                        var offsetVec = new Vector2(off != null && off.Length > 0 ? off[0] : 0f, off != null && off.Length > 1 ? off[1] : -0.06f);
                        mountCtrl.ConfigureSeat(
                            actorCtrl,
                            seatTf,
                            bp.layout.mountSeat.riderScale,
                            bp.layout.mountSeat.riderSortingOrder,
                            offsetVec,
                            bp.layout.mountSeat.riderLegFrontAngle,
                            bp.layout.mountSeat.riderLegBackAngle);
                    }
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(rootGo, prefabOutputPath);
                PrefabUtility.SaveAsPrefabAsset(rootGo, resourcesPrefabOutputPath);
                if (saveAndRefresh)
                {
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }
                Debug.Log($"[Qdao2DRig] Built 30fps Unity 2D Skeletal Rig Prefab -> {prefabOutputPath} & {resourcesPrefabOutputPath} ({builtClips.Count} clips @ 30fps)");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        private static string ResolveKneeBoneName(string partId)
        {
            return partId switch
            {
                "leg_front" => "Bone_LegFrontKnee",
                "leg_back" => "Bone_LegBackKnee",
                "leg_front_near" => "Bone_LegFNKnee",
                "leg_front_far" => "Bone_LegFFKnee",
                "leg_back_near" => "Bone_LegBNKnee",
                "leg_back_far" => "Bone_LegBFKnee",
                "leg_near" => "Bone_LegNearKnee",
                "leg_far" => "Bone_LegFarKnee",
                _ => null,
            };
        }

        private static bool BlueprintUsesKneeBones(Blueprint bp)
        {
            if (bp?.clips == null) return false;
            foreach (var clip in bp.clips.Values)
            {
                if (clip?.keyframes == null) continue;
                foreach (var kf in clip.keyframes)
                {
                    if (kf?.rot == null) continue;
                    foreach (var boneName in kf.rot.Keys)
                    {
                        if (!string.IsNullOrEmpty(boneName) && boneName.EndsWith("Knee", StringComparison.Ordinal))
                            return true;
                    }
                }
            }
            return false;
        }

        private static string DeterministicHexGuid(string seed)
        {
            using var md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(seed));
            var sb = new StringBuilder(32);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        private static void ConfigurePartSpriteImporter(string assetPath, float[] pivot, float ppu, string kneeBoneName = null)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            float px = pivot != null && pivot.Length > 0 ? pivot[0] : 0.5f;
            float py = pivot != null && pivot.Length > 1 ? pivot[1] : 0.5f;
            var targetPivot = new Vector2(px, py);

            bool importerUpToDate =
                importer.textureType == TextureImporterType.Sprite &&
                importer.spriteImportMode == SpriteImportMode.Single &&
                Mathf.Approximately(importer.spritePixelsPerUnit, ppu) &&
                importer.alphaIsTransparency &&
                !importer.mipmapEnabled &&
                settings.spriteAlignment == (int)SpriteAlignment.Custom &&
                Vector2.Distance(settings.spritePivot, targetPivot) < 1e-4f &&
                settings.spriteMeshType == SpriteMeshType.Tight;

            if (!importerUpToDate)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = ppu;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                // ReadTextureSettings 必须在设置 textureType/spriteImportMode 之后调用，否则旧 Default 配置会反向覆盖
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = targetPivot;
                settings.spriteMeshType = SpriteMeshType.Tight;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }

            if (!string.IsNullOrEmpty(kneeBoneName))
            {
                var existingSprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                var existingBones = existingSprite != null ? existingSprite.GetBones() : null;
                bool hasMatchingKneeSkin =
                    existingBones != null &&
                    existingBones.Length == 2 &&
                    string.Equals(existingBones[1].name, kneeBoneName, StringComparison.Ordinal) &&
                    existingSprite.GetBindPoses().Length == 2;
                if (!hasMatchingKneeSkin)
                {
                    ConfigureTwoBoneLegSkinning(importer, assetPath, px, py, kneeBoneName);
                }
            }
        }

        /// <summary>
        /// 为双足角色腿部 Sprite 写入 2 节屈膝骨骼（SkinBone_Thigh → Bone_Leg*Knee）与 5×11 平滑权重网格，
        /// 令现有单件腿部 PNG 在跑步/骑乘时实现平滑膝关节弯曲且静止态零形变。
        /// </summary>
        private static void ConfigureTwoBoneLegSkinning(
            TextureImporter importer,
            string assetPath,
            float px,
            float py,
            string kneeBoneName)
        {
            var factories = new SpriteDataProviderFactories();
            factories.Init();
            var dataProvider = factories.GetSpriteEditorDataProviderFromObject(importer);
            if (dataProvider == null) return;
            dataProvider.InitSpriteEditorDataProvider();

            var rects = dataProvider.GetSpriteRects();
            if (rects == null || rects.Length == 0) return;

            var rect = rects[0];
            var spriteGuid = rect.spriteID;
            float w = rect.rect.width;
            float h = rect.rect.height;
            if (w < 4f || h < 4f) return;

            var boneProvider = dataProvider.GetDataProvider<ISpriteBoneDataProvider>();
            var meshProvider = dataProvider.GetDataProvider<ISpriteMeshDataProvider>();
            if (boneProvider == null || meshProvider == null) return;

            float hipX = px * w;
            float hipY = py * h;
            float kneeDeltaY = -(py - BipedKneeNormY) * h;

            var bones = new List<SpriteBone>(2)
            {
                new SpriteBone
                {
                    name = "SkinBone_Thigh",
                    guid = DeterministicHexGuid(assetPath + ":SkinBone_Thigh"),
                    parentId = -1,
                    position = new Vector3(hipX, hipY, 0f),
                    rotation = Quaternion.identity,
                    length = Mathf.Max(4f, Mathf.Abs(kneeDeltaY)),
                    color = new Color32(72, 200, 255, 255),
                },
                new SpriteBone
                {
                    name = kneeBoneName,
                    guid = DeterministicHexGuid(assetPath + ":" + kneeBoneName),
                    parentId = 0,
                    position = new Vector3(0f, kneeDeltaY, 0f),
                    rotation = Quaternion.identity,
                    length = Mathf.Max(4f, BipedKneeNormY * h),
                    color = new Color32(255, 196, 64, 255),
                },
            };
            boneProvider.SetBones(spriteGuid, bones);

            // 构建 5×11 规则细分网格，在膝关节 [0.36..0.60] 区间用 smoothstep 线性平滑过渡权重
            const int cols = LegSkinGridCols;
            const int rows = LegSkinGridRows;
            var vertices = new Vertex2DMetaData[cols * rows];
            for (int r = 0; r < rows; r++)
            {
                float v = r / (float)(rows - 1);
                float y = v * h;
                float u = Mathf.Clamp01((BipedKneeNormY + BipedKneeBlendHalf - v) / (2f * BipedKneeBlendHalf));
                float wShin = u * u * (3f - 2f * u);
                float wThigh = 1f - wShin;
                var bw = new BoneWeight
                {
                    boneIndex0 = 0,
                    weight0 = wThigh,
                    boneIndex1 = 1,
                    weight1 = wShin,
                };
                for (int c = 0; c < cols; c++)
                {
                    float x = (c / (float)(cols - 1)) * w;
                    vertices[r * cols + c] = new Vertex2DMetaData
                    {
                        position = new Vector2(x, y),
                        boneWeight = bw,
                    };
                }
            }

            var indices = new int[(cols - 1) * (rows - 1) * 6];
            int idx = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int c = 0; c < cols - 1; c++)
                {
                    int i00 = r * cols + c;
                    int i10 = i00 + 1;
                    int i01 = (r + 1) * cols + c;
                    int i11 = i01 + 1;
                    indices[idx++] = i00;
                    indices[idx++] = i10;
                    indices[idx++] = i11;
                    indices[idx++] = i00;
                    indices[idx++] = i11;
                    indices[idx++] = i01;
                }
            }

            var edges = new List<Vector2Int>((cols - 1) * 2 + (rows - 1) * 2);
            for (int c = 0; c < cols - 1; c++) edges.Add(new Vector2Int(c, c + 1));
            for (int r = 0; r < rows - 1; r++) edges.Add(new Vector2Int(r * cols + (cols - 1), (r + 1) * cols + (cols - 1)));
            for (int c = cols - 1; c > 0; c--) edges.Add(new Vector2Int((rows - 1) * cols + c, (rows - 1) * cols + (c - 1)));
            for (int r = rows - 1; r > 0; r--) edges.Add(new Vector2Int(r * cols, (r - 1) * cols));

            meshProvider.SetVertices(spriteGuid, vertices);
            meshProvider.SetIndices(spriteGuid, indices);
            meshProvider.SetEdges(spriteGuid, edges.ToArray());

            dataProvider.Apply();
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

            // 额外局部骨骼位移曲线（如跑步骨盆扭胯 Bone_LegFront/Bone_LegBack 对称前后跨步）
            if (spec.keyframes != null && spec.keyframes.Count > 0)
            {
                var posBones = new HashSet<string>(StringComparer.Ordinal);
                foreach (var kf in spec.keyframes)
                {
                    if (kf?.bonePos == null) continue;
                    foreach (var bn in kf.bonePos.Keys) posBones.Add(bn);
                }
                foreach (var bn in posBones)
                {
                    if (!bonePaths.TryGetValue(bn, out var path) || !restLocalPos.TryGetValue(bn, out var rest)) continue;
                    var curveX = new AnimationCurve();
                    var curveY = new AnimationCurve();
                    foreach (var kf in spec.keyframes)
                    {
                        float[] off = null;
                        kf.bonePos?.TryGetValue(bn, out off);
                        float dx = (off != null && off.Length > 0 ? off[0] : 0f) / ppu;
                        float dy = (off != null && off.Length > 1 ? off[1] : 0f) / ppu;
                        curveX.AddKey(kf.t, rest.x + dx);
                        curveY.AddKey(kf.t, rest.y + dy);
                    }
                    ApplySmoothTangents(curveX);
                    ApplySmoothTangents(curveY);
                    clip.SetCurve(path, typeof(Transform), "localPosition.x", curveX);
                    clip.SetCurve(path, typeof(Transform), "localPosition.y", curveY);
                }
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
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "RunSpeedMultiplier",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f,
            });
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("TriggerAttack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerCast", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerHit", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;
            var idle = sm.AddState("Idle", new Vector3(240f, 120f, 0f));
            bool hasRun = clips.TryGetValue("run", out var runClip) && runClip != null;
            bool hasAttack = clips.TryGetValue("attack", out var atkClip) && atkClip != null;
            bool hasCast = clips.TryGetValue("cast", out var castClip) && castClip != null;
            bool hasHit = clips.TryGetValue("hit", out var hitClip) && hitClip != null;
            var run = hasRun ? sm.AddState("Run", new Vector3(520f, 120f, 0f)) : null;
            var attack = hasAttack ? sm.AddState("Attack", new Vector3(240f, -20f, 0f)) : null;
            var cast = hasCast ? sm.AddState("Cast", new Vector3(480f, -20f, 0f)) : null;
            var hit = hasHit ? sm.AddState("Hit", new Vector3(360f, 240f, 0f)) : null;

            if (clips.TryGetValue("idle", out var idleClip)) idle.motion = idleClip;
            if (hasRun)
            {
                run.motion = runClip;
                run.speedParameterActive = true;
                run.speedParameter = "RunSpeedMultiplier";
            }
            if (hasAttack) attack.motion = atkClip;
            if (hasCast) cast.motion = castClip;
            if (hasHit) hit.motion = hitClip;
            sm.defaultState = idle;

            // 仅含跑步曲线的角色/坐骑/灵宠才建立 Idle <-> Run 0.10s 平滑融合；零空状态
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

            // AnyState -> Attack / Cast / Hit（仅在存在对应曲线时建立，坐骑跑图版保持纯净 2 态）
            if (hasAttack) BindOneShotTrigger(sm, attack, idle, "TriggerAttack", 0.06f);
            if (hasCast) BindOneShotTrigger(sm, cast, idle, "TriggerCast", 0.08f);
            if (hasHit) BindOneShotTrigger(sm, hit, idle, "TriggerHit", 0.04f);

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
