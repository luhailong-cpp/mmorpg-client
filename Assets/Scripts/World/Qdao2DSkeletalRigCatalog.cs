using System;
using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World
{
    /// <summary>
    /// 运行期 2D 骨骼角色与纯 Q 灵宠 Prefab 注册表（全部通过 Resources/World/{Characters,Pets}/2DRig 加载，
    /// 100% 兼容 Editor、PC/移动端 IL2CPP 与微信/抖音小游戏 WebGL2）。
    /// </summary>
    public static class Qdao2DSkeletalRigCatalog
    {
        public const string ResourceFolder = "World/Characters/2DRig";
        public const string PetResourceFolder = "World/Pets/2DRig";
        public const string MonsterResourceFolder = "World/Monsters/2DRig";
        public const string MountResourceFolder = "World/Mounts/2DRig";

        /// <summary>全部 32 套四大名著纯 Q 版 2D 骨骼主角外观（16 位基础版 + 16 套春节招财皮肤，零属性纯外观）。</summary>
        public static readonly string[] PureSkeletalCharacterIds =
        {
            // 阶段一：首批 8 位名著主角（基础版）
            "01_sun_wukong",
            "02_zhao_yun",
            "03_wu_song",
            "04_nezha",
            "05_tieshan_gongzhu",
            "06_diao_chan",
            "07_hu_sanniang",
            "08_daji",
            // 阶段二A：剩余 8 位名著主角（基础版）
            "09_lv_bu",
            "10_guan_yu",
            "11_zhuge_liang",
            "12_lin_chong",
            "13_lu_zhishen",
            "14_li_kui",
            "15_erlangshen",
            "16_sha_wujing",
            // 阶段二B：全部 16 位名著主角新春招财皮肤
            "01_sun_wukong_spring",
            "02_zhao_yun_spring",
            "03_wu_song_spring",
            "04_nezha_spring",
            "05_tieshan_gongzhu_spring",
            "06_diao_chan_spring",
            "07_hu_sanniang_spring",
            "08_daji_spring",
            "09_lv_bu_spring",
            "10_guan_yu_spring",
            "11_zhuge_liang_spring",
            "12_lin_chong_spring",
            "13_lu_zhishen_spring",
            "14_li_kui_spring",
            "15_erlangshen_spring",
            "16_sha_wujing_spring",
        };

        /// <summary>风格线 2：清雅翠玉国风 Q 版全部 16 位名著主角（独立隔离目录 jq_01..jq_16）。</summary>
        public static readonly string[] JadeQCharacterIds =
        {
            "jq_01_sun_wukong",
            "jq_02_zhao_yun",
            "jq_03_wu_song",
            "jq_04_nezha",
            "jq_05_tieshan_gongzhu",
            "jq_06_diao_chan",
            "jq_07_hu_sanniang",
            "jq_08_daji",
            "jq_09_lv_bu",
            "jq_10_guan_yu",
            "jq_11_zhuge_liang",
            "jq_12_lin_chong",
            "jq_13_lu_zhishen",
            "jq_14_li_kui",
            "jq_15_erlangshen",
            "jq_16_sha_wujing",
        };

        /// <summary>风格线 3：古韵墨青文雅国风 Q 版全部 16 位名著主角（独立隔离目录 cg_01..cg_16）。</summary>
        public static readonly string[] ClassicGuofengCharacterIds =
        {
            "cg_01_sun_wukong",
            "cg_02_zhao_yun",
            "cg_03_wu_song",
            "cg_04_nezha",
            "cg_05_tieshan_gongzhu",
            "cg_06_diao_chan",
            "cg_07_hu_sanniang",
            "cg_08_daji",
            "cg_09_lv_bu",
            "cg_10_guan_yu",
            "cg_11_zhuge_liang",
            "cg_12_lin_chong",
            "cg_13_lu_zhishen",
            "cg_14_li_kui",
            "cg_15_erlangshen",
            "cg_16_sha_wujing",
        };

        /// <summary>风格线 4：武侠青玉清朗手绘 Q 版全部 16 位名著主角（独立隔离目录 wxq_01..wxq_16）。</summary>
        public static readonly string[] WuxiaJadeCharacterIds =
        {
            "wxq_01_sun_wukong",
            "wxq_02_zhao_yun",
            "wxq_03_wu_song",
            "wxq_04_nezha",
            "wxq_05_tieshan_gongzhu",
            "wxq_06_diao_chan",
            "wxq_07_hu_sanniang",
            "wxq_08_daji",
            "wxq_09_lv_bu",
            "wxq_10_guan_yu",
            "wxq_11_zhuge_liang",
            "wxq_12_lin_chong",
            "wxq_13_lu_zhishen",
            "wxq_14_li_kui",
            "wxq_15_erlangshen",
            "wxq_16_sha_wujing",
        };

        /// <summary>Wave 3 三国水浒新增 8 位主角 · 风格 1 D3-CRISP HD（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave3D3CharacterIds =
        {
            "17_liu_bei", "18_zhang_fei", "19_cao_cao", "20_sun_shangxiang",
            "21_song_jiang", "22_wu_yong", "23_lu_junyi", "24_yan_qing",
        };

        /// <summary>Wave 3 三国水浒新增 8 位主角 · 风格 2 Jade-Q 清雅翠玉（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave3JadeQCharacterIds =
        {
            "jq_17_liu_bei", "jq_18_zhang_fei", "jq_19_cao_cao", "jq_20_sun_shangxiang",
            "jq_21_song_jiang", "jq_22_wu_yong", "jq_23_lu_junyi", "jq_24_yan_qing",
        };

        /// <summary>Wave 3 三国水浒新增 8 位主角 · 风格 3 Classic Guofeng 古韵墨青（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave3ClassicGuofengCharacterIds =
        {
            "cg_17_liu_bei", "cg_18_zhang_fei", "cg_19_cao_cao", "cg_20_sun_shangxiang",
            "cg_21_song_jiang", "cg_22_wu_yong", "cg_23_lu_junyi", "cg_24_yan_qing",
        };

        /// <summary>Wave 3 三国水浒新增 8 位主角 · 风格 4 Wuxia Jade 武侠青玉（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave3WuxiaJadeCharacterIds =
        {
            "wxq_17_liu_bei", "wxq_18_zhang_fei", "wxq_19_cao_cao", "wxq_20_sun_shangxiang",
            "wxq_21_song_jiang", "wxq_22_wu_yong", "wxq_23_lu_junyi", "wxq_24_yan_qing",
        };

        /// <summary>Wave 3 三国水浒新增 8 只纯战斗灵宠（仅 idle/attack/cast/hit 4 动作，不含 run）。</summary>
        public static readonly string[] Wave3BattlePetRigIds =
        {
            "43-jueying-horse", "44-zhuahuang-horse", "45-muniu-liuma", "46-nanman-elephant",
            "47-yushizi-horse", "48-huarong-eagle", "49-shiqian-cat", "50-zhangshun-otter",
        };

        /// <summary>Wave 3 三国水浒新增 8 只纯战斗怪物/Boss（仅 idle/attack/cast/hit 4 动作，不含 run）。</summary>
        public static readonly string[] RegisteredMonsterRigIds =
        {
            "m01_huangjin_soldier", "m02_zhang_jiao", "m03_dong_zhuo", "m04_hua_xiong",
            "m05_huangnigang_bandit", "m06_zheng_tu", "m07_lianhuan_cavalry", "m08_fang_la",
        };

        /// <summary>Wave 4 三国水浒新增 8 位主角 · 风格 1 D3-CRISP HD（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave4D3CharacterIds =
        {
            "25_zhou_yu", "26_ma_chao", "27_huang_zhong", "28_sima_yi",
            "29_hua_rong", "30_shi_jin", "31_qin_ming", "32_ruan_xiaoqi",
        };

        /// <summary>Wave 4 三国水浒新增 8 位主角 · 风格 2 Jade-Q 清雅翠玉（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave4JadeQCharacterIds =
        {
            "jq_25_zhou_yu", "jq_26_ma_chao", "jq_27_huang_zhong", "jq_28_sima_yi",
            "jq_29_hua_rong", "jq_30_shi_jin", "jq_31_qin_ming", "jq_32_ruan_xiaoqi",
        };

        /// <summary>Wave 4 三国水浒新增 8 位主角 · 风格 3 Classic Guofeng 古韵墨青（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave4ClassicGuofengCharacterIds =
        {
            "cg_25_zhou_yu", "cg_26_ma_chao", "cg_27_huang_zhong", "cg_28_sima_yi",
            "cg_29_hua_rong", "cg_30_shi_jin", "cg_31_qin_ming", "cg_32_ruan_xiaoqi",
        };

        /// <summary>Wave 4 三国水浒新增 8 位主角 · 风格 4 Wuxia Jade 武侠青玉（带跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Wave4WuxiaJadeCharacterIds =
        {
            "wxq_25_zhou_yu", "wxq_26_ma_chao", "wxq_27_huang_zhong", "wxq_28_sima_yi",
            "wxq_29_hua_rong", "wxq_30_shi_jin", "wxq_31_qin_ming", "wxq_32_ruan_xiaoqi",
        };

        /// <summary>Wave 4 三国水浒新增 8 只纯战斗灵宠（仅 idle/attack/cast/hit 4 动作，不含 run）。</summary>
        public static readonly string[] Wave4BattlePetRigIds =
        {
            "51-fire-phoenix-chick", "52-xiliang-lion", "53-jiangdong-crane", "54-wei-wolf-pup",
            "55-liangshan-carp", "56-qingzhou-bear", "57-jiazhou-hound", "58-taohua-deer",
        };

        /// <summary>Wave 4 三国水浒新增 8 只纯战斗怪物/Boss（仅 idle/attack/cast/hit 4 动作，不含 run）。</summary>
        public static readonly string[] Wave4MonsterRigIds =
        {
            "m09_yuan_shao", "m10_yan_liang", "m11_meng_huo", "m12_zhu_rong",
            "m13_gao_qiu", "m14_xi_menqing", "m15_zhu_biao", "m16_shi_wengong",
        };

        /// <summary>风格线 5：温润古彩手绘 Q 版全量 32 位名著主角（Wave 1-4 全覆盖 sp_01..sp_32，含 30fps 跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Style5SoftPastelCharacterIds =
        {
            "sp_01_sun_wukong", "sp_02_zhao_yun", "sp_03_wu_song", "sp_04_nezha",
            "sp_05_tieshan_gongzhu", "sp_06_diao_chan", "sp_07_hu_sanniang", "sp_08_daji",
            "sp_09_lv_bu", "sp_10_guan_yu", "sp_11_zhuge_liang", "sp_12_lin_chong",
            "sp_13_lu_zhishen", "sp_14_li_kui", "sp_15_erlangshen", "sp_16_sha_wujing",
            "sp_17_liu_bei", "sp_18_zhang_fei", "sp_19_cao_cao", "sp_20_sun_shangxiang",
            "sp_21_song_jiang", "sp_22_wu_yong", "sp_23_lu_junyi", "sp_24_yan_qing",
            "sp_25_zhou_yu", "sp_26_ma_chao", "sp_27_huang_zhong", "sp_28_sima_yi",
            "sp_29_hua_rong", "sp_30_shi_jin", "sp_31_qin_ming", "sp_32_ruan_xiaoqi",
        };

        /// <summary>风格线 5：温润古彩手绘 Q 版首批 6 只通用可骑乘坐骑（30fps idle/run，支持任意 2D 骨骼主角动态上马）。</summary>
        public static readonly string[] Style5MountRigIds =
        {
            "mt01_jade_pony", "mt02_chitu_steed", "mt03_dilu_steed",
            "mt04_yushizi_steed", "mt05_auspicious_crane", "mt06_golden_koi",
        };

        /// <summary>风格线 5：温润古彩手绘 Q 版首批 8 只灵宠（30fps 5 动作 2D 骨骼）。</summary>
        public static readonly string[] Style5SoftPastelPetRigIds =
        {
            "sp_pet_01_apricot_fox", "sp_pet_02_jade_hound", "sp_pet_03_peach_rabbit", "sp_pet_04_gilded_sparrow",
            "sp_pet_05_celadon_turtle", "sp_pet_06_persimmon_cat", "sp_pet_07_cloud_carp", "sp_pet_08_bamboo_panda",
        };

        /// <summary>风格线 5：温润古彩手绘 Q 版首批 8 只战斗怪物/Boss（30fps 5 动作 2D 骨骼）。</summary>
        public static readonly string[] Style5SoftPastelMonsterRigIds =
        {
            "sp_m01_clay_soldier", "sp_m02_vine_imp", "sp_m03_mountain_wolf", "sp_m04_amber_toad",
            "sp_m05_silk_bandit", "sp_m06_river_serpent", "sp_m07_bronze_golem_boss", "sp_m08_crimson_general_boss",
        };

        /// <summary>风格线 5：温润古彩手绘 Q 版首批 8 位天墉城 2.5D NPC。</summary>
        public static readonly string[] Style5TianyongNpcIds =
        {
            "sp_npc_01_innkeeper", "sp_npc_02_flower_girl", "sp_npc_03_blacksmith", "sp_npc_04_fortune_teller",
            "sp_npc_05_pastry_chef", "sp_npc_06_ferryman", "sp_npc_07_guild_steward", "sp_npc_08_music_lady",
        };

        /// <summary>风格线 6：精致厚涂绘本国风 Q 版全量 33 位主角（Wave 1-4 32 位名著主角 + 原创执笔青衣画师 pb_33，含 30fps 跑步 + 战斗 5 动作）。</summary>
        public static readonly string[] Style6PainterlyStorybookCharacterIds =
        {
            "pb_01_sun_wukong", "pb_02_zhao_yun", "pb_03_wu_song", "pb_04_nezha",
            "pb_05_tieshan_gongzhu", "pb_06_diao_chan", "pb_07_hu_sanniang", "pb_08_daji",
            "pb_09_lv_bu", "pb_10_guan_yu", "pb_11_zhuge_liang", "pb_12_lin_chong",
            "pb_13_lu_zhishen", "pb_14_li_kui", "pb_15_erlangshen", "pb_16_sha_wujing",
            "pb_17_liu_bei", "pb_18_zhang_fei", "pb_19_cao_cao", "pb_20_sun_shangxiang",
            "pb_21_song_jiang", "pb_22_wu_yong", "pb_23_lu_junyi", "pb_24_yan_qing",
            "pb_25_zhou_yu", "pb_26_ma_chao", "pb_27_huang_zhong", "pb_28_sima_yi",
            "pb_29_hua_rong", "pb_30_shi_jin", "pb_31_qin_ming", "pb_32_ruan_xiaoqi",
            "pb_33_qingyi_huashi",
        };

        /// <summary>风格线 6：精致厚涂绘本国风 Q 版首批 8 只灵宠（30fps 5 动作 2D 骨骼）。</summary>
        public static readonly string[] Style6PainterlyPetRigIds =
        {
            "pb_pet_01_jade_fox", "pb_pet_02_ink_panda", "pb_pet_03_cloud_deer", "pb_pet_04_plum_crane",
            "pb_pet_05_lotus_carp", "pb_pet_06_cinnabar_lion", "pb_pet_07_moon_rabbit", "pb_pet_08_pine_owl",
        };

        /// <summary>风格线 6：精致厚涂绘本国风 Q 版首批 8 只战斗怪物/Boss（30fps 5 动作 2D 骨骼）。</summary>
        public static readonly string[] Style6PainterlyMonsterRigIds =
        {
            "pb_m01_ink_sprite", "pb_m02_moss_golem", "pb_m03_bamboo_bandit", "pb_m04_lantern_wisp",
            "pb_m05_iron_boar", "pb_m06_jade_serpent", "pb_m07_black_bear_boss", "pb_m08_painted_scroll_boss",
        };

        /// <summary>风格线 6：精致厚涂绘本国风 Q 版首批 6 只通用可骑乘坐骑（30fps idle/run，支持动态上马）。</summary>
        public static readonly string[] Style6MountRigIds =
        {
            "pb_mt01_cloud_pony", "pb_mt02_celadon_deer", "pb_mt03_amber_tiger",
            "pb_mt04_jade_qilin_mount", "pb_mt05_ink_crane_mount", "pb_mt06_gilded_koi_mount",
        };

        /// <summary>风格线 6：精致厚涂绘本国风 Q 版首批 8 位天墉城 2.5D NPC。</summary>
        public static readonly string[] Style6TianyongNpcIds =
        {
            "pb_npc_01_calligrapher", "pb_npc_02_tea_maiden", "pb_npc_03_lantern_artisan", "pb_npc_04_herb_elder",
            "pb_npc_05_silk_merchant", "pb_npc_06_storyteller", "pb_npc_07_bridge_guard", "pb_npc_08_porcelain_girl",
        };

        /// <summary>原版经典 11 位主角（保留各自原画风转制为 30fps 2D 骨骼，彻底替代旧版逐帧序列帧）。</summary>
        public static readonly string[] LegacyOriginalCharacterIds =
        {
            "00_reference_topright_boy",
            "01_ice_sword_girl",
            "02_fire_talisman_boy",
            "03_lotus_healer_girl",
            "05_celestial_musician_girl",
            "07_moon_shadow_assassin_girl",
            "09_bamboo_archer_girl",
            "10_crimson_spear_girl",
            "14_short_hair_snow_summoner_girl",
            "15_water_dragon_scholar_boy",
            "20_star_formation_master_girl",
        };

        /// <summary>P2 剩余 13 位历史角色全量转制 30fps 5 动作 2D 骨骼（8 位 OriginalEntries + 5 位有原图 SocialV1 Entries）。</summary>
        public static readonly string[] LegacyRemainingCharacterIds =
        {
            "11_jade_fist_flat_top_boy",
            "12_iron_saber_flat_top_boy",
            "13_short_hair_wind_blade_girl",
            "16_golden_bell_dancer_girl",
            "18_desert_sun_monk_girl",
            "19_spirit_beast_tamer_boy",
            "21_lidazui_hair_cook_boy",
            "22_lidazui_hair_waiter_saber_boy",
            "24_lu_dongbin",
            "25_lion_drum_guard",
            "27_ink_kite_ranger",
            "29_he_xiangu",
            "30_han_xiangzi",
        };

        /// <summary>原版 7 只人形灵宠（保留各自原绘本画风转制为 30fps 2D 骨骼）。</summary>
        public static readonly string[] LegacyHumanoidPetRigIds =
        {
            "02-jiangling",
            "04-guideng",
            "12-yuexianshi",
            "13-yalingtong",
            "14-feierling",
            "15-landuoxian",
            "16-luhualing",
        };

        /// <summary>原版非人形四足灵宠独立 2D 骨骼（07-cangzhanglin 苍嶂麟，独立承接 petTableId=12 / modelId=1012）。</summary>
        public static readonly string[] LegacyQuadrupedPetRigIds =
        {
            "07-cangzhanglin",
        };

        /// <summary>P1 历史旧战斗 8 只怪物全量转制 30fps 5 动作 2D 骨骼（对应 Battle/Monsters/{1..6,109,110}）。</summary>
        public static readonly string[] BattleLegacyMonsterRigIds =
        {
            "bm01_wild_wolf",
            "bm02_mountain_imp",
            "bm03_fox_demon",
            "bm04_stone_golem",
            "bm05_serpent_demon",
            "bm06_mountain_bandit",
            "bm109_vanguard_pojun",
            "bm110_drummer_guzao",
        };

        public static readonly string[] AllPureSkeletalCharacterIds = BuildAllPureSkeletalIds();

        /// <summary>全量六风格名著纯 Q 2D 骨骼外观（Wave 1-4 四风格 144 套 + Style 5 古彩 32 套 + Style 6 厚涂绘本 32 套）+ 冰剑少女 2D 骨骼对照版。</summary>
        public static readonly string[] RegisteredRigIds = BuildRegisteredRigIds();

        /// <summary>全部 22 只纯 Q 灵宠（10 只名著宠 + 12 只十二生肖神兽）× 基础/春节双皮肤（44 套 30fps 2D 骨骼灵宠）。</summary>
        public static readonly string[] RegisteredPetRigIds =
        {
            // 四大名著 & 神话 10 宠（20 套）
            "21-chitu-horse",
            "21-chitu-horse-spring",
            "22-dilu-horse",
            "22-dilu-horse-spring",
            "23-jingyang-tiger",
            "23-jingyang-tiger-spring",
            "24-white-dragon-horse",
            "24-white-dragon-horse-spring",
            "25-xiaotian-dog",
            "25-xiaotian-dog-spring",
            "26-nine-tailed-fox",
            "26-nine-tailed-fox-spring",
            "27-jade-qilin",
            "27-jade-qilin-spring",
            "28-sibuxiang",
            "28-sibuxiang-spring",
            "29-zhubajie",
            "29-zhubajie-spring",
            "30-yutujing",
            "30-yutujing-spring",
            // 十二生肖神兽 12 宠（24 套）
            "31-zodiac-rat",
            "31-zodiac-rat-spring",
            "32-zodiac-ox",
            "32-zodiac-ox-spring",
            "33-zodiac-tiger",
            "33-zodiac-tiger-spring",
            "34-zodiac-rabbit",
            "34-zodiac-rabbit-spring",
            "35-zodiac-dragon",
            "35-zodiac-dragon-spring",
            "36-zodiac-snake",
            "36-zodiac-snake-spring",
            "37-zodiac-horse",
            "37-zodiac-horse-spring",
            "38-zodiac-goat",
            "38-zodiac-goat-spring",
            "39-zodiac-monkey",
            "39-zodiac-monkey-spring",
            "40-zodiac-rooster",
            "40-zodiac-rooster-spring",
            "41-zodiac-dog",
            "41-zodiac-dog-spring",
            "42-zodiac-pig",
            "42-zodiac-pig-spring",
        };

        private static readonly HashSet<string> PureSkeletalSet = BuildHashSet(PureSkeletalCharacterIds, Wave3D3CharacterIds, Wave4D3CharacterIds);
        private static readonly HashSet<string> JadeQSet = BuildHashSet(JadeQCharacterIds, Wave3JadeQCharacterIds, Wave4JadeQCharacterIds);
        private static readonly HashSet<string> ClassicGuofengSet = BuildHashSet(ClassicGuofengCharacterIds, Wave3ClassicGuofengCharacterIds, Wave4ClassicGuofengCharacterIds);
        private static readonly HashSet<string> WuxiaJadeSet = BuildHashSet(WuxiaJadeCharacterIds, Wave3WuxiaJadeCharacterIds, Wave4WuxiaJadeCharacterIds);
        private static readonly HashSet<string> SoftPastelSet = BuildHashSet(Style5SoftPastelCharacterIds);
        private static readonly HashSet<string> PainterlyStorybookSet = BuildHashSet(Style6PainterlyStorybookCharacterIds);
        private static readonly HashSet<string> LegacyOriginalSet = BuildHashSet(LegacyOriginalCharacterIds);
        private static readonly HashSet<string> LegacyRemainingSet = BuildHashSet(LegacyRemainingCharacterIds);
        private static readonly HashSet<string> LegacyHumanoidPetSet = BuildHashSet(LegacyHumanoidPetRigIds);
        private static readonly HashSet<string> PetRigSet = BuildHashSet(RegisteredPetRigIds, Wave3BattlePetRigIds, Wave4BattlePetRigIds, LegacyHumanoidPetRigIds, LegacyQuadrupedPetRigIds, Style6PainterlyPetRigIds, Style5SoftPastelPetRigIds);
        private static readonly HashSet<string> MonsterRigSet = BuildHashSet(RegisteredMonsterRigIds, Wave4MonsterRigIds, BattleLegacyMonsterRigIds, Style6PainterlyMonsterRigIds, Style5SoftPastelMonsterRigIds);
        private static readonly HashSet<string> MountRigSet = BuildHashSet(Style5MountRigIds, Style6MountRigIds);
        // 覆盖 monster.json 全部 63 行表 ID -> 30fps 2D 骨骼怪物映射（不修改永久 Monster.xlsx ID，彻底消灭战斗色块剪影）
        private static readonly Dictionary<uint, string> MonsterTableToRigId = new()
        {
            // 1..6 原生战斗怪物 1:1 专属 2DRig
            [1u] = "bm01_wild_wolf",
            [2u] = "bm02_mountain_imp",
            [3u] = "bm03_fox_demon",
            [4u] = "bm04_stone_golem",
            [5u] = "bm05_serpent_demon",
            [6u] = "bm06_mountain_bandit",
            // 7..16 主线递进敌军与首领
            [7u] = "m01_huangjin_soldier",
            [8u] = "m05_huangnigang_bandit",
            [9u] = "m06_zheng_tu",
            [10u] = "m07_lianhuan_cavalry",
            [11u] = "m04_hua_xiong",
            [12u] = "m10_yan_liang",
            [13u] = "m15_zhu_biao",
            [14u] = "m16_shi_wengong",
            [15u] = "m12_zhu_rong",
            [16u] = "m03_dong_zhuo",
            // 101..116 试炼首领与护卫（109/110 专属破军/鼓噪 2DRig）
            [101u] = "m04_hua_xiong",
            [102u] = "m01_huangjin_soldier",
            [103u] = "m07_lianhuan_cavalry",
            [104u] = "m02_zhang_jiao",
            [105u] = "bm03_fox_demon",
            [106u] = "bm05_serpent_demon",
            [107u] = "bm02_mountain_imp",
            [108u] = "bm04_stone_golem",
            [109u] = "bm109_vanguard_pojun",
            [110u] = "bm110_drummer_guzao",
            [111u] = "m08_fang_la",
            [112u] = "bm01_wild_wolf",
            [113u] = "m09_yuan_shao",
            [114u] = "bm110_drummer_guzao",
            [115u] = "m11_meng_huo",
            [116u] = "m15_zhu_biao",
            // 201..209 / 211..219 野外可遇敌（非捕捉态亦走 2DRig 零剪影）
            [201u] = "bm01_wild_wolf",
            [202u] = "bm03_fox_demon",
            [203u] = "bm02_mountain_imp",
            [204u] = "bm05_serpent_demon",
            [205u] = "bm06_mountain_bandit",
            [206u] = "bm04_stone_golem",
            [207u] = "m01_huangjin_soldier",
            [208u] = "m05_huangnigang_bandit",
            [209u] = "m06_zheng_tu",
            [211u] = "m07_lianhuan_cavalry",
            [212u] = "bm02_mountain_imp",
            [213u] = "bm03_fox_demon",
            [214u] = "bm04_stone_golem",
            [215u] = "bm05_serpent_demon",
            [216u] = "bm01_wild_wolf",
            [217u] = "m10_yan_liang",
            [218u] = "m12_zhu_rong",
            [219u] = "m15_zhu_biao",
            // 301..304 演武木桩/试招靶
            [301u] = "bm04_stone_golem",
            [302u] = "m01_huangjin_soldier",
            [303u] = "bm109_vanguard_pojun",
            [304u] = "bm110_drummer_guzao",
            // 311..316 回合残局试炼敌军
            [311u] = "m02_zhang_jiao",
            [312u] = "bm06_mountain_bandit",
            [313u] = "m13_gao_qiu",
            [314u] = "m14_xi_menqing",
            [315u] = "m16_shi_wengong",
            [316u] = "bm03_fox_demon",
            // 321..323 天墉城传闻奇遇对手
            [321u] = "m06_zheng_tu",
            [322u] = "m14_xi_menqing",
            [323u] = "m08_fang_la",
        };

        public static IReadOnlyCollection<uint> MappedMonsterTableIds => MonsterTableToRigId.Keys;

        private static HashSet<string> BuildHashSet(params string[][] groups)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in groups)
                foreach (var id in g)
                    set.Add(id);
            return set;
        }

        private static string[] BuildAllPureSkeletalIds()
        {
            var list = new List<string>(208);
            list.AddRange(PureSkeletalCharacterIds);
            list.AddRange(Wave3D3CharacterIds);
            list.AddRange(Wave4D3CharacterIds);
            list.AddRange(JadeQCharacterIds);
            list.AddRange(Wave3JadeQCharacterIds);
            list.AddRange(Wave4JadeQCharacterIds);
            list.AddRange(ClassicGuofengCharacterIds);
            list.AddRange(Wave3ClassicGuofengCharacterIds);
            list.AddRange(Wave4ClassicGuofengCharacterIds);
            list.AddRange(WuxiaJadeCharacterIds);
            list.AddRange(Wave3WuxiaJadeCharacterIds);
            list.AddRange(Wave4WuxiaJadeCharacterIds);
            list.AddRange(Style5SoftPastelCharacterIds);
            list.AddRange(Style6PainterlyStorybookCharacterIds);
            return list.ToArray();
        }

        private static string[] BuildRegisteredRigIds()
        {
            var list = new List<string>(AllPureSkeletalCharacterIds.Length + LegacyOriginalCharacterIds.Length + LegacyRemainingCharacterIds.Length);
            list.AddRange(AllPureSkeletalCharacterIds);
            list.AddRange(LegacyOriginalCharacterIds);
            list.AddRange(LegacyRemainingCharacterIds);
            return list.ToArray();
        }

        public static string PrefabResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_2DRig";

        public static string PortraitResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_portrait";

        public static string PetPrefabResourcePath(string petArtKey)
            => string.IsNullOrWhiteSpace(petArtKey) ? null : $"{PetResourceFolder}/{petArtKey}_2DRig";

        public static string PetPortraitResourcePath(string petArtKey)
            => string.IsNullOrWhiteSpace(petArtKey) ? null : $"{PetResourceFolder}/{petArtKey}_portrait";

        public static string MonsterPrefabResourcePath(string monsterRigId)
            => string.IsNullOrWhiteSpace(monsterRigId) ? null : $"{MonsterResourceFolder}/{monsterRigId}_2DRig";

        public static string MonsterPortraitResourcePath(string monsterRigId)
            => string.IsNullOrWhiteSpace(monsterRigId) ? null : $"{MonsterResourceFolder}/{monsterRigId}_portrait";

        public static string MountPrefabResourcePath(string mountRigId)
            => string.IsNullOrWhiteSpace(mountRigId) ? null : $"{MountResourceFolder}/{mountRigId}_2DRig";

        public static string MountPortraitResourcePath(string mountRigId)
            => string.IsNullOrWhiteSpace(mountRigId) ? null : $"{MountResourceFolder}/{mountRigId}_portrait";

        /// <summary>
        /// 仅拥有 2D 骨骼动画、不依赖旧 196 帧静态序列图的新角色（覆盖全部 4 套名著纯 Q 风格线及春节招财皮肤）。
        /// 老角色（如 01_ice_sword_girl）保持默认兼容旧测试，同时可通过 TryAttachSkeletalRig / F6 实时切换至 2D 骨骼模式。
        /// </summary>
        public static bool IsPureSkeletalCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId)
               && (PureSkeletalSet.Contains(characterId)
                   || JadeQSet.Contains(characterId)
                   || ClassicGuofengSet.Contains(characterId)
                   || WuxiaJadeSet.Contains(characterId)
                   || SoftPastelSet.Contains(characterId)
                   || PainterlyStorybookSet.Contains(characterId)
                   || LegacyOriginalSet.Contains(characterId)
                   || LegacyRemainingSet.Contains(characterId));

        public static bool IsLegacyOriginalCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && LegacyOriginalSet.Contains(characterId);

        public static bool IsLegacyRemainingCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && LegacyRemainingSet.Contains(characterId);

        public static bool IsLegacyHumanoidPet(string petArtKey)
            => !string.IsNullOrWhiteSpace(petArtKey) && LegacyHumanoidPetSet.Contains(petArtKey);

        public static bool IsJadeQCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && JadeQSet.Contains(characterId);

        public static bool IsClassicGuofengCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && ClassicGuofengSet.Contains(characterId);

        public static bool IsWuxiaJadeCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && WuxiaJadeSet.Contains(characterId);

        public static bool IsSoftPastelCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && SoftPastelSet.Contains(characterId);

        public static bool IsPainterlyStorybookCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && PainterlyStorybookSet.Contains(characterId);

        public static bool HasPetRig(string petArtKey)
            => !string.IsNullOrWhiteSpace(petArtKey) && PetRigSet.Contains(petArtKey);

        public static bool HasMonsterRig(string monsterRigId)
            => !string.IsNullOrWhiteSpace(monsterRigId) && MonsterRigSet.Contains(monsterRigId);

        public static bool HasMountRig(string mountRigId)
            => !string.IsNullOrWhiteSpace(mountRigId) && MountRigSet.Contains(mountRigId);

        public static bool TryResolveMonsterRigId(uint monsterTableId, out string monsterRigId)
            => MonsterTableToRigId.TryGetValue(monsterTableId, out monsterRigId) && HasMonsterRig(monsterRigId);

        public static GameObject TryLoadPrefab(string characterId)
        {
            var path = PrefabResourcePath(characterId);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
        }

        public static GameObject TryLoadPetPrefab(string petArtKey)
        {
            if (!HasPetRig(petArtKey)) return null;
            var path = PetPrefabResourcePath(petArtKey);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
        }

        public static GameObject TryLoadMonsterPrefab(string monsterRigId)
        {
            if (!HasMonsterRig(monsterRigId)) return null;
            var path = MonsterPrefabResourcePath(monsterRigId);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
        }

        public static GameObject TryLoadMountPrefab(string mountRigId)
        {
            if (!HasMountRig(mountRigId)) return null;
            var path = MountPrefabResourcePath(mountRigId);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
        }

        /// <summary>骨骼素材的中文开发名，只在沙盒场景的换装展示里出现，所以不进文案表；玩家看到的名字取 <see cref="QdaoCharacterCatalog.ResolvePlayerFacingName"/>。</summary>
        public static string ResolveDisplayName(string characterId)
        {
            switch (characterId)
            {
                case "01_sun_wukong": return "孙悟空";
                case "02_zhao_yun": return "赵云";
                case "03_wu_song": return "武松";
                case "04_nezha": return "哪吒";
                case "05_tieshan_gongzhu": return "铁扇公主";
                case "06_diao_chan": return "貂蝉";
                case "07_hu_sanniang": return "扈三娘";
                case "08_daji": return "苏妲己";
                case "09_lv_bu": return "吕布";
                case "10_guan_yu": return "关羽";
                case "11_zhuge_liang": return "诸葛亮";
                case "12_lin_chong": return "林冲";
                case "13_lu_zhishen": return "鲁智深";
                case "14_li_kui": return "李逵";
                case "15_erlangshen": return "二郎神";
                case "16_sha_wujing": return "沙悟净";
                case "01_sun_wukong_spring": return "齐天纳福·孙悟空";
                case "02_zhao_yun_spring": return "银龙迎春·赵云";
                case "03_wu_song_spring": return "福虎临门·武松";
                case "04_nezha_spring": return "瑞莲贺岁·哪吒";
                case "05_tieshan_gongzhu_spring": return "翠扇招财·铁扇公主";
                case "06_diao_chan_spring": return "红梅闭月·貂蝉";
                case "07_hu_sanniang_spring": return "瑞雪双刃·扈三娘";
                case "08_daji_spring": return "锦狐贺春·苏妲己";
                case "09_lv_bu_spring": return "赤焰招财·吕布";
                case "10_guan_yu_spring": return "武财青龙·关羽";
                case "11_zhuge_liang_spring": return "吉星高照·诸葛亮";
                case "12_lin_chong_spring": return "瑞雪枪魁·林冲";
                case "13_lu_zhishen_spring": return "金钵纳福·鲁智深";
                case "14_li_kui_spring": return "双斧开运·李逵";
                case "15_erlangshen_spring": return "天官赐福·二郎神";
                case "16_sha_wujing_spring": return "聚宝流沙·沙悟净";
                case "jq_01_sun_wukong": return "翠韵·孙悟空";
                case "jq_02_zhao_yun": return "翠韵·赵云";
                case "jq_03_wu_song": return "翠韵·武松";
                case "jq_04_nezha": return "翠韵·哪吒";
                case "jq_05_tieshan_gongzhu": return "翠韵·铁扇公主";
                case "jq_06_diao_chan": return "翠韵·貂蝉";
                case "jq_07_hu_sanniang": return "翠韵·扈三娘";
                case "jq_08_daji": return "翠韵·苏妲己";
                case "jq_09_lv_bu": return "翠韵·吕布";
                case "jq_10_guan_yu": return "翠韵·关羽";
                case "jq_11_zhuge_liang": return "翠韵·诸葛亮";
                case "jq_12_lin_chong": return "翠韵·林冲";
                case "jq_13_lu_zhishen": return "翠韵·鲁智深";
                case "jq_14_li_kui": return "翠韵·李逵";
                case "jq_15_erlangshen": return "翠韵·二郎神";
                case "jq_16_sha_wujing": return "翠韵·沙悟净";
                case "cg_01_sun_wukong": return "古韵·孙悟空";
                case "cg_02_zhao_yun": return "古韵·赵云";
                case "cg_03_wu_song": return "古韵·武松";
                case "cg_04_nezha": return "古韵·哪吒";
                case "cg_05_tieshan_gongzhu": return "古韵·铁扇公主";
                case "cg_06_diao_chan": return "古韵·貂蝉";
                case "cg_07_hu_sanniang": return "古韵·扈三娘";
                case "cg_08_daji": return "古韵·苏妲己";
                case "cg_09_lv_bu": return "古韵·吕布";
                case "cg_10_guan_yu": return "古韵·关羽";
                case "cg_11_zhuge_liang": return "古韵·诸葛亮";
                case "cg_12_lin_chong": return "古韵·林冲";
                case "cg_13_lu_zhishen": return "古韵·鲁智深";
                case "cg_14_li_kui": return "古韵·李逵";
                case "cg_15_erlangshen": return "古韵·二郎神";
                case "cg_16_sha_wujing": return "古韵·沙悟净";
                case "wxq_01_sun_wukong": return "青侠·孙悟空";
                case "wxq_02_zhao_yun": return "青侠·赵云";
                case "wxq_03_wu_song": return "青侠·武松";
                case "wxq_04_nezha": return "青侠·哪吒";
                case "wxq_05_tieshan_gongzhu": return "青侠·铁扇公主";
                case "wxq_06_diao_chan": return "青侠·貂蝉";
                case "wxq_07_hu_sanniang": return "青侠·扈三娘";
                case "wxq_08_daji": return "青侠·苏妲己";
                case "wxq_09_lv_bu": return "青侠·吕布";
                case "wxq_10_guan_yu": return "青侠·关羽";
                case "wxq_11_zhuge_liang": return "青侠·诸葛亮";
                case "wxq_12_lin_chong": return "青侠·林冲";
                case "wxq_13_lu_zhishen": return "青侠·鲁智深";
                case "wxq_14_li_kui": return "青侠·李逵";
                case "wxq_15_erlangshen": return "青侠·二郎神";
                case "wxq_16_sha_wujing": return "青侠·沙悟净";
                case "17_liu_bei": return "刘备";
                case "18_zhang_fei": return "张飞";
                case "19_cao_cao": return "曹操";
                case "20_sun_shangxiang": return "孙尚香";
                case "21_song_jiang": return "宋江";
                case "22_wu_yong": return "吴用";
                case "23_lu_junyi": return "卢俊义";
                case "24_yan_qing": return "燕青";
                case "jq_17_liu_bei": return "翠韵·刘备";
                case "jq_18_zhang_fei": return "翠韵·张飞";
                case "jq_19_cao_cao": return "翠韵·曹操";
                case "jq_20_sun_shangxiang": return "翠韵·孙尚香";
                case "jq_21_song_jiang": return "翠韵·宋江";
                case "jq_22_wu_yong": return "翠韵·吴用";
                case "jq_23_lu_junyi": return "翠韵·卢俊义";
                case "jq_24_yan_qing": return "翠韵·燕青";
                case "cg_17_liu_bei": return "古韵·刘备";
                case "cg_18_zhang_fei": return "古韵·张飞";
                case "cg_19_cao_cao": return "古韵·曹操";
                case "cg_20_sun_shangxiang": return "古韵·孙尚香";
                case "cg_21_song_jiang": return "古韵·宋江";
                case "cg_22_wu_yong": return "古韵·吴用";
                case "cg_23_lu_junyi": return "古韵·卢俊义";
                case "cg_24_yan_qing": return "古韵·燕青";
                case "wxq_17_liu_bei": return "青侠·刘备";
                case "wxq_18_zhang_fei": return "青侠·张飞";
                case "wxq_19_cao_cao": return "青侠·曹操";
                case "wxq_20_sun_shangxiang": return "青侠·孙尚香";
                case "wxq_21_song_jiang": return "青侠·宋江";
                case "wxq_22_wu_yong": return "青侠·吴用";
                case "wxq_23_lu_junyi": return "青侠·卢俊义";
                case "wxq_24_yan_qing": return "青侠·燕青";
                case "43-jueying-horse": return "绝影";
                case "44-zhuahuang-horse": return "爪黄飞电";
                case "45-muniu-liuma": return "木牛流马";
                case "46-nanman-elephant": return "南蛮白象";
                case "47-yushizi-horse": return "照夜玉狮子";
                case "48-huarong-eagle": return "花荣小金雕";
                case "49-shiqian-cat": return "时迁锦狸猫";
                case "50-zhangshun-otter": return "浪里小水獭";
                case "m01_huangjin_soldier": return "黄巾力士";
                case "m02_zhang_jiao": return "天公将军·张角";
                case "m03_dong_zhuo": return "西凉霸主·董卓";
                case "m04_hua_xiong": return "骁将·华雄";
                case "m05_huangnigang_bandit": return "黄泥冈山贼喽啰";
                case "m06_zheng_tu": return "镇关西·郑屠";
                case "m07_lianhuan_cavalry": return "铁甲连环兵";
                case "m08_fang_la": return "江南霸主·方腊";
                case "25_zhou_yu": return "周瑜";
                case "26_ma_chao": return "马超";
                case "27_huang_zhong": return "黄忠";
                case "28_sima_yi": return "司马懿";
                case "29_hua_rong": return "花荣";
                case "30_shi_jin": return "史进";
                case "31_qin_ming": return "秦明";
                case "32_ruan_xiaoqi": return "阮小七";
                case "jq_25_zhou_yu": return "翠韵·周瑜";
                case "jq_26_ma_chao": return "翠韵·马超";
                case "jq_27_huang_zhong": return "翠韵·黄忠";
                case "jq_28_sima_yi": return "翠韵·司马懿";
                case "jq_29_hua_rong": return "翠韵·花荣";
                case "jq_30_shi_jin": return "翠韵·史进";
                case "jq_31_qin_ming": return "翠韵·秦明";
                case "jq_32_ruan_xiaoqi": return "翠韵·阮小七";
                case "cg_25_zhou_yu": return "古韵·周瑜";
                case "cg_26_ma_chao": return "古韵·马超";
                case "cg_27_huang_zhong": return "古韵·黄忠";
                case "cg_28_sima_yi": return "古韵·司马懿";
                case "cg_29_hua_rong": return "古韵·花荣";
                case "cg_30_shi_jin": return "古韵·史进";
                case "cg_31_qin_ming": return "古韵·秦明";
                case "cg_32_ruan_xiaoqi": return "古韵·阮小七";
                case "wxq_25_zhou_yu": return "青侠·周瑜";
                case "wxq_26_ma_chao": return "青侠·马超";
                case "wxq_27_huang_zhong": return "青侠·黄忠";
                case "wxq_28_sima_yi": return "青侠·司马懿";
                case "wxq_29_hua_rong": return "青侠·花荣";
                case "wxq_30_shi_jin": return "青侠·史进";
                case "wxq_31_qin_ming": return "青侠·秦明";
                case "wxq_32_ruan_xiaoqi": return "青侠·阮小七";
                case "51-fire-phoenix-chick": return "赤壁小火凤";
                case "52-xiliang-lion": return "西凉雪玉狮";
                case "53-jiangdong-crane": return "江东小白鹤";
                case "54-wei-wolf-pup": return "冢虎小墨狼";
                case "55-liangshan-carp": return "水泊金锦鲤";
                case "56-qingzhou-bear": return "黑风小萌熊";
                case "57-jiazhou-hound": return "清风细灵犬";
                case "58-taohua-deer": return "桃花小瑞鹿";
                case "m09_yuan_shao": return "河北盟主·袁绍";
                case "m10_yan_liang": return "河北猛将·颜良";
                case "m11_meng_huo": return "南蛮王·孟获";
                case "m12_zhu_rong": return "火神后裔·祝融";
                case "m13_gao_qiu": return "殿帅太尉·高俅";
                case "m14_xi_menqing": return "阳谷恶少·西门庆";
                case "m15_zhu_biao": return "祝家庄悍将·祝彪";
                case "m16_shi_wengong": return "曾头市教头·史文恭";
                case "sp_01_sun_wukong": return "古彩·孙悟空";
                case "sp_02_zhao_yun": return "古彩·赵云";
                case "sp_03_wu_song": return "古彩·武松";
                case "sp_04_nezha": return "古彩·哪吒";
                case "sp_05_tieshan_gongzhu": return "古彩·铁扇公主";
                case "sp_06_diao_chan": return "古彩·貂蝉";
                case "sp_07_hu_sanniang": return "古彩·扈三娘";
                case "sp_08_daji": return "古彩·苏妲己";
                case "sp_09_lv_bu": return "古彩·吕布";
                case "sp_10_guan_yu": return "古彩·关羽";
                case "sp_11_zhuge_liang": return "古彩·诸葛亮";
                case "sp_12_lin_chong": return "古彩·林冲";
                case "sp_13_lu_zhishen": return "古彩·鲁智深";
                case "sp_14_li_kui": return "古彩·李逵";
                case "sp_15_erlangshen": return "古彩·二郎神";
                case "sp_16_sha_wujing": return "古彩·沙悟净";
                case "sp_17_liu_bei": return "古彩·刘备";
                case "sp_18_zhang_fei": return "古彩·张飞";
                case "sp_19_cao_cao": return "古彩·曹操";
                case "sp_20_sun_shangxiang": return "古彩·孙尚香";
                case "sp_21_song_jiang": return "古彩·宋江";
                case "sp_22_wu_yong": return "古彩·吴用";
                case "sp_23_lu_junyi": return "古彩·卢俊义";
                case "sp_24_yan_qing": return "古彩·燕青";
                case "sp_25_zhou_yu": return "古彩·周瑜";
                case "sp_26_ma_chao": return "古彩·马超";
                case "sp_27_huang_zhong": return "古彩·黄忠";
                case "sp_28_sima_yi": return "古彩·司马懿";
                case "sp_29_hua_rong": return "古彩·花荣";
                case "sp_30_shi_jin": return "古彩·史进";
                case "sp_31_qin_ming": return "古彩·秦明";
                case "sp_32_ruan_xiaoqi": return "古彩·阮小七";
                case "mt01_jade_pony": return "青云奶白玉驹";
                case "mt02_chitu_steed": return "古彩赤兔宝驹";
                case "mt03_dilu_steed": return "古彩的卢祥驹";
                case "mt04_yushizi_steed": return "照夜玉狮子";
                case "mt05_auspicious_crane": return "古彩祥瑞仙鹤";
                case "mt06_golden_koi": return "古彩祥瑞金锦鲤";
                case "pb_01_sun_wukong": return "绘本·孙悟空";
                case "pb_02_zhao_yun": return "绘本·赵云";
                case "pb_03_wu_song": return "绘本·武松";
                case "pb_04_nezha": return "绘本·哪吒";
                case "pb_05_tieshan_gongzhu": return "绘本·铁扇公主";
                case "pb_06_diao_chan": return "绘本·貂蝉";
                case "pb_07_hu_sanniang": return "绘本·扈三娘";
                case "pb_08_daji": return "绘本·苏妲己";
                case "pb_09_lv_bu": return "绘本·吕布";
                case "pb_10_guan_yu": return "绘本·关羽";
                case "pb_11_zhuge_liang": return "绘本·诸葛亮";
                case "pb_12_lin_chong": return "绘本·林冲";
                case "pb_13_lu_zhishen": return "绘本·鲁智深";
                case "pb_14_li_kui": return "绘本·李逵";
                case "pb_15_erlangshen": return "绘本·二郎神";
                case "pb_16_sha_wujing": return "绘本·沙悟净";
                case "pb_17_liu_bei": return "绘本·刘备";
                case "pb_18_zhang_fei": return "绘本·张飞";
                case "pb_19_cao_cao": return "绘本·曹操";
                case "pb_20_sun_shangxiang": return "绘本·孙尚香";
                case "pb_21_song_jiang": return "绘本·宋江";
                case "pb_22_wu_yong": return "绘本·吴用";
                case "pb_23_lu_junyi": return "绘本·卢俊义";
                case "pb_24_yan_qing": return "绘本·燕青";
                case "pb_25_zhou_yu": return "绘本·周瑜";
                case "pb_26_ma_chao": return "绘本·马超";
                case "pb_27_huang_zhong": return "绘本·黄忠";
                case "pb_28_sima_yi": return "绘本·司马懿";
                case "pb_29_hua_rong": return "绘本·花荣";
                case "pb_30_shi_jin": return "绘本·史进";
                case "pb_31_qin_ming": return "绘本·秦明";
                case "pb_32_ruan_xiaoqi": return "绘本·阮小七";
                case "pb_33_qingyi_huashi": return "绘本·青衣画师";
                case "00_reference_topright_boy": return "发带小道童";
                case "01_ice_sword_girl": return "冰剑少女";
                case "02_fire_talisman_boy": return "火符少年";
                case "03_lotus_healer_girl": return "莲花医女";
                case "05_celestial_musician_girl": return "天乐仙子";
                case "07_moon_shadow_assassin_girl": return "月影刺客";
                case "09_bamboo_archer_girl": return "青竹射手";
                case "10_crimson_spear_girl": return "红缨枪女";
                case "14_short_hair_snow_summoner_girl": return "雪灵召唤师";
                case "15_water_dragon_scholar_boy": return "水龙书生";
                case "20_star_formation_master_girl": return "星阵宗师";
                case "11_jade_fist_flat_top_boy": return "玉拳平头少年";
                case "12_iron_saber_flat_top_boy": return "铁刀平头少年";
                case "13_short_hair_wind_blade_girl": return "短发风刃少女";
                case "16_golden_bell_dancer_girl": return "金铃舞姬";
                case "18_desert_sun_monk_girl": return "大漠日僧少女";
                case "19_spirit_beast_tamer_boy": return "灵兽驯师少年";
                case "21_lidazui_hair_cook_boy": return "大嘴小厨师";
                case "22_lidazui_hair_waiter_saber_boy": return "店小二刀客";
                case "24_lu_dongbin": return "吕洞宾";
                case "25_lion_drum_guard": return "狮鼓护卫";
                case "27_ink_kite_ranger": return "墨鸢游侠";
                case "29_he_xiangu": return "何仙姑";
                case "30_han_xiangzi": return "韩湘子";
                case "02-jiangling": return "绛铃";
                case "04-guideng": return "桂灯童";
                case "12-yuexianshi": return "月弦师";
                case "13-yalingtong": return "芽铃童";
                case "14-feierling": return "绯耳灵";
                case "15-landuoxian": return "岚铎仙";
                case "16-luhualing": return "露华灵";
                case "07-cangzhanglin": return "苍嶂麟";
                case "bm01_wild_wolf": return "野狼";
                case "bm02_mountain_imp": return "山鬼";
                case "bm03_fox_demon": return "狐妖";
                case "bm04_stone_golem": return "石灵";
                case "bm05_serpent_demon": return "蛇妖";
                case "bm06_mountain_bandit": return "山贼";
                case "bm109_vanguard_pojun": return "策应卫·破军";
                case "bm110_drummer_guzao": return "策应卫·鼓噪";
                case "pb_pet_01_jade_fox": return "绘本·青玉小灵狐";
                case "pb_pet_02_ink_panda": return "绘本·墨竹小熊猫";
                case "pb_pet_03_cloud_deer": return "绘本·青云小瑞鹿";
                case "pb_pet_04_plum_crane": return "绘本·红梅小仙鹤";
                case "pb_pet_05_lotus_carp": return "绘本·荷露金锦鲤";
                case "pb_pet_06_cinnabar_lion": return "绘本·朱砂瑞狮幼崽";
                case "pb_pet_07_moon_rabbit": return "绘本·桂月玉兔灵";
                case "pb_pet_08_pine_owl": return "绘本·松风书灵鸮";
                case "pb_m01_ink_sprite": return "绘本·墨潭小妖";
                case "pb_m02_moss_golem": return "绘本·青苔古石灵";
                case "pb_m03_bamboo_bandit": return "绘本·竹林山贼头目";
                case "pb_m04_lantern_wisp": return "绘本·古道提灯怪";
                case "pb_m05_iron_boar": return "绘本·铁鬃野山猪";
                case "pb_m06_jade_serpent": return "绘本·翠鳞盘山蛇";
                case "pb_m07_black_bear_boss": return "绘本·黑风山熊王";
                case "pb_m08_painted_scroll_boss": return "绘本·丹青画灵尊";
                case "pb_mt01_cloud_pony": return "绘本·绘卷云白驹";
                case "pb_mt02_celadon_deer": return "绘本·青瓷九色鹿";
                case "pb_mt03_amber_tiger": return "绘本·琥珀斑斓虎";
                case "pb_mt04_jade_qilin_mount": return "绘本·青玉踏云麟";
                case "pb_mt05_ink_crane_mount": return "绘本·松墨乘风鹤";
                case "pb_mt06_gilded_koi_mount": return "绘本·描金游画鲤";
                case "sp_pet_01_apricot_fox": return "古彩·杏花小赤狐";
                case "sp_pet_02_jade_hound": return "古彩·青玉小灵犬";
                case "sp_pet_03_peach_rabbit": return "古彩·桃夭垂耳兔";
                case "sp_pet_04_gilded_sparrow": return "古彩·金羽报喜雀";
                case "sp_pet_05_celadon_turtle": return "古彩·碧波玄玉龟";
                case "sp_pet_06_persimmon_cat": return "古彩·柿橘招财猫";
                case "sp_pet_07_cloud_carp": return "古彩·烟波素锦鲤";
                case "sp_pet_08_bamboo_panda": return "古彩·春竹滚滚熊";
                case "sp_m01_clay_soldier": return "古彩·陶俑哨兵";
                case "sp_m02_vine_imp": return "古彩·藤萝小精怪";
                case "sp_m03_mountain_wolf": return "古彩·霜毛山狼";
                case "sp_m04_amber_toad": return "古彩·金蟾山怪";
                case "sp_m05_silk_bandit": return "古彩·草莽红巾贼";
                case "sp_m06_river_serpent": return "古彩·碧水大青蛇";
                case "sp_m07_bronze_golem_boss": return "古彩·青铜镇殿傀儡";
                case "sp_m08_crimson_general_boss": return "古彩·赤甲山寨大王";
                default: return QdaoCharacterCatalog.Find(characterId)?.Name ?? characterId;
            }
        }
    }
}
