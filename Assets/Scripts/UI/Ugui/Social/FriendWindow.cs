using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MmorpgClient.Game.Social;
using MmorpgClient.Localization;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Social.SocialUiArt;

namespace MmorpgClient.UI.Ugui.Social
{
    /// <summary>
    /// 好友窗：好友、申请、屏蔽、推荐四页，加按玩家编号添加。只显示服务端名单，不使用预览人物，不在客户端裁定关系。
    /// </summary>
    public sealed class FriendWindow : IDisposable
    {
        public const int PageSize = 5;
        private const float RowHeight = 86f;
        private const string CancelConfirmation = "FriendConfirmCancel";
        private static readonly FriendLists[] TabOrder =
            { FriendLists.Friends, FriendLists.Requests, FriendLists.Blocks, FriendLists.Recommendations };

        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public RectTransform Root => _root;
        public FriendLists CurrentTab { get; private set; } = FriendLists.Friends;
        private readonly RectTransform _root, _frame, _rows;
        private readonly Image _shellImg;
        private readonly TMP_InputField _target;
        private readonly TMP_Text _titleText, _addLabel, _status, _page;
        private readonly Button _closeBtn, _refresh, _add, _previous, _next;
        private readonly Dictionary<FriendLists, Button> _tabs = new();
        private readonly Viewport.PortraitLayoutSnapshot _portraitSnapshot = new Viewport.PortraitLayoutSnapshot();
        private bool _isPortraitLayout;
        private FriendClient _client;
        private GameObject _returnFocus;
        private int _pageIndex;
        private ulong _confirmingPlayer;
        private bool _confirmingBlock;

        public FriendWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("FriendWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .11f, .08f, .76f); shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("FriendFrame", _root, 1800, 890);
            _frame = frame;
            QdaoMaster1to1.AttachSafeFit(frame, 1913f, 1020f);
            string title = FriendClient.ListName(FriendLists.Friends);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, 1800f, 890f, QdaoWindowShellKind.ArenaScroll, 1020f, title, Hide,
                shellObjectName: "FriendShellV3",
                titleObjectName: "FriendTitle",
                closeButtonName: "FriendClose",
                titleFontMax: 40f, titleFontMin: 24f);
            if (shell.Mounted)
            {
                _shellImg = shell.ShellImage;
                _titleText = shell.TitleText;
                _closeBtn = shell.CloseButton;
            }
            else
            {
                _shellImg = Art(frame, "window_frame", 0, 0, 1800, 890);
                _titleText = Text(frame, title, 100, 24, 1200, 60, 40, Jade, heading: true);
                _closeBtn = Button(frame, "FriendClose", UiText.Get(UiTextIds.COMMON_CLOSE), 1530, 24, 180, 58, Hide);
            }
            for (int i = 0; i < TabOrder.Length; ++i)
            {
                var tab = TabOrder[i];
                _tabs[tab] = Button(frame, "FriendTab_" + tab, FriendClient.ListName(tab), 100 + i * 236, 92, 222, 62, () => Select(tab));
                ShrinkLongLabel(_tabs[tab]);
            }
            _refresh = Button(frame, "FriendRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456), 1490, 92, 220, 62, RefreshTab);
            _addLabel = Text(frame, UiText.Get(UiTextIds.UI_SOCIAL_0002), 100, 168, 190, 60, 28, Jade);
            _target = Input(frame, "FriendTargetPlayerId", UiText.Get(UiTextIds.UI_SOCIAL_0003), "", 310, 168, 1120, 60, limit: 20);
            _target.contentType = TMP_InputField.ContentType.IntegerNumber;
            _add = Button(frame, "FriendAdd", UiText.Get(UiTextIds.UI_SOCIAL_0004), 1450, 168, 260, 60, AddEntered, true);
            _rows = QdaoUguiFactory.CreateRect("FriendRows", frame, 100, 246, 1610, RowHeight * PageSize);
            _previous = Button(frame, "FriendPrevious", UiText.Get(UiTextIds.UI_CORELOOP_0296), 168, 706, 200, 60, () => Move(-1));
            _page = Text(frame, "", 390, 708, 1080, 60, 26, Muted, align: TextAlignmentOptions.Center);
            _next = Button(frame, "FriendNext", UiText.Get(UiTextIds.UI_CORELOOP_0297), 1500, 706, 210, 60, () => Move(1));
            _status = Text(frame, UiText.Get(UiTextIds.GAME_SOCIAL_0013), 188, 782, 1522, 50, 24, Muted, name: "FriendStatus");
        }

        public void Bind(FriendClient client)
        {
            if (_client != null) _client.Changed -= Render;
            Hide(); _client = client; _target.SetTextWithoutNotify("");
            if (_client != null) _client.Changed += Render;
        }

        public void Show(FriendLists tab)
        {
            if (!IsVisible) _returnFocus = EventSystem.current?.currentSelectedGameObject;
            _root.gameObject.SetActive(true); _root.SetAsLastSibling();
            SwitchTo(tab);
            // 申请数显示在页签上，停在哪一页都要拉。
            _client?.Refresh(tab | FriendLists.Requests);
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

        public void ResetSession() { Hide(); _target.SetTextWithoutNotify(""); Clear(_rows); }

        private void Select(FriendLists tab)
        {
            SwitchTo(tab);
            // 推荐名单不会过期：切回来还是那一批，点「刷新」才换。
            if (tab != FriendLists.Recommendations || _client?.IsLoaded(tab) != true) _client?.Refresh(tab);
        }

        private void SwitchTo(FriendLists tab) { CurrentTab = tab; _pageIndex = 0; AskConfirmation(0, false); }

        private void RefreshTab() { _confirmingPlayer = 0; _client?.Refresh(CurrentTab); }

        private void Move(int delta) { _pageIndex += delta; AskConfirmation(0, false); }

        private void AddEntered()
        {
            if (!ulong.TryParse(_target.text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong target) || target == 0)
            { _status.text = UiText.Get(UiTextIds.GAME_TEAM_0020); return; }
            _client?.AddFriend(target);
        }

        private int RowCount => _client == null ? 0 : CurrentTab switch
        {
            FriendLists.Friends => _client.Friends.Count,
            FriendLists.Requests => _client.Pending.Count,
            FriendLists.Blocks => _client.Blocks.Count,
            _ => _client.Recommendations.Count,
        };

        private void Render()
        {
            if (!IsVisible) return;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            string rowFocus = selected != null && selected.transform.IsChildOf(_rows) ? selected.name : null;
            Clear(_rows);
            int count = RowCount, pages = Math.Max(1, (count + PageSize - 1) / PageSize);
            _pageIndex = Math.Max(0, Math.Min(_pageIndex, pages - 1));
            foreach (var pair in _tabs)
            {
                bool active = pair.Key == CurrentTab;
                pair.Value.image.sprite = Load(active ? "tab_selected" : "tab_normal");
                var label = pair.Value.GetComponentInChildren<TMP_Text>();
                label.color = active ? Cream : QdaoUguiTheme.GuildRichInk;
                label.text = pair.Key == FriendLists.Requests ? RequestsLabel(FriendClient.ListName(pair.Key), _client?.Pending.Count ?? 0)
                    : FriendClient.ListName(pair.Key);
            }
            _status.text = _client?.Status ?? UiText.Get(UiTextIds.GAME_SOCIAL_0013);
            _page.text = UiText.Format(UiTextIds.UI_TEAM_0071, _pageIndex + 1, pages, count);
            _add.interactable = _refresh.interactable = _client != null && !_client.Busy;
            _previous.interactable = _pageIndex > 0;
            _next.interactable = _pageIndex + 1 < pages;
            float rowStride = _isPortraitLayout ? 176f : RowHeight;
            float rowW = _isPortraitLayout ? 892f : 1590f;
            if (count == 0)
                Text(_rows, EmptyText(_client, CurrentTab), 32, _isPortraitLayout ? 240f : 130f, rowW - 64f, 130, 32, Muted, align: TextAlignmentOptions.Center, name: "FriendEmpty");
            for (int row = 0, index = _pageIndex * PageSize; row < PageSize && index < count; ++row, ++index)
            {
                DrawRow(index, row * rowStride);
                Line(_rows, 0, row * rowStride + rowStride - 3, rowW);
            }
            if (rowFocus == null) return;
            var buttons = _rows.GetComponentsInChildren<Button>().Where(button => button.interactable).ToList();
            var focus = buttons.Find(button => button.name == rowFocus);
            if (focus == null) focus = buttons.Find(button => button.name == CancelConfirmation);
            EventSystem.current.SetSelectedGameObject((focus != null ? focus : _refresh).gameObject);
        }

        /// <summary>有待处理申请时在名字后面带上份数，仙友会的好友按钮也用这个写法。</summary>
        public static string RequestsLabel(string name, int requests) => requests > 0 ? name + " · " + requests : name;

        /// <summary>名单一行都没有时写什么。没读到和读到空名单是两回事，不能把读取失败说成没有好友。</summary>
        public static string EmptyText(FriendClient client, FriendLists list)
        {
            if (client == null || !client.IsLoaded(list))
                return UiText.Format(client?.Busy == true ? UiTextIds.GAME_TEAM_0139 : UiTextIds.GAME_TEAM_0144,
                    FriendClient.ListName(list));
            return UiText.Get(list switch
            {
                FriendLists.Friends => UiTextIds.GAME_TEAM_0160,
                FriendLists.Requests => UiTextIds.UI_SOCIAL_0008,
                FriendLists.Blocks => UiTextIds.UI_TRIALJOURNAL_0048,
                _ => UiTextIds.UI_TEAM_0082,
            });
        }

        private void DrawRow(int index, float y)
        {
            bool enabled = !_client.Busy && _client.IsFresh(CurrentTab);
            switch (CurrentTab)
            {
                case FriendLists.Friends:
                {
                    var friend = _client.Friends[index];
                    ulong id = friend.FriendPlayerId;
                    DrawProfile(y, id, friend.Name, friend.Level, friend.ZoneId, friend.IsOnline,
                        friend.ClassId, friend.Gender, friend.AppearanceId);
                    if (DrawConfirmation(id, y, enabled)) break;
                    RowButton("RemoveFriend_" + id, UiTextIds.UI_BATTLE_0135, 1, y, () => AskConfirmation(id, false), false, enabled);
                    BlockButton(id, y, enabled);
                    break;
                }
                case FriendLists.Requests:
                {
                    var request = _client.Pending[index];
                    ulong requestId = request.RequestId, from = request.FromPlayerId;
                    DrawPerson(y, from, null, null,
                        UiText.Get(requestId == 0 ? UiTextIds.UI_SOCIAL_0009 : UiTextIds.UI_SOCIAL_0010), Muted);
                    if (DrawConfirmation(from, y, enabled)) break;
                    enabled &= requestId != 0;
                    RowButton("AcceptFriend_" + requestId, UiTextIds.UI_GUILD_0268, 0, y, () => _client?.AcceptFriend(requestId), true, enabled);
                    RowButton("RejectFriend_" + requestId, UiTextIds.BATTLE_CHALLENGE_DECLINE, 1, y, () => _client?.RejectFriend(requestId), false, enabled);
                    BlockButton(from, y, !_client.Busy);
                    break;
                }
                case FriendLists.Blocks:
                {
                    ulong id = _client.Blocks[index].BlockedPlayerId;
                    DrawPerson(y, id, null, null, FriendClient.ListName(FriendLists.Blocks), Muted);
                    RowButton("UnblockPlayer_" + id, UiTextIds.UI_BATTLE_0135, 2, y, () => _client?.Unblock(id), false, enabled);
                    break;
                }
                default:
                {
                    var candidate = _client.Recommendations[index];
                    ulong id = candidate.CandidatePlayerId;
                    DrawProfile(y, id, candidate.Name, candidate.Level, candidate.ZoneId, candidate.IsOnline,
                        candidate.ClassId, candidate.Gender, candidate.AppearanceId);
                    RowButton("AddFriend_" + id, UiTextIds.UI_SOCIAL_0004, 2, y, () => _client?.AddFriend(id), true, enabled);
                    break;
                }
            }
        }

        private void DrawProfile(float y, ulong id, string name, uint level, uint zoneId, bool online,
            uint classId, uint gender, string appearanceId)
        {
            bool known = !string.IsNullOrEmpty(appearanceId) || classId is >= 1 and <= 4 && gender is 1 or 2;
            DrawPerson(y, id, name,
                known ? QdaoCharacterCatalog.LoadPortrait(QdaoCharacterCatalog.ResolveRole(classId, gender, appearanceId)) : null,
                UiText.Get(online ? UiTextIds.UI_GUILD_0229 : UiTextIds.UI_GUILD_0235)
                    + (level > 0 ? "  ·  " + UiText.Format(UiTextIds.UI_GUILD_0374, level) : "")
                    + (zoneId > 0 ? "  ·  " + UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0052, zoneId) : "")
                    + "  ·  " + UiText.Get(UiTextIds.UI_JUBAOZHAI_0297) + id,
                online ? Jade : Muted);
        }

        private void DrawPerson(float y, ulong id, string name, Sprite portrait, string details, Color detailsColor)
        {
            Portrait(_rows, "FriendPortrait_" + id, portrait, 6, y + 8, 72);
            float textW = _isPortraitLayout ? 780f : 900f;
            // 资料还没同步到时只报编号，不编名字。
            Text(_rows, string.IsNullOrWhiteSpace(name) ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163, id) : name,
                96, y + 4, textW, 46, 28, Jade, name: "FriendName_" + id);
            Text(_rows, details, 96, y + 48, textW, 36, 21, detailsColor, name: "FriendDetails_" + id);
        }

        private void BlockButton(ulong playerId, float y, bool enabled) =>
            RowButton("BlockPlayer_" + playerId, UiTextIds.UI_BATTLE_0219, 2, y, () => AskConfirmation(playerId, true), false, enabled);

        /// <summary>
        /// 删好友和拉黑撤不回（加回来以后，赠礼要求的好友天数从头算），第一下只把这一行换成「取消 / 确认」。
        /// 取消正好落在刚点过的位置：手快连点两下只会取消，不会把人删掉。
        /// </summary>
        private bool DrawConfirmation(ulong playerId, float y, bool enabled)
        {
            if (_confirmingPlayer != playerId) return false;
            bool block = _confirmingBlock;
            RowButton(CancelConfirmation, UiTextIds.COMMON_CANCEL, block ? 2 : 1, y, () => AskConfirmation(0, false), false, true);
            RowButton((block ? "ConfirmBlock_" : "ConfirmRemove_") + playerId,
                block ? UiTextIds.COMMON_CONFIRM : UiTextIds.UI_TACTICALPUZZLE_0027, block ? 1 : 2, y, () =>
                {
                    _confirmingPlayer = 0;
                    if (block) _client?.Block(playerId); else _client?.RemoveFriend(playerId);
                }, true, enabled);
            return true;
        }

        private void AskConfirmation(ulong playerId, bool block)
        { _confirmingPlayer = playerId; _confirmingBlock = block; Render(); }

        private void RowButton(string name, uint label, int column, float y, Action clicked, bool primary, bool enabled)
        {
            float bx = _isPortraitLayout ? (304f + column * 196f) : (1010f + column * 196f);
            float by = _isPortraitLayout ? (y + 98f) : (y + 12f);
            ShrinkLongLabel(Button(_rows, name, UiText.Get(label), bx, by, 184f, 60f, clicked, primary, enabled, 25f));
        }

        /// <summary>英文比中文长，放不下时缩字而不是截断。</summary>
        private static void ShrinkLongLabel(Button button)
        {
            var label = button.GetComponentInChildren<TMP_Text>();
            label.fontSizeMax = label.fontSize; label.fontSizeMin = 14f; label.enableAutoSizing = true;
        }

        public void Dispose()
        {
            if (_client != null) _client.Changed -= Render;
            _client = null; Hide();
        }

        public void ApplyViewportLayout(Viewport.ViewportSnapshot snapshot)
        {
            if (_frame == null) return;
            bool wasPortrait = _isPortraitLayout;
            _isPortraitLayout = snapshot.IsPortrait;
            var fit = _frame.GetComponent<QdaoMaster1to1Fit>();

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                fit?.Configure(1913f, 1020f);
                if (wasPortrait && IsVisible) Render();
                return;
            }

            const float fw = 996f;
            const float fh = 1440f;
            _portraitSnapshot.PlaceCentered(_frame, fw, fh);
            fit?.Configure(fw, fh);

            if (_shellImg != null)
            {
                var shellRt = _shellImg.rectTransform;
                _portraitSnapshot.PlaceTopLeft(shellRt, 0f, 0f, fw, fh);
                var grain = shellRt.Find("PaperGrainOverlay") as RectTransform;
                if (grain != null) _portraitSnapshot.PlaceTopLeft(grain, 18f, 18f, fw - 36f, fh - 36f);
                var well = shellRt.Find("InnerChamberWell") as RectTransform;
                if (well != null) _portraitSnapshot.PlaceTopLeft(well, 22f, 34f, fw - 44f, fh - 58f);
                var mtn = shellRt.Find("BottomMountain") as RectTransform;
                if (mtn != null) _portraitSnapshot.PlaceTopLeft(mtn, 24f, fh - 72f, fw - 48f, 62f);
                var br = shellRt.Find("BlossomBR") as RectTransform;
                if (br != null) _portraitSnapshot.PlaceTopLeft(br, fw - 151f, fh - 165f, 172f, 170f);
                var bl = shellRt.Find("BlossomBL") as RectTransform;
                if (bl != null) _portraitSnapshot.PlaceTopLeft(bl, -20f, fh - 187f, 157f, 192f);
                var plaque = shellRt.Find("TitlePlaque") as RectTransform;
                if (plaque != null) _portraitSnapshot.PlaceTopLeft(plaque, (fw - 540f) * 0.5f, -58f, 540f, 100f);
                var trTassel = shellRt.Find("CloseTassel") as RectTransform;
                if (trTassel != null) _portraitSnapshot.PlaceTopLeft(trTassel, fw - 20f, 35f, 62f, 142f);
            }
            if (_titleText != null) _portraitSnapshot.PlaceTopLeft(_titleText.rectTransform, (fw - 380f) * 0.5f, -24f, 380f, 48f);
            if (_closeBtn != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_closeBtn.transform, fw - 84f, -48f, 104f, 108f);

            for (int i = 0; i < TabOrder.Length; i++)
            {
                if (_tabs.TryGetValue(TabOrder[i], out var tabBtn) && tabBtn != null)
                    _portraitSnapshot.PlaceTopLeft((RectTransform)tabBtn.transform, 52f + i * 226f, 68f, 214f, 60f);
            }

            if (_addLabel != null) _portraitSnapshot.PlaceTopLeft(_addLabel.rectTransform, 52f, 146f, 144f, 60f);
            if (_target != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_target.transform, 204f, 146f, 368f, 60f);
            if (_add != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_add.transform, 584f, 146f, 180f, 60f);
            if (_refresh != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_refresh.transform, 774f, 146f, 170f, 60f);

            if (_rows != null) _portraitSnapshot.PlaceTopLeft(_rows, 52f, 224f, 892f, 888f);

            if (_previous != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_previous.transform, 52f, 1144f, 220f, 68f);
            if (_page != null) _portraitSnapshot.PlaceTopLeft(_page.rectTransform, 284f, 1148f, 428f, 60f);
            if (_next != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_next.transform, 724f, 1144f, 220f, 68f);
            if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, 56f, 1236f, 884f, 52f);

            if (IsVisible) Render();
        }
    }
}
