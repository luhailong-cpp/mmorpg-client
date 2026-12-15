using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chatpb;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Social
{
    public enum SocialPage { Groups, World, Rumor }
    public enum SocialChannel { Current, World, Guild, Team, System }
    public enum RumorCategory { All, Beast, Treasure, Victory }
    [Serializable] public sealed class SocialPerson
    {
        public ulong Id; public string Name, Portrait, Title; public int Level; public bool Online = true;
    }
    [Serializable] public sealed class SocialMessage
    {
        public string Id, Text, RawText, Card, SenderName; public ulong Sender; public long TimeMs; public bool Local, IsServerMessage;
        public uint BubbleSkinId, ShareCardSkinId;
        public string TimeLabel { get { try { return DateTimeOffset.FromUnixTimeMilliseconds(TimeMs).ToLocalTime().ToString("HH:mm"); } catch { return UiText.Get(UiTextIds.GAME_SOCIAL_0044); } } }
    }
    [Serializable] public sealed class SocialGroup
    {
        public long Id; public string Name, Announcement, Draft = ""; public ulong Owner;
        public bool Pinned, Alerts = true; public int Unread;
        public readonly List<ulong> Members = new(); public readonly List<SocialMessage> Messages = new();
    }
    [Serializable] public sealed class SocialRumor
    {
        public string Id, Title, Text, Place, Coordinates, Icon; public RumorCategory Category;
        public long TimeMs, AppearsAtMs; public bool Ended;
        public string StateLabel(long now)
        {
            if (Ended) return UiText.Get(UiTextIds.GAME_SOCIAL_0045);
            if (AppearsAtMs <= 0) return UiText.Get(UiTextIds.GAME_SOCIAL_0046);
            long seconds = Math.Max(0, (AppearsAtMs - now + 999) / 1000);
            return seconds == 0 ? UiText.Get(UiTextIds.GAME_SOCIAL_0047) : UiText.Get(UiTextIds.GAME_SOCIAL_0048) + (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        }
    }
    /// <summary>Production starts empty. Only explicit preview state may create sample messages or groups.</summary>
    public sealed class SocialState
    {
        public const int MessageLimit = 120;
        /// <summary>每个频道在本地最多保留的消息条数(历史与推送合并后取最近的这么多条)。</summary>
        public const int HistoryLimit = 100;
        public static readonly SocialChannel[] ChatChannels = { SocialChannel.Current, SocialChannel.World, SocialChannel.Guild, SocialChannel.Team };
        private readonly Func<long> _clock;
        private readonly Dictionary<SocialChannel,List<SocialMessage>> _messages = new();
        private readonly Dictionary<SocialChannel,string> _drafts = new();
        private readonly Dictionary<SocialChannel,int> _unread = new();
        private readonly List<SocialGroup> _groups = new();
        private readonly List<SocialRumor> _rumors = new();
        private readonly Dictionary<ulong,SocialPerson> _people = new();
        // 已撤回的消息(频道, 发送者, 发送时刻)。撤回推送之后到达的历史应答可能还带着这条:在途的拉取,或另一个聊天副本还没过期的近窗缓存;
        // 推送也可能乱序。记下来不让它被合并回来。只在本会话内有效(Reset 清空);超过上限整体清掉:那么久以前撤回的,服务端的历史早就不再返回了。
        private const int RetractedLimit = 512;
        private readonly HashSet<(SocialChannel Channel, ulong Sender, long TimeMs)> _retracted = new();
        public bool IsPreview { get; }
        public ulong PlayerId { get; private set; }
        public bool IsReady { get; private set; }
        public bool Busy { get; private set; }
        public bool RequiresReconnect { get; private set; }
        public string Status { get; private set; } = UiText.Get(UiTextIds.GAME_SOCIAL_0049);
        public SocialPage Page { get; private set; } = SocialPage.Groups;
        public SocialChannel Channel { get; private set; } = SocialChannel.World;
        public long SelectedGroupId { get; private set; }
        public RumorCategory RumorFilter { get; private set; }
        public string RumorSearch { get; private set; } = "";
        public IReadOnlyList<SocialGroup> Groups => _groups;
        public IReadOnlyList<SocialRumor> Rumors => _rumors;
        public IEnumerable<SocialPerson> People => _people.Values;
        public SocialGroup SelectedGroup => _groups.Find(g => g.Id == SelectedGroupId);
        public long NowMs => _clock();
        public event Action Changed;
        public SocialState(bool preview = false, Func<long> clock = null)
        {
            IsPreview = preview; _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            foreach (SocialChannel c in Enum.GetValues(typeof(SocialChannel))) { _messages[c] = new(); _drafts[c] = ""; _unread[c] = 0; } if (preview) LoadDemo();
        }
        public static string ChannelName(SocialChannel c) => c switch { SocialChannel.Current => UiText.Get(UiTextIds.GAME_SOCIAL_0050), SocialChannel.World => UiText.Get(UiTextIds.GAME_SOCIAL_0051), SocialChannel.Guild => UiText.Get(UiTextIds.GAME_SOCIAL_0052), SocialChannel.Team => UiText.Get(UiTextIds.GAME_SOCIAL_0053), _ => UiText.Get(UiTextIds.GAME_SOCIAL_0054) };
        public bool Supports(SocialChannel c) => IsPreview || c == SocialChannel.World;
        public bool CanSend(SocialChannel c) => c != SocialChannel.System && Supports(c) && IsReady && !Busy && !RequiresReconnect;
        public IReadOnlyList<SocialMessage> Messages(SocialChannel c) => _messages[c];
        public string Draft(SocialChannel c) => _drafts[c];
        public int Unread(SocialChannel c) => _unread[c];
        public void SetDraft(SocialChannel c, string value) => _drafts[c] = value ?? "";
        public SocialPerson Person(ulong id) => _people.TryGetValue(id, out var p) ? p : new SocialPerson { Id = id, Name = id == PlayerId ? UiText.Get(UiTextIds.GAME_SOCIAL_0055) : UiText.Get(UiTextIds.GAME_SOCIAL_0056) + id };
        public void SelectPage(SocialPage page) { Page = page; Changed?.Invoke(); }
        public void SelectChannel(SocialChannel c) { Channel = c; _unread[c] = 0; Changed?.Invoke(); }
        public void MarkRead(SocialChannel c) { _unread[c] = 0; }
        public void SelectGroup(long id) { if (_groups.Any(g => g.Id == id)) { SelectedGroupId = id; SelectedGroup.Unread = 0; Changed?.Invoke(); } }
        public void FilterRumors(RumorCategory category, string search) { RumorFilter = category; RumorSearch = (search ?? "").Trim(); Changed?.Invoke(); }
        public IEnumerable<SocialRumor> FilteredRumors() => _rumors.Where(r => (RumorFilter == RumorCategory.All || r.Category == RumorFilter) && (RumorSearch.Length == 0 || ((r.Text ?? "") + (r.Place ?? "") + (r.Title ?? "")).Contains(RumorSearch)));
        public void RuntimeStatus(bool ready, bool busy, bool reconnect, string status)
        { IsReady = ready; Busy = busy; RequiresReconnect = reconnect; Status = status ?? ""; Changed?.Invoke(); }
        public void Notify(string status) { Status = status ?? ""; Changed?.Invoke(); }
        public void Reset(ulong player = 0)
        {
            PlayerId = player; IsReady = IsPreview; Busy = false; RequiresReconnect = false;
            foreach (var c in _messages.Keys.ToArray()) { _messages[c].Clear(); _drafts[c] = ""; _unread[c] = 0; }
            _groups.Clear(); _rumors.Clear(); _people.Clear(); _retracted.Clear(); SelectedGroupId = 0; RumorFilter = RumorCategory.All; RumorSearch = "";
            Status = IsPreview ? UiText.Get(UiTextIds.GAME_SOCIAL_0057) : UiText.Get(UiTextIds.GAME_SOCIAL_0058); Changed?.Invoke();
        }
        public void ApplyHistory(SocialChannel channel, IEnumerable<ChatMessage> rows)
        {
            if (IsPreview) throw new InvalidOperationException("Preview state cannot consume live server data.");
            Merge(channel, (rows ?? Array.Empty<ChatMessage>()).Where(m => m != null && Matches(channel, m.Channel)).Select(FromProto));
            if (channel == SocialChannel.System)
            {
                _rumors.Clear();
                foreach (var m in _messages[channel].AsEnumerable().Reverse()) _rumors.Add(new SocialRumor { Id = m.Id, Title = UiText.Get(UiTextIds.GAME_SOCIAL_0059), Text = m.Text, TimeMs = m.TimeMs, Icon = "round_badge_taiji", Category = RumorCategory.All });
            }
            Changed?.Invoke();
        }
        /// <summary>
        /// 世界频道推送(NotifyWorldChat,服务端 docs/design/chat-world-channel-fanout.md §4)。推送至多一次,真相仍是拉历史:
        /// 推送与历史是同一份显示原件,按同一个 Id 合并,先后到达、拉历史途中到达都只留一份;丢了的由下次拉历史补上。
        /// 重复的推送不触发 Changed。
        /// </summary>
        public void ApplyPushed(SocialChannel channel, ChatMessage message)
        {
            if (IsPreview) throw new InvalidOperationException("Preview state cannot consume live server data.");
            if (message == null || !Matches(channel, message.Channel)) return;
            if (Merge(channel, new[] { FromProto(message) }) > 0) Changed?.Invoke();
        }
        /// <summary>收到世界频道撤回推送时按 (sender, sendTimeMs) 从本地缓存移除对应消息,并记住它:之后的历史或推送再带着它也不收。</summary>
        public bool ApplyRetracted(SocialChannel channel, ulong senderPlayerId, long sendTimeMs)
        {
            if (IsPreview || senderPlayerId == 0 || sendTimeMs <= 0) return false;
            if (_retracted.Count >= RetractedLimit) _retracted.Clear();
            _retracted.Add((channel, senderPlayerId, sendTimeMs));
            var list = _messages[channel];
            int removed = list.RemoveAll(m => m.Sender == senderPlayerId && m.TimeMs == sendTimeMs);
            if (removed <= 0) return false;
            Changed?.Invoke();
            return true;
        }
        // 合进本地列表:按 Id 去重,按发送时刻升序,只留最近 HistoryLimit 条。拉历史以前是整表替换,拉取途中到达的推送会被冲掉;
        // 合并之后两条路径互不覆盖(本地的每一条都来自服务端的历史或推送)。返回留下来的新消息条数,不在看这个频道时计入未读。
        private int Merge(SocialChannel channel, IEnumerable<SocialMessage> incoming)
        {
            var known = new HashSet<string>(_messages[channel].Select(m => m.Id));
            var fresh = new HashSet<string>();
            var merged = new List<SocialMessage>(_messages[channel]);
            foreach (var m in incoming)
                if (!_retracted.Contains((channel, m.Sender, m.TimeMs)) && known.Add(m.Id)) { fresh.Add(m.Id); merged.Add(m); }
            if (fresh.Count == 0) return 0;
            _messages[channel] = merged.OrderBy(m => m.TimeMs).TakeLast(HistoryLimit).ToList();
            int added = _messages[channel].Count(m => fresh.Contains(m.Id));
            if (Page != SocialPage.World || Channel != channel) _unread[channel] += added;
            return added;
        }
        // 服务端显示原件转本地消息。ChatMessage 没有消息号,Id 用(发送者, 发送时刻, 正文)拼:同一条消息经历史或推送到达得到同一个 Id。
        // 安全边界：仅 SenderPlayerId == 0 或系统频道允许展开 @@i18n: 服务端多语言令牌；普通玩家聊天严格原样显示防伪造。
        private SocialMessage FromProto(ChatMessage m)
        {
            bool isServer = m.SenderPlayerId == 0 || m.Channel == ChatChannelType.System;
            string raw = m.Content ?? string.Empty;
            string resolved = UiText.ResolveServerText(raw, allowLocalizedToken: isServer);
            return new SocialMessage
            {
                Sender = m.SenderPlayerId,
                RawText = raw,
                Text = resolved,
                IsServerMessage = isServer,
                TimeMs = m.SendTimeMs,
                BubbleSkinId = m.BubbleSkinId,
                ShareCardSkinId = m.ShareCardSkinId,
                Id = m.SenderPlayerId + ":" + m.SendTimeMs + ":" + raw,
                SenderName = m.SenderPlayerId == PlayerId ? UiText.Get(UiTextIds.GAME_SOCIAL_0055) : UiText.Get(UiTextIds.GAME_SOCIAL_0056) + m.SenderPlayerId
            };
        }

        /// <summary>运行期切换语种后重新按当前活跃语种渲染本地已缓存的系统公告消息。</summary>
        public void RefreshLocalizedMessages()
        {
            bool changed = false;
            foreach (var list in _messages.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var msg = list[i];
                    if (msg == null || !msg.IsServerMessage || string.IsNullOrEmpty(msg.RawText)) continue;
                    string next = UiText.ResolveServerText(msg.RawText, allowLocalizedToken: true);
                    if (!string.Equals(msg.Text, next, StringComparison.Ordinal))
                    {
                        msg.Text = next;
                        changed = true;
                    }
                }
            }
            if (changed) Changed?.Invoke();
        }
        public static bool Matches(SocialChannel c, ChatChannelType proto) => c switch
        { SocialChannel.World => proto == ChatChannelType.World, SocialChannel.Team => proto == ChatChannelType.Team, SocialChannel.System => proto == ChatChannelType.System, _ => false };
        public static int TextLength(string text)
        { int count = 0; for (int i = 0; i < (text ?? "").Length; i++,count++) if (char.IsHighSurrogate(text[i]) && i+1 < text.Length && char.IsLowSurrogate(text[i+1])) i++; return count; }
        public static bool ValidMessage(string text) => !string.IsNullOrWhiteSpace(text) && TextLength(text.Trim()) <= MessageLimit && Encoding.UTF8.GetByteCount(text.Trim()) <= 512;
        public bool PreviewSend(SocialChannel channel, string text, string card = null)
        {
            if (!IsPreview || channel == SocialChannel.System || (!ValidMessage(text) && string.IsNullOrEmpty(card))) return false;
            _messages[channel].Add(NewMessage(PlayerId,text?.Trim() ?? "",card)); if(string.IsNullOrEmpty(card)) _drafts[channel] = "";
            Status = UiText.Get(UiTextIds.GAME_SOCIAL_0060); Changed?.Invoke(); return true;
        }
        public void PreviewIncoming(SocialChannel channel = SocialChannel.World)
        {
            if (!IsPreview) return;
            _messages[channel].Add(NewMessage(2,UiText.Get(UiTextIds.GAME_SOCIAL_0061)));
            _unread[channel]++; Status = UiText.Get(UiTextIds.GAME_SOCIAL_0062); Changed?.Invoke();
        }
        private SocialMessage NewMessage(ulong sender,string text,string card=null) => new SocialMessage { Id=Guid.NewGuid().ToString("N"),Sender=sender,Text=text,Card=card,TimeMs=NowMs,Local=true };
        public bool CreateGroup(string name)
        {
            name=(name??"").Trim(); if(!IsPreview || name.Length==0 || TextLength(name)>24 || _groups.Any(g=>g.Name==name)) { Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0063)); return false; }
            var g=new SocialGroup { Id=Math.Max(NowMs,_groups.Select(existing=>existing.Id).DefaultIfEmpty(0).Max()+1),Name=name,Owner=PlayerId,Announcement=UiText.Get(UiTextIds.GAME_SOCIAL_0064) };g.Members.Add(PlayerId);_groups.Add(g);SelectedGroupId=g.Id;Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0065));return true;
        }
        public bool Invite(IEnumerable<ulong> ids)
        {
            var g=SelectedGroup;if(!IsPreview||g==null)return false;
            var additions=(ids??Array.Empty<ulong>()).Distinct().Where(id=>_people.ContainsKey(id)&&!g.Members.Contains(id)).ToArray();
            if(g.Members.Count+additions.Length>50){Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0066));return false;}g.Members.AddRange(additions);Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0067));return true;
        }
        public bool SaveGroup(string name,string announcement)
        {
            var g=SelectedGroup;name=(name??"").Trim();announcement=(announcement??"").Trim();
            if(!IsPreview||g==null||g.Owner!=PlayerId||name.Length==0||TextLength(name)>24||TextLength(announcement)>100||_groups.Any(other=>other.Id!=g.Id&&other.Name==name))return false;
            g.Name=name;g.Announcement=announcement;Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0068));return true;
        }
        public void SetGroupPinned(bool value){if(IsPreview&&SelectedGroup!=null){SelectedGroup.Pinned=value;Notify(value?UiText.Get(UiTextIds.GAME_SOCIAL_0069):UiText.Get(UiTextIds.GAME_SOCIAL_0070));}}
        public void SetGroupAlerts(bool value){if(IsPreview&&SelectedGroup!=null){SelectedGroup.Alerts=value;Notify(value?UiText.Get(UiTextIds.GAME_SOCIAL_0071):UiText.Get(UiTextIds.GAME_SOCIAL_0072));}}
        public bool SendGroup(string text){if(!IsPreview||SelectedGroup==null||!ValidMessage(text))return false;SelectedGroup.Messages.Add(NewMessage(PlayerId,text.Trim()));SelectedGroup.Draft="";Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0073));return true;}
        public bool LeaveGroup(){if(!IsPreview||SelectedGroup==null)return false;_groups.Remove(SelectedGroup);SelectedGroupId=_groups.FirstOrDefault()?.Id??0;Notify(UiText.Get(UiTextIds.GAME_SOCIAL_0074));return true;}
        public void LoadDemo()
        {
            if(!IsPreview)throw new InvalidOperationException("Sample data is restricted to explicit preview hosts.");
            Reset(1);
            var names=new[]{UiText.Get(UiTextIds.GAME_JUBAOZHAI_0157),UiText.Get(UiTextIds.GAME_JUBAOZHAI_0159),UiText.Get(UiTextIds.GAME_SOCIAL_0075),UiText.Get(UiTextIds.GAME_SOCIAL_0076),UiText.Get(UiTextIds.GAME_SOCIAL_0077),UiText.Get(UiTextIds.GAME_SOCIAL_0078)};
            var portraits=new[]{"hero-headband","29_he_xiangu","24_lu_dongbin","lotus-healer","27_ink_kite_ranger","30_han_xiangzi"};
            for(int i=0;i<names.Length;i++)_people[(ulong)i+1]=new SocialPerson{Id=(ulong)i+1,Name=names[i],Level=28+i,Portrait=portraits[i],Title=new[]{UiText.Get(UiTextIds.GAME_SOCIAL_0079),UiText.Get(UiTextIds.GAME_SOCIAL_0080),UiText.Get(UiTextIds.GAME_SOCIAL_0081),UiText.Get(UiTextIds.GAME_SOCIAL_0082),UiText.Get(UiTextIds.GAME_SOCIAL_0083),UiText.Get(UiTextIds.GAME_SOCIAL_0084)}[i],Online=i!=4};
            var g=new SocialGroup{Id=101,Name=UiText.Get(UiTextIds.GAME_SOCIAL_0085),Owner=1,Announcement=UiText.Get(UiTextIds.GAME_SOCIAL_0086),Pinned=true};g.Members.AddRange(new ulong[]{1,2,3,4});g.Messages.Add(NewMessage(3,UiText.Get(UiTextIds.GAME_SOCIAL_0087)));g.Messages.Add(NewMessage(2,UiText.Get(UiTextIds.GAME_SOCIAL_0088)));g.Messages.Add(NewMessage(1,UiText.Get(UiTextIds.GAME_SOCIAL_0089)));_groups.Add(g);
            var h=new SocialGroup{Id=102,Name=UiText.Get(UiTextIds.GAME_SOCIAL_0090),Owner=2,Announcement=UiText.Get(UiTextIds.GAME_SOCIAL_0091),Unread=2};h.Members.AddRange(new ulong[]{1,2,5,6});h.Messages.Add(NewMessage(6,UiText.Get(UiTextIds.GAME_SOCIAL_0092)));_groups.Add(h);SelectedGroupId=101;
            _messages[SocialChannel.World].AddRange(new[]{NewMessage(3,UiText.Get(UiTextIds.GAME_SOCIAL_0093),"trial"),NewMessage(2,UiText.Get(UiTextIds.GAME_SOCIAL_0094)),NewMessage(5,UiText.Get(UiTextIds.GAME_SOCIAL_0095),"talisman"),NewMessage(4,UiText.Get(UiTextIds.GAME_SOCIAL_0096),"bamboo"),NewMessage(1,UiText.Get(UiTextIds.GAME_SOCIAL_0097)),NewMessage(6,UiText.Get(UiTextIds.GAME_SOCIAL_0098))});
            _messages[SocialChannel.Current].Add(NewMessage(4,UiText.Get(UiTextIds.GAME_SOCIAL_0099)));_messages[SocialChannel.Guild].Add(NewMessage(3,UiText.Get(UiTextIds.GAME_SOCIAL_0100)));
            _rumors.Add(new SocialRumor{Id="r1",Category=RumorCategory.Beast,Title=UiText.Get(UiTextIds.GAME_SOCIAL_0101),Text=UiText.Get(UiTextIds.GAME_SOCIAL_0102),Place=UiText.Get(UiTextIds.GAME_SOCIAL_0103),Coordinates="126, 84",TimeMs=NowMs,AppearsAtMs=NowMs+180000,Icon="round_badge_compass"});
            _rumors.Add(new SocialRumor{Id="r2",Category=RumorCategory.Treasure,Title=UiText.Get(UiTextIds.GAME_SOCIAL_0104),Text=UiText.Get(UiTextIds.GAME_SOCIAL_0105),TimeMs=NowMs-90000,Icon="icon-pill"});
            _rumors.Add(new SocialRumor{Id="r3",Category=RumorCategory.Victory,Title=UiText.Get(UiTextIds.GAME_SOCIAL_0106),Text=UiText.Get(UiTextIds.GAME_SOCIAL_0107),TimeMs=NowMs-180000,Icon="round_badge_taiji"});
            _rumors.Add(new SocialRumor{Id="r4",Category=RumorCategory.Beast,Title=UiText.Get(UiTextIds.GAME_SOCIAL_0101),Text=UiText.Get(UiTextIds.GAME_SOCIAL_0108),Place=UiText.Get(UiTextIds.GAME_SOCIAL_0109),Coordinates="72, 119",TimeMs=NowMs-240000,Ended=true,Icon="round_badge_compass"});
            _rumors.Add(new SocialRumor{Id="r5",Category=RumorCategory.Treasure,Title=UiText.Get(UiTextIds.GAME_SOCIAL_0104),Text=UiText.Get(UiTextIds.GAME_SOCIAL_0110),TimeMs=NowMs-300000,Icon="icon-chest"});
            Status=UiText.Get(UiTextIds.GAME_SOCIAL_0111);Changed?.Invoke();
        }
    }
}
