using System;
using System.Globalization;
using MmorpgClient.Game.Social;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Social.SocialUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Social
{
    /// <summary>真实好友申请入口；不使用预览人物，不在客户端裁定关系。</summary>
    public sealed class FriendRequestsWindow : IDisposable
    {
        public const int PageSize = 5;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RectTransform Root => _root;
        private readonly RectTransform _root, _rows;
        private readonly TMP_InputField _target;
        private readonly TMP_Text _status, _page;
        private readonly Button _refresh, _add, _previous, _next;
        private FriendClient _client;
        private GameObject _returnFocus;
        private int _pageIndex;

        public FriendRequestsWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("FriendRequestsWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .11f, .08f, .76f); shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("FriendRequestsFrame", _root, 1800, 890);
            QdaoMaster1to1.AttachSafeFit(frame, 1913f, 1020f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, 1800f, 890f, QdaoWindowShellKind.ArenaScroll, 1020f,
                UiText.Get(UiTextIds.UI_SOCIAL_0001), Hide,
                shellObjectName: "FriendRequestsShellV3",
                titleObjectName: "FriendRequestsTitle",
                closeButtonName: "FriendRequestsClose",
                titleFontMax: 40f, titleFontMin: 24f);
            if (!shell.Mounted)
            {
                Art(frame, "window_frame", 0, 0, 1800, 890);
                Text(frame, UiText.Get(UiTextIds.UI_SOCIAL_0001), 100, 42, 1200, 80, 48, Jade, heading: true);
                Button(frame, "FriendRequestsClose", UiText.Get(UiTextIds.COMMON_CLOSE), 1530, 50, 180, 62, Hide);
            }
            Text(frame, UiText.Get(UiTextIds.UI_SOCIAL_0002), 100, 96, 190, 62, 30, Jade);
            _target = Input(frame, "FriendTargetPlayerId", UiText.Get(UiTextIds.UI_SOCIAL_0003), "", 310, 96, 760, 66, limit: 20);
            _target.contentType = TMP_InputField.ContentType.IntegerNumber;
            _add = Button(frame, "FriendAdd", UiText.Get(UiTextIds.UI_SOCIAL_0004), 1100, 96, 270, 66, Add, true);
            _refresh = Button(frame, "FriendRequestsRefresh", UiText.Get(UiTextIds.UI_SOCIAL_0005), 1400, 96, 310, 66, () => _client?.RefreshPending());
            _rows = QdaoUguiFactory.CreateRect("FriendRequestRows", frame, 100, 194, 1610, 480);
            _previous = Button(frame, "FriendRequestsPrevious", UiText.Get(UiTextIds.UI_CORELOOP_0296), 168, 702, 200, 60, () => Move(-1));
            _page = Text(frame, "", 390, 704, 1080, 60, 26, Muted, align: TextAlignmentOptions.Center);
            _next = Button(frame, "FriendRequestsNext", UiText.Get(UiTextIds.UI_CORELOOP_0297), 1500, 702, 210, 60, () => Move(1));
            _status = Text(frame, UiText.Get(UiTextIds.GAME_SOCIAL_0013), 188, 782, 1522, 50, 24, Muted,
                name: "FriendRequestsStatus");
        }

        public void Bind(FriendClient client)
        {
            if (_client != null) _client.Changed -= Render;
            Hide(); _client = client; _pageIndex = 0; _target.SetTextWithoutNotify("");
            if (_client != null) _client.Changed += Render;
        }

        public void Show()
        {
            if (!IsVisible) _returnFocus = EventSystem.current?.currentSelectedGameObject;
            _root.gameObject.SetActive(true); _root.SetAsLastSibling(); _pageIndex = 0;
            Render(); _client?.RefreshPending();
            EventSystem.current?.SetSelectedGameObject(_target.gameObject);
        }

        public void Hide()
        {
            if (_root == null) return;
            bool visible = IsVisible; _root.gameObject.SetActive(false);
            if (visible) EventSystem.current?.SetSelectedGameObject(
                _returnFocus != null && _returnFocus.activeInHierarchy ? _returnFocus : null);
            _returnFocus = null;
        }

        public void ResetSession() { Hide(); _pageIndex = 0; _target.SetTextWithoutNotify(""); Clear(_rows); }

        private void Add()
        {
            if (!ulong.TryParse(_target.text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong target) || target == 0)
            { _status.text = UiText.Get(UiTextIds.GAME_TEAM_0020); return; }
            _client?.AddFriend(target);
        }

        private void Move(int delta) { _pageIndex += delta; Render(); }

        private void Render()
        {
            if (!IsVisible) return;
            Clear(_rows);
            int count = _client?.Pending.Count ?? 0, pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            _pageIndex = Math.Max(0, Math.Min(_pageIndex, pages - 1));
            _status.text = _client?.Status ?? UiText.Get(UiTextIds.GAME_SOCIAL_0013);
            _page.text = UiText.Format(UiTextIds.UI_SOCIAL_0006,_pageIndex + 1,pages,count);
            bool available = _client != null && !_client.Busy;
            _add.interactable = _refresh.interactable = available;
            _previous.interactable = _pageIndex > 0;
            _next.interactable = _pageIndex + 1 < pages;
            if (count == 0)
            {
                Text(_rows, _client?.Busy == true ? UiText.Get(UiTextIds.UI_SOCIAL_0007) : UiText.Get(UiTextIds.UI_SOCIAL_0008),
                    40, 120, 1500, 130, 34, Muted, align: TextAlignmentOptions.Center);
                return;
            }
            for (int row = 0, index = _pageIndex * PageSize; row < PageSize && index < count; ++row, ++index)
            {
                var request = _client.Pending[index].Clone();
                float y = row * 94;
                Text(_rows, UiText.Get(UiTextIds.GAME_SOCIAL_0056) + request.FromPlayerId, 10, y + 2, 850, 46, 28, Jade);
                Text(_rows, request.RequestId == 0 ? UiText.Get(UiTextIds.UI_SOCIAL_0009) : UiText.Get(UiTextIds.UI_SOCIAL_0010), 10, y + 48,
                    850, 36, 20, Muted);
                bool actionable = available && _client.HasFreshPending && request.RequestId != 0;
                Button(_rows, "AcceptFriend_" + request.RequestId, UiText.Get(UiTextIds.UI_GUILD_0268), 1080, y + 16, 220, 62,
                    () => _client?.AcceptFriend(request.RequestId), true, enabled: actionable);
                Button(_rows, "RejectFriend_" + request.RequestId, UiText.Get(UiTextIds.BATTLE_CHALLENGE_DECLINE), 1330, y + 16, 220, 62,
                    () => _client?.RejectFriend(request.RequestId), enabled: actionable);
                Line(_rows, 0, y + 90, 1580);
            }
        }

        public void Dispose()
        {
            if (_client != null) _client.Changed -= Render;
            _client = null; Hide();
        }
    }
}
