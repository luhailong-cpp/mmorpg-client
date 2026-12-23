using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using Teampb;

namespace MmorpgClient.Game.Team.Voice
{
    /// <summary>
    /// 组队实时语音纯 C# 协调器（零 UnityEngine 依赖，便于 EditMode 全覆盖单测）：
    /// - 订阅 <see cref="TeamClient"/> 权威快照与传输层断线事件，离队 / 被踢 / 换队 / 解散 / 断线 / 换角立即自动退房；
    /// - 严禁自动静默开麦，仅允许玩家显式点击触发 <see cref="JoinVoice"/>（满足标准 WebGL User-Gesture 与商店隐私合规）；
    /// - 所有异步回调（wx.login / RequestTeamVoiceToken RPC / SDK Join）均按 (Generation, PlayerId, Connection, TeamId, Epoch) 五重校验，
    ///   杜绝迟到回包误入已退出的语音房。
    /// </summary>
    public sealed class TeamVoiceClient : IDisposable
    {
        private static readonly IReadOnlyList<ulong> EmptySpeakingPlayers = Array.Empty<ulong>();
        private const string ParticipantIdentityPrefix = "p_";

        private readonly TeamClient _team;
        private readonly IBattleTransport _net;
        private readonly ITeamVoiceChannel _channel;
        private readonly Func<object> _connectionIdentity;
        private readonly bool _ownsChannel;
        private readonly List<ulong> _speakingPlayerIds = new List<ulong>();

        private object _observedConnection;
        private int _generation;
        private bool _disposed;
        private bool _desiredMicMuted;
        private bool _desiredSpeakerMuted;
        private bool _autoMutedOnPause;
        private TeamVoiceConnectionState _state = TeamVoiceConnectionState.Disconnected;

        public TeamVoicePlatform Platform => _channel.Platform;
        public bool IsChannelSupported => !_disposed && _channel.IsSupported;
        public bool CanShowEntry => !_disposed && _channel.IsSupported && _team.HasTeam &&
                                    _team.Snapshot.VoiceSupported && _team.ServiceAvailable;
        public TeamVoiceConnectionState State => _state;
        public bool IsActive => _state == TeamVoiceConnectionState.Preparing ||
                                _state == TeamVoiceConnectionState.Connecting ||
                                _state == TeamVoiceConnectionState.Connected;
        public bool IsConnected => _state == TeamVoiceConnectionState.Connected;
        public bool IsMicMuted => _desiredMicMuted;
        public bool IsSpeakerMuted => _desiredSpeakerMuted;
        public ulong ActiveTeamId { get; private set; }
        public ulong ActiveMembershipEpoch { get; private set; }
        public long TokenExpireAtMs { get; private set; }
        public string Status { get; private set; } = string.Empty;
        public IReadOnlyList<ulong> SpeakingPlayerIds => _speakingPlayerIds.Count == 0 ? EmptySpeakingPlayers : _speakingPlayerIds;

        public event Action Changed;
        /// <summary>
        /// 可选的订阅者异常接收器；注入后隔离单个界面回调异常，防止语音通知链中断 TeamClient 或其余面板刷新。
        /// </summary>
        public Action<Exception> SubscriberErrorHandler { get; set; }

        private void NotifyChanged()
        {
            var handlers = Changed;
            if (handlers == null) return;
            var errorHandler = SubscriberErrorHandler;
            if (errorHandler == null)
            {
                handlers.Invoke();
                return;
            }
            foreach (Delegate entry in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)entry)();
                }
                catch (Exception ex)
                {
                    errorHandler(ex);
                }
            }
        }

        public TeamVoiceClient(
            TeamClient team,
            IBattleTransport net,
            ITeamVoiceChannel channel,
            Func<object> connectionIdentity = null,
            bool ownsChannel = false)
        {
            _team = team ?? throw new ArgumentNullException(nameof(team));
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _channel = channel ?? NullTeamVoiceChannel.Instance;
            _connectionIdentity = connectionIdentity ?? (() => _net);
            _ownsChannel = ownsChannel && !ReferenceEquals(_channel, NullTeamVoiceChannel.Instance);
            _observedConnection = _connectionIdentity();

            _team.Changed += HandleTeamChanged;
            _net.Disconnected += HandleDisconnected;
            _channel.ConnectionStateChanged += HandleChannelStateChanged;
            _channel.ActiveSpeakersChanged += HandleActiveSpeakersChanged;
        }

        /// <summary>玩家显式点击“开启语音”时调用；自动获取前置元数据 → 向服务端鉴权拿短期凭证 → 加入本端语音通道。</summary>
        public bool JoinVoice()
        {
            ObserveConnection();
            if (!CanShowEntry || IsActive || !_net.IsReady || _net.PlayerId == 0)
                return false;

            ulong expectedTeamId = _team.Snapshot.TeamId;
            ulong expectedEpoch = _team.Snapshot.MembershipEpoch;
            ulong playerId = _net.PlayerId;
            object connection = _observedConnection;
            int generation = ++_generation;

            ActiveTeamId = expectedTeamId;
            ActiveMembershipEpoch = expectedEpoch;
            _autoMutedOnPause = false;
            _state = TeamVoiceConnectionState.Preparing;
            Status = TeamVoiceStrings.Preparing;

            _channel.PrepareJoinMetadata(
                loginCode =>
                {
                    if (!IsStillValidSession(generation, playerId, connection, expectedTeamId, expectedEpoch))
                        return;
                    RequestTokenAndJoin(generation, playerId, connection, expectedTeamId, expectedEpoch, loginCode ?? string.Empty);
                },
                error =>
                {
                    if (!IsStillValidSession(generation, playerId, connection, expectedTeamId, expectedEpoch))
                        return;
                    ResetActiveRoom();
                    SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.PrepareFailed(error));
                });
            if (!_disposed && generation == _generation && _state == TeamVoiceConnectionState.Preparing)
                NotifyChanged();
            return true;
        }

        /// <summary>主动退出或被队伍状态变化强制退出语音房。</summary>
        public void LeaveVoice(string statusMessage = "")
        {
            if (_disposed) return;
            ++_generation;
            bool wasActive = IsActive || ActiveTeamId != 0 || _channel.ConnectionState != TeamVoiceConnectionState.Disconnected;
            ResetActiveRoom();
            if (wasActive)
            {
                _channel.Leave();
            }
            SetState(TeamVoiceConnectionState.Disconnected, statusMessage ?? string.Empty);
        }

        public void ToggleMicMuted()
        {
            if (_disposed) return;
            _autoMutedOnPause = false;
            _desiredMicMuted = !_desiredMicMuted;
            _channel.SetMicMuted(_desiredMicMuted);
            NotifyChanged();
        }

        public void ToggleSpeakerMuted()
        {
            if (_disposed) return;
            _desiredSpeakerMuted = !_desiredSpeakerMuted;
            _channel.SetSpeakerMuted(_desiredSpeakerMuted);
            NotifyChanged();
        }

        /// <summary>切后台自动临时闭麦（防隐私热麦泄露），回前台恢复先前状态。</summary>
        public void HandleApplicationPause(bool paused)
        {
            if (_disposed || !IsConnected) return;
            if (paused)
            {
                if (!_desiredMicMuted)
                {
                    _autoMutedOnPause = true;
                    _channel.SetMicMuted(true);
                    NotifyChanged();
                }
            }
            else if (_autoMutedOnPause)
            {
                _autoMutedOnPause = false;
                _channel.SetMicMuted(_desiredMicMuted);
                NotifyChanged();
            }
        }

        public void ObserveConnection()
        {
            if (_disposed) return;
            object current = _connectionIdentity();
            if (ReferenceEquals(current, _observedConnection)) return;
            _observedConnection = current;
            Reset();
        }

        public void Reset()
        {
            if (_disposed) return;
            LeaveVoice(string.Empty);
        }

        public bool IsPlayerSpeaking(ulong playerId)
        {
            if (playerId == 0) return false;
            for (int i = 0; i < _speakingPlayerIds.Count; i++)
                if (_speakingPlayerIds[i] == playerId) return true;
            return false;
        }

        public static bool TryParseParticipantPlayerId(string identity, out ulong playerId)
        {
            playerId = 0;
            if (string.IsNullOrWhiteSpace(identity)) return false;
            string trimmed = identity.Trim();
            if (trimmed.StartsWith(ParticipantIdentityPrefix, StringComparison.Ordinal))
                trimmed = trimmed.Substring(ParticipantIdentityPrefix.Length);
            return ulong.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out playerId) && playerId != 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ++_generation;
            _team.Changed -= HandleTeamChanged;
            _net.Disconnected -= HandleDisconnected;
            _channel.ConnectionStateChanged -= HandleChannelStateChanged;
            _channel.ActiveSpeakersChanged -= HandleActiveSpeakersChanged;
            _channel.Leave();
            if (_ownsChannel) _channel.Dispose();
            ResetActiveRoom();
        }

        private void RequestTokenAndJoin(
            int generation,
            ulong playerId,
            object connection,
            ulong expectedTeamId,
            ulong expectedEpoch,
            string minigameLoginCode)
        {
            SetState(TeamVoiceConnectionState.Connecting, TeamVoiceStrings.RequestingToken);
            var req = new RequestTeamVoiceTokenRequest
            {
                ExpectedTeamId = expectedTeamId,
                Platform = _channel.Platform,
                MinigameLoginCode = minigameLoginCode,
            };
            _net.Call(
                MessageIds.RequestTeamVoiceToken,
                req,
                RequestTeamVoiceTokenResponse.Parser,
                resp =>
                {
                    if (!IsStillValidSession(generation, playerId, connection, expectedTeamId, expectedEpoch))
                        return;
                    if (resp == null || (resp.ErrorMessage != null && resp.ErrorMessage.Id != 0))
                    {
                        uint tipId = resp?.ErrorMessage?.Id ?? 0;
                        ResetActiveRoom();
                        SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.FormatServerTip(tipId));
                        return;
                    }
                    if (resp.TeamId != expectedTeamId || resp.Platform != _channel.Platform)
                    {
                        ResetActiveRoom();
                        SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.MismatchedTeam);
                        return;
                    }
                    ActiveMembershipEpoch = resp.MembershipEpoch != 0 ? resp.MembershipEpoch : expectedEpoch;
                    TokenExpireAtMs = resp.ExpireAtMs;
                    var joinReq = TeamVoiceJoinRequest.FromProto(resp, _desiredMicMuted, _desiredSpeakerMuted);
                    _channel.Join(joinReq, result =>
                    {
                        if (!IsStillValidSession(generation, playerId, connection, expectedTeamId, ActiveMembershipEpoch))
                        {
                            // 迟到进房成功时必须立即补发 Leave，杜绝离队/换队后声音串房。
                            if (result.Succeeded) _channel.Leave();
                            return;
                        }
                        if (result.Succeeded)
                        {
                            SetState(TeamVoiceConnectionState.Connected, TeamVoiceStrings.Connected);
                        }
                        else
                        {
                            ResetActiveRoom();
                            SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.JoinFailed(result.ErrorMessage));
                        }
                    });
                },
                error =>
                {
                    if (!IsStillValidSession(generation, playerId, connection, expectedTeamId, expectedEpoch))
                        return;
                    ResetActiveRoom();
                    SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.TokenFailed(error));
                });
        }

        private void HandleTeamChanged()
        {
            if (_disposed) return;
            if (IsActive)
            {
                bool stillSameTeam = _team.HasTeam &&
                                     _team.Snapshot.TeamId == ActiveTeamId &&
                                     _team.Snapshot.MembershipEpoch == ActiveMembershipEpoch &&
                                     _team.Snapshot.VoiceSupported &&
                                     _team.ServiceAvailable;
                if (!stillSameTeam)
                {
                    LeaveVoice(TeamVoiceStrings.TeamChangedLeft);
                    return;
                }
            }
            NotifyChanged();
        }

        private void HandleDisconnected()
        {
            if (_disposed) return;
            _observedConnection = _connectionIdentity();
            LeaveVoice(TeamVoiceStrings.DisconnectedLeft);
        }

        private void HandleChannelStateChanged(TeamVoiceConnectionState next, string reason)
        {
            if (_disposed) return;
            if (next == TeamVoiceConnectionState.Disconnected && IsActive)
            {
                ++_generation;
                ResetActiveRoom();
                SetState(TeamVoiceConnectionState.Disconnected, string.IsNullOrEmpty(reason) ? TeamVoiceStrings.ChannelDisconnected : reason);
            }
            else if (next == TeamVoiceConnectionState.Failed && IsActive)
            {
                ++_generation;
                ResetActiveRoom();
                SetState(TeamVoiceConnectionState.Failed, TeamVoiceStrings.Interrupted(reason));
            }
        }

        private void HandleActiveSpeakersChanged(IReadOnlyList<string> identities)
        {
            if (_disposed) return;
            _speakingPlayerIds.Clear();
            if (identities != null)
            {
                for (int i = 0; i < identities.Count; i++)
                {
                    if (TryParseParticipantPlayerId(identities[i], out ulong pid) && !_speakingPlayerIds.Contains(pid))
                        _speakingPlayerIds.Add(pid);
                }
            }
            NotifyChanged();
        }

        private bool IsStillValidSession(int generation, ulong playerId, object connection, ulong teamId, ulong epoch)
        {
            return !_disposed &&
                   generation == _generation &&
                   _net.IsReady &&
                   _net.PlayerId == playerId &&
                   ReferenceEquals(connection, _connectionIdentity()) &&
                   _team.HasTeam &&
                   _team.Snapshot.TeamId == teamId &&
                   _team.Snapshot.MembershipEpoch == epoch &&
                   _team.Snapshot.VoiceSupported;
        }

        private void ResetActiveRoom()
        {
            ActiveTeamId = 0;
            ActiveMembershipEpoch = 0;
            TokenExpireAtMs = 0;
            _autoMutedOnPause = false;
            _speakingPlayerIds.Clear();
        }

        private void SetState(TeamVoiceConnectionState next, string status)
        {
            _state = next;
            Status = status ?? string.Empty;
            NotifyChanged();
        }
    }
}
