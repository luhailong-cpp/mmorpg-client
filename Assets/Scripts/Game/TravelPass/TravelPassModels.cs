using System;
using System.Globalization;
using System.Text;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.TravelPass
{
    /// <summary>
    /// 游历手记服务端 RPC 消息号契约（由 SceneActivityClientPlayerRpc 自动生成，零手工维护）。
    /// </summary>
    public readonly struct TravelPassMessageIds
    {
        public uint GetState { get; }
        public uint UnlockPremium { get; }
        public uint ClaimReward { get; }
        public uint EquipCosmetic { get; }
        public uint SelectActive { get; }

        public bool IsSupported =>
            GetState != 0 && UnlockPremium != 0 && ClaimReward != 0 && EquipCosmetic != 0
            && GetState != UnlockPremium && GetState != ClaimReward && GetState != EquipCosmetic
            && UnlockPremium != ClaimReward && UnlockPremium != EquipCosmetic && ClaimReward != EquipCosmetic;

        public bool SupportsSelectActive => IsSupported && SelectActive != 0;

        public TravelPassMessageIds(uint getState, uint unlockPremium, uint claimReward, uint equipCosmetic, uint selectActive = 0)
        {
            GetState = getState;
            UnlockPremium = unlockPremium;
            ClaimReward = claimReward;
            EquipCosmetic = equipCosmetic;
            SelectActive = selectActive;
        }

        public static TravelPassMessageIds Generated => new TravelPassMessageIds(
            SceneActivityClientPlayerRpc.GetTravelPassStateMessageId,
            SceneActivityClientPlayerRpc.UnlockTravelPassPremiumMessageId,
            SceneActivityClientPlayerRpc.ClaimTravelPassRewardMessageId,
            SceneActivityClientPlayerRpc.EquipTravelPassCosmeticMessageId,
            SceneActivityClientPlayerRpc.SelectActiveTravelPassMessageId);
    }

    /// <summary>
    /// 解锁典藏轨瞬间回传给服务端的价格/版本快照，用于服务端防热更改价防呆核验。
    /// </summary>
    public readonly struct TravelPassUnlockQuote : IEquatable<TravelPassUnlockQuote>
    {
        public uint PassId { get; }
        public uint CurrencyType { get; }
        public ulong Price { get; }
        public uint ConfigRevision { get; }

        public bool IsValid => PassId != 0 && Price != 0;

        public TravelPassUnlockQuote(uint passId, uint currencyType, ulong price, uint configRevision)
        {
            PassId = passId;
            CurrencyType = currencyType;
            Price = price;
            ConfigRevision = configRevision;
        }

        public static TravelPassUnlockQuote Of(global::TravelPassSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.Available || snapshot.PassId == 0 || snapshot.PremiumPrice == 0)
                return default;
            return new TravelPassUnlockQuote(
                snapshot.PassId,
                snapshot.PremiumCurrencyType,
                snapshot.PremiumPrice,
                snapshot.ConfigRevision);
        }

        public bool Equals(TravelPassUnlockQuote other)
            => PassId == other.PassId
                && CurrencyType == other.CurrencyType
                && Price == other.Price
                && ConfigRevision == other.ConfigRevision;

        public override bool Equals(object obj) => obj is TravelPassUnlockQuote other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(PassId, CurrencyType, Price, ConfigRevision);

        public static bool operator ==(TravelPassUnlockQuote left, TravelPassUnlockQuote right) => left.Equals(right);
        public static bool operator !=(TravelPassUnlockQuote left, TravelPassUnlockQuote right) => !left.Equals(right);
    }

    /// <summary>
    /// 青云游历手记纯 C# 展示与校验辅助（零 UnityEngine 依赖，供 UI 与 EditMode 单测复用）。
    /// </summary>
    public static class TravelPassModels
    {
        public const uint ActivityIdTravelPass = 900001;
        public const uint ActivityIdAppearanceShowcase = 900002;
        public const uint ActivityIdSpiritShopShowcase = 900003;

        public const uint CurrencyDiamond = 1;

        public const uint CosmeticSlotFrame = 1;
        public const uint CosmeticSlotTitle = 2;

        public const string FramePrefix = "frame_";
        public const string TitlePrefix = "title_";

        public static bool HasClaimable(global::TravelPassSnapshot snapshot)
            => TotalBookshelfClaimable(snapshot) > 0;

        public static uint TotalClaimable(global::TravelPassSnapshot snapshot)
            => snapshot == null || !snapshot.Available ? 0u : snapshot.ClaimableFreeCount + snapshot.ClaimablePremiumCount;

        public static uint TotalBookshelfClaimable(global::TravelPassSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.Available) return 0u;
            uint sum = 0u;
            for (int i = 0; i < snapshot.Bookshelf.Count; ++i)
                sum += snapshot.Bookshelf[i].ClaimableCount;
            return sum > 0u ? sum : TotalClaimable(snapshot);
        }

        public static bool HasOwnedCosmetic(global::TravelPassSnapshot snapshot, string cosmeticKey)
        {
            if (snapshot == null || string.IsNullOrEmpty(cosmeticKey)) return false;
            var owned = snapshot.UnlockedCosmeticKeys;
            for (int i = 0; i < owned.Count; ++i)
            {
                if (string.Equals(owned[i], cosmeticKey, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static uint SlotOfCosmetic(string cosmeticKey)
        {
            if (string.IsNullOrEmpty(cosmeticKey)) return 0u;
            if (cosmeticKey.StartsWith(FramePrefix, StringComparison.Ordinal)) return CosmeticSlotFrame;
            if (cosmeticKey.StartsWith(TitlePrefix, StringComparison.Ordinal)) return CosmeticSlotTitle;
            return 0u;
        }

        public static string ResolveCosmeticName(global::TravelPassSnapshot snapshot, string cosmeticKey)
        {
            if (string.IsNullOrEmpty(cosmeticKey)) return UiText.Get(UiTextIds.GAME_TRAVELPASS_0020);
            if (snapshot != null)
            {
                for (int i = 0; i < snapshot.Tiers.Count; ++i)
                {
                    var tier = snapshot.Tiers[i];
                    if (string.Equals(tier.FreeCosmeticKey, cosmeticKey, StringComparison.Ordinal)
                        && !string.IsNullOrWhiteSpace(tier.FreeCosmeticName))
                        return tier.FreeCosmeticName;
                    if (string.Equals(tier.PremiumCosmeticKey, cosmeticKey, StringComparison.Ordinal)
                        && !string.IsNullOrWhiteSpace(tier.PremiumCosmeticName))
                        return tier.PremiumCosmeticName;
                }
            }
            return cosmeticKey switch
            {
                "frame_travel_qingyun_s1" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0021),
                "title_travel_free_s1" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0022),
                "title_travel_qingyun_s1" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0023),
                "frame_travel_xuanshuang_s2" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0024),
                "title_travel_free_s2" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0025),
                "title_travel_xuanshuang_s2" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0026),
                "frame_travel_chiyan_s3" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0027),
                "title_travel_free_s3" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0028),
                "title_travel_chiyan_s3" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0029),
                "frame_travel_canglan_s4" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0030),
                "title_travel_free_s4" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0031),
                "title_travel_canglan_s4" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0032),
                "frame_travel_lingmu_s5" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0033),
                "title_travel_free_s5" => UiText.Get(UiTextIds.GAME_SOCIAL_0079),
                "title_travel_lingmu_s5" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0034),
                "frame_travel_houtu_s6" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0035),
                "title_travel_free_s6" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0036),
                "title_travel_houtu_s6" => UiText.Get(UiTextIds.GAME_TRAVELPASS_0037),
                "frame_lightcard_s1" => UiText.Get(UiTextIds.GAME_AFKPASS_0010),
                "frame_lightcard_season_s1" => UiText.Get(UiTextIds.GAME_AFKPASS_0009),
                _ => cosmeticKey,
            };
        }

        public static string FormatTrackReward(
            uint itemId,
            uint itemCount,
            string itemName,
            ulong gold,
            string cosmeticKey,
            string cosmeticName)
        {
            var sb = new StringBuilder(64);
            if (itemId != 0 && itemCount > 0)
            {
                string name = !string.IsNullOrWhiteSpace(itemName) ? itemName : UiText.Format(UiTextIds.GAME_JUBAOZHAI_0031,itemId);
                sb.Append(name).Append('×').Append(itemCount.ToString(CultureInfo.InvariantCulture)).Append(UiText.Get(UiTextIds.GAME_SPIRITSHOP_0049));
            }
            if (gold > 0)
            {
                if (sb.Length > 0) sb.Append(" + ");
                sb.Append(UiText.Get(UiTextIds.GAME_TRAVELPASS_0038)).Append(gold.ToString(CultureInfo.InvariantCulture));
            }
            if (!string.IsNullOrEmpty(cosmeticKey))
            {
                if (sb.Length > 0) sb.Append(" + ");
                string kind = cosmeticKey.StartsWith(FramePrefix, StringComparison.Ordinal) ? UiText.Get(UiTextIds.GAME_TRAVELPASS_0039) : UiText.Get(UiTextIds.GAME_TRAVELPASS_0040);
                string name = !string.IsNullOrWhiteSpace(cosmeticName) ? cosmeticName : cosmeticKey;
                sb.Append(kind).Append(name).Append(UiText.Get(UiTextIds.GAME_TRAVELPASS_0041));
            }
            return sb.Length == 0 ? "—" : sb.ToString();
        }

        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)travel_pass_error.KTravelPassUnavailable => UiText.Get(UiTextIds.GAME_TRAVELPASS_0042),
            (uint)travel_pass_error.KTravelPassNotOpen => UiText.Get(UiTextIds.GAME_TRAVELPASS_0043),
            (uint)travel_pass_error.KTravelPassAlreadyUnlocked => UiText.Get(UiTextIds.GAME_TRAVELPASS_0044),
            (uint)travel_pass_error.KTravelPassPriceChanged => UiText.Get(UiTextIds.GAME_TRAVELPASS_0045),
            (uint)travel_pass_error.KTravelPassCurrencyNotEnough => UiText.Get(UiTextIds.GAME_TRAVELPASS_0046),
            (uint)travel_pass_error.KTravelPassNotReached => UiText.Get(UiTextIds.GAME_TRAVELPASS_0047),
            (uint)travel_pass_error.KTravelPassPremiumRequired => UiText.Get(UiTextIds.GAME_TRAVELPASS_0048),
            (uint)travel_pass_error.KTravelPassNothingToClaim => UiText.Get(UiTextIds.GAME_TRAVELPASS_0049),
            (uint)travel_pass_error.KTravelPassBagFull => UiText.Get(UiTextIds.GAME_TRAVELPASS_0050),
            (uint)travel_pass_error.KTravelPassItemBlocked => UiText.Get(UiTextIds.GAME_TRAVELPASS_0051),
            (uint)travel_pass_error.KTravelPassFrozen => UiText.Get(UiTextIds.GAME_TRAVELPASS_0052),
            (uint)travel_pass_error.KTravelPassInBattle => UiText.Get(UiTextIds.GAME_TRAVELPASS_0053),
            (uint)travel_pass_error.KTravelPassCosmeticNotOwned => UiText.Get(UiTextIds.GAME_TRAVELPASS_0054),
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_AFKPASS_0028),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_TRAVELPASS_0055),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_TRAVELPASS_0056),
            _ => UiText.Format(UiTextIds.GAME_TRAVELPASS_0057,tipId),
        };

        public static bool TipMeansStale(uint tipId) =>
            tipId == (uint)travel_pass_error.KTravelPassNotOpen
            || tipId == (uint)travel_pass_error.KTravelPassAlreadyUnlocked
            || tipId == (uint)travel_pass_error.KTravelPassPriceChanged
            || tipId == (uint)travel_pass_error.KTravelPassNotReached
            || tipId == (uint)travel_pass_error.KTravelPassNothingToClaim
            || tipId == (uint)travel_pass_error.KTravelPassCosmeticNotOwned;
    }
}
