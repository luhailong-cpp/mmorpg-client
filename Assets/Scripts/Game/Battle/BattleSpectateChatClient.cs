using System;
using System.Collections.Generic;
using Match;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Battle
{
    /// <summary>观战公开交流室单条不可变消息快照（纯 C#，不依赖 UnityEngine，供单测与 UGUI 共用）。</summary>
    public sealed class BattleSpectateChatEntry
    {
        public ulong Seq { get; }
        public ulong SenderPlayerId { get; }
        private readonly string _senderName;

        // 服务端查不到名字时发空串，这里按读取时的语种显示「参战道友」或「观战道友」，切语种后已收到的消息也跟着变。
        public string SenderName => _senderName.Length > 0 ? _senderName
            : (Role == BattleSpectateChatRole.Participant ? UiText.Get(UiTextIds.GAME_BATTLE_0176) : UiText.Get(UiTextIds.GAME_BATTLE_0177));

        public BattleSpectateChatRole Role { get; }
        public string Content { get; }
        public ulong CreatedMs { get; }

        public BattleSpectateChatEntry(
            ulong seq,
            ulong senderPlayerId,
            string senderName,
            BattleSpectateChatRole role,
            string content,
            ulong createdMs)
        {
            Seq = seq;
            SenderPlayerId = senderPlayerId;
            _senderName = string.IsNullOrWhiteSpace(senderName) ? string.Empty : senderName.Trim();
            Role = role;
            Content = content ?? string.Empty;
            CreatedMs = createdMs;
        }

        public string RoleTag => Role == BattleSpectateChatRole.Participant ? UiText.Get(UiTextIds.GAME_BATTLE_0178) : UiText.Get(UiTextIds.GAME_BATTLE_0179);

        public static BattleSpectateChatEntry FromProto(BattleSpectateChatMessage proto)
        {
            if (proto == null || proto.Seq == 0UL) return null;
            return new BattleSpectateChatEntry(
                proto.Seq,
                proto.SenderPlayerId,
                proto.SenderName,
                proto.Role,
                proto.Content,
                proto.CreatedMs);
        }
    }

    /// <summary>
    /// 《五行奇谈》局外人观战交流与个人禁交开关客户端状态机（纯 C#，零线程、WebGL2/IL2CPP 安全）：
    /// - 个人设置（589/590）：读写「允许局外人观战交流」开关（关闭仅禁止观战期间交流，绝不禁止观战；下次进战斗生效）；
    /// - 战斗观战交流室（587/588）：仅当 BattleStateS2C.SpectateChatEnabled == true 且非离线回放时拉取与发言；
    /// - 所有发言经服务端 ContentGuard 审核与限流，客户端以权威响应为准，绝不本地伪造消息。
    /// </summary>
    public sealed class BattleSpectateChatClient : IDisposable
    {
        public static BattleSpectateChatClient Instance { get; private set; }

        public const int MaxRetainedMessages = 60;
        public const int DefaultPullLimit = 30;
        public const int MaxContentBytes = 180;
        public const double PollIntervalSeconds = 2.0;

        private static string NotInGameMessage => UiText.Get(UiTextIds.GAME_BATTLE_0180);

        private readonly IBattleTransport _net;
        private readonly Func<object> _connectionIdentity;
        private readonly Func<double> _clock;
        private readonly RpcGuard _guard;
        private readonly List<BattleSpectateChatEntry> _messages = new List<BattleSpectateChatEntry>(MaxRetainedMessages);
        private readonly HashSet<ulong> _seenSeqs = new HashSet<ulong>();

        private object _lastConnectionIdentity;
        private int _generation;
        private bool _disposed;

        private bool _settingLoading;
        private bool _settingSaving;
        private bool _sending;
        private bool _pulling;
        private bool _pollingActive;
        private double _nextPollAt;
        private double _cooldownUntilLocal;

        // ── 个人开关状态（Scene 589/590）────────────────────

        public eSpectateChatPreference Preference { get; private set; } = eSpectateChatPreference.SpectateChatPrefUnspecified;
        /// <summary>服务端解析后的生效值：true=允许局外人观战交流，false=禁止观战期间交流（仍可观战）。</summary>
        public bool EffectiveAllowSpectateChat { get; private set; } = true;
        public bool SettingLoaded { get; private set; }
        public bool SettingSaving => _settingSaving;
        public string SettingStatus { get; private set; } = string.Empty;

        // ── 当前战斗观战交流室状态（Match 587/588）──────────

        public ulong ActiveBattleId { get; private set; }
        public bool ChatEnabled { get; private set; }
        public bool BattleEnded { get; private set; }
        public ulong LatestSeq { get; private set; }
        public bool Sending => _sending;
        public string LastError { get; private set; } = string.Empty;
        public uint LastErrorTipId { get; private set; }
        public IReadOnlyList<BattleSpectateChatEntry> Messages => _messages;

        public ulong PlayerId => _net?.PlayerId ?? 0UL;

        public event Action SettingChanged;
        public event Action ChatChanged;

        public BattleSpectateChatClient(
            IBattleTransport transport,
            Func<object> connectionIdentity = null,
            Func<double> clock = null,
            RpcGuard guard = null)
        {
            _net = transport ?? throw new ArgumentNullException(nameof(transport));
            _connectionIdentity = connectionIdentity ?? (() => _net);
            _clock = clock ?? (() => 0.0);
            _guard = guard;
            _lastConnectionIdentity = _connectionIdentity();
            _net.Disconnected += HandleDisconnected;
        }

        public static BattleSpectateChatClient Attach(
            IBattleTransport transport,
            Func<object> connectionIdentity = null,
            Func<double> clock = null,
            RpcGuard guard = null)
        {
            var client = new BattleSpectateChatClient(transport, connectionIdentity, clock, guard);
            Instance = client;
            return client;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _net.Disconnected -= HandleDisconnected;
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        public double CooldownRemainingSeconds()
        {
            double remain = _cooldownUntilLocal - _clock();
            return remain > 0.0 ? remain : 0.0;
        }

        public void Tick(double nowSeconds)
        {
            if (_disposed) return;
            ObserveConnection();
            if (!_pollingActive || ActiveBattleId == 0UL || !ChatEnabled || BattleEnded) return;
            if (!_net.IsReady || PlayerId == 0UL || _pulling) return;
            if (nowSeconds >= _nextPollAt)
            {
                _nextPollAt = nowSeconds + PollIntervalSeconds;
                Pull(ActiveBattleId);
            }
        }

        /// <summary>切换当前战斗/观战交流上下文；切场或关闭时清空旧场消息与轮询态。</summary>
        public void SyncBattleContext(ulong battleId, bool chatEnabled, bool pollingActive)
        {
            if (_disposed) return;
            ObserveConnection();

            bool battleChanged = ActiveBattleId != battleId;
            bool enabledChanged = ChatEnabled != chatEnabled;
            _pollingActive = pollingActive && battleId != 0UL && chatEnabled;

            if (battleChanged)
            {
                ActiveBattleId = battleId;
                ChatEnabled = chatEnabled;
                BattleEnded = false;
                LatestSeq = 0UL;
                _cooldownUntilLocal = 0.0;
                _sending = false;
                _pulling = false;
                LastError = string.Empty;
                LastErrorTipId = 0u;
                _messages.Clear();
                _seenSeqs.Clear();
                _nextPollAt = 0.0;
                ChatChanged?.Invoke();
                if (_pollingActive && _net.IsReady && PlayerId != 0UL)
                {
                    _nextPollAt = _clock() + PollIntervalSeconds;
                    Pull(battleId);
                }
                return;
            }

            if (enabledChanged)
            {
                ChatEnabled = chatEnabled;
                if (!chatEnabled)
                {
                    _pollingActive = false;
                    LastError = string.Empty;
                    LastErrorTipId = 0u;
                }
                ChatChanged?.Invoke();
            }
            if (_pollingActive && !_pulling && _nextPollAt <= 0.0 && _net.IsReady && PlayerId != 0UL)
            {
                _nextPollAt = _clock() + PollIntervalSeconds;
                Pull(battleId);
            }
        }

        public void ClearBattleContext() => SyncBattleContext(0UL, false, false);

        public void SetPollingActive(bool active)
        {
            if (_disposed) return;
            _pollingActive = active && ActiveBattleId != 0UL && ChatEnabled && !BattleEnded;
            if (_pollingActive && !_pulling && _net.IsReady && PlayerId != 0UL && _clock() >= _nextPollAt)
            {
                _nextPollAt = _clock() + PollIntervalSeconds;
                Pull(ActiveBattleId);
            }
        }

        // ── 个人设置（589/590）──────────────────────────────

        public bool RefreshSetting()
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL) return false;
            if (_settingLoading) return false;
            if (BudgetRefusal(SceneSceneClientPlayerRpc.GetSpectateChatSettingMessageId) != null) return false; // 打开面板时的后台读取，被挡住不打扰玩家

            int gen = _generation;
            ulong player = PlayerId;
            _settingLoading = true;

            _net.Call(SceneSceneClientPlayerRpc.GetSpectateChatSettingMessageId,
                new GetSpectateChatSettingRequest(),
                GetSpectateChatSettingResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _settingLoading = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        SettingStatus = DescribeTip(resp.ErrorMessage);
                        SettingChanged?.Invoke();
                        return;
                    }
                    if (resp != null)
                    {
                        Preference = resp.Preference;
                        EffectiveAllowSpectateChat = resp.EffectiveAllow;
                        SettingLoaded = true;
                        SettingStatus = string.Empty;
                        SettingChanged?.Invoke();
                    }
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _settingLoading = false;
                    SettingStatus = DescribeTransport(UiText.Get(UiTextIds.GAME_BATTLE_0181), err);
                    SettingChanged?.Invoke();
                });
            return true;
        }

        public bool SetAllowSpectateChat(bool allow)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL)
            {
                SettingStatus = NotInGameMessage;
                SettingChanged?.Invoke();
                return false;
            }
            if (_settingSaving) return false;
            string refusal = BudgetRefusal(SceneSceneClientPlayerRpc.SetSpectateChatSettingMessageId);
            if (refusal != null)
            {
                SettingStatus = refusal;
                SettingChanged?.Invoke();
                return false;
            }

            int gen = _generation;
            ulong player = PlayerId;
            _settingSaving = true;
            SettingStatus = UiText.Get(UiTextIds.GAME_BATTLE_0182);
            SettingChanged?.Invoke();

            var pref = allow
                ? eSpectateChatPreference.SpectateChatPrefAllow
                : eSpectateChatPreference.SpectateChatPrefForbid;

            _net.Call(SceneSceneClientPlayerRpc.SetSpectateChatSettingMessageId,
                new SetSpectateChatSettingRequest { Preference = pref },
                SetSpectateChatSettingResponse.Parser,
                resp =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _settingSaving = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        SettingStatus = DescribeTip(resp.ErrorMessage);
                        SettingChanged?.Invoke();
                        return;
                    }
                    if (resp != null)
                    {
                        Preference = resp.Preference;
                        EffectiveAllowSpectateChat = resp.EffectiveAllow;
                        SettingLoaded = true;
                        SettingStatus = EffectiveAllowSpectateChat
                            ? UiText.Get(UiTextIds.GAME_BATTLE_0183)
                            : UiText.Get(UiTextIds.GAME_BATTLE_0184);
                        SettingChanged?.Invoke();
                    }
                },
                err =>
                {
                    if (!IsCurrent(gen, player)) return;
                    _settingSaving = false;
                    SettingStatus = DescribeTransport(UiText.Get(UiTextIds.GAME_BATTLE_0185), err);
                    SettingChanged?.Invoke();
                });
            return true;
        }

        // ── 战斗观战交流室（587/588）────────────────────────

        public bool Send(ulong battleId, string rawContent)
        {
            if (_disposed) return false;
            ObserveConnection();
            if (!_net.IsReady || PlayerId == 0UL)
            {
                FailChatLocal(NotInGameMessage);
                return false;
            }
            if (battleId == 0UL || battleId != ActiveBattleId)
            {
                FailChatLocal(UiText.Get(UiTextIds.GAME_BATTLE_0186));
                return false;
            }
            if (!ChatEnabled)
            {
                FailChatLocal(UiText.Get(UiTextIds.GAME_BATTLE_0187));
                return false;
            }
            if (BattleEnded)
            {
                FailChatLocal(UiText.Get(UiTextIds.GAME_BATTLE_0188));
                return false;
            }
            string trimmed = (rawContent ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                FailChatLocal(UiText.Get(UiTextIds.GAME_BATTLE_0189));
                return false;
            }
            if (System.Text.Encoding.UTF8.GetByteCount(trimmed) > MaxContentBytes)
            {
                FailChatLocal(UiText.Get(UiTextIds.GAME_BATTLE_0190));
                return false;
            }
            if (_sending) return false;
            string refusal = BudgetRefusal(MatchServiceRpc.SendBattleSpectateChatMessageId);
            if (refusal != null)
            {
                FailChatLocal(refusal);
                return false;
            }

            int gen = _generation;
            ulong player = PlayerId;
            _sending = true;
            LastError = string.Empty;
            LastErrorTipId = 0u;
            ChatChanged?.Invoke();

            _net.Call(MatchServiceRpc.SendBattleSpectateChatMessageId,
                new SendBattleSpectateChatRequest { BattleId = battleId, Content = trimmed },
                SendBattleSpectateChatResponse.Parser,
                resp =>
                {
                    if (!IsCurrentBattle(gen, player, battleId)) return;
                    _sending = false;
                    if (resp != null)
                    {
                        UpdateCooldown(resp.CooldownUntilMs, resp.ServerTimeMs);
                        if (resp.BattleEnded)
                        {
                            BattleEnded = true;
                            _pollingActive = false;
                        }
                        if (!resp.Enabled && HasTip(resp.ErrorMessage) &&
                            resp.ErrorMessage.Id == (uint)match_error.KMatchSpectateChatDisabled)
                        {
                            ChatEnabled = false;
                            _pollingActive = false;
                        }
                        if (resp.Message != null)
                        {
                            AppendMessage(BattleSpectateChatEntry.FromProto(resp.Message));
                        }
                    }
                    if (HasTip(resp?.ErrorMessage))
                    {
                        LastErrorTipId = resp.ErrorMessage.Id;
                        LastError = DescribeTip(resp.ErrorMessage);
                        ChatChanged?.Invoke();
                        return;
                    }
                    LastError = string.Empty;
                    LastErrorTipId = 0u;
                    ChatChanged?.Invoke();
                },
                err =>
                {
                    if (!IsCurrentBattle(gen, player, battleId)) return;
                    _sending = false;
                    LastErrorTipId = 0u;
                    LastError = DescribeTransport(UiText.Get(UiTextIds.GAME_BATTLE_0191), err);
                    ChatChanged?.Invoke();
                });
            return true;
        }

        public bool Pull(ulong battleId, ulong afterSeq = 0UL)
        {
            if (_disposed || battleId == 0UL) return false;
            ObserveConnection();
            if (battleId != ActiveBattleId) return false;
            if (!_net.IsReady || PlayerId == 0UL || _pulling) return false;
            if (BudgetRefusal(MatchServiceRpc.PullBattleSpectateChatMessageId) != null) return false; // 轮询被挡住就等下一拍

            int gen = _generation;
            ulong player = PlayerId;
            _pulling = true;
            ulong effAfter = afterSeq != 0UL ? afterSeq : LatestSeq;

            _net.Call(MatchServiceRpc.PullBattleSpectateChatMessageId,
                new PullBattleSpectateChatRequest
                {
                    BattleId = battleId,
                    AfterSeq = effAfter,
                    Limit = DefaultPullLimit,
                },
                PullBattleSpectateChatResponse.Parser,
                resp =>
                {
                    if (!IsCurrentBattle(gen, player, battleId)) return;
                    _pulling = false;
                    if (HasTip(resp?.ErrorMessage))
                    {
                        if (resp.ErrorMessage.Id == (uint)match_error.KMatchBattleNotWatchable)
                        {
                            BattleEnded = true;
                            _pollingActive = false;
                            ChatChanged?.Invoke();
                        }
                        return;
                    }
                    if (resp == null) return;
                    ChatEnabled = resp.Enabled;
                    if (resp.BattleEnded)
                    {
                        BattleEnded = true;
                        _pollingActive = false;
                    }
                    if (!resp.Enabled)
                    {
                        _pollingActive = false;
                    }
                    UpdateCooldown(resp.CooldownUntilMs, resp.ServerTimeMs);
                    if (resp.LatestSeq > LatestSeq) LatestSeq = resp.LatestSeq;
                    if (resp.Messages != null)
                    {
                        for (int i = 0; i < resp.Messages.Count; i++)
                        {
                            AppendMessage(BattleSpectateChatEntry.FromProto(resp.Messages[i]));
                        }
                    }
                    ChatChanged?.Invoke();
                },
                _ =>
                {
                    if (!IsCurrentBattle(gen, player, battleId)) return;
                    _pulling = false;
                });
            return true;
        }

        // ── 内部工具 ────────────────────────────────────────

        // 自己那条由发送应答先到，它前面可能还有别人的消息没拉过来：按序号插到该在的位置，拉取水位只在没有空档时跟着走，
        // 否则下一次从自己这条之后拉起，空档里别人的消息就再也看不到了。
        private void AppendMessage(BattleSpectateChatEntry entry)
        {
            if (entry == null || !_seenSeqs.Add(entry.Seq)) return;
            int at = _messages.Count;
            while (at > 0 && _messages[at - 1].Seq > entry.Seq) at--;
            _messages.Insert(at, entry);
            if (entry.Seq == LatestSeq + 1UL) LatestSeq = entry.Seq;
            if (_messages.Count > MaxRetainedMessages)
            {
                int remove = _messages.Count - MaxRetainedMessages;
                for (int i = 0; i < remove; i++) _seenSeqs.Remove(_messages[i].Seq);
                _messages.RemoveRange(0, remove);
            }
        }

        private void UpdateCooldown(ulong cooldownUntilMs, ulong serverTimeMs)
        {
            if (cooldownUntilMs == 0UL || serverTimeMs == 0UL || cooldownUntilMs <= serverTimeMs) return;
            double deltaSec = (cooldownUntilMs - serverTimeMs) / 1000.0;
            double target = _clock() + deltaSec;
            if (target > _cooldownUntilLocal) _cooldownUntilLocal = target;
        }

        private void FailChatLocal(string message)
        {
            LastError = message ?? string.Empty;
            LastErrorTipId = 0u;
            ChatChanged?.Invoke();
        }

        /// <summary>
        /// 熔断或限流会不会挡住这次调用：挡住时返回给玩家看的原因，放行返回 null。只看不占——
        /// 这个 RpcGuard 是全客户端共用的，配额与熔断后的探测名额由 GameClient.CallMethod 统一占、等应答回来再还。
        /// 这里先占一次的话，配额只剩一半；熔断冷却后唯一的探测名额还会被占走却没有发包，也就没人归还，
        /// 整个 match 服务域（排队、赛事、观战）从此一直被拒，直到断线重连。
        /// </summary>
        private string BudgetRefusal(uint messageId)
        {
            if (_guard == null) return null;
            if (_guard.IsCircuitOpen(messageId)) return UiText.Get(UiTextIds.GAME_JIANGHU_0080);
            return _guard.IsRateLimited(messageId) ? UiText.Get(UiTextIds.GAME_JIANGHU_0079) : null;
        }

        private void ObserveConnection()
        {
            object current = _connectionIdentity();
            if (!Equals(current, _lastConnectionIdentity))
            {
                _lastConnectionIdentity = current;
                ResetSessionState();
            }
        }

        private void HandleDisconnected()
        {
            ResetSessionState();
        }

        private void ResetSessionState()
        {
            _generation++;
            _settingLoading = false;
            _settingSaving = false;
            _sending = false;
            _pulling = false;
            _pollingActive = false;
            _nextPollAt = 0.0;
            _cooldownUntilLocal = 0.0;
            // 换了角色：上一个角色的开关不能留在界面上，回到缺省值等重新读取
            Preference = eSpectateChatPreference.SpectateChatPrefUnspecified;
            EffectiveAllowSpectateChat = true;
            SettingLoaded = false;
            SettingStatus = string.Empty;
            ActiveBattleId = 0UL;
            ChatEnabled = false;
            BattleEnded = false;
            LatestSeq = 0UL;
            LastError = string.Empty;
            LastErrorTipId = 0u;
            _messages.Clear();
            _seenSeqs.Clear();
            SettingChanged?.Invoke();
            ChatChanged?.Invoke();
        }

        private bool IsCurrent(int generation, ulong playerId)
        {
            if (_disposed) return false;
            ObserveConnection();
            return _generation == generation && PlayerId == playerId && playerId != 0UL;
        }

        // 换到另一场之后，上一场的发送与拉取应答整条丢弃：在途标记、错误提示、消息都已经是新一场的了。
        private bool IsCurrentBattle(int generation, ulong playerId, ulong battleId) =>
            IsCurrent(generation, playerId) && battleId == ActiveBattleId;

        private static bool HasTip(TipInfoMessage tip) => tip != null && tip.Id != 0u;

        public static string DescribeTip(TipInfoMessage tip)
        {
            if (tip == null || tip.Id == 0u) return string.Empty;
            switch (tip.Id)
            {
                case (uint)match_error.KMatchSpectateChatDisabled:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0187);
                case (uint)match_error.KMatchSpectateChatEnded:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0188);
                case (uint)match_error.KMatchSpectateChatCooldown:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0192);
                case (uint)match_error.KMatchSpectateChatRoomBusy:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0193);
                case (uint)match_error.KMatchSpectateChatContentRejected:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0194);
                case (uint)match_error.KMatchSpectateChatCheckUnavailable:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0195);
                case (uint)match_error.KMatchBattleNotWatchable:
                    return UiText.Get(UiTextIds.GAME_BATTLE_0196);
                case (uint)common_error.KRateLimitExceeded:
                    return UiText.Get(UiTextIds.GAME_JIANGHU_0079);
                case (uint)common_error.KServiceUnavailable:
                case (uint)match_error.KMatchInternal:
                    return UiText.Get(UiTextIds.GAME_JIANGHU_0080);
                default:
                    return UiText.Format(UiTextIds.GAME_BATTLE_0197,tip.Id);
            }
        }

        // 熔断与服务端信封拒绝走的是同一条字符串错误通道（"circuit open"、"server tip=N"），翻成玩家看得懂的提示。
        private static string DescribeTransport(string prefix, string err)
        {
            if (string.IsNullOrWhiteSpace(err)) return prefix;
            if (err == RpcGuard.CircuitOpenError) return UiText.Get(UiTextIds.GAME_JIANGHU_0080);
            if (RpcStatus.TryParseLegacyServerTip(err, out uint tipId)) return DescribeTip(new TipInfoMessage { Id = tipId });
            return UiText.Format(UiTextIds.COMMON_LABEL_VALUE_FMT, prefix, err);
        }
    }
}
