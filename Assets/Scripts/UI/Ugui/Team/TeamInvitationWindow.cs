using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MmorpgClient.Game.Team;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Team
{
    /// <summary>Four real candidate sources share one invitation action and the existing TeamV2 skin.</summary>
    public sealed class TeamInvitationWindow
    {
        public const int PageSize = 6;
        public event Action<TeamInvitationSource, string> RefreshRequested;
        public event Action<ulong> InviteRequested;
        public event Action LoadMoreRequested;
        public event Action CreateRequested;
        public event Action Closed;
        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        /// <summary>生产宿主提供队伍视图新鲜度；只读候选查询不受影响，离线预览可省略。</summary>
        public Func<bool> FreshViewAvailable { get; set; }
        public TeamInvitationSource Source { get; private set; }
        public string Query => _search.text.Trim();
        public int PageIndex { get; private set; }
        private readonly RectTransform _root, _frame, _list;
        private readonly Image _shellImg, _listBg;
        private readonly TMP_InputField _search, _manualId;
        private readonly TMP_Text _titleText, _subtitleHint, _searchLabel, _manualLabel, _notice, _status, _page;
        private readonly Button _close, _refresh, _searchButton, _previous, _next, _manualInvite, _create, _backBtn;
        private readonly Dictionary<TeamInvitationSource, Button> _tabs = new();
        private readonly List<TeamRole> _candidates = new();
        private readonly Viewport.PortraitLayoutSnapshot _portraitSnapshot = new Viewport.PortraitLayoutSnapshot();
        private bool _isPortraitLayout;
        private TeamUiState _state;
        private string _directoryStatus = "", _localStatus = "", _activeQuery = "";
        private bool _loading, _hasMore;
        private GameObject _returnFocus;
        private static readonly Color Ink = QdaoUguiTheme.Html("#304736");
        private static readonly Color Muted = QdaoUguiTheme.Html("#6C6854");
        private static readonly Color Jade = QdaoUguiTheme.Html("#315D40");

        public TeamInvitationWindow(UnityEngine.Transform parent)
        {
            _root = QdaoUguiFactory.CreateStretch("TeamInvitationWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);
            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .10f, .08f, .76f);
            shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("TeamInvitationFrame", _root, 2200, 916);
            _frame = frame;
            QdaoMaster1to1.AttachSafeFit(frame, 2200f, 916f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                frame, 2200f, 916f, QdaoWindowShellKind.CoreWide, 1044f,
                UiText.Get(UiTextIds.UI_TEAM_0052), Hide,
                shellObjectName: "TeamInvitationShellV3",
                titleObjectName: "TeamInvitationTitle",
                closeButtonName: "CloseTeamInvitations",
                titleFontMax: 42f, titleFontMin: 24f);
            if (shell.Mounted)
            {
                _shellImg = shell.ShellImage;
                _titleText = shell.TitleText;
                _close = shell.CloseButton;
            }
            else
            {
                _shellImg = TeamUiArt.Art(frame, "main_frame", 0, 0, 2200, 916);
                TeamUiArt.Art(frame, "title_plate", 680, -46, 840, 148);
                _titleText = TeamUiArt.Text(frame, UiText.Get(UiTextIds.UI_TEAM_0052), 778, -22, 644, 96, 60,
                    TeamUiArt.Cream, TextAlignmentOptions.Center);
                TeamUiArt.Art(frame, "lantern", 42, -20, 52, 98, true);
                TeamUiArt.Art(frame, "close_tassel", 2107, 91, 33, 91, true);
                _close = Control(frame, "CloseTeamInvitations", "", 2084, 20, 76, 76, Hide, key: "close");
            }
            int index = 0;
            foreach (TeamInvitationSource source in Enum.GetValues(typeof(TeamInvitationSource)))
            {
                var captured = source;
                _tabs[source] = Control(frame, "TeamInvitationTab_" + source, SourceName(source),
                    88 + index++ * 330, 110, 306, 62, () => SelectSource(captured), size: 30);
            }
            _subtitleHint = Label(frame, UiText.Get(UiTextIds.UI_TEAM_0053), 1478, 114, 620, 54, 28, Muted, TextAlignmentOptions.MidlineRight);
            _searchLabel = Label(frame, UiText.Get(UiTextIds.UI_TEAM_0054), 88, 190, 180, 54, 28, Jade);
            _search = Input(frame, "TeamInvitationSearch", 280, 184, 1176, 64, UiText.Get(UiTextIds.UI_TEAM_0055), 64);
            _search.onSubmit.AddListener(_ => RequestRefresh());
            _searchButton = Control(frame, "SearchTeamInvitations", UiText.Get(UiTextIds.UI_TEAM_0056), 1480, 184, 272, 64, RequestRefresh, true);
            _refresh = Control(frame, "RefreshTeamInvitations", UiText.Get(UiTextIds.UI_BATTLE_0456), 1776, 184, 336, 64, RequestRefresh);
            _notice = Label(frame, "", 88, 258, 2024, 46, 25, Muted);
            _notice.name = "TeamInvitationNotice";
            _listBg = QdaoWindowShellV3.CreatePaperCard(frame, "TeamInvitationListBg", 82f, 308f, 2036f, 430f, new Color(0.96f, 0.93f, 0.85f, 0.94f));
            _list = QdaoUguiFactory.CreateRect("TeamInvitationCandidates", frame, 88, 314, 2024, 418);
            _manualLabel = Label(frame, UiText.Get(UiTextIds.UI_TEAM_0057), 196, 756, 160, 50, 26, Jade);
            _manualId = Input(frame, "TeamInvitationPlayerId", 364, 748, 412, 60, UiText.Get(UiTextIds.UI_SOCIAL_0003), 20);
            _manualId.contentType = TMP_InputField.ContentType.IntegerNumber;
            _manualInvite = Control(frame, "InviteTeamById", UiText.Get(UiTextIds.UI_GUILD_0367), 794, 748, 236, 60, InviteById, true, size: 27);
            _previous = Control(frame, "TeamInvitationPrevious", UiText.Get(UiTextIds.UI_CORELOOP_0296), 1334, 748, 208, 60, () => MovePage(-1), size: 26);
            _page = Label(frame, "", 1562, 752, 268, 52, 25, Muted, TextAlignmentOptions.Center);
            _next = Control(frame, "TeamInvitationNext", UiText.Get(UiTextIds.UI_CORELOOP_0297), 1850, 748, 262, 60, () => MovePage(1), size: 26);
            _status = Label(frame, "", 212, 818, 1380, 50, 25, Muted);
            _status.name = "TeamInvitationStatus";
            _create = Control(frame, "CreateTeamForInvitation", UiText.Get(UiTextIds.UI_TEAM_0058), 1614, 816, 258, 58,
                () => { if (CanCreate) CreateRequested?.Invoke(); }, true, size: 27);
            _backBtn = Control(frame, "BackFromTeamInvitations", UiText.Get(UiTextIds.UI_GAMEPLAY_0140), 1894, 816, 218, 58, Hide, size: 27);
        }

        public static string SourceName(TeamInvitationSource source) => source switch
        {
            TeamInvitationSource.Friends => UiText.Get(UiTextIds.UI_TEAM_0059),
            TeamInvitationSource.Nearby => UiText.Get(UiTextIds.GAME_TEAM_0163),
            TeamInvitationSource.Online => UiText.Get(UiTextIds.GAME_TEAM_0165),
            _ => UiText.Get(UiTextIds.UI_TEAM_0060)
        };

        public void Show(TeamInvitationSource source = TeamInvitationSource.Friends, string query = "")
        {
            if (!IsVisible) _returnFocus = EventSystem.current?.currentSelectedGameObject;
            Source = source;
            _loading = false;
            _hasMore = false;
            _candidates.Clear();
            _search.SetTextWithoutNotify(query ?? "");
            _activeQuery = Query;
            PageIndex = 0;
            _localStatus = "";
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            RequestRefresh();
            EventSystem.current?.SetSelectedGameObject(_search.gameObject);
        }

        public void Hide()
        {
            if (_root == null) return;
            bool visible = IsVisible;
            _root.gameObject.SetActive(false);
            if (!visible) return;
            Closed?.Invoke();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_returnFocus != null && _returnFocus.activeInHierarchy ? _returnFocus : null);
            _returnFocus = null;
        }

        public void ResetSession()
        {
            Hide();
            _state = null;
            _candidates.Clear();
            _loading = false;
            _search.SetTextWithoutNotify("");
            _manualId.SetTextWithoutNotify("");
            _directoryStatus = _localStatus = _activeQuery = "";
            PageIndex = 0;
            TeamUiArt.Clear(_list);
        }

        public void SetState(TeamUiState state)
        {
            _state = state;
            if (IsVisible) Render();
        }

        public void SetCandidates(TeamInvitationSource source, IReadOnlyList<TeamRole> candidates, bool loading, string status, bool hasMore = false)
        {
            if (source != Source) return;
            _candidates.Clear();
            if (candidates != null)
                foreach (var role in candidates)
                    if (role != null && role.PlayerId != 0 && !_candidates.Exists(r => r.PlayerId == role.PlayerId))
                        _candidates.Add(role.Clone());
            _loading = loading;
            _hasMore = hasMore;
            _directoryStatus = status ?? "";
            if (IsVisible) Render();
        }

        private bool HasFreshView => FreshViewAvailable?.Invoke() != false;
        private bool CanCreate => HasFreshView && _state != null && _state.ServiceAvailable && _state.HasLoaded &&
            !_state.HasTeam && !_state.IsBusy && !_state.CreationCoolingDown;

        // 列表、编号邀请与最终点击复核共用此入口，不能只把按钮置灰。
        private string InvitationBlockReason(TeamRole role) => HasFreshView ? BlockReason(_state, role) : UiText.Get(UiTextIds.UI_TEAM_0061);

        /// <summary>Never infer success from a click: authoritative pending invitations alone show “已邀请”.</summary>
        public static string BlockReason(TeamUiState state, TeamRole role)
        {
            if (state == null || !state.ServiceAvailable || !state.HasLoaded) return UiText.Get(UiTextIds.UI_TEAM_0061);
            if (role == null || role.PlayerId == 0) return UiText.Get(UiTextIds.UI_TEAM_0062);
            if (role.PlayerId == state.Snapshot.LocalPlayerId) return UiText.Get(UiTextIds.UI_BATTLE_0363);
            if (state.Snapshot.Members.Exists(r => r != null && r.PlayerId == role.PlayerId)) return UiText.Get(UiTextIds.UI_TEAM_0063);
            if (state.Snapshot.PendingInvites.Exists(r => r != null && r.PlayerId == role.PlayerId)) return UiText.Get(UiTextIds.UI_TEAM_0064);
            if (!role.IsOnline && role.OnlineStatusKnown) return UiText.Get(UiTextIds.UI_TEAM_0065);
            if (!state.HasTeam) return UiText.Get(UiTextIds.UI_TEAM_0066);
            if (!state.IsLeader) return UiText.Get(UiTextIds.UI_TEAM_0067);
            if (state.IsFull) return UiText.Get(UiTextIds.UI_TEAM_0068);
            if (state.MatchStarting) return UiText.Get(UiTextIds.UI_TEAM_0069);
            if (state.IsBusy) return state.PendingAction == TeamAction.Invite && state.PendingTarget == role.PlayerId ? UiText.Get(UiTextIds.UI_BATTLE_0418) : UiText.Get(UiTextIds.COMMON_PLEASE_WAIT);
            if (state.InvitationCoolingDown) return UiText.Get(UiTextIds.COMMON_PLEASE_WAIT);
            return null;
        }

        private void SelectSource(TeamInvitationSource source)
        {
            if (Source == source) return;
            Source = source;
            _search.SetTextWithoutNotify("");
            _activeQuery = "";
            _candidates.Clear();
            _directoryStatus = "";
            RequestRefresh();
        }

        private void RequestRefresh()
        {
            if (_loading) return;
            PageIndex = 0;
            _localStatus = "";
            _activeQuery = Query;
            // Data providers publish their actual loading state. Offline previews may synchronously return fixtures.
            RefreshRequested?.Invoke(Source, Query);
            Render();
        }

        private void MovePage(int delta)
        {
            if (delta > 0 && _hasMore && (PageIndex + 1) * PageSize >= _candidates.Count)
            { if (!_loading) LoadMoreRequested?.Invoke(); return; }
            PageIndex += delta;
            Render();
        }

        private void Render()
        {
            string query = _activeQuery;
            var visible = _candidates.Where(role => role.PlayerId != _state?.Snapshot.LocalPlayerId &&
                (query.Length == 0 || role.PlayerId.ToString(CultureInfo.InvariantCulture).Contains(query) ||
                 (role.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            int pages = Math.Max(1, (visible.Count + PageSize - 1) / PageSize);
            PageIndex = Mathf.Clamp(PageIndex, 0, pages - 1);
            var es = EventSystem.current;
            var currentSelected = es != null ? es.currentSelectedGameObject : null;
            string focus = currentSelected != null ? currentSelected.name : null;
            bool rowFocus = currentSelected != null && currentSelected.transform.IsChildOf(_list);
            TeamUiArt.Clear(_list);
            foreach (var tab in _tabs)
            {
                tab.Value.interactable = !_loading;
                tab.Value.GetComponent<Image>().sprite = TeamUiArt.Load(tab.Key == Source ? "button_primary" : "button_secondary");
                tab.Value.GetComponentInChildren<TMP_Text>().color = tab.Key == Source ? TeamUiArt.Cream : Ink;
            }
            _refresh.interactable = _searchButton.interactable = !_loading;
            _previous.interactable = PageIndex > 0;
            _next.interactable = !_loading && (PageIndex + 1 < pages || _hasMore);
            _next.GetComponentInChildren<TMP_Text>().text = PageIndex + 1 == pages && _hasMore ? UiText.Get(UiTextIds.UI_TEAM_0070) : UiText.Get(UiTextIds.UI_CORELOOP_0297);
            _page.text = UiText.Format(UiTextIds.UI_TEAM_0071,PageIndex + 1,pages,visible.Count);
            _notice.text = _loading ? UiText.Get(UiTextIds.UI_TEAM_0072) : !string.IsNullOrWhiteSpace(_directoryStatus) ? _directoryStatus
                : Source == TeamInvitationSource.Chat ? UiText.Get(UiTextIds.UI_TEAM_0073)
                : UiText.Get(UiTextIds.UI_TEAM_0074);
            _create.gameObject.SetActive(_state?.HasLoaded == true && !_state.HasTeam);
            _create.interactable = CanCreate;
            var manual = new TeamRole { PlayerId = ulong.MaxValue, IsOnline = true };
            _manualInvite.interactable = InvitationBlockReason(manual) == null;
            _status.text = !string.IsNullOrEmpty(_localStatus) ? _localStatus
                : !string.IsNullOrEmpty(_state?.Status) ? _state.Status
                : _state?.HasLoaded != true ? UiText.Get(UiTextIds.UI_TEAM_0075)
                : !HasFreshView ? UiText.Get(UiTextIds.UI_TEAM_0076)
                : !_state.HasTeam ? UiText.Get(UiTextIds.UI_TEAM_0077)
                : !_state.IsLeader ? UiText.Get(UiTextIds.UI_TEAM_0078)
                : _state.IsFull ? UiText.Get(UiTextIds.UI_TEAM_0079) : UiText.Get(UiTextIds.UI_TEAM_0080);
            if (visible.Count == 0)
            {
                float emptyW = _isPortraitLayout ? 888f : 2024f;
                float emptyH = _isPortraitLayout ? 788f : 420f;
                TeamUiArt.Art(_list, "application_card", 0, 0, emptyW, emptyH);
                Label(_list, _loading ? UiText.Get(UiTextIds.UI_TEAM_0081) : UiText.Get(UiTextIds.UI_TEAM_0082), 40, emptyH * 0.34f, emptyW - 80, 72, 36, Jade, TextAlignmentOptions.Center);
                Label(_list, query.Length > 0 ? UiText.Get(UiTextIds.UI_TEAM_0083)
                    : Source == TeamInvitationSource.Friends ? UiText.Get(UiTextIds.UI_TEAM_0084)
                    : Source == TeamInvitationSource.Nearby ? UiText.Get(UiTextIds.UI_TEAM_0085)
                    : Source == TeamInvitationSource.Chat ? UiText.Get(UiTextIds.UI_TEAM_0086)
                    : _hasMore ? UiText.Get(UiTextIds.UI_TEAM_0087) : UiText.Get(UiTextIds.UI_TEAM_0088), 40, emptyH * 0.52f, emptyW - 80, 56, 25, Muted, TextAlignmentOptions.Center);
            }
            for (int i = 0; i < PageSize && PageIndex * PageSize + i < visible.Count; i++)
            {
                var role = visible[PageIndex * PageSize + i];
                float rowW = _isPortraitLayout ? 888f : 996f;
                float rowH = _isPortraitLayout ? 124f : 132f;
                float rx = _isPortraitLayout ? 0f : (i % 2 * 1028f);
                float ry = _isPortraitLayout ? (i * 132f) : (i / 2 * 144f);
                var row = QdaoUguiFactory.CreateRect("TeamInvitationCandidate_" + role.PlayerId, _list, rx, ry, rowW, rowH);
                TeamUiArt.Art(row, "application_card", 0, 0, rowW, rowH);
                Portrait(row, role);
                float textW = rowW - 392f;
                Label(row, TeamViewMapper.DisplayName(role), 136, 6, textW, 46, 29, Jade);
                string details = (role.Level > 0 ? UiText.Format(UiTextIds.UI_GUILD_0374, role.Level) : "") +
                    (!string.IsNullOrEmpty(role.SchoolName) ? "  " + role.SchoolName : "") +
                    (!role.OnlineStatusKnown ? UiText.Get(UiTextIds.UI_TEAM_0089) : role.IsOnline ? UiText.Get(UiTextIds.UI_TEAM_0090) : UiText.Get(UiTextIds.UI_TEAM_0091));
                Label(row, details.Trim(), 136, 48, textW, 38, 22, Muted);
                Label(row, UiText.Get(UiTextIds.UI_JUBAOZHAI_0297) + role.PlayerId, 136, 84, textW, 34, 21, Muted);
                string reason = InvitationBlockReason(role);
                ulong id = role.PlayerId;
                Control(row, "InviteCandidate_" + id, reason ?? UiText.Get(UiTextIds.UI_TEAM_0092), rowW - 236f, (rowH - 64f) * 0.5f, 216, 64,
                    () => InviteCandidate(id), reason == null, enabled: reason == null, size: 25);
            }
            if (rowFocus && EventSystem.current != null)
            {
                var candidate = _list.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == focus && b.interactable);
                EventSystem.current.SetSelectedGameObject(candidate != null ? candidate.gameObject : _close.gameObject);
            }
        }

        private void InviteCandidate(ulong id)
        {
            var role = _candidates.Find(candidate => candidate.PlayerId == id);
            string reason = InvitationBlockReason(role);
            if (reason != null) { _localStatus = reason; Render(); return; }
            _localStatus = "";
            InviteRequested?.Invoke(id);
        }

        private void InviteById()
        {
            if (!ulong.TryParse(_manualId.text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) || id == 0)
            { _localStatus = UiText.Get(UiTextIds.UI_TEAM_0093); Render(); return; }
            var role = _candidates.Find(candidate => candidate.PlayerId == id) ?? new TeamRole { PlayerId = id, OnlineStatusKnown = false };
            string reason = InvitationBlockReason(role);
            if (reason != null) { _localStatus = reason; Render(); return; }
            _localStatus = "";
            InviteRequested?.Invoke(id);
        }

        private static void Portrait(UnityEngine.Transform parent, TeamRole role)
        {
            string character = role.CharacterId;
            if (string.IsNullOrEmpty(character) && role.ClassId >= 1 && role.ClassId <= 4 && (role.Gender == 1 || role.Gender == 2))
                character = QdaoCharacterCatalog.ResolveRole(role.ClassId, role.Gender);
            var sprite = QdaoCharacterCatalog.LoadPortrait(character);
            var mask = QdaoUguiFactory.CreateImage("InvitationPortraitMask", parent, 20, 15, 100, 100,
                QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath));
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var portrait = QdaoUguiFactory.CreateImage("InvitationPortrait_" + role.PlayerId, mask.transform,
                -50, -7, 200, 200, sprite);
            portrait.preserveAspect = true;
            portrait.gameObject.SetActive(sprite != null);
            TeamUiArt.Art(parent, "portrait_frame", 20, 15, 100, 100);
            if (sprite == null) Label(parent, UiText.Get(UiTextIds.UI_ATTRIBUTE_0050), 24, 40, 92, 52, 24, Muted, TextAlignmentOptions.Center);
        }

        private static TMP_Text Label(UnityEngine.Transform parent, string text, float x, float y, float w, float h,
            float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = TeamUiArt.Text(parent, text, x, y, w, Mathf.Max(h, size * 1.65f), size, color, alignment);
            QdaoUguiTheme.ApplyTypographyAuto(label);
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private static Button Control(UnityEngine.Transform parent, string name, string text, float x, float y, float w, float h,
            Action click, bool primary = false, bool enabled = true, float size = 30, string key = null)
        {
            var button = TeamUiArt.Button(parent, text, x, y, w, h, click, primary, enabled, key, size);
            button.name = name;
            QdaoUguiTheme.ApplyTypography(button.GetComponentInChildren<TMP_Text>(true),
                primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            return button;
        }

        private static TMP_InputField Input(UnityEngine.Transform parent, string name, float x, float y, float w, float h,
            string hint, int limit)
        {
            var bg = TeamUiArt.Art(parent, "application_card", x, y, w, h);
            bg.name = name + "CardBg";
            var input = QdaoUguiFactory.CreateInputField(name, parent, x + 16, y, w - 32, h, hint, limit);
            input.textComponent.fontSize = 28;
            input.textComponent.richText = false;
            input.textComponent.color = Ink;
            QdaoUguiTheme.ApplyTypographyAuto(input.textComponent);
            if (input.placeholder is TMP_Text placeholder)
            {
                placeholder.fontSize = 27;
                placeholder.richText = false;
                placeholder.color = Muted;
                QdaoUguiTheme.ApplyTypographyAuto(placeholder);
            }
            return input;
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
                if (_subtitleHint != null) _subtitleHint.gameObject.SetActive(true);
                fit?.Configure(2200f, 916f);
                if (wasPortrait && IsVisible) Render();
                return;
            }

            const float fw = 1000f;
            const float fh = 1480f;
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
            if (_close != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_close.transform, fw - 84f, -48f, 104f, 108f);
            if (_subtitleHint != null) _subtitleHint.gameObject.SetActive(false);

            int idx = 0;
            foreach (var kv in _tabs)
            {
                int col = idx % 2;
                int row = idx / 2;
                _portraitSnapshot.PlaceTopLeft((RectTransform)kv.Value.transform, 52f + col * 456f, 64f + row * 70f, 440f, 60f);
                idx++;
            }

            if (_searchLabel != null) _portraitSnapshot.PlaceTopLeft(_searchLabel.rectTransform, 52f, 212f, 124f, 56f);
            PlaceInputWithCard(_search, "TeamInvitationSearchCardBg", 180f, 210f, 440f, 60f);
            if (_searchButton != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_searchButton.transform, 632f, 210f, 150f, 60f);
            if (_refresh != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_refresh.transform, 794f, 210f, 154f, 60f);
            if (_notice != null) _portraitSnapshot.PlaceTopLeft(_notice.rectTransform, 56f, 278f, 888f, 38f);

            if (_listBg != null) _portraitSnapshot.PlaceTopLeft(_listBg.rectTransform, 48f, 322f, 904f, 806f);
            if (_list != null) _portraitSnapshot.PlaceTopLeft(_list, 56f, 330f, 888f, 790f);

            if (_manualLabel != null) _portraitSnapshot.PlaceTopLeft(_manualLabel.rectTransform, 56f, 1146f, 156f, 56f);
            PlaceInputWithCard(_manualId, "TeamInvitationPlayerIdCardBg", 220f, 1144f, 484f, 60f);
            if (_manualInvite != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_manualInvite.transform, 718f, 1144f, 226f, 60f);

            if (_previous != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_previous.transform, 56f, 1218f, 236f, 64f);
            if (_page != null) _portraitSnapshot.PlaceTopLeft(_page.rectTransform, 304f, 1222f, 392f, 56f);
            if (_next != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_next.transform, 708f, 1218f, 236f, 64f);

            if (_status != null) _portraitSnapshot.PlaceTopLeft(_status.rectTransform, 56f, 1300f, 432f, 64f);
            if (_create != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_create.transform, 500f, 1296f, 216f, 72f);
            if (_backBtn != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_backBtn.transform, 728f, 1296f, 216f, 72f);

            if (IsVisible) Render();
        }

        private void PlaceInputWithCard(TMP_InputField input, string cardName, float x, float y, float w, float h)
        {
            var card = _frame.Find(cardName) as RectTransform;
            if (card != null) _portraitSnapshot.PlaceTopLeft(card, x, y, w, h);
            if (input != null) _portraitSnapshot.PlaceTopLeft((RectTransform)input.transform, x + 16f, y, w - 32f, h);
        }
    }
}
