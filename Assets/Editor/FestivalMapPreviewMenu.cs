using UnityEditor;
using UnityEditor.SceneManagement;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>Open the saved offline scene without changing or starting the live game.</summary>
    public static class FestivalMapPreviewMenu
    {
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
        public const string GuiyuanCityScenePath = "Assets/Scenes/World/GuiyuanCity.unity";
        public const string TaixuanTempleScenePath = "Assets/Scenes/World/TaixuanTemple.unity";
        public const string WulongCavernScenePath = "Assets/Scenes/World/WulongCavern.unity";
        public const string FenghuangMountainScenePath = "Assets/Scenes/World/FenghuangMountain.unity";
        public const string AncientCourtyardScenePath = "Assets/Scenes/World/AncientCourtyard.unity";
        public const string DieyunPassScenePath = "Assets/Scenes/World/DieyunPass.unity";
        public const string LutingFerryScenePath = "Assets/Scenes/World/LutingFerry.unity";
        public const string ChitaoMarketScenePath = "Assets/Scenes/World/ChitaoMarket.unity";
        public const string WaterfallTownScenePath = "Assets/Scenes/World/WaterfallTown.unity";
        public const string WindmoonGardenScenePath = "Assets/Scenes/World/WindmoonGarden.unity";
        public const string Map01000ScenePath = "Assets/Scenes/World/Map01000.unity";
        public const string Map01007ScenePath = "Assets/Scenes/World/Map01007.unity";
        public const string Map02000ScenePath = "Assets/Scenes/World/Map02000.unity";
        public const string Map03000ScenePath = "Assets/Scenes/World/Map03000.unity";
        public const string Map04000ScenePath = "Assets/Scenes/World/Map04000.unity";
        public const string Map06000ScenePath = "Assets/Scenes/World/Map06000.unity";
        public const string Map07000ScenePath = "Assets/Scenes/World/Map07000.unity";
        public const string Map07001ScenePath = "Assets/Scenes/World/Map07001.unity";
        public const string Map08001ScenePath = "Assets/Scenes/World/Map08001.unity";
        public const string Map09000ScenePath = "Assets/Scenes/World/Map09000.unity";
        public const string Map11000ScenePath = "Assets/Scenes/World/Map11000.unity";
        public const string Map11005ScenePath = "Assets/Scenes/World/Map11005.unity";
        public const string Map15000ScenePath = "Assets/Scenes/World/Map15000.unity";
        public const string Map23000ScenePath = "Assets/Scenes/World/Map23000.unity";
        public const string Map23007ScenePath = "Assets/Scenes/World/Map23007.unity";
        public const string Map24000ScenePath = "Assets/Scenes/World/Map24000.unity";
        public const string Map33009ScenePath = "Assets/Scenes/World/Map33009.unity";
        public const string Map40140ScenePath = "Assets/Scenes/World/Map40140.unity";
        public const string Map41081ScenePath = "Assets/Scenes/World/Map41081.unity";
        public const string Map50001ScenePath = "Assets/Scenes/World/Map50001.unity";
        public const string Map60000ScenePath = "Assets/Scenes/World/Map60000.unity";
        public const string YuexiBayScenePath = "Assets/Scenes/World/YuexiBayPreview.unity";
        public const string YuexiBayPlayableScenePath = "Assets/Scenes/World/YuexiBay.unity";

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

        [MenuItem("MMORPG/Maps/归元城双节走图")]
        public static void OpenGuiyuanCity() => OpenScene(GuiyuanCityScenePath);

        [MenuItem("MMORPG/Maps/太玄道观双节走图")]
        public static void OpenTaixuanTemple() => OpenScene(TaixuanTempleScenePath);

        [MenuItem("MMORPG/Maps/五龙窟双节走图")]
        public static void OpenWulongCavern() => OpenScene(WulongCavernScenePath);

        [MenuItem("MMORPG/Maps/凤凰山双节走图")]
        public static void OpenFenghuangMountain() => OpenScene(FenghuangMountainScenePath);

        [MenuItem("MMORPG/Maps/古庙庭院双节走图")]
        public static void OpenAncientCourtyard() => OpenScene(AncientCourtyardScenePath);

        [MenuItem("MMORPG/Maps/叠云关双节走图")]
        public static void OpenDieyunPass() => OpenScene(DieyunPassScenePath);

        [MenuItem("MMORPG/Maps/鹭汀渡双节走图")]
        public static void OpenLutingFerry() => OpenScene(LutingFerryScenePath);

        [MenuItem("MMORPG/Maps/赤陶集双节走图")]
        public static void OpenChitaoMarket() => OpenScene(ChitaoMarketScenePath);

        [MenuItem("MMORPG/Maps/瀑布镇双节走图")]
        public static void OpenWaterfallTown() => OpenScene(WaterfallTownScenePath);

        [MenuItem("MMORPG/Maps/风月谷花坛春节走图")]
        public static void OpenWindmoonGarden() => OpenScene(WindmoonGardenScenePath);

        [MenuItem("MMORPG/Maps/地图 01000 双节走图")]
        public static void OpenMap01000() => OpenScene(Map01000ScenePath);

        [MenuItem("MMORPG/Maps/地图 01007 双节走图")]
        public static void OpenMap01007() => OpenScene(Map01007ScenePath);

        [MenuItem("MMORPG/Maps/地图 02000 双节走图")]
        public static void OpenMap02000() => OpenScene(Map02000ScenePath);

        [MenuItem("MMORPG/Maps/地图 03000 双节走图")]
        public static void OpenMap03000() => OpenScene(Map03000ScenePath);

        [MenuItem("MMORPG/Maps/地图 04000 双节走图")]
        public static void OpenMap04000() => OpenScene(Map04000ScenePath);

        [MenuItem("MMORPG/Maps/地图 06000 双节走图")]
        public static void OpenMap06000() => OpenScene(Map06000ScenePath);

        [MenuItem("MMORPG/Maps/地图 07000 双节走图")]
        public static void OpenMap07000() => OpenScene(Map07000ScenePath);

        [MenuItem("MMORPG/Maps/地图 07001 双节走图")]
        public static void OpenMap07001() => OpenScene(Map07001ScenePath);

        [MenuItem("MMORPG/Maps/地图 08001 双节走图")]
        public static void OpenMap08001() => OpenScene(Map08001ScenePath);

        [MenuItem("MMORPG/Maps/地图 09000 双节走图")]
        public static void OpenMap09000() => OpenScene(Map09000ScenePath);

        [MenuItem("MMORPG/Maps/地图 11000 双节走图")]
        public static void OpenMap11000() => OpenScene(Map11000ScenePath);

        [MenuItem("MMORPG/Maps/回潮埠双节走图")]
        public static void OpenMap11005() => OpenScene(Map11005ScenePath);

        [MenuItem("MMORPG/Maps/地图 15000 春节走图")]
        public static void OpenMap15000() => OpenScene(Map15000ScenePath);

        [MenuItem("MMORPG/Maps/地图 23000 双节走图")]
        public static void OpenMap23000() => OpenScene(Map23000ScenePath);

        [MenuItem("MMORPG/Maps/地图 23007 双节走图")]
        public static void OpenMap23007() => OpenScene(Map23007ScenePath);

        [MenuItem("MMORPG/Maps/地图 24000 双节走图")]
        public static void OpenMap24000() => OpenScene(Map24000ScenePath);

        [MenuItem("MMORPG/Maps/地图 33009 双节走图")]
        public static void OpenMap33009() => OpenScene(Map33009ScenePath);

        [MenuItem("MMORPG/Maps/地图 40140 双节走图")]
        public static void OpenMap40140() => OpenScene(Map40140ScenePath);

        [MenuItem("MMORPG/Maps/地图 41081 双节走图")]
        public static void OpenMap41081() => OpenScene(Map41081ScenePath);

        [MenuItem("MMORPG/Maps/地图 50001 春节走图")]
        public static void OpenMap50001() => OpenScene(Map50001ScenePath);

        [MenuItem("MMORPG/Maps/地图 60000 双节走图")]
        public static void OpenMap60000() => OpenScene(Map60000ScenePath);

        [MenuItem("MMORPG/Maps/月汐湾双节离线预览")]
        public static void OpenYuexiBayPreview() => OpenScene(YuexiBayScenePath);

        [MenuItem("MMORPG/Maps/月汐湾双节走图")]
        public static void OpenYuexiBayPlayable() => OpenScene(YuexiBayPlayableScenePath);

        private static void OpenScene(string scene)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
        }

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
        [MenuItem("MMORPG/Maps/归元城双节走图", true)]
        [MenuItem("MMORPG/Maps/太玄道观双节走图", true)]
        [MenuItem("MMORPG/Maps/五龙窟双节走图", true)]
        [MenuItem("MMORPG/Maps/凤凰山双节走图", true)]
        [MenuItem("MMORPG/Maps/古庙庭院双节走图", true)]
        [MenuItem("MMORPG/Maps/叠云关双节走图", true)]
        [MenuItem("MMORPG/Maps/鹭汀渡双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 01000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 01007 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 02000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 03000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 04000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 06000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 07000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 07001 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 08001 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 09000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 11000 双节走图", true)]
        [MenuItem("MMORPG/Maps/回潮埠双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 15000 春节走图", true)]
        [MenuItem("MMORPG/Maps/地图 23000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 23007 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 24000 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 33009 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 40140 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 41081 双节走图", true)]
        [MenuItem("MMORPG/Maps/地图 50001 春节走图", true)]
        [MenuItem("MMORPG/Maps/地图 60000 双节走图", true)]
        [MenuItem("MMORPG/Maps/月汐湾双节离线预览", true)]
        [MenuItem("MMORPG/Maps/月汐湾双节走图", true)]
        private static bool CanOpenPreview() => !EditorApplication.isPlayingOrWillChangePlaymode;
    }
}
