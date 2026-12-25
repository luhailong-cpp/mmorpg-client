using System;
using System.Globalization;
using System.Linq;
using Friendpb;
using MmorpgClient.Game.Social;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 赠礼弹窗里的好友名单：点一位就把编号填进输入框，也可以照旧手填。相识最久的排在前面并标出天数——
    /// 送礼要求好友满 7 天，够不够由服务端裁定，这里不替它拦。
    /// </summary>
    public sealed class GiftFriendPicker
    {
        public const int PageSize = 6;
        private const int Columns = 3;

        private readonly RectTransform _rows;
        private readonly TMP_InputField _target;
        private readonly Func<ulong> _serverNowSec;
        private readonly TMP_Text _page;
        private readonly Button _previous, _next, _refresh;
        private FriendClient _friends;
        private int _pageIndex;

        /// <summary>占用 card 里从 (x, y) 起 868 × 184 的一块。</summary>
        public GiftFriendPicker(UnityEngine.Transform card, float x, float y, TMP_InputField target, Func<ulong> serverNowSec)
        {
            _target = target; _serverNowSec = serverNowSec;
            _rows = QdaoUguiFactory.CreateRect("GiftFriendRows", card, x, y, 868f, 124f);
            _previous = PagerButton(card, "GiftFriendPrevious", UiTextIds.UI_CORELOOP_0296, x, y, () => Move(-1));
            _page = QdaoUguiFactory.CreateText("GiftFriendPage", card, x + 160f, y + 136f, 378f, 48f,
                "", 20f, AppearanceUiArt.MutedInk, TextAlignmentOptions.Center);
            _next = PagerButton(card, "GiftFriendNext", UiTextIds.UI_CORELOOP_0297, x + 548f, y, () => Move(1));
            _refresh = PagerButton(card, "GiftFriendRefresh", UiTextIds.UI_BATTLE_0456, x + 718f, y,
                () => _friends?.Refresh(FriendLists.Friends));
            // 点选和手填走同一条路：输入框里是谁，谁那一格就点亮，送出前看得清是送给谁。
            _target.onValueChanged.AddListener(_ => Render());
        }

        private static Button PagerButton(UnityEngine.Transform card, string name, uint label, float x, float y, Action clicked) =>
            AppearanceUiArt.ActionButton(card, name, UiText.Get(label), x, y + 136f, 150f, 48f, clicked, fontSize: 20f);

        /// <summary>弹窗打开时调用。每次都重拉：上次看过之后好友可能已经变了。</summary>
        public void Open(FriendClient friends)
        {
            Close();
            _friends = friends; _pageIndex = 0;
            if (_friends != null) _friends.Changed += Render;
            _friends?.Refresh(FriendLists.Friends);
            Render();
        }

        public void Close()
        {
            if (_friends != null) _friends.Changed -= Render;
            _friends = null;
        }

        private void Move(int delta) { _pageIndex += delta; Render(); }

        private void Render()
        {
            SocialUiArt.Clear(_rows);
            int count = _friends?.Friends.Count ?? 0, pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            _pageIndex = Math.Max(0, Math.Min(_pageIndex, pages - 1));
            _page.text = UiText.Format(UiTextIds.UI_TEAM_0071, _pageIndex + 1, pages, count);
            _previous.interactable = _pageIndex > 0;
            _next.interactable = _pageIndex + 1 < pages;
            _refresh.interactable = _friends != null && !_friends.Busy;
            if (count == 0)
            {
                QdaoUguiFactory.CreateText("GiftFriendEmpty", _rows, 0f, 0f, 868f, 124f,
                    FriendWindow.EmptyText(_friends, FriendLists.Friends), 22f, AppearanceUiArt.MutedInk, TextAlignmentOptions.Center);
                return;
            }
            string chosen = _target.text.Trim();
            int cell = 0;
            foreach (var friend in _friends.Friends.OrderBy(entry => entry.SinceMs).Skip(_pageIndex * PageSize).Take(PageSize))
            {
                string id = friend.FriendPlayerId.ToString(CultureInfo.InvariantCulture);
                string name = string.IsNullOrWhiteSpace(friend.Name) ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163, id) : friend.Name;
                AppearanceUiArt.ActionButton(_rows, "GiftFriend_" + id, UiText.Format(UiTextIds.UI_GAMEPLAY_0036, name, KnownDays(friend)),
                    cell % Columns * 294f, cell / Columns * 66f, 280f, 58f, () => _target.text = id, primary: id == chosen, fontSize: 21f);
                ++cell;
            }
        }

        private long KnownDays(FriendEntry friend) =>
            Math.Max(0L, ((long)_serverNowSec() - friend.SinceMs / 1000L) / 86400L);
    }
}
