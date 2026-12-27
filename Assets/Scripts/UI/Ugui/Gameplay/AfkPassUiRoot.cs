using MmorpgClient.Game;
using MmorpgClient.Game.AfkPass;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.BattleScripts;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.BattleScripts;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 挂机月卡的宿主(服务端设计 docs/design/afk-monthly-card.md §7)。网络真相全在 <see cref="AfkPassClient"/>;这里只做三件事:
    ///  - 跟着 GameClient 实例创建 / 释放数据层,把入场通知、断线转发给它;快到期 / 已到期提醒用飘字显示;
    ///  - 城内入口按钮「挂机月卡」(经 <see cref="WorldHudNavigation"/> 归进「历练」分类);
    ///  - 面板与离线托管收获简报弹窗:剩余时长、价格与叠加上限、持有灵石、离队自动回主城、战斗剧本直连、开通 / 续费与重登收获简报。
    /// </summary>
    public sealed class AfkPassUiRoot : MonoBehaviour
    {
        public static AfkPassUiRoot Instance { get; private set; }
        public AfkPassClient Client => _client;
        public bool IsPanelVisible => _window != null && _window.gameObject.activeSelf;

        /// <summary>主画布排序:在背包任务活动(180)之上、神秘商人(183)之下。</summary>
        public const int CanvasSortingOrder = 182;
        // 测试与离线截图按名字找控件。
        public const string EntryName = "AfkPassEntry";
        public const string BuyButtonName = "AfkPassBuy";
        public const string CloseButtonName = "AfkPassClose";
        public const string AutoReturnToggleName = "AfkPassAutoReturnToggle";
        public const string OpenBattleScriptButtonName = "AfkPassOpenBattleScript";
        public const string RecapWindowName = "HostedRecapWindow";
        public const string RecapConfirmButtonName = "HostedRecapConfirm";
        public static string EntryText => UiText.Get(UiTextIds.UI_GAMEPLAY_0004);
        /// <summary>第一次点击之后多久内的第二次点击算确认;超时要重新点。</summary>
        public const float ConfirmWindowSeconds = 5f;
        /// <summary>第一次点击之后至少过这么久,第二次点击才算确认:一次双击不该扣钱。</summary>
        public const float ConfirmMinIntervalSeconds = 0.4f;

        private const float FrameWidth = 1080, FrameHeight = 760;
        private const float RecapWidth = 920, RecapHeight = 620;
        private static readonly Color ErrorInk = QdaoUguiTheme.Html("#9A442D");
        private static readonly Color AccentJade = QdaoUguiTheme.Html("#1F6F52");

        private GameClient _game;
        private AfkPassClient _client;
        private BattleScriptClient _boundBattleScripts;
        private RectTransform _hud;
        private RectTransform _window;
        private RectTransform _windowFrame;
        private RectTransform _recapWindow;
        private RectTransform _recapFrame;
        private readonly Viewport.PortraitLayoutSnapshot _portraitSnapshot = new Viewport.PortraitLayoutSnapshot();
        private Button _entry, _buy, _plan1Button, _plan2Button, _autoReturnButton, _battleScriptButton, _recapConfirmButton;
        private TMP_Text _state, _price, _balance, _benefits, _status, _buyLabel, _plan1Label, _plan2Label, _autoReturnLabel, _battleScriptSummary;
        private Image _planTokenIcon, _planFramePreview;
        private TMP_Text _recapSubtitle, _recapBattles, _recapExp, _recapSilver, _recapItems;
        private bool _available;
        private ulong _shownRecapStartedAt;
        private uint _selectedPlanId = 1u;
        private float _armedAt = float.NegativeInfinity;
        private uint _armedPlanId;
        private uint _armedCurrency;
        private ulong _armedPrice;
        private uint _armedPeriodDays;
        // 按钮此刻显示的是「确认开通」:时限到了要收回来。
        private bool _confirmShown;
        // 状态行上一次显示的文字:倒计时每帧在走,只有文字变了才重写。
        private string _stateShown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (Instance != null) return;
            var go = new GameObject("[AfkPassUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<AfkPassUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);
            var canvasObject = new GameObject("AfkPassCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", canvasObject.transform, 2560, 1080);
            Viewport.UiViewportHost.Attach(canvasObject, design, Viewport.UiViewportLayoutKind.PortraitFitWrapper);
            _hud = QdaoUguiFactory.CreateStretch("HudRoot", design, Vector4.zero);
            QdaoUguiFactory.ConfigureHudCanvas(_hud);
            // 入口的位置由 WorldHudNavigation 接管(归进分类面板);这里给的坐标只是注册前的初值。
            _entry = GameplayUiArt.Button(_hud, EntryText, BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(8),
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, TogglePanel, true, fontSize: 32);
            _entry.name = EntryName;
            WorldHudNavigation.Register(WorldHudEntry.AfkPass, (RectTransform)_entry.transform, _entry,
                _entry.GetComponentInChildren<TMP_Text>(true));
            QdaoMaster1to1.CreateDualWindowCanvas(transform, "AfkPassWindowCanvas", CanvasSortingOrder,
                out var windowRoot, ApplyWindowViewportLayout);
            BuildWindow(windowRoot);
            BuildRecapWindow(windowRoot);
            ApplyWindowViewportLayout(Viewport.ViewportProfileService.Current);
            _hud.gameObject.SetActive(false);
        }

        private void BuildWindow(RectTransform design)
        {
            _window = QdaoUguiFactory.CreateStretch("AfkPassWindow", design, Vector4.zero);
            var shade = _window.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .10f, .08f, .68f);
            shade.raycastTarget = true;
            _window.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("AfkPassFrame", _window, FrameWidth, FrameHeight);
            _windowFrame = frame;
            QdaoMaster1to1.AttachSafeFit(frame, FrameWidth, FrameHeight);
            var mainArt = GameplayUiArt.Art(frame, "main_frame", 0, 0, FrameWidth, FrameHeight);
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(mainArt.rectTransform, FrameWidth, FrameHeight);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", frame, (FrameWidth - 620f) * 0.5f, -54f, 620f, 115f, plaqueSp, false).preserveAspect = true;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("AfkPassCloseTassel", frame, FrameWidth - 18f, 32f, 62f, 142f, closeTasselSp, false).preserveAspect = true;
            var closeBtnSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeBtnSp != null)
            {
                var topClose = QdaoUguiFactory.CreateArtButton("AfkPassTopClose", frame, FrameWidth - 74f, -52f, 108f, 112f, closeBtnSp, out var topCloseImg);
                topCloseImg.preserveAspect = true;
                topClose.onClick.AddListener(HidePanel);
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(topClose);
            }
            var infoCardSprite = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice") ?? GameplayUiArt.TryLoadAfkTeamArt("afk_pass_info_card");
            if (infoCardSprite != null)
            {
                var infoCard = QdaoUguiFactory.CreateImage("AfkPassInfoCard", frame, 80, 114, 920, 268, infoCardSprite);
                infoCard.type = infoCardSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                infoCard.raycastTarget = false;
            }
            var titleLabel = plaqueSp != null
                ? GameplayUiArt.Text(frame, EntryText, (FrameWidth - 460f) * 0.5f, -14f, 460f, 52f, 34f, GameplayUiArt.Cream, alignment: TextAlignmentOptions.Center)
                : GameplayUiArt.Text(frame, EntryText, 80, 38, 600, 60, 40);
            QdaoUguiTheme.ApplyTypography(titleLabel, QdaoUiTypographyRole.Title);
            float infoX = infoCardSprite != null ? 112f : 80f;
            float infoW = infoCardSprite != null ? 856f : 920f;
            _state = GameplayUiArt.Text(frame, "", infoX, 126, infoW, 52, 34);
            _price = GameplayUiArt.Text(frame, "", infoX, 184, infoW, 42, 25, GameplayUiArt.Muted);
            _balance = GameplayUiArt.Text(frame, "", infoX, 228, infoW, 42, 25, GameplayUiArt.Muted);
            _benefits = GameplayUiArt.Text(frame,
                AfkPassModels.HostingDescription + "\n" + AfkPassModels.LightCardBenefitsSummary(null),
                infoX, 274, infoW, 98, 21, GameplayUiArt.Muted, wrap: true);

            // 托管策略区:离队/解散自动回主城安全区 + 战斗剧本直连
            _autoReturnButton = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0005), 80, 390, 460, 62,
                HandleAutoReturnToggle, false, fontSize: 24);
            _autoReturnButton.name = AutoReturnToggleName;
            GameplayUiArt.ApplyOptionalAfkTeamSprite(_autoReturnButton.image, "afk_pass_toggle_off");
            _autoReturnLabel = _autoReturnButton.GetComponentInChildren<TMP_Text>(true);

            _battleScriptButton = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0006), 564, 390, 260, 62,
                OpenBattleScriptPanel, false, fontSize: 24);
            _battleScriptButton.name = OpenBattleScriptButtonName;
            GameplayUiArt.ApplyOptionalAfkTeamSprite(_battleScriptButton.image, "afk_pass_btn_secondary");

            var scriptBarSprite = GameplayUiArt.TryLoadAfkTeamArt("afk_pass_script_bar");
            if (scriptBarSprite != null)
            {
                var scriptBar = QdaoUguiFactory.CreateImage("AfkPassScriptBar", frame, 80, 462, 920, 52, scriptBarSprite);
                scriptBar.type = scriptBarSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                scriptBar.raycastTarget = false;
            }
            float scriptX = scriptBarSprite != null ? 112f : 80f;
            float scriptW = scriptBarSprite != null ? 856f : 920f;
            _battleScriptSummary = GameplayUiArt.Text(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0007), scriptX, 464, scriptW, 48, 24, AccentJade);

            _status = GameplayUiArt.Text(frame, "", 80, 526, 920, 44, 23, GameplayUiArt.Muted);

            // 双档套餐切换（30 天月享卡 / 90 天季享卡，含令牌与季享附赠头像框实图预览）
            _planTokenIcon = QdaoUguiFactory.CreateImage("AfkPassPlanTokenIcon", frame, 80, 570, 48, 48,
                Resources.Load<Sprite>("UI/Ugui/AfkPassV2/icon_season_pass_90d"));
            _planTokenIcon.preserveAspect = true;
            _planTokenIcon.raycastTarget = false;
            _planTokenIcon.gameObject.SetActive(_planTokenIcon.sprite != null);

            _plan1Button = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0008), 136, 572, 340, 46,
                () => SelectPlan(1u), primary: true, fontSize: 21);
            _plan1Button.name = "AfkPassPlan1";
            _plan1Label = _plan1Button.GetComponentInChildren<TMP_Text>(true);

            _plan2Button = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0009), 488, 572, 396, 46,
                () => SelectPlan(2u), primary: false, fontSize: 21);
            _plan2Button.name = "AfkPassPlan2";
            _plan2Label = _plan2Button.GetComponentInChildren<TMP_Text>(true);
            _plan2Button.gameObject.SetActive(false);

            _planFramePreview = QdaoUguiFactory.CreateImage("AfkPassPlanFramePreview", frame, 896, 566, 56, 56,
                Resources.Load<Sprite>("UI/Ugui/AfkPassV2/frame_lightcard_season_s1"));
            _planFramePreview.preserveAspect = true;
            _planFramePreview.raycastTarget = false;
            _planFramePreview.gameObject.SetActive(_planFramePreview.sprite != null);

            var close = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.COMMON_CLOSE), 80, 628, 240, 80, HidePanel);
            close.name = CloseButtonName;
            GameplayUiArt.ApplyOptionalAfkTeamSprite(close.image, "afk_pass_btn_secondary");
            _buy = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0010), 600, 628, 400, 80, HandleBuyClicked, true);
            _buy.name = BuyButtonName;
            GameplayUiArt.ApplyOptionalAfkTeamSprite(_buy.image, "afk_pass_btn_primary");
            _buyLabel = _buy.GetComponentInChildren<TMP_Text>(true);
            _window.gameObject.SetActive(false);
        }

        private void BuildRecapWindow(RectTransform design)
        {
            _recapWindow = QdaoUguiFactory.CreateStretch(RecapWindowName, design, Vector4.zero);
            var shade = _recapWindow.gameObject.AddComponent<Image>();
            shade.color = new Color(.025f, .10f, .08f, .72f);
            shade.raycastTarget = true;
            _recapWindow.gameObject.AddComponent<GameplayInputBlocker>();
            var frame = QdaoUguiFactory.CreateCenteredRect("HostedRecapFrame", _recapWindow, RecapWidth, RecapHeight);
            _recapFrame = frame;
            QdaoMaster1to1.AttachSafeFit(frame, RecapWidth, RecapHeight);
            bool hasCustomRecapBg = GameplayUiArt.TryLoadAfkTeamArt("hosted_recap_bg") != null;
            var recapBgImg = GameplayUiArt.Art(frame, "main_frame", 0, 0, RecapWidth, RecapHeight);
            GameplayUiArt.ApplyOptionalAfkTeamSprite(recapBgImg, "hosted_recap_bg");
            var recapPlaqueSp = !hasCustomRecapBg ? QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque") : null;
            if (!hasCustomRecapBg)
            {
                Attribute.CharacterAttributeVisuals.DecorateTeamWindow(recapBgImg.rectTransform, RecapWidth, RecapHeight);
                if (recapPlaqueSp != null)
                    QdaoUguiFactory.CreateImage("RecapTitlePlaque", frame, (RecapWidth - 540f) * 0.5f, -50f, 540f, 100f, recapPlaqueSp, false).preserveAspect = true;
            }
            var recapTitle = hasCustomRecapBg
                ? GameplayUiArt.Text(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0011), 224, 32, 470, 55, 34, GameplayUiArt.Cream, alignment: TextAlignmentOptions.Center)
                : recapPlaqueSp != null
                    ? GameplayUiArt.Text(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0011), (RecapWidth - 420f) * 0.5f, -18f, 420f, 48f, 32, GameplayUiArt.Cream, alignment: TextAlignmentOptions.Center)
                    : GameplayUiArt.Text(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0011), 70, 40, 780, 60, 40, alignment: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyTypography(recapTitle, QdaoUiTypographyRole.Title);
            _recapSubtitle = GameplayUiArt.Text(frame, "", 96, 112, 728, 56, 23, GameplayUiArt.Muted,
                alignment: TextAlignmentOptions.Center, wrap: true);
            _recapBattles = BuildRecapRow(frame, 198, "icon_recap_battle", null);
            _recapExp = BuildRecapRow(frame, 260, "icon_recap_exp", AccentJade);
            _recapSilver = BuildRecapRow(frame, 322, "icon_recap_silver", AccentJade);
            _recapItems = BuildRecapRow(frame, 384, "icon_recap_item", null);

            var scriptBtn = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0012), 70, 496, 210, 72, OpenBattleScriptFromRecap, false, fontSize: 25);
            scriptBtn.name = "HostedRecapBattleScript";
            GameplayUiArt.ApplyOptionalAfkTeamSprite(scriptBtn.image, "hosted_recap_btn_secondary");
            var passBtn = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0004), 304, 496, 210, 72, OpenPassFromRecap, false, fontSize: 25);
            passBtn.name = "HostedRecapOpenPass";
            GameplayUiArt.ApplyOptionalAfkTeamSprite(passBtn.image, "hosted_recap_btn_secondary");
            _recapConfirmButton = GameplayUiArt.Button(frame, UiText.Get(UiTextIds.UI_GAMEPLAY_0013), 548, 496, 302, 72, ConfirmRecap, true, fontSize: 28);
            _recapConfirmButton.name = RecapConfirmButtonName;
            GameplayUiArt.ApplyOptionalAfkTeamSprite(_recapConfirmButton.image, "hosted_recap_btn_confirm");
            _recapWindow.gameObject.SetActive(false);
        }

        private static TMP_Text BuildRecapRow(RectTransform frame, float y, string iconKey, Color? color)
        {
            var rowSprite = GameplayUiArt.TryLoadAfkTeamArt("hosted_recap_row_bg");
            if (rowSprite != null)
            {
                var bg = QdaoUguiFactory.CreateImage("RecapRowBg_" + iconKey, frame, 96, y, 728, 52, rowSprite);
                bg.type = rowSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                bg.raycastTarget = false;
            }
            var iconSprite = GameplayUiArt.TryLoadAfkTeamArt(iconKey);
            float textX = 96f;
            float textW = 728f;
            if (iconSprite != null)
            {
                var icon = QdaoUguiFactory.CreateImage("RecapIcon_" + iconKey, frame, 108, y + 4, 44, 44, iconSprite);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                textX = 164f;
                textW = 648f;
            }
            return GameplayUiArt.Text(frame, "", textX, y, textW, 52, 28, color);
        }

        private void ApplyWindowViewportLayout(Viewport.ViewportSnapshot snapshot)
        {
            if (_windowFrame == null) return;
            var mainFit = _windowFrame.GetComponent<QdaoMaster1to1Fit>();
            var recapFit = _recapFrame != null ? _recapFrame.GetComponent<QdaoMaster1to1Fit>() : null;

            if (!snapshot.IsPortrait)
            {
                _portraitSnapshot.RestoreAll();
                mainFit?.Configure(FrameWidth, FrameHeight);
                recapFit?.Configure(RecapWidth, RecapHeight);
                return;
            }

            // 竖屏 1080×1920 下以 988×960 原生 1.0x 清晰纵向卡片排布，告别原 1920 画布 0.56x 缩微模糊
            const float fw = 988f;
            const float fh = 960f;
            _portraitSnapshot.PlaceCentered(_windowFrame, fw, fh);
            mainFit?.Configure(fw, fh);

            var mainArt = _windowFrame.Find("main_frame") as RectTransform;
            if (mainArt != null) _portraitSnapshot.PlaceTopLeft(mainArt, 0f, 0f, fw, fh);
            var plaque = _windowFrame.Find("TeamTitlePlaque") as RectTransform;
            if (plaque != null) _portraitSnapshot.PlaceTopLeft(plaque, (fw - 560f) * 0.5f, -52f, 560f, 104f);
            var topClose = _windowFrame.Find("AfkPassTopClose") as RectTransform;
            if (topClose != null) _portraitSnapshot.PlaceTopLeft(topClose, fw - 84f, -48f, 104f, 108f);
            var closeTassel = _windowFrame.Find("AfkPassCloseTassel") as RectTransform;
            if (closeTassel != null) _portraitSnapshot.PlaceTopLeft(closeTassel, fw - 22f, 32f, 62f, 142f);

            const float padX = 64f;
            const float innerW = fw - padX * 2f; // 860f
            var infoCard = _windowFrame.Find("AfkPassInfoCard") as RectTransform;
            if (infoCard != null) _portraitSnapshot.PlaceTopLeft(infoCard, padX, 96f, innerW, 300f);
            if (_state != null) _portraitSnapshot.PlaceTopLeft(_state.rectTransform, padX + 24f, 110f, innerW - 48f, 50f);
            if (_price != null) _portraitSnapshot.PlaceTopLeft(_price.rectTransform, padX + 24f, 166f, innerW - 48f, 42f);
            if (_balance != null) _portraitSnapshot.PlaceTopLeft(_balance.rectTransform, padX + 24f, 212f, innerW - 48f, 42f);
            if (_benefits != null) _portraitSnapshot.PlaceTopLeft(_benefits.rectTransform, padX + 24f, 260f, innerW - 48f, 124f);

            if (_autoReturnButton != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_autoReturnButton.transform, padX, 416f, 520f, 70f);
            if (_battleScriptButton != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_battleScriptButton.transform, padX + 536f, 416f, innerW - 536f, 70f);

            var scriptBar = _windowFrame.Find("AfkPassScriptBar") as RectTransform;
            if (scriptBar != null) _portraitSnapshot.PlaceTopLeft(scriptBar, padX, 502f, innerW, 56f);
            if (_battleScriptSummary != null)
                _portraitSnapshot.PlaceTopLeft(_battleScriptSummary.rectTransform, padX + 20f, 506f, innerW - 40f, 48f);

            if (_status != null)
                _portraitSnapshot.PlaceTopLeft(_status.rectTransform, padX, 572f, innerW, 48f);

            if (_planTokenIcon != null)
                _portraitSnapshot.PlaceTopLeft(_planTokenIcon.rectTransform, padX, 636f, 52f, 52f);
            if (_plan1Button != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_plan1Button.transform, padX + 64f, 632f, 356f, 60f);
            if (_plan2Button != null)
                _portraitSnapshot.PlaceTopLeft((RectTransform)_plan2Button.transform, padX + 432f, 632f, 360f, 60f);
            if (_planFramePreview != null)
                _portraitSnapshot.PlaceTopLeft(_planFramePreview.rectTransform, padX + innerW - 56f, 634f, 56f, 56f);

            var closeBtn = _windowFrame.Find(CloseButtonName) as RectTransform;
            if (closeBtn != null) _portraitSnapshot.PlaceTopLeft(closeBtn, padX, 816f, 280f, 84f);
            if (_buy != null) _portraitSnapshot.PlaceTopLeft((RectTransform)_buy.transform, padX + 304f, 816f, innerW - 304f, 84f);

            if (_recapFrame != null)
            {
                _portraitSnapshot.PlaceCentered(_recapFrame, RecapWidth, RecapHeight);
                recapFit?.Configure(RecapWidth, RecapHeight);
            }
        }

        private void Update()
        {
            if (_window == null || _hud == null) { Unbind(); return; }
            Bind(AppBootstrap.Instance?.GameClient);
            BindBattleScripts(BattleScriptUiRoot.Instance?.Client);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            bool allowIap = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer
                && (_client?.IsSupported ?? false)
                && (allowIap || (_client?.Active ?? false));
            _client?.Tick();
            _hud.gameObject.SetActive(_available);
            if (!_available)
            {
                HidePanel();
                HideRecap();
                return;
            }
            MaybeShowPendingRecap();
            if (!IsPanelVisible) return;
            UpdateStateText();
            if (_confirmShown && Time.unscaledTime - _armedAt > ConfirmWindowSeconds) Render();   // 确认时限到了:收回按钮文字
        }

        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            Unbind();
            if (Instance == this) Instance = null;
        }

        // ── 面板 ────────────────────────────────────────────────────────────

        public void TogglePanel()
        {
            if (IsPanelVisible) HidePanel();
            else ShowPanel();
        }

        public void ShowPanel()
        {
            if (!_available || _window == null) return;
            CityPanelRegistry.HideOthers(this);
            HideRecap();
            _armedAt = float.NegativeInfinity;
            _window.gameObject.SetActive(true);
            _client?.RequestInfo();   // 打开时问一次:余额与剩余时长以服务端此刻为准
            var scripts = BattleScriptUiRoot.Instance?.Client;
            if (scripts != null && scripts.List == null && !scripts.Busy) scripts.Refresh();
            Render();
        }

        public void HidePanel()
        {
            _armedAt = float.NegativeInfinity;
            if (_window != null) _window.gameObject.SetActive(false);
        }

        private void HideRecap()
        {
            if (_recapWindow != null) _recapWindow.gameObject.SetActive(false);
        }

        private void MaybeShowPendingRecap()
        {
            if (_recapWindow == null || _recapWindow.gameObject.activeSelf || IsPanelVisible) return;
            var recap = _client?.PendingRecap;
            if (recap == null || !_client.HasPromptableRecap || recap.StartedAt == _shownRecapStartedAt) return;
            _shownRecapStartedAt = recap.StartedAt;
            RenderRecap(recap);
            _recapWindow.gameObject.SetActive(true);
        }

        private void RenderRecap(global::HostedRecapSummary recap)
        {
            if (recap == null || _recapWindow == null) return;
            ulong duration = AfkPassModels.RecapDurationSeconds(recap);
            _recapSubtitle.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0014,AfkPassModels.FormatDuration(duration));
            _recapBattles.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0015,recap.BattleCount,recap.WinCount);
            _recapExp.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0016,recap.ExpGained);
            _recapSilver.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0017,recap.SilverGained);
            _recapItems.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0018,recap.ItemCount);
        }

        private void ConfirmRecap()
        {
            ulong startedAt = _client?.PendingRecap?.StartedAt ?? _shownRecapStartedAt;
            HideRecap();
            if (startedAt != 0) _client?.AckHostedRecap(startedAt);
        }

        private void OpenBattleScriptFromRecap()
        {
            ConfirmRecap();
            BattleScriptUiRoot.Instance?.Toggle();
        }

        private void OpenPassFromRecap()
        {
            ConfirmRecap();
            ShowPanel();
        }

        private void HandleAutoReturnToggle()
        {
            if (_client == null || _client.SettingsPending) return;
            _client.SetAutoReturnCity(!_client.AutoReturnCityOnTeamEnd);
        }

        private void OpenBattleScriptPanel()
        {
            HidePanel();
            BattleScriptUiRoot.Instance?.Toggle();
        }

        private string DescribeHostedBattleScript()
        {
            var scripts = BattleScriptUiRoot.Instance?.Client;
            if (scripts == null) return UiText.Get(UiTextIds.UI_GAMEPLAY_0019);
            var list = scripts.List;
            if (list == null) return scripts.Busy ? UiText.Get(UiTextIds.UI_GAMEPLAY_0020) : UiText.Get(UiTextIds.UI_GAMEPLAY_0021);
            var entry = scripts.ChoiceFor((uint)Match.MatchMode.PveTeam, 0)
                ?? scripts.ChoiceFor((uint)Match.MatchMode.PveSolo, 0);
            if (entry == null) return UiText.Get(UiTextIds.UI_GAMEPLAY_0022);
            if (entry.OfficialScriptId != 0)
            {
                foreach (var official in list.OfficialScripts)
                    if (official.ScriptId == entry.OfficialScriptId)
                        return UiText.Format(UiTextIds.UI_GAMEPLAY_0023,BattleScriptClient.DisplayName(official));
                return UiText.Format(UiTextIds.UI_GAMEPLAY_0024,entry.OfficialScriptId);
            }
            if (entry.PlayerScriptId != 0)
            {
                foreach (var own in list.MyScripts)
                    if (own.ScriptId == entry.PlayerScriptId)
                        return UiText.Format(UiTextIds.UI_GAMEPLAY_0025,BattleScriptClient.DisplayName(own.Content));
                return UiText.Format(UiTextIds.UI_GAMEPLAY_0026,entry.PlayerScriptId);
            }
            return UiText.Get(UiTextIds.UI_GAMEPLAY_0007);
        }

        private void SelectPlan(uint planId)
        {
            if (_selectedPlanId == planId) return;
            _selectedPlanId = planId;
            _armedAt = float.NegativeInfinity;
            Render();
        }

        private void HandleBuyClicked()
        {
            if (_client == null) return;
            var info = _client.Info;
            if (info == null || !_client.ForSale) return;
            var plan = AfkPassModels.FindPlan(info, _selectedPlanId);
            uint planId = plan != null ? plan.PlanId : 0u;
            uint currency = plan != null ? plan.PriceCurrencyType : info.PriceCurrencyType;
            ulong price = plan != null ? plan.Price : info.Price;
            uint periodDays = plan != null ? plan.PeriodDays : info.PeriodDays;
            float now = Time.unscaledTime;
            if (now - _armedAt > ConfirmWindowSeconds || planId != _armedPlanId || currency != _armedCurrency
                || price != _armedPrice || periodDays != _armedPeriodDays)
            {
                // 第一次点击:只亮出「确认开通(价格)」,不扣钱;记下报价,期间热更涨价或切换套餐则撤回确认。
                _armedAt = now;
                _armedPlanId = planId;
                _armedCurrency = currency;
                _armedPrice = price;
                _armedPeriodDays = periodDays;
                Render();
                return;
            }
            if (now - _armedAt < ConfirmMinIntervalSeconds) return;   // 双击的第二下不算确认
            _armedAt = float.NegativeInfinity;
            _client.Buy(planId);
            Render();
        }

        private void Render()
        {
            if (_window == null) return;
            var info = _client?.Info;
            _stateShown = null;
            UpdateStateText();
            var selectedPlan = AfkPassModels.FindPlan(info, _selectedPlanId);
            uint shownCurrencyType = selectedPlan != null ? selectedPlan.PriceCurrencyType : (info?.PriceCurrencyType ?? 1u);
            ulong shownPrice = selectedPlan != null ? selectedPlan.Price : (info?.Price ?? 0ul);
            uint shownPeriodDays = selectedPlan != null ? selectedPlan.PeriodDays : (info?.PeriodDays ?? 0u);
            uint shownPlanId = selectedPlan != null ? selectedPlan.PlanId : 0u;

            bool allowIap = MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled;
            if (info == null || !allowIap)
            {
                _price.text = "";
                _balance.text = "";
            }
            else if (_client.ForSale)
            {
                string currency = AfkPassModels.CurrencyName(shownCurrencyType);
                string bonusLine = AfkPassModels.FormatPlanBonus(selectedPlan);
                _price.text = bonusLine.Length > 0
                    ? UiText.Format(UiTextIds.UI_GAMEPLAY_0027,shownPrice,currency,shownPeriodDays,info.MaxRemainingDays,bonusLine)
                    : UiText.Format(UiTextIds.UI_GAMEPLAY_0028,shownPrice,currency,shownPeriodDays,info.MaxRemainingDays);
                _balance.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0029,currency,info.Balance);
            }
            else
            {
                _price.text = AfkPassModels.NotForSaleText;
                _balance.text = "";
            }
            if (_planTokenIcon != null)
                _planTokenIcon.gameObject.SetActive(allowIap && _planTokenIcon.sprite != null);
            if (_planFramePreview != null)
                _planFramePreview.gameObject.SetActive(allowIap && _planFramePreview.sprite != null);
            if (_plan1Button != null && _plan2Button != null)
            {
                bool hasMultiPlans = allowIap && info != null && info.Plans.Count >= 2;
                _plan1Button.gameObject.SetActive(hasMultiPlans);
                _plan2Button.gameObject.SetActive(hasMultiPlans);
                if (hasMultiPlans)
                {
                    var p1 = info.Plans[0];
                    var p2 = info.Plans[1];
                    if (_plan1Label != null)
                        _plan1Label.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0031,(string.IsNullOrWhiteSpace(p1.PlanName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0030) : p1.PlanName),p1.PeriodDays,p1.Price);
                    if (_plan2Label != null)
                        _plan2Label.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0031,(string.IsNullOrWhiteSpace(p2.PlanName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0032) : p2.PlanName),p2.PeriodDays,p2.Price);
                    GameplayUiArt.ApplyOptionalAfkTeamSprite(_plan1Button.image, _selectedPlanId == p1.PlanId ? "afk_pass_btn_primary" : "afk_pass_btn_secondary");
                    GameplayUiArt.ApplyOptionalAfkTeamSprite(_plan2Button.image, _selectedPlanId == p2.PlanId ? "afk_pass_btn_primary" : "afk_pass_btn_secondary");
                }
            }
            if (_benefits != null)
            {
                _benefits.text = AfkPassModels.HostingDescription + "\n" + AfkPassModels.LightCardBenefitsSummary(info);
            }
            string status = _client?.Status ?? "";
            _status.text = status;
            _status.color = (_client?.StatusIsError ?? false) ? ErrorInk : GameplayUiArt.Muted;

            bool pending = _client != null && _client.BuyPending;
            bool canBuy = allowIap && _client != null && _client.Ready && _client.ForSale && !pending && !_client.RequiresReconnect;
            if (info == null || shownPlanId != _armedPlanId || shownCurrencyType != _armedCurrency
                || shownPrice != _armedPrice || shownPeriodDays != _armedPeriodDays)
                _armedAt = float.NegativeInfinity;
            _buy.gameObject.SetActive(allowIap);
            _buy.interactable = canBuy;
            _confirmShown = canBuy && info != null && Time.unscaledTime - _armedAt <= ConfirmWindowSeconds;
            string action = _client != null && _client.Active ? UiText.Get(UiTextIds.UI_GAMEPLAY_0033) : UiText.Get(UiTextIds.UI_GAMEPLAY_0010);
            _buyLabel.text = pending ? UiText.Format(UiTextIds.UI_GAMEPLAY_0034,action)
                : _confirmShown ? UiText.Format(UiTextIds.UI_GAMEPLAY_0035,action,shownPrice,AfkPassModels.CurrencyName(shownCurrencyType))
                : UiText.Format(UiTextIds.UI_GAMEPLAY_0036,action,shownPeriodDays);

            bool settingsReady = _client != null && _client.Ready && _client.SupportsSettings && !_client.SettingsPending && info != null;
            bool autoReturn = _client != null && _client.AutoReturnCityOnTeamEnd;
            bool hasToggleOnArt = false;
            if (_autoReturnButton != null)
            {
                _autoReturnButton.interactable = settingsReady;
                var toggleSprite = GameplayUiArt.TryLoadAfkTeamArt(autoReturn ? "afk_pass_toggle_on" : "afk_pass_toggle_off");
                if (toggleSprite != null && _autoReturnButton.image != null)
                {
                    _autoReturnButton.image.sprite = toggleSprite;
                    _autoReturnButton.image.type = toggleSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    hasToggleOnArt = autoReturn;
                }
            }
            if (_autoReturnLabel != null)
            {
                _autoReturnLabel.color = hasToggleOnArt ? GameplayUiArt.Cream : GameplayUiArt.Ink;
                _autoReturnLabel.text = _client?.SettingsPending == true
                    ? UiText.Get(UiTextIds.UI_GAMEPLAY_0037)
                    : autoReturn ? UiText.Get(UiTextIds.UI_GAMEPLAY_0038) : UiText.Get(UiTextIds.UI_GAMEPLAY_0039);
            }
            if (_battleScriptButton != null) _battleScriptButton.interactable = _available && BattleScriptUiRoot.Instance != null;
            if (_battleScriptSummary != null) _battleScriptSummary.text = DescribeHostedBattleScript();
        }

        // 只写状态行的文字(倒计时),不碰别的控件。
        private void UpdateStateText()
        {
            if (_state == null) return;
            string text = _client?.Info == null
                ? (_client?.InfoPending ?? false ? UiText.Get(UiTextIds.UI_GAMEPLAY_0040) : "")
                : _client.RemainingText;
            if (text == _stateShown) return;
            _stateShown = text;
            _state.text = text;
        }

        // ── 绑定 ────────────────────────────────────────────────────────────

        private void Bind(GameClient game)
        {
            if (ReferenceEquals(_game, game)) return;
            Unbind();
            _game = game;
            if (game != null)
            {
                _client = new AfkPassClient(new GameClientBattleTransport(game), () => game.GateConnectionIdentity,
                    () => Time.realtimeSinceStartup);
                _client.Changed += Render;
                _client.Reminder += HandleReminder;
                _client.Purchased += HandlePurchased;
                game.OnSceneEntered += HandleSceneEntered;
                game.OnDisconnected += HandleDisconnected;
                // 本组件晚于进场才出现(或 GameClient 中途换了实例)时,入场通知已经错过,自己问一次。
                if (game.InGame && game.IsGateReady && game.CurrentSceneId != 0) _client.RequestInfo();
            }
            Render();
        }

        private void BindBattleScripts(BattleScriptClient client)
        {
            if (ReferenceEquals(_boundBattleScripts, client)) return;
            if (_boundBattleScripts != null) _boundBattleScripts.Changed -= HandleBattleScriptsChanged;
            _boundBattleScripts = client;
            if (_boundBattleScripts != null) _boundBattleScripts.Changed += HandleBattleScriptsChanged;
        }

        private void HandleBattleScriptsChanged()
        {
            if (IsPanelVisible && _battleScriptSummary != null)
                _battleScriptSummary.text = DescribeHostedBattleScript();
        }

        private void Unbind()
        {
            BindBattleScripts(null);
            if (_game != null)
            {
                _game.OnSceneEntered -= HandleSceneEntered;
                _game.OnDisconnected -= HandleDisconnected;
                _game = null;
            }
            if (_client != null)
            {
                _client.Changed -= Render;
                _client.Reminder -= HandleReminder;
                _client.Purchased -= HandlePurchased;
                _client.Dispose();
                _client = null;
            }
            _shownRecapStartedAt = 0;
            HidePanel();
            HideRecap();
        }

        private void HandleSceneEntered(SceneInfoComp scene) => _client?.HandleSceneEntered();

        private void HandleDisconnected()
        {
            _shownRecapStartedAt = 0;
            _client?.HandleDisconnected();
            HidePanel();
            HideRecap();
        }

        private void HandlePurchased()
        {
            _game?.Attributes?.RequestPanel();
            _game?.Skills?.Refresh(SkillBookContext.Character());
            _game?.Features?.RequestEquipmentMaterialReward();
            _game?.Features?.RequestEquipLoadouts();
            _game?.TravelPass?.RequestState(force: true);
            AppearanceUiRoot.Instance?.Client?.RequestInfo(force: true);
        }

        private static void HandleReminder(string text) => BattleUiRoot.Instance?.ShowToast(text);
    }
}
