using System;
using MmorpgClient.Game;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CoreLoop;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Jubaozhai;
using MmorpgClient.UI.Ugui.Pet;
using MmorpgClient.UI.Ugui.Ranked;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.UI.Ugui.TrialJournal;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.CoreLoop
{
    /// <summary>核心玩法表现层的会话所有者；全部写操作交给纯 C# 门面。</summary>
    [DisallowMultipleComponent]
    public sealed class CoreGameplayUiRoot : MonoBehaviour
    {
        public static CoreGameplayUiRoot Instance { get; private set; }
        public const float TopSafeRightX = 2200f;

        public CoreGameplayLoopClient Core => _core;
        public GameClient Game => _game;
        public bool IsFormalPvpVisible =>
            ((_windowLayer != null && _windowLayer.gameObject.activeSelf) ||
             (_masterWindowLayer != null && _masterWindowLayer.gameObject.activeSelf)) &&
            _formalPvp != null && _formalPvp.IsVisible;

        private GameClient _game;
        private BattleMatchEntryClient _matchEntry;
        private CoreGameplayLoopClient _core;
        private ulong _playerId;
        private object _connectionIdentity;

        public const int HudCanvasSortingOrder = 140;
        public const int WindowCanvasSortingOrder = 188;
        public const int BattleOverlayCanvasSortingOrder = 205;
        private const string V3Art = "UI/Ugui/WorldHudV3/";

        private Canvas _hudCanvas;
        private Canvas _windowCanvas;
        private Canvas _masterWindowCanvas;
        private Canvas _battleCanvas;
        private RectTransform _hudSafeRoot;
        private RectTransform _windowSafeRoot;
        private RectTransform _masterWindowSafeRoot;
        private RectTransform _battleSafeRoot;
        private RectTransform _hudDesign;
        private Button _coreHubEntry;
        private RectTransform _expStripRoot;
        private Image _expAvatarImage;
        private GameObject _expAvatarFallback;
        private string _expLoadedCharacterId;
        private TMP_Text _playerNameLabel;
        private TMP_Text _expLabel;
        private RectTransform _hpTrackRect;
        private RectTransform _hpFillRect;
        private TMP_Text _hpLabel;
        private RectTransform _mpTrackRect;
        private RectTransform _mpFillRect;
        private TMP_Text _mpLabel;
        private RectTransform _expTrackRect;
        private RectTransform _expFillRect;
        private Button _expAllocButton;
        private TMP_Text _expAllocLabel;
        private RectTransform _progressPillRoot;
        private TMP_Text _progressPillLabel;
        private RectTransform _chatBarRoot;
        private TMP_Text _chatPreviewText;
        private Button _chatExpandInlineButton;
        private bool _chatExpanded = true;
        private MmorpgClient.Game.Social.SocialState _boundSocialState;
        private RectTransform _windowLayer;
        private RectTransform _windowDesign;
        private RectTransform _masterWindowLayer;
        private RectTransform _masterWindowDesign;
        private RectTransform _battleDesign;
        private RectTransform _spendPreview;
        private TMP_Text _spendPreviewTitle;
        private TMP_Text _spendPreviewBody;
        private RectTransform _toastDesign;
        private TMP_Text _toastText;
        private float _toastExpiresAt;
        private string _lastToast;
        private float _lastToastAt;
        private RectTransform _marketPreviewBanner;
        private bool _marketPreviewActive;
        private Rect _lastSafePixels;
        private Rect _lastCanvasPixels;

        private CoreMainCityHubPanel _mainCity;
        private BossTrialPrepPanel _bossTrials;
        private FormalPvpLobbyPanel _formalPvp;
        private SeasonRotationPanel _rotations;
        private SeasonSealPanel _seasonSeal;
        private WuxingTowerPanel _wuxingTower;
        private CustomDuelChallengePanel _customDuel;
        private BattleCoreHudOverlay _battleHud;
        private CoreSettlementRewardSection _battleSettlement;
        private CoreSettlementRewardSection _rankedSettlement;
        private int _pendingMaterialClaimFrame = -1;
        private int _pendingAttributeAllocFrame = -1;
        private bool _lastBattleWasWuxingTower;
        private bool _pendingWuxingTowerReopen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();

        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var host = new GameObject("[CoreGameplayUi]");
            DontDestroyOnLoad(host);
            host.AddComponent<CoreGameplayUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            CityPanelRegistry.Register(this, HideWindows);
            BuildCanvas();
        }

        private void OnEnable()
        {
            UiText.LanguageChanged += HandleLanguageChanged;
            ApplySafeArea();
            HandleBattleOverlayViewportApplied(Viewport.ViewportProfileService.Current);
        }

        private void HandleBattleOverlayViewportApplied(Viewport.ViewportSnapshot snapshot)
        {
            if (_battleDesign == null) return;
            var fit = _battleDesign.GetComponent<EquipmentUiFit>();
            if (snapshot.IsPortrait)
            {
                if (fit != null) fit.enabled = false;
                _battleDesign.sizeDelta = new Vector2(Viewport.UiViewportConstants.PortraitDesignWidthPx, Viewport.UiViewportConstants.PortraitDesignHeightPx);
                _battleDesign.localScale = UnityEngine.Vector3.one;
                _battleDesign.anchoredPosition = Vector2.zero;
            }
            else
            {
                _battleDesign.sizeDelta = new Vector2(2560f, 1080f);
                if (fit != null)
                {
                    fit.enabled = true;
                    fit.Fit();
                }
            }
            var overlay = _battleDesign.GetComponent<BattleCoreHudOverlay>();
            if (overlay != null && overlay.IsVisible)
                overlay.Refresh();
        }

        private void HandleLanguageChanged(string _) => RefreshAll();

        private void Update()
        {
            ApplySafeArea();
            if (_toastDesign != null && _toastDesign.gameObject.activeSelf &&
                Time.unscaledTime >= _toastExpiresAt)
                _toastDesign.gameObject.SetActive(false);
            var game = AppBootstrap.Instance?.GameClient;
            var matchEntry = TeamUiRoot.Instance?.MatchEntry;
            bool ready = game != null && game.InGame && game.IsGateReady && game.PlayerId != 0 &&
                matchEntry != null;
            if (!ready)
            {
                if (_core != null) Unbind();
                return;
            }

            if (!ReferenceEquals(game, _game) || !ReferenceEquals(matchEntry, _matchEntry) ||
                game.PlayerId != _playerId || !ReferenceEquals(game.GateConnectionIdentity, _connectionIdentity))
                Bind(game, matchEntry);

            SyncVisibility();
            _mainCity?.Tick();
            _formalPvp?.Tick();
            _rotations?.Tick();
            SyncMarketPreview();
            if (_pendingMaterialClaimFrame >= 0 && Time.frameCount >= _pendingMaterialClaimFrame &&
                !(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false))
            {
                _pendingMaterialClaimFrame = -1;
                GameplayUiRoot.Instance?.OpenEquipmentMaterials();
            }
            if (_pendingAttributeAllocFrame >= 0 && Time.frameCount >= _pendingAttributeAllocFrame &&
                !(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false))
            {
                _pendingAttributeAllocFrame = -1;
                AttributeUiRoot.Instance?.OpenPanel(true);
            }
            if (_pendingWuxingTowerReopen && CanOpenWorldPanel)
            {
                _pendingWuxingTowerReopen = false;
                OpenWuxingTower();
            }
            HandleEscapeKey();
        }

        private Canvas CreateLayerCanvas(string name, int sortingOrder, bool interactive, out RectTransform safeRoot,
            System.Action<Viewport.ViewportSnapshot> onViewportApplied = null)
        {
            var canvasObject = interactive
                ? new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))
                : new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            Viewport.UiViewportHost.Attach(canvasObject, null, Viewport.UiViewportLayoutKind.NativeDual, onViewportApplied);
            safeRoot = QdaoUguiFactory.CreateStretch(name + "SafeArea", canvasObject.transform, Vector4.zero);
            return canvas;
        }

        private void BuildCanvas()
        {
            // 三层独立画布：主城常驻轻控件 HUD (140 接入 WorldHudNavigation 统一四象限排布)，
            // 核心玩法精装弹窗 (188 与排位/万象阁同级 < 战斗屏 200)，战斗叠加与轻提示 (205 压过战斗屏且不拦截点击)。
            _hudCanvas = CreateLayerCanvas("CoreHudCanvas", HudCanvasSortingOrder, interactive: true, out _hudSafeRoot);
            _hudDesign = QdaoUguiFactory.CreateCenteredRect("CoreHudDesign", _hudSafeRoot, 2560f, 1080f);
            BuildPersistentHudWidgets();
            _hudDesign.gameObject.SetActive(false);

            _windowCanvas = CreateLayerCanvas("CoreWindowCanvas", WindowCanvasSortingOrder, interactive: true, out _windowSafeRoot);
            _windowLayer = QdaoUguiFactory.CreateStretch("CoreWindowLayer", _windowSafeRoot, Vector4.zero);
            var shade = _windowLayer.gameObject.AddComponent<Image>();
            shade.color = new Color(0.025f, 0.08f, 0.07f, 0.56f);
            shade.raycastTarget = true;
            _windowLayer.gameObject.AddComponent<GameplayInputBlocker>();
            _windowDesign = QdaoUguiFactory.CreateCenteredRect("CoreWindowDesign", _windowLayer, 2560f, 1080f);
            AddFit(_windowDesign);
            _windowLayer.gameObject.SetActive(false);

            var masterCanvasGo = QdaoMaster1to1.CreateWindowCanvas(transform, "CoreMasterWindowCanvas", WindowCanvasSortingOrder);
            _masterWindowCanvas = masterCanvasGo.GetComponent<Canvas>();
            _masterWindowSafeRoot = QdaoUguiFactory.CreateStretch("CoreMasterWindowSafeArea", masterCanvasGo.transform, Vector4.zero);
            _masterWindowLayer = QdaoMaster1to1.CreateDimBackdrop(_masterWindowSafeRoot, "CoreMasterWindowLayer", new Color(0.025f, 0.08f, 0.07f, 0.56f));
            _masterWindowDesign = QdaoUguiFactory.CreateStretch("CoreMasterWindowDesign", _masterWindowLayer, Vector4.zero);
            _masterWindowLayer.gameObject.SetActive(false);

            _battleCanvas = CreateLayerCanvas("CoreBattleOverlayCanvas", BattleOverlayCanvasSortingOrder, interactive: false, out _battleSafeRoot,
                HandleBattleOverlayViewportApplied);
            _battleDesign = QdaoUguiFactory.CreateCenteredRect("CoreBattleHudDesign", _battleSafeRoot, 2560f, 1080f);
            AddFit(_battleDesign);
            _battleDesign.gameObject.SetActive(false);

            _toastDesign = QdaoUguiFactory.CreateCenteredRect("CoreToastDesign", _battleSafeRoot, 2560f, 1080f);
            AddFit(_toastDesign);
            var toastPlate = CoreLoopUiArt.Image("ToastPlate", _toastDesign, 705f, 265f, 1150f, 68f,
                null, new Color(0.09f, 0.28f, 0.22f, 0.95f));
            var pillSprite = Resources.Load<Sprite>(V3Art + "pill_btn_jade");
            if (pillSprite != null)
            {
                toastPlate.sprite = pillSprite;
                toastPlate.type = pillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                toastPlate.color = Color.white;
            }
            _toastText = CoreLoopUiArt.Text("ToastText", _toastDesign, 728f, 272f, 1104f, 54f,
                string.Empty, 28f, CoreLoopUiArt.Ivory, true, true, TextAlignmentOptions.Center);
            _toastDesign.gameObject.SetActive(false);

            _marketPreviewBanner = QdaoUguiFactory.CreateCenteredRect("CoreMarketPreviewBanner",
                _battleSafeRoot, 2560f, 1080f);
            AddFit(_marketPreviewBanner);
            QdaoWindowShellV3.CreatePaperCard(_marketPreviewBanner, "MarketPreviewPlate", 430f, 24f,
                1700f, 56f, new Color(0.94f, 0.91f, 0.81f, 0.95f));
            CoreLoopUiArt.Text("MarketPreviewText", _marketPreviewBanner, 455f, 28f,
                1650f, 46f, UiText.Get(UiTextIds.UI_CORELOOP_0056),
                25f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.Center);
            _marketPreviewBanner.gameObject.SetActive(false);
            ApplySafeArea();
            HandleBattleOverlayViewportApplied(Viewport.ViewportProfileService.Current);
        }

        private void BuildPersistentHudWidgets()
        {
            // 1. 右侧「五行玩法」常驻入口（由 WorldHudNavigation 统一换装同源 V3 横卡与图标）
            _coreHubEntry = GameplayUiArt.Button(_hudDesign, UiText.Get(UiTextIds.UI_CORELOOP_0057), 0f, 0f, 264f, 74f,
                OpenCoreHubModal, primary: true, enabled: true, fontSize: 28f);
            _coreHubEntry.name = "CoreHubEntry";
            WorldHudNavigation.Register(WorldHudEntry.CoreHub, (RectTransform)_coreHubEntry.transform,
                _coreHubEntry, _coreHubEntry.GetComponentInChildren<TMP_Text>(true));

            // 2. 左上角色信息框（440×104：真实角色头像 + 角色名/等级 + 气血条/灵力条 + 道行经验条 + 加点按钮）
            _expStripRoot = QdaoUguiFactory.CreateRect("CoreHudExpStrip", _hudDesign, 0f, 0f, 440f, 104f);
            var expBg = _expStripRoot.gameObject.AddComponent<Image>();
            var plaqueSprite = Resources.Load<Sprite>(V3Art + "player_plaque")
                ?? QdaoWindowShellV3.LoadPaperCard()
                ?? Resources.Load<Sprite>(V3Art + "exp_strip");
            expBg.sprite = plaqueSprite;
            expBg.type = plaqueSprite != null && plaqueSprite.border.sqrMagnitude > 0f
                ? Image.Type.Sliced : Image.Type.Simple;
            expBg.color = plaqueSprite != null ? Color.white : new Color(0.95f, 0.92f, 0.85f, 0.96f);
            expBg.raycastTarget = true;

            var avatarFrameSprite = Resources.Load<Sprite>("UI/Ugui/TeamV2/portrait_frame");
            var avatarBtn = QdaoUguiFactory.CreateArtButton("PlayerAvatarButton", _expStripRoot,
                18f, 21f, 60f, 60f, avatarFrameSprite, out var avatarFrameImg);
            avatarFrameImg.type = Image.Type.Simple;
            avatarFrameImg.preserveAspect = true;
            if (avatarFrameSprite == null) avatarFrameImg.color = new Color(0.82f, 0.77f, 0.62f, 0.92f);
            avatarBtn.onClick.AddListener(() => AttributeUiRoot.Instance?.OpenPanel(false));

            _expAvatarImage = QdaoUguiFactory.CreateImage("PlayerAvatarPortrait", avatarBtn.transform,
                4f, 4f, 52f, 52f, null, false);
            _expAvatarImage.preserveAspect = true;
            _expAvatarImage.gameObject.SetActive(false);

            var taijiIcon = QdaoUguiFactory.CreateImage("ExpTaijiIcon", avatarBtn.transform, 6f, 6f, 48f, 48f,
                Resources.Load<Sprite>(V3Art + "icon_level_taiji") ?? CoreLoopUiArt.Load("badge"), false);
            taijiIcon.preserveAspect = true;
            _expAvatarFallback = taijiIcon.gameObject;

            _playerNameLabel = CoreLoopUiArt.Text("PlayerNameText", _expStripRoot, 88f, 10f, 94f, 22f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0050), 17f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineLeft);
            _playerNameLabel.enableAutoSizing = true;
            _playerNameLabel.fontSizeMin = 12f;
            _playerNameLabel.fontSizeMax = 17f;

            _expLabel = CoreLoopUiArt.Text("ExpLevelText", _expStripRoot, 166f, 10f, 254f, 22f,
                UiText.Get(UiTextIds.UI_CORELOOP_0058), 13.5f, CoreLoopUiArt.Muted, true, false, TextAlignmentOptions.MidlineRight);
            _expLabel.enableAutoSizing = true;
            _expLabel.fontSizeMin = 10.5f;
            _expLabel.fontSizeMax = 13.5f;

            var barTrackSprite = Resources.Load<Sprite>(V3Art + "bar_track");
            var hpFillSprite = Resources.Load<Sprite>(V3Art + "bar_fill_hp");
            var mpFillSprite = Resources.Load<Sprite>(V3Art + "bar_fill_mp");
            var expFillSprite = Resources.Load<Sprite>(V3Art + "bar_fill_exp");

            var hpTrack = QdaoUguiFactory.CreateImage("HpTrack", _expStripRoot, 88f, 41f, 196f, 12f, barTrackSprite, false);
            hpTrack.type = barTrackSprite != null && barTrackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            hpTrack.color = barTrackSprite != null ? Color.white : new Color(0.82f, 0.78f, 0.68f, 0.94f);
            _hpTrackRect = hpTrack.rectTransform;
            var hpFill = QdaoUguiFactory.CreateImage("HpFill", _hpTrackRect, 0f, 0f, 196f, 12f, hpFillSprite, false);
            hpFill.type = hpFillSprite != null && hpFillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            hpFill.color = hpFillSprite != null ? Color.white : QdaoUguiTheme.Html("#2E8B57");
            _hpFillRect = hpFill.rectTransform;
            _hpLabel = CoreLoopUiArt.Text("HpValueText", _expStripRoot, 290f, 37f, 130f, 20f,
                UiText.Get(UiTextIds.UI_CORELOOP_0384), 12f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineRight);
            _hpLabel.enableAutoSizing = true;
            _hpLabel.fontSizeMin = 10f;
            _hpLabel.fontSizeMax = 13f;
            _hpLabel.raycastTarget = false;

            var mpTrack = QdaoUguiFactory.CreateImage("MpTrack", _expStripRoot, 88f, 61f, 196f, 12f, barTrackSprite, false);
            mpTrack.type = barTrackSprite != null && barTrackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            mpTrack.color = barTrackSprite != null ? Color.white : new Color(0.82f, 0.78f, 0.68f, 0.94f);
            _mpTrackRect = mpTrack.rectTransform;
            var mpFill = QdaoUguiFactory.CreateImage("MpFill", _mpTrackRect, 0f, 0f, 196f, 12f, mpFillSprite, false);
            mpFill.type = mpFillSprite != null && mpFillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            mpFill.color = mpFillSprite != null ? Color.white : QdaoUguiTheme.Html("#2E74A6");
            _mpFillRect = mpFill.rectTransform;
            _mpLabel = CoreLoopUiArt.Text("MpValueText", _expStripRoot, 290f, 57f, 130f, 20f,
                UiText.Get(UiTextIds.UI_CORELOOP_0386), 12f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineRight);
            _mpLabel.enableAutoSizing = true;
            _mpLabel.fontSizeMin = 10f;
            _mpLabel.fontSizeMax = 13f;
            _mpLabel.raycastTarget = false;

            var trackImg = QdaoUguiFactory.CreateImage("ExpTrack", _expStripRoot, 88f, 82f, 332f, 10f, barTrackSprite, false);
            trackImg.type = barTrackSprite != null && barTrackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            trackImg.color = barTrackSprite != null ? Color.white : new Color(0.79f, 0.77f, 0.67f, 0.92f);
            _expTrackRect = trackImg.rectTransform;
            var fillImg = QdaoUguiFactory.CreateImage("ExpFill", _expTrackRect, 0f, 0f, 0f, 10f, expFillSprite, false);
            fillImg.type = expFillSprite != null && expFillSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            fillImg.color = expFillSprite != null ? Color.white : QdaoUguiTheme.Html("#C49238");
            _expFillRect = fillImg.rectTransform;

            var jadePill = Resources.Load<Sprite>(V3Art + "pill_btn_jade");
            _expAllocButton = QdaoUguiFactory.CreateArtButton("ExpAllocBtn", _expStripRoot, 0f, 0f, 92f, 24f,
                jadePill, out var allocArt);
            var allocRect = (RectTransform)_expAllocButton.transform;
            allocRect.anchorMin = allocRect.anchorMax = allocRect.pivot = new Vector2(1f, 1f);
            allocRect.anchoredPosition = new Vector2(-16f, -9f);
            allocRect.sizeDelta = new Vector2(92f, 24f);
            allocArt.type = jadePill != null && jadePill.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            allocArt.color = jadePill != null ? Color.white : CoreLoopUiArt.Jade;
            _expAllocButton.onClick.AddListener(OpenAttributeAllocation);
            _expAllocLabel = CoreLoopUiArt.Text("ExpAllocLabel", _expAllocButton.transform, 4f, 0f, 84f, 24f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0110), 12f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
            _expAllocLabel.enableAutoSizing = true;
            _expAllocLabel.fontSizeMin = 10f;
            _expAllocLabel.fontSizeMax = 13f;
            _expAllocButton.gameObject.SetActive(false);
            WorldHudNavigation.RegisterComposite(WorldHudEntry.PlayerExp, _expStripRoot);

            // 3. 左下「仙友传音预览 + 轻进度胶囊」（540×102 展开 / 540×58 收起聊天预览）
            _progressPillRoot = QdaoUguiFactory.CreateRect("CoreHudProgressPill", _hudDesign, 0f, 0f, 540f, 102f);

            // 3a. 顶部可收起实时聊天预览条
            _chatBarRoot = QdaoUguiFactory.CreateRect("CoreHudChatBar", _progressPillRoot, 0f, 0f, 540f, 40f);
            _chatBarRoot.anchorMin = new Vector2(0f, 1f);
            _chatBarRoot.anchorMax = new Vector2(1f, 1f);
            _chatBarRoot.pivot = new Vector2(0.5f, 1f);
            _chatBarRoot.anchoredPosition = Vector2.zero;
            _chatBarRoot.sizeDelta = new Vector2(0f, 40f);
            var chatBg = _chatBarRoot.gameObject.AddComponent<Image>();
            chatBg.sprite = Resources.Load<Sprite>(V3Art + "side_tab_normal")
                ?? Resources.Load<Sprite>(V3Art + "progress_pill")
                ?? plaqueSprite;
            chatBg.type = chatBg.sprite != null && chatBg.sprite.border.sqrMagnitude > 0f
                ? Image.Type.Sliced : Image.Type.Simple;
            chatBg.color = chatBg.sprite != null ? new Color(1f, 1f, 1f, 0.94f) : new Color(0.95f, 0.92f, 0.85f, 0.94f);
            chatBg.raycastTarget = true;

            var chatOpenBtn = QdaoUguiFactory.CreateHitButton("ChatPreviewBtn", _chatBarRoot, 0f, 0f, 444f, 40f);
            var chatOpenRect = (RectTransform)chatOpenBtn.transform;
            chatOpenRect.anchorMin = Vector2.zero;
            chatOpenRect.anchorMax = Vector2.one;
            chatOpenRect.offsetMin = new Vector2(20f, 2f);
            chatOpenRect.offsetMax = new Vector2(-96f, -2f);
            chatOpenBtn.onClick.AddListener(OpenWorldChatFromHud);
            _chatPreviewText = CoreLoopUiArt.Text("ChatPreviewText", chatOpenBtn.transform, 10f, 0f, 412f, 36f,
                UiText.Get(UiTextIds.UI_CORELOOP_0388), 16f, CoreLoopUiArt.DeepJade, false, false, TextAlignmentOptions.MidlineLeft);
            _chatPreviewText.rectTransform.anchorMin = Vector2.zero;
            _chatPreviewText.rectTransform.anchorMax = Vector2.one;
            _chatPreviewText.rectTransform.offsetMin = new Vector2(10f, 0f);
            _chatPreviewText.rectTransform.offsetMax = new Vector2(-6f, 0f);
            _chatPreviewText.overflowMode = TextOverflowModes.Ellipsis;

            var chatCollapseBtn = QdaoUguiFactory.CreateArtButton("ChatCollapseBtn", _chatBarRoot,
                0f, 0f, 70f, 30f, jadePill, out var collapseArt);
            var collapseRect = (RectTransform)chatCollapseBtn.transform;
            collapseRect.anchorMin = collapseRect.anchorMax = collapseRect.pivot = new Vector2(1f, 0.5f);
            collapseRect.anchoredPosition = new Vector2(-20f, 0f);
            collapseRect.sizeDelta = new Vector2(70f, 30f);
            collapseArt.type = jadePill != null && jadePill.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            collapseArt.color = jadePill != null ? Color.white : CoreLoopUiArt.Jade;
            chatCollapseBtn.onClick.AddListener(() => SetChatPreviewExpanded(false));
            var collapseLbl = CoreLoopUiArt.Text("ChatCollapseLabel", chatCollapseBtn.transform, 4f, 0f, 62f, 30f,
                UiText.Get(UiTextIds.UI_CORELOOP_0389), 14f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
            collapseLbl.raycastTarget = false;

            // 3b. 底部进度胶囊行（540×58，避让两端 62px 淡金云纹卷首）
            var progressRow = QdaoUguiFactory.CreateRect("CoreProgressRow", _progressPillRoot, 0f, 0f, 540f, 58f);
            progressRow.anchorMin = new Vector2(0f, 0f);
            progressRow.anchorMax = new Vector2(1f, 0f);
            progressRow.pivot = new Vector2(0.5f, 0f);
            progressRow.anchoredPosition = Vector2.zero;
            progressRow.sizeDelta = new Vector2(0f, 58f);
            var pillBg = progressRow.gameObject.AddComponent<Image>();
            pillBg.sprite = Resources.Load<Sprite>(V3Art + "progress_pill");
            pillBg.type = pillBg.sprite != null && pillBg.sprite.border.sqrMagnitude > 0f
                ? Image.Type.Sliced : Image.Type.Simple;
            pillBg.color = pillBg.sprite != null ? Color.white : new Color(0.95f, 0.92f, 0.85f, 0.95f);
            pillBg.raycastTarget = true;

            var crystal = QdaoUguiFactory.CreateImage("ProgressCrystalIcon", progressRow, 56f, 11f, 36f, 36f,
                Resources.Load<Sprite>(V3Art + "icon_progress_crystal") ?? CoreLoopUiArt.Load("badge"), false);
            crystal.preserveAspect = true;

            _progressPillLabel = CoreLoopUiArt.Text("ProgressSummaryText", progressRow, 0f, 0f, 298f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0059), 18f, CoreLoopUiArt.DeepJade, true, false, TextAlignmentOptions.MidlineLeft);
            _progressPillLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            _progressPillLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            _progressPillLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _progressPillLabel.rectTransform.offsetMin = new Vector2(98f, 8f);
            _progressPillLabel.rectTransform.offsetMax = new Vector2(-144f, -8f);
            _progressPillLabel.enableAutoSizing = true;
            _progressPillLabel.fontSizeMin = 13f;
            _progressPillLabel.fontSizeMax = 18f;

            _chatExpandInlineButton = QdaoUguiFactory.CreateArtButton("ChatExpandInlineBtn", progressRow, 0f, 0f, 64f, 36f,
                jadePill, out var expandInlineArt);
            var expandInlineRect = (RectTransform)_chatExpandInlineButton.transform;
            expandInlineRect.anchorMin = expandInlineRect.anchorMax = expandInlineRect.pivot = new Vector2(1f, 0.5f);
            expandInlineRect.anchoredPosition = new Vector2(-144f, 0f);
            expandInlineRect.sizeDelta = new Vector2(64f, 36f);
            expandInlineArt.type = jadePill != null && jadePill.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            expandInlineArt.color = jadePill != null ? Color.white : CoreLoopUiArt.Jade;
            _chatExpandInlineButton.onClick.AddListener(() => SetChatPreviewExpanded(true));
            var expandLbl = CoreLoopUiArt.Text("ChatExpandInlineLabel", _chatExpandInlineButton.transform, 4f, 0f, 56f, 36f,
                UiText.Get(UiTextIds.UI_SOCIAL_0037), 15f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
            expandLbl.raycastTarget = false;
            _chatExpandInlineButton.gameObject.SetActive(false);

            var overviewBtn = QdaoUguiFactory.CreateArtButton("ProgressOverviewBtn", progressRow, 0f, 0f, 86f, 38f,
                jadePill, out var overviewArt);
            var ovRect = (RectTransform)overviewBtn.transform;
            ovRect.anchorMin = ovRect.anchorMax = ovRect.pivot = new Vector2(1f, 0.5f);
            ovRect.anchoredPosition = new Vector2(-52f, 0f);
            ovRect.sizeDelta = new Vector2(86f, 38f);
            overviewArt.type = jadePill != null && jadePill.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            overviewArt.color = jadePill != null ? Color.white : CoreLoopUiArt.Jade;
            overviewBtn.onClick.AddListener(OpenCoreHubModal);
            var overviewLbl = CoreLoopUiArt.Text("ProgressOverviewLabel", overviewBtn.transform, 6f, 0f, 80f, 40f,
                UiText.Get(UiTextIds.UI_CORELOOP_0060), 18f, CoreLoopUiArt.Ivory, true, false, TextAlignmentOptions.Center);
            overviewLbl.enableAutoSizing = true;
            overviewLbl.fontSizeMin = 14f;
            overviewLbl.fontSizeMax = 18f;
            WorldHudNavigation.RegisterComposite(WorldHudEntry.CoreProgressPill, _progressPillRoot);
            SyncChatPreviewLayout();
        }

        private static void AddFit(RectTransform rect)
        {
            var fit = rect.gameObject.AddComponent<EquipmentUiFit>();
            fit.referenceSize = new Vector2(2560f, 1080f);
            fit.Fit();
        }

        private void ApplySafeArea()
        {
            if (_hudCanvas == null || _hudSafeRoot == null) return;
            var pixels = _hudCanvas.pixelRect;
            if (pixels.width <= 0 || pixels.height <= 0) return;
            var screenSafe = Screen.safeArea;
            var safe = screenSafe.width > 0 && screenSafe.height > 0
                ? Rect.MinMaxRect(Mathf.Max(pixels.xMin, screenSafe.xMin), Mathf.Max(pixels.yMin, screenSafe.yMin),
                    Mathf.Min(pixels.xMax, screenSafe.xMax), Mathf.Min(pixels.yMax, screenSafe.yMax))
                : pixels;
            if (safe.width <= 0 || safe.height <= 0) safe = pixels;
            if (pixels == _lastCanvasPixels && safe == _lastSafePixels) return;
            _lastCanvasPixels = pixels;
            _lastSafePixels = safe;
            var anchorMin = new Vector2((safe.xMin - pixels.xMin) / pixels.width,
                (safe.yMin - pixels.yMin) / pixels.height);
            var anchorMax = new Vector2((safe.xMax - pixels.xMin) / pixels.width,
                (safe.yMax - pixels.yMin) / pixels.height);
            ApplySafeAnchors(_hudSafeRoot, anchorMin, anchorMax);
            ApplySafeAnchors(_windowSafeRoot, anchorMin, anchorMax);
            ApplySafeAnchors(_masterWindowSafeRoot, anchorMin, anchorMax);
            ApplySafeAnchors(_battleSafeRoot, anchorMin, anchorMax);
            // 微信与抖音宿主胶囊位于右上；所有子屏顶栏与战斗倒计时只使用 x < TopSafeRightX。
            // 这块保守留白与 Screen.safeArea 同时生效，不依赖尚未装入客户端的宿主 JS 尺寸接口。
        }

        private static void ApplySafeAnchors(RectTransform root, Vector2 anchorMin, Vector2 anchorMax)
        {
            if (root == null) return;
            root.anchorMin = anchorMin;
            root.anchorMax = anchorMax;
            root.offsetMin = root.offsetMax = Vector2.zero;
        }

        private static T CreatePanel<T>(string name, UnityEngine.Transform parent) where T : Component
        {
            var rect = QdaoUguiFactory.CreateStretch(name, parent, Vector4.zero);
            rect.gameObject.SetActive(false);
            return rect.gameObject.AddComponent<T>();
        }

        private void Bind(GameClient game, BattleMatchEntryClient matchEntry)
        {
            Unbind();
            _game = game;
            _matchEntry = matchEntry;
            _playerId = game.PlayerId;
            _connectionIdentity = game.GateConnectionIdentity;
            _core = new CoreGameplayLoopClient(game.Battle, matchEntry, game.Ranked,
                game.TrialJournal, game.Season, game.Features);

            _mainCity = CreatePanel<CoreMainCityHubPanel>("CoreMainCityHubPanel", _masterWindowDesign);
            _bossTrials = CreatePanel<BossTrialPrepPanel>("BossTrialPrepPanel", _masterWindowDesign);
            _formalPvp = CreatePanel<FormalPvpLobbyPanel>("FormalPvpLobbyPanel", _masterWindowDesign);
            _rotations = CreatePanel<SeasonRotationPanel>("SeasonRotationPanel", _masterWindowDesign);
            _seasonSeal = CreatePanel<SeasonSealPanel>("SeasonSealPanel", _masterWindowDesign);
            _wuxingTower = CreatePanel<WuxingTowerPanel>("WuxingTowerPanel", _masterWindowDesign);
            _customDuel = CreatePanel<CustomDuelChallengePanel>("CustomDuelChallengePanel", _masterWindowDesign);
            _battleHud = CreatePanel<BattleCoreHudOverlay>("BattleCoreHudOverlay", _battleDesign);
            BuildSpendPreview();
            _mainCity.Initialize(this, _core, game);
            _bossTrials.Initialize(this, _core, game);
            _formalPvp.Initialize(this, _core, game);
            _rotations.Initialize(this, _core, game);
            _seasonSeal.Initialize(this, _core, game);
            _wuxingTower.Initialize(this, _core, game);
            _customDuel.Initialize(this, game);
            _battleHud.Initialize(this, _core, game);

            _core.Changed += RefreshAll;
            _core.Notice += ShowToast;
            if (game.Ranked != null) game.Ranked.Changed += RefreshAll;
            if (game.TrialJournal != null)
            {
                game.TrialJournal.Changed += RefreshAll;
                game.TrialJournal.Notice += ShowToast;
            }
            if (game.Season != null)
            {
                game.Season.Changed += RefreshAll;
                game.Season.Notice += ShowToast;
            }
            if (game.Features != null)
            {
                game.Features.OnChanged += RefreshAll;
                game.Features.OnEquipLoadoutSwitched += HandleEquipLoadoutSwitched;
            }
            if (game.Attributes != null) game.Attributes.OnPanel += HandleAttributePanelChanged;
            game.Battle.OnPhaseChanged += HandleBattlePhaseChanged;
            game.Battle.OnBattleStart += HandleBattleStart;
            game.Battle.OnTurnResult += HandleTurnResult;
            game.Battle.OnStateUpdated += HandleBattleStateUpdated;
            game.Battle.OnBattleEnd += HandleBattleEnd;
            game.Battle.OnQueueStatus += HandleQueueStatus;

            if (game.Ranked?.Profile == null) game.Ranked?.RequestProfile(includeHistory: false);
            if (game.TrialJournal?.Snapshot == null) game.TrialJournal?.RequestSnapshot();
            if (game.Season?.Snapshot == null) game.Season?.RequestState();
            if (game.Features?.EquipmentMaterialReward == null) game.Features?.RequestEquipmentMaterialReward();
            PreBattleLoadoutQuickBar.EnsureRequested(game.Features);
            if (game.Attributes?.Panel == null) game.Attributes?.RequestPanel();
            RefreshAll();
            SyncVisibility();
        }

        private void Unbind()
        {
            HideWindows();
            _mainCity?.Hide();
            if (_hudDesign != null) _hudDesign.gameObject.SetActive(false);
            WorldHudNavigation.SetEntryNotice(WorldHudEntry.CoreHub, false);
            _battleHud?.Hide();
            _battleDesign?.gameObject.SetActive(false);
            if (_core != null)
            {
                _core.Changed -= RefreshAll;
                _core.Notice -= ShowToast;
            }
            UnbindSocialState();
            if (_game != null)
            {
                if (_game.Ranked != null) _game.Ranked.Changed -= RefreshAll;
                if (_game.TrialJournal != null)
                {
                    _game.TrialJournal.Changed -= RefreshAll;
                    _game.TrialJournal.Notice -= ShowToast;
                }
                if (_game.Season != null)
                {
                    _game.Season.Changed -= RefreshAll;
                    _game.Season.Notice -= ShowToast;
                }
                if (_game.Features != null)
                {
                    _game.Features.OnChanged -= RefreshAll;
                    _game.Features.OnEquipLoadoutSwitched -= HandleEquipLoadoutSwitched;
                }
                if (_game.Attributes != null) _game.Attributes.OnPanel -= HandleAttributePanelChanged;
                if (_game.Battle != null)
                {
                    _game.Battle.OnPhaseChanged -= HandleBattlePhaseChanged;
                    _game.Battle.OnBattleStart -= HandleBattleStart;
                    _game.Battle.OnTurnResult -= HandleTurnResult;
                    _game.Battle.OnStateUpdated -= HandleBattleStateUpdated;
                    _game.Battle.OnBattleEnd -= HandleBattleEnd;
                    _game.Battle.OnQueueStatus -= HandleQueueStatus;
                }
            }
            _core?.Dispose();
            _core = null;
            _game = null;
            _matchEntry = null;
            _playerId = 0;
            _connectionIdentity = null;
            _pendingMaterialClaimFrame = -1;
            _pendingAttributeAllocFrame = -1;
            _lastBattleWasWuxingTower = false;
            _pendingWuxingTowerReopen = false;
            _marketPreviewActive = false;
            if (_marketPreviewBanner != null) _marketPreviewBanner.gameObject.SetActive(false);
            DestroyPanel(ref _mainCity);
            DestroyPanel(ref _bossTrials);
            DestroyPanel(ref _formalPvp);
            DestroyPanel(ref _rotations);
            DestroyPanel(ref _seasonSeal);
            DestroyPanel(ref _wuxingTower);
            DestroyPanel(ref _customDuel);
            DestroyPanel(ref _battleHud);
            DestroyPanel(ref _battleSettlement);
            DestroyPanel(ref _rankedSettlement);
            if (_spendPreview != null) Destroy(_spendPreview.gameObject);
            _spendPreview = null;
            _spendPreviewTitle = null;
            _spendPreviewBody = null;
            if (_toastDesign != null) _toastDesign.gameObject.SetActive(false);
        }

        private static void DestroyPanel<T>(ref T panel) where T : Component
        {
            if (panel != null)
            {
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
            }
            panel = null;
        }

        private bool HasLiveSession => this != null && isActiveAndEnabled && _core != null &&
            _game != null && _game.PlayerId == _playerId &&
            ReferenceEquals(_game.GateConnectionIdentity, _connectionIdentity);

        private void RefreshAll()
        {
            if (!HasLiveSession) return;
            RefreshHudSummary();
            if (_mainCity != null && _mainCity.IsVisible) _mainCity.Refresh();
            if (_bossTrials != null && _bossTrials.IsVisible) _bossTrials.Refresh();
            if (_formalPvp != null && _formalPvp.IsVisible) _formalPvp.Refresh();
            if (_rotations != null && _rotations.IsVisible) _rotations.Refresh();
            if (_seasonSeal != null && _seasonSeal.IsVisible) _seasonSeal.Refresh();
            if (_wuxingTower != null && _wuxingTower.IsVisible) _wuxingTower.Refresh();
            if (_customDuel != null && _customDuel.IsVisible) _customDuel.Refresh();
            if (_battleHud != null && _battleHud.IsVisible) _battleHud.Refresh();
            if (_battleSettlement != null && _battleSettlement.IsVisible) _battleSettlement.Refresh();
            if (_rankedSettlement != null && _rankedSettlement.IsVisible) _rankedSettlement.Refresh();
        }

        private void HandleAttributePanelChanged(AttributePanelInfo _) => RefreshAll();

        private void HandleEquipLoadoutSwitched(SwitchEquipLoadoutResponse response)
        {
            bool anyWindowOpen = (_windowLayer != null && _windowLayer.gameObject.activeSelf) ||
                (_masterWindowLayer != null && _masterWindowLayer.gameObject.activeSelf);
            if (!HasLiveSession || !anyWindowOpen) return;
            ShowToast(EquipLoadoutModel.BuildSwitchToast(response));
        }

        private void HandleBattlePhaseChanged(BattlePhase _) { if (HasLiveSession) { SyncVisibility(); RefreshAll(); } }
        private void HandleBattleStart(global::BattleStartS2C _)
        {
            if (!HasLiveSession) return;
            var tc = _game?.Battle?.State?.TowerContext;
            if (tc != null && tc.Floor > 0u) _lastBattleWasWuxingTower = true;
            SyncVisibility();
            if (_battleHud != null && _battleHud.IsVisible) _battleHud.Refresh();
        }
        private void HandleTurnResult(global::TurnResultS2C result)
        {
            if (!HasLiveSession || _battleHud == null) return;
            if (result?.Events != null)
            {
                BossMechanicBannerView latest = null;
                for (int i = 0; i < result.Events.Count; ++i)
                {
                    var view = CoreGameplayLoopModels.DescribeBossMechanicEvent(result.Events[i]);
                    if (view != null) latest = view;
                }
                if (latest != null) _battleHud.ShowMechanicBanner(latest);
            }
            if (_battleHud.IsVisible) _battleHud.Refresh();
        }
        private void HandleBattleStateUpdated(global::BattleStateS2C state)
        {
            if (!HasLiveSession) return;
            if (state?.TowerContext != null && state.TowerContext.Floor > 0u) _lastBattleWasWuxingTower = true;
            SyncVisibility();
            if (_battleHud != null && _battleHud.IsVisible) _battleHud.Refresh();
        }
        private void HandleBattleEnd(global::BattleEndS2C _)
        {
            if (!HasLiveSession) return;
            _game?.Features?.RequestEquipmentMaterialReward();
            if (_lastBattleWasWuxingTower)
            {
                _lastBattleWasWuxingTower = false;
                _pendingWuxingTowerReopen = true;
                _game?.Season?.RequestWuxingTowerState(force: true);
            }
            SyncVisibility();
            RefreshAll();
        }
        private void HandleQueueStatus(Match.GetQueueStatusResponse _)
        {
            if (!HasLiveSession) return;
            if (_formalPvp != null && _formalPvp.IsVisible) _formalPvp.Refresh();
            if (_rotations != null && _rotations.IsVisible) _rotations.Refresh();
        }

        private void SyncVisibility()
        {
            if (_game == null) return;
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            bool world = _game.InGame && _game.IsGateReady && !battleLayer;
            if (_hudDesign != null && _hudDesign.gameObject.activeSelf != world)
                _hudDesign.gameObject.SetActive(world);
            if (!world)
            {
                if ((_windowLayer != null && _windowLayer.gameObject.activeSelf) ||
                    (_masterWindowLayer != null && _masterWindowLayer.gameObject.activeSelf))
                    HideWindows();
            }

            var phase = _game.Battle?.Phase ?? BattlePhase.None;
            bool inBattle = battleLayer && (phase == BattlePhase.Preparing ||
                phase == BattlePhase.WaitingAction || phase == BattlePhase.Resolving);
            if (_battleDesign.gameObject.activeSelf != inBattle) _battleDesign.gameObject.SetActive(inBattle);
            if (inBattle)
            {
                if (_battleHud != null && !_battleHud.IsVisible) _battleHud.Show();
            }
            else if (_battleHud != null && _battleHud.IsVisible) _battleHud.Hide();
        }

        private void RefreshHudSummary()
        {
            if (_core == null || _game == null) return;

            // 1. 刷新左上角色信息框（头像 + 名称/等级 + 气血/灵力 + 经验条）
            var panelInfo = _game.Attributes?.Panel;
            var expSnap = PlayerProgressionModels.BuildExpSnapshot(panelInfo);
            bool hasPoints = false;
            if (_expStripRoot != null)
            {
                bool showExp = expSnap != null;
                if (_expStripRoot.gameObject.activeSelf != showExp) _expStripRoot.gameObject.SetActive(showExp);
                if (showExp)
                {
                    if (_playerNameLabel != null)
                    {
                        string roleName = _game.ResolveRoleName(_game.PlayerId);
                        _playerNameLabel.text = string.IsNullOrWhiteSpace(roleName)
                            ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0050)
                            : roleName.Trim();
                    }

                    string charId = _game.ResolveCharacterId(_game.PlayerId) ?? string.Empty;
                    if (!string.Equals(_expLoadedCharacterId, charId, StringComparison.Ordinal))
                    {
                        _expLoadedCharacterId = charId;
                        var portrait = !string.IsNullOrEmpty(charId)
                            ? (MmorpgClient.World.QdaoCharacterCatalog.LoadIcon(charId) ?? MmorpgClient.World.QdaoCharacterCatalog.LoadPortrait(charId))
                            : null;
                        if (_expAvatarImage != null)
                        {
                            _expAvatarImage.sprite = portrait;
                            _expAvatarImage.gameObject.SetActive(portrait != null);
                        }
                        if (_expAvatarFallback != null)
                            _expAvatarFallback.SetActive(portrait == null);
                    }

                    hasPoints = expSnap.UnallocatedPoints > 0u;
                    if (_expLabel != null)
                    {
                        _expLabel.text = $"Lv.{expSnap.Level} · {expSnap.CompactExpText}";
                        float lblW = hasPoints ? 158f : 254f;
                        _expLabel.rectTransform.sizeDelta = new Vector2(lblW, 22f);
                    }
                    const float vitalsBarW = 196f;
                    const float expBarW = 332f;
                    if (_hpFillRect != null && _hpLabel != null)
                    {
                        var derived = panelInfo?.Derived;
                        ulong curHp = derived != null ? derived.Health : 0ul;
                        ulong maxHp = derived != null ? derived.MaxHealth : 0ul;
                        float hpRatio = maxHp > 0ul ? Mathf.Clamp01((float)curHp / (float)maxHp) : 1f;
                        _hpFillRect.sizeDelta = new Vector2(vitalsBarW * hpRatio, 12f);
                        _hpLabel.text = maxHp > 0ul ? UiText.Format(UiTextIds.UI_CORELOOP_0385, curHp, maxHp) : UiText.Get(UiTextIds.UI_CORELOOP_0384);
                    }
                    if (_mpFillRect != null && _mpLabel != null)
                    {
                        var derived = panelInfo?.Derived;
                        ulong curMp = derived != null ? derived.Mana : 0ul;
                        ulong maxMp = derived != null ? derived.MaxMana : 0ul;
                        float mpRatio = maxMp > 0ul ? Mathf.Clamp01((float)curMp / (float)maxMp) : 1f;
                        _mpFillRect.sizeDelta = new Vector2(vitalsBarW * mpRatio, 12f);
                        _mpLabel.text = maxMp > 0ul ? UiText.Format(UiTextIds.UI_CORELOOP_0387, curMp, maxMp) : UiText.Get(UiTextIds.UI_CORELOOP_0386);
                    }
                    if (_expTrackRect != null) _expTrackRect.sizeDelta = new Vector2(expBarW, 10f);
                    if (_expFillRect != null)
                        _expFillRect.sizeDelta = new Vector2(expBarW * Mathf.Clamp01((float)expSnap.ProgressRatio), 10f);
                    if (_expAllocButton != null)
                    {
                        _expAllocButton.gameObject.SetActive(hasPoints);
                        if (hasPoints && _expAllocLabel != null)
                            _expAllocLabel.text = UiText.Format(UiTextIds.UI_CORELOOP_0061, expSnap.UnallocatedPoints);
                    }
                }
            }

            SyncSocialBinding();
            RefreshChatPreview();

            // 2. 刷新左下轻进度胶囊与右侧「五行玩法」亮金角标
            var afkClient = AfkPassUiRoot.Instance?.Client;
            bool afkActive = afkClient != null && afkClient.Ready && afkClient.Info != null && afkClient.Active;
            uint unlockedLoadouts = System.Math.Max(
                afkClient?.Info?.UnlockedLoadoutSlots ?? (afkActive ? 4u : 2u),
                _game.Features?.EquipLoadouts?.UnlockedSchemeCount ?? 0u);
            var view = _core.BuildMainCityHub(hasAfkPass: afkActive, unlockedLoadoutSlots: unlockedLoadouts);
            bool materialReady = _game.Features?.EquipmentMaterialReward != null;
            var seasonState = _game.Season?.Snapshot;
            var journalState = _game.TrialJournal?.Snapshot;
            bool seasonReady = seasonState?.Available == true && journalState?.Available == true;

            if (_progressPillLabel != null)
            {
                string matPart = materialReady ? UiText.Format(UiTextIds.UI_CORELOOP_0062,view.MaterialProgressValue) : UiText.Get(UiTextIds.UI_CORELOOP_0063);
                string sealPart = seasonReady ? view.SeasonAndJournalValue : UiText.Get(UiTextIds.UI_CORELOOP_0064);
                _progressPillLabel.text = $"{matPart} · {sealPart}";
            }
            WorldHudNavigation.SetEntryNotice(WorldHudEntry.CoreHub, view.ClaimableMaterialUnits > 0 || hasPoints);
        }

        private bool CanOpenWorldPanel => HasLiveSession && _game.InGame && _game.IsGateReady &&
            !(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false);

        public void OpenHub() => HideWindows();

        public void OpenCoreHubModal()
        {
            if (!CanOpenWorldPanel || _mainCity == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _mainCity.Show();
            _mainCity.Refresh();
        }

        public void OpenBossTrials()
        {
            if (!CanOpenWorldPanel || _bossTrials == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _bossTrials.Show();
            _game.TrialJournal?.RequestSnapshot();
            _bossTrials.Refresh();
        }

        public void OpenBossTrials(uint preferredNormalBossKind)
        {
            if (!CanOpenWorldPanel || _bossTrials == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _bossTrials.FocusNormalBossKind(preferredNormalBossKind);
            _bossTrials.Show();
            _game.TrialJournal?.RequestSnapshot();
            _bossTrials.Refresh();
        }

        public void OpenFormalPvp()
        {
            if (!CanOpenWorldPanel || _formalPvp == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _formalPvp.Show();
            _game.Ranked?.RequestProfile(includeHistory: true);
            _formalPvp.Refresh();
        }

        public bool EnterFormalPvp(uint size) => HasLiveSession && _core.EnterFormalPvp(size);

        public void OpenRotations()
        {
            if (!CanOpenWorldPanel || _rotations == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _rotations.Show();
            _rotations.Refresh();
        }

        public void OpenSeasonSeal()
        {
            if (!CanOpenWorldPanel || _seasonSeal == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _seasonSeal.Show();
        }

        public void OpenWuxingFormations()
        {
            if (!CanOpenWorldPanel || _seasonSeal == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _seasonSeal.ShowFormations();
        }

        public void OpenWuxingTower()
        {
            if (!CanOpenWorldPanel || _wuxingTower == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _wuxingTower.Show();
        }

        public void OpenCustomDuel(ulong presetTargetPlayerId = 0ul)
        {
            if (!CanOpenWorldPanel || _customDuel == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _customDuel.Show(presetTargetPlayerId);
        }

        public void OpenTrialJournal()
        {
            if (!CanOpenWorldPanel) return;
            TrialJournalUiRoot.EnsureSpawned();
            if (TrialJournalUiRoot.Instance != null)
            {
                HideWindows();
                TrialJournalUiRoot.Instance.Open();
                return;
            }
            if (_seasonSeal == null) return;
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _masterWindowLayer.gameObject.SetActive(true);
            _seasonSeal.ShowTrialJournal();
        }

        private void BuildSpendPreview()
        {
            _spendPreview = QdaoUguiFactory.CreateRect("CoreSpendPreview", _windowDesign,
                0f, 0f, 2560f, 1080f);
            CoreLoopUiArt.Frame(_spendPreview, UiText.Get(UiTextIds.GAME_APPEARANCE_0194), CloseCurrent);
            CoreLoopUiArt.Card(_spendPreview, "PreviewCard", 430f, 330f, 1700f, 420f);
            _spendPreviewTitle = CoreLoopUiArt.Text("PreviewTitle", _spendPreview,
                510f, 385f, 1540f, 80f, string.Empty, 42f, CoreLoopUiArt.DeepJade, true,
                false, TextAlignmentOptions.Center);
            _spendPreviewBody = CoreLoopUiArt.Text("PreviewBody", _spendPreview,
                550f, 495f, 1460f, 150f, string.Empty, 31f, CoreLoopUiArt.Ink,
                false, true, TextAlignmentOptions.Center);
            CoreLoopUiArt.Badge(_spendPreview, "PreviewBadge", 1040f, 670f, 480f,
                UiText.Get(UiTextIds.GAME_CORELOOP_0255), CoreLoopUiArt.Warning);
            _spendPreview.gameObject.SetActive(false);
        }

        public void OpenSpendPreview(string slotKey)
        {
            if (!CanOpenWorldPanel || _spendPreview == null) return;
            if (slotKey == "wardrobe" && AppearanceUiRoot.Instance?.ShowPanelPreview() == true)
                return;
            if (slotKey == "material_market" && OpenMarketPreview()) return;
            switch (slotKey)
            {
                case "wardrobe":
                    _spendPreviewTitle.text = UiText.Get(UiTextIds.UI_CORELOOP_0065);
                    _spendPreviewBody.text = UiText.Get(UiTextIds.UI_CORELOOP_0066);
                    break;
                case "convenience_loadouts":
                    _spendPreviewTitle.text = UiText.Get(UiTextIds.UI_CORELOOP_0067);
                    _spendPreviewBody.text = UiText.Get(UiTextIds.UI_CORELOOP_0068);
                    break;
                case "material_market":
                    _spendPreviewTitle.text = UiText.Get(UiTextIds.UI_CORELOOP_0069);
                    _spendPreviewBody.text = UiText.Get(UiTextIds.UI_CORELOOP_0070);
                    break;
                default: return;
            }
            CityPanelRegistry.HideOthers(this);
            HideWindows();
            _windowLayer.gameObject.SetActive(true);
            _spendPreview.gameObject.SetActive(true);
        }

        private bool OpenMarketPreview()
        {
            var market = JubaozhaiUiRoot.Instance;
            if (market?.Window == null) return false;
            if (!market.Window.IsVisible) market.Toggle();
            if (!market.Window.IsVisible) return false;
            _marketPreviewActive = true;
            SyncMarketPreview();
            return true;
        }

        private void SyncMarketPreview()
        {
            if (!_marketPreviewActive) return;
            var marketWindow = JubaozhaiUiRoot.Instance?.Window;
            if (marketWindow?.IsVisible != true)
            {
                _marketPreviewActive = false;
                if (_marketPreviewBanner != null) _marketPreviewBanner.gameObject.SetActive(false);
                return;
            }
            // 不侵入修改聚宝斋内部按钮状态，只展示非阻断提示条说明材料流通与永久 660 额度边界。
            if (_marketPreviewBanner != null)
            {
                _marketPreviewBanner.gameObject.SetActive(true);
                _marketPreviewBanner.SetAsLastSibling();
            }
        }

        public void OpenEquipment()
        {
            HideWindows();
            GameplayUiRoot.Instance?.OpenEquipment();
        }

        public void OpenPets()
        {
            HideWindows();
            PetUiRoot.Instance?.OpenPanel();
        }

        public void OpenMaterialClaim()
        {
            if (_rankedSettlement != null && _rankedSettlement.IsVisible)
            {
                RankedUiRoot.Instance?.CloseCoreSettlementForMaterialClaim();
                _pendingMaterialClaimFrame = Time.frameCount + 2;
                return;
            }
            if (_battleSettlement != null && _battleSettlement.IsVisible)
            {
                BattleUiRoot.Instance?.FinishCoreSettlementForMaterialClaim();
                _pendingMaterialClaimFrame = Time.frameCount + 2;
                return;
            }
            HideWindows();
            GameplayUiRoot.Instance?.OpenEquipmentMaterials();
        }

        public void OpenAttributeAllocation()
        {
            if (_rankedSettlement != null && _rankedSettlement.IsVisible)
            {
                RankedUiRoot.Instance?.CloseCoreSettlementForMaterialClaim();
                _pendingAttributeAllocFrame = Time.frameCount + 2;
                return;
            }
            if (_battleSettlement != null && _battleSettlement.IsVisible)
            {
                BattleUiRoot.Instance?.FinishCoreSettlementForMaterialClaim();
                _pendingAttributeAllocFrame = Time.frameCount + 2;
                return;
            }
            HideWindows();
            AttributeUiRoot.Instance?.OpenPanel(true);
        }

        public bool ShowBattleSettlement(RectTransform resultPanel)
        {
            return ShowSettlement(ref _battleSettlement, resultPanel,
                "CoreBattleSettlementReward", 40f, 420f, 820f, 170f);
        }

        public bool ShowRankedSettlement(RectTransform resultPanel)
        {
            return ShowSettlement(ref _rankedSettlement, resultPanel,
                "CoreRankedSettlementReward", 964f, 570f, 806f, 259f);
        }

        private bool ShowSettlement(ref CoreSettlementRewardSection section, RectTransform resultPanel,
            string name, float x, float y, float width, float height)
        {
            if (!HasLiveSession || resultPanel == null) return false;
            if (section == null || section.transform.parent != resultPanel)
            {
                DestroyPanel(ref section);
                var rect = QdaoUguiFactory.CreateRect(name, resultPanel, x, y, width, height);
                rect.gameObject.SetActive(false);
                section = rect.gameObject.AddComponent<CoreSettlementRewardSection>();
                section.Initialize(this, _core, _game);
            }
            section.transform.SetAsLastSibling();
            section.Refresh();
            section.Show();
            return true;
        }

        public void HideBattleSettlement() => _battleSettlement?.Hide();
        public void HideRankedSettlement() => _rankedSettlement?.Hide();

        public void OpenRankedDrawer(RankedDrawerTab tab = RankedDrawerTab.Leaderboard)
        {
            if (!CanOpenWorldPanel) return;
            RankedUiRoot.Instance?.OpenDrawer(tab);
        }

        public void OpenAppearance()
        {
            HideWindows();
            AppearanceUiRoot.Instance?.ShowPanel();
        }

        public void OpenTeam()
        {
            HideWindows();
            TeamUiRoot.Instance?.OpenTeamList();
        }

        public void OpenMaterialMarket()
        {
            HideWindows();
            JubaozhaiUiRoot.Instance?.Toggle();
        }

        public void CloseCurrent()
        {
            if (_spendPreview != null && _spendPreview.gameObject.activeSelf)
            {
                _spendPreview.gameObject.SetActive(false);
                SyncWindowLayer();
                return;
            }
            if (_seasonSeal != null && _seasonSeal.IsVisible) { _seasonSeal.Hide(); SyncWindowLayer(); return; }
            if (_wuxingTower != null && _wuxingTower.IsVisible) { _wuxingTower.Hide(); SyncWindowLayer(); return; }
            if (_customDuel != null && _customDuel.IsVisible) { _customDuel.Hide(); SyncWindowLayer(); return; }
            if (_mainCity != null && _mainCity.IsVisible) { _mainCity.Hide(); SyncWindowLayer(); return; }
            HideWindows();
        }

        private void HideWindows()
        {
            RankedUiRoot.Instance?.CloseDrawerIfOpen();
            _mainCity?.Hide();
            _bossTrials?.Hide();
            _formalPvp?.Hide();
            _rotations?.Hide();
            _seasonSeal?.Hide();
            _wuxingTower?.Hide();
            _customDuel?.Hide();
            if (_spendPreview != null) _spendPreview.gameObject.SetActive(false);
            if (_windowLayer != null) _windowLayer.gameObject.SetActive(false);
            if (_masterWindowLayer != null) _masterWindowLayer.gameObject.SetActive(false);
        }

        private void SyncWindowLayer()
        {
            if (_windowLayer != null)
            {
                _windowLayer.gameObject.SetActive(
                    _spendPreview != null && _spendPreview.gameObject.activeSelf);
            }
            if (_masterWindowLayer != null)
            {
                _masterWindowLayer.gameObject.SetActive(
                    (_mainCity?.IsVisible ?? false) || (_bossTrials?.IsVisible ?? false) ||
                    (_formalPvp?.IsVisible ?? false) || (_rotations?.IsVisible ?? false) ||
                    (_seasonSeal?.IsVisible ?? false) || (_wuxingTower?.IsVisible ?? false) ||
                    (_customDuel?.IsVisible ?? false));
            }
        }

        public void ShowToast(string message)
        {
            if (!HasLiveSession || string.IsNullOrWhiteSpace(message)) return;
            if (_toastDesign == null || _toastText == null) return;
            if (string.Equals(message, _lastToast, StringComparison.Ordinal) &&
                Time.unscaledTime - _lastToastAt < 1f) return;
            _lastToast = message;
            _lastToastAt = Time.unscaledTime;
            _toastText.text = message;
            _toastExpiresAt = Time.unscaledTime + 2.7f;
            _toastDesign.gameObject.SetActive(true);
            _toastDesign.SetAsLastSibling();
            Tweening.UiInteractiveFeedback.PlayPopupOpen(_toastDesign, null, 0.94f, 0.14f);
        }

        private void OpenWorldChatFromHud()
        {
            if (!CanOpenWorldPanel) return;
            MmorpgClient.UI.Ugui.Social.SocialUiRoot.Instance?.OpenWorldChat();
        }

        private void SetChatPreviewExpanded(bool expanded)
        {
            if (_chatExpanded == expanded) return;
            _chatExpanded = expanded;
            SyncChatPreviewLayout();
        }

        private void SyncChatPreviewLayout()
        {
            if (_chatBarRoot != null) _chatBarRoot.gameObject.SetActive(_chatExpanded);
            if (_chatExpandInlineButton != null) _chatExpandInlineButton.gameObject.SetActive(!_chatExpanded);
            if (_progressPillLabel != null)
                _progressPillLabel.rectTransform.offsetMax = new Vector2(_chatExpanded ? -144f : -214f, -8f);
            float height = _chatExpanded ? 102f : 58f;
            if (_progressPillRoot != null)
            {
                if (_progressPillRoot.anchorMin == Vector2.zero && _progressPillRoot.anchorMax == Vector2.one)
                    _progressPillRoot.offsetMin = _progressPillRoot.offsetMax = Vector2.zero;
                else
                    _progressPillRoot.sizeDelta = new Vector2(_progressPillRoot.sizeDelta.x, height);
            }
            WorldHudNavigation.SetCompositePreferredHeight(WorldHudEntry.CoreProgressPill, height);
        }

        private void SyncSocialBinding()
        {
            var state = MmorpgClient.UI.Ugui.Social.SocialUiRoot.Instance?.State;
            if (ReferenceEquals(_boundSocialState, state)) return;
            UnbindSocialState();
            _boundSocialState = state;
            if (_boundSocialState != null) _boundSocialState.Changed += RefreshChatPreview;
        }

        private void UnbindSocialState()
        {
            if (_boundSocialState == null) return;
            _boundSocialState.Changed -= RefreshChatPreview;
            _boundSocialState = null;
        }

        private void RefreshChatPreview()
        {
            if (_chatPreviewText == null) return;
            var state = _boundSocialState ?? MmorpgClient.UI.Ugui.Social.SocialUiRoot.Instance?.State;
            if (state == null)
            {
                _chatPreviewText.text = UiText.Get(UiTextIds.UI_CORELOOP_0388);
                return;
            }
            var channel = state.Channel;
            var messages = state.Messages(channel);
            if (messages == null || messages.Count == 0)
            {
                channel = MmorpgClient.Game.Social.SocialChannel.World;
                messages = state.Messages(channel);
            }
            if (messages != null && messages.Count > 0)
            {
                var latest = messages[messages.Count - 1];
                string chName = MmorpgClient.Game.Social.SocialState.ChannelName(channel);
                string sender = string.IsNullOrWhiteSpace(latest.SenderName) ? "" : latest.SenderName + ": ";
                string body = string.IsNullOrWhiteSpace(latest.Text) ? latest.RawText : latest.Text;
                _chatPreviewText.text = UiText.Format(UiTextIds.COMMON_BRACKETED_LEAD_FMT, chName, sender + body);
                return;
            }
            _chatPreviewText.text = UiText.Get(UiTextIds.UI_CORELOOP_0390);
        }

        private void HandleEscapeKey()
        {
            bool anyWindowOpen = (_windowLayer != null && _windowLayer.gameObject.activeSelf) ||
                (_masterWindowLayer != null && _masterWindowLayer.gameObject.activeSelf);
            if (!anyWindowOpen) return;
            if (RankedUiRoot.Instance?.IsDrawerVisible == true) return;
            bool pressed = false;
#if ENABLE_INPUT_SYSTEM
            pressed = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            pressed = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (pressed) CloseCurrent();
        }

        private void OnDisable()
        {
            UiText.LanguageChanged -= HandleLanguageChanged;
            Unbind();
        }

        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            Unbind();
            if (Instance == this) Instance = null;
        }
    }
}
