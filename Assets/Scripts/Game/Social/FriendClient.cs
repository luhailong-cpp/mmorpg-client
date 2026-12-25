using System;
using System.Collections.Generic;
using System.Linq;
using Friendpb;
using Google.Protobuf;
using MmorpgClient.Game.Battle;
using MmorpgClient.Localization;
using MmorpgClient.Net;
using MmorpgClient.Net.Generated;

namespace MmorpgClient.Game.Social
{
    /// <summary>好友服务的四份名单；可按位组合，表示「哪几份」。</summary>
    [Flags]
    public enum FriendLists
    {
        None = 0,
        Friends = 1,
        Requests = 2,
        Blocks = 4,
        Recommendations = 8,
    }

    /// <summary>
    /// 好友、好友申请、黑名单与推荐。名单只由服务端裁定：写操作成功后重拉受影响的名单，不在本地增删；
    /// 申请只按所见的 request_id 处理，推送只触发补拉。同一时刻只有一个请求在途，其余读取排队。
    /// </summary>
    public sealed class FriendClient : IDisposable
    {
        /// <summary>一批推荐的人数。</summary>
        public const int RecommendBatch = 10;
        /// <summary>「换一批」最多带上的已看过人数。服务端上限 64，超了整份拒绝而不是截断。</summary>
        public const int MaxExcluded = 60;

        private readonly IBattleTransport _net;
        private readonly Func<object> _identity;
        private readonly Func<bool> _ready;
        private readonly List<FriendEntry> _friends = new();
        private readonly List<FriendRequest> _pending = new();
        private readonly List<BlockEntry> _blocks = new();
        private readonly List<RecommendEntry> _recommendations = new();
        private readonly List<ulong> _seenRecommendations = new();
        private object _connection;
        private ulong _player;
        private int _operation;
        private bool _disposed, _unseenRequest;
        private FriendLists _queued, _loaded, _fresh;

        /// <summary>在线的在前，其次按最近活跃。</summary>
        public IReadOnlyList<FriendEntry> Friends { get; }
        public IReadOnlyList<FriendRequest> Pending { get; }
        public IReadOnlyList<BlockEntry> Blocks { get; }
        public IReadOnlyList<RecommendEntry> Recommendations { get; }
        public bool Busy { get; private set; }
        public ulong LastSubmittedRequestId { get; private set; }
        public string Status { get; private set; } = UiText.Get(UiTextIds.GAME_SOCIAL_0001);
        public event Action Changed;

        /// <summary>入口上要提示的申请份数。刚收到推送、名单还没拉回来时至少算 1 份；打开窗口不会清零，处理完才清零。</summary>
        public int RequestNotice => _unseenRequest ? Math.Max(1, _pending.Count) : _pending.Count;

        /// <summary>本次会话里成功拉到过。没拉到过时界面不能说「名单为空」。</summary>
        public bool IsLoaded(FriendLists list) => (_loaded & list) == list;

        /// <summary>可以据此操作。写操作在途、被拒或结果未知之后为假，重拉成功才恢复。</summary>
        public bool IsFresh(FriendLists list) => (_fresh & list) == list;

        /// <summary>
        /// 落地恢复的读取确认钩子(服务端 docs/design/landing-recovery-sync-digest.md §4.3,由 LandingSyncBindings 设置)。
        /// GetPendingRequests 真正发出时调用一次,返回的委托在这次申请列表成功应用后调用一次;null 表示不需要确认。
        /// 发出时取、成功后才调:只有发出晚于摘要到达的拉取才能推进缓存版本(L-2)。
        /// </summary>
        public Func<Action> SyncReadStarted { get; set; }

        /// <summary>
        /// 后台排队刷新申请列表(落地摘要标脏时调用)。在途时排到当前请求之后;空闲且可用时立即拉取;
        /// 不可用时什么也不做、也不写提示,等下次落地或玩家打开好友窗口。
        /// 摘要变化可能来自被动方(设计 §3.5 第 4 条),这里只拉取,红点只能来自拉回的申请列表。
        /// </summary>
        public void QueueRefresh()
        {
            ObserveConnection();
            if (_disposed || !Busy && !Usable) return;
            Refresh(FriendLists.Requests);
        }

        public FriendClient(IBattleTransport net, Func<object> connectionIdentity = null, Func<bool> ready = null)
        {
            _net = net ?? throw new ArgumentNullException(nameof(net));
            _identity = connectionIdentity ?? (() => net);
            _ready = ready ?? (() => true);
            _connection = _identity(); _player = _net.PlayerId;
            Friends = _friends.AsReadOnly();
            Pending = _pending.AsReadOnly();
            Blocks = _blocks.AsReadOnly();
            Recommendations = _recommendations.AsReadOnly();
            _net.Disconnected += StartSession;
            // 传输接口没有按订阅者注销的能力，弱引用避免已销毁面板被 GameClient 长期保留。
            var weak = new WeakReference<FriendClient>(this);
            _net.RegisterNotify(ClientPlayerFriendRpc.NotifyFriendEventMessageId, content =>
            {
                if (weak.TryGetTarget(out var client)) client.Notify(content);
            });
        }

        private bool Usable => _ready() && _net.IsReady && _net.PlayerId != 0;

        public void ObserveConnection()
        {
            if (!_disposed && (!ReferenceEquals(_identity(), _connection) || _player != _net.PlayerId)) StartSession();
        }

        private void StartSession()
        {
            _connection = _identity();
            Reset();
        }

        public void Reset()
        {
            if (_disposed) return;
            ++_operation;
            _player = _net.PlayerId;
            Busy = _unseenRequest = false;
            _queued = _loaded = _fresh = FriendLists.None;
            LastSubmittedRequestId = 0;
            _friends.Clear(); _pending.Clear(); _blocks.Clear();
            _recommendations.Clear(); _seenRecommendations.Clear();
            Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0002));
        }

        /// <summary>重拉指定的名单，多份时逐份发出。推荐再拉一次就是「换一批」。</summary>
        public void Refresh(FriendLists lists)
        {
            ObserveConnection();
            if (_disposed || !Busy && !Ready()) return;
            _queued |= lists;
            PullNext();
        }

        private void PullNext()
        {
            if (_disposed || Busy) return;
            if (Dequeue(FriendLists.Friends)) PullFriends();
            else if (Dequeue(FriendLists.Requests)) PullRequests();
            else if (Dequeue(FriendLists.Blocks)) PullBlocks();
            else if (Dequeue(FriendLists.Recommendations)) PullRecommendations();
        }

        private bool Dequeue(FriendLists list)
        {
            bool queued = (_queued & list) != 0;
            _queued &= ~list;
            return queued;
        }

        private void PullFriends() =>
            Read(FriendLists.Friends, ClientPlayerFriendRpc.GetFriendListMessageId, new GetFriendListRequest(),
                GetFriendListResponse.Parser, response => response.ErrorMessage, response =>
                    Replace(_friends, response.Friends.OrderByDescending(entry => entry.IsOnline)
                        .ThenByDescending(entry => entry.LastActiveMs), entry => entry.FriendPlayerId));

        private void PullRequests()
        {
            var syncAck = SyncReadStarted?.Invoke();
            Read(FriendLists.Requests, ClientPlayerFriendRpc.GetPendingRequestsMessageId, new GetPendingRequestsRequest(),
                GetPendingRequestsResponse.Parser, response => response.ErrorMessage, response =>
                {
                    var next = new List<FriendRequest>();
                    var seen = new HashSet<ulong>();
                    foreach (var request in response.Requests)
                    {
                        if (request.FromPlayerId == 0 || request.FromPlayerId == _player || request.ToPlayerId != _player)
                            continue;
                        if (request.RequestId == 0) Status = UiText.Get(UiTextIds.GAME_SOCIAL_0003);
                        else if (!seen.Add(request.RequestId)) continue;
                        next.Add(request.Clone());
                    }
                    _pending.Clear(); _pending.AddRange(next);
                    _unseenRequest = false;
                    syncAck?.Invoke();
                });
        }

        private void PullBlocks() =>
            Read(FriendLists.Blocks, ClientPlayerFriendRpc.ListBlocksMessageId, new ListBlocksRequest(),
                ListBlocksResponse.Parser, response => response.ErrorMessage, response =>
                    Replace(_blocks, response.Blocks, entry => entry.BlockedPlayerId));

        private void PullRecommendations()
        {
            var request = new RecommendFriendsRequest { Limit = RecommendBatch };
            request.ExcludePlayerIds.AddRange(_seenRecommendations);
            Read(FriendLists.Recommendations, ClientPlayerFriendRpc.RecommendFriendsMessageId, request,
                RecommendFriendsResponse.Parser, response => response.ErrorMessage, response =>
                {
                    if (response.Candidates.Count == 0 && _seenRecommendations.Count > 0)
                    {
                        // 除了看过的没有别人了：从头再来。这次不带排除，不会一直循环。
                        _seenRecommendations.Clear();
                        _queued |= FriendLists.Recommendations;
                        return;
                    }
                    Replace(_recommendations, response.Candidates, entry => entry.CandidatePlayerId);
                    _seenRecommendations.AddRange(_recommendations.Select(entry => entry.CandidatePlayerId));
                    _seenRecommendations.RemoveRange(0, Math.Max(0, _seenRecommendations.Count - MaxExcluded));
                });
        }

        /// <summary>名单的显示名，页签、读取提示和失败提示共用。</summary>
        public static string ListName(FriendLists list) => UiText.Get(list switch
        {
            FriendLists.Friends => UiTextIds.GAME_TEAM_0162,
            FriendLists.Requests => UiTextIds.UI_SOCIAL_0025,
            FriendLists.Blocks => UiTextIds.UI_BATTLE_0219,
            FriendLists.Recommendations => UiTextIds.UI_QDAOSERVERSELECTVIEW_0004,
            _ => throw new ArgumentOutOfRangeException(nameof(list)),
        });

        /// <summary>换成服务端给的名单，去掉空编号、自己和重复的人。</summary>
        private void Replace<T>(List<T> target, IEnumerable<T> source, Func<T, ulong> playerId) where T : IDeepCloneable<T>
        {
            var seen = new HashSet<ulong> { 0, _player };
            var next = source.Where(entry => seen.Add(playerId(entry))).Select(entry => entry.Clone()).ToList();
            target.Clear(); target.AddRange(next);
        }

        public bool AddFriend(ulong targetPlayerId)
        {
            if (!CanTarget(targetPlayerId)) return false;
            LastSubmittedRequestId = 0;
            return Write(FriendLists.None, ClientPlayerFriendRpc.AddFriendMessageId,
                new AddFriendRequest { TargetPlayerId = targetPlayerId }, AddFriendResponse.Parser,
                response => response.ErrorMessage, response =>
                {
                    // 重复申请返回相同编号也属于成功，不生成第二个本地申请或关系。
                    LastSubmittedRequestId = response.RequestId;
                    Status = UiText.Get(response.RequestId == 0 ? UiTextIds.GAME_SOCIAL_0007 : UiTextIds.GAME_SOCIAL_0008);
                });
        }

        public bool RemoveFriend(ulong friendPlayerId) =>
            CanTarget(friendPlayerId) && Write(FriendLists.Friends, ClientPlayerFriendRpc.RemoveFriendMessageId,
                new RemoveFriendRequest { TargetPlayerId = friendPlayerId }, RemoveFriendResponse.Parser,
                response => response.ErrorMessage);

        /// <summary>拉黑。服务端同时解除好友关系、清掉双方之间没处理的申请，所以三份名单都受影响。</summary>
        public bool Block(ulong targetPlayerId) =>
            CanTarget(targetPlayerId) && Write(FriendLists.Friends | FriendLists.Requests | FriendLists.Blocks,
                ClientPlayerFriendRpc.BlockMessageId, new BlockRequest { TargetPlayerId = targetPlayerId },
                BlockResponse.Parser, response => response.ErrorMessage);

        public bool Unblock(ulong blockedPlayerId) =>
            CanTarget(blockedPlayerId) && Write(FriendLists.Blocks, ClientPlayerFriendRpc.UnblockMessageId,
                new UnblockRequest { TargetPlayerId = blockedPlayerId }, UnblockResponse.Parser,
                response => response.ErrorMessage);

        public bool AcceptFriend(ulong requestId) =>
            FindRequest(requestId, out ulong from) && Write(FriendLists.Friends | FriendLists.Requests,
                ClientPlayerFriendRpc.AcceptFriendMessageId,
                new AcceptFriendRequest { RequestId = requestId, FromPlayerId = from }, AcceptFriendResponse.Parser,
                response => response.ErrorMessage);

        public bool RejectFriend(ulong requestId) =>
            FindRequest(requestId, out ulong from) && Write(FriendLists.Requests,
                ClientPlayerFriendRpc.RejectFriendMessageId,
                new RejectFriendRequest { RequestId = requestId, FromPlayerId = from }, RejectFriendResponse.Parser,
                response => response.ErrorMessage);

        private bool FindRequest(ulong requestId, out ulong fromPlayerId)
        {
            fromPlayerId = 0;
            ObserveConnection();
            if (!Ready()) return false;
            var request = _pending.Find(item => item.RequestId == requestId);
            if (requestId == 0 || request == null || !IsFresh(FriendLists.Requests))
            {
                Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0009));
                Refresh(FriendLists.Requests);
                return false;
            }
            fromPlayerId = request.FromPlayerId;
            return true;
        }

        private void Notify(MessageContent content)
        {
            ObserveConnection();
            if (_disposed || !Usable || content == null) return;
            FriendEventS2C push;
            try { push = FriendEventS2C.Parser.ParseFrom(content.SerializedMessage); }
            catch (InvalidProtocolBufferException) { Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0011)); return; }
            // 推送不携带权威申请代次，不在本地新增、删除或接受申请，只决定补拉哪份名单。
            if (push.Reason == FriendEventReason.RequestReceived)
            {
                _unseenRequest = true;
                Refresh(FriendLists.Requests);
            }
            // 对方同意我的申请时，他发给我的那份申请也一并结清，两份都要拉；没拉过的等打开窗口再拉。
            else Refresh((FriendLists.Friends | FriendLists.Requests) & _loaded);
        }

        private bool CanTarget(ulong playerId)
        {
            ObserveConnection();
            if (playerId != 0 && playerId != _player) return Ready();
            Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0006));
            return false;
        }

        private bool Ready()
        {
            if (_disposed || Busy) return false;
            if (Usable) return true;
            Publish(UiText.Get(UiTextIds.GAME_SOCIAL_0013));
            return false;
        }

        private void Read<T>(FriendLists list, uint id, IMessage request, MessageParser<T> parser,
            Func<T, TipInfoMessage> errorOf, Action<T> apply) where T : IMessage<T> =>
            Call(list, id, request, parser, errorOf, UiText.Format(UiTextIds.GAME_TEAM_0139, ListName(list)),
                UiText.Format(UiTextIds.GAME_TEAM_0144, ListName(list)), response =>
                {
                    apply(response);
                    _loaded |= list; _fresh |= list;
                });

        /// <summary>改动关系的请求。成功后重拉受影响且已经显示过的名单，不按玩家编号在本地增删（同一人可能已有新一代申请）。</summary>
        private bool Write<T>(FriendLists affected, uint id, IMessage request, MessageParser<T> parser,
            Func<T, TipInfoMessage> errorOf, Action<T> done = null) where T : IMessage<T>
        {
            Call(affected, id, request, parser, errorOf, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0004),
                UiText.Get(UiTextIds.GAME_BATTLESCRIPTS_0003), response =>
                {
                    done?.Invoke(response);
                    _queued |= affected & _loaded;
                });
            return true;
        }

        /// <param name="affected">请求在途、被拒或结果未知时不能再据以操作的名单。</param>
        /// <param name="unknownResult">不知道服务端有没有执行时的提示；不自动重发。</param>
        /// <param name="accepted">服务端接受后执行；要显示结果就写 <see cref="Status"/>，由这里统一通知。</param>
        private void Call<T>(FriendLists affected, uint id, IMessage request, MessageParser<T> parser,
            Func<T, TipInfoMessage> errorOf, string progress, string unknownResult, Action<T> accepted) where T : IMessage<T>
        {
            int operation = ++_operation;
            var freshBefore = _fresh;
            _fresh &= ~affected;
            Busy = true; Publish(progress);

            void Rejected(uint tip, IList<string> parameters)
            {
                if (NotExecuted(tip)) _fresh = freshBefore;
                Publish(UiText.FormatTip(tip, parameters)
                    ?? UiText.Get(UiTextIds.GAME_SOCIAL_0014) + tip + UiText.Get(UiTextIds.GAME_SOCIAL_0015));
            }

            _net.Call(id, request, parser, response =>
            {
                if (!Finish(operation)) return;
                var error = errorOf(response);
                if (error != null && error.Id != 0) Rejected(error.Id, error.Parameters);
                else { Status = ""; accepted(response); Publish(Status); }
                PullNext();
            }, error =>
            {
                if (!Finish(operation)) return;
                RpcStatus.TryParseLegacyServerTip(error, out uint tip);
                if (NotExecuted(tip)) Rejected(tip, null);
                else if (error == RpcGuard.CircuitOpenError)
                { _fresh = freshBefore; Publish(UiText.GetTip((uint)common_error.KServiceUnavailable)); }
                else Publish(unknownResult);
                PullNext();
            });
        }

        /// <summary>
        /// 回包属于眼前这次请求才返回真。复位、销毁之后的旧回包一律丢弃；
        /// 连接或角色已经换了但还没观察到时就地换会话，不让 Busy 卡住。
        /// </summary>
        private bool Finish(int operation)
        {
            if (_disposed || operation != _operation) return false;
            ++_operation; Busy = false;
            if (Usable && _net.PlayerId == _player && ReferenceEquals(_identity(), _connection)) return true;
            StartSession();
            return false;
        }

        /// <summary>服务端没有执行就拒绝的几种：参数错、功能关闭、限频、包太大。1003 也代表上游超时，可能已经执行，不在其中。</summary>
        private static bool NotExecuted(uint tip) =>
            tip == (uint)common_error.KInvalidParameter || tip == (uint)common_error.KFeatureUnavailable
            || tip == (uint)common_error.KRateLimitExceeded || tip == (uint)common_error.KMessageSizeExceeded;

        private void Publish(string message) { Status = message; Changed?.Invoke(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; ++_operation;
            Busy = false;
            _net.Disconnected -= StartSession;
        }
    }
}
