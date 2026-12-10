using System;
using System.Collections.Generic;
using System.Globalization;
using Paymentpb;
using Trade;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Jubaozhai
{
    /// <summary>
    /// 经济防骗与交易金额格式化工具：银两严格使用千分位整数明文显示，禁止“万/亿/K”缩写。
    /// </summary>
    public static class EconomyFormat
    {
        public static string FormatInteger(ulong amount)
            => amount.ToString("#,0", CultureInfo.InvariantCulture);

        public static string FormatSilver(ulong amount)
            => FormatInteger(amount) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0018);

        public static string CurrencyName(uint type)
            => MmorpgClient.Game.Common.CurrencyLabels.Name(type, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0019) + type.ToString(CultureInfo.InvariantCulture));

        public static string FormatCurrency(ulong amount, uint currencyType)
            => FormatInteger(amount) + " " + CurrencyName(currencyType);

        public static string FormatMoney(ulong amount, string currency)
        {
            string code = (currency ?? string.Empty).Trim().ToUpperInvariant();
            switch (code)
            {
                case "CNY":
                    return FormatInteger(amount / 100UL) + "." + (amount % 100UL).ToString("D2", CultureInfo.InvariantCulture) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0020);
                case "USD":
                case "EUR":
                case "HKD":
                case "GBP":
                case "SGD":
                case "TWD":
                    return FormatInteger(amount / 100UL) + "." + (amount % 100UL).ToString("D2", CultureInfo.InvariantCulture) + " " + code;
                case "JPY":
                case "KRW":
                    return FormatInteger(amount) + " " + code;
                case "0":
                case "GOLD":
                    return FormatSilver(amount);
                case "1":
                    return FormatInteger(amount) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0021);
                case "2":
                    return FormatInteger(amount) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0022);
                case "3":
                    return FormatInteger(amount) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0023);
                default:
                    return FormatInteger(amount) + (code.Length == 0 ? string.Empty : " " + code);
            }
        }

        public static string FormatInstanceTag(ulong instanceId)
        {
            if (instanceId == 0UL) return string.Empty;
            string hex = instanceId <= 0xFFFFUL
                ? instanceId.ToString("X4", CultureInfo.InvariantCulture)
                : instanceId.ToString("X", CultureInfo.InvariantCulture);
            return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0024) + hex;
        }

        public static string FormatDateCn(ulong unixMs)
        {
            if (unixMs == 0UL) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0025);
            try
            {
                var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)unixMs).ToOffset(TimeSpan.FromHours(8));
                return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch (ArgumentOutOfRangeException)
            {
                return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0025);
            }
        }
    }

    /// <summary>
    /// 当面交易条款变更差异快照：任一方修改条款或版本变化时，清空本地锁定确认并明文高亮差异。
    /// </summary>
    public sealed class FaceToFaceTradeDiffResult
    {
        public static readonly FaceToFaceTradeDiffResult None = new(false, false, Array.Empty<string>(), string.Empty);

        public bool HasChanges { get; }
        public bool LockCleared { get; }
        public IReadOnlyList<string> DiffLines { get; }
        public string BannerText { get; }

        public FaceToFaceTradeDiffResult(bool hasChanges, bool lockCleared, IReadOnlyList<string> diffLines, string bannerText)
        {
            HasChanges = hasChanges;
            LockCleared = lockCleared;
            DiffLines = diffLines ?? Array.Empty<string>();
            BannerText = bannerText ?? string.Empty;
        }
    }

    public static class FaceToFaceTradeDiffModel
    {
        public static FaceToFaceTradeDiffResult Compare(
            CommerceOrderResponse previous,
            CommerceOrderResponse current,
            ulong viewerPlayerId)
        {
            if (previous?.Order == null || current?.Order == null) return FaceToFaceTradeDiffResult.None;
            if (!string.Equals(previous.Order.OrderId, current.Order.OrderId, StringComparison.Ordinal))
                return FaceToFaceTradeDiffResult.None;

            bool viewerIsSeller = viewerPlayerId != 0UL && current.Order.SellerPlayerId == viewerPlayerId;
            var beforeCounterAssets = viewerIsSeller ? previous.BuyerAssets : previous.SellerAssets;
            var afterCounterAssets = viewerIsSeller ? current.BuyerAssets : current.SellerAssets;
            var beforeCounterItems = viewerIsSeller ? previous.BuyerItemInstances : previous.SellerItemInstances;
            var afterCounterItems = viewerIsSeller ? current.BuyerItemInstances : current.SellerItemInstances;
            var beforeCounterPet = viewerIsSeller ? previous.BuyerPet : previous.SellerPet;
            var afterCounterPet = viewerIsSeller ? current.BuyerPet : current.SellerPet;

            var diffs = new List<string>();
            ulong beforeCurrency = beforeCounterAssets?.CurrencyAmount ?? 0UL;
            ulong afterCurrency = afterCounterAssets?.CurrencyAmount ?? 0UL;
            uint beforeCurrType = beforeCounterAssets?.CurrencyType ?? 0u;
            uint afterCurrType = afterCounterAssets?.CurrencyType ?? 0u;
            if (beforeCurrency != afterCurrency || beforeCurrType != afterCurrType)
            {
                diffs.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0026,EconomyFormat.CurrencyName(afterCurrType))
                    + $"{EconomyFormat.FormatCurrency(beforeCurrency, beforeCurrType)} → "
                    + $"{EconomyFormat.FormatCurrency(afterCurrency, afterCurrType)}");
            }

            string beforeItemsText = DescribeInstances(beforeCounterAssets, beforeCounterItems, beforeCounterPet);
            string afterItemsText = DescribeInstances(afterCounterAssets, afterCounterItems, afterCounterPet);
            if (!string.Equals(beforeItemsText, afterItemsText, StringComparison.Ordinal))
            {
                diffs.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0027,beforeItemsText,afterItemsText));
            }

            bool versionChanged = current.Order.Version > previous.Order.Version;
            bool confirmationChanged = previous.Order.SellerConfirmed != current.Order.SellerConfirmed
                || previous.Order.BuyerConfirmed != current.Order.BuyerConfirmed;
            if (diffs.Count == 0 && !versionChanged && !confirmationChanged)
                return FaceToFaceTradeDiffResult.None;

            if (diffs.Count == 0 && (versionChanged || confirmationChanged))
            {
                diffs.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0028,previous.Order.Version,current.Order.Version));
            }

            return new FaceToFaceTradeDiffResult(
                hasChanges: true,
                lockCleared: true,
                diffLines: diffs,
                bannerText: UiText.Get(UiTextIds.GAME_JUBAOZHAI_0029));
        }

        public static string DescribeOfferItem(TradeOfferInstance item)
        {
            if (item == null) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0030);
            string name = string.IsNullOrWhiteSpace(item.Name) ? UiText.Format(UiTextIds.GAME_JUBAOZHAI_0031,item.ConfigId) : item.Name;
            string levelPart = item.Level > 0 ? $" +{item.Level}" : string.Empty;
            string countPart = item.Count > 1 ? $" × {EconomyFormat.FormatInteger(item.Count)}" : string.Empty;
            string instPart = item.InstanceId != 0UL ? $" ({EconomyFormat.FormatInstanceTag(item.InstanceId)})" : string.Empty;
            return name + levelPart + countPart + instPart;
        }

        public static string DescribeInstances(
            TradeAssetSelection assets,
            IEnumerable<TradeOfferInstance> instances,
            TradeOfferInstance pet)
        {
            var parts = new List<string>();
            var describedConfigs = new HashSet<uint>();
            var describedGuids = new HashSet<ulong>();
            if (instances != null)
            {
                foreach (var inst in instances)
                {
                    if (inst == null) continue;
                    parts.Add(DescribeOfferItem(inst));
                    describedConfigs.Add(inst.ConfigId);
                    if (inst.InstanceId != 0UL) describedGuids.Add(inst.InstanceId);
                }
            }
            if (assets != null)
            {
                foreach (var kv in assets.Items)
                    if (!describedConfigs.Contains(kv.Key))
                        parts.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0032,kv.Key,EconomyFormat.FormatInteger(kv.Value)));
                foreach (var guid in assets.ItemUuids)
                    if (!describedGuids.Contains(guid))
                        parts.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0033,EconomyFormat.FormatInstanceTag(guid)));
            }
            if (pet != null && pet.InstanceId != 0UL)
            {
                string petName = string.IsNullOrWhiteSpace(pet.Name) ? UiText.Format(UiTextIds.GAME_JUBAOZHAI_0034,pet.InstanceId) : pet.Name;
                parts.Add($"{petName} Lv.{pet.Level} ({EconomyFormat.FormatInstanceTag(pet.InstanceId)})");
            }
            else if (assets != null && assets.PetId != 0UL)
            {
                parts.Add(UiText.Format(UiTextIds.GAME_JUBAOZHAI_0035,EconomyFormat.FormatInstanceTag(assets.PetId)));
            }
            return parts.Count == 0 ? UiText.Get(UiTextIds.GAME_BATTLE_0175) : string.Join("、", parts);
        }

        public static string FormatQuotaSummary(GetPlayerTradeQuotaResponse quota)
        {
            if (quota == null)
                return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0036);
            string scope = quota.Mode == "acquaintance_locked"
                ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0037)
                : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0038);
            if (quota.DailyCurrencyLimit == 0UL)
                return UiText.Format(UiTextIds.GAME_JUBAOZHAI_0039,scope);
            return UiText.Format(UiTextIds.GAME_JUBAOZHAI_0040,scope,EconomyFormat.FormatCurrency(quota.DailyCurrencyRemaining, quota.CurrencyType),EconomyFormat.FormatCurrency(quota.DailyCurrencyLimit, quota.CurrencyType));
        }
    }

    public enum SellerCreditAlertMode
    {
        None = 0,
        OfficialTransfer = 1,
        RemoteNewDevice = 2,
    }

    /// <summary>
    /// 卖家店铺信用档案纯数据视图模型：严格基于服务端脱敏下发的 SellerCreditView 映射星级、档位徽标与高危警示。
    /// </summary>
    public sealed class SellerCreditDisplayModel
    {
        public ulong SellerPlayerId { get; }
        public string StarText { get; }
        public string ScoreText { get; }
        public string TierLabel { get; }
        public string TierBadgeKey { get; }
        public string PositiveRateText { get; }
        public string ReviewCountsText { get; }
        public string HolderSinceText { get; }
        public string SummaryLine { get; }
        public string[] StarSliceKeys { get; }
        public SellerCreditAlertMode AlertMode { get; }
        public string AlertBannerText { get; }
        public string AlertDetailText { get; }
        public string AntiWashNote { get; }

        private SellerCreditDisplayModel(
            ulong sellerPlayerId,
            string starText,
            string scoreText,
            string tierLabel,
            string tierBadgeKey,
            string positiveRateText,
            string reviewCountsText,
            string holderSinceText,
            string summaryLine,
            string[] starSliceKeys,
            SellerCreditAlertMode alertMode,
            string alertBannerText,
            string alertDetailText)
        {
            SellerPlayerId = sellerPlayerId;
            StarText = starText;
            ScoreText = scoreText;
            TierLabel = tierLabel;
            TierBadgeKey = tierBadgeKey;
            PositiveRateText = positiveRateText;
            ReviewCountsText = reviewCountsText;
            HolderSinceText = holderSinceText;
            SummaryLine = summaryLine;
            StarSliceKeys = starSliceKeys;
            AlertMode = alertMode;
            AlertBannerText = alertBannerText;
            AlertDetailText = alertDetailText;
            AntiWashNote = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0041);
        }

        public static SellerCreditDisplayModel FromProto(SellerCreditView view)
        {
            if (view == null)
            {
                return new SellerCreditDisplayModel(
                    0UL, "3.0★", UiText.Get(UiTextIds.GAME_JUBAOZHAI_0042), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0043), "badge_tier_standard",
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0044), "0 / 0 / 0", UiText.Get(UiTextIds.GAME_JUBAOZHAI_0025), UiText.Get(UiTextIds.GAME_JUBAOZHAI_0045),
                    ComputeStarSlices(30u), SellerCreditAlertMode.None, string.Empty, string.Empty);
            }

            uint tenths = view.StarRatingTenths == 0u ? 10u : Math.Min(50u, view.StarRatingTenths);
            string starText = (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "★";
            string scoreText = view.CreditScore.ToString(CultureInfo.InvariantCulture) + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0046);
            string tierKey = MapTierBadgeKey(view.RiskTier, view.EnvCreditCleared, view.OwnershipChanged);
            string tierLabel = MapTierLabel(tierKey);

            ulong totalReviews = view.PositiveReviews + view.NeutralReviews + view.NegativeReviews;
            string positiveRate = totalReviews == 0UL
                ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0044)
                : (view.PositiveRateBps / 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";
            string counts = $"{EconomyFormat.FormatInteger(view.PositiveReviews)} / {EconomyFormat.FormatInteger(view.NeutralReviews)} / {EconomyFormat.FormatInteger(view.NegativeReviews)}";
            string holderSince = EconomyFormat.FormatDateCn(view.EpochStartedAtMs > 0UL ? view.EpochStartedAtMs : view.OwnershipChangedAtMs);

            SellerCreditAlertMode alertMode = SellerCreditAlertMode.None;
            string alertBanner = string.Empty;
            string alertDetail = string.Empty;
            if (view.EnvCreditCleared)
            {
                alertMode = SellerCreditAlertMode.RemoteNewDevice;
                alertBanner = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0047);
                alertDetail = UiText.Format(UiTextIds.GAME_JUBAOZHAI_0048,starText,scoreText,tierLabel,view.NegativeReviews,view.ViolationCount)
                    + UiText.Get(UiTextIds.GAME_JUBAOZHAI_0049);
            }
            else if (view.OwnershipChanged)
            {
                alertMode = SellerCreditAlertMode.OfficialTransfer;
                alertBanner = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0050);
                alertDetail = UiText.Format(UiTextIds.GAME_JUBAOZHAI_0051,starText,scoreText,tierLabel,holderSince);
            }

            string summary = $"{starText} / {scoreText} · {tierLabel}";
            return new SellerCreditDisplayModel(
                view.SellerPlayerId, starText, scoreText, tierLabel, tierKey,
                positiveRate, counts, holderSince, summary,
                ComputeStarSlices(tenths), alertMode, alertBanner, alertDetail);
        }

        public static string[] ComputeStarSlices(uint starRatingTenths)
        {
            uint clamped = Math.Min(50u, starRatingTenths);
            var result = new string[5];
            for (int i = 0; i < 5; i++)
            {
                uint fullThreshold = (uint)((i + 1) * 10);
                uint halfThreshold = (uint)(i * 10 + 5);
                if (clamped >= fullThreshold) result[i] = "credit_star_full";
                else if (clamped >= halfThreshold) result[i] = "credit_star_half";
                else result[i] = "credit_star_empty";
            }
            return result;
        }

        private static string MapTierBadgeKey(string riskTier, bool envCleared, bool ownershipChanged)
        {
            if (envCleared) return "badge_tier_restricted";
            string normalized = (riskTier ?? string.Empty).Trim().ToLowerInvariant();
            switch (normalized)
            {
                case "trusted": return "badge_tier_trusted";
                case "restricted": return "badge_tier_restricted";
                case "new_or_transferred":
                case "new_transfer": return "badge_tier_new_transfer";
                case "standard": return "badge_tier_standard";
                default: return ownershipChanged ? "badge_tier_new_transfer" : "badge_tier_standard";
            }
        }

        private static string MapTierLabel(string badgeKey) => badgeKey switch
        {
            "badge_tier_trusted" => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0052),
            "badge_tier_restricted" => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0053),
            "badge_tier_new_transfer" => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0054),
            _ => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0043),
        };
    }

    /// <summary>
    /// 银两集市近 7 日真实成交 p50 与官方指定买家分层公示规则纯数据模型。
    /// </summary>
    public sealed class MarketP50DisplayModel
    {
        public const uint MinValidSamples = 10u;
        public const ulong QuickNoticeMaxFen = 5000UL;

        public bool HideReferenceCurve { get; }
        public string Headline { get; }
        public string SampleText { get; }
        public string SubNotice { get; }

        public MarketP50DisplayModel(bool hideReferenceCurve, string headline, string sampleText, string subNotice)
        {
            HideReferenceCurve = hideReferenceCurve;
            Headline = headline;
            SampleText = sampleText;
            SubNotice = subNotice;
        }

        public static MarketP50DisplayModel FromProto(GetMarketReferencePriceResponse p50)
        {
            if (p50 == null)
            {
                return new MarketP50DisplayModel(
                    true,
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0055),
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0056),
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0057));
            }

            uint windowDays = p50.WindowDays == 0u ? 7u : p50.WindowDays;
            bool insufficient = p50.InsufficientSample || p50.SampleCount < MinValidSamples || p50.MedianUnitPrice == 0UL;
            if (insufficient)
            {
                return new MarketP50DisplayModel(
                    true,
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0058),
                    UiText.Format(UiTextIds.GAME_JUBAOZHAI_0059,windowDays,EconomyFormat.FormatInteger(p50.SampleCount)),
                    UiText.Get(UiTextIds.GAME_JUBAOZHAI_0060));
            }

            return new MarketP50DisplayModel(
                false,
                UiText.Format(UiTextIds.GAME_JUBAOZHAI_0061,windowDays,EconomyFormat.FormatCurrency(p50.MedianUnitPrice, p50.CurrencyType)),
                UiText.Format(UiTextIds.GAME_JUBAOZHAI_0062,EconomyFormat.FormatInteger(p50.SampleCount)),
                UiText.Get(UiTextIds.GAME_JUBAOZHAI_0063));
        }

        public static string DescribeNoticeTier(bool isUniqueValuable, ulong rmbPriceFen = 0UL)
        {
            if (!isUniqueValuable && rmbPriceFen <= QuickNoticeMaxFen)
                return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0064);
            return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0065);
        }
    }

    /// <summary>
    /// 装备混用绑定材料时的防手滑「长按 2 秒确认绑定」纯 C# 计时状态机（无 Unity 依赖，可单测）。
    /// </summary>
    public sealed class HoldToConfirmTimer
    {
        public const float DefaultRequiredSeconds = 2.0f;

        public float RequiredSeconds { get; }
        public float ElapsedSeconds { get; private set; }
        public bool IsHolding { get; private set; }
        public bool Completed { get; private set; }
        public float Progress => RequiredSeconds <= 0f ? 1f : Math.Min(1f, Math.Max(0f, ElapsedSeconds / RequiredSeconds));

        public HoldToConfirmTimer(float requiredSeconds = DefaultRequiredSeconds)
        {
            RequiredSeconds = requiredSeconds > 0.05f ? requiredSeconds : DefaultRequiredSeconds;
        }

        public void BeginHold()
        {
            if (Completed) return;
            IsHolding = true;
        }

        public bool Advance(float deltaSeconds)
        {
            if (!IsHolding || Completed) return false;
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f) return false;
            ElapsedSeconds += deltaSeconds;
            if (ElapsedSeconds >= RequiredSeconds)
            {
                ElapsedSeconds = RequiredSeconds;
                IsHolding = false;
                Completed = true;
                return true;
            }
            return false;
        }

        public void CancelHold()
        {
            IsHolding = false;
            if (!Completed) ElapsedSeconds = 0f;
        }

        public void Reset()
        {
            IsHolding = false;
            Completed = false;
            ElapsedSeconds = 0f;
        }
    }

    public enum OfficialShopTab
    {
        LightCard = 0,
        PermanentWardrobe = 1,
        ArtisanSupport = 2,
        CatchupBundle = 3,
    }

    /// <summary>
    /// 官方 7:3 小额直售商城分栏与合规规则模型（iOS IAP 隔离，商城陈列页严禁微信/支付宝/扫码外链图标）。
    /// </summary>
    public static class OfficialShopCatalogModel
    {
        private static readonly UiLocalizationCache<string[]> __TabTitlesLocCache = new UiLocalizationCache<string[]>(() => new string[] {
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0066),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0067),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0068),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0069),
        });
        public static string[] TabTitles => __TabTitlesLocCache.Value;

        private static readonly Dictionary<ulong, OfficialShopTab> SkuTabById = new Dictionary<ulong, OfficialShopTab>();

        /// <summary>按稳定 SKU ID 注册商城分栏映射（优先级高于标题兜底）。</summary>
        public static void RegisterSkuTab(ulong skuId, OfficialShopTab tab)
        {
            if (skuId != 0UL) SkuTabById[skuId] = tab;
        }

        public static void ClearRegisteredSkuTabs() => SkuTabById.Clear();

        public static OfficialShopTab ClassifySku(OfficialSkuView sku)
        {
            if (sku == null) return OfficialShopTab.ArtisanSupport;
            if (sku.SkuId != 0UL && SkuTabById.TryGetValue(sku.SkuId, out var mapped))
                return mapped;
            // shortcut: OfficialSkuView proto 暂未下发 category/sku_type/item_id 字段，此处按语言无关关键词兜底；待服务端补齐字段后改纯枚举判定。
            string title = (sku.Title ?? string.Empty).Trim();
            if (ContainsAnyIgnoreCase(title, "轻享卡", "月卡", "挂机卡", "light card", "monthly card", "afk card"))
                return OfficialShopTab.LightCard;
            if (ContainsAnyIgnoreCase(title, "外观", "衣柜", "时装", "形象", "wardrobe", "appearance", "costume", "outfit", "skin"))
                return OfficialShopTab.PermanentWardrobe;
            if (ContainsAnyIgnoreCase(title, "追赶", "礼匣", "首套", "catch-up", "catchup", "bundle", "starter"))
                return OfficialShopTab.CatchupBundle;
            return OfficialShopTab.ArtisanSupport;
        }

        private static bool ContainsAnyIgnoreCase(string text, params string[] tokens)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < tokens.Length; i++)
                if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>
        /// 商城商品展示卡片严格禁止绘出微信/支付宝/扫码等外链支付图标；具体支付渠道仅在订单付款阶段按平台安全拉起。
        /// </summary>
        public static bool AllowThirdPartyPaymentIconsInShop(PayClientPlatform platform) => false;

        /// <summary>iOS 端只允许展示与拉起 App Store IAP。</summary>
        public static bool IsChannelAllowedOnPlatform(PayChannel channel, PayClientPlatform platform)
        {
            if (platform == PayClientPlatform.IosApp)
                return channel == PayChannel.Apple;
            return channel != PayChannel.Unspecified;
        }

        public static string PlatformPurchaseComplianceNote(PayClientPlatform platform)
        {
            return platform == PayClientPlatform.IosApp
                ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0080)
                : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0081);
        }
    }

    public enum RmbConsignmentSubTab
    {
        All = 0,
        PublicNotice = 1,
        DesignatedOnly = 2,
        Publish = 3,
        Income = 4,
    }

    public readonly struct RmbIncomeSummary
    {
        public readonly ulong WithdrawableFen;
        public readonly ulong ReservedFen;
        public readonly ulong DisputeFrozenFen;
        public readonly string FirstDisputeCaseId;

        public RmbIncomeSummary(ulong withdrawableFen, ulong reservedFen, ulong disputeFrozenFen, string firstDisputeCaseId)
        {
            WithdrawableFen = withdrawableFen;
            ReservedFen = reservedFen;
            DisputeFrozenFen = disputeFrozenFen;
            FirstDisputeCaseId = firstDisputeCaseId ?? string.Empty;
        }
    }

    /// <summary>珍宝阁(RMB)寄售筛选与卖家收益汇总纯 C# 推导模型（与 EconomyTradeV2 预览 01/02 对齐，零 Unity 依赖）。</summary>
    public static class RmbConsignmentViewModel
    {
        private static readonly UiLocalizationCache<string[]> __SubTabTitlesLocCache = new UiLocalizationCache<string[]>(() => new string[] {
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0082),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0083),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0084),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0085),
            UiText.Get(UiTextIds.GAME_JUBAOZHAI_0086),
        });
        public static string[] SubTabTitles => __SubTabTitlesLocCache.Value;

        public static bool IsUniqueValuable(RmbConsignmentView item)
        {
            if (item == null) return false;
            return string.Equals(item.AssetKind, "CHARACTER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.AssetKind, "PET", StringComparison.OrdinalIgnoreCase)
                || item.PriceFen > MarketP50DisplayModel.QuickNoticeMaxFen;
        }

        public static bool IsInNoticePhase(RmbConsignmentView item)
        {
            if (item == null) return false;
            string phase = item.Phase ?? string.Empty;
            string state = item.State ?? string.Empty;
            return phase.IndexOf("NOTICE", StringComparison.OrdinalIgnoreCase) >= 0
                || state.IndexOf("NOTICE", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static List<RmbConsignmentView> FilterListings(IReadOnlyList<RmbConsignmentView> source, RmbConsignmentSubTab tab)
        {
            var result = new List<RmbConsignmentView>();
            if (source == null) return result;
            for (int i = 0; i < source.Count; i++)
            {
                var item = source[i];
                if (item == null) continue;
                if (tab == RmbConsignmentSubTab.PublicNotice && !IsInNoticePhase(item)) continue;
                if (tab == RmbConsignmentSubTab.DesignatedOnly && !item.DesignatedOnly) continue;
                result.Add(item);
            }
            return result;
        }

        public static RmbIncomeSummary SummarizeIncomes(IReadOnlyList<RmbSellerIncome> incomes)
        {
            ulong withdrawable = 0UL;
            ulong reserved = 0UL;
            ulong frozen = 0UL;
            string firstCase = string.Empty;
            if (incomes != null)
            {
                for (int i = 0; i < incomes.Count; i++)
                {
                    var inc = incomes[i];
                    if (inc == null) continue;
                    reserved += inc.ReservedFen;
                    frozen += inc.DisputeFrozenFen;
                    if (inc.DisputeFrozenFen > 0UL && string.IsNullOrEmpty(firstCase))
                        firstCase = inc.DisputeCaseId ?? string.Empty;
                    ulong unavailable = inc.PaidFen + inc.ReservedFen + inc.DisputeFrozenFen;
                    if (inc.NetFen > unavailable) withdrawable += inc.NetFen - unavailable;
                }
            }
            return new RmbIncomeSummary(withdrawable, reserved, frozen, firstCase);
        }

        public static string FormatIncomeRowStatus(RmbSellerIncome inc)
        {
            if (inc == null) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0087);
            if (inc.DisputeFrozenFen > 0UL) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0088);
            if (inc.ReservedFen > 0UL) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0089);
            ulong unavailable = inc.PaidFen + inc.ReservedFen + inc.DisputeFrozenFen;
            return inc.NetFen > unavailable ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0090) : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0091);
        }
    }

    /// <summary>
    /// 交易界面上服务端状态码到本地化文案 ID 的对应（码表见 docs/design/jubaozhai-rmb-consignment-plan.md §3.13）。
    /// 这些 state / phase 都是机器码，界面只显示查表后的文案；不认识的码一律显示「处理中」，不把原码露给玩家。
    /// </summary>
    public static class TradeStatusText
    {
        public const uint UnknownTextId = UiTextIds.GAME_JUBAOZHAI_0239;

        // 人民币寄售。商城视图：state 为 LISTED / LOCKED / SOLD / RETURNING / RETURNED / MANUAL / FORFEITED，
        // LISTED 时 phase 为 PUBLIC_NOTICE / ON_SALE / ENDED，其余 phase = state。
        // trade 本地视图（商城还没有这条寄售时）：state 为 ESCROWING / CANCEL_PENDING / RETURNED / SOLD / MANUAL，phase 是合同阶段；
        // 撤单受理回包两个字段都是 CANCEL_PENDING。
        private static readonly Dictionary<string, uint> RmbConsignmentTextIds = new Dictionary<string, uint>(StringComparer.Ordinal)
        {
            ["PUBLIC_NOTICE"] = UiTextIds.GAME_JUBAOZHAI_0225,
            ["ON_SALE"] = UiTextIds.GAME_JUBAOZHAI_0226,
            ["ENDED"] = UiTextIds.GAME_JUBAOZHAI_0227,
            ["LOCKED"] = UiTextIds.GAME_JUBAOZHAI_0228,
            ["SOLD"] = UiTextIds.GAME_JUBAOZHAI_0229,
            ["RETURNING"] = UiTextIds.GAME_JUBAOZHAI_0230,
            ["RETURNED"] = UiTextIds.GAME_JUBAOZHAI_0231,
            ["MANUAL"] = UiTextIds.GAME_JUBAOZHAI_0232,
            ["FORFEITED"] = UiTextIds.GAME_JUBAOZHAI_0233,
            ["CANCEL_PENDING"] = UiTextIds.GAME_JUBAOZHAI_0234,
            ["rmb_escrow"] = UiTextIds.GAME_JUBAOZHAI_0243,
            ["rmb_freezing"] = UiTextIds.GAME_JUBAOZHAI_0243,
            ["rmb_ready"] = UiTextIds.GAME_JUBAOZHAI_0235,
            ["rmb_registering"] = UiTextIds.GAME_JUBAOZHAI_0235,
            ["rmb_listed"] = UiTextIds.GAME_JUBAOZHAI_0236,
            ["rmb_delivery"] = UiTextIds.GAME_JUBAOZHAI_0237,
            ["rmb_delivered"] = UiTextIds.GAME_JUBAOZHAI_0229,
            ["rmb_refund"] = UiTextIds.GAME_JUBAOZHAI_0238,
            ["rmb_return"] = UiTextIds.GAME_JUBAOZHAI_0230,
            ["rmb_returned"] = UiTextIds.GAME_JUBAOZHAI_0231,
            ["manual"] = UiTextIds.GAME_JUBAOZHAI_0232,
        };

        private static readonly Dictionary<string, uint> RmbWithdrawalTextIds = new Dictionary<string, uint>(StringComparer.Ordinal)
        {
            ["REQUESTED"] = UiTextIds.GAME_JUBAOZHAI_0240,
            ["PAID"] = UiTextIds.GAME_JUBAOZHAI_0241,
            ["FAILED"] = UiTextIds.GAME_JUBAOZHAI_0242,
        };

        // 材料市场挂单（合同 kind 4 母单）与竞拍拍品（kind 5）的 state 就是合同阶段名；done 的结局见 ContractTextId。
        private static readonly Dictionary<string, uint> ContractStageTextIds = new Dictionary<string, uint>(StringComparer.Ordinal)
        {
            ["escrow"] = UiTextIds.GAME_JUBAOZHAI_0243,
            ["market_open"] = UiTextIds.GAME_JUBAOZHAI_0244,
            ["lot_open"] = UiTextIds.GAME_JUBAOZHAI_0245,
            ["market_wait"] = UiTextIds.GAME_JUBAOZHAI_0246,
            ["deliver"] = UiTextIds.GAME_JUBAOZHAI_0237,
            ["return"] = UiTextIds.GAME_JUBAOZHAI_0230,
            ["done"] = UiTextIds.GAME_JUBAOZHAI_0247,
            ["manual"] = UiTextIds.GAME_JUBAOZHAI_0232,
        };

        /// <summary>
        /// LISTED（商城）与 ESCROWING（trade 本地视图）只说明还在流程里，由 phase 细分；其余 state 本身就是结论，优先于 phase：
        /// 撤单受理后合同阶段可能还停在 rmb_registering 等旧阶段，这时应显示「撤回中」。
        /// </summary>
        public static uint RmbConsignmentTextId(RmbConsignmentView item)
        {
            if (item == null) return UnknownTextId;
            string code = item.State == "LISTED" || item.State == "ESCROWING" ? item.Phase : item.State;
            return Lookup(RmbConsignmentTextIds, code);
        }

        public static uint RmbWithdrawalTextId(string state) => Lookup(RmbWithdrawalTextIds, state);

        /// <summary>竞拍拍品：done 时售出显示「已售出」，没卖出或整单退回显示「已退回」。</summary>
        public static uint AuctionLotTextId(AuctionLotView lot)
            => lot == null ? UnknownTextId : ContractTextId(lot.State, lot.OrderState, UiTextIds.GAME_JUBAOZHAI_0229);

        /// <summary>材料市场挂单：done 时全部成交显示「已成交」，撤单后余量退回显示「已退回」（已成交数量另行显示）。</summary>
        public static uint MarketOrderTextId(MarketOrderView order)
            => order == null ? UnknownTextId : ContractTextId(order.State, order.OrderState, UiTextIds.GAME_JUBAOZHAI_0248);

        // done 既可能成交也可能退回，由合同订单状态区分，不看最高出价人（人工作废拍卖后出价人还在，拍品却已退回）。
        // 没带 order_state 时（Java 版补上之前）显示中性的「已结束」。
        private static uint ContractTextId(string stage, CommerceOrderState orderState, uint settledTextId)
        {
            if (stage == "done" && orderState == CommerceOrderState.Settled) return settledTextId;
            if (stage == "done" && orderState == CommerceOrderState.Cancelled) return UiTextIds.GAME_JUBAOZHAI_0231;
            return Lookup(ContractStageTextIds, stage);
        }

        private static uint Lookup(Dictionary<string, uint> table, string code)
            => code != null && table.TryGetValue(code, out uint id) ? id : UnknownTextId;
    }

    public readonly struct MarketWishlistAlert
    {
        public readonly bool HasTarget;
        public readonly ulong TargetPrice;
        public readonly bool HasValidP50;
        public readonly ulong CurrentP50;
        public readonly bool BelowOrAtTarget;

        public MarketWishlistAlert(bool hasTarget, ulong targetPrice, bool hasValidP50, ulong currentP50, bool belowOrAtTarget)
        {
            HasTarget = hasTarget;
            TargetPrice = targetPrice;
            HasValidP50 = hasValidP50;
            CurrentP50 = currentP50;
            BelowOrAtTarget = belowOrAtTarget;
        }
    }

    /// <summary>集市心愿单与到价飞鸽提醒纯 C# 模型：仅在服务端近 7 日 p50 样本充足（≥10 笔）且 ≤ 目标价时触发到价提醒。</summary>
    public sealed class MarketWishlistModel
    {
        private readonly Dictionary<string, ulong> _targets = new Dictionary<string, ulong>(StringComparer.Ordinal);

        public static string KeyOf(uint itemConfigId, uint currencyType)
            => itemConfigId.ToString(CultureInfo.InvariantCulture) + ":" + currencyType.ToString(CultureInfo.InvariantCulture);

        public void SetTarget(uint itemConfigId, uint currencyType, ulong targetPrice)
        {
            string key = KeyOf(itemConfigId, currencyType);
            if (itemConfigId == 0u || targetPrice == 0UL) _targets.Remove(key);
            else _targets[key] = targetPrice;
        }

        public void RemoveTarget(uint itemConfigId, uint currencyType) => _targets.Remove(KeyOf(itemConfigId, currencyType));

        public void Clear() => _targets.Clear();

        public bool TryGetTarget(uint itemConfigId, uint currencyType, out ulong targetPrice)
            => _targets.TryGetValue(KeyOf(itemConfigId, currencyType), out targetPrice);

        public MarketWishlistAlert Evaluate(uint itemConfigId, uint currencyType, GetMarketReferencePriceResponse p50)
        {
            bool hasTarget = TryGetTarget(itemConfigId, currencyType, out ulong target);
            bool validP50 = p50 != null && !p50.InsufficientSample
                && p50.SampleCount >= MarketP50DisplayModel.MinValidSamples && p50.MedianUnitPrice > 0UL;
            ulong median = validP50 ? p50.MedianUnitPrice : 0UL;
            bool hit = hasTarget && validP50 && median <= target;
            return new MarketWishlistAlert(hasTarget, target, validP50, median, hit);
        }

        public string Serialize()
        {
            if (_targets.Count == 0) return string.Empty;
            var parts = new List<string>(_targets.Count);
            foreach (var kv in _targets)
                parts.Add(kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture));
            return string.Join(";", parts);
        }

        public void LoadSerialized(string raw)
        {
            _targets.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            var parts = raw.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0 || eq >= parts[i].Length - 1) continue;
                string key = parts[i].Substring(0, eq).Trim();
                if (ulong.TryParse(parts[i].Substring(eq + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong price) && price > 0UL)
                    _targets[key] = price;
            }
        }
    }

    public enum PaymentCashierBadgeKind
    {
        None = 0,
        Waiting = 1,
        Settled = 2,
        Revoked = 3,
    }

    /// <summary>官方直售商城与订单支付收银台纯 C# 推导模型（零 Unity 依赖，严禁以本地轮询窗代替服务端订单截止时间）。</summary>
    public static class PaymentCashierViewModel
    {
        /// <summary>pay_countdown_fill.png 左右九宫角帽总和 16+16=32px；宽度小于此阈值时须隐藏填充，避免角帽挤压。</summary>
        public const float CountdownMinVisibleWidthPx = 32f;

        public static PaymentCashierBadgeKind ResolveBadge(CommerceOrderState state, bool paymentWatching)
        {
            if (state == CommerceOrderState.Delivered || state == CommerceOrderState.Settled)
                return PaymentCashierBadgeKind.Settled;
            if (state == CommerceOrderState.Reversing || state == CommerceOrderState.Reversed
                || state == CommerceOrderState.Refunded || state == CommerceOrderState.Manual
                || state == CommerceOrderState.Cancelled)
                return PaymentCashierBadgeKind.Revoked;
            if (paymentWatching
                || state == CommerceOrderState.AwaitingPayment
                || state == CommerceOrderState.WaitingConfirmation
                || state == CommerceOrderState.Escrowing
                || state == CommerceOrderState.Delivering
                || state == CommerceOrderState.CancelPending
                || state == CommerceOrderState.RefundPending)
                return PaymentCashierBadgeKind.Waiting;
            return PaymentCashierBadgeKind.None;
        }

        public static string BadgeSliceKey(PaymentCashierBadgeKind kind) => kind switch
        {
            PaymentCashierBadgeKind.Waiting => "badge_pay_waiting",
            PaymentCashierBadgeKind.Settled => "badge_pay_settled",
            PaymentCashierBadgeKind.Revoked => "badge_pay_revoked",
            _ => string.Empty,
        };

        public static string ResolveBadgeSliceKey(CommerceOrderState state, bool paymentWatching)
            => BadgeSliceKey(ResolveBadge(state, paymentWatching));

        public static float ComputeCountdownFillWidth(
            float trackWidthPx,
            ulong remainingMs,
            ulong totalWindowMs,
            float minVisibleWidthPx = CountdownMinVisibleWidthPx)
        {
            if (trackWidthPx <= 0f || minVisibleWidthPx <= 0f || trackWidthPx < minVisibleWidthPx
                || totalWindowMs == 0UL || remainingMs == 0UL)
                return 0f;
            double ratio = remainingMs >= totalWindowMs ? 1d : (double)remainingMs / (double)totalWindowMs;
            float width = (float)(trackWidthPx * ratio);
            return width < minVisibleWidthPx ? 0f : width;
        }

        public static string FormatCountdownText(ulong remainingMs)
        {
            if (remainingMs == 0UL) return UiText.Get(UiTextIds.GAME_JUBAOZHAI_0092);
            ulong totalSeconds = (remainingMs + 999UL) / 1000UL;
            ulong hours = totalSeconds / 3600UL;
            ulong minutes = (totalSeconds % 3600UL) / 60UL;
            ulong seconds = totalSeconds % 60UL;
            if (hours > 0UL)
                return UiText.Format(UiTextIds.GAME_JUBAOZHAI_0093,hours,minutes,seconds);
            return UiText.Format(UiTextIds.GAME_JUBAOZHAI_0094,minutes,seconds);
        }

        private static readonly HashSet<ulong> UnsealTalismanSkuIds = new HashSet<ulong>();

        /// <summary>按稳定 SKU ID 注册解封剥离符商品（优先级高于标题兜底）。</summary>
        public static void RegisterUnsealTalismanSkuId(ulong skuId)
        {
            if (skuId != 0UL) UnsealTalismanSkuIds.Add(skuId);
        }

        public static void ClearUnsealTalismanSkuIds() => UnsealTalismanSkuIds.Clear();

        public static bool IsUnsealTalismanSku(OfficialSkuView sku)
        {
            if (sku == null) return false;
            if (sku.SkuId != 0UL && UnsealTalismanSkuIds.Contains(sku.SkuId))
                return true;
            // shortcut: OfficialSkuView proto 暂未下发 item_config_id/sku_type 字段，此处按语言无关关键词兜底；待服务端补齐字段后改纯 ID/类型判定。
            string title = sku.Title ?? string.Empty;
            return title.IndexOf("解封", StringComparison.OrdinalIgnoreCase) >= 0
                || title.IndexOf("剥离", StringComparison.OrdinalIgnoreCase) >= 0
                || title.IndexOf("unseal", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsSkuRowHighlighted(OfficialSkuView sku, ulong selectedSkuId, int rowIndex)
        {
            if (sku == null) return false;
            if (selectedSkuId != 0UL) return sku.SkuId == selectedSkuId;
            return rowIndex == 0 && sku.Available > 0UL;
        }
    }
}
