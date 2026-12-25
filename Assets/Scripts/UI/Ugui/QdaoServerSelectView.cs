using TMPro;
using System;
using System.Collections;
using System.Collections.Generic;
using MmorpgClient.Core;
using MmorpgClient.Game;
using MmorpgClient.Net;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// Combined login + server-select screen rebuilt with native uGUI controls.
    /// Immutable decoration is rendered as one optimized screen-art layer;
    /// inputs, buttons, localized text, status lights and credential UI remain
    /// independent semantic objects in the baked production prefab.
    ///
    /// Data flow (all multi-node aware, nothing pins a fixed server):
    ///   /api/server-list  -> zone cards (status light + load level)
    ///   进入              -> GameClient.EnterZone: /api/login (zone-pinned)
    ///                        -> /api/assign-gate (+queue polling)
    ///                        -> gate TCP + token verify + session login
    ///                        -> CreatePlayer? -> EnterGame -> NotifyEnterScene
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class QdaoServerSelectView : MonoBehaviour
    {
        private static readonly UiLocalizationCache<string[]> TopTabLabelsCache = new UiLocalizationCache<string[]>(() => new[]
        {
            UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0001), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0002), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0003)
        });
        private static string[] TopTabLabels => TopTabLabelsCache.Value;

        private static readonly UiLocalizationCache<string[]> CategoryLabelsCache = new UiLocalizationCache<string[]>(() => new[]
        {
            UiText.Get(UiTextIds.GAME_GAMECLIENT_0073), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0004), UiText.Get(UiTextIds.UI_BATTLE_0091), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0005), UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0012), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0006)
        });
        private static string[] CategoryLabels => CategoryLabelsCache.Value;

        /// <summary>Zone cards shown per page (matches the 4x2 grid in the art).</summary>
        private const int PageSize = 8;

        // Category indices (must match CategoryLabels order).
        private const int CatRecent = 0, CatRecommended = 1, CatAll = 2,
                          CatNew = 3, CatSmooth = 4, CatMaintenance = 5;

        [Header("Native art sprites")]
        [SerializeField] private Sprite _screenArtSprite;
        [SerializeField] private Sprite _statusDotSprite;
        [SerializeField] private Sprite _credentialSprite;
        [SerializeField] private Sprite _credentialCancelSprite;
        [SerializeField] private Sprite _credentialSubmitSprite;

        [Header("Native visual hierarchy")]
        [SerializeField] private RectTransform _contentRoot;
        [SerializeField] private Image _backdropImage;
        [SerializeField] private Image _screenArtImage;
        [SerializeField] private RectTransform _credentialPanel;
        [SerializeField] private Image _credentialBlockerImage;
        [SerializeField] private Image _credentialImage;
        [SerializeField] private Button _credentialCancelButton;
        [SerializeField] private Button _credentialSubmitButton;
        [SerializeField] private TMP_Text _credentialCancelText;
        [SerializeField] private TMP_Text _credentialSubmitText;
        [SerializeField] private TMP_Text _credentialTitleText;
        [SerializeField] private TMP_Text _credentialStatusText;
        [SerializeField] private TMP_InputField _accountInput;
        [SerializeField] private TMP_InputField _passwordInput;
        [SerializeField] private TMP_InputField _searchInput;
        [SerializeField] private Button[] _topButtons;
        [SerializeField] private Image[] _topImages;
        [SerializeField] private Image[] _topSelectionMarks;
        [SerializeField] private TMP_Text[] _topLabels;
        [SerializeField] private Image _topDefaultDimmer;
        [SerializeField] private Button[] _categoryButtons;
        [SerializeField] private Image[] _categoryImages;
        [SerializeField] private Image[] _categorySelectionMarks;
        [SerializeField] private TMP_Text[] _categoryTexts;
        [SerializeField] private Image _categoryDefaultDimmer;
        [SerializeField] private Button[] _serverButtons;
        [SerializeField] private Image[] _serverCardImages;
        [SerializeField] private TMP_Text[] _serverNames;
        [SerializeField] private TMP_Text[] _serverSubtitles;
        [SerializeField] private Image[] _serverDots;
        [SerializeField] private Image[] _serverEmptyCovers;
        [SerializeField] private Button _prevPageButton;
        [SerializeField] private Button _nextPageButton;
        [SerializeField] private TMP_Text _prevPageText;
        [SerializeField] private TMP_Text _nextPageText;
        [SerializeField] private TMP_Text _pageText;
        [SerializeField] private TMP_Text _lastLoginText;
        [SerializeField] private TMP_Text _selectedText;
        [SerializeField] private TMP_Text _refreshText;
        [SerializeField] private TMP_Text _enterText;
        [SerializeField] private TMP_Text _statusText;
        [SerializeField] private Button _backButton;
        [SerializeField] private Button _refreshButton;
        [SerializeField] private Button _enterButton;

        private AppBootstrap _app;
        private int _selectedTopTab;
        private int _selectedCategory;
        private uint _selectedZoneId;
        private int _page;
        private string _searchQuery = string.Empty;
        private bool _busy;
        private bool _serverListLoading;
        private bool _serverListFailed;
        private int _serverListRequestGen;
        // 每次点「进入」+1;断线/重进也会 +1 作废旧回调,防止迟到的
        // onSuccess/onError 闭包作用到新一轮状态上。
        private int _enterRunId;
        private bool _eventsBound;
        private bool _clientEventsBound;
        private GameClient _boundGameClient;
        private Action<AssignGateResult> _queueUpdateHandler;
        private Action _disconnectedHandler;

        private readonly List<ServerListZone> _filtered = new();

        // Status-light palette (kept local: these are semantic, not theme colors).
        private static readonly Color DotSmooth      = QdaoUguiTheme.Html("#3F9B4E");
        private static readonly Color DotBusy        = QdaoUguiTheme.Html("#D98E1B");
        private static readonly Color DotFull        = QdaoUguiTheme.Html("#C23B22");
        private static readonly Color DotMaintenance = QdaoUguiTheme.Html("#8A8578");
        private static readonly Color DotPreview     = QdaoUguiTheme.Html("#3B6FA8");
        private static readonly Color DotClosed      = QdaoUguiTheme.Html("#5A2A24");

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only source of truth used by <c>QdaoUguiBuilder</c> to bake
        /// the production prefab. Player builds must instantiate that prefab
        /// and never manufacture a replacement hierarchy at runtime.
        /// </summary>
        public static QdaoServerSelectView CreateTemplate(UnityEngine.Transform parent)
        {
            var go = new GameObject("QdaoServerSelectUgui", typeof(RectTransform));
            go.SetActive(false);
            var rect = (RectTransform)go.transform;
            if (parent != null)
                rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            rect.localScale = UnityEngine.Vector3.one;

            var view = go.AddComponent<QdaoServerSelectView>();
            view.BuildVisualTree();
            go.SetActive(true);
            return view;
        }
#endif

        private void Awake()
        {
            // Runtime instances must come from the baked prefab. Building the
            // hierarchy here would hide broken serialization and ship an
            // editor-only Resources lookup path into production.
        }

        public void Initialize(AppBootstrap app)
        {
            _app = app;
            ValidatePrefabReferences();
            // Normalize baked prefabs created before the credential limits
            // were aligned with the login service contract.
            _accountInput.characterLimit = 191;
            _passwordInput.characterLimit = 1024;
            if (QdaoUguiTheme.ResolveFont() == null)
                throw new MissingReferenceException("The qdao uGUI TMP font asset is missing.");
            EnsurePassportUi();
            EnsureAccountSessionUi();
            EnsureOrientationSettingsUi();
            EnsureLanguageSettingsUi();
            EnsurePrivacyConsentUi();
            ApplyLocalizedPrefabTexts();
            BindEvents();
            BindClientEvents();

            _selectedTopTab = 0;
            _selectedCategory = CatRecent;
            _page = 0;
            _selectedZoneId = 0;

            var session = _app?.Session;
            if (session != null)
            {
                _accountInput.SetTextWithoutNotify(session.Account ?? string.Empty);
                _passwordInput.SetTextWithoutNotify(session.Password ?? string.Empty);
            }
            ShowCredentialPanel(false);

            RefreshFontReferences();
            RebuildFilteredList();
            RefreshVisualState();
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0007));
            _app?.Run(LoadServerList());
            _app?.Run(LoadAnnouncements());
            ShowLanding(true);
            // 没同意当前版本的《用户协议》《隐私政策》就盖在最上层(§3.9):区服列表与公告照常加载,登录、注册都要先同意。
            ShowPrivacyConsentIfNeeded();
        }

        /// <summary>Editor capture helper: opens the login dialog with its idle prompt.</summary>
        public void ShowCredentialForPreview()
        {
            ShowCredentialPanel(true);
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0008));
        }

        public void PrepareForPreview()
        {
            ShowLanding(false);
            ValidatePrefabReferences();
            RefreshFontReferences();
            ShowCredentialPanel(false);
            if (_app?.Session == null)
                BuildPreviewList();
            else
                RebuildFilteredList();
            RefreshVisualState();
            SetStatus(string.Empty);
        }

        private void BuildPreviewList()
        {
            _filtered.Clear();
            var names = new[] { UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0009), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0010), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0011), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0012), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0013), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0014), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0015), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0016) };
            for (var i = 0; i < PageSize; i++)
            {
                _filtered.Add(new ServerListZone
                {
                    zone_id = (uint)(i + 1),
                    name = names[i],
                    status = i == 5 ? "MAINTENANCE" : "OPEN",
                    load_level = i == 2 ? "BUSY" : i == 5 ? "FULL" : "SMOOTH",
                    recommended = i < 2,
                    is_new = i == 3,
                });
            }
            _selectedZoneId = 1;
            _page = 0;
        }

        public void Tick(float deltaTime)
        {
            if (_passportWaitingOpen) { TickPassportWaiting(deltaTime); return; }
            SyncQueueDialog();
            if (LoginUtilityOpen && Input.GetKeyDown(KeyCode.Escape)) CloseLoginUtilities();
        }

        // ── data loading ─────────────────────────────────────────

        private IEnumerator LoadServerList()
        {
            if (_app?.Gateway == null)
            {
                _serverListFailed = true;
                RefreshVisualState();
                yield break;
            }

            var requestGen = ++_serverListRequestGen;
            _serverListLoading = true;
            _serverListFailed = false;
            RefreshVisualState();
            yield return _app.Gateway.GetServerList(
                resp =>
                {
                    if (this == null || requestGen != _serverListRequestGen) return;
                    _serverListLoading = false;
                    _serverListFailed = false;
                    var session = _app.Session;
                    session.Zones.Clear();
                    if (resp?.zones != null)
                        session.Zones.AddRange(resp.zones);
                    EnsureDefaultSelection();
                    RebuildFilteredList();
                    RefreshVisualState();
                    SetStatus(session.Zones.Count == 0 ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0017) : FormatSavedSessionIdleStatus());
                },
                err =>
                {
                    if (this == null || requestGen != _serverListRequestGen) return;
                    _serverListLoading = false;
                    _serverListFailed = true;
                    RefreshVisualState();
                    SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0018));
                    Debug.LogWarning($"[QdaoUgui] server-list: {err}");
                });
        }

        private IEnumerator LoadAnnouncements()
        {
            if (_app?.Gateway == null) yield break;
            yield return _app.Gateway.GetAnnouncements(
                resp =>
                {
                    var session = _app.Session;
                    session.Announcements.Clear();
                    if (resp?.items != null)
                        session.Announcements.AddRange(resp.items);
                },
                err => Debug.LogWarning($"[QdaoUgui] announcement: {err}"));
        }

        private void EnsureDefaultSelection()
        {
            var session = _app?.Session;
            if (session == null || session.Zones.Count == 0) return;
            if (_selectedZoneId != 0 && FindZone(_selectedZoneId) != null) return;

            ServerListZone pick = null;
            foreach (var recent in session.RecentZoneIds)
            {
                pick = FindZone(recent);
                if (pick != null) break;
            }
            if (pick == null)
                foreach (var z in session.Zones)
                    if (z.recommended) { pick = z; break; }
            if (pick == null)
                pick = session.Zones[0];
            SelectZone(pick.zone_id, silent: true);
        }

        private ServerListZone FindZone(uint zoneId)
        {
            var session = _app?.Session;
            if (session == null) return null;
            foreach (var z in session.Zones)
                if (z.zone_id == zoneId) return z;
            return null;
        }

        private ServerListZone FindRenderedZone(uint zoneId)
        {
            foreach (var visible in _filtered)
                if (visible.zone_id == zoneId) return visible;
            return null;
        }

        // ── filtering / paging ───────────────────────────────────

        private void RebuildFilteredList()
        {
            _filtered.Clear();
            var session = _app?.Session;
            if (session == null) return;

            IEnumerable<ServerListZone> source = session.Zones;
            if (_selectedCategory == CatRecent)
            {
                var recent = new List<ServerListZone>();
                foreach (var zid in session.RecentZoneIds)
                {
                    var z = FindZone(zid);
                    if (z != null) recent.Add(z);
                }
                // A fresh install has no recent zones yet. Keep the reference
                // composition populated instead of presenting an empty first tab.
                if (recent.Count > 0)
                    source = recent;
            }

            foreach (var z in source)
            {
                if (!MatchesCategory(z)) continue;
                if (!MatchesSearch(z)) continue;
                _filtered.Add(z);
            }

            int pageCount = PageCount();
            if (_page >= pageCount) _page = Mathf.Max(0, pageCount - 1);
        }

        private bool MatchesCategory(ServerListZone z)
        {
            switch (_selectedCategory)
            {
                case CatRecommended: return z.recommended;
                case CatNew:         return z.is_new;
                case CatSmooth:      return z.status == "OPEN" && (z.load_level == "SMOOTH" || string.IsNullOrEmpty(z.load_level));
                case CatMaintenance: return z.status == "MAINTENANCE";
                default:             return true; // CatAll / CatRecent(已按列表来源过滤)
            }
        }

        private bool MatchesSearch(ServerListZone z)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            if (!string.IsNullOrEmpty(z.name) && z.name.Contains(_searchQuery)) return true;
            return z.zone_id.ToString().Contains(_searchQuery);
        }

        private int PageCount()
            => Mathf.Max(1, (_filtered.Count + PageSize - 1) / PageSize);

        // ── visual tree ──────────────────────────────────────────

        private void BuildVisualTree() => BuildRefreshVisualTree();

        private void ResolveArtSprites()
        {
            // Unity's destroyed-object sentinel is not a CLR null, so `??=`
            // would retain a missing prefab reference. Use Unity's overloaded
            // null check for every serialized Object reference.
            if (_screenArtSprite == null)
                _screenArtSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.ScreenArtSpritePath);
            if (_statusDotSprite == null)
                _statusDotSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.StatusDotSpritePath);
            if (_credentialSprite == null)
                _credentialSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.CredentialSpritePath);
            if (_credentialCancelSprite == null)
                _credentialCancelSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.CredentialCancelSpritePath);
            if (_credentialSubmitSprite == null)
                _credentialSubmitSprite = QdaoUguiTheme.RequireSprite(QdaoUguiTheme.CredentialSubmitSpritePath);
        }

        private void ShowCredentialPanel(bool visible, bool focusAccount = false)
        {
            if (_credentialPanel == null)
                return;

            _credentialPanel.gameObject.SetActive(visible);
            // 收起即回到登录用途:注销的重新认证只在 BeginDeletionReauth 打开时切过去。
            if (!visible) SetCredentialForDeletion(false);
            RefreshVisualState();
            if (visible && focusAccount && _accountInput != null)
            {
                _accountInput.Select();
                _accountInput.ActivateInputField();
            }
        }

        private void BindEvents()
        {
            if (_eventsBound)
                UnbindEvents();

            for (var i = 0; i < _topButtons.Length; i++)
            {
                var captured = i;
                _topButtons[i].onClick.AddListener(() => SelectTopTab(captured));
            }
            for (var i = 0; i < _categoryButtons.Length; i++)
            {
                var captured = i;
                _categoryButtons[i].onClick.AddListener(() => SelectCategory(captured));
            }
            for (var i = 0; i < _serverButtons.Length; i++)
            {
                var captured = i;
                _serverButtons[i].onClick.AddListener(() => SelectServerSlot(captured));
            }

            _accountInput.onSubmit.AddListener(OnAccountSubmitted);
            _passwordInput.onSubmit.AddListener(OnPasswordSubmitted);
            _searchInput.onValueChanged.AddListener(OnSearchChanged);
            _prevPageButton.onClick.AddListener(() => TurnPage(-1));
            _nextPageButton.onClick.AddListener(() => TurnPage(1));
            _backButton.onClick.AddListener(OnBackClicked);
            _refreshButton.onClick.AddListener(OnRefreshClicked);
            _enterButton.onClick.AddListener(OnEnterClicked);
            _credentialCancelButton.onClick.AddListener(OnCredentialCancelClicked);
            _credentialSubmitButton.onClick.AddListener(OnCredentialSubmitClicked);
            BindRefreshEvents();
            BindLocalizationEvents();
            _eventsBound = true;
        }

        private void UnbindEvents()
        {
            foreach (var button in _topButtons)
                button.onClick.RemoveAllListeners();
            foreach (var button in _categoryButtons)
                button.onClick.RemoveAllListeners();
            foreach (var button in _serverButtons)
                button.onClick.RemoveAllListeners();

            _accountInput.onValueChanged.RemoveAllListeners();
            _accountInput.onSubmit.RemoveAllListeners();
            _passwordInput.onValueChanged.RemoveAllListeners();
            _passwordInput.onSubmit.RemoveAllListeners();
            _searchInput.onValueChanged.RemoveAllListeners();
            _prevPageButton.onClick.RemoveAllListeners();
            _nextPageButton.onClick.RemoveAllListeners();
            _backButton.onClick.RemoveAllListeners();
            _refreshButton.onClick.RemoveAllListeners();
            _enterButton.onClick.RemoveAllListeners();
            _credentialCancelButton.onClick.RemoveAllListeners();
            _credentialSubmitButton.onClick.RemoveAllListeners();
            UnbindRefreshEvents();
            UnbindLocalizationEvents();
            _eventsBound = false;
        }

        private void BindClientEvents()
        {
            if (_clientEventsBound || _app?.GameClient == null) return;
            _boundGameClient = _app.GameClient;
            _queueUpdateHandler = r =>
            {
                if (r.queue_source == "login")
                    SetStatus(UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0019,r.queue_rank + 1,Math.Max(r.queue_total, r.queue_rank + 1)));
            };
            _disconnectedHandler = () =>
            {
                _enterRunId++;      // 作废在途的进入流程回调
                _busy = false;
                if (!gameObject.activeSelf)
                    gameObject.SetActive(true);
                RefreshVisualState();
                // 失败流程主动断线时带着明确的原因(例如"切换服务器失败…(进入场景失败…)"),原样显示;
                // 以前这里一律写"连接已断开",会把刚显示出来的失败文案盖掉,玩家看不到为什么被打回选服。
                var reason = _boundGameClient?.DisconnectReason;
                SetStatus(string.IsNullOrEmpty(reason) ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0020) : reason);
            };

            _clientEventsBound = true;
            _boundGameClient.OnFlowStatus += SetStatus;
            _boundGameClient.OnQueueUpdate += _queueUpdateHandler;
            _boundGameClient.OnDisconnected += _disconnectedHandler;
            BindAccountSessionClientEvents(_boundGameClient);
        }

        private void UnbindClientEvents()
        {
            if (!_clientEventsBound) return;

            if (_boundGameClient != null)
            {
                UnbindAccountSessionClientEvents(_boundGameClient);
                _boundGameClient.OnFlowStatus -= SetStatus;
                _boundGameClient.OnQueueUpdate -= _queueUpdateHandler;
                _boundGameClient.OnDisconnected -= _disconnectedHandler;
            }

            _boundGameClient = null;
            _queueUpdateHandler = null;
            _disconnectedHandler = null;
            _clientEventsBound = false;
        }

        private void OnDestroy()
        {
            _serverListRequestGen++;
            CleanupPassportOnDestroy();
            if (_eventsBound)
                UnbindEvents();
            UnbindClientEvents();
        }

        // ── interactions ─────────────────────────────────────────

        private void SelectTopTab(int index)
        {
            if (_busy) return;
            _selectedTopTab = Mathf.Clamp(index, 0, TopTabLabels.Length - 1);
            // Top tabs are shortcuts onto the category dimension.
            _selectedCategory = _selectedTopTab switch
            {
                0 => CatRecent,
                1 => CatRecommended,
                _ => CatAll,
            };
            _page = 0;
            RebuildFilteredList();
            RefreshVisualState();
        }

        private void SelectCategory(int index)
        {
            if (_busy) return;
            _selectedCategory = Mathf.Clamp(index, 0, CategoryLabels.Length - 1);
            _selectedTopTab = _selectedCategory switch
            {
                CatRecent => 0,
                CatRecommended => 1,
                _ => 2,
            };
            _page = 0;
            RebuildFilteredList();
            RefreshVisualState();
        }

        private void SelectServerSlot(int slot)
        {
            if (_busy) return;
            int idx = _page * PageSize + slot;
            if (idx < 0 || idx >= _filtered.Count) return;
            SelectZone(_filtered[idx].zone_id, silent: false);
        }

        private void SelectZone(uint zoneId, bool silent)
        {
            _selectedZoneId = zoneId;
            var session = _app?.Session;
            if (session != null)
            {
                session.SelectedZoneId = zoneId;
                session.SelectedZoneIndex = session.Zones.FindIndex(z => z.zone_id == zoneId);
            }
            RefreshVisualState();
            if (!silent)
            {
                var z = FindZone(zoneId);
                SetStatus(z == null ? string.Empty : UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0021,ZoneDisplayName(z)));
            }
        }

        private void TurnPage(int delta)
        {
            if (_busy) return;
            int pageCount = PageCount();
            int next = Mathf.Clamp(_page + delta, 0, pageCount - 1);
            if (next == _page) return;
            _page = next;
            RefreshVisualState();
        }

        private void OnSearchChanged(string value)
        {
            if (_busy) return;
            _searchQuery = (value ?? string.Empty).Trim();
            _page = 0;
            RebuildFilteredList();
            RefreshVisualState();
        }

        private void OnBackClicked()
        {
            if (_busy) return;
            if (_credentialPanel != null && _credentialPanel.gameObject.activeSelf)
            {
                ShowCredentialPanel(false);
                SetStatus(string.Empty);
                return;
            }
            ShowLanding(true);
            SetStatus(string.Empty);
        }

        private void OnCredentialCancelClicked()
        {
            if (_busy) return;
            if (_credentialForRealName) EndRealName(); // 实名窗(QdaoServerSelectView.RealName.cs)退回账号面板的原样
            ShowCredentialPanel(false);
            SetStatus(string.Empty);
        }

        private void OnCredentialSubmitClicked()
        {
            if (_busy) return;
            if (_credentialForRealName) SubmitRealNameFromPanel();
            else if (_credentialForDeletion) SubmitPasswordDeletion();
            else OnEnterClicked(allowRememberedSession: false);
        }

        private void OnAccountSubmitted(string _)
        {
            if (_busy || _passwordInput == null) return;
            _passwordInput.Select();
            _passwordInput.ActivateInputField();
        }

        private void OnPasswordSubmitted(string _)
        {
            OnCredentialSubmitClicked();
        }

        private void OnRefreshClicked()
        {
            if (_busy || _serverListLoading) return;
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0022));
            _app?.Run(LoadServerList());
        }

        /// <summary>进区前的区服校验(口令登录与渠道登录共用):进不了时在状态栏说明原因并返回 null。</summary>
        private ServerListZone ResolveEnterableZone()
        {
            if (_busy) { SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0023)); return null; }
            if (_serverListLoading) { SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0024)); return null; }
            var zone = FindRenderedZone(_selectedZoneId);
            if (zone == null) { SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0025)); return null; }
            if (zone.status == "MAINTENANCE") { SetStatus(FallbackMsg(zone.maintenance_msg, UiText.Get(UiTextIds.GAME_GAMECLIENT_0062))); return null; }
            if (zone.status == "CLOSED") { SetStatus(FallbackMsg(zone.maintenance_msg, UiText.Get(UiTextIds.GAME_GAMECLIENT_0063))); return null; }
            if (zone.status == "PREVIEW") { SetStatus(UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0026,OpenTimeSuffix(zone))); return null; }
            return zone;
        }

        private void OnEnterClicked() => OnEnterClicked(allowRememberedSession: true);

        private void OnEnterClicked(bool allowRememberedSession)
        {
            var zone = ResolveEnterableZone();
            if (zone == null) return;
            var session = _app?.Session;
            if (session == null) return;

            // 小游戏包(微信 / 抖音宿主里)没有账号口令:点「进入」直接向宿主要一次性的登录 code 去换账号。
            if (MiniGameLogin.AuthType != null) { BeginChannelSignIn(MiniGameLogin.AuthType); return; }

            // 防盗号免重登:首页/选服页点「进入」且本机系统加密存储里有有效 RefreshToken 时直接续期进区。
            if (allowRememberedSession &&
                ClientAuthStorage.RememberedSession.TryGetSavedSession(out var savedSession, out string savedRefreshToken))
            {
                ShowCredentialPanel(false);
                RunEnterZoneWithRememberedSession(zone, savedSession, savedRefreshToken);
                return;
            }

            var account = (_accountInput.text ?? string.Empty).Trim();
            var password = _passwordInput.text ?? string.Empty;
            if (account.Length == 0 || password.Length == 0)
            {
                ShowCredentialPanel(true, account.Length == 0);
                if (account.Length == 0)
                {
                    _accountInput.Select();
                    _accountInput.ActivateInputField();
                    SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0027));
                }
                else
                {
                    _passwordInput.Select();
                    _passwordInput.ActivateInputField();
                    SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0028));
                }
                return;
            }
            ShowCredentialPanel(false);


            session.Account = account;
            session.Password = password;
            _pendingAuthType = LoginAuthTypes.Password;
            _pendingAuthRawLabel = account;
            _pendingRememberedInfo = default;

            // Persist the immutable inputs that actually completed,
            // not any UI/session value changed by a later callback.
            RunEnterZone(zone, LoginCredential.ForPassword(account, password), () =>
            {
                session.Account = account;
                session.Password = password;
            });
        }

        /// <summary>
        /// 拿到凭据之后的进区(口令与渠道登录共用)。渠道登录不传 onEntered:账号由服务端从凭证算出,
        /// 渠道令牌只交给这一次 EnterZone,不进 SessionModel。
        /// </summary>
        private void RunEnterZone(ServerListZone zone, LoginCredential credential, Action onEntered)
        {
            var session = _app.Session;
            // 记下玩家用的登录方式(只是方式名,不含凭据),注销时按它重新认证;实名之后凭 access token 续进区的那次不算。
            if (credential.AuthType != LoginAuthTypes.AccessToken) ClientSettings.LastLoginMethod = credential.AuthType;
            _busy = true;
            int runId = ++_enterRunId;
            RefreshVisualState();
            _app.Run(_app.GameClient.EnterZone(
                zone.zone_id, credential, session.DeviceId,
                onSuccess: () =>
                {
                    if (runId != _enterRunId) return;
                    _busy = false;
                    onEntered?.Invoke();
                    session.SelectedZoneId = zone.zone_id;
                    session.SelectedZoneIndex = session.Zones.FindIndex(
                        candidate => candidate.zone_id == zone.zone_id);
                    session.SetTokensFromClient(_app.GameClient);
                    session.RecordZoneEntered(zone.zone_id);
                    string completedAuthType = !string.IsNullOrEmpty(_pendingAuthType)
                        ? _pendingAuthType
                        : (credential.AuthType == LoginAuthTypes.AccessToken ? ClientSettings.LastLoginMethod : credential.AuthType);
                    string completedRawLabel = !string.IsNullOrEmpty(_pendingAuthRawLabel)
                        ? _pendingAuthRawLabel
                        : (credential.IsPassword ? credential.Account : string.Empty);
                    if (!string.IsNullOrEmpty(completedAuthType))
                        RecordSuccessfulLoginSession(completedAuthType, completedRawLabel, zone.zone_id);
                    _pendingAuthType = null;
                    _pendingAuthRawLabel = null;
                    _pendingRememberedInfo = default;
                    SetStatus(string.Empty);
                    gameObject.SetActive(false);
                },
                onError: err =>
                {
                    if (runId != _enterRunId) return;
                    _busy = false;
                    RefreshVisualState();
                    SetStatus(err);
                    // 本渠道要游戏方实名、账号还没实名:弹实名窗,提交成功后凭这次的 access token 继续进区(RealName.cs)。
                    if (_app.GameClient.AntiAddiction.real_name_required) BeginRealName(zone, credential);
                },
                // 暂停创角的区:账号在这个区没有角色时不去排队,登录后直接给出原因(GameClient.MustCreateRoleInClosedZone)。
                zoneCreateRoleClosed: zone.create_role_closed,
                // 账号在注销冷静期:不进游戏,弹「撤销注销 / 退出」(服务端 docs/design/account-deletion.md §4.3)。
                onAccountDeletionPending: (state, executeAfter) =>
                {
                    if (runId != _enterRunId) return;
                    _busy = false;
                    SetStatus(string.Empty);
                    ShowDeletionPending(zone.zone_id, state, executeAfter);
                },
                previousAccountDeletedNotice: deletedAt => ShowPreviousDeletionNotice(runId, deletedAt)));
        }

        /// <summary>冷静期内登录:只给「撤销注销」「退出」;执行中已不能撤销,只能退出。</summary>
        private void ShowDeletionPending(uint zoneId, uint state, long executeAfter)
        {
            if (state == 1)
                ShowAccountDialog(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0029),
                    UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0030,GameClient.FormatAccountDeletionTime(executeAfter)),
                    UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0031), () => CancelDeletion(zoneId), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0032), ExitDeletionPending);
            else
                ShowAccountDialog(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0029), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0033), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0032), ExitDeletionPending);
        }

        // 不撤销就退回登录页;冷静期内签发的令牌只用于撤销,不留着。
        private void ExitDeletionPending()
        {
            _app?.GameClient?.SetTokens(null, null, 0);
            CloseAccountDialog();
        }

        private void CancelDeletion(uint zoneId)
        {
            if (_busy) return;
            CloseAccountDialog();
            _busy = true;
            int runId = ++_enterRunId;
            RefreshVisualState();
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0034));
            _app.Run(_app.GameClient.CancelAccountDeletion(zoneId,
                r =>
                {
                    if (this == null || runId != _enterRunId) return;
                    _busy = false;
                    SetStatus(string.Empty);
                    switch (GameClient.ClassifyAccountDeletion(r))
                    {
                        case GameClient.AccountDeletionStep.Cancelled:
                            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0035), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0036));
                            break;
                        case GameClient.AccountDeletionStep.AlreadyExecuting:
                            _app.GameClient.SetTokens(null, null, 0);
                            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0037), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0038));
                            break;
                        case GameClient.AccountDeletionStep.CredentialRejected:
                            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0037), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0039));
                            break;
                        case GameClient.AccountDeletionStep.RateLimited:
                            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0037), UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0040));
                            break;
                        default:
                            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0037), UiText.Get(UiTextIds.GAME_JIANGHU_0080));
                            break;
                    }
                },
                err =>
                {
                    if (this == null || runId != _enterRunId) return;
                    _busy = false;
                    SetStatus(string.Empty);
                    Debug.LogWarning($"[QdaoUgui] cancel account deletion: {err}");
                    ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0037), UiText.Get(UiTextIds.GAME_JIANGHU_0080));
                }));
        }

        /// <summary>
        /// 你之前的账号已注销完成、这次登录建的是新账号(§4.5):进区管线停在这里,等玩家点「确定」再往下走。
        /// 管线还算在进行中(_busy),只有这个弹窗的按钮可点(RefreshLoginUtilityState)。
        /// </summary>
        private IEnumerator ShowPreviousDeletionNotice(int runId, long deletedAt)
        {
            if (this == null || runId != _enterRunId) yield break;
            _entryNoticeOpen = true;
            ShowAccountMessage(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0041), UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0042,GameClient.FormatAccountDeletionTime(deletedAt)));
            while (this != null && runId == _enterRunId && AccountDialogOpen) yield return null;
            _entryNoticeOpen = false;
            if (this == null) yield break;
            if (AccountDialogOpen) CloseAccountDialog(); // 进区被作废(断线等)时一并收起
            else RefreshVisualState();
        }

        // ── channel sign-in (Apple / Google) ─────────────────────

        private void OnAppleSignInClicked() => BeginChannelSignIn(LoginAuthTypes.Apple);
        private void OnGoogleSignInClicked() => BeginChannelSignIn(LoginAuthTypes.Google);

        /// <summary>
        /// 渠道登录:每次都向渠道 SDK 取新凭据,令牌只交给这一次 EnterZone(服务端一次性消费,失败后重新拉起,不重发)。
        /// 账号面板处在注销的重新认证用途时,改为拿凭据去申请注销。
        /// </summary>
        private void BeginChannelSignIn(string authType)
        {
            if (_busy) return;
            if (_credentialForDeletion) { RequestChannelDeletion(authType); return; }
            var zone = ResolveEnterableZone();
            if (zone == null || _app?.GameClient == null) return;
            _busy = true;
            int runId = ++_enterRunId;
            if (authType == LoginAuthTypes.Passport)
            {
                ShowCredentialPanel(false);
                ShowPassportWaitingDialog(true);
            }
            else
            {
                RefreshVisualState();
            }
            SetStatus(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0043));
            RequestChannel(authType, result =>
            {
                if (this == null) return;
                // 等待窗先关:断线等路径作废 runId 后,迟到的回调也必须收起它,否则界面卡死在「通行证授权中」。
                if (authType == LoginAuthTypes.Passport && _passportWaitingOpen) ShowPassportWaitingDialog(false);
                if (runId != _enterRunId) return;
                if (!result.Ok)
                {
                    _busy = false;
                    RefreshVisualState();
                    if (authType == LoginAuthTypes.Passport) HandlePassportSignInFailure(result.Error, forDeletion: false);
                    else SetStatus(PlatformSignIn.DescribeFailure(result.Error));
                    return;
                }
                ShowCredentialPanel(false);
                string displayName = string.Empty;
                if (authType == LoginAuthTypes.Passport)
                    PassportOAuthProtocol.TryExtractDisplayName(result.IdentityToken, out displayName);
                _pendingAuthType = authType;
                _pendingAuthRawLabel = displayName;
                _pendingRememberedInfo = default;
                if (_passwordInput != null) _passwordInput.SetTextWithoutNotify(string.Empty);
                if (_app?.Session != null) _app.Session.Password = string.Empty;
                RunEnterZone(zone, LoginCredential.ForThirdParty(authType, result.IdentityToken), null);
            });
        }

        private static void RequestChannel(string authType, Action<PlatformSignInResult> onDone)
        {
            if (authType == LoginAuthTypes.Apple) PlatformSignIn.RequestApple(onDone);
            else if (authType == LoginAuthTypes.Google) PlatformSignIn.RequestGoogle(onDone);
            else if (authType == LoginAuthTypes.Passport) PassportSignIn.Request(onDone);
            else MiniGameLogin.Request(onDone); // 微信 / 抖音小游戏:宿主给的一次性登录 code(wx.login / tt.login)
        }

        // ── rendering ────────────────────────────────────────────

        private void RefreshVisualState()
        {
            var canInteract = !_busy;
            for (var i = 0; i < _topLabels.Length; i++)
            {
                bool active = i == _selectedTopTab;
                _topButtons[i].interactable = canInteract;
                QdaoCoreFidelityArt.Skin(_topImages[i], active ? "tab_selected" : "tab_normal");
                _topLabels[i].color = active ? QdaoRefreshArt.Ivory : QdaoRefreshArt.Ink;
                _topSelectionMarks[i].enabled = false;
            }
            _topDefaultDimmer.enabled = false;
            for (var i = 0; i < _categoryTexts.Length; i++)
            {
                bool active = i == _selectedCategory;
                _categoryButtons[i].interactable = canInteract;
                QdaoCoreFidelityArt.Skin(_categoryImages[i], active ? "list_row_selected" : "list_row_normal");
                _categoryTexts[i].color = active ? QdaoRefreshArt.Ivory : QdaoRefreshArt.Ink;
                _categorySelectionMarks[i].enabled = false;
            }
            _categoryDefaultDimmer.enabled = false;
            int pageCount = PageCount();
            _pageText.text = pageCount > 1 ? $"{_page + 1} / {pageCount}" : string.Empty;
            _prevPageButton.gameObject.SetActive(pageCount > 1);
            _nextPageButton.gameObject.SetActive(pageCount > 1);
            _prevPageButton.interactable = canInteract && _page > 0;
            _nextPageButton.interactable = canInteract && _page < pageCount - 1;
            _emptyListText.gameObject.SetActive(_filtered.Count == 0);
            _emptyListText.text = _serverListLoading ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0007)
                : _serverListFailed ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0044)
                : UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0045);
            for (var slot = 0; slot < PageSize; slot++)
            {
                int index = _page * PageSize + slot;
                bool present = index < _filtered.Count;
                _serverButtons[slot].gameObject.SetActive(present);
                // 空槽也要同步忙碌状态，避免保留预制体或上一页的可交互值。
                _serverButtons[slot].interactable = canInteract && present;
                _serverEmptyCovers[slot].enabled = false;
                if (!present) continue;
                var zone = _filtered[index];
                bool selected = zone.zone_id == _selectedZoneId;
                bool closed = zone.status == "MAINTENANCE" || zone.status == "CLOSED" || zone.status == "PREVIEW";
                QdaoCoreFidelityArt.Skin(_serverCardImages[slot], "server_card_wide_" +
                    (closed ? "disabled" : selected ? "selected" : "normal"));
                _serverNames[slot].text = CardDisplayName(zone);
                _serverSubtitles[slot].text = ZoneSubtitle(zone) + (selected ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0046) : string.Empty);
                var ink = selected && !closed ? QdaoRefreshArt.Ivory : QdaoRefreshArt.Ink;
                _serverNames[slot].color = ink;
                _serverSubtitles[slot].color = ink;
                _serverDots[slot].color = StatusDotColor(zone);
                _serverDots[slot].enabled = true;
                _serverBadges[slot].enabled = !closed;
                RefreshCardMarkers(slot, zone, selected, closed);
            }
            var chosen = FindRenderedZone(_selectedZoneId);
            bool enterable = chosen != null && chosen.status != "MAINTENANCE" &&
                chosen.status != "CLOSED" && chosen.status != "PREVIEW";
            _selectedText.text = chosen == null ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0047) : UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0048,CardDisplayName(chosen));
            var session = _app?.Session;
            var last = session != null && session.RecentZoneIds.Count > 0 ? FindZone(session.RecentZoneIds[0]) : null;
            _lastLoginText.text = last == null ? string.Empty : UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0049,CardDisplayName(last));
            _enterText.text = _busy ? UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0050) : UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0051);
            ApplyExactServerPresentation();
            _searchInput.interactable = canInteract;
            _accountInput.interactable = canInteract;
            _passwordInput.interactable = canInteract;
            _backButton.interactable = canInteract;
            _refreshButton.interactable = canInteract && !_serverListLoading;
            _refreshText.gameObject.SetActive(true);
            _enterButton.interactable = canInteract && enterable && !_serverListLoading;
            _credentialCancelButton.interactable = canInteract;
            _credentialSubmitButton.interactable = canInteract;
            // 渠道登录只在对应平台的安装包里出现(iOS 只有 Apple,安卓只有 Google 且要配了 serverClientId);
            // 账号面板借给实名窗用时不出现(RealName.cs),免得在填身份证号的界面上另起一次登录。
            _appleSignInButton.gameObject.SetActive(PlatformSignIn.AppleAvailable && !_credentialForRealName);
            _googleSignInButton.gameObject.SetActive(PlatformSignIn.GoogleAvailable && !_credentialForRealName);
            _appleSignInButton.interactable = canInteract;
            _googleSignInButton.interactable = canInteract;
            RefreshPassportUiState(canInteract);
            RefreshAccountSessionUiState(canInteract);
            _landingServers.interactable = canInteract;
            _landingAccount.interactable = canInteract;
            _landingEnter.interactable = canInteract && !_serverListLoading && (chosen == null || enterable);
            RefreshLandingServer(chosen);
            RefreshLoginUtilityState();
        }

        private static string ZoneDisplayName(ServerListZone z)
            => string.IsNullOrEmpty(z.name) ? UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0052,z.zone_id) : UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0053,z.zone_id,z.name);

        private static string CardDisplayName(ServerListZone z)
            => string.IsNullOrEmpty(z.name) ? UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0052,z.zone_id) : z.name;

        private static string FallbackMsg(string preferred, string fallback)
            => string.IsNullOrEmpty(preferred) ? fallback : preferred;

        private static string OpenTimeSuffix(ServerListZone z)
        {
            if (z.open_time <= 0) return string.Empty;
            var t = DateTimeOffset.FromUnixTimeSeconds(z.open_time).ToLocalTime();
            return UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0054,t);
        }

        private static Color StatusDotColor(ServerListZone z) => z.status switch
        {
            "MAINTENANCE" => DotMaintenance,
            "CLOSED"      => DotClosed,
            "PREVIEW"     => DotPreview,
            _ => z.load_level switch
            {
                "FULL" => DotFull,
                "BUSY" => DotBusy,
                _      => DotSmooth,
            },
        };

        private static string ZoneSubtitle(ServerListZone z)
        {
            switch (z.status)
            {
                case "MAINTENANCE": return FallbackMsg(z.maintenance_msg, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0055));
                case "CLOSED":      return FallbackMsg(z.maintenance_msg, UiText.Get(UiTextIds.UI_JIANGHU_0005));
                case "PREVIEW":     return UiText.Format(UiTextIds.UI_QDAOSERVERSELECTVIEW_0056,OpenTimeSuffix(z));
            }
            string load = z.load_level switch
            {
                "FULL"  => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0014),
                "BUSY"  => UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0013),
                "SMOOTH"=> UiText.Get(UiTextIds.GAME_WORLDTRAVEL_0012),
                _       => UiText.Get(UiTextIds.UI_GUILD_0229),
            };
            var tags = new List<string> { load };
            if (z.recommended) tags.Add(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0004));
            if (z.is_new) tags.Add(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0005));
            if (z.create_role_closed) tags.Add(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEW_0057));
            return string.Join(" · ", tags);
        }

        private void RefreshFontReferences()
        {
            var font = QdaoUguiTheme.ResolveFont();
            if (font == null)
                return;

            foreach (var text in GetComponentsInChildren<TMP_Text>(true))
                QdaoCoreFidelityArt.ApplyText(text);
        }

        private void SetStatus(string value)
        {
            if (_statusText != null)
                _statusText.text = value ?? string.Empty;
            if (_landingStatusText != null) _landingStatusText.text = value ?? string.Empty;
            // The blocker dims the bottom-bar status line, so credential
            // feedback is mirrored into the dialog itself.
            if (_credentialStatusText != null)
                _credentialStatusText.text = value ?? string.Empty;
            if (_queueDialogOpen)
                _accountDialogBody.text = value ?? string.Empty;
        }

        private void ValidatePrefabReferences()
        {
            if (!ReferencesValid())
                throw new MissingReferenceException(
                    "QdaoServerSelectView prefab is incomplete. Rebuild it with " +
                    "MMORPG/UI/Build qdao uGUI vertical slice before entering Play Mode.");
        }

        private bool ReferencesValid()
        {
            var invalid = _landingAnnouncement == null || _landingSettings == null ||
                          _announcementPanel == null || _settingsPanel == null ||
                          _appleSignInButton == null || _googleSignInButton == null || _settingsDeleteAccount == null ||
                          _accountDialog == null || _accountDialogTitle == null || _accountDialogBody == null ||
                          _accountDialogAcknowledge == null || _accountDialogPrimary == null || _accountDialogPrimaryText == null ||
                          _accountDialogSecondary == null || _accountDialogSecondaryText == null ||
                          _announcementBody == null || _settingsVolumeValue == null || _announcementScroll == null ||
                          _announcementClose == null || _settingsClose == null ||
                          _settingsVolumeSlider == null || _settingsFullscreen == null ||
                          _landingRoot == null || _serverRoot == null ||
                          _landingServers == null || _landingEnter == null || _landingAccount == null ||
                          _landingServerText == null || _landingStatusText == null || _emptyListText == null ||
                          _serverBadges == null || _serverBadges.Length != PageSize ||
                          _screenArtSprite == null ||
                          _statusDotSprite == null || _credentialSprite == null ||
                          _credentialCancelSprite == null || _credentialSubmitSprite == null ||
                          _credentialTitleText == null || _credentialStatusText == null ||
                          _contentRoot == null ||
                          _backdropImage == null || _backdropImage.raycastTarget ||
                          _screenArtImage == null || _screenArtImage.sprite == null ||
                          _credentialPanel == null ||
                          _credentialBlockerImage == null || !_credentialBlockerImage.raycastTarget ||
                          _credentialImage == null || _credentialImage.sprite == null ||
                          _credentialCancelButton == null || _credentialSubmitButton == null ||
                          _credentialCancelText == null || _credentialSubmitText == null ||
                          _accountInput == null || _passwordInput == null ||
                          _searchInput == null ||
                          _topImages == null || _topImages.Length != TopTabLabels.Length ||
                          _topSelectionMarks == null || _topSelectionMarks.Length != TopTabLabels.Length ||
                          _topButtons == null || _topButtons.Length != TopTabLabels.Length ||
                          _topLabels == null || _topLabels.Length != TopTabLabels.Length ||
                          _topDefaultDimmer == null ||
                          _categoryImages == null || _categoryImages.Length != CategoryLabels.Length ||
                          _categorySelectionMarks == null || _categorySelectionMarks.Length != CategoryLabels.Length ||
                          _categoryButtons == null || _categoryButtons.Length != CategoryLabels.Length ||
                          _categoryTexts == null || _categoryTexts.Length != CategoryLabels.Length ||
                          _categoryDefaultDimmer == null ||
                          _serverCardImages == null || _serverCardImages.Length != PageSize ||
                          _serverButtons == null || _serverButtons.Length != PageSize ||
                          _serverNames == null || _serverNames.Length != PageSize ||
                          _serverSubtitles == null || _serverSubtitles.Length != PageSize ||
                          _serverDots == null || _serverDots.Length != PageSize ||
                          _serverEmptyCovers == null || _serverEmptyCovers.Length != PageSize ||
                          _prevPageButton == null || _nextPageButton == null ||
                          _prevPageText == null || _nextPageText == null || _pageText == null ||
                          _lastLoginText == null || _selectedText == null || _refreshText == null ||
                          _enterText == null || _statusText == null || _backButton == null ||
                          _refreshButton == null || _enterButton == null;

            if (!invalid)
            {
                invalid = Array.Exists(_serverBadges, value => value == null || value.sprite == null) ||
                          !HasRaycastTarget(_landingServers) || !HasRaycastTarget(_landingEnter) ||
                          !HasRaycastTarget(_landingAccount) ||
                          Array.Exists(_topImages, value => value == null) ||
                          Array.Exists(_topSelectionMarks, value => value == null) ||
                          Array.Exists(_topButtons, value => value == null) ||
                          Array.Exists(_topLabels, value => value == null) ||
                          Array.Exists(_categoryImages, value => value == null) ||
                          Array.Exists(_categorySelectionMarks, value => value == null) ||
                          Array.Exists(_categoryButtons, value => value == null) ||
                          Array.Exists(_categoryTexts, value => value == null) ||
                          Array.Exists(_serverCardImages, value => value == null) ||
                          Array.Exists(_serverButtons, value => value == null) ||
                          Array.Exists(_serverNames, value => value == null) ||
                          Array.Exists(_serverSubtitles, value => value == null) ||
                          Array.Exists(_serverDots, value => value == null || value.sprite == null) ||
                          Array.Exists(_serverEmptyCovers, value => value == null) ||
                          !ButtonsTargetImages(_topButtons, _topImages) ||
                          !ButtonsTargetImages(_categoryButtons, _categoryImages) ||
                          !ButtonsTargetImages(_serverButtons, _serverCardImages) ||
                          !HasRaycastTarget(_backButton) ||
                          !HasRaycastTarget(_prevPageButton) ||
                          !HasRaycastTarget(_nextPageButton) ||
                          !HasRaycastTarget(_refreshButton) ||
                          !HasRaycastTarget(_enterButton) ||
                          !HasRaycastTarget(_credentialCancelButton) ||
                          !HasRaycastTarget(_credentialSubmitButton);
            }

            return !invalid;
        }

        private static bool ButtonsTargetImages(Button[] buttons, Image[] images)
        {
            if (buttons == null || images == null || buttons.Length != images.Length)
                return false;
            for (var i = 0; i < buttons.Length; i++)
                if (buttons[i] == null || images[i] == null ||
                    buttons[i].targetGraphic != images[i] || !images[i].raycastTarget)
                    return false;
            return true;
        }

        private static bool HasRaycastTarget(Button button)
            => button != null && button.targetGraphic != null && button.targetGraphic.raycastTarget;
    }
}
