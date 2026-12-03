using System;
using System.Collections.Generic;
using System.Globalization;
using Friendpb;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;
using MmorpgClient.World;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Team
{
    public enum TeamInvitationSource { Friends, Nearby, Online, Chat }

    /// <summary>
    /// Invitation candidates come only from the friend service, AOI, received chat, or the
    /// server's explicitly acknowledged online directory. This class never sends invitations.
    /// </summary>
    public sealed partial class TeamInvitationDirectory : IDisposable
    {
        public const int PageSize = 20;
        public const float RequestIntervalSeconds = 2.5f;
        public static string RecoveryMessage => UiText.Get(UiTextIds.GAME_TEAM_0134);
        private readonly IBattleTransport _net;
        private readonly Func<object> _identity;
        private readonly Func<bool> _ready;
        private readonly Func<TeamInvitationSource, IEnumerable<TeamRole>> _local;
        private readonly Func<ulong, TeamRole> _resolve;
        private readonly Func<float> _clock;
        private readonly List<TeamRole> _candidates = new List<TeamRole>();
        private readonly HashSet<ulong> _chatPlayers = new HashSet<ulong>();
        private readonly Dictionary<ulong, TeamRole> _profiles = new Dictionary<ulong, TeamRole>();
        private object _connection;
        private ulong _player;
        private int _session, _view;
        private bool _disposed, _requestBusy, _queued, _appendQueued;
        private float _lastRequest = float.NegativeInfinity;
        private string _nextCursor = "";

        public TeamInvitationSource Source { get; private set; } = TeamInvitationSource.Friends;
        public IReadOnlyList<TeamRole> Candidates { get; }
        public bool IsLoading { get; private set; }
        public bool HasMore => Source == TeamInvitationSource.Online && _nextCursor.Length > 0;
        public bool RequiresReconnect { get; private set; }
        public string Query { get; private set; } = "";
        public string Status { get; private set; } = UiText.Get(UiTextIds.GAME_TEAM_0135);
        public event Action Changed;

        /// <summary>Pure data seam; callbacks run on the transport's Unity main thread.</summary>
        public TeamInvitationDirectory(IBattleTransport net, Func<object> connectionIdentity = null,
            Func<TeamInvitationSource, IEnumerable<TeamRole>> localCandidates = null,
            Func<ulong, TeamRole> resolveRole = null, Func<float> clock = null, Func<bool> ready = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _identity = connectionIdentity ?? (() => net);
            _local = localCandidates ?? (_ => Array.Empty<TeamRole>());
            _resolve = resolveRole ?? (id => new TeamRole { PlayerId = id, IsOnline = false, OnlineStatusKnown = false });
            _ready = ready ?? (() => _net.IsReady && _net.PlayerId != 0);
            if (clock == null)
            {
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                _clock = () => (float)stopwatch.Elapsed.TotalSeconds;
            }
            else _clock = clock;
            _connection = _identity(); _player = _net.PlayerId;
            Candidates = _candidates.AsReadOnly();
            _net.Disconnected += OnDisconnected;
        }

        /// <summary>Call each frame. Also drains coalesced refreshes after the read throttle.</summary>
        public void ObserveConnection()
        {
            if (_disposed) return;
            object connection = _identity();
            if (!ReferenceEquals(connection, _connection))
            {
                _connection = connection; _requestBusy = false; RequiresReconnect = false;
                _lastRequest = float.NegativeInfinity;
                Reset();
            }
            else if (_player != _net.PlayerId) Reset();
            Drain();
        }

        public void Reset()
        {
            if (_disposed) return;
            // A cancelled zero-id reply can otherwise be mistaken for a new call on this connection.
            if (_requestBusy) RequiresReconnect = true;
            ++_session; ++_view; _player = _net.PlayerId;
            _requestBusy = _queued = _appendQueued = IsLoading = false;
            Query = _nextCursor = "";
            _candidates.Clear(); _chatPlayers.Clear(); _profiles.Clear();
            Publish(RequiresReconnect ? RecoveryMessage : UiText.Get(UiTextIds.GAME_TEAM_0136));
        }

        private void OnDisconnected()
        {
            _connection = _identity(); _requestBusy = false; RequiresReconnect = false;
            _lastRequest = float.NegativeInfinity;
            Reset();
        }

        public void RememberChatPlayer(ulong playerId)
        {
            ObserveConnection();
            if (!_disposed && _ready() && playerId != 0 && playerId != _net.PlayerId)
                _chatPlayers.Add(playerId);
        }

        public void Refresh(TeamInvitationSource source, string query = "")
        {
            ObserveConnection();
            if (_disposed) return;
            ++_view; Source = source; Query = (query ?? "").Trim();
            _candidates.Clear(); _nextCursor = ""; _queued = _appendQueued = IsLoading = false;
            if (!_ready()) { Publish(UiText.Get(UiTextIds.GAME_TEAM_0137)); return; }
            if (Query.Length > 64) { Publish(UiText.Get(UiTextIds.GAME_TEAM_0138)); return; }
            if (source == TeamInvitationSource.Nearby || source == TeamInvitationSource.Chat)
            {
                ReadLocal(); return;
            }
            if (RequiresReconnect) { Publish(RecoveryMessage); return; }
            _queued = IsLoading = true;
            Publish(UiText.Get(UiTextIds.GAME_TEAM_0139) + SourceName(source) + UiText.Get(UiTextIds.GAME_TEAM_0140));
            Drain();
        }

        public void LoadMore()
        {
            ObserveConnection();
            if (_disposed || !HasMore || IsLoading || !_ready() || RequiresReconnect) return;
            _queued = _appendQueued = IsLoading = true;
            Publish(UiText.Get(UiTextIds.GAME_TEAM_0141));
            Drain();
        }

        private void ReadLocal()
        {
            try
            {
                var rows = new List<TeamRole>();
                foreach (var role in _local(Source) ?? Array.Empty<TeamRole>())
                    if (role != null) rows.Add(Enrich(role));
                if (Source == TeamInvitationSource.Chat)
                    foreach (ulong id in _chatPlayers)
                    {
                        var role = Resolve(id);
                        rows.Add(role);
                    }
                AddRows(rows, true);
                Publish(_candidates.Count > 0
                    ? (Source == TeamInvitationSource.Chat ? UiText.Get(UiTextIds.GAME_TEAM_0142) : UiText.Get(UiTextIds.GAME_TEAM_0143))
                    : EmptyStatus());
            }
            catch
            {
                _candidates.Clear(); Publish(UiText.Get(UiTextIds.GAME_TEAM_0144) + SourceName(Source) + UiText.Get(UiTextIds.GAME_TEAM_0145));
            }
        }

        private void Drain()
        {
            if (_disposed || !_queued || _requestBusy || RequiresReconnect || !_ready() ||
                _clock() < _lastRequest + RequestIntervalSeconds) return;
            bool append = _appendQueued;
            _queued = _appendQueued = false;
            int view = _view;
            if (Source == TeamInvitationSource.Friends)
            {
                Request(ClientPlayerFriendRpc.GetFriendListMessageId, new GetFriendListRequest(),
                    GetFriendListResponse.Parser, view, reply =>
                    {
                        if (reply == null) { Fail(UiText.Get(UiTextIds.GAME_TEAM_0146)); return; }
                        if (!AcceptTip(reply.ErrorMessage)) return;
                        var rows = new List<TeamRole>();
                        foreach (var friend in reply.Friends)
                        {
                            var role = Resolve(friend.FriendPlayerId);
                            if (!string.IsNullOrEmpty(friend.Name)) role.Name = friend.Name;
                            if (friend.Level != 0) role.Level = friend.Level;
                            if (friend.ClassId != 0) role.ClassId = friend.ClassId;
                            if (friend.Gender != 0) role.Gender = friend.Gender;
                            role.ZoneId = friend.ZoneId;
                            if (!string.IsNullOrEmpty(friend.AppearanceId) || friend.ClassId != 0 && friend.Gender != 0)
                                role.CharacterId = QdaoCharacterCatalog.ResolveRole(friend.ClassId, friend.Gender, friend.AppearanceId);
                            role.IsOnline = friend.IsOnline;
                            role.OnlineStatusKnown = true;
                            if (role.PlayerId != 0) _profiles[role.PlayerId] = role.Clone();
                            rows.Add(role);
                        }
                        AddRows(rows, true);
                        Publish(_candidates.Count > 0 ? UiText.Get(UiTextIds.GAME_TEAM_0147) : EmptyStatus());
                    });
            }
            else if (Source == TeamInvitationSource.Online)
            {
                string cursor = append ? _nextCursor : "";
                var request = new RecommendFriendsRequest { Limit = PageSize, OnlineOnly = true, Cursor = cursor, Query = Query };
                Request(ClientPlayerFriendRpc.RecommendFriendsMessageId, request, RecommendFriendsResponse.Parser,
                    view, reply =>
                    {
                        if (reply == null) { Fail(UiText.Get(UiTextIds.GAME_TEAM_0148)); return; }
                        if (!AcceptTip(reply.ErrorMessage)) return;
                        // Old servers ignore unknown protobuf fields and return ordinary random recommendations.
                        if (!reply.OnlineDirectory) { Fail(UiText.Get(UiTextIds.GAME_TEAM_0149)); return; }
                        var rows = new List<TeamRole>();
                        foreach (var entry in reply.Candidates)
                        {
                            if (!entry.IsOnline) continue;
                            var role = new TeamRole
                            {
                                PlayerId = entry.CandidatePlayerId, Name = entry.Name, Level = entry.Level,
                                ClassId = entry.ClassId, Gender = entry.Gender, ZoneId = entry.ZoneId, IsOnline = true,
                                CharacterId = !string.IsNullOrEmpty(entry.AppearanceId) || entry.ClassId != 0 && entry.Gender != 0
                                    ? QdaoCharacterCatalog.ResolveRole(entry.ClassId, entry.Gender, entry.AppearanceId) : null,
                            };
                            if (role.PlayerId != 0) _profiles[role.PlayerId] = role.Clone();
                            rows.Add(role);
                        }
                        // Detect a broken cursor instead of presenting an endless load-more loop.
                        if (reply.NextCursor.Length > 0 && reply.NextCursor == cursor)
                        { Fail(UiText.Get(UiTextIds.GAME_TEAM_0150)); return; }
                        _nextCursor = reply.NextCursor;
                        AddRows(rows, false);
                        Publish(_candidates.Count > 0
                            ? (HasMore ? UiText.Get(UiTextIds.GAME_TEAM_0151) : UiText.Get(UiTextIds.GAME_TEAM_0152))
                            : (HasMore ? UiText.Get(UiTextIds.GAME_TEAM_0153) : EmptyStatus()));
                    });
            }
        }

        private void Request<T>(uint messageId, IMessage request, MessageParser<T> parser, int view, Action<T> completed)
            where T : IMessage<T>
        {
            int session = _session; ulong player = _net.PlayerId; object connection = _connection;
            _requestBusy = IsLoading = true; _lastRequest = _clock();
            _net.Call(messageId, request, parser, response =>
            {
                if (!Current(session, player, connection)) return;
                _requestBusy = false;
                if (view == _view) { IsLoading = false; completed(response); }
                Drain();
            }, error =>
            {
                if (!Current(session, player, connection)) return;
                _requestBusy = false;
                if (!DefiniteRejection(error)) RequiresReconnect = true;
                if (RequiresReconnect) _queued = _appendQueued = false;
                if (view == _view || RequiresReconnect && IsLoading)
                {
                    IsLoading = false;
                    Publish(RequiresReconnect ? RecoveryMessage : UiText.Get(UiTextIds.GAME_TEAM_0154));
                }
                Drain();
            });
        }

        private bool Current(int session, ulong player, object connection) => !_disposed && session == _session &&
            player == _net.PlayerId && _ready() && ReferenceEquals(connection, _identity());

        private static bool DefiniteRejection(string error)
        {
            if (error == RpcGuard.CircuitOpenError) return true;
            const string prefix = "server tip=";
            if (string.IsNullOrEmpty(error) || !error.StartsWith(prefix, StringComparison.Ordinal) ||
                !uint.TryParse(error.Substring(prefix.Length), out uint tip)) return false;
            return tip == (uint)common_error.KInvalidParameter || tip == (uint)common_error.KFeatureUnavailable ||
                tip == (uint)common_error.KRateLimitExceeded || tip == (uint)common_error.KMessageSizeExceeded;
        }

        private bool AcceptTip(TipInfoMessage tip)
        {
            if (tip == null || tip.Id == 0) return true;
            Fail(UiText.Get(UiTextIds.GAME_TEAM_0155) + tip.Id + UiText.Get(UiTextIds.GAME_TEAM_0156)); return false;
        }

        private void Fail(string status) { _nextCursor = ""; Publish(status); }

        private TeamRole Resolve(ulong id)
        {
            var role = _resolve(id)?.Clone() ?? new TeamRole { PlayerId = id, IsOnline = false, OnlineStatusKnown = false };
            role.PlayerId = id; return Enrich(role);
        }

        private TeamRole Enrich(TeamRole value)
        {
            var role = value.Clone();
            if (_profiles.TryGetValue(role.PlayerId, out var known))
            {
                if (string.IsNullOrEmpty(role.Name)) role.Name = known.Name;
                if (string.IsNullOrEmpty(role.CharacterId)) role.CharacterId = known.CharacterId;
                if (role.ClassId == 0) role.ClassId = known.ClassId;
                if (role.Gender == 0) role.Gender = known.Gender;
                if (role.Level == 0) role.Level = known.Level;
                // Cached profiles enrich identity only. Earlier friend/online presence cannot
                // establish whether a chat sender is still online when an invitation is sent.
            }
            return role;
        }

        private void AddRows(IEnumerable<TeamRole> rows, bool filter)
        {
            var ids = new HashSet<ulong>();
            foreach (var role in _candidates) ids.Add(role.PlayerId);
            foreach (var role in rows)
                if (role != null && role.PlayerId != 0 && role.PlayerId != _net.PlayerId &&
                    (!filter || Matches(role, Query)) && ids.Add(role.PlayerId)) _candidates.Add(role.Clone());
        }

        public static bool Matches(TeamRole role, string query) => string.IsNullOrEmpty(query) ||
            (role.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            role.PlayerId.ToString(CultureInfo.InvariantCulture).IndexOf(query, StringComparison.Ordinal) >= 0;

        private string EmptyStatus() => Query.Length > 0 ? UiText.Get(UiTextIds.GAME_TEAM_0157) : Source == TeamInvitationSource.Chat
            ? UiText.Get(UiTextIds.GAME_TEAM_0158) : Source == TeamInvitationSource.Nearby
            ? UiText.Get(UiTextIds.GAME_TEAM_0159) : Source == TeamInvitationSource.Friends ? UiText.Get(UiTextIds.GAME_TEAM_0160) : UiText.Get(UiTextIds.GAME_TEAM_0161);

        private static string SourceName(TeamInvitationSource source) => source == TeamInvitationSource.Friends ? UiText.Get(UiTextIds.GAME_TEAM_0162) :
            source == TeamInvitationSource.Nearby ? UiText.Get(UiTextIds.GAME_TEAM_0163) : source == TeamInvitationSource.Chat ? UiText.Get(UiTextIds.GAME_TEAM_0164) : UiText.Get(UiTextIds.GAME_TEAM_0165);

        private void Publish(string status) { Status = status ?? ""; Changed?.Invoke(); }

        public void Dispose()
        {
            if (_disposed) return;
            _net.Disconnected -= OnDisconnected;
            _disposed = true; ++_session; ++_view;
            _queued = _requestBusy = IsLoading = false;
            _candidates.Clear(); _chatPlayers.Clear(); _profiles.Clear(); _nextCursor = "";
        }
    }
}
