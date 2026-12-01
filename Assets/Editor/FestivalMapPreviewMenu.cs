using UnityEditor;
using UnityEditor.SceneManagement;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>Open the saved offline scene without changing or starting the live game.</summary>
    public static class FestivalMapPreviewMenu
    {
        public const string ScenePath = "Assets/Scenes/World/FestivalMaps.unity";
        public const string BajingBodyScenePath = "Assets/Scenes/World/BajingBody.unity";
        public const string BiyuanBodyScenePath = "Assets/Scenes/World/BiyuanBody.unity";
        public const string WaterwheelCourtyardScenePath = "Assets/Scenes/World/WaterwheelCourtyard.unity";
        public const string SummitSnowScenePath = "Assets/Scenes/World/SummitSnow.unity";
        public const string Map08000ScenePath = "Assets/Scenes/World/Map08000.unity";
        public const string Map08100ScenePath = "Assets/Scenes/World/Map08100.unity";
        public const string Map08200ScenePath = "Assets/Scenes/World/Map08200.unity";
        public const string Map10100ScenePath = "Assets/Scenes/World/Map10100.unity";
        public const string Map19000ScenePath = "Assets/Scenes/World/Map19000.unity";
        public const string Map19002ScenePath = "Assets/Scenes/World/Map19002.unity";
        public const string Map19003ScenePath = "Assets/Scenes/World/Map19003.unity";
        public const string QinglanTownScenePath = "Assets/Scenes/World/QinglanTown.unity";
        public const string CanglanHarborScenePath = "Assets/Scenes/World/CanglanHarbor.unity";
        public const string LingheFerryScenePath = "Assets/Scenes/World/LingheFerry.unity";
        public const string YunxiaoPalaceScenePath = "Assets/Scenes/World/YunxiaoPalace.unity";
        public const string GuidengMarketScenePath = "Assets/Scenes/World/GuidengMarket.unity";
        public const string XuanyuanTombF1ScenePath = "Assets/Scenes/World/XuanyuanTombF1.unity";
        public const string XuanyuanTombF2ScenePath = "Assets/Scenes/World/XuanyuanTombF2.unity";
        public const string XuanyuanTombF3ScenePath = "Assets/Scenes/World/XuanyuanTombF3.unity";
        public const string HefengWaterPavilionScenePath = "Assets/Scenes/World/HefengWaterPavilion.unity";
        public const string XuanchaoMarshScenePath = "Assets/Scenes/World/XuanchaoMarsh.unity";
        public const string TingzhuVillageScenePath = "Assets/Scenes/World/TingzhuVillage.unity";
        public const string YunyinEstateScenePath = "Assets/Scenes/World/YunyinEstate.unity";
        public const string PalaceGalleryScenePath = "Assets/Scenes/World/PalaceGallery.unity";
        public const string BeihaiBeachScenePath = "Assets/Scenes/World/BeihaiBeach.unity";
        public const string WumingTownScenePath = "Assets/Scenes/World/WumingTown.unity";
        public const string TaoliuForestScenePath = "Assets/Scenes/World/TaoliuForest.unity";
        public const string YunqiIslandScenePath = "Assets/Scenes/World/YunqiIsland.unity";
        public const string Map01007ScenePath = "Assets/Scenes/World/Map01007.unity";
        public const string Map05000ScenePath = "Assets/Scenes/World/Map05000.unity";
        public const string Map09000ScenePath = "Assets/Scenes/World/Map09000.unity";
        public const string Map15000ScenePath = "Assets/Scenes/World/Map15000.unity";
        public const string Map23007ScenePath = "Assets/Scenes/World/Map23007.unity";
        public const string YuexiBayScenePath = "Assets/Scenes/World/YuexiBayPreview.unity";
        public const string YuexiBayPlayableScenePath = "Assets/Scenes/World/YuexiBay.unity";
        public const string PcOriginalPreviewScenePath = "Assets/Scenes/World/PcOriginalMapPreview.unity";
        public const string GuidengPreviewScenePath = "Assets/Scenes/World/GuidengMarketPreview.unity";

        [MenuItem("MMORPG/Maps/节庆地图离线预览")]
        public static void OpenPreview() => OpenScene(ScenePath);

        [MenuItem("MMORPG/Maps/八景岛双节本体预览")]
        public static void OpenBajingBody() => OpenScene(BajingBodyScenePath);

        [MenuItem("MMORPG/Maps/碧渊水宫双节本体走图")]
        public static void OpenBiyuanBody() => OpenScene(BiyuanBodyScenePath);

        [MenuItem("MMORPG/Maps/水车庭院双节走图")]
        public static void OpenWaterwheelCourtyard() => OpenScene(WaterwheelCourtyardScenePath);

        [MenuItem("MMORPG/Maps/山顶雪区双节走图")]
        public static void OpenSummitSnow() => OpenScene(SummitSnowScenePath);

        [MenuItem("MMORPG/Maps/地图 08000 双节走图")]
        public static void OpenMap08000() => OpenScene(Map08000ScenePath);

        [MenuItem("MMORPG/Maps/地图 08100 双节走图")]
        public static void OpenMap08100() => OpenScene(Map08100ScenePath);

        [MenuItem("MMORPG/Maps/地图 08200 双节走图")]
        public static void OpenMap08200() => OpenScene(Map08200ScenePath);

        [MenuItem("MMORPG/Maps/地图 10100 双节走图")]
        public static void OpenMap10100() => OpenScene(Map10100ScenePath);

        [MenuItem("MMORPG/Maps/地图 19000 双节走图")]
        public static void OpenMap19000() => OpenScene(Map19000ScenePath);

        [MenuItem("MMORPG/Maps/地图 19002 双节走图")]
        public static void OpenMap19002() => OpenScene(Map19002ScenePath);

        [MenuItem("MMORPG/Maps/地图 19003 双节走图")]
        public static void OpenMap19003() => OpenScene(Map19003ScenePath);

        [MenuItem("MMORPG/Maps/青岚镇双节走图")]
        public static void OpenQinglanTown() => OpenScene(QinglanTownScenePath);

        [MenuItem("MMORPG/Maps/沧澜港双节走图")]
        public static void OpenCanglanHarbor() => OpenScene(CanglanHarborScenePath);

        [MenuItem("MMORPG/Maps/灵禾渡双节走图")]
        public static void OpenLingheFerry() => OpenScene(LingheFerryScenePath);

        [MenuItem("MMORPG/Maps/桂灯集双节走图")]
        public static void OpenGuidengMarket() => OpenScene(GuidengMarketScenePath);

        [MenuItem("MMORPG/Maps/云霄天宫双节走图")]
        public static void OpenYunxiaoPalace() => OpenScene(YunxiaoPalaceScenePath);

        [MenuItem("MMORPG/Maps/轩辕坟一层双节走图")]
        public static void OpenXuanyuanTombF1() => OpenScene(XuanyuanTombF1ScenePath);

        [MenuItem("MMORPG/Maps/轩辕坟二层双节走图")]
        public static void OpenXuanyuanTombF2() => OpenScene(XuanyuanTombF2ScenePath);

        [MenuItem("MMORPG/Maps/轩辕坟三层双节走图")]
        public static void OpenXuanyuanTombF3() => OpenScene(XuanyuanTombF3ScenePath);

        [MenuItem("MMORPG/Maps/荷风水榭双节走图")]
        public static void OpenHefengWaterPavilion() => OpenScene(HefengWaterPavilionScenePath);

        [MenuItem("MMORPG/Maps/玄潮泽双节走图")]
        public static void OpenXuanchaoMarsh() => OpenScene(XuanchaoMarshScenePath);

        [MenuItem("MMORPG/Maps/听竹里双节走图")]
        public static void OpenTingzhuVillage() => OpenScene(TingzhuVillageScenePath);

        [MenuItem("MMORPG/Maps/云隐仙府双节走图")]
        public static void OpenYunyinEstate() => OpenScene(YunyinEstateScenePath);

        [MenuItem("MMORPG/Maps/宫观阶台双节走图")]
        public static void OpenPalaceGallery() => OpenScene(PalaceGalleryScenePath);

        [MenuItem("MMORPG/Maps/北海沙滩双节走图")]
        public static void OpenBeihaiBeach() => OpenScene(BeihaiBeachScenePath);

        [MenuItem("MMORPG/Maps/无名小镇双节走图")]
        public static void OpenWumingTown() => OpenScene(WumingTownScenePath);

        [MenuItem("MMORPG/Maps/桃柳林双节走图")]
        public static void OpenTaoliuForest() => OpenScene(TaoliuForestScenePath);

        [MenuItem("MMORPG/Maps/云栖仙岛双节走图")]
        public static void OpenYunqiIsland() => OpenScene(YunqiIslandScenePath);

        [MenuItem("MMORPG/Maps/地图 01007 双节走图")]
        public static void OpenMap01007() => OpenScene(Map01007ScenePath);

        [MenuItem("MMORPG/Maps/天墉城街区双节走图")]
        public static void OpenMap05000() => OpenScene(Map05000ScenePath);

        [MenuItem("MMORPG/Maps/地图 09000 双节走图")]
        public static void OpenMap09000() => OpenScene(Map09000ScenePath);

        [MenuItem("MMORPG/Maps/地图 15000 春节走图")]
        public static void OpenMap15000() => OpenScene(Map15000ScenePath);

        [MenuItem("MMORPG/Maps/地图 23007 双节走图")]
        public static void OpenMap23007() => OpenScene(Map23007ScenePath);

        [MenuItem("MMORPG/Maps/月汐湾双节离线预览")]
        public static void OpenYuexiBayPreview() => OpenScene(YuexiBayScenePath);

        [MenuItem("MMORPG/Maps/月汐湾双节走图")]
        public static void OpenYuexiBayPlayable() => OpenScene(YuexiBayPlayableScenePath);

        [MenuItem("MMORPG/Maps/端游原图静态背景预览 (36图)")]
        public static void OpenPcOriginalPreview() => OpenScene(PcOriginalPreviewScenePath);

        [MenuItem("MMORPG/Maps/桂灯集双节预览")]
        public static void OpenGuidengPreview() => OpenScene(GuidengPreviewScenePath);

        private static void OpenScene(string scene)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
        }

        [MenuItem("MMORPG/Maps/节庆地图离线预览", true)]
        [MenuItem("MMORPG/Maps/八景岛双节本体预览", true)]
        [MenuItem("MMORPG/Maps/碧渊水宫双节本体走图", true)]
        [MenuItem("MMORPG/Maps/水车庭院双节走图", true)]
        [MenuItem("MMORPG/Maps/山顶雪区双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 08000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 08100 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 08200 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 10100 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 19000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 19002 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 19003 双节走图", true)]
        [MenuItem("MMORPG/Maps/青岚镇双节走图", true)]
        [MenuItem("MMORPG/Maps/沧澜港双节走图", true)]
        [MenuItem("MMORPG/Maps/灵禾渡双节走图", true)]
        [MenuItem("MMORPG/Maps/云霄天宫双节走图", true)]
        [MenuItem("MMORPG/Maps/桂灯集双节走图", true)]
        [MenuItem("MMORPG/Maps/轩辕坟一层双节走图", true)]
        [MenuItem("MMORPG/Maps/轩辕坟二层双节走图", true)]
        [MenuItem("MMORPG/Maps/轩辕坟三层双节走图", true)]
        [MenuItem("MMORPG/Maps/荷风水榭双节走图", true)]
        [MenuItem("MMORPG/Maps/玄潮泽双节走图", true)]
        [MenuItem("MMORPG/Maps/听竹里双节走图", true)]
        [MenuItem("MMORPG/Maps/云隐仙府双节走图", true)]
        [MenuItem("MMORPG/Maps/宫观阶台双节走图", true)]
        [MenuItem("MMORPG/Maps/北海沙滩双节走图", true)]
        [MenuItem("MMORPG/Maps/无名小镇双节走图", true)]
        [MenuItem("MMORPG/Maps/桃柳林双节走图", true)]
        [MenuItem("MMORPG/Maps/云栖仙岛双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 01007 双节走图", true)]
        [MenuItem("MMORPG/Maps/天墉城街区双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 09000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 15000 春节走图", true)]
        [MenuItem("MMORPG/Maps/地图 23007 双节走图", true)]
        [MenuItem("MMORPG/Maps/月汐湾双节离线预览", true)]
        [MenuItem("MMORPG/Maps/月汐湾双节走图", true)]
        [MenuItem("MMORPG/Maps/端游原图静态背景预览 (36图)", true)]
        [MenuItem("MMORPG/Maps/桂灯集双节预览", true)]
        private static bool CanOpenPreview() => !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
