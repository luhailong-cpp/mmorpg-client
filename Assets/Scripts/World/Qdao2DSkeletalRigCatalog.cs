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

        public static readonly string[] AllPureSkeletalCharacterIds = BuildAllPureSkeletalIds();

        /// <summary>全量四风格名著纯 Q 2D 骨骼外观（含 Wave 1/2 80 套 + Wave 3 三国水浒 32 套）+ 冰剑少女 2D 骨骼对照版（供天墉城 F6 轮切与验收台同屏展示）。</summary>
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

        private static readonly HashSet<string> PureSkeletalSet = BuildHashSet(PureSkeletalCharacterIds, Wave3D3CharacterIds);
        private static readonly HashSet<string> JadeQSet = BuildHashSet(JadeQCharacterIds, Wave3JadeQCharacterIds);
        private static readonly HashSet<string> ClassicGuofengSet = BuildHashSet(ClassicGuofengCharacterIds, Wave3ClassicGuofengCharacterIds);
        private static readonly HashSet<string> WuxiaJadeSet = BuildHashSet(WuxiaJadeCharacterIds, Wave3WuxiaJadeCharacterIds);
        private static readonly HashSet<string> PetRigSet = BuildHashSet(RegisteredPetRigIds, Wave3BattlePetRigIds);
        private static readonly HashSet<string> MonsterRigSet = new(RegisteredMonsterRigIds, StringComparer.Ordinal);
        // 预留 MonsterTableId -> 2DRig 映射（等永久 Monster.xlsx 定稿入表后再绑定具体表 ID）
        private static readonly Dictionary<uint, string> MonsterTableToRigId = new();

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
            var list = new List<string>(112);
            list.AddRange(PureSkeletalCharacterIds);
            list.AddRange(Wave3D3CharacterIds);
            list.AddRange(JadeQCharacterIds);
            list.AddRange(Wave3JadeQCharacterIds);
            list.AddRange(ClassicGuofengCharacterIds);
            list.AddRange(Wave3ClassicGuofengCharacterIds);
            list.AddRange(WuxiaJadeCharacterIds);
            list.AddRange(Wave3WuxiaJadeCharacterIds);
            return list.ToArray();
        }

        private static string[] BuildRegisteredRigIds()
        {
            var list = new List<string>(AllPureSkeletalCharacterIds.Length + 1);
            list.AddRange(AllPureSkeletalCharacterIds);
            list.Add("01_ice_sword_girl");
            return list.ToArray();
        }

        public static string PrefabResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_2DRig";

        public static string PortraitResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_portrait";

        public static string PetPrefabResourcePath(string petArtKey)
            => string.IsNullOrWhiteSpace(petArtKey) ? null : $"{PetResourceFolder}/{petArtKey}_2DRig";

        public static string MonsterPrefabResourcePath(string monsterRigId)
            => string.IsNullOrWhiteSpace(monsterRigId) ? null : $"{MonsterResourceFolder}/{monsterRigId}_2DRig";

        public static string MonsterPortraitResourcePath(string monsterRigId)
            => string.IsNullOrWhiteSpace(monsterRigId) ? null : $"{MonsterResourceFolder}/{monsterRigId}_portrait";

        /// <summary>
        /// 仅拥有 2D 骨骼动画、不依赖旧 196 帧静态序列图的新角色（覆盖全部 4 套名著纯 Q 风格线及春节招财皮肤）。
        /// 老角色（如 01_ice_sword_girl）保持默认兼容旧测试，同时可通过 TryAttachSkeletalRig / F6 实时切换至 2D 骨骼模式。
        /// </summary>
        public static bool IsPureSkeletalCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId)
               && (PureSkeletalSet.Contains(characterId)
                   || JadeQSet.Contains(characterId)
                   || ClassicGuofengSet.Contains(characterId)
                   || WuxiaJadeSet.Contains(characterId));

        public static bool IsJadeQCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && JadeQSet.Contains(characterId);

        public static bool IsClassicGuofengCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && ClassicGuofengSet.Contains(characterId);

        public static bool IsWuxiaJadeCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && WuxiaJadeSet.Contains(characterId);

        public static bool HasPetRig(string petArtKey)
            => !string.IsNullOrWhiteSpace(petArtKey) && PetRigSet.Contains(petArtKey);

        public static bool HasMonsterRig(string monsterRigId)
            => !string.IsNullOrWhiteSpace(monsterRigId) && MonsterRigSet.Contains(monsterRigId);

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
                case "01_ice_sword_girl": return "冰剑少女";
                default: return QdaoCharacterCatalog.Find(characterId)?.Name ?? characterId;
            }
        }
    }
}
