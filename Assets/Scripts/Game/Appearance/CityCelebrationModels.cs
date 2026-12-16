using System;
using MmorpgClient.Game.RewardedAd;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Appearance
{
    /// <summary>主城庆典「烟花与醒狮」V2 演出类型枚举（与服务端 celebration_kind 严格一致）。</summary>
    public static class CityCelebrationKind
    {
        public const uint Fireworks = 1u;
        public const uint Lantern = 2u;
        public const uint LionDance = 3u;
        public const uint TeaTable = 4u;
        public const uint GrandFireworks = 5u;
    }

    /// <summary>主城庆典「烟花与醒狮」V2 单档规格（只读纯数据，零 UnityEngine 依赖）。</summary>
    public readonly struct CityCelebrationCatalogEntry
    {
        public uint ItemConfigId { get; }
        public uint GoodsId { get; }
        public uint PriceDiamond { get; }
        public uint DurationSec { get; }
        public uint Kind { get; }
        public uint FortunePoints { get; }
        public uint DefaultBlessingTemplateId { get; }
        public uint VisualBuffId { get; }
        public uint VisualBuffDurationSec { get; }
        public uint NameTextId { get; }

        public CityCelebrationCatalogEntry(
            uint itemConfigId,
            uint goodsId,
            uint priceDiamond,
            uint durationSec,
            uint kind,
            uint fortunePoints,
            uint defaultBlessingTemplateId,
            uint visualBuffId,
            uint visualBuffDurationSec,
            uint nameTextId)
        {
            ItemConfigId = itemConfigId;
            GoodsId = goodsId;
            PriceDiamond = priceDiamond;
            DurationSec = durationSec;
            Kind = kind;
            FortunePoints = fortunePoints;
            DefaultBlessingTemplateId = defaultBlessingTemplateId;
            VisualBuffId = visualBuffId;
            VisualBuffDurationSec = visualBuffDurationSec;
            NameTextId = nameTextId;
        }
    }

    /// <summary>主城庆典永久福气里程碑定义（时间保值、永不清零，对应 CosmeticShowcase #14/#15/#16）。</summary>
    public readonly struct CityCelebrationMilestone
    {
        public ulong RequiredFortunePoints { get; }
        public uint ShowcaseCosmeticId { get; }
        public string CosmeticKey { get; }

        public CityCelebrationMilestone(ulong requiredFortunePoints, uint showcaseCosmeticId, string cosmeticKey)
        {
            RequiredFortunePoints = requiredFortunePoints;
            ShowcaseCosmeticId = showcaseCosmeticId;
            CosmeticKey = cosmeticKey ?? string.Empty;
        }
    }

    /// <summary>
    /// 主城庆典「烟花与醒狮」V2 纯规则、白名单吉利话与归元城巡游路径模型（不引用 UnityEngine，WebGL/IL2CPP 安全）。
    /// 双零合规红线：0 概率、0 经济蹭包、无自由文本输入、国内无版号渠道隐藏灵石购买入口。
    /// </summary>
    public static class CityCelebrationModels
    {
        public const uint BlessingTemplateMin = 1u;
        public const uint BlessingTemplateMax = 8u;
        public const uint SafeSceneGuiyuanCity = 1u;
        public const uint SafeSceneWaterfallTown = 34u;
        public const uint SafeSceneQinglanTown = SafeSceneWaterfallTown;
        public const string QuietModePrefsKey = "xuanming.city_celebration.quiet_mode";
        public const float DefaultLionParadeSpeed = 6.2f;

        /// <summary>全部 6 档主城庆典规格（春节 3 档在前 + 原 B2-2 三档升级保留）。</summary>
        public static readonly CityCelebrationCatalogEntry[] Catalog =
        {
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemSpringFirecracker, SpiritShopModels.GoodsSpringFirecracker, 10u,
                45u, CityCelebrationKind.Fireworks, 10u, 1u, 1u, 900u, UiTextIds.GAME_CELEBRATION_0001),
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemLionDance, SpiritShopModels.GoodsLionDance, 60u,
                150u, CityCelebrationKind.LionDance, 60u, 2u, 3u, 900u, UiTextIds.GAME_CELEBRATION_0002),
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemGrandFireworks, SpiritShopModels.GoodsGrandFireworks, 300u,
                240u, CityCelebrationKind.GrandFireworks, 300u, 3u, 4u, 1200u, UiTextIds.GAME_CELEBRATION_0003),
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemCityLantern, SpiritShopModels.GoodsCityLantern, 20u,
                90u, CityCelebrationKind.Lantern, 20u, 4u, 2u, 900u, UiTextIds.GAME_SPIRITSHOP_0046),
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemCityFirework, SpiritShopModels.GoodsCityFirework, 50u,
                120u, CityCelebrationKind.Fireworks, 50u, 5u, 1u, 900u, UiTextIds.GAME_SPIRITSHOP_0047),
            new CityCelebrationCatalogEntry(
                SpiritShopModels.ItemCityTeaTable, SpiritShopModels.GoodsCityTeaTable, 60u,
                150u, CityCelebrationKind.TeaTable, 60u, 6u, 2u, 900u, UiTextIds.GAME_SPIRITSHOP_0048),
        };

        public static readonly CityCelebrationMilestone[] FortuneMilestones =
        {
            new CityCelebrationMilestone(10ul, 14u, "chat_bubble_spring_fortune"),
            new CityCelebrationMilestone(100ul, 15u, "share_card_lion_dance"),
            new CityCelebrationMilestone(300ul, 16u, "formation_skin_lantern_fest"),
        };

        /// <summary>归元城主广场与主干道已验证可走闭环巡游航点（来自 navigation.json component=0）。</summary>
        public static readonly (float X, float Z)[] GuiyuanParadeWaypoints =
        {
            (125.0f, 64.0f),
            (150.0f, 64.0f),
            (176.0f, 64.0f),
            (187.5f, 96.0f),
            (155.0f, 96.0f),
        };

        public static bool IsSafeCelebrationScene(uint sceneConfigId)
            => sceneConfigId == SafeSceneGuiyuanCity || sceneConfigId == SafeSceneQinglanTown;

        /// <summary>仅当当前发行渠道允许 IAP 时展示「去百宝阁」购买跳转按钮。</summary>
        public static bool ShouldShowPurchaseEntry(ClientDistributionFlags flags) => flags.IapEnabled;

        public static bool TryFindByItemId(uint itemConfigId, out CityCelebrationCatalogEntry entry)
        {
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (Catalog[i].ItemConfigId == itemConfigId)
                {
                    entry = Catalog[i];
                    return true;
                }
            }
            entry = default;
            return false;
        }

        public static uint ClampBlessingTemplate(uint requestedTemplateId, uint itemConfigId)
        {
            if (requestedTemplateId >= BlessingTemplateMin && requestedTemplateId <= BlessingTemplateMax)
                return requestedTemplateId;
            return TryFindByItemId(itemConfigId, out var entry) ? entry.DefaultBlessingTemplateId : BlessingTemplateMin;
        }

        public static string GetItemDisplayName(uint itemConfigId)
        {
            if (TryFindByItemId(itemConfigId, out var entry))
                return UiText.Get(entry.NameTextId);
            return UiText.Get(UiTextIds.UI_GAMEPLAY_0048);
        }

        public static string GetBlessingText(uint templateId, uint fallbackItemConfigId = 0u)
        {
            uint resolved = ClampBlessingTemplate(templateId, fallbackItemConfigId);
            uint textId = resolved switch
            {
                1u => UiTextIds.GAME_CELEBRATION_0008,
                2u => UiTextIds.GAME_CELEBRATION_0009,
                3u => UiTextIds.GAME_CELEBRATION_0010,
                4u => UiTextIds.GAME_CELEBRATION_0011,
                5u => UiTextIds.GAME_CELEBRATION_0012,
                6u => UiTextIds.GAME_CELEBRATION_0013,
                7u => UiTextIds.GAME_CELEBRATION_0014,
                8u => UiTextIds.GAME_CELEBRATION_0015,
                _ => UiTextIds.GAME_CELEBRATION_0008,
            };
            return UiText.Get(textId);
        }

        public static string GetVisualBuffName(uint visualBuffId) => visualBuffId switch
        {
            1u => UiText.Get(UiTextIds.GAME_CELEBRATION_0004),
            2u => UiText.Get(UiTextIds.GAME_CELEBRATION_0005),
            3u => UiText.Get(UiTextIds.GAME_CELEBRATION_0006),
            4u => UiText.Get(UiTextIds.GAME_CELEBRATION_0007),
            _ => UiText.Get(UiTextIds.GAME_CELEBRATION_0004),
        };

        public static int CountUnlockedMilestones(ulong fortunePoints)
        {
            int count = 0;
            for (int i = 0; i < FortuneMilestones.Length; i++)
            {
                if (fortunePoints >= FortuneMilestones[i].RequiredFortunePoints)
                    count++;
            }
            return count;
        }

        public static ulong NextMilestonePoints(ulong fortunePoints)
        {
            for (int i = 0; i < FortuneMilestones.Length; i++)
            {
                if (fortunePoints < FortuneMilestones[i].RequiredFortunePoints)
                    return FortuneMilestones[i].RequiredFortunePoints;
            }
            return FortuneMilestones[FortuneMilestones.Length - 1].RequiredFortunePoints;
        }

        public static uint CountBagItem(global::BagInfo bag, uint itemConfigId)
        {
            if (bag == null || itemConfigId == 0u || bag.Items == null) return 0u;
            uint total = 0u;
            for (int i = 0; i < bag.Items.Count; i++)
            {
                var item = bag.Items[i];
                if (item != null && item.ConfigId == itemConfigId)
                    total += item.Count;
            }
            return total;
        }

        /// <summary>按已播放秒数在归元城闭环可走航点上做确定性匀速插值，返回醒狮位置与朝向。</summary>
        public static void SampleParadePosition(
            float elapsedSec,
            float speedUnitsPerSec,
            out float x,
            out float z,
            out float dirX,
            out float dirZ)
        {
            int count = GuiyuanParadeWaypoints.Length;
            float totalLen = 0f;
            for (int i = 0; i < count; i++)
            {
                var a = GuiyuanParadeWaypoints[i];
                var b = GuiyuanParadeWaypoints[(i + 1) % count];
                float dx = b.X - a.X;
                float dz = b.Z - a.Z;
                totalLen += (float)Math.Sqrt(dx * dx + dz * dz);
            }
            if (totalLen <= 0.001f)
            {
                x = GuiyuanParadeWaypoints[0].X;
                z = GuiyuanParadeWaypoints[0].Z;
                dirX = 1f;
                dirZ = 0f;
                return;
            }
            float safeSpeed = speedUnitsPerSec > 0.1f ? speedUnitsPerSec : DefaultLionParadeSpeed;
            float dist = (Math.Max(0f, elapsedSec) * safeSpeed) % totalLen;
            for (int i = 0; i < count; i++)
            {
                var a = GuiyuanParadeWaypoints[i];
                var b = GuiyuanParadeWaypoints[(i + 1) % count];
                float dx = b.X - a.X;
                float dz = b.Z - a.Z;
                float segLen = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dist <= segLen || i == count - 1)
                {
                    float t = segLen > 0.001f ? Math.Min(1f, Math.Max(0f, dist / segLen)) : 0f;
                    x = a.X + dx * t;
                    z = a.Z + dz * t;
                    dirX = segLen > 0.001f ? dx / segLen : 1f;
                    dirZ = segLen > 0.001f ? dz / segLen : 0f;
                    return;
                }
                dist -= segLen;
            }
            x = GuiyuanParadeWaypoints[0].X;
            z = GuiyuanParadeWaypoints[0].Z;
            dirX = 1f;
            dirZ = 0f;
        }
    }
}
