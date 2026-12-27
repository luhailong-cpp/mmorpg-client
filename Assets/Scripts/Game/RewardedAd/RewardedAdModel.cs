using System;
using System.Globalization;
using MmorpgClient.Game.Common;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.RewardedAd
{
    public readonly struct RewardedAdMessageIds
    {
        public uint GetInfo { get; }
        public uint BeginSession { get; }
        public uint Claim { get; }

        public bool IsSupported => GetInfo != 0 && BeginSession != 0 && Claim != 0
            && GetInfo != BeginSession && GetInfo != Claim && BeginSession != Claim;

        public RewardedAdMessageIds(uint getInfo, uint beginSession, uint claim)
        {
            GetInfo = getInfo;
            BeginSession = beginSession;
            Claim = claim;
        }

        public static RewardedAdMessageIds Generated => new RewardedAdMessageIds(
            SceneRewardedAdClientPlayerRpc.GetRewardedAdInfoMessageId,
            SceneRewardedAdClientPlayerRpc.BeginRewardedAdSessionMessageId,
            SceneRewardedAdClientPlayerRpc.ClaimRewardedAdMessageId);
    }

    /// <summary>
    /// 观看完成后待核销的领奖凭据（按 PlayerId 绑定，抗 30 秒全屏广告暂停心跳引发的断线重连）。
    /// </summary>
    public readonly struct RewardedAdPendingClaim
    {
        public ulong PlayerId { get; }
        public uint SlotId { get; }
        public ulong AdSessionId { get; }
        public ulong ClientRequestId { get; }
        public string SsvProof { get; }
        public uint TargetParamU32 { get; }
        public string TargetParamStr { get; }

        public bool IsValid => PlayerId != 0 && SlotId != 0 && AdSessionId != 0 && ClientRequestId != 0;

        public RewardedAdPendingClaim(ulong playerId, uint slotId, ulong adSessionId, ulong clientRequestId, string ssvProof)
            : this(playerId, slotId, adSessionId, clientRequestId, ssvProof, 0u, string.Empty)
        {
        }

        public RewardedAdPendingClaim(
            ulong playerId,
            uint slotId,
            ulong adSessionId,
            ulong clientRequestId,
            string ssvProof,
            uint targetParamU32,
            string targetParamStr)
        {
            PlayerId = playerId;
            SlotId = slotId;
            AdSessionId = adSessionId;
            ClientRequestId = clientRequestId;
            SsvProof = ssvProof ?? string.Empty;
            TargetParamU32 = targetParamU32;
            TargetParamStr = targetParamStr ?? string.Empty;
        }
    }

    /// <summary>
    /// 激励视频入口与二次确认窗只读展示快照（跨模块不可变传递，零 UnityEngine 依赖）。
    /// </summary>
    public readonly struct RewardedAdViewState
    {
        public uint SlotId { get; }
        public bool ServerEnabled { get; }
        public bool BridgeSupported { get; }
        public bool BridgeReady { get; }
        public bool HasAdUnitId { get; }
        public bool InBattle { get; }
        public bool Busy { get; }
        public uint WeeklyLimit { get; }
        public uint ClaimedThisWeek { get; }
        public uint RemainingThisWeek => WeeklyLimit > ClaimedThisWeek ? WeeklyLimit - ClaimedThisWeek : 0u;
        public ulong CooldownRemainingSec { get; }
        public bool InCooldown => CooldownRemainingSec > 0;
        public uint CurrencyType { get; }
        public ulong RewardAmount { get; }
        public ulong BindGoldBalance { get; }
        public ulong GoldBalance { get; }
        public uint RewardKind { get; }

        /// <summary>
        /// 零拒审硬门禁（防 App Store 2.1 空按钮与首审暴露）：
        /// 仅在服务端总开关开启、当前宿主支持且广告素材已加载就绪、配置了广告位 ID、本周期尚有余量且非战斗态时展示入口。
        /// </summary>
        public bool ShouldShowEntry =>
            ServerEnabled && BridgeSupported && BridgeReady && HasAdUnitId && RemainingThisWeek > 0 && !InBattle;

        public bool CanClickWatch => ShouldShowEntry && !InCooldown && !Busy;

        public RewardedAdViewState(
            uint slotId,
            bool serverEnabled,
            bool bridgeSupported,
            bool bridgeReady,
            bool hasAdUnitId,
            bool inBattle,
            bool busy,
            uint weeklyLimit,
            uint claimedThisWeek,
            ulong cooldownRemainingSec,
            uint currencyType,
            ulong rewardAmount,
            ulong bindGoldBalance,
            ulong goldBalance,
            uint rewardKind = RewardedAdModel.RewardKindBindGold)
        {
            SlotId = slotId;
            ServerEnabled = serverEnabled;
            BridgeSupported = bridgeSupported;
            BridgeReady = bridgeReady;
            HasAdUnitId = hasAdUnitId;
            InBattle = inBattle;
            Busy = busy;
            WeeklyLimit = weeklyLimit;
            ClaimedThisWeek = claimedThisWeek;
            CooldownRemainingSec = cooldownRemainingSec;
            CurrencyType = currencyType;
            RewardAmount = rewardAmount;
            BindGoldBalance = bindGoldBalance;
            GoldBalance = goldBalance;
            RewardKind = rewardKind == 0u ? RewardedAdModel.RewardKindBindGold : rewardKind;
        }
    }

    /// <summary>
    /// 零拒审激励视频纯规则与合规文案模型（脱离 UnityEngine，全量纳入 EditMode 单测与禁用词门禁）。
    /// </summary>
    public static class RewardedAdModel
    {
        public const uint DefaultSlotId = 1u;
        public const uint SlotIdTowerBoonReroll = 2u;
        public const uint SlotIdWardrobe1hTrial = 3u;
        public const uint SlotIdMerchantPersonalRefresh = 4u;

        public const uint RewardKindBindGold = 1u;
        public const uint RewardKindTowerBoonReroll = 2u;
        public const uint RewardKindWardrobe1hTrial = 3u;
        public const uint RewardKindMerchantPersonalRefresh = 4u;

        public const string VideoIconResourcePath = "UI/Icons/icon_rewarded_ad_video";
        public const string VideoBadgeV2ResourcePath = "UI/Ugui/RewardedAdV1/icon_rewarded_video_badge";

        // 严格中立合规文案：仅客观描述广告奖励规则，与抖音/微信/AdMob 合规细则对齐。
        public static string VideoBadgeText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0001);
        public static string EntryButtonText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0002);
        public static string TowerRerollEntryText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0003);
        public static string WardrobeTrialEntryText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0004);
        public static string MerchantRefreshEntryText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0005);
        public static string DialogTitleText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0006);
        public static string ConfirmWatchButtonText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0007);
        public static string CancelButtonText => UiText.Get(UiTextIds.COMMON_CLOSE);
        public static string WatchingStatusText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0008);
        public static string ClaimingStatusText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0009);
        public static string DismissedEarlyStatusText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0010);
        public static string UnavailableStatusText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0011);
        public static string ReconnectPendingStatusText => UiText.Get(UiTextIds.GAME_REWARDEDAD_0012);

        public static string EntryButtonTextForKind(uint rewardKind) => rewardKind switch
        {
            RewardKindTowerBoonReroll => TowerRerollEntryText,
            RewardKindWardrobe1hTrial => WardrobeTrialEntryText,
            RewardKindMerchantPersonalRefresh => MerchantRefreshEntryText,
            _ => EntryButtonText,
        };

        public static string BuildDialogBody(ulong rewardAmount, uint currencyType, uint remainingThisWeek, uint weeklyLimit)
        {
            string reward = CurrencyLabels.Format(rewardAmount, currencyType);
            return UiText.Format(UiTextIds.GAME_REWARDEDAD_0013,reward,remainingThisWeek.ToString(CultureInfo.InvariantCulture),weeklyLimit.ToString(CultureInfo.InvariantCulture));
        }

        public static string BuildDialogBodyForKind(uint rewardKind, ulong rewardAmount, uint currencyType, uint remainingThisWeek, uint weeklyLimit)
        {
            string quota = UiText.Format(UiTextIds.GAME_REWARDEDAD_0014,remainingThisWeek.ToString(CultureInfo.InvariantCulture),weeklyLimit.ToString(CultureInfo.InvariantCulture));
            return rewardKind switch
            {
                RewardKindTowerBoonReroll => UiText.Format(UiTextIds.GAME_REWARDEDAD_0015,quota),
                RewardKindWardrobe1hTrial => UiText.Format(UiTextIds.GAME_REWARDEDAD_0016,quota),
                RewardKindMerchantPersonalRefresh => UiText.Format(UiTextIds.GAME_REWARDEDAD_0017,quota),
                _ => BuildDialogBody(rewardAmount, currencyType, remainingThisWeek, weeklyLimit),
            };
        }

        public static string BuildBalanceLine(ulong bindGoldBalance, ulong goldBalance)
            => UiText.Format(UiTextIds.GAME_REWARDEDAD_0018,bindGoldBalance.ToString("#,0", CultureInfo.InvariantCulture),goldBalance.ToString("#,0", CultureInfo.InvariantCulture));

        public static string BuildClaimedToast(ulong rewardAmount, uint currencyType)
            => UiText.Format(UiTextIds.GAME_REWARDEDAD_0019,CurrencyLabels.Format(rewardAmount, currencyType));

        public static string BuildClaimedToastForKind(uint rewardKind, ulong rewardAmount, uint currencyType) => rewardKind switch
        {
            RewardKindTowerBoonReroll => UiText.Get(UiTextIds.GAME_REWARDEDAD_0020),
            RewardKindWardrobe1hTrial => UiText.Get(UiTextIds.GAME_REWARDEDAD_0021),
            RewardKindMerchantPersonalRefresh => UiText.Get(UiTextIds.GAME_REWARDEDAD_0022),
            _ => BuildClaimedToast(rewardAmount, currencyType),
        };

        public static string BuildCooldownButtonText(ulong cooldownRemainingSec)
            => cooldownRemainingSec > 0
                ? UiText.Format(UiTextIds.GAME_REWARDEDAD_0023,cooldownRemainingSec.ToString(CultureInfo.InvariantCulture))
                : ConfirmWatchButtonText;

        public static RewardedAdViewState Evaluate(
            global::GetRewardedAdInfoResponse info,
            uint slotId,
            bool bridgeSupported,
            bool bridgeReady,
            string adUnitId,
            bool inBattle,
            bool busy,
            ulong estimatedServerNowMs)
        {
            global::RewardedAdSlotView slot = FindSlot(info, slotId);
            if (slot == null)
            {
                return new RewardedAdViewState(
                    slotId,
                    serverEnabled: false,
                    bridgeSupported: bridgeSupported,
                    bridgeReady: bridgeReady,
                    hasAdUnitId: !string.IsNullOrWhiteSpace(adUnitId),
                    inBattle: inBattle,
                    busy: busy,
                    weeklyLimit: 0,
                    claimedThisWeek: 0,
                    cooldownRemainingSec: 0,
                    currencyType: CurrencyLabels.BindGold,
                    rewardAmount: 0,
                    bindGoldBalance: info?.BindGoldBalance ?? 0,
                    goldBalance: info?.GoldBalance ?? 0);
            }

            ulong cooldownRemSec = 0;
            if (slot.CooldownUntilMs > estimatedServerNowMs)
            {
                cooldownRemSec = (slot.CooldownUntilMs - estimatedServerNowMs + 999UL) / 1000UL;
            }

            return new RewardedAdViewState(
                slot.SlotId,
                serverEnabled: slot.Enabled,
                bridgeSupported: bridgeSupported,
                bridgeReady: bridgeReady,
                hasAdUnitId: !string.IsNullOrWhiteSpace(adUnitId),
                inBattle: inBattle,
                busy: busy,
                weeklyLimit: slot.WeeklyLimit,
                claimedThisWeek: slot.ClaimedThisWeek,
                cooldownRemainingSec: cooldownRemSec,
                currencyType: slot.CurrencyType,
                rewardAmount: slot.RewardAmount,
                bindGoldBalance: info?.BindGoldBalance ?? 0,
                goldBalance: info?.GoldBalance ?? 0,
                rewardKind: slot.RewardKind == 0u ? RewardKindBindGold : slot.RewardKind);
        }

        public static global::RewardedAdSlotView FindSlot(global::GetRewardedAdInfoResponse info, uint slotId)
        {
            if (info?.Slots == null) return null;
            for (int i = 0; i < info.Slots.Count; i++)
            {
                var slot = info.Slots[i];
                if (slot != null && slot.SlotId == slotId) return slot;
            }
            return null;
        }

        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)rewarded_ad_error.KRewardedAdDisabled => UiText.Get(UiTextIds.GAME_REWARDEDAD_0024),
            (uint)rewarded_ad_error.KRewardedAdPlatformUnsupported => UiText.Get(UiTextIds.GAME_REWARDEDAD_0025),
            (uint)rewarded_ad_error.KRewardedAdLevelNotEnough => UiText.Get(UiTextIds.GAME_REWARDEDAD_0026),
            (uint)rewarded_ad_error.KRewardedAdDailyLimitReached => UiText.Get(UiTextIds.GAME_REWARDEDAD_0027),
            (uint)rewarded_ad_error.KRewardedAdCooldown => UiText.Get(UiTextIds.GAME_REWARDEDAD_0028),
            (uint)rewarded_ad_error.KRewardedAdSessionInvalid => UiText.Get(UiTextIds.GAME_REWARDEDAD_0029),
            (uint)rewarded_ad_error.KRewardedAdSessionExpired => UiText.Get(UiTextIds.GAME_REWARDEDAD_0030),
            (uint)rewarded_ad_error.KRewardedAdWatchTooShort => UiText.Get(UiTextIds.GAME_REWARDEDAD_0031),
            (uint)rewarded_ad_error.KRewardedAdCurrencyBlocked => UiText.Get(UiTextIds.GAME_REWARDEDAD_0032),
            (uint)rewarded_ad_error.KRewardedAdInBattle => UiText.Get(UiTextIds.GAME_REWARDEDAD_0033),
            (uint)rewarded_ad_error.KRewardedAdFrozen => UiText.Get(UiTextIds.GAME_REWARDEDAD_0034),
            (uint)rewarded_ad_error.KRewardedAdSsvRequired => UiText.Get(UiTextIds.GAME_REWARDEDAD_0035),
            (uint)rewarded_ad_error.KRewardedAdUnavailable => UiText.Get(UiTextIds.GAME_REWARDEDAD_0036),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_REWARDEDAD_0037),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_REWARDEDAD_0038),
            _ => UiText.Get(UiTextIds.GAME_REWARDEDAD_0039),
        };
    }
}
