using System;
using System.Collections.Generic;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using Paymentpb;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Jubaozhai
{
    /// <summary>渠道 SDK 拉起之后交回的结果。SDK 说成功不算数,付没付只看服务端。</summary>
    public struct PayLaunch
    {
        /// <summary>非空 = 没拉起来或玩家放弃,给玩家看的话。</summary>
        public string Error;
        /// <summary>App Store:StoreKit 2 的 transaction id。</summary>
        public string AppleTransactionId;
        /// <summary>Google Play:purchase token 与商品号。</summary>
        public string GooglePurchaseToken;
        public string GoogleProductId;
    }

    /// <summary>
    /// 一个支付渠道的平台 SDK 接缝。服务端已把 SDK 要的参数全部算好(CreatePayIntentResponse),桥只负责原样交给 SDK,
    /// 不拼参数、不算签名、不判断付没付。新接一个平台 = 写一个子类并在 PaymentClient.RegisterPlatformBridges 登记。
    /// </summary>
    public abstract class PayBridge
    {
        /// <summary>下单前的准备。只有微信小游戏要用:wx.login 的 code(服务端换 session_key 算签名)。</summary>
        public virtual void Prepare(Action<string> loginCode) => loginCode("");
        /// <summary>拉起渠道 SDK;完成、失败或玩家放弃后回调恰好一次(主线程)。</summary>
        public abstract void Launch(CreatePayIntentResponse intent, Action<PayLaunch> done);
        /// <summary>服务端确认记账之后结束商店交易(StoreKit finish)。别的渠道不用实现。</summary>
        public virtual void Finish(PayLaunch purchase) { }
        /// <summary>商店补交的未结束交易(上次没走完的购买):有就取走一笔。订单号可能为空,服务端按商店里的绑定认订单。别的渠道没有。</summary>
        public virtual bool TryTakeRedelivered(out string orderId, out PayLaunch purchase) { orderId = ""; purchase = default; return false; }
        /// <summary>取消正在等待渠道返回的回调(断线 / 销毁 / 换角);商店桥须把后续到来的购买转入补交队列,不能丢弃凭证。</summary>
        public virtual void CancelPending() { }
    }

    /// <summary>本地联调渠道:没有 SDK,到账通知由联调工具发给支付服务,这里直接进入等待。</summary>
    public sealed class DevPayBridge : PayBridge
    {
        public override void Launch(CreatePayIntentResponse intent, Action<PayLaunch> done) => done(default);
    }

    /// <summary>
    /// 真钱支付的客户端流程(服务端 docs/design/payment-recharge.md §22):选渠道 → CreatePayIntent → 渠道 SDK → 以服务端为准确认。
    /// 二段式渠道(微信、支付宝、小游戏)在 SDK 返回后轮询 GetPayIntent;商店渠道(Apple / Google)把凭证交给 SubmitPurchase。
    /// 到账与发货都由服务端推进,这里不改任何资产,也不保存任何凭证:掉线或杀进程后,服务端靠渠道回调与补查照常记账。
    /// </summary>
    public sealed class PaymentClient : IDisposable
    {
        private struct PendingReceipt
        {
            public string OrderId;
            public PayChannel Channel;
            public PayLaunch Purchase;
            public double NextAttempt;
            public int Attempts;
        }

        private struct IntentDeadlineSnapshot
        {
            public ulong ExpireMs;
            public ulong ServerNowMs;
            public ulong TotalWindowMs;
            public double CapturedAtMonoSec;
        }

        public const double PollIntervalSeconds = 2, PollWindowSeconds = 90;
        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private readonly Dictionary<PayChannel, PayBridge> _bridges = new() { [PayChannel.Devpay] = new DevPayBridge() };
        private readonly List<PendingReceipt> _deferredReceipts = new();
        private readonly Dictionary<string, IntentDeadlineSnapshot> _intentDeadlines = new(StringComparer.Ordinal);
        private PendingReceipt? _submittingReceipt;
        private object _observedConnection;
        private int _generation, _channelsGeneration;
        private bool _disposed;
        private string _pollOrder = "", _launchFailure = "";
        private double _now, _nextPoll, _pollUntil;

        public bool Busy { get; private set; }
        public bool ChannelsLoading { get; private set; }
        public string Status { get; private set; } = "";
        /// <summary>当前平台开放的支付方式(ListChannels 的结果,按服务端给的展示顺序)。</summary>
        public IReadOnlyList<PayChannel> Channels { get; private set; } = Array.Empty<PayChannel>();
        /// <summary>正在等结果的订单号;空串表示没有在途支付。</summary>
        public string PendingOrder => _pollOrder;
        public event Action Changed;
        /// <summary>订单号:支付有了结局(已付或已关闭),界面据此重读订单。</summary>
        public event Action<string> Settled;

        public PaymentClient(IBattleTransport net, Func<object> connectionIdentity = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            _observedConnection = _connectionIdentity();
            _net.Disconnected += Disconnected;
            RegisterPlatformBridges();
        }

        /// <summary>登记一个渠道的平台 SDK 桥。没登记桥的渠道不能支付。</summary>
        public void Register(PayChannel channel, PayBridge bridge) => _bridges[channel] = bridge ?? throw new ArgumentNullException(nameof(bridge));

        private void RegisterPlatformBridges()
        {
#if MMORPG_UNITY_IAP && (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            // 商店桥(Unity IAP)全进程一个。登记时就连接商店:上次没结束的交易会被补交,由 Tick 空闲时提交。
            var storeChannel = UnityEngine.Application.platform == UnityEngine.RuntimePlatform.IPhonePlayer ? PayChannel.Apple : PayChannel.Google;
            var store = StorePayBridge.Shared(storeChannel);
            Register(storeChannel, store);
            store.Prepare(_ => { });
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
            Register(PayChannel.WechatPay, new WechatAppPayBridge());
            Register(PayChannel.Alipay, new AlipayAppPayBridge());
#elif UNITY_WEBGL && !UNITY_EDITOR
            Register(PayChannel.WechatMinigame, new WechatMinigamePayBridge());
            Register(PayChannel.DouyinMinigame, new DouyinMinigamePayBridge());
#endif
        }

        /// <summary>这个安装包的发行形态,决定服务端给哪些支付方式。</summary>
        public static PayClientPlatform Platform
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return PayClientPlatform.IosApp;
#elif UNITY_ANDROID && !UNITY_EDITOR
                return PayClientPlatform.AndroidApp;
#elif UNITY_WEBGL && !UNITY_EDITOR
                return MinigamePay.Host() switch { 1 => PayClientPlatform.WechatMinigame, 2 => PayClientPlatform.DouyinMinigame, _ => PayClientPlatform.Desktop };
#else
                return PayClientPlatform.Desktop;
#endif
            }
        }

        private static string DeviceOs
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return "ios";
#elif UNITY_ANDROID && !UNITY_EDITOR
                return "android";
#elif UNITY_WEBGL && !UNITY_EDITOR
                return MinigamePay.DeviceOs();
#else
                return "";
#endif
            }
        }

        public static string ChannelName(PayChannel channel) => channel switch
        {
            PayChannel.WechatPay or PayChannel.WechatMinigame => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0178),
            PayChannel.Alipay => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0179),
            PayChannel.DouyinMinigame => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0180),
            PayChannel.Apple => "App Store",
            PayChannel.Google => "Google Play",
            PayChannel.Devpay => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0181),
            _ => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0182)
        };

        public static string DescribeTip(uint tip) => tip switch
        {
            (uint)payment_error.KPaymentChannelUnavailable => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0183),
            (uint)payment_error.KPaymentOrderNotFound => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0184),
            (uint)payment_error.KPaymentOrderNotPayable => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0185),
            (uint)payment_error.KPaymentOrderExpired => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0186),
            (uint)payment_error.KPaymentChannelMismatch => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0187),
            (uint)payment_error.KPaymentCurrencyUnsupported => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0188),
            (uint)payment_error.KPaymentBusy => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0189),
            (uint)payment_error.KPaymentLoginRequired => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0190),
            // 未成年人充值限额(服务端 docs/design/real-name-anti-addiction.md §5.6),文案与 Tip.xlsx 一致。
            (uint)payment_error.KPaymentRealNameRequired => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0191),
            (uint)payment_error.KPaymentMinorNotAllowed => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0192),
            (uint)payment_error.KPaymentMinorSingleLimit => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0193),
            (uint)payment_error.KPaymentMinorDailyLimit => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0194),
            (uint)payment_error.KPaymentMinorMonthlyLimit => UiText.Get(UiTextIds.GAME_JUBAOZHAI_0195),
            _ => JubaozhaiClient.DescribeTip(tip)
        };

        /// <summary>读取当前平台开放的支付方式。使用独立世代,不会打断正在进行的支付或凭证核验。</summary>
        public void ListChannels()
        {
            if (_disposed || ChannelsLoading) return;
            if (!_net.IsReady || _net.PlayerId == 0) { SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0003)); return; }
            int generation = ++_channelsGeneration;
            ChannelsLoading = true;
            SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0196));
            _net.Call(ClientPlayerPaymentRpc.ListPayChannelsMessageId, new ListPayChannelsRequest { Platform = Platform },
                ListPayChannelsResponse.Parser, response =>
                {
                    if (generation != _channelsGeneration) return;
                    ChannelsLoading = false;
                    uint tip = response.ErrorMessage?.Id ?? 0;
                    if (tip != 0) Status = DescribeTip(tip);
                    else
                    {
                        Channels = new List<PayChannel>(response.Channels);
                        Status = Channels.Count == 0 ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0197) : "";
                    }
                    Changed?.Invoke();
                }, _ =>
                {
                    if (generation != _channelsGeneration) return;
                    ChannelsLoading = false;
                    Status = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0198);
                    Changed?.Invoke();
                });
        }

        /// <summary>为一张待付款订单发起支付。一张订单只能用一种支付方式,换方式须重新下单(服务端约束)。</summary>
        public void Pay(string orderId, PayChannel channel)
        {
            if (_disposed) return;
            if (Busy || _pollOrder.Length != 0) { SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0199)); return; }
            if (!_bridges.TryGetValue(channel, out var bridge)) { SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0200)); return; }
            int preparing = ++_generation;
            Busy = true; SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0201));
            try
            {
                bridge.Prepare(loginCode =>
                {
                    if (preparing != _generation) return;
                    Busy = false;
                    Call(ClientPlayerPaymentRpc.CreatePayIntentMessageId, new CreatePayIntentRequest
                    { OrderId = orderId, Channel = channel, Platform = Platform, LoginCode = loginCode ?? "", DeviceOs = DeviceOs },
                        CreatePayIntentResponse.Parser, r => r.ErrorMessage, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0202), intent =>
                        {
                            RecordIntentDeadline(orderId, intent.Intent, intent.ServerNowMs);
                            if (Finished(orderId, intent.Intent)) return;
                            int launching = ++_generation;
                            Busy = true; Status = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0203);
                            try
                            {
                                bridge.Launch(intent, result =>
                                {
                                    bool hasReceipt = HasReceipt(result);
                                    if (launching != _generation)
                                    {
                                        // 断线或重置后商店才回传已付凭证:兜底排入补交队列,避免丢单。
                                        if (!_disposed && hasReceipt) EnqueueDeferred(orderId, channel, result, 0, 0);
                                        return;
                                    }
                                    Busy = false;
                                    if (hasReceipt) Submit(orderId, channel, result);
                                    else Watch(orderId, result.Error ?? "");
                                });
                            }
                            catch (Exception)
                            {
                                if (launching == _generation) { Busy = false; SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0204)); }
                            }
                        });
                });
            }
            catch (Exception)
            {
                if (preparing == _generation) { Busy = false; SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0205)); }
            }
        }

        /// <summary>把商店凭证交给服务端核验。商店在启动时补发的未完成交易,桥也调这里(订单号取自交易里带的账号标记)。</summary>
        public void Submit(string orderId, PayChannel channel, PayLaunch purchase) => SubmitInternal(orderId, channel, purchase, 0);

        private void SubmitInternal(string orderId, PayChannel channel, PayLaunch purchase, int previousAttempts)
        {
            if (_disposed || !_bridges.TryGetValue(channel, out var bridge)) return;
            if (!_net.IsReady || _net.PlayerId == 0)
            {
                EnqueueDeferred(orderId, channel, purchase, previousAttempts, 0);
                SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0206));
                return;
            }
            _submittingReceipt = new PendingReceipt { OrderId = orderId ?? "", Channel = channel, Purchase = purchase, Attempts = previousAttempts };
            Call(ClientPlayerPaymentRpc.SubmitPurchaseMessageId, new SubmitPurchaseRequest
            {
                Channel = channel, OrderId = orderId ?? "", AppleTransactionId = purchase.AppleTransactionId ?? "",
                GooglePurchaseToken = purchase.GooglePurchaseToken ?? "", GoogleProductId = purchase.GoogleProductId ?? ""
            }, SubmitPurchaseResponse.Parser, r => r.ErrorMessage, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0207), r =>
            {
                _submittingReceipt = null;
                RecordIntentDeadline(orderId, r.Intent, r.ServerNowMs);
                if (r.FinishTransaction) bridge.Finish(purchase);
                // 补交的交易(或跨角色补交 r.Intent == null)没有可等的本角订单,核验完即结束。
                if (!Finished(orderId, r.Intent) && !string.IsNullOrEmpty(orderId) && r.Intent != null) Watch(orderId, "");
            }, tip =>
            {
                _submittingReceipt = null;
                // 瞬时错误(网络/超时 tip==0、繁忙、登录态过期、服务暂不可用、限流)按指数退避重新入队,不丢已扣款凭证。
                if (tip == 0 || IsTransientSubmitTip(tip))
                    EnqueueDeferred(orderId, channel, purchase, previousAttempts + 1, BackoffSeconds(previousAttempts));
            });
        }

        /// <summary>界面每帧调用;now 是单调秒(Time.unscaledTimeAsDouble)。在途支付按间隔查一次服务端。</summary>
        public void Tick(double now)
        {
            _now = now;
            if (_disposed || Busy) return;
            if (_pollOrder.Length == 0)
            {
                if (!_net.IsReady || _net.PlayerId == 0) return;
                for (int i = 0; i < _deferredReceipts.Count; i++)
                {
                    if (_deferredReceipts[i].NextAttempt > now) continue;
                    var deferred = _deferredReceipts[i];
                    _deferredReceipts.RemoveAt(i);
                    SubmitInternal(deferred.OrderId, deferred.Channel, deferred.Purchase, deferred.Attempts);
                    return;
                }
                foreach (var pair in _bridges)
                    if (pair.Value.TryTakeRedelivered(out string redeliveredOrder, out var purchase))
                    { SubmitInternal(redeliveredOrder, pair.Key, purchase, 0); return; }
                return;
            }
            if (now < _nextPoll) return;
            string orderId = _pollOrder;
            _nextPoll = now + PollIntervalSeconds;
            Call(ClientPlayerPaymentRpc.GetPayIntentMessageId, new GetPayIntentRequest { OrderId = orderId },
                GetPayIntentResponse.Parser, r => r.ErrorMessage, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0208), r =>
                {
                    RecordIntentDeadline(orderId, r.Intent, r.ServerNowMs);
                    if (!Finished(orderId, r.Intent) && !StopWatchingIfOverdue()) Status = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0209);
                }, tip =>
                {
                    if (IsTerminalPollTip(tip)) _pollOrder = "";
                    else StopWatchingIfOverdue();
                });
        }

        /// <summary>手动放弃当前二段式轮询(例如从微信返回但未支付),不清空已缓存渠道与商店补交队列。</summary>
        public void CancelWatching()
        {
            if (_disposed || Busy || _pollOrder.Length == 0) return;
            _pollOrder = "";
            _launchFailure = "";
            SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0210));
        }

        // SDK 报失败(多半是玩家放弃)时只查一次;正常返回时查满一个窗口。
        private void Watch(string orderId, string launchFailure)
        {
            _pollOrder = orderId; _launchFailure = launchFailure;
            _nextPoll = _now;
            _pollUntil = launchFailure.Length == 0 ? _now + PollWindowSeconds : _now;
            SetStatus(launchFailure.Length == 0 ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0209) : launchFailure);
        }

        private bool StopWatchingIfOverdue()
        {
            if (_pollOrder.Length == 0 || _now < _pollUntil) return false;
            _pollOrder = "";
            Status = _launchFailure.Length != 0 ? _launchFailure : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0211);
            return true;
        }

        private bool Finished(string orderId, PayIntentView intent)
        {
            if (intent == null || (intent.State != PayIntentState.Paid && intent.State != PayIntentState.Closed)) return false;
            _pollOrder = "";
            Status = intent.State == PayIntentState.Paid ? UiText.Get(UiTextIds.GAME_JUBAOZHAI_0212) : UiText.Get(UiTextIds.GAME_JUBAOZHAI_0213);
            string settledOrder = !string.IsNullOrEmpty(intent.OrderId) ? intent.OrderId : orderId;
            if (!string.IsNullOrEmpty(settledOrder))
            {
                _intentDeadlines.Remove(settledOrder);
                Settled?.Invoke(settledOrder);
            }
            return true;
        }

        /// <summary>返回服务端下发的支付意图截止倒计时（严禁以客户端 90 秒轮询窗代替订单过期时间）。</summary>
        public bool TryGetServerDeadline(string orderId, out ulong remainingMs, out ulong totalWindowMs)
        {
            remainingMs = 0UL;
            totalWindowMs = 0UL;
            if (string.IsNullOrEmpty(orderId) || !_intentDeadlines.TryGetValue(orderId, out var snap) || snap.TotalWindowMs == 0UL)
                return false;
            double elapsedSec = Math.Max(0d, _now - snap.CapturedAtMonoSec);
            ulong elapsedMs = elapsedSec >= (double)ulong.MaxValue / 1000d ? ulong.MaxValue : (ulong)(elapsedSec * 1000d);
            ulong estimatedNowMs = elapsedMs > ulong.MaxValue - snap.ServerNowMs ? ulong.MaxValue : snap.ServerNowMs + elapsedMs;
            remainingMs = snap.ExpireMs > estimatedNowMs ? snap.ExpireMs - estimatedNowMs : 0UL;
            totalWindowMs = snap.TotalWindowMs;
            return true;
        }

        private void RecordIntentDeadline(string fallbackOrderId, PayIntentView intent, ulong serverNowMs)
        {
            if (intent == null || intent.ExpireMs == 0UL || serverNowMs == 0UL) return;
            string orderId = !string.IsNullOrEmpty(intent.OrderId) ? intent.OrderId : fallbackOrderId;
            if (string.IsNullOrEmpty(orderId)) return;
            if (intent.State == PayIntentState.Paid || intent.State == PayIntentState.Closed)
            {
                _intentDeadlines.Remove(orderId);
                return;
            }
            ulong remainingMs = intent.ExpireMs > serverNowMs ? intent.ExpireMs - serverNowMs : 0UL;
            ulong totalWindowMs = remainingMs > 0UL ? remainingMs : 1UL;
            if (_intentDeadlines.TryGetValue(orderId, out var previous) && previous.ExpireMs == intent.ExpireMs && previous.TotalWindowMs > totalWindowMs)
            {
                totalWindowMs = previous.TotalWindowMs;
            }
            _intentDeadlines[orderId] = new IntentDeadlineSnapshot
            {
                ExpireMs = intent.ExpireMs,
                ServerNowMs = serverNowMs,
                TotalWindowMs = totalWindowMs,
                CapturedAtMonoSec = _now,
            };
        }

        private void Call<T>(uint method, IMessage request, MessageParser<T> parser, Func<T, TipInfoMessage> tipOf, string busyText,
            Action<T> ok, Action<uint> failed = null) where T : IMessage<T>
        {
            if (_disposed) return;
            if (!_net.IsReady || _net.PlayerId == 0) { SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0003)); return; }
            int generation = ++_generation;
            Busy = true; SetStatus(busyText);
            _net.Call(method, request, parser, response =>
            {
                if (generation != _generation) return;
                Busy = false;
                uint tip = tipOf(response)?.Id ?? 0;
                if (tip != 0) { Status = DescribeTip(tip); failed?.Invoke(tip); }
                else ok(response);
                Changed?.Invoke();
            }, error =>
            {
                if (generation != _generation) return;
                Busy = false;
                Status = UiText.Get(UiTextIds.GAME_JUBAOZHAI_0214);
                failed?.Invoke(0);
                Changed?.Invoke();
            });
        }

        private static bool HasReceipt(PayLaunch purchase) =>
            !string.IsNullOrEmpty(purchase.AppleTransactionId) || !string.IsNullOrEmpty(purchase.GooglePurchaseToken);

        private static string ReceiptKey(PayLaunch purchase) =>
            !string.IsNullOrEmpty(purchase.AppleTransactionId) ? purchase.AppleTransactionId : purchase.GooglePurchaseToken ?? "";

        private static double BackoffSeconds(int attempts) => Math.Min(30d, 3d * (1 << Math.Min(attempts, 4)));

        private static bool IsTransientSubmitTip(uint tip) => TipFaults.IsFault(tip)
            || tip == (uint)payment_error.KPaymentBusy
            || tip == (uint)payment_error.KPaymentLoginRequired
            || tip == (uint)common_error.KRateLimitExceeded;

        private static bool IsTerminalPollTip(uint tip) => tip == (uint)payment_error.KPaymentOrderNotFound
            || tip == (uint)payment_error.KPaymentOrderExpired
            || tip == (uint)common_error.KInvalidParameter;

        private void EnqueueDeferred(string orderId, PayChannel channel, PayLaunch purchase, int attempts, double delaySeconds)
        {
            string key = ReceiptKey(purchase);
            if (key.Length == 0) return;
            for (int i = 0; i < _deferredReceipts.Count; i++)
            {
                if (_deferredReceipts[i].Channel == channel && ReceiptKey(_deferredReceipts[i].Purchase) == key)
                {
                    var updated = _deferredReceipts[i];
                    if (string.IsNullOrEmpty(updated.OrderId) && !string.IsNullOrEmpty(orderId)) updated.OrderId = orderId;
                    updated.Attempts = attempts;
                    updated.NextAttempt = _now + delaySeconds;
                    _deferredReceipts[i] = updated;
                    return;
                }
            }
            _deferredReceipts.Add(new PendingReceipt
            { OrderId = orderId ?? "", Channel = channel, Purchase = purchase, Attempts = attempts, NextAttempt = _now + delaySeconds });
        }

        private void RequeueInflightReceipt()
        {
            if (!_submittingReceipt.HasValue) return;
            var pending = _submittingReceipt.Value;
            _submittingReceipt = null;
            EnqueueDeferred(pending.OrderId, pending.Channel, pending.Purchase, pending.Attempts, 0);
        }

        private void SetStatus(string value) { Status = value; Changed?.Invoke(); }

        public void ObserveConnection()
        {
            if (_disposed) return;
            object current = _connectionIdentity();
            if (ReferenceEquals(current, _observedConnection)) return;
            _observedConnection = current;
            Reset();
        }

        /// <summary>换角或静默重连时中止在途轮询与待返回回调;已补交及在途核验的商店凭证保留,待就绪后提交。</summary>
        public void Reset()
        {
            if (_disposed) return;
            _observedConnection = _connectionIdentity();
            ++_generation; ++_channelsGeneration; Busy = false; ChannelsLoading = false; _pollOrder = ""; _launchFailure = "";
            _intentDeadlines.Clear();
            RequeueInflightReceipt();
            CancelBridges();
            SetStatus("");
        }

        private void CancelBridges()
        {
            foreach (var bridge in _bridges.Values) bridge.CancelPending();
        }

        private void Disconnected()
        {
            _observedConnection = _connectionIdentity();
            ++_generation; ++_channelsGeneration; Busy = false; ChannelsLoading = false; _pollOrder = "";
            _intentDeadlines.Clear();
            RequeueInflightReceipt();
            CancelBridges();
            SetStatus(UiText.Get(UiTextIds.GAME_JUBAOZHAI_0215));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; ++_generation; ++_channelsGeneration; _net.Disconnected -= Disconnected;
            _submittingReceipt = null;
            _deferredReceipts.Clear();
            _intentDeadlines.Clear();
            CancelBridges();
        }
    }
}
