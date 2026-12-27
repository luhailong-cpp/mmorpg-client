using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Mail
{
    /// <summary>Mail rules and authoritative request boundary; no inventory, transport or persistence side effects.</summary>
    public sealed class MailUiState
    {
        private readonly Func<long> _clock;
        private readonly Func<long> _timeoutClock;
        private List<MailMessage> _messages = new();
        private int _generation, _pending, _expiredCount;
        private long _started;
        private MailOperation _pendingOperation;
        public static string UnavailableMessage => UiText.Get(UiTextIds.GAME_MAIL_0042);
        public bool IsDemo { get; private set; }
        public bool ServiceAvailable { get; private set; }
        public bool IsBusy => _pending != 0;
        public bool RequiresRefresh { get; private set; }
        public bool CanAct => (IsDemo || ServiceAvailable) && !IsBusy && !RequiresRefresh;
        public bool CanRefresh => !IsDemo && ServiceAvailable && !IsBusy;
        /// <summary>还有附件在送达，或者上一次操作没有结论：都要靠重拉列表收尾。</summary>
        public bool NeedsFollowUp => RequiresRefresh || _messages.Any(m => m.DeliveryPending);
        public ulong PlayerId { get; private set; }
        public string SelectedId { get; private set; }
        public MailCategory Category { get; private set; }
        public string Status { get; private set; } = UnavailableMessage;
        public long Now => _clock();
        public IReadOnlyList<MailMessage> Messages => _messages.Select(m => m.Copy()).ToArray();
        public IReadOnlyList<MailMessage> VisibleMessages => _messages.Where(Visible).Select(m => m.Copy()).ToArray();
        public MailMessage Selected => _messages.Find(m => m.Id == SelectedId)?.Copy();
        public int UnreadCount => _messages.Count(m => !m.IsRead);
        public int ClaimableCount => _messages.Count(HasValidAttachments);
        public int CleanableCount => _messages.Count(m => m.IsRead && !Protected(m));
        public event Action Changed;
        public event Action<MailRequest> ActionRequested;
        public MailUiState(Func<long> clock = null,Func<long> monotonicSeconds=null) { _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());_timeoutClock=monotonicSeconds??clock??(()=>System.Diagnostics.Stopwatch.GetTimestamp()/System.Diagnostics.Stopwatch.Frequency); }
        private bool Visible(MailMessage m) => Category == MailCategory.All || m.Category == Category;
        public bool IsExpired(MailMessage m) => m != null && m.ExpiresAt > 0 && m.ExpiresAt <= Now;
        public bool HasValidAttachments(MailMessage m) => m != null && !m.Claimed && !m.DeliveryPending && !m.RequiresManual && !IsExpired(m) && m.Rewards.Any(r => r.Count > 0);
        private bool Protected(MailMessage m)=>m!=null&&(m.DeliveryPending||m.RequiresManual||HasValidAttachments(m));
        public bool IsPending(int generation)=>generation!=0&&generation==_pending;
        public bool CanClaimSelected => CanAct && HasValidAttachments(Selected);
        public bool CanDeleteSelected => CanAct && Selected != null && !Protected(Selected);
        // 由真实网络适配器在绑定角色及连接后启用；首份权威快照仍须通过Refresh取得。
        public void BeginOnline(){if(PlayerId==0)return;ServiceAvailable=true;IsDemo=false;Status=UiText.Get(UiTextIds.GAME_MAIL_0043);Changed?.Invoke();}

        public void Reset(ulong playerId = 0)
        {
            Invalidate(); _messages.Clear(); SelectedId = null; Category = MailCategory.All;
            PlayerId = playerId; RequiresRefresh = false; IsDemo = ServiceAvailable = false; Status = UnavailableMessage; _expiredCount = 0; Changed?.Invoke();
        }
        public void SetUnavailable(string message = null)
        { Invalidate(); ServiceAvailable = IsDemo = false; Status = message ?? UnavailableMessage; Changed?.Invoke(); }
        public void LoadDemo()
        {
            Invalidate(); RequiresRefresh = false; _messages = MailDemoData.Create(Now); IsDemo = true; ServiceAvailable = false;
            Category = MailCategory.All; SelectedId = "midautumn"; Status = UiText.Get(UiTextIds.GAME_MAIL_0044);
            _expiredCount = _messages.Count(IsExpired); Changed?.Invoke();
        }
        public void SetSnapshot(IEnumerable<MailMessage> messages)
        {
            var next = Copy(messages); Invalidate(); RequiresRefresh = false; _messages = next; IsDemo = false; ServiceAvailable = true;
            EnsureSelection(); Status = ""; _expiredCount = _messages.Count(IsExpired); Changed?.Invoke();
        }

        /// <summary>运行期切换语种后按原始服务端多语言令牌即时重算已加载邮件的标题、正文与发件人。</summary>
        public void RefreshLocalizedMessages()
        {
            if (_messages.Count == 0) return;
            for (int i = 0; i < _messages.Count; i++)
            {
                _messages[i]?.RefreshLocalized();
            }
            Changed?.Invoke();
        }
        private static List<MailMessage> Copy(IEnumerable<MailMessage> source)
        {
            var result = new List<MailMessage>(); var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in source ?? Array.Empty<MailMessage>())
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id)) continue;
                var copy = item.Copy(); copy.Rewards.RemoveAll(r => r.Count <= 0); result.Add(copy);
            }
            return result;
        }
        private void EnsureSelection()
        { if (!_messages.Any(m => m.Id == SelectedId && Visible(m))) SelectedId = _messages.FirstOrDefault(Visible)?.Id; }
        public void SetCategory(MailCategory category)
        { Category = category; EnsureSelection(); Changed?.Invoke(); MarkSelectedRead(); }
        public void Select(string id)
        {
            if (!_messages.Any(m => m.Id == id && Visible(m))) return;
            SelectedId = id; Changed?.Invoke(); MarkSelectedRead();
        }
        public int MarkSelectedRead()
        {
            var m = Selected; return m == null || m.IsRead ? 0 : Request(MailOperation.Read, new[] { m.Id });
        }
        public int ClaimSelected()
        {
            var m = Selected;
            if (!HasValidAttachments(m)) { Status = IsExpired(m) ? UiText.Get(UiTextIds.GAME_MAIL_0045) : UiText.Get(UiTextIds.GAME_MAIL_0046); Changed?.Invoke(); return 0; }
            return Request(MailOperation.Claim, new[] { m.Id });
        }
        public int ClaimAll() => Request(MailOperation.ClaimAll, _messages.Where(HasValidAttachments).Select(m => m.Id));
        public int DeleteSelected()
        {
            var m = Selected;
            if (m == null) return 0;
            if (Protected(m)) { Status = m.RequiresManual?UiText.Get(UiTextIds.GAME_MAIL_0016):m.DeliveryPending?UiText.Get(UiTextIds.GAME_MAIL_0047):UiText.Get(UiTextIds.GAME_MAIL_0048); Changed?.Invoke(); return 0; }
            return Request(MailOperation.Delete, new[] { m.Id });
        }
        public int ClearRead() => Request(MailOperation.ClearRead, _messages.Where(m => m.IsRead && !Protected(m)).Select(m => m.Id));
        public int Refresh() => Request(MailOperation.Refresh, Array.Empty<string>());

        private int Request(MailOperation operation, IEnumerable<string> source)
        {
            if (!CanAct && !(operation == MailOperation.Refresh && CanRefresh)) return 0;
            var ids = source.Distinct().ToArray();
            if (ids.Length == 0 && operation != MailOperation.Refresh) return 0;
            if (IsDemo) { ApplyDemo(operation, ids); return 1; }
            if (ActionRequested == null) { SetUnavailable(); return 0; }
            _pending = NextGeneration(); _pendingOperation = operation; _started = _timeoutClock(); Status = UiText.Get(UiTextIds.GAME_MAIL_0049);
            var request = new MailRequest(_pending, operation, ids); Changed?.Invoke();
            ActionRequested(request); return request.Generation;
        }
        private void ApplyDemo(MailOperation operation, string[] ids)
        {
            var affected = _messages.Where(m => ids.Contains(m.Id)).ToList();
            switch (operation)
            {
                case MailOperation.Read:
                    foreach (var m in affected) m.IsRead = true;
                    break;
                case MailOperation.Claim:
                case MailOperation.ClaimAll:
                    affected.RemoveAll(m => !HasValidAttachments(m));
                    foreach (var m in affected) m.Claimed = true;
                    Status = UiText.Format(UiTextIds.GAME_MAIL_0050,affected.Count,affected.Sum(m => m.Rewards.Count));
                    break;
                case MailOperation.Delete:
                case MailOperation.ClearRead:
                    affected.RemoveAll(Protected);
                    foreach (var m in affected) _messages.Remove(m);
                    Status = operation == MailOperation.ClearRead
                        ? UiText.Format(UiTextIds.GAME_MAIL_0051,affected.Count) : UiText.Get(UiTextIds.GAME_MAIL_0052);
                    EnsureSelection();
                    break;
                case MailOperation.Refresh: Status = UiText.Get(UiTextIds.GAME_MAIL_0053); break;
            }
            Changed?.Invoke();
        }
        public bool Complete(int generation, IEnumerable<MailMessage> authoritativeMessages, string status = "")
        {
            if (generation == 0 || generation != _pending || authoritativeMessages == null) return false;
            var next = Copy(authoritativeMessages); Invalidate(); _messages = next; EnsureSelection();
            ServiceAvailable = true; IsDemo = false; RequiresRefresh = false; Status = status ?? ""; _expiredCount = _messages.Count(IsExpired); Changed?.Invoke(); return true;
        }
        /// <param name="sent">请求已经发出去过：写操作可能做了一部分甚至全部，重拉列表之前不让接着操作。</param>
        public bool Fail(int generation, string message = null, bool sent = false)
        {
            if (generation == 0 || generation != _pending) return false;
            RequiresRefresh |= sent && _pendingOperation != MailOperation.Read && _pendingOperation != MailOperation.Refresh;
            Invalidate();
            Status = message ?? UiText.Get(!sent ? UiTextIds.GAME_MAIL_0054 : RequiresRefresh ? UiTextIds.GAME_MAIL_0055 : UiTextIds.GAME_MAIL_0056);
            Changed?.Invoke(); return true;
        }
        public void Tick()
        {
            if (IsBusy && _timeoutClock() - _started >= 10) { Fail(_pending, sent: true); return; }
            int count = _messages.Count(IsExpired);
            if (count != _expiredCount) { _expiredCount = count; Changed?.Invoke(); }
        }
        private int NextGeneration() { unchecked { ++_generation; } if (_generation == 0) ++_generation; return _generation; }
        private void Invalidate() { NextGeneration(); _pending = 0; }
    }
}
