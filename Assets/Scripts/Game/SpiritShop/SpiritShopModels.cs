using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MmorpgClient.Net;
using MmorpgClient.Table;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.SpiritShop
{
    /// <summary>
    /// 官方灵石百宝阁 V1 的服务端契约（docs/design/spirit-shop-and-starter-packs-v1.md §2.5）。
    /// 0 表示当前服务端尚未分配该方法；两个消息号均有效且互异时才启用。
    /// </summary>
    public readonly struct SpiritShopMessageIds
    {
        public uint GetInfo { get; }
        public uint BuyGoods { get; }

        public bool IsSupported => GetInfo != 0 && BuyGoods != 0 && GetInfo != BuyGoods;

        public SpiritShopMessageIds(uint getInfo, uint buyGoods)
        {
            GetInfo = getInfo;
            BuyGoods = buyGoods;
        }

        public static SpiritShopMessageIds Generated => new SpiritShopMessageIds(
            MessageIds.GetSpiritShopInfo,
            MessageIds.BuySpiritShopGoods);
    }

    public readonly struct SpiritShopQuoteItem : IEquatable<SpiritShopQuoteItem>
    {
        public uint ItemConfigId { get; }
        public uint ItemCount { get; }
        public bool Bound { get; }

        public SpiritShopQuoteItem(uint itemConfigId, uint itemCount, bool bound)
        {
            ItemConfigId = itemConfigId;
            ItemCount = itemCount;
            Bound = bound;
        }

        public bool Equals(SpiritShopQuoteItem other)
            => ItemConfigId == other.ItemConfigId
                && ItemCount == other.ItemCount
                && Bound == other.Bound;

        public override bool Equals(object obj) => obj is SpiritShopQuoteItem other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(ItemConfigId, ItemCount, Bound);

        public static bool operator ==(SpiritShopQuoteItem left, SpiritShopQuoteItem right) => left.Equals(right);
        public static bool operator !=(SpiritShopQuoteItem left, SpiritShopQuoteItem right) => !left.Equals(right);
    }

    /// <summary>
    /// 购买瞬间向服务端回传的报价快照，用于服务端防热更改价/改内容/换顺序防呆核验（V-3 / V2-2）。
    /// </summary>
    public readonly struct SpiritShopPurchaseQuote : IEquatable<SpiritShopPurchaseQuote>
    {
        private readonly SpiritShopQuoteItem[] _items;

        public uint GoodsId { get; }
        public uint CurrencyType { get; }
        public ulong UnitPrice { get; }
        public uint ChosenItemIndex { get; }
        public IReadOnlyList<SpiritShopQuoteItem> Items => _items ?? Array.Empty<SpiritShopQuoteItem>();
        public bool IsValid => GoodsId != 0 && UnitPrice != 0 && _items != null && _items.Length > 0;

        private SpiritShopPurchaseQuote(uint goodsId, uint currencyType, ulong unitPrice, uint chosenItemIndex,
            SpiritShopQuoteItem[] items)
        {
            GoodsId = goodsId;
            CurrencyType = currencyType;
            UnitPrice = unitPrice;
            ChosenItemIndex = chosenItemIndex;
            _items = items;
        }

        public static SpiritShopPurchaseQuote Of(global::SpiritShopGoodsView goods, uint chosenItemIndex = 0)
        {
            if (goods == null || goods.GoodsId == 0 || goods.UnitPrice == 0 || goods.Items == null || goods.Items.Count == 0)
                return default;
            if (goods.GrantMode == SpiritShopModels.GrantModeChooseOne)
            {
                if (goods.Items.Count < 2 || chosenItemIndex >= (uint)goods.Items.Count) return default;
                var chosen = goods.Items[(int)chosenItemIndex];
                if (chosen == null || chosen.ItemConfigId == 0 || chosen.ItemCount == 0) return default;
                return new SpiritShopPurchaseQuote(goods.GoodsId, goods.CurrencyType, goods.UnitPrice, chosenItemIndex,
                    new[] { new SpiritShopQuoteItem(chosen.ItemConfigId, chosen.ItemCount, chosen.Bound) });
            }
            if (goods.GrantMode != SpiritShopModels.GrantModeAll || chosenItemIndex != 0)
                return default;
            var copied = new SpiritShopQuoteItem[goods.Items.Count];
            for (int i = 0; i < goods.Items.Count; i++)
            {
                var entry = goods.Items[i];
                if (entry == null || entry.ItemConfigId == 0 || entry.ItemCount == 0) return default;
                copied[i] = new SpiritShopQuoteItem(entry.ItemConfigId, entry.ItemCount, entry.Bound);
            }
            return new SpiritShopPurchaseQuote(goods.GoodsId, goods.CurrencyType, goods.UnitPrice, 0u, copied);
        }

        public void WriteExpectedItems(Google.Protobuf.Collections.RepeatedField<global::SpiritShopItemEntry> target)
        {
            if (target == null || _items == null) return;
            for (int i = 0; i < _items.Length; i++)
            {
                target.Add(new global::SpiritShopItemEntry
                {
                    ItemConfigId = _items[i].ItemConfigId,
                    ItemCount = _items[i].ItemCount,
                    Bound = _items[i].Bound,
                });
            }
        }

        public bool Equals(SpiritShopPurchaseQuote other)
        {
            if (GoodsId != other.GoodsId || CurrencyType != other.CurrencyType
                || UnitPrice != other.UnitPrice || ChosenItemIndex != other.ChosenItemIndex)
                return false;
            int leftLen = _items?.Length ?? 0;
            int rightLen = other._items?.Length ?? 0;
            if (leftLen != rightLen) return false;
            for (int i = 0; i < leftLen; i++)
            {
                if (!_items[i].Equals(other._items[i])) return false;
            }
            return true;
        }

        public override bool Equals(object obj) => obj is SpiritShopPurchaseQuote other && Equals(other);

        public override int GetHashCode()
        {
            var hc = new HashCode();
            hc.Add(GoodsId);
            hc.Add(CurrencyType);
            hc.Add(UnitPrice);
            hc.Add(ChosenItemIndex);
            if (_items != null)
            {
                for (int i = 0; i < _items.Length; i++) hc.Add(_items[i]);
            }
            return hc.ToHashCode();
        }

        public static bool operator ==(SpiritShopPurchaseQuote left, SpiritShopPurchaseQuote right) => left.Equals(right);
        public static bool operator !=(SpiritShopPurchaseQuote left, SpiritShopPurchaseQuote right) => !left.Equals(right);
    }

    public enum SpiritShopBuyBlock
    {
        None = 0,
        NotReady = 1,
        InBattle = 2,
        InvalidGoods = 3,
        InvalidCount = 4,
        LimitReached = 5,
        GroupLimitReached = 6,
        SaleEnded = 7,
    }

    /// <summary>
    /// 官方灵石百宝阁纯 C# 展示与校验辅助（零 UnityEngine 依赖，供 UI 与 EditMode 单测复用）。
    /// </summary>
    public static class SpiritShopModels
    {
        public const uint TabStarterPacks = 1;
        public const uint TabAdvancement = 2;
        public const uint TabAppearanceAndConvenience = 3;
        public const uint TabFestival = 4;

        public const uint GrantModeAll = 0;
        public const uint GrantModeChooseOne = 1;

        public const uint CurrencyGold = 0;
        public const uint CurrencyDiamond = 1;
        public const uint CurrencyBindDiamond = 2;

        public const uint GoodsStarterPack60 = 101;
        public const uint GoodsStarterPack180 = 102;
        public const uint GoodsStarterPack300 = 103;
        public const uint GoodsStarGuaranteeCharm = 201;
        public const uint GoodsCelestialInk = 202;
        public const uint GoodsUnsealTalisman = 203;
        public const uint GoodsInheritTalisman = 204;
        public const uint GoodsRefineTalisman60 = 205;
        public const uint GoodsRefineTalisman300 = 206;
        public const uint GoodsRefineStoneSupply60 = 207;
        public const uint GoodsAppearanceCard = 301;
        public const uint GoodsRenameCard = 302;
        public const uint GoodsPetMorphCard = 303;
        public const uint GoodsSkillVfxCard = 304;
        public const uint GoodsShowcaseVoucher = 307;
        public const uint GoodsCityLantern = 308;
        public const uint GoodsCityFirework = 309;
        public const uint GoodsCityTeaTable = 310;
        public const uint GoodsSpringFirecracker = 311;
        public const uint GoodsLionDance = 312;
        public const uint GoodsGrandFireworks = 313;
        public const uint GoodsSpringBundle401 = 401;
        public const uint GoodsSpringChoice402 = 402;

        public const uint ItemCraftMaterial = 3001;
        public const uint ItemRefineStone = 3002;
        public const uint ItemRenameCard = 3401;
        public const uint ItemAppearanceCard = 3402;
        public const uint ItemStarGuaranteeCharm = 3405;
        public const uint ItemCelestialInk = 3408;
        public const uint ItemUnsealTalisman = 3409;
        public const uint ItemInheritTalisman = 3410;
        public const uint ItemPetMorphCard = 3411;
        public const uint ItemSkillVfxCard = 3412;
        public const uint ItemShowcaseVoucher = 3417;
        public const uint ItemCityLantern = 3418;
        public const uint ItemCityFirework = 3419;
        public const uint ItemCityTeaTable = 3420;
        public const uint ItemRefineTalisman = 3421;
        public const uint ItemSpringFirecracker = 3422;
        public const uint ItemLionDance = 3423;
        public const uint ItemGrandFireworks = 3424;

        public static bool IsHighEnhanceGoods(uint goodsId) =>
            goodsId == GoodsRefineTalisman60 || goodsId == GoodsRefineTalisman300 || goodsId == GoodsRefineStoneSupply60;

        public const uint StarterLimitGroupId = 1;
        public const uint MaxBuyPerRequestHardCap = 99;

        public static string TabName(uint tabId) => tabId switch
        {
            TabStarterPacks => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0006),
            TabAdvancement => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0007),
            TabAppearanceAndConvenience => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0008),
            TabFestival => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0009),
            _ => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0010),
        };

        public static bool IsChooseOne(global::SpiritShopGoodsView goods)
            => goods != null && goods.GrantMode == GrantModeChooseOne;

        public static bool HasTabGoods(global::SpiritShopInfo info, uint tabId)
        {
            if (info?.Goods == null || tabId == 0) return false;
            for (int i = 0; i < info.Goods.Count; i++)
            {
                var g = info.Goods[i];
                if (g != null && g.TabId == tabId) return true;
            }
            return false;
        }

        public static bool IsExpired(global::SpiritShopGoodsView goods, ulong serverNowMs)
            => goods != null && goods.EndTimeMs > 0 && serverNowMs > 0 && serverNowMs >= goods.EndTimeMs;

        public static string ComputeDiscountLabel(ulong unitPrice, ulong originalPrice)
        {
            if (originalPrice == 0 || unitPrice == 0 || originalPrice <= unitPrice) return string.Empty;
            double fold = Math.Round((double)unitPrice * 10.0 / originalPrice, 1, MidpointRounding.AwayFromZero);
            fold = Math.Max(0.1, Math.Min(9.9, fold));
            double roundedInt = Math.Round(fold);
            if (Math.Abs(fold - roundedInt) < 0.05)
                return UiText.Format(UiTextIds.GAME_APPEARANCE_0165,((int)roundedInt).ToString(CultureInfo.InvariantCulture));
            return UiText.Format(UiTextIds.GAME_APPEARANCE_0165,fold.ToString("0.0", CultureInfo.InvariantCulture));
        }

        public static string FormatRemainingTime(ulong endTimeMs, ulong serverNowMs)
        {
            if (endTimeMs == 0) return string.Empty;
            if (serverNowMs == 0 || serverNowMs >= endTimeMs) return UiText.Get(UiTextIds.GAME_SPIRITSHOP_0011);
            ulong sec = (endTimeMs - serverNowMs) / 1000UL;
            ulong days = sec / 86400UL;
            ulong hours = (sec % 86400UL) / 3600UL;
            ulong mins = (sec % 3600UL) / 60UL;
            ulong remSec = sec % 60UL;
            if (days > 0) return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0012,days,hours);
            if (hours > 0) return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0013,hours,mins);
            if (mins > 0) return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0014,mins,remSec);
            return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0015,Math.Max(1UL, remSec));
        }

        public static string CurrencyName(uint currencyType) => MmorpgClient.Game.Common.CurrencyLabels.Name(currencyType);

        public static uint EffectiveMaxBuyPerRequest(global::SpiritShopGoodsView goods)
        {
            if (goods == null || goods.MaxBuyPerRequest == 0) return 1;
            return Math.Min(goods.MaxBuyPerRequest, MaxBuyPerRequestHardCap);
        }

        public static uint RemainingGoodsQuota(global::SpiritShopGoodsView goods)
        {
            if (goods == null || goods.LimitCount == 0) return uint.MaxValue;
            return goods.LimitCount > goods.BoughtCount ? goods.LimitCount - goods.BoughtCount : 0;
        }

        public static uint RemainingGroupQuota(global::SpiritShopLimitGroupView group)
        {
            if (group == null) return uint.MaxValue;
            return group.MaxWeight > group.UsedWeight ? group.MaxWeight - group.UsedWeight : 0;
        }

        public static global::SpiritShopLimitGroupView FindLimitGroup(global::SpiritShopInfo info, uint groupId)
        {
            if (info == null || groupId == 0 || info.LimitGroups == null) return null;
            for (int i = 0; i < info.LimitGroups.Count; i++)
            {
                var g = info.LimitGroups[i];
                if (g != null && g.GroupId == groupId) return g;
            }
            return null;
        }

        public static global::SpiritShopGoodsView FindGoods(global::SpiritShopInfo info, uint goodsId)
        {
            if (info == null || goodsId == 0 || info.Goods == null) return null;
            for (int i = 0; i < info.Goods.Count; i++)
            {
                var g = info.Goods[i];
                if (g != null && g.GoodsId == goodsId) return g;
            }
            return null;
        }

        public static List<global::SpiritShopGoodsView> CollectGoodsForTab(
            global::SpiritShopInfo info,
            uint tabId,
            bool highEnhanceUnlocked = true)
        {
            var result = new List<global::SpiritShopGoodsView>();
            if (info?.Goods == null) return result;
            for (int i = 0; i < info.Goods.Count; i++)
            {
                var g = info.Goods[i];
                if (g == null || g.TabId != tabId) continue;
                if (!highEnhanceUnlocked && IsHighEnhanceGoods(g.GoodsId)) continue;
                result.Add(g);
            }
            result.Sort((a, b) =>
            {
                int cmp = a.SortOrder.CompareTo(b.SortOrder);
                return cmp != 0 ? cmp : a.GoodsId.CompareTo(b.GoodsId);
            });
            return result;
        }

        public static uint MaxBuyableCount(global::SpiritShopGoodsView goods, global::SpiritShopLimitGroupView group)
        {
            if (goods == null) return 0;
            uint cap = EffectiveMaxBuyPerRequest(goods);
            if (goods.LimitCount > 0)
                cap = Math.Min(cap, RemainingGoodsQuota(goods));
            if (goods.LimitGroupId > 0 && goods.LimitGroupWeight > 0 && group != null)
            {
                uint remGroup = RemainingGroupQuota(group);
                cap = Math.Min(cap, remGroup / goods.LimitGroupWeight);
            }
            return cap;
        }

        public static SpiritShopBuyBlock EvaluateBuy(
            global::SpiritShopGoodsView goods,
            global::SpiritShopLimitGroupView group,
            uint count,
            bool ready,
            bool inBattle,
            ulong serverNowMs = 0)
        {
            if (!ready) return SpiritShopBuyBlock.NotReady;
            if (inBattle) return SpiritShopBuyBlock.InBattle;
            if (goods == null || goods.GoodsId == 0 || goods.UnitPrice == 0 || goods.Items == null || goods.Items.Count == 0)
                return SpiritShopBuyBlock.InvalidGoods;
            if (IsExpired(goods, serverNowMs))
                return SpiritShopBuyBlock.SaleEnded;
            uint perRequestMax = EffectiveMaxBuyPerRequest(goods);
            if (count == 0 || count > perRequestMax) return SpiritShopBuyBlock.InvalidCount;
            if (goods.LimitCount > 0 && RemainingGoodsQuota(goods) < count)
                return SpiritShopBuyBlock.LimitReached;
            if (goods.LimitGroupId > 0 && group != null)
            {
                ulong needWeight = (ulong)Math.Max(1u, goods.LimitGroupWeight) * count;
                if (needWeight > RemainingGroupQuota(group))
                    return SpiritShopBuyBlock.GroupLimitReached;
            }
            return SpiritShopBuyBlock.None;
        }

        public static string DescribeBlock(SpiritShopBuyBlock block) => block switch
        {
            SpiritShopBuyBlock.NotReady => UiText.Get(UiTextIds.GAME_AFKPASS_0032),
            SpiritShopBuyBlock.InBattle => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0016),
            SpiritShopBuyBlock.InvalidGoods => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0017),
            SpiritShopBuyBlock.InvalidCount => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0018),
            SpiritShopBuyBlock.LimitReached => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0019),
            SpiritShopBuyBlock.GroupLimitReached => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0020),
            SpiritShopBuyBlock.SaleEnded => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0021),
            _ => string.Empty,
        };

        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)spirit_shop_error.KSpiritShopUnavailable => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0022),
            (uint)spirit_shop_error.KSpiritShopGoodsOffShelf => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0017),
            (uint)spirit_shop_error.KSpiritShopPriceChanged => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0023),
            (uint)spirit_shop_error.KSpiritShopInvalidCount => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0018),
            (uint)spirit_shop_error.KSpiritShopLimitReached => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0019),
            (uint)spirit_shop_error.KSpiritShopGroupLimitReached => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0020),
            (uint)spirit_shop_error.KSpiritShopCurrencyNotEnough => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0024),
            (uint)spirit_shop_error.KSpiritShopBagFull => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0025),
            (uint)spirit_shop_error.KSpiritShopFrozen => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0026),
            (uint)spirit_shop_error.KSpiritShopInBattle => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0027),
            (uint)spirit_shop_error.KSpiritShopItemBlocked => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0028),
            (uint)spirit_shop_error.KSpiritShopNotInSaleWindow => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0029),
            (uint)spirit_shop_error.KSpiritShopLevelNotMet => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0030),
            (uint)spirit_shop_error.KSpiritShopInvalidChoice => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0031),
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_AFKPASS_0028),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0032),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0033),
            _ => UiText.Format(UiTextIds.GAME_SPIRITSHOP_0034,tipId),
        };

        public static bool TipMeansStale(uint tipId) =>
            tipId == (uint)spirit_shop_error.KSpiritShopGoodsOffShelf
            || tipId == (uint)spirit_shop_error.KSpiritShopPriceChanged
            || tipId == (uint)spirit_shop_error.KSpiritShopInvalidCount
            || tipId == (uint)spirit_shop_error.KSpiritShopLimitReached
            || tipId == (uint)spirit_shop_error.KSpiritShopGroupLimitReached
            || tipId == (uint)spirit_shop_error.KSpiritShopNotInSaleWindow
            || tipId == (uint)spirit_shop_error.KSpiritShopLevelNotMet
            || tipId == (uint)spirit_shop_error.KSpiritShopInvalidChoice;

        public static string ResolveItemName(uint itemConfigId)
        {
            var row = itemConfigId != 0 ? ItemTableManager.Instance.FindById(itemConfigId) : null;
            if (row != null && !string.IsNullOrWhiteSpace(row.Name)) return row.Name;
            return itemConfigId switch
            {
                ItemCraftMaterial => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0035),
                ItemRefineStone => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0036),
                ItemRenameCard => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0037),
                ItemAppearanceCard => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0038),
                ItemStarGuaranteeCharm => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0039),
                ItemCelestialInk => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0040),
                ItemUnsealTalisman => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0041),
                ItemInheritTalisman => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0042),
                ItemPetMorphCard => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0043),
                ItemSkillVfxCard => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0044),
                ItemShowcaseVoucher => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0045),
                ItemCityLantern => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0046),
                ItemCityFirework => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0047),
                ItemCityTeaTable => UiText.Get(UiTextIds.GAME_SPIRITSHOP_0048),
                ItemSpringFirecracker => UiText.Get(UiTextIds.GAME_CELEBRATION_0001),
                ItemLionDance => UiText.Get(UiTextIds.GAME_CELEBRATION_0002),
                ItemGrandFireworks => UiText.Get(UiTextIds.GAME_CELEBRATION_0003),
                _ => UiText.Format(UiTextIds.GAME_JUBAOZHAI_0031,itemConfigId),
            };
        }

        public static string FormatSingleItem(global::SpiritShopItemEntry item, uint count = 1)
        {
            if (item == null || item.ItemConfigId == 0) return string.Empty;
            uint safeCount = Math.Max(1u, count);
            ulong total = (ulong)item.ItemCount * safeCount;
            string suffix = item.Bound ? UiText.Get(UiTextIds.GAME_SPIRITSHOP_0049) : string.Empty;
            return $"{ResolveItemName(item.ItemConfigId)}×{total.ToString(CultureInfo.InvariantCulture)}{suffix}";
        }

        public static string FormatItemsSummary(global::SpiritShopGoodsView goods, uint count = 1, int chosenIndex = -1)
        {
            if (goods?.Items == null || goods.Items.Count == 0) return string.Empty;
            uint safeCount = Math.Max(1u, count);
            if (IsChooseOne(goods))
            {
                if (chosenIndex >= 0 && chosenIndex < goods.Items.Count)
                    return FormatSingleItem(goods.Items[chosenIndex], safeCount);
                var sbChoice = new StringBuilder(96);
                sbChoice.Append(UiText.Get(UiTextIds.GAME_SPIRITSHOP_0050));
                bool first = true;
                for (int i = 0; i < goods.Items.Count; i++)
                {
                    string part = FormatSingleItem(goods.Items[i], safeCount);
                    if (string.IsNullOrEmpty(part)) continue;
                    if (!first) sbChoice.Append(" / ");
                    sbChoice.Append(part);
                    first = false;
                }
                return sbChoice.ToString();
            }
            var sb = new StringBuilder(64);
            for (int i = 0; i < goods.Items.Count; i++)
            {
                string part = FormatSingleItem(goods.Items[i], safeCount);
                if (string.IsNullOrEmpty(part)) continue;
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(part);
            }
            return sb.ToString();
        }

        public static string LimitLabel(global::SpiritShopGoodsView goods, global::SpiritShopLimitGroupView group)
        {
            if (goods == null) return string.Empty;
            if (goods.LimitGroupId > 0 && group != null)
            {
                string cycle = group.ResetKind == 1 ? UiText.Get(UiTextIds.GAME_SPIRITSHOP_0051) : UiText.Get(UiTextIds.GAME_SPIRITSHOP_0052);
                return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0053,cycle,group.UsedWeight,group.MaxWeight,goods.LimitGroupWeight);
            }
            if (goods.LimitCount > 0)
            {
                string cycle = goods.LimitResetKind == 1 ? UiText.Get(UiTextIds.GAME_SPIRITSHOP_0051) : UiText.Get(UiTextIds.GAME_SPIRITSHOP_0052);
                return UiText.Format(UiTextIds.GAME_SPIRITSHOP_0054,cycle,goods.BoughtCount,goods.LimitCount);
            }
            return UiText.Get(UiTextIds.GAME_SPIRITSHOP_0055) + EffectiveMaxBuyPerRequest(goods) + UiText.Get(UiTextIds.GAME_SPIRITSHOP_0056);
        }

        public static string PurchasedText(global::SpiritShopGoodsView goods, uint count)
        {
            string name = !string.IsNullOrWhiteSpace(goods?.Name) ? goods.Name : UiText.Get(UiTextIds.GAME_SPIRITSHOP_0057);
            return count <= 1 ? UiText.Format(UiTextIds.GAME_SPIRITSHOP_0058,name) : UiText.Format(UiTextIds.GAME_SPIRITSHOP_0059,name,count);
        }
    }
}
