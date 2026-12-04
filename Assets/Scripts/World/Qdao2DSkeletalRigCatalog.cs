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

        /// <summary>全量 32 套名著纯 Q 2D 骨骼外观 + 冰剑少女 2D 骨骼对照版（供天墉城 F6 轮切与验收台同屏展示）。</summary>
        public static readonly string[] RegisteredRigIds = BuildRegisteredRigIds();

        /// <summary>阶段三：全部 10 只纯 Q 名著宠物 × 基础/春节双皮肤（20 套 30fps 2D 骨骼灵宠）。</summary>
        public static readonly string[] RegisteredPetRigIds =
        {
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
        };

        private static readonly HashSet<string> PureSkeletalSet = new(PureSkeletalCharacterIds, StringComparer.Ordinal);
        private static readonly HashSet<string> PetRigSet = new(RegisteredPetRigIds, StringComparer.Ordinal);

        private static string[] BuildRegisteredRigIds()
        {
            var all = new string[PureSkeletalCharacterIds.Length + 1];
            Array.Copy(PureSkeletalCharacterIds, all, PureSkeletalCharacterIds.Length);
            all[all.Length - 1] = "01_ice_sword_girl";
            return all;
        }

        public static string PrefabResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_2DRig";

        public static string PortraitResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_portrait";

        public static string PetPrefabResourcePath(string petArtKey)
            => string.IsNullOrWhiteSpace(petArtKey) ? null : $"{PetResourceFolder}/{petArtKey}_2DRig";

        /// <summary>
        /// 仅拥有 2D 骨骼动画、不依赖旧 196 帧静态序列图的新角色（32 套四大名著纯 Q 主角与春节招财皮肤）。
        /// 老角色（如 01_ice_sword_girl）保持默认兼容旧测试，同时可通过 TryAttachSkeletalRig / F6 实时切换至 2D 骨骼模式。
        /// </summary>
        public static bool IsPureSkeletalCharacter(string characterId)
            => !string.IsNullOrWhiteSpace(characterId) && PureSkeletalSet.Contains(characterId);

        public static bool HasPetRig(string petArtKey)
            => !string.IsNullOrWhiteSpace(petArtKey) && PetRigSet.Contains(petArtKey);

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
                case "01_ice_sword_girl": return "冰剑少女";
                default: return QdaoCharacterCatalog.Find(characterId)?.Name ?? characterId;
            }
        }
    }
}
