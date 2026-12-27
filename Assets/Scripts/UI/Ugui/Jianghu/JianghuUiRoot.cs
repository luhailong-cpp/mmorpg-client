using System.Globalization;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.Jianghu;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.SpiritShop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.Jianghu
{
    /// <summary>
    /// 天墉生死擂城内独立 UI 宿主：
    /// - 自动挂载并向 WorldHudNavigation 注册主城「生死擂」入口（归入「历练」分类）；
    /// - 管理主窗口（下达战书 / 江湖恩怨录 / 帮派恩怨墙）以及非阻塞式收到战书/小队确认浮层弹窗；
    /// - 对接灵石百宝阁商品直达（305 金帖生死状 / 306 清风洗尘符）与 PVP 战报回放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class JianghuUiRoot : MonoBehaviour
    {
        public static JianghuUiRoot Instance { get; private set; }

        public const int CanvasSortingOrder = 189;
        public const string EntryName = "JianghuDuelEntry";
        public static string EntryText => UiText.Get(UiTextIds.UI_JIANGHU_0074);

        private GameClient _game;
        private JianghuClient _client;
        private RectTransform _hud;
        private Button _entryBtn;
        private TMP_Text _entryLabel;
        private JianghuDuelWindow _window;

        // Non-blocking incoming invite popup (visible even when main window is closed)
        private RectTransform _popupRoot;
        private TMP_Text _popupTitle;
        private TMP_Text _popupBody;
        private TMP_Text _popupTimer;
        private Button _popupPrimaryBtn;
        private Button _popupSecondaryBtn;
        private Image _popupSecondaryImage;
        private TMP_Text _popupPrimaryLabel;
        private TMP_Text _popupSecondaryLabel;
        private ulong _popupInviteId;
        private JianghuInviteActionKind _popupActionKind;
        private float _nextPopupTickAt;
        private bool _available;

        public JianghuDuelWindow Window => _window;
        public JianghuClient Client => _client;
        public bool IsPanelVisible => _window != null && _window.IsVisible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();

        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var go = new GameObject("[JianghuUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<JianghuUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);

            var canvasObject = new GameObject("JianghuCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", canvasObject.transform,
                QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            Viewport.UiViewportHost.Attach(canvasObject, design, Viewport.UiViewportLayoutKind.PortraitFitWrapper);
            _hud = QdaoUguiFactory.CreateStretch("HudRoot", design, Vector4.zero);
            QdaoUguiFactory.ConfigureHudCanvas(_hud);

            _entryBtn = GameplayUiArt.Button(_hud, EntryText, BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(11),
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, TogglePanel, true, fontSize: 32);
            _entryBtn.name = EntryName;
            _entryLabel = _entryBtn.GetComponentInChildren<TMP_Text>(true);
            WorldHudNavigation.Register(WorldHudEntry.JianghuDuel, (RectTransform)_entryBtn.transform, _entryBtn, _entryLabel);
            _hud.gameObject.SetActive(false);

            // 独立 1920×1080 高度锁定画布：确保 1672×941 同源母壳在 1920×1080 与 2560×1080 下严格以 1.000 原生像素渲染
            var windowCanvasGo = new GameObject("JianghuWindowCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            windowCanvasGo.transform.SetParent(transform, false);
            var windowCanvas = windowCanvasGo.GetComponent<Canvas>();
            windowCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            windowCanvas.sortingOrder = CanvasSortingOrder + 1;
            var windowScaler = windowCanvasGo.GetComponent<CanvasScaler>();
            windowScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            windowScaler.referenceResolution = new Vector2(1920f, 1080f);
            windowScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            windowScaler.matchWidthOrHeight = 1f;
            Viewport.UiViewportHost.AttachFixedAspectWindowCanvas(windowCanvasGo, 1920f, 1080f, 1f);

            _window = new JianghuDuelWindow(windowCanvasGo.transform, OpenSpiritShopGoods, PlayReplay);
            BuildIncomingPopup(windowCanvasGo.transform);
        }

        private void BuildIncomingPopup(UnityEngine.Transform parent)
        {
            _popupRoot = QdaoUguiFactory.CreateCenteredRect("JianghuIncomingPopup", parent,
                JianghuDuelWindow.InvitePopupWidth, JianghuDuelWindow.InvitePopupHeight);
            QdaoMaster1to1.AttachSafeFit(_popupRoot, JianghuDuelWindow.InvitePopupWidth, JianghuDuelWindow.InvitePopupHeight);
            _popupRoot.anchoredPosition = new Vector2(0f, 64f);
            _popupRoot.gameObject.SetActive(false);

            var popupShell = JianghuDuelWindow.LoadMasterSprite("popup_shell_invite")
                ?? JianghuDuelWindow.LoadOptionalSkin("popup_frame")
                ?? GameplayUiArt.Load("main_frame");
            var popupBg = QdaoUguiFactory.CreateImage("PopupFrameBg", _popupRoot, 0f, 0f,
                JianghuDuelWindow.InvitePopupWidth, JianghuDuelWindow.InvitePopupHeight, popupShell);
            popupBg.type = Image.Type.Simple;
            popupBg.raycastTarget = false;

            _popupTitle = QdaoUguiFactory.CreateText("PopupTitle", _popupRoot, 206f, 20f, 360f, 54f,
                UiText.Get(UiTextIds.UI_JIANGHU_0075), 32f, QdaoUguiTheme.GuildTitleCream, TextAlignmentOptions.Center);
            _popupTitle.richText = false;
            _popupTitle.characterSpacing = 3f;
            QdaoUguiTheme.ApplyTypography(_popupTitle, QdaoUiTypographyRole.Title);

            var closeHit = QdaoUguiFactory.CreateHitButton("PopupCloseHit", _popupRoot, 686f, 24f, 76f, 76f);
            closeHit.onClick.AddListener(HandlePopupLater);

            _popupBody = QdaoUguiFactory.CreateText("PopupBody", _popupRoot, 96f, 106f, 588f, 128f,
                string.Empty, 23f, QdaoUguiTheme.GuildInk, TextAlignmentOptions.TopLeft);
            _popupBody.richText = false;
            _popupBody.textWrappingMode = TextWrappingModes.Normal;
            QdaoUguiTheme.ApplyTypography(_popupBody, QdaoUiTypographyRole.Body);

            _popupTimer = QdaoUguiFactory.CreateText("PopupTimer", _popupRoot, 96f, 244f, 588f, 34f,
                string.Empty, 22f, QdaoUguiTheme.Html("#B23322"), TextAlignmentOptions.Center);
            _popupTimer.richText = false;
            QdaoUguiTheme.ApplyEmphasisTypography(_popupTimer, true);

            _popupPrimaryBtn = JianghuDuelWindow.MasterButton(_popupRoot, "PopupPrimaryBtn", UiText.Get(UiTextIds.UI_JIANGHU_0042),
                74f, 312f, 222f, 58f, HandlePopupPrimary, "btn_primary_compact", primary: true, fontSize: 24f);
            _popupPrimaryLabel = _popupPrimaryBtn.GetComponentInChildren<TMP_Text>(true);

            _popupSecondaryBtn = JianghuDuelWindow.MasterButton(_popupRoot, "PopupSecondaryBtn", UiText.Get(UiTextIds.UI_GUILD_0100),
                306f, 312f, 196f, 58f, HandlePopupSecondary, "btn_secondary_compact", primary: false, fontSize: 24f);
            _popupSecondaryImage = _popupSecondaryBtn.GetComponent<Image>();
            _popupSecondaryLabel = _popupSecondaryBtn.GetComponentInChildren<TMP_Text>(true);

            JianghuDuelWindow.MasterButton(_popupRoot, "PopupLaterBtn", UiText.Get(UiTextIds.UI_JIANGHU_0076),
                512f, 312f, 192f, 58f, HandlePopupLater, "btn_secondary_compact", primary: false, fontSize: 24f);
        }

        private void Update()
        {
            if (_hud == null || _window == null) { Unbind(); return; }
            Bind(AppBootstrap.Instance?.GameClient);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer && (_client?.IsSupported ?? false);
            _hud.gameObject.SetActive(_available);

            if (!_available)
            {
                if (_window.IsVisible) _window.Hide();
                if (_popupRoot != null && _popupRoot.gameObject.activeSelf) _popupRoot.gameObject.SetActive(false);
                return;
            }

            if (_window.IsVisible)
            {
                _window.TickCountdown(Time.unscaledTime);
                if (!CityPanelRegistry.IsTyping())
                {
                    bool esc = false;
#if ENABLE_INPUT_SYSTEM
                    esc = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#elif ENABLE_LEGACY_INPUT_MANAGER
                    esc = Input.GetKeyDown(KeyCode.Escape);
#endif
                    if (esc) HidePanel();
                }
            }

            if (Time.unscaledTime >= _nextPopupTickAt)
            {
                _nextPopupTickAt = Time.unscaledTime + 0.5f;
                RefreshPopupAndBadge();
            }
        }

        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            Unbind();
            _window?.Dispose();
            _window = null;
            if (Instance == this) Instance = null;
        }

        public void TogglePanel()
        {
            if (IsPanelVisible) HidePanel();
            else OpenWindow();
        }

        public void OpenWindow(JianghuWindowTab tab = JianghuWindowTab.Challenge)
        {
            Bind(AppBootstrap.Instance?.GameClient);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer && (_client?.IsSupported ?? false);
            if (!_available || _window == null) return;
            CityPanelRegistry.HideOthers(this);
            if (_popupRoot != null) _popupRoot.gameObject.SetActive(false);
            _window.Show(tab);
        }

        public void OpenChallengeFor(ulong targetPlayerId)
        {
            Bind(AppBootstrap.Instance?.GameClient);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer && (_client?.IsSupported ?? false);
            if (!_available || _window == null) return;
            CityPanelRegistry.HideOthers(this);
            if (_popupRoot != null) _popupRoot.gameObject.SetActive(false);
            _window.Show(JianghuWindowTab.Challenge, targetPlayerId);
        }

        public void HidePanel() => _window?.Hide();

        private void OpenSpiritShopGoods(uint goodsId)
            => SpiritShopUiRoot.Instance?.OpenTab(SpiritShopModels.TabAppearanceAndConvenience, goodsId);

        private void PlayReplay(ulong battleId)
        {
            if (battleId == 0) return;
            BattleReportClient.Instance?.FetchReplay(battleId);
        }

        private void Bind(GameClient game)
        {
            if (_game == game) return;
            if (_client != null)
            {
                _client.Changed -= RefreshPopupAndBadge;
                _client.InvitePopupArrived -= HandleInvitePopupArrived;
            }
            _game = game;
            _client = game?.Jianghu;
            _window?.Bind(_client);
            if (_client != null)
            {
                _client.Changed += RefreshPopupAndBadge;
                _client.InvitePopupArrived += HandleInvitePopupArrived;
            }
            RefreshPopupAndBadge();
        }

        private void Unbind()
        {
            if (_client != null)
            {
                _client.Changed -= RefreshPopupAndBadge;
                _client.InvitePopupArrived -= HandleInvitePopupArrived;
            }
            _game = null;
            _client = null;
            _window?.Bind(null);
        }

        private void HandleInvitePopupArrived(global::Match.JianghuDuelInviteView invite)
        {
            RefreshPopupAndBadge();
        }

        private void RefreshPopupAndBadge()
        {
            var pending = _available ? _client?.PendingActionInvite : null;
            if (_entryLabel != null)
                _entryLabel.text = pending != null ? UiText.Get(UiTextIds.UI_JIANGHU_0077) : EntryText;

            if (_popupRoot == null) return;
            if (pending == null || IsPanelVisible || !_available)
            {
                _popupRoot.gameObject.SetActive(false);
                _popupInviteId = 0;
                _popupActionKind = JianghuInviteActionKind.None;
                return;
            }

            var kind = JianghuModels.InviteNeedsMyAction(pending, _client.PlayerId);
            if (kind == JianghuInviteActionKind.None)
            {
                _popupRoot.gameObject.SetActive(false);
                return;
            }

            _popupInviteId = pending.DuelInviteId;
            _popupActionKind = kind;

            string tierLabel = JianghuModels.FormatWritShort(pending.WritTier);
            string challenger = string.IsNullOrWhiteSpace(pending.ChallengerCaptainName)
                ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163,pending.ChallengerCaptainId.ToString(CultureInfo.InvariantCulture))
                : pending.ChallengerCaptainName.Trim();
            string target = string.IsNullOrWhiteSpace(pending.TargetCaptainName)
                ? UiText.Format(UiTextIds.GAME_APPEARANCE_0163,pending.TargetCaptainId.ToString(CultureInfo.InvariantCulture))
                : pending.TargetCaptainName.Trim();

            if (kind == JianghuInviteActionKind.CaptainRespond)
            {
                _popupTitle.text = pending.WritTier == global::Match.JianghuWritTier.GoldItem
                    ? UiText.Get(UiTextIds.UI_JIANGHU_0078)
                    : UiText.Get(UiTextIds.UI_JIANGHU_0075);
                _popupBody.text =
                    UiText.Format(UiTextIds.UI_JIANGHU_0079,challenger,tierLabel,pending.TeamSize,pending.TeamSize) +
                    UiText.Get(UiTextIds.UI_JIANGHU_0080);
                if (_popupPrimaryLabel != null) _popupPrimaryLabel.text = UiText.Get(UiTextIds.UI_JIANGHU_0042);
                if (_popupSecondaryLabel != null) _popupSecondaryLabel.text = UiText.Get(UiTextIds.UI_GUILD_0100);
                ApplyPopupSecondarySkin(isDanger: false);
            }
            else
            {
                _popupTitle.text = UiText.Get(UiTextIds.UI_JIANGHU_0081);
                _popupBody.text =
                    UiText.Format(UiTextIds.UI_JIANGHU_0082,tierLabel,pending.TeamSize,pending.TeamSize,challenger,target) +
                    UiText.Get(UiTextIds.UI_JIANGHU_0083);
                if (_popupPrimaryLabel != null) _popupPrimaryLabel.text = UiText.Get(UiTextIds.UI_JIANGHU_0043);
                if (_popupSecondaryLabel != null) _popupSecondaryLabel.text = UiText.Get(UiTextIds.UI_JIANGHU_0044);
                ApplyPopupSecondarySkin(isDanger: true);
            }

            uint remSec = JianghuModels.RemainingSeconds(JianghuModels.InviteDeadlineMs(pending), _client.EstimatedServerNowMs);
            _popupTimer.text = remSec > 0 ? UiText.Format(UiTextIds.UI_JIANGHU_0084,remSec.ToString(CultureInfo.InvariantCulture)) : UiText.Get(UiTextIds.UI_JIANGHU_0085);
            bool busy = _client.WritePending || _client.InBattle;
            _popupPrimaryBtn.interactable = !busy;
            _popupSecondaryBtn.interactable = !busy;
            _popupRoot.gameObject.SetActive(true);
        }

        private void HandlePopupPrimary()
        {
            if (_client == null || _popupInviteId == 0) return;
            if (_popupActionKind == JianghuInviteActionKind.CaptainRespond)
                _client.RespondDuelInvite(_popupInviteId, true);
            else if (_popupActionKind == JianghuInviteActionKind.MemberConfirm)
                _client.ConfirmTeamMember(_popupInviteId, true);
            _popupRoot.gameObject.SetActive(false);
        }

        private void HandlePopupSecondary()
        {
            if (_client == null || _popupInviteId == 0) return;
            if (_popupActionKind == JianghuInviteActionKind.CaptainRespond)
                _client.RespondDuelInvite(_popupInviteId, false);
            else if (_popupActionKind == JianghuInviteActionKind.MemberConfirm)
                _client.ConfirmTeamMember(_popupInviteId, false);
            _popupRoot.gameObject.SetActive(false);
        }

        private void HandlePopupLater()
        {
            if (_popupInviteId != 0) _client?.SuppressPopupFor(_popupInviteId);
            _popupRoot.gameObject.SetActive(false);
        }

        private void ApplyPopupSecondarySkin(bool isDanger)
        {
            Sprite dangerSprite = isDanger
                ? (JianghuDuelWindow.LoadMasterSprite("btn_danger_compact") ?? JianghuDuelWindow.LoadOptionalSkin("btn_danger"))
                : null;
            if (_popupSecondaryImage != null)
            {
                Sprite sprite = dangerSprite
                    ?? JianghuDuelWindow.LoadMasterSprite("btn_secondary_compact")
                    ?? JianghuDuelWindow.LoadOptionalSkin("btn_secondary")
                    ?? GameplayUiArt.Load("button_secondary");
                if (sprite != null)
                {
                    _popupSecondaryImage.sprite = sprite;
                    _popupSecondaryImage.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                }
            }
            if (_popupSecondaryLabel != null)
            {
                _popupSecondaryLabel.color = dangerSprite != null ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk;
                QdaoUguiTheme.ApplyTypography(_popupSecondaryLabel,
                    dangerSprite != null ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
        }
    }
}
