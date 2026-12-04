using MmorpgClient.Localization;
namespace MmorpgClient.Game.Appearance
{
    /// <summary>
    /// 批次 B3 无焦虑扩容便利与帮会定制徽记资源索引（纯 C#，零 UnityEngine 依赖，WebGL2/IL2CPP 安全）。
    /// 所有纹理均已携 .meta 导入 Assets/Resources/UI/Ugui/{UtilityExpandV1,GuildEmblemsV1}/。
    /// </summary>
    public static class UtilityExpandAndGuildEmblemCatalog
    {
        public const string WarehouseExpandIconPath = "UI/Ugui/UtilityExpandV1/icon_warehouse_expand";
        public const string PetSquadPresetIconPath = "UI/Ugui/UtilityExpandV1/icon_pet_squad_preset";
        public const string ReplayBookmarkPinIconPath = "UI/Ugui/UtilityExpandV1/icon_replay_bookmark_pin";

        public readonly struct GuildEmblemEntry
        {
            public readonly uint EmblemId;
            public readonly string Name;
            public readonly ulong PriceDiamond;
            public readonly string ResourcePath;

            public GuildEmblemEntry(uint emblemId, string name, ulong priceDiamond, string resourcePath)
            {
                EmblemId = emblemId;
                Name = name;
                PriceDiamond = priceDiamond;
                ResourcePath = resourcePath;
            }
        }

        private static readonly UiLocalizationCache<GuildEmblemEntry[]> __GuildEmblemsLocCache = new UiLocalizationCache<GuildEmblemEntry[]>(() => new GuildEmblemEntry[] {
            new GuildEmblemEntry(1u, UiText.Get(UiTextIds.GAME_APPEARANCE_0169), 180ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_01"),
            new GuildEmblemEntry(2u, UiText.Get(UiTextIds.GAME_APPEARANCE_0170), 180ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_02"),
            new GuildEmblemEntry(3u, UiText.Get(UiTextIds.GAME_APPEARANCE_0171), 180ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_03"),
            new GuildEmblemEntry(4u, UiText.Get(UiTextIds.GAME_APPEARANCE_0172), 300ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_04"),
            new GuildEmblemEntry(5u, UiText.Get(UiTextIds.GAME_APPEARANCE_0173), 300ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_05"),
            new GuildEmblemEntry(6u, UiText.Get(UiTextIds.GAME_APPEARANCE_0174), 300ul, "UI/Ugui/GuildEmblemsV1/guild_emblem_06"),
        });
        public static GuildEmblemEntry[] GuildEmblems => __GuildEmblemsLocCache.Value;

        public static bool IsEmblemUnlocked(ulong unlockedBits, uint emblemId)
        {
            if (emblemId == 0u) return true;
            if (emblemId > 6u) return false;
            return (unlockedBits & (1ul << (int)(emblemId - 1u))) != 0ul;
        }

        public static string GetEmblemResourcePath(uint emblemId)
        {
            if (emblemId >= 1u && emblemId <= (uint)GuildEmblems.Length)
                return GuildEmblems[emblemId - 1u].ResourcePath;
            return string.Empty;
        }
    }
}
