using UnityEngine;
using MmorpgClient.Localization;

namespace MmorpgClient.World
{
    /// <summary>
    /// 运行期 2D 骨骼角色 Prefab 注册表（全部通过 Resources/World/Characters/2DRig 加载，
    /// 100% 兼容 Editor、PC/移动端 IL2CPP 与微信/抖音小游戏 WebGL2）。
    /// </summary>
    public static class Qdao2DSkeletalRigCatalog
    {
        public const string ResourceFolder = "World/Characters/2DRig";

        /// <summary>全量四大名著纯 Q 版 8 大主角（4 男 + 4 女）+ 冰剑少女 2D 骨骼版（供天墉城 F6 轮切与验收台同屏展示）。</summary>
        public static readonly string[] RegisteredRigIds =
        {
            "01_sun_wukong",
            "02_zhao_yun",
            "03_wu_song",
            "04_nezha",
            "05_tieshan_gongzhu",
            "06_diao_chan",
            "07_hu_sanniang",
            "08_daji",
            "01_ice_sword_girl",
        };

        public static string PrefabResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_2DRig";

        public static string PortraitResourcePath(string characterId)
            => string.IsNullOrWhiteSpace(characterId) ? null : $"{ResourceFolder}/{characterId}_portrait";

        /// <summary>
        /// 仅拥有 2D 骨骼动画、不依赖旧 196 帧静态序列图的新角色（四大名著纯 Q 版 8 大主角）。
        /// 老角色（如 01_ice_sword_girl）保持默认兼容旧测试，同时可通过 TryAttachSkeletalRig / F6 实时切换至 2D 骨骼模式。
        /// </summary>
        public static bool IsPureSkeletalCharacter(string characterId)
            => characterId == "01_sun_wukong"
               || characterId == "02_zhao_yun"
               || characterId == "03_wu_song"
               || characterId == "04_nezha"
               || characterId == "05_tieshan_gongzhu"
               || characterId == "06_diao_chan"
               || characterId == "07_hu_sanniang"
               || characterId == "08_daji";

        public static GameObject TryLoadPrefab(string characterId)
        {
            var path = PrefabResourcePath(characterId);
            return string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
        }

        public static string ResolveDisplayName(string characterId)
        {
            switch (characterId)
            {
                case "01_sun_wukong": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0001);
                case "02_zhao_yun": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0002);
                case "03_wu_song": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0003);
                case "04_nezha": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0004);
                case "05_tieshan_gongzhu": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0005);
                case "06_diao_chan": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0006);
                case "07_hu_sanniang": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0007);
                case "08_daji": return UiText.Get(UiTextIds.WORLD_QDAO2DSKELETALRIGCATALOG_0008);
                case "01_ice_sword_girl": return UiText.Get(UiTextIds.GAME_APPEARANCE_0011);
                default: return QdaoCharacterCatalog.Find(characterId)?.Name ?? characterId;
            }
        }
    }
}
