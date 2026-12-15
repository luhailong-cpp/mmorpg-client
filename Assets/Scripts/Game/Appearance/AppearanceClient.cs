using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Appearance
{
    /// <summary>角色形象切换与 1 小时免费试用的消息号契约（服务端 proto/scene/player_appearance.proto）。</summary>
    public readonly struct AppearanceMessageIds
    {
        public uint Get { get; }
        public uint Switch { get; }
        public uint StartTrial { get; }
        public uint CancelTrial { get; }
        public uint NotifyState { get; }
        public uint EquipPetCosmetic { get; }
        public uint EquipSkillVfx { get; }
        public uint BuySeriesBundle { get; }
        public uint EquipShowcaseCosmetic { get; }
        public uint CastCityCelebration { get; }
        public uint ClaimCityCelebrationGift { get; }
        public uint NotifyCityCelebration { get; }
        public uint SendCosmeticGift { get; }

        public bool IsSupported => Get != 0 && Switch != 0 && StartTrial != 0 && CancelTrial != 0;
        public bool IsCosmeticsSupported => IsSupported && EquipPetCosmetic != 0 && EquipSkillVfx != 0;
        public bool IsSeriesBundleSupported => IsSupported && BuySeriesBundle != 0;
        public bool IsShowcaseSupported => IsSupported && EquipShowcaseCosmetic != 0;
        public bool IsCelebrationSupported => IsSupported && CastCityCelebration != 0 && ClaimCityCelebrationGift != 0;
        public bool IsGiftSupported => IsSupported && SendCosmeticGift != 0;

        public AppearanceMessageIds(uint get, uint @switch, uint startTrial, uint cancelTrial, uint notifyState,
            uint equipPetCosmetic = 0, uint equipSkillVfx = 0, uint buySeriesBundle = 0,
            uint equipShowcaseCosmetic = 0, uint castCityCelebration = 0, uint claimCityCelebrationGift = 0,
            uint notifyCityCelebration = 0, uint sendCosmeticGift = 0)
        {
            Get = get;
            Switch = @switch;
            StartTrial = startTrial;
            CancelTrial = cancelTrial;
            NotifyState = notifyState;
            EquipPetCosmetic = equipPetCosmetic;
            EquipSkillVfx = equipSkillVfx;
            BuySeriesBundle = buySeriesBundle;
            EquipShowcaseCosmetic = equipShowcaseCosmetic;
            CastCityCelebration = castCityCelebration;
            ClaimCityCelebrationGift = claimCityCelebrationGift;
            NotifyCityCelebration = notifyCityCelebration;
            SendCosmeticGift = sendCosmeticGift;
        }

        public static AppearanceMessageIds Generated => new AppearanceMessageIds(
            MessageIds.GetAppearanceInfo,
            MessageIds.SwitchAppearance,
            MessageIds.StartAppearanceTrial,
            MessageIds.CancelAppearanceTrial,
            MessageIds.NotifyAppearanceState,
            MessageIds.EquipPetCosmetic,
            MessageIds.EquipSkillVfx,
            SceneAppearanceClientPlayerRpc.BuyAppearanceSeriesBundleMessageId,
            SceneAppearanceClientPlayerRpc.EquipShowcaseCosmeticMessageId,
            SceneAppearanceClientPlayerRpc.CastCityCelebrationMessageId,
            SceneAppearanceClientPlayerRpc.ClaimCityCelebrationGiftMessageId,
            SceneAppearanceClientPlayerRpc.NotifyCityCelebrationMessageId,
            SceneAppearanceClientPlayerRpc.SendCosmeticGiftMessageId);
    }

    /// <summary>角色形象系统的纯规则与文案函数（不引用 UnityEngine，EditMode 测试直接调用）。</summary>
    public static class AppearanceModels
    {
        public static string TrialExpiredText => UiText.Get(UiTextIds.GAME_APPEARANCE_0076);

        /// <summary>按与服务端一致的低位在前紧凑位图读取第 bitIndex 位（越界返回 false）。</summary>
        public static bool IsBitSet(byte[] bits, int bitIndex)
        {
            if (bits == null || bitIndex < 0) return false;
            int byteIndex = bitIndex >> 3;
            return byteIndex < bits.Length && ((bits[byteIndex] & (1 << (bitIndex & 7))) != 0);
        }

        /// <summary>将人民币分格式化为中文价格（如 1000 -> "10元"，1050 -> "10.50元"）。</summary>
        public static string FormatPriceYuan(ulong fen)
        {
            ulong yuan = fen / 100;
            ulong rem = fen % 100;
            return rem == 0 ? UiText.Format(UiTextIds.GAME_APPEARANCE_0077,yuan) : UiText.Format(UiTextIds.GAME_APPEARANCE_0078,yuan,rem);
        }

        /// <summary>计算试用剩余秒数（以服务器墙钟为准，不信本机墙钟）。</summary>
        public static ulong RemainingSeconds(ulong expiresAt, ulong serverNow)
            => expiresAt > serverNow ? expiresAt - serverNow : 0;

        /// <summary>格式化 1 小时试用倒计时（如 "59分32秒" / "45秒" / "已到期"）。</summary>
        public static string FormatTrialCountdown(ulong remainingSeconds)
        {
            if (remainingSeconds == 0) return UiText.Get(UiTextIds.GAME_AFKPASS_0002);
            ulong hours = remainingSeconds / 3600;
            ulong minutes = (remainingSeconds % 3600) / 60;
            ulong seconds = remainingSeconds % 60;
            if (hours > 0) return UiText.Format(UiTextIds.GAME_APPEARANCE_0079,hours,minutes,seconds);
            if (minutes > 0) return UiText.Format(UiTextIds.GAME_APPEARANCE_0080,minutes,seconds);
            return UiText.Format(UiTextIds.GAME_APPEARANCE_0081,seconds);
        }

        /// <summary>将服务端 appearance_error 与通用错误码转换为中文提示，禁止硬编码数字。</summary>
        public static string DescribeTip(uint tipId) => tipId switch
        {
            (uint)appearance_error.KAppearanceInvalid => UiText.Get(UiTextIds.GAME_APPEARANCE_0082),
            (uint)appearance_error.KAppearanceAlreadyCurrent => UiText.Get(UiTextIds.GAME_APPEARANCE_0083),
            (uint)appearance_error.KAppearanceNoCard => UiText.Get(UiTextIds.GAME_APPEARANCE_0084),
            (uint)appearance_error.KAppearanceTrialAlreadyUsed => UiText.Get(UiTextIds.GAME_APPEARANCE_0085),
            (uint)appearance_error.KAppearanceNoActiveTrial => UiText.Get(UiTextIds.GAME_APPEARANCE_0086),
            (uint)appearance_error.KAppearanceFrozen => UiText.Get(UiTextIds.GAME_APPEARANCE_0087),
            (uint)appearance_error.KAppearanceUnavailable => UiText.Get(UiTextIds.GAME_APPEARANCE_0088),
            (uint)appearance_error.KAppearanceNotCardUnlockable => UiText.Get(UiTextIds.GAME_APPEARANCE_0089),
            (uint)appearance_error.KAppearanceAlreadyOwned => UiText.Get(UiTextIds.GAME_APPEARANCE_0090),
            (uint)appearance_error.KAppearanceNotOwned => UiText.Get(UiTextIds.GAME_APPEARANCE_0091),
            (uint)appearance_error.KAppearanceSeriesBundleUnavailable => UiText.Get(UiTextIds.GAME_APPEARANCE_0092),
            (uint)appearance_error.KAppearanceSeriesAlreadyCompleted => UiText.Get(UiTextIds.GAME_APPEARANCE_0093),
            (uint)appearance_error.KAppearanceSeriesBundlePriceChanged => UiText.Get(UiTextIds.GAME_APPEARANCE_0094),
            (uint)appearance_error.KAppearanceSeriesBundleCurrencyNotEnough => UiText.Get(UiTextIds.GAME_APPEARANCE_0095),
            (uint)appearance_error.KCityCelebrationNotSafeCity => UiText.Get(UiTextIds.GAME_APPEARANCE_0096),
            (uint)appearance_error.KCityCelebrationChannelFull => UiText.Get(UiTextIds.GAME_APPEARANCE_0097),
            (uint)appearance_error.KCityCelebrationNoItem => UiText.Get(UiTextIds.GAME_APPEARANCE_0098),
            (uint)appearance_error.KCityCelebrationNotFound => UiText.Get(UiTextIds.GAME_APPEARANCE_0099),
            (uint)appearance_error.KCityCelebrationAlreadyClaimed => UiText.Get(UiTextIds.GAME_APPEARANCE_0100),
            (uint)appearance_error.KCityCelebrationLevelTooLow => UiText.Get(UiTextIds.GAME_APPEARANCE_0101),
            (uint)appearance_error.KCityCelebrationWeeklyCapReached => UiText.Get(UiTextIds.GAME_APPEARANCE_0102),
            (uint)appearance_error.KCosmeticGiftNotFriend7Days => UiText.Get(UiTextIds.GAME_APPEARANCE_0103),
            (uint)appearance_error.KCosmeticGiftTargetAlreadyOwned => UiText.Get(UiTextIds.GAME_APPEARANCE_0104),
            (uint)appearance_error.KCosmeticGiftWeeklyLimitReached => UiText.Get(UiTextIds.GAME_APPEARANCE_0105),
            (uint)appearance_error.KCosmeticGiftInvalidTarget => UiText.Get(UiTextIds.GAME_APPEARANCE_0106),
            (uint)appearance_error.KCosmeticGiftCurrencyNotEnough => UiText.Get(UiTextIds.GAME_APPEARANCE_0107),
            (uint)appearance_error.KCosmeticGiftPriceChanged => UiText.Get(UiTextIds.GAME_APPEARANCE_0108),
            (uint)appearance_error.KCosmeticGiftServiceUnavailable => UiText.Get(UiTextIds.GAME_APPEARANCE_0109),
            (uint)pet_error.KPetNotFound => UiText.Get(UiTextIds.GAME_APPEARANCE_0110),
            (uint)common_error.KRateLimitExceeded => UiText.Get(UiTextIds.GAME_AFKPASS_0028),
            (uint)common_error.KServiceUnavailable => UiText.Get(UiTextIds.GAME_AFKPASS_0029),
            (uint)common_error.KInvalidParameter => UiText.Get(UiTextIds.GAME_APPEARANCE_0111),
            _ => UiText.Format(UiTextIds.GAME_APPEARANCE_0112,tipId),
        };
    }

    /// <summary>
    /// 角色形象切换与 1 小时免费试用的网络协调器（纯 C#，WebGL 单线程安全，EditMode 可直接实例化）。
    /// 遵循与 <see cref="AfkPass.AfkPassClient"/> 一致的连接世代隔离、幂等键防重、超时同键单次重发与断线复位契约。
    /// </summary>
    public sealed class AppearanceClient : IDisposable
    {
        public const float MinInfoIntervalSeconds = 2.0f;
        public const float MinActionIntervalSeconds = 0.8f;

        public static string UnsupportedMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0113);
        public static string NotConnectedMessage => UiText.Get(UiTextIds.GAME_AFKPASS_0032);
        public static string InfoUnavailableMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0114);
        public static string SwitchPendingMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0115);
        public static string SwitchedMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0116);
        public static string FreeSwitchedMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0117);
        public static string TrialPendingMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0118);
        public static string TrialStartedMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0119);
        public static string CancelPendingMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0120);
        public static string TrialCancelledMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0121);
        public static string TooFastMessage => UiText.Get(UiTextIds.GAME_AFKPASS_0028);
        public static string RecoveryMessage => UiText.Get(UiTextIds.GAME_APPEARANCE_0122);

        private readonly IBattleTransport _net;
        private readonly AppearanceMessageIds _messageIds;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<float> _clock;

        private object _observedConnection;
        private ulong _observedPlayerId;
        private bool _disposed;
        private int _generation;
        private float _infoReceivedAt;
        private float _nextInfoAt = float.NegativeInfinity;
        private float _nextActionAt = float.NegativeInfinity;
        private bool _infoQueued;

        public event Action Changed;
        public event Action<string> Notice;
        public event Action<ulong, uint> PetCosmeticEquipped;
        public event Action<global::CityCelebrationNotify> CityCelebrationReceived;
        public event Action<uint, ulong> VisualBuffGranted;
        public event Action<uint> CelebrationShowcaseUnlocked;

        private readonly List<global::CityCelebrationView> _activeCelebrations = new();

        public global::PlayerAppearanceInfo Info { get; private set; }
        public IReadOnlyList<global::CityCelebrationView> ActiveCityCelebrations => _activeCelebrations;
        public uint ActiveVisualBuffId { get; private set; }
        public ulong ActiveVisualBuffExpiresAtSec { get; private set; }
        public bool HasActiveVisualBuff => ActiveVisualBuffId != 0u && ActiveVisualBuffExpiresAtSec > ServerNowSec;
        public ulong TotalFortunePoints => Info?.CelebrationFortunePoints ?? 0ul;
        public uint TotalCheerReceived => Info?.CelebrationCheerReceived ?? 0u;
        public bool InfoPending { get; private set; }
        public bool ActionPending { get; private set; }
        public bool RequiresReconnect { get; private set; }
        public string Status { get; private set; } = "";
        public bool StatusIsError { get; private set; }

        public bool IsSupported => _messageIds.IsSupported;
        public bool IsCosmeticsSupported => _messageIds.IsCosmeticsSupported;
        public bool IsSeriesBundleSupported => _messageIds.IsSeriesBundleSupported;
        public bool IsShowcaseSupported => _messageIds.IsShowcaseSupported;
        public bool IsCelebrationSupported => _messageIds.IsCelebrationSupported;
        public bool IsGiftSupported => _messageIds.IsGiftSupported;
        public bool Ready => IsSupported && !_disposed && _net.IsReady && _net.PlayerId != 0;

        public ulong ServerNowSec
        {
            get
            {
                if (Info == null) return 0;
                float elapsed = _clock() - _infoReceivedAt;
                return elapsed > 0f ? Info.ServerNow + (ulong)elapsed : Info.ServerNow;
            }
        }

        public ulong TrialRemainingSeconds => Info == null || string.IsNullOrEmpty(Info.TrialAppearanceId)
            ? 0
            : AppearanceModels.RemainingSeconds(Info.TrialExpiresAt, ServerNowSec);

        public bool HasActiveTrial => TrialRemainingSeconds > 0;

        public AppearanceClient(IBattleTransport transport, Func<object> connectionIdentity, Func<float> clock,
            AppearanceMessageIds? messageIds = null)
        {
            _net = transport ?? throw new ArgumentNullException(nameof(transport));
            _connectionIdentity = connectionIdentity ?? throw new ArgumentNullException(nameof(connectionIdentity));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _messageIds = messageIds ?? AppearanceMessageIds.Generated;
            _observedConnection = _connectionIdentity();
            _observedPlayerId = _net.PlayerId;
            _net.Disconnected += HandleDisconnected;
            if (_messageIds.NotifyState != 0)
                _net.RegisterNotify(_messageIds.NotifyState, HandleAppearanceStateNotify);
            if (_messageIds.NotifyCityCelebration != 0)
                _net.RegisterNotify(_messageIds.NotifyCityCelebration, HandleCityCelebrationNotify);
            if (!IsSupported) SetStatus(UnsupportedMessage, false);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _net.Disconnected -= HandleDisconnected;
            _disposed = true;
            ++_generation;
            InfoPending = false;
            ActionPending = false;
        }

        public void RequestInfo(bool force = false)
        {
            if (_disposed) return;
            if (!IsSupported) { SetStatus(UnsupportedMessage, false); return; }
            ObserveConnection();
            if (!Ready || InfoPending) return;
            float now = _clock();
            if (!force && now < _nextInfoAt)
            {
                _infoQueued = true;
                return;
            }
            SendInfo(now);
        }

        private void SendInfo(float now)
        {
            _infoQueued = false;
            InfoPending = true;
            _nextInfoAt = now + MinInfoIntervalSeconds;
            int generation = _generation;
            Changed?.Invoke();
            _net.Call(_messageIds.Get, new global::GetAppearanceInfoRequest(), global::GetAppearanceInfoResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    InfoPending = false;
                    uint tip = response.ErrorMessage?.Id ?? 0;
                    if (tip != 0 || response.Info == null)
                        SetInfoStatus(tip != 0 ? AppearanceModels.DescribeTip(tip) : InfoUnavailableMessage, true);
                    else
                    {
                        ApplyInfo(response.Info);
                        if (Status == InfoUnavailableMessage) SetInfoStatus("", false);
                    }
                    Changed?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrent(generation)) return;
                    InfoPending = false;
                    SetInfoStatus(InfoUnavailableMessage, true);
                    Changed?.Invoke();
                });
        }

        public bool SwitchAppearance(string targetAppearanceId, bool expectFreeSwitch = false)
        {
            if (!PrepareWriteAction(targetAppearanceId, out ulong requestKey, out float now)) return false;
            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(SwitchPendingMessage, false);
            Changed?.Invoke();

            var request = new global::SwitchAppearanceRequest
            {
                ClientRequestId = requestKey,
                AppearanceId = targetAppearanceId,
                ExpectFreeSwitch = expectFreeSwitch,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.Switch, request, global::SwitchAppearanceResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("SwitchAppearance", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        SetStatus(expectFreeSwitch ? FreeSwitchedMessage : SwitchedMessage, false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        public bool StartTrial(string targetAppearanceId)
        {
            if (!PrepareWriteAction(targetAppearanceId, out ulong requestKey, out float now)) return false;
            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(TrialPendingMessage, false);
            Changed?.Invoke();

            var request = new global::StartAppearanceTrialRequest
            {
                ClientRequestId = requestKey,
                AppearanceId = targetAppearanceId,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.StartTrial, request, global::StartAppearanceTrialResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("StartAppearanceTrial", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        SetStatus(TrialStartedMessage, false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        public bool CancelTrial()
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsSupported) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (ActionPending) return false;
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(CancelPendingMessage, false);
            Changed?.Invoke();

            _net.Call(_messageIds.CancelTrial, new global::CancelAppearanceTrialRequest(),
                global::CancelAppearanceTrialResponse.Parser,
                response =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = response.ErrorMessage?.Id ?? 0;
                    if (tipId != 0)
                    {
                        SetStatus(AppearanceModels.DescribeTip(tipId), true);
                        Changed?.Invoke();
                        return;
                    }
                    if (response.Info != null) ApplyInfo(response.Info);
                    SetStatus(TrialCancelledMessage, false);
                    Changed?.Invoke();
                },
                error =>
                {
                    if (!IsCurrent(generation)) return;
                    ActionPending = false;
                    uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
                    SetStatus(tipId != 0 ? AppearanceModels.DescribeTip(tipId) : InfoUnavailableMessage, true);
                    Changed?.Invoke();
                });
            return true;
        }

        /// <summary>为指定灵宠实例穿戴、耗券解锁并穿戴或恢复原形（cosmeticId = 0 表示恢复原形；超时自动重发一次同幂等键并重查当前穿戴）。</summary>
        public bool EquipPetCosmetic(ulong petId, uint cosmeticId, bool expectFreeEquip = true)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsCosmeticsSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0123));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (petId == 0ul) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0124));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(cosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0125) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0126) : UiText.Get(UiTextIds.GAME_APPEARANCE_0127)), false);
            Changed?.Invoke();

            var request = new global::EquipPetCosmeticRequest
            {
                ClientRequestId = requestKey,
                PetId = petId,
                CosmeticId = cosmeticId,
                ExpectFreeEquip = expectFreeEquip,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.EquipPetCosmetic, request, global::EquipPetCosmeticResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("EquipPetCosmetic", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        SetStatus(response.EquippedCosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0128) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0129) : UiText.Get(UiTextIds.GAME_APPEARANCE_0130)), false);
                        PetCosmeticEquipped?.Invoke(response.PetId != 0ul ? response.PetId : petId, response.EquippedCosmeticId);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!expectFreeEquip && !resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        ActionPending = false;
                        uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
                        SetStatus(tipId != 0 ? AppearanceModels.DescribeTip(tipId) : UiText.Get(UiTextIds.GAME_APPEARANCE_0131), true);
                        RequestInfo(force: true);
                        Changed?.Invoke();
                    });
            }
            Send();
            return true;
        }

        /// <summary>为指定技能启用、耗券解锁并启用或恢复默认特效（cosmeticId = 0 表示恢复默认；超时自动重发一次同幂等键并重查当前状态）。</summary>
        public bool EquipSkillVfx(uint skillTableId, uint cosmeticId, bool expectFreeEquip = true)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsCosmeticsSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0132));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (skillTableId == 0u) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0133));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(cosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0134) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0135) : UiText.Get(UiTextIds.GAME_APPEARANCE_0136)), false);
            Changed?.Invoke();

            var request = new global::EquipSkillVfxRequest
            {
                ClientRequestId = requestKey,
                SkillTableId = skillTableId,
                CosmeticId = cosmeticId,
                ExpectFreeEquip = expectFreeEquip,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.EquipSkillVfx, request, global::EquipSkillVfxResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("EquipSkillVfx", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        SetStatus(response.EquippedCosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0137) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0138) : UiText.Get(UiTextIds.GAME_APPEARANCE_0139)), false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!expectFreeEquip && !resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        ActionPending = false;
                        uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
                        SetStatus(tipId != 0 ? AppearanceModels.DescribeTip(tipId) : UiText.Get(UiTextIds.GAME_APPEARANCE_0140), true);
                        RequestInfo(force: true);
                        Changed?.Invoke();
                    });
            }
            Send();
            return true;
        }

        /// <summary>Steam 式按缺口 8.5 折一键补齐收藏系列缺失角色（仅扣真实充值灵石，强制幂等键与报价防呆）。</summary>
        public bool BuySeriesBundle(uint seriesId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsSeriesBundleSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0141));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            var series = AppearanceSeriesModels.FindSeries(Info, seriesId);
            if (!AppearanceSeriesModels.CanBuySeriesBundle(series))
                return RejectLocally(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceSeriesBundleUnavailable));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            var expectedIds = new List<string>(series.MissingAppearanceIds.Count);
            for (int i = 0; i < series.MissingAppearanceIds.Count; i++)
            {
                if (!string.IsNullOrEmpty(series.MissingAppearanceIds[i]))
                    expectedIds.Add(series.MissingAppearanceIds[i]);
            }
            expectedIds.Sort(StringComparer.Ordinal);
            if (expectedIds.Count == 0)
                return RejectLocally(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceSeriesBundleUnavailable));

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Format(UiTextIds.GAME_APPEARANCE_0142,series.Name), false);
            Changed?.Invoke();

            var request = new global::BuyAppearanceSeriesBundleRequest
            {
                ClientRequestId = requestKey,
                SeriesId = seriesId,
                ExpectedPriceDiamond = series.BundleDiscountDiamond,
            };
            request.ExpectedMissingAppearanceIds.AddRange(expectedIds);

            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.BuySeriesBundle, request, global::BuyAppearanceSeriesBundleResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("BuyAppearanceSeriesBundle", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        string msg = response.UnlockedCount > 0
                            ? UiText.Format(UiTextIds.GAME_APPEARANCE_0143,response.UnlockedCount,response.SpentDiamond)
                            : UiText.Get(UiTextIds.GAME_APPEARANCE_0144);
                        SetStatus(msg, false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        /// <summary>穿戴、耗排面装饰券解锁并穿戴或恢复默认排面装饰（slotKind=1阵纹/2入场胜利/3气泡/4战报卡，cosmeticId=0恢复默认）。</summary>
        public bool EquipShowcaseCosmetic(uint slotKind, uint cosmeticId, bool expectFreeEquip = true)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsShowcaseSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0145));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (slotKind < 1u || slotKind > 4u) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0146));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(cosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0147) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0148) : UiText.Get(UiTextIds.GAME_APPEARANCE_0149)), false);
            Changed?.Invoke();

            var request = new global::EquipShowcaseCosmeticRequest
            {
                ClientRequestId = requestKey,
                SlotKind = slotKind,
                CosmeticId = cosmeticId,
                ExpectFreeEquip = expectFreeEquip,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.EquipShowcaseCosmetic, request, global::EquipShowcaseCosmeticResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("EquipShowcaseCosmetic", tipId);
                            return;
                        }
                        if (response.Info != null) ApplyInfo(response.Info);
                        SetStatus(response.EquippedCosmeticId == 0u ? UiText.Get(UiTextIds.GAME_APPEARANCE_0150) : (expectFreeEquip ? UiText.Get(UiTextIds.GAME_APPEARANCE_0151) : UiText.Get(UiTextIds.GAME_APPEARANCE_0152)), false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!expectFreeEquip && !resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        ActionPending = false;
                        uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
                        SetStatus(tipId != 0 ? AppearanceModels.DescribeTip(tipId) : UiText.Get(UiTextIds.GAME_APPEARANCE_0140), true);
                        RequestInfo(force: true);
                        Changed?.Invoke();
                    });
            }
            Send();
            return true;
        }

        /// <summary>在安全区主城施放主城庆典烟花与醒狮道具（0 概率、0 经济蹭包、必得永久福气值）。</summary>
        public bool CastCityCelebration(uint itemConfigId, uint blessingTemplateId = 0u)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsCelebrationSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0153));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (itemConfigId == 0u) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0154));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_APPEARANCE_0155), false);
            Changed?.Invoke();

            uint sanitizedBlessing = blessingTemplateId == 0u
                ? 0u
                : CityCelebrationModels.ClampBlessingTemplate(blessingTemplateId, itemConfigId);
            var request = new global::CastCityCelebrationRequest
            {
                ClientRequestId = requestKey,
                ItemConfigId = itemConfigId,
                BlessingTemplateId = sanitizedBlessing,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.CastCityCelebration, request, global::CastCityCelebrationResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("CastCityCelebration", tipId);
                            return;
                        }
                        if (response.Celebration != null) UpsertCelebration(response.Celebration);
                        uint grantedFortune = response.Celebration?.FortunePointsAwarded
                            ?? (CityCelebrationModels.TryFindByItemId(itemConfigId, out var spec) ? spec.FortunePoints : 0u);
                        if (Info != null && response.TotalFortunePoints > 0ul)
                            Info.CelebrationFortunePoints = response.TotalFortunePoints;
                        SetStatus(UiText.Format(UiTextIds.GAME_APPEARANCE_0156, grantedFortune), false);
                        if (response.NewlyUnlockedShowcaseIds != null && response.NewlyUnlockedShowcaseIds.Count > 0)
                        {
                            Notice?.Invoke(UiText.Get(UiTextIds.GAME_CELEBRATION_0017));
                            for (int i = 0; i < response.NewlyUnlockedShowcaseIds.Count; i++)
                                CelebrationShowcaseUnlocked?.Invoke(response.NewlyUnlockedShowcaseIds[i]);
                            RequestInfo(force: true);
                        }
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        /// <summary>向主城活跃庆典抱拳贺岁/摸狮头，领取纯外观头顶视觉装扮并累计获赞（0 概率、0 经济掉落）。</summary>
        public bool ClaimCityCelebrationGift(ulong celebrationId)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsCelebrationSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0153));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (celebrationId == 0ul) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0157));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_APPEARANCE_0158), false);
            Changed?.Invoke();

            var request = new global::ClaimCityCelebrationGiftRequest
            {
                ClientRequestId = requestKey,
                CelebrationId = celebrationId,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.ClaimCityCelebrationGift, request, global::ClaimCityCelebrationGiftResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("ClaimCityCelebrationGift", tipId);
                            return;
                        }
                        ulong cid = response.CelebrationId != 0ul ? response.CelebrationId : celebrationId;
                        MarkCelebrationClaimed(cid, response.CheerCount);
                        if (response.VisualBuffId != 0u)
                        {
                            ActiveVisualBuffId = response.VisualBuffId;
                            ActiveVisualBuffExpiresAtSec = response.VisualBuffExpiresAtSec > 0ul
                                ? response.VisualBuffExpiresAtSec
                                : (ServerNowSec + 900ul);
                            VisualBuffGranted?.Invoke(ActiveVisualBuffId, ActiveVisualBuffExpiresAtSec);
                        }
                        string buffName = CityCelebrationModels.GetVisualBuffName(response.VisualBuffId != 0u ? response.VisualBuffId : 1u);
                        SetStatus(UiText.Format(UiTextIds.GAME_APPEARANCE_0159, buffName, response.CheerCount), false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        /// <summary>向满 7 天好友赠送绑定纯外观或游历手记（仅扣真实充值灵石，强制幂等键与报价校验）。</summary>
        public bool SendCosmeticGift(
            ulong targetPlayerId,
            global::CosmeticGiftTargetKind targetKind,
            uint targetIdU32,
            string targetIdStr,
            ulong expectedPriceDiamond)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!IsGiftSupported) return RejectLocally(UiText.Get(UiTextIds.GAME_APPEARANCE_0160));
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (targetPlayerId == 0ul || targetPlayerId == _net.PlayerId)
                return RejectLocally(AppearanceModels.DescribeTip((uint)appearance_error.KCosmeticGiftInvalidTarget));
            if (targetKind == global::CosmeticGiftTargetKind.CosmeticGiftTargetUnspecified || expectedPriceDiamond == 0ul)
                return RejectLocally(AppearanceModels.DescribeTip((uint)appearance_error.KCosmeticGiftInvalidTarget));
            float now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out ulong requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);

            _nextActionAt = now + MinActionIntervalSeconds;
            ActionPending = true;
            int generation = _generation;
            SetStatus(UiText.Get(UiTextIds.GAME_APPEARANCE_0161), false);
            Changed?.Invoke();

            var request = new global::SendCosmeticGiftRequest
            {
                ClientRequestId = requestKey,
                TargetPlayerId = targetPlayerId,
                TargetKind = targetKind,
                TargetIdU32 = targetIdU32,
                TargetIdStr = targetIdStr ?? string.Empty,
                ExpectedPriceDiamond = expectedPriceDiamond,
            };
            int attempt = 0;
            bool resent = false;
            void Send()
            {
                int mine = ++attempt;
                _net.Call(_messageIds.SendCosmeticGift, request, global::SendCosmeticGiftResponse.Parser,
                    response =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        ActionPending = false;
                        uint tipId = response.ErrorMessage?.Id ?? 0;
                        if (tipId != 0)
                        {
                            HandleWriteTip("SendCosmeticGift", tipId);
                            return;
                        }
                        if (Info != null)
                        {
                            Info.DiamondBalance = response.DiamondBalance;
                            Info.CosmeticGiftSentThisWeek = response.SentThisWeek;
                            if (response.WeeklyLimit > 0u) Info.CosmeticGiftWeeklyLimit = response.WeeklyLimit;
                        }
                        SetStatus(UiText.Format(UiTextIds.GAME_APPEARANCE_0162,response.SpentDiamond,response.SentThisWeek,response.WeeklyLimit), false);
                        Changed?.Invoke();
                    },
                    error =>
                    {
                        if (!IsCurrent(generation) || mine != attempt) return;
                        if (!resent && ClientRequestKeys.ShouldResendOnce(error))
                        {
                            resent = true;
                            Send();
                            return;
                        }
                        HandleWriteTransportError(error, resent);
                    });
            }
            Send();
            return true;
        }

        public void HandleSceneEntered()
        {
            if (_disposed) return;
            ObserveConnection();
            if (Info == null && !InfoPending) RequestInfo();
        }

        public void HandleDisconnected()
        {
            if (_disposed) return;
            Reset();
            Changed?.Invoke();
        }

        public void Tick()
        {
            if (_disposed || !IsSupported) return;
            ObserveConnection();
            float now = _clock();
            if (_infoQueued && Ready && !InfoPending && now >= _nextInfoAt) SendInfo(now);
            ulong serverNow = ServerNowSec;
            if (serverNow > 0ul)
            {
                bool changed = false;
                for (int i = _activeCelebrations.Count - 1; i >= 0; i--)
                {
                    if (_activeCelebrations[i].ExpiresAtSec <= serverNow)
                    {
                        _activeCelebrations.RemoveAt(i);
                        changed = true;
                    }
                }
                if (ActiveVisualBuffId != 0u && ActiveVisualBuffExpiresAtSec <= serverNow)
                {
                    ActiveVisualBuffId = 0u;
                    ActiveVisualBuffExpiresAtSec = 0ul;
                    changed = true;
                }
                if (changed) Changed?.Invoke();
            }
        }

        private void HandleAppearanceStateNotify(MessageContent mc)
        {
            if (_disposed || mc == null) return;
            ObserveConnection();
            // 断线后排队的旧推送不得重新填回已清空的角色快照。
            if (!Ready) return;
            global::AppearanceStateNotify notify;
            try { notify = global::AppearanceStateNotify.Parser.ParseFrom(mc.SerializedMessage); }
            catch (InvalidProtocolBufferException) { return; }
            if (notify.Info != null) ApplyInfo(notify.Info);
            if (notify.TrialExpired)
            {
                SetInfoStatus(AppearanceModels.TrialExpiredText, false);
                Notice?.Invoke(AppearanceModels.TrialExpiredText);
            }
            Changed?.Invoke();
        }

        private void HandleCityCelebrationNotify(MessageContent mc)
        {
            if (_disposed || mc == null) return;
            ObserveConnection();
            if (!Ready) return;
            global::CityCelebrationNotify notify;
            try { notify = global::CityCelebrationNotify.Parser.ParseFrom(mc.SerializedMessage); }
            catch (InvalidProtocolBufferException) { return; }
            if (notify.Celebration != null)
            {
                UpsertCelebration(notify.Celebration);
                if (!string.IsNullOrWhiteSpace(notify.LatestCheererName))
                {
                    if (notify.Celebration.CasterPlayerId == _net.PlayerId)
                    {
                        if (Info != null) Info.CelebrationCheerReceived += 1u;
                        Notice?.Invoke(UiText.Format(UiTextIds.GAME_CELEBRATION_0016,
                            notify.LatestCheererName, notify.Celebration.CheerCount));
                    }
                }
                else
                {
                    string caster = string.IsNullOrWhiteSpace(notify.Celebration.CasterName)
                        ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163, notify.Celebration.CasterPlayerId)
                        : notify.Celebration.CasterName;
                    string itemName = CityCelebrationModels.GetItemDisplayName(notify.Celebration.ItemConfigId);
                    string blessing = CityCelebrationModels.GetBlessingText(
                        notify.Celebration.BlessingTemplateId, notify.Celebration.ItemConfigId);
                    Notice?.Invoke(UiText.Format(UiTextIds.GAME_APPEARANCE_0164, caster, itemName, blessing));
                }
            }
            CityCelebrationReceived?.Invoke(notify);
            Changed?.Invoke();
        }

        private void UpsertCelebration(global::CityCelebrationView view)
        {
            if (view == null || view.CelebrationId == 0ul) return;
            ulong nowSec = ServerNowSec;
            bool wasClaimed = view.ClaimedByMe;
            for (int i = _activeCelebrations.Count - 1; i >= 0; i--)
            {
                if (_activeCelebrations[i].CelebrationId == view.CelebrationId)
                {
                    wasClaimed = wasClaimed || _activeCelebrations[i].ClaimedByMe;
                    _activeCelebrations.RemoveAt(i);
                }
                else if (nowSec > 0ul && _activeCelebrations[i].ExpiresAtSec <= nowSec)
                {
                    _activeCelebrations.RemoveAt(i);
                }
            }
            view.ClaimedByMe = wasClaimed;
            _activeCelebrations.Add(view);
        }

        private void MarkCelebrationClaimed(ulong celebrationId, uint cheerCount = 0u)
        {
            for (int i = 0; i < _activeCelebrations.Count; i++)
            {
                if (_activeCelebrations[i].CelebrationId == celebrationId)
                {
                    _activeCelebrations[i].ClaimedByMe = true;
                    if (cheerCount > _activeCelebrations[i].CheerCount)
                        _activeCelebrations[i].CheerCount = cheerCount;
                    break;
                }
            }
        }

        private bool PrepareWriteAction(string targetAppearanceId, out ulong requestKey, out float now)
        {
            requestKey = 0;
            now = 0;
            if (_disposed) return false;
            ObserveConnection();
            if (!IsSupported) return RejectLocally(UnsupportedMessage);
            if (!Ready) return RejectLocally(NotConnectedMessage);
            if (RequiresReconnect) return RejectLocally(RecoveryMessage);
            if (ActionPending) return false;
            if (string.IsNullOrEmpty(targetAppearanceId)) return RejectLocally(AppearanceModels.DescribeTip((uint)appearance_error.KAppearanceInvalid));
            now = _clock();
            if (now < _nextActionAt) return RejectLocally(TooFastMessage);
            if (!ClientRequestKeys.TryCreate(out requestKey)) return RejectLocally(ClientRequestKeys.UnavailableText);
            return true;
        }

        private void HandleWriteTip(string opName, uint tipId)
        {
            if (tipId == (uint)common_error.KInvalidParameter) ClientRequestKeys.ReportKeyReused(opName);
            if (tipId == (uint)common_error.KRateLimitExceeded) _nextActionAt = _clock() + MinInfoIntervalSeconds;
            SetStatus(AppearanceModels.DescribeTip(tipId), true);
            if (tipId == (uint)appearance_error.KAppearanceNoCard
                || tipId == (uint)appearance_error.KAppearanceTrialAlreadyUsed
                || tipId == (uint)appearance_error.KAppearanceNotOwned
                || tipId == (uint)appearance_error.KAppearanceNotCardUnlockable
                || tipId == (uint)appearance_error.KAppearanceAlreadyOwned
                || tipId == (uint)appearance_error.KAppearanceSeriesBundleUnavailable
                || tipId == (uint)appearance_error.KAppearanceSeriesAlreadyCompleted
                || tipId == (uint)appearance_error.KAppearanceSeriesBundlePriceChanged
                || tipId == (uint)appearance_error.KCityCelebrationNoItem
                || tipId == (uint)appearance_error.KCityCelebrationWeeklyCapReached
                || tipId == (uint)appearance_error.KCosmeticGiftPriceChanged
                || tipId == (uint)appearance_error.KCosmeticGiftWeeklyLimitReached
                || tipId == (uint)pet_error.KPetNotFound)
                RequestInfo(force: true);
            Changed?.Invoke();
        }

        private void HandleWriteTransportError(string error, bool resent)
        {
            ActionPending = false;
            uint tipId = RpcStatus.TryParseLegacyServerTip(error, out uint parsed) ? parsed : 0;
            if (!resent && tipId != 0 && tipId != (uint)common_error.KServiceUnavailable)
            {
                if (tipId == (uint)common_error.KRateLimitExceeded) _nextActionAt = _clock() + MinInfoIntervalSeconds;
                SetStatus(AppearanceModels.DescribeTip(tipId), true);
            }
            else
            {
                RequiresReconnect = true;
                SetStatus(RecoveryMessage, true);
            }
            Changed?.Invoke();
        }

        private void ApplyInfo(global::PlayerAppearanceInfo info)
        {
            Info = info;
            _infoReceivedAt = _clock();
            if (info != null && info.ActiveCityCelebrations != null && info.ActiveCityCelebrations.Count > 0)
            {
                for (int i = 0; i < info.ActiveCityCelebrations.Count; i++)
                {
                    var active = info.ActiveCityCelebrations[i];
                    if (active != null && active.CelebrationId != 0ul
                        && (info.ServerNow == 0ul || active.ExpiresAtSec > info.ServerNow))
                    {
                        UpsertCelebration(active);
                    }
                }
            }
        }

        private void ObserveConnection()
        {
            var current = _connectionIdentity();
            ulong currentPlayerId = _net.PlayerId;
            if (ReferenceEquals(current, _observedConnection) && currentPlayerId == _observedPlayerId) return;
            _observedConnection = current;
            _observedPlayerId = currentPlayerId;
            Reset();
        }

        private void Reset()
        {
            ++_generation;
            Info = null;
            _activeCelebrations.Clear();
            ActiveVisualBuffId = 0u;
            ActiveVisualBuffExpiresAtSec = 0ul;
            InfoPending = false;
            ActionPending = false;
            RequiresReconnect = false;
            _infoQueued = false;
            SetStatus(IsSupported ? "" : UnsupportedMessage, false);
        }

        private bool IsCurrent(int generation)
        {
            if (_disposed) return false;
            // 回调可能先于下一帧 Tick 抵达；必须在写入状态前核对连接与当前角色。
            ObserveConnection();
            return generation == _generation;
        }

        private bool RejectLocally(string message)
        {
            SetStatus(message, true);
            Changed?.Invoke();
            return false;
        }

        private void SetInfoStatus(string message, bool isError)
        {
            if (RequiresReconnect) return;
            SetStatus(message, isError);
        }

        private void SetStatus(string message, bool isError)
        {
            Status = message ?? "";
            StatusIsError = isError && Status.Length != 0;
        }
    }
}
