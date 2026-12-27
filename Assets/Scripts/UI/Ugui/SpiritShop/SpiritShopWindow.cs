using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.SpiritShop
{
    /// <summary>
    /// 官方灵石百宝阁 V1 可交互 uGUI 窗口（docs/design/spirit-shop-and-starter-packs-v1.md §2.2 / §8）。
    ///
    /// 设计要点：
    /// - 零配表硬编码：所有商品名、描述、价格、限购与灵石/绑定灵石双余额均来自 <see cref="SpiritShopClient"/> 权威下发；
    /// - 皮肤槽位预留：优先尝试加载 Assets/Resources/UI/Ugui/SpiritShopV1/ 专属切片，缺省无缝回落至 GameplayUiArt；
    /// - 防误触闭环：所有购买均先进入二次确认浮层（显示绑定仅自用提示与单笔总额），不在列表卡片一点即扣灵石。
    /// </summary>
    public sealed class SpiritShopWindow : IDisposable
    {
        public const string SkinRoot = "UI/Ugui/SpiritShopV1/";
        public const string CloseButtonName = "SpiritShopClose";
        public const string RefreshButtonName = "SpiritShopRefresh";
        public const string RechargeButtonName = "SpiritShopRecharge";
        public const string AfkPassCardButtonName = "SpiritShopAfkPassCard";
        public const string ConfirmBuyButtonName = "SpiritShopConfirmBuy";
        public const string ConfirmCancelButtonName = "SpiritShopConfirmCancel";
        public const string ConfirmRechargeButtonName = "SpiritShopConfirmRecharge";

        private const float FrameWidth = 1860f;
        private const float FrameHeight = 940f;
        private const float ContentX = 56f;
        private const float ContentY = 230f;
        private const float ContentWidth = FrameWidth - 112f;
        private const float ContentHeight = 594f;

        private const float PortraitFrameWidth = 1024f;
        private const float PortraitFrameHeight = 1560f;

        private static readonly Color DangerInk = QdaoUguiTheme.Html("#A94735");
        private static readonly Color GoldAccent = QdaoUguiTheme.Html("#B8893A");
        private static readonly Color FocusTint = new Color(0.99f, 0.96f, 0.87f, 1f);
        private static readonly Color CardTint = new Color(0.97f, 0.94f, 0.86f, 0.96f);

        private readonly bool _portraitMode;
        private readonly float _viewWidth;
        private readonly float _viewHeight;
        private readonly RectTransform _root, _frame, _contentHost, _confirmOverlay, _confirmChoiceHost;
        private readonly TMP_Text _diamondText, _bindDiamondText, _statusText;
        private readonly TMP_Text _confirmTitle, _confirmBody, _confirmNotice;
        private readonly Button _rechargeButton, _adSupplyButton, _confirmBuyButton, _confirmRechargeButton;
        private readonly Button[] _tabButtons = new Button[4];
        private readonly Dictionary<uint, uint> _selectedCounts = new();
        private readonly List<(TMP_Text label, string prefix, ulong endTimeMs)> _countdownLabels = new();

        private SpiritShopClient _client;
        private Action _openRechargeAction;
        private Action _openAfkPassAction;
        private uint _activeTab = SpiritShopModels.TabStarterPacks;
        private uint _focusedGoodsId;
        private uint _confirmGoodsId;
        private uint _confirmCount;
        private uint _confirmChosenIndex;
        private SpiritShopPurchaseQuote _confirmQuote;
        private float _lastCountdownTick = float.NegativeInfinity;
        private bool _disposed;

        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public bool IsPortrait => _portraitMode;
        public uint ActiveTab => _activeTab;
        public uint FocusedGoodsId => _focusedGoodsId;

        public event Action Closed;

        public SpiritShopWindow(UnityEngine.Transform parent, Action openRechargeAction = null, Action openAfkPassAction = null, bool portraitMode = false)
        {
            _portraitMode = portraitMode;
            _openRechargeAction = openRechargeAction;
            _openAfkPassAction = openAfkPassAction;

            _root = QdaoUguiFactory.CreateStretch("SpiritShopWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);

            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(0.025f, 0.10f, 0.08f, 0.72f);
            shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();

            var rechargeSprite = LoadOptionalSkin("ui/btn_recharge_gold");
            var confirmBuySprite = LoadOptionalSkin("ui/btn_buy_primary");
            uint[] tabIds =
            {
                SpiritShopModels.TabStarterPacks,
                SpiritShopModels.TabAdvancement,
                SpiritShopModels.TabAppearanceAndConvenience,
                SpiritShopModels.TabFestival,
            };

            if (_portraitMode)
            {
                _frame = QdaoUguiFactory.CreateCenteredRect("SpiritShopFrame", _root, PortraitFrameWidth, PortraitFrameHeight);
                QdaoMaster1to1.AttachSafeFit(_frame, PortraitFrameWidth, PortraitFrameHeight);
                var pShell = QdaoWindowShellV3.MountCenteredOnFrame(
                    _frame, PortraitFrameWidth, PortraitFrameHeight, QdaoWindowShellKind.PortraitShopTreasure, PortraitFrameHeight,
                    UiText.Get(UiTextIds.UI_SPIRITSHOP_0001), Hide,
                    shellObjectName: "SpiritShopFrameBg",
                    titleObjectName: "SpiritShopTitleText",
                    closeButtonName: CloseButtonName,
                    titleFontMax: 40f, titleFontMin: 22f);

                Rect inner;
                if (pShell.Mounted)
                {
                    var m = QdaoWindowShellV3.GetMetrics(QdaoWindowShellKind.PortraitShopTreasure);
                    inner = new Rect(
                        pShell.ShellRect.x + pShell.ShellRect.width * m.ParchmentNx,
                        pShell.ShellRect.y + pShell.ShellRect.height * m.ParchmentNy,
                        pShell.ShellRect.width * m.ParchmentNw,
                        pShell.ShellRect.height * m.ParchmentNh);
                }
                else
                {
                    CreateSkinOrFallbackArt(_frame, "SpiritShopFrameBg", "ui/window_frame", "main_frame", 0f, 0f, PortraitFrameWidth, PortraitFrameHeight);
                    var fallbackClose = Button(_frame, UiText.Get(UiTextIds.COMMON_CLOSE), PortraitFrameWidth - 130f, 24f, 106f, 68f, Hide, fontSize: 26f);
                    fallbackClose.name = CloseButtonName;
                    inner = new Rect(70f, 150f, PortraitFrameWidth - 140f, PortraitFrameHeight - 230f);
                }

                float ix = inner.x + 8f;
                float iw = inner.width - 16f;
                float iy = inner.y + 8f;

                _diamondText = Text(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0002), ix, iy, iw * 0.56f, 38f, 25f, Ink);
                _diamondText.name = "SpiritShopDiamondBalance";
                QdaoUguiTheme.ApplyEmphasisTypography(_diamondText, true);
                _diamondText.enableAutoSizing = true;
                _diamondText.fontSizeMin = 18f;
                _diamondText.fontSizeMax = 25f;
                _diamondText.raycastTarget = false;

                _bindDiamondText = Text(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0003), ix, iy + 38f, iw * 0.58f, 34f, 19f, Muted);
                _bindDiamondText.name = "SpiritShopBindDiamondBalance";
                _bindDiamondText.enableAutoSizing = true;
                _bindDiamondText.fontSizeMin = 14f;
                _bindDiamondText.fontSizeMax = 19f;
                _bindDiamondText.raycastTarget = false;

                float refreshW = 104f;
                float rechargeW = 152f;
                float actionRight = ix + iw;
                var refreshBtnP = Button(_frame, UiText.Get(UiTextIds.UI_BATTLE_0456), actionRight - refreshW, iy + 6f, refreshW, 56f,
                    () => _client?.RequestInfo(force: true), fontSize: 22f);
                refreshBtnP.name = RefreshButtonName;

                _rechargeButton = rechargeSprite != null
                    ? CreateOptionalButton(_frame, RechargeButtonName, UiText.Get(UiTextIds.UI_SPIRITSHOP_0004),
                        actionRight - refreshW - 8f - rechargeW, iy + 6f, rechargeW, 56f, rechargeSprite, HandleRechargeClicked, Ink, 22f)
                    : Button(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0004),
                        actionRight - refreshW - 8f - rechargeW, iy + 6f, rechargeW, 56f, HandleRechargeClicked, primary: true, fontSize: 22f);
                _rechargeButton.name = RechargeButtonName;

                _adSupplyButton = Button(_frame, MmorpgClient.Game.RewardedAd.RewardedAdModel.EntryButtonText,
                    ix, iy + 78f, iw, 50f, () =>
                    {
                        RewardedAdUiRoot.Instance?.OpenConfirmForSlot(
                            MmorpgClient.Game.RewardedAd.RewardedAdModel.DefaultSlotId,
                            0u, string.Empty,
                            ok => { if (ok) _client?.RequestInfo(force: true); });
                    }, primary: false, fontSize: 18f);
                _adSupplyButton.name = "SpiritShopRewardedAdSupply";
                RewardedAdUiRoot.AttachVideoBadge(_adSupplyButton.transform, 24f);
                _adSupplyButton.gameObject.SetActive(false);

                float tabsY = iy + 82f;
                float tabGap = 8f;
                float tabW = Mathf.Floor((iw - tabGap * 3f) / 4f);
                for (int i = 0; i < tabIds.Length; i++)
                {
                    uint capturedTab = tabIds[i];
                    var btn = Button(_frame, SpiritShopModels.TabName(capturedTab), ix + i * (tabW + tabGap), tabsY, tabW, 64f,
                        () => SelectTab(capturedTab), key: "tab_normal", fontSize: 22f);
                    btn.name = "SpiritShopTab_" + capturedTab.ToString(CultureInfo.InvariantCulture);
                    if (capturedTab == SpiritShopModels.TabFestival) btn.gameObject.SetActive(false);
                    _tabButtons[i] = btn;
                }

                float bodyY = tabsY + 74f;
                float statusH = 54f;
                float bodyH = Mathf.Max(320f, inner.yMax - bodyY - statusH - 12f);
                QdaoWindowShellV3.CreatePaperCard(_frame, "SpiritShopContentBg", ix, bodyY, iw, bodyH, CardTint);
                _contentHost = QdaoUguiFactory.CreateRect("SpiritShopContentHost", _frame, ix + 12f, bodyY + 12f, iw - 24f, bodyH - 24f);
                _viewWidth = iw - 24f;
                _viewHeight = bodyH - 24f;

                _statusText = Text(_frame, "", ix, inner.yMax - statusH - 4f, iw, statusH, 21f, Muted);
                _statusText.name = "SpiritShopStatus";
                _statusText.enableAutoSizing = true;
                _statusText.fontSizeMin = 15f;
                _statusText.fontSizeMax = 21f;
                _statusText.raycastTarget = false;

                // 竖屏二次确认浮层（1:1 PortraitDialogCompact 母壳 + 底部拇指三键）
                _confirmOverlay = QdaoUguiFactory.CreateStretch("SpiritShopConfirmOverlay", _root, Vector4.zero);
                _confirmOverlay.gameObject.SetActive(false);
                var modalDimP = _confirmOverlay.gameObject.AddComponent<Image>();
                modalDimP.color = new Color(0.02f, 0.06f, 0.05f, 0.78f);
                modalDimP.raycastTarget = true;

                var modalFrameP = QdaoUguiFactory.CreateCenteredRect("SpiritShopConfirmFrame", _confirmOverlay, 880f, 970f);
                QdaoMaster1to1.AttachSafeFit(modalFrameP, 880f, 970f);
                var confirmShellP = QdaoWindowShellV3.MountCenteredOnFrame(
                    modalFrameP, 880f, 970f, QdaoWindowShellKind.PortraitDialogCompact, 970f,
                    UiText.Get(UiTextIds.UI_GAMEPLAY_1035), CloseConfirmModal,
                    shellObjectName: "SpiritShopConfirmBg",
                    titleObjectName: "SpiritShopConfirmTitle",
                    closeButtonName: "SpiritShopConfirmClose",
                    titleFontMax: 34f, titleFontMin: 20f);
                if (confirmShellP.Mounted)
                {
                    _confirmTitle = confirmShellP.TitleText;
                }
                else
                {
                    CreateSkinOrFallbackArt(modalFrameP, "SpiritShopConfirmBg", "ui/window_frame", "main_frame", 0f, 0f, 880f, 970f);
                    _confirmTitle = Text(modalFrameP, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), 56f, 32f, 768f, 52f, 34f, Ink, alignment: TextAlignmentOptions.Center);
                    _confirmTitle.raycastTarget = false;
                }

                float mx = 148f;
                float mw = 584f;
                _confirmBody = Text(modalFrameP, "", mx, 166f, mw, 210f, 25f, Ink, wrap: true);
                _confirmBody.raycastTarget = false;

                _confirmChoiceHost = QdaoUguiFactory.CreateRect("SpiritShopConfirmChoices", modalFrameP, mx, 386f, mw, 210f);
                _confirmChoiceHost.gameObject.SetActive(false);

                _confirmNotice = Text(modalFrameP, "", mx, 608f, mw, 92f, 22f, DangerInk, wrap: true);
                _confirmNotice.raycastTarget = false;

                var cancelBtnP = Button(modalFrameP, UiText.Get(UiTextIds.COMMON_CANCEL), mx, 718f, 174f, 84f, CloseConfirmModal, fontSize: 25f);
                cancelBtnP.name = ConfirmCancelButtonName;

                Action confirmRechargeClickP = () =>
                {
                    CloseConfirmModal();
                    HandleRechargeClicked();
                };
                _confirmRechargeButton = rechargeSprite != null
                    ? CreateOptionalButton(modalFrameP, ConfirmRechargeButtonName, UiText.Get(UiTextIds.UI_SPIRITSHOP_0005), mx + 186f, 718f, 190f, 84f,
                        rechargeSprite, confirmRechargeClickP, Ink, 23f)
                    : Button(modalFrameP, UiText.Get(UiTextIds.UI_SPIRITSHOP_0005), mx + 186f, 718f, 190f, 84f, confirmRechargeClickP, fontSize: 23f);
                _confirmRechargeButton.name = ConfirmRechargeButtonName;

                _confirmBuyButton = confirmBuySprite != null
                    ? CreateOptionalButton(modalFrameP, ConfirmBuyButtonName, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), mx + 388f, 718f, 196f, 84f,
                        confirmBuySprite, ExecuteConfirmBuy, Cream, 25f)
                    : Button(modalFrameP, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), mx + 388f, 718f, 196f, 84f, ExecuteConfirmBuy, primary: true, fontSize: 25f);
                _confirmBuyButton.name = ConfirmBuyButtonName;
                return;
            }

            _viewWidth = ContentWidth - 36f;
            _viewHeight = ContentHeight - 36f;
            _frame = QdaoUguiFactory.CreateCenteredRect("SpiritShopFrame", _root, FrameWidth, FrameHeight);
            QdaoMaster1to1.AttachSafeFit(_frame, 2228f, 1044f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                _frame, FrameWidth, FrameHeight, QdaoWindowShellKind.ShopTreasure, 1044f,
                UiText.Get(UiTextIds.UI_SPIRITSHOP_0001), Hide,
                shellObjectName: "SpiritShopFrameBg",
                titleObjectName: "SpiritShopTitleText",
                closeButtonName: CloseButtonName,
                titleFontMax: 38f, titleFontMin: 22f);
            if (!shell.Mounted)
            {
                CreateSkinOrFallbackArt(_frame, "SpiritShopFrameBg", "ui/window_frame", "main_frame", 0f, 0f, FrameWidth, FrameHeight);
                bool hasDedicatedTitlePlate = LoadOptionalSkin("ui/title_plate") != null;
                var plaque = CreateSkinOrFallbackArt(_frame, "SpiritShopTitlePlaque", "ui/title_plate", "title_plate", 56f, -20f, 480f, 110f);
                var title = Text(plaque.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0001),
                    hasDedicatedTitlePlate ? 76f : 32f,
                    hasDedicatedTitlePlate ? 24f : 10f,
                    hasDedicatedTitlePlate ? 328f : 416f,
                    hasDedicatedTitlePlate ? 62f : 84f,
                    hasDedicatedTitlePlate ? 38f : 46f,
                    hasDedicatedTitlePlate ? Ink : Cream,
                    alignment: TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyEmphasisTypography(title, true);
                title.raycastTarget = false;
                var fallbackClose = Button(_frame, UiText.Get(UiTextIds.COMMON_CLOSE), 1708f, 30f, 110f, 68f, Hide, fontSize: 26f);
                fallbackClose.name = CloseButtonName;
            }

            // 双余额独立展示：严禁把绑定灵石混算成可购买额度（V-4）；统一排在居中翠玉匾下方宣纸顶栏，零重叠
            _diamondText = Text(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0002), 56f, 94f, 268f, 42f, 26f, Ink);
            _diamondText.name = "SpiritShopDiamondBalance";
            QdaoUguiTheme.ApplyEmphasisTypography(_diamondText, true);
            _diamondText.raycastTarget = false;

            _bindDiamondText = Text(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0003), 332f, 98f, 650f, 34f, 20f, Muted);
            _bindDiamondText.name = "SpiritShopBindDiamondBalance";
            _bindDiamondText.enableAutoSizing = true;
            _bindDiamondText.fontSizeMin = 15f;
            _bindDiamondText.fontSizeMax = 20f;
            _bindDiamondText.raycastTarget = false;

            _adSupplyButton = Button(_frame, MmorpgClient.Game.RewardedAd.RewardedAdModel.EntryButtonText,
                1000f, 92f, 310f, 48f, () =>
                {
                    RewardedAdUiRoot.Instance?.OpenConfirmForSlot(
                        MmorpgClient.Game.RewardedAd.RewardedAdModel.DefaultSlotId,
                        0u, string.Empty,
                        ok => { if (ok) _client?.RequestInfo(force: true); });
                }, primary: false, fontSize: 18f);
            _adSupplyButton.name = "SpiritShopRewardedAdSupply";
            RewardedAdUiRoot.AttachVideoBadge(_adSupplyButton.transform, 24f);
            _adSupplyButton.gameObject.SetActive(false);

            _rechargeButton = rechargeSprite != null
                ? CreateOptionalButton(_frame, RechargeButtonName, UiText.Get(UiTextIds.UI_SPIRITSHOP_0004), 1326f, 90f, 230f, 52f, rechargeSprite, HandleRechargeClicked, Ink, 25f)
                : Button(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0004), 1326f, 90f, 230f, 52f, HandleRechargeClicked, primary: true, fontSize: 25f);
            _rechargeButton.name = RechargeButtonName;

            var refreshBtn = Button(_frame, UiText.Get(UiTextIds.UI_BATTLE_0456), 1570f, 90f, 126f, 52f, () => _client?.RequestInfo(force: true), fontSize: 24f);
            refreshBtn.name = RefreshButtonName;

            // 顶部分页：1 首套提速 / 2 精进配套 / 3 外观便利 / 4 节庆特惠（平时无限时商品自动隐藏）
            for (int i = 0; i < tabIds.Length; i++)
            {
                uint capturedTab = tabIds[i];
                var btn = Button(_frame, SpiritShopModels.TabName(capturedTab), 56f + i * 280f, 152f, 260f, 66f,
                    () => SelectTab(capturedTab), key: "tab_normal", fontSize: 28f);
                btn.name = "SpiritShopTab_" + capturedTab.ToString(CultureInfo.InvariantCulture);
                if (capturedTab == SpiritShopModels.TabFestival) btn.gameObject.SetActive(false);
                _tabButtons[i] = btn;
            }

            CreateSkinOrFallbackArt(_frame, "SpiritShopContentBg", "ui/content_panel", "content_panel",
                ContentX, ContentY, ContentWidth, ContentHeight);
            _contentHost = QdaoUguiFactory.CreateRect("SpiritShopContentHost", _frame,
                ContentX + 18f, ContentY + 18f, ContentWidth - 36f, ContentHeight - 36f);

            _statusText = Text(_frame, "", 60f, 836f, 1740f, 60f, 25f, Muted);
            _statusText.name = "SpiritShopStatus";
            _statusText.raycastTarget = false;

            // 二次确认浮层（支持 ALL 1..4 项确认与 CHOOSE_ONE 多选一单选交互）
            _confirmOverlay = QdaoUguiFactory.CreateStretch("SpiritShopConfirmOverlay", _root, Vector4.zero);
            _confirmOverlay.gameObject.SetActive(false);
            var modalDim = _confirmOverlay.gameObject.AddComponent<Image>();
            modalDim.color = new Color(0.02f, 0.06f, 0.05f, 0.72f);
            modalDim.raycastTarget = true;

            var modalFrame = QdaoUguiFactory.CreateCenteredRect("SpiritShopConfirmFrame", _confirmOverlay, 960f, 620f);
            var confirmShell = QdaoWindowShellV3.MountCenteredOnFrame(
                modalFrame, 960f, 620f, QdaoWindowShellKind.CoreHub, 740f,
                UiText.Get(UiTextIds.UI_GAMEPLAY_1035), CloseConfirmModal,
                shellObjectName: "SpiritShopConfirmBg",
                titleObjectName: "SpiritShopConfirmTitle",
                closeButtonName: "SpiritShopConfirmClose",
                titleFontMax: 32f, titleFontMin: 20f);
            if (confirmShell.Mounted)
            {
                _confirmTitle = confirmShell.TitleText;
            }
            else
            {
                CreateSkinOrFallbackArt(modalFrame, "SpiritShopConfirmBg", "ui/window_frame", "main_frame", 0f, 0f, 960f, 620f);
                _confirmTitle = Text(modalFrame, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), 56f, 32f, 848f, 52f, 36f, Ink, alignment: TextAlignmentOptions.Center);
                _confirmTitle.raycastTarget = false;
            }

            _confirmBody = Text(modalFrame, "", 64f, 96f, 832f, 160f, 26f, Ink, wrap: true);
            _confirmBody.raycastTarget = false;

            _confirmChoiceHost = QdaoUguiFactory.CreateRect("SpiritShopConfirmChoices", modalFrame, 64f, 258f, 832f, 164f);
            _confirmChoiceHost.gameObject.SetActive(false);

            _confirmNotice = Text(modalFrame, "", 64f, 430f, 832f, 76f, 23f, DangerInk, wrap: true);
            _confirmNotice.raycastTarget = false;

            var cancelBtn = Button(modalFrame, UiText.Get(UiTextIds.COMMON_CANCEL), 64f, 518f, 230f, 74f, CloseConfirmModal, fontSize: 28f);
            cancelBtn.name = ConfirmCancelButtonName;

            Action confirmRechargeClick = () =>
            {
                CloseConfirmModal();
                HandleRechargeClicked();
            };
            _confirmRechargeButton = rechargeSprite != null
                ? CreateOptionalButton(modalFrame, ConfirmRechargeButtonName, UiText.Get(UiTextIds.UI_SPIRITSHOP_0005), 320f, 518f, 250f, 74f,
                    rechargeSprite, confirmRechargeClick, Ink, 26f)
                : Button(modalFrame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0005), 320f, 518f, 250f, 74f, confirmRechargeClick, fontSize: 26f);
            _confirmRechargeButton.name = ConfirmRechargeButtonName;

            _confirmBuyButton = confirmBuySprite != null
                ? CreateOptionalButton(modalFrame, ConfirmBuyButtonName, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), 596f, 518f, 300f, 74f,
                    confirmBuySprite, ExecuteConfirmBuy, Cream, 28f)
                : Button(modalFrame, UiText.Get(UiTextIds.UI_GAMEPLAY_1035), 596f, 518f, 300f, 74f, ExecuteConfirmBuy, primary: true, fontSize: 28f);
            _confirmBuyButton.name = ConfirmBuyButtonName;
        }

        public void SetCallbacks(Action openRechargeAction, Action openAfkPassAction)
        {
            _openRechargeAction = openRechargeAction;
            _openAfkPassAction = openAfkPassAction;
        }

        public void Bind(SpiritShopClient client)
        {
            if (_client == client) return;
            if (_client != null) _client.Changed -= HandleClientChanged;
            _client = client;
            if (_client != null) _client.Changed += HandleClientChanged;
            if (IsVisible) Render();
        }

        public void Show(uint tabId = SpiritShopModels.TabStarterPacks, uint focusGoodsId = 0)
        {
            if (_root == null) return;
            ApplySafeArea();
            if (tabId == SpiritShopModels.TabStarterPacks
                || tabId == SpiritShopModels.TabAdvancement
                || tabId == SpiritShopModels.TabAppearanceAndConvenience
                || tabId == SpiritShopModels.TabFestival)
                _activeTab = tabId;
            _focusedGoodsId = focusGoodsId;
            CloseConfirmModal();
            _root.gameObject.SetActive(true);
            _client?.RequestInfo(force: true);
            Render();
        }

        public void Hide()
        {
            if (_root == null) return;
            bool wasVisible = _root.gameObject.activeSelf;
            CloseConfirmModal();
            _root.gameObject.SetActive(false);
            if (wasVisible)
            {
                EventSystem.current?.SetSelectedGameObject(null);
                Closed?.Invoke();
            }
        }

        public void SelectTab(uint tabId)
        {
            _activeTab = tabId;
            _focusedGoodsId = 0;
            CloseConfirmModal();
            Render();
        }

        public void TickCountdown(float unscaledTime)
        {
            if (_disposed || !IsVisible || _client == null || _countdownLabels.Count == 0) return;
            if (unscaledTime - _lastCountdownTick < 1f) return;
            _lastCountdownTick = unscaledTime;
            ulong serverNow = _client.EstimatedServerNowMs;
            for (int i = 0; i < _countdownLabels.Count; i++)
            {
                var entry = _countdownLabels[i];
                if (entry.label == null) continue;
                string timePart = SpiritShopModels.FormatRemainingTime(entry.endTimeMs, serverNow);
                entry.label.text = string.IsNullOrEmpty(timePart)
                    ? entry.prefix
                    : $"{entry.prefix}  ·  {timePart}";
            }
        }

        public void Render()
        {
            if (_disposed || _root == null || !_root.gameObject.activeSelf) return;

            var info = _client?.Info;
            if (_activeTab == SpiritShopModels.TabFestival
                && info != null
                && !SpiritShopModels.HasTabGoods(info, SpiritShopModels.TabFestival))
            {
                _activeTab = SpiritShopModels.TabStarterPacks;
            }
            _diamondText.text = UiText.Format(UiTextIds.UI_SPIRITSHOP_0006,(info?.DiamondBalance ?? 0).ToString(CultureInfo.InvariantCulture));
            _bindDiamondText.text = UiText.Format(UiTextIds.UI_SPIRITSHOP_0007,(info?.BindDiamondBalance ?? 0).ToString(CultureInfo.InvariantCulture));
            if (_rechargeButton != null)
                _rechargeButton.gameObject.SetActive(MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled);
            if (_adSupplyButton != null)
            {
                var adRoot = RewardedAdUiRoot.Instance;
                _adSupplyButton.gameObject.SetActive(adRoot != null
                    && adRoot.CanShowSlot(MmorpgClient.Game.RewardedAd.RewardedAdModel.DefaultSlotId, out _));
            }

            UpdateTabVisuals(info);
            UpdateStatusLine();
            RebuildBody(info);
            RefreshConfirmModalState();
        }

        private void HandleClientChanged()
        {
            if (_disposed || _root == null || !_root.gameObject.activeSelf) return;
            Render();
        }

        private void UpdateTabVisuals(global::SpiritShopInfo info)
        {
            uint[] tabIds =
            {
                SpiritShopModels.TabStarterPacks,
                SpiritShopModels.TabAdvancement,
                SpiritShopModels.TabAppearanceAndConvenience,
                SpiritShopModels.TabFestival,
            };
            bool hasFestival = SpiritShopModels.HasTabGoods(info, SpiritShopModels.TabFestival);
            Sprite activeSprite = LoadOptionalSkin("ui/tab_active") ?? Load("tab_selected");
            Sprite normalSprite = LoadOptionalSkin("ui/tab_inactive") ?? Load("tab_normal");
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                var btn = _tabButtons[i];
                if (btn == null) continue;
                if (tabIds[i] == SpiritShopModels.TabFestival)
                {
                    btn.gameObject.SetActive(hasFestival);
                    if (!hasFestival) continue;
                }
                bool selected = tabIds[i] == _activeTab;
                var img = btn.GetComponent<Image>();
                if (img != null)
                {
                    img.sprite = selected ? activeSprite : normalSprite;
                    img.type = img.sprite != null && img.sprite.border.sqrMagnitude > 0 ? Image.Type.Sliced : Image.Type.Simple;
                }
                var lbl = btn.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null)
                {
                    lbl.color = selected ? Cream : Ink;
                    lbl.raycastTarget = false;
                }
            }
        }

        private void UpdateStatusLine()
        {
            string msg = _client?.Status ?? string.Empty;
            bool isErr = _client?.StatusIsError ?? false;
            if (string.IsNullOrEmpty(msg) && _client != null && _client.InBattle)
            {
                msg = UiText.Get(UiTextIds.UI_SPIRITSHOP_0008);
                isErr = false;
            }
            _statusText.text = msg;
            _statusText.color = isErr ? DangerInk : Muted;
        }

        private void RebuildBody(global::SpiritShopInfo info)
        {
            _countdownLabels.Clear();
            Clear(_contentHost);
            float viewW = _viewWidth;
            float viewH = _viewHeight;

            if (_client == null || !_client.IsSupported)
            {
                var msg = Text(_contentHost, SpiritShopClient.UnsupportedMessage, 40f, 120f, viewW - 80f, 100f,
                    32f, Muted, alignment: TextAlignmentOptions.Center);
                msg.raycastTarget = false;
                return;
            }
            if (info == null)
            {
                string tip = _client.InfoPending ? SpiritShopClient.InfoPendingMessage : UiText.Get(UiTextIds.UI_SPIRITSHOP_0009);
                var msg = Text(_contentHost, tip, 40f, 120f, viewW - 80f, 100f, 32f, Muted, alignment: TextAlignmentOptions.Center);
                msg.raycastTarget = false;
                return;
            }

            // 创建 ScrollRect 容器支持后续配表热更上架任意多SKU
            var viewport = QdaoUguiFactory.CreateRect("SpiritShopViewport", _contentHost, 0f, 0f, viewW, viewH);
            var maskImg = viewport.gameObject.AddComponent<Image>();
            maskImg.color = new Color(1f, 1f, 1f, 0.001f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = QdaoUguiFactory.CreateRect("SpiritShopScrollContent", viewport, 0f, 0f, viewW, viewH);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            float y = 6f;

            // 分页 1：显示首套提速终身 300 份共享组进度条
            if (_activeTab == SpiritShopModels.TabStarterPacks)
            {
                var group = FindPrimaryLimitGroup(info, SpiritShopModels.StarterLimitGroupId);
                if (group != null)
                {
                    DrawQuotaBanner(content, group, 8f, y, viewW - 16f);
                    y += 108f;
                }
            }

            // 分页 3：置顶仙途轻享卡（月卡）聚合卡片，直通现有 AfkPassUiRoot（V2.2 口径）
            if (_activeTab == SpiritShopModels.TabAppearanceAndConvenience)
            {
                DrawAfkPassAggregateCard(content, 8f, y, viewW - 16f);
                y += 126f;
                if (MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.SteamDlcEnabled)
                {
                    DrawFounderSupporterBannerCard(content, 8f, y, viewW - 16f);
                    y += 174f;
                }
            }

            var items = SpiritShopModels.CollectGoodsForTab(info, _activeTab, ResolveHighEnhanceUnlocked());
            if (items.Count == 0)
            {
                var empty = Text(content, UiText.Get(UiTextIds.UI_SPIRITSHOP_0010), 40f, y + 60f, viewW - 80f, 80f,
                    30f, Muted, alignment: TextAlignmentOptions.Center);
                empty.raycastTarget = false;
                content.sizeDelta = new Vector2(viewW, Math.Max(viewH, y + 180f));
                return;
            }

            float cardHeight = _portraitMode ? 214f : 166f;
            const float cardGap = 14f;
            for (int i = 0; i < items.Count; i++)
            {
                var g = items[i];
                var group = SpiritShopModels.FindLimitGroup(info, g.LimitGroupId);
                DrawGoodsCard(content, info, g, group, 8f, y, viewW - 16f, cardHeight);
                y += cardHeight + cardGap;
            }
            content.sizeDelta = new Vector2(viewW, Math.Max(viewH, y + 8f));
        }

        private static bool ResolveHighEnhanceUnlocked()
        {
            var features = AppBootstrap.Instance?.GameClient?.Features;
            if (features == null || (features.Equipment == null && features.CharacterBag == null && features.EquipmentMaterialReward == null))
                return true;
            return MmorpgClient.UI.Ugui.Gameplay.EquipBagModel.IsHighEnhanceUnlocked(
                features.Equipment, features.CharacterBag, features.EquipmentMaterialReward);
        }

        private static global::SpiritShopLimitGroupView FindPrimaryLimitGroup(global::SpiritShopInfo info, uint preferredGroupId)
        {
            var found = SpiritShopModels.FindLimitGroup(info, preferredGroupId);
            if (found != null) return found;
            return info?.LimitGroups != null && info.LimitGroups.Count > 0 ? info.LimitGroups[0] : null;
        }

        private void DrawQuotaBanner(RectTransform parent, global::SpiritShopLimitGroupView group, float x, float y, float w)
        {
            var banner = QdaoUguiFactory.CreateImage("SpiritShopQuotaBanner", parent, x, y, w, 92f, null);
            banner.color = new Color(0.92f, 0.88f, 0.77f, 0.9f);
            banner.raycastTarget = false;

            uint rem = SpiritShopModels.RemainingGroupQuota(group);
            string cycle = group.ResetKind == 1 ? UiText.Get(UiTextIds.GAME_SPIRITSHOP_0051) : UiText.Get(UiTextIds.GAME_SPIRITSHOP_0052);
            var title = Text(banner.transform,
                UiText.Format(UiTextIds.UI_SPIRITSHOP_0011,group.Name,cycle,group.UsedWeight,group.MaxWeight,rem),
                20f, 10f, w - 40f, 34f, 24f, Ink);
            title.raycastTarget = false;

            float barX = 20f, barY = 52f, barW = w - 40f, barH = 24f;
            Sprite barBg = LoadOptionalSkin("ui/quota_bar_bg");
            var bgImg = QdaoUguiFactory.CreateImage("QuotaBarBg", banner.transform, barX, barY, barW, barH, barBg);
            if (barBg != null && barBg.border.sqrMagnitude > 0f) bgImg.type = Image.Type.Sliced;
            else if (barBg == null) bgImg.color = new Color(0.78f, 0.74f, 0.64f, 1f);
            bgImg.raycastTarget = false;

            float ratio = group.MaxWeight > 0 ? Mathf.Clamp01((float)group.UsedWeight / group.MaxWeight) : 0f;
            if (ratio > 0.001f)
            {
                Sprite barFill = LoadOptionalSkin("ui/quota_bar_fill");
                var fillImg = QdaoUguiFactory.CreateImage("QuotaBarFill", banner.transform, barX + 2f, barY + 2f,
                    Math.Max(32f, (barW - 4f) * ratio), barH - 4f, barFill);
                if (barFill != null && barFill.border.sqrMagnitude > 0f) fillImg.type = Image.Type.Sliced;
                else if (barFill == null) fillImg.color = new Color(0.20f, 0.56f, 0.42f, 1f);
                fillImg.raycastTarget = false;
            }
        }

        private void DrawAfkPassAggregateCard(RectTransform parent, float x, float y, float w)
        {
            Sprite customBg = LoadOptionalSkin("ui/card_bg_featured");
            Sprite bgSprite = customBg ?? Load("pet_card_normal");
            var card = QdaoUguiFactory.CreateImage("SpiritShopAfkPassBanner", parent, x, y, w, 112f, bgSprite);
            card.color = customBg != null ? Color.white : FocusTint;
            if (bgSprite != null && bgSprite.border.sqrMagnitude > 0f) card.type = Image.Type.Sliced;
            card.raycastTarget = false;

            var nameTxt = Text(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0012), 24f, 14f, w - 340f, 40f, 28f, Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(nameTxt, true);
            nameTxt.raycastTarget = false;

            var descTxt = Text(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0013),
                24f, 58f, w - 340f, 42f, 22f, Muted);
            descTxt.raycastTarget = false;

            var openBtn = Button(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0014), w - 286f, 22f, 260f, 68f, HandleOpenAfkPassClicked,
                primary: true, enabled: true, fontSize: 25f);
            openBtn.name = AfkPassCardButtonName;
        }

        private void DrawFounderSupporterBannerCard(RectTransform parent, float x, float y, float w)
        {
            const float h = 160f;
            Sprite bannerBg = AppearanceUiArt.LoadFounderSupporterBanner();
            Sprite bgSprite = bannerBg ?? LoadOptionalSkin("ui/card_bg_featured") ?? Load("pet_card_normal");
            var card = QdaoUguiFactory.CreateImage("SpiritShopFounderSupporterBanner", parent, x, y, w, h, bgSprite);
            card.color = bannerBg != null ? Color.white : FocusTint;
            card.preserveAspect = false;
            if (bannerBg == null && bgSprite != null && bgSprite.border.sqrMagnitude > 0f) card.type = Image.Type.Sliced;
            card.raycastTarget = false;

            float textX = bannerBg != null ? w * 0.14f : 24f;
            float textW = bannerBg != null ? w * 0.45f : w - 340f;
            var nameTxt = Text(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0015), textX, 34f, textW, 40f, 27f, Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(nameTxt, true);
            nameTxt.raycastTarget = false;

            var descTxt = Text(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0016),
                textX, 78f, textW, 48f, 21f, Muted, wrap: true);
            descTxt.raycastTarget = false;

            var previewBtn = Button(card.transform, UiText.Get(UiTextIds.UI_SPIRITSHOP_0017), w - 286f, 46f, 250f, 68f, () =>
            {
                Hide();
                AppearanceUiRoot.Instance?.ShowPanel();
            }, primary: false, enabled: true, fontSize: 23f);
            previewBtn.name = "SpiritShopFounderPreviewBtn";
        }

        private void DrawGoodsCard(
            RectTransform parent,
            global::SpiritShopInfo info,
            global::SpiritShopGoodsView goods,
            global::SpiritShopLimitGroupView group,
            float x,
            float y,
            float w,
            float h)
        {
            bool focused = goods.GoodsId == _focusedGoodsId;
            bool featured = focused || goods.TabId == SpiritShopModels.TabFestival;
            Sprite customBg = LoadOptionalSkin(featured ? "ui/card_bg_featured" : "ui/card_bg_normal");
            Sprite bgSprite = customBg ?? Load("pet_card_normal");
            var card = QdaoUguiFactory.CreateImage("SpiritShopCard_" + goods.GoodsId.ToString(CultureInfo.InvariantCulture),
                parent, x, y, w, h, bgSprite);
            card.color = customBg != null ? Color.white : (featured ? FocusTint : CardTint);
            if (bgSprite != null && bgSprite.border.sqrMagnitude > 0f) card.type = Image.Type.Sliced;
            card.raycastTarget = false;

            var iconSprite = ResolveGoodsIcon(goods);
            if (_portraitMode)
            {
                var iconImgP = QdaoUguiFactory.CreateImage("Icon", card.transform, 14f, 16f, 92f, 92f, iconSprite);
                iconImgP.preserveAspect = true;
                iconImgP.raycastTarget = false;

                float pTextX = 118f;
                float pTextW = Mathf.Max(220f, w - pTextX - 14f);
                string pDisplayName = string.IsNullOrWhiteSpace(goods.Name) ? UiText.Format(UiTextIds.UI_SPIRITSHOP_0018, goods.GoodsId) : goods.Name;
                if (!string.IsNullOrWhiteSpace(goods.BadgeText))
                    pDisplayName += $"  [{goods.BadgeText}]";
                else if (focused)
                    pDisplayName += UiText.Get(UiTextIds.UI_SPIRITSHOP_0019);
                string pDiscountTag = SpiritShopModels.ComputeDiscountLabel(goods.UnitPrice, goods.OriginalPrice);
                // 角标里已写着同样的折扣就不再重复（按算出的折扣文字判，不按「折」字判：英文没有这个字，商品名里也可能有）。
                if (!string.IsNullOrEmpty(pDiscountTag) && !pDisplayName.Contains(pDiscountTag, StringComparison.Ordinal))
                    pDisplayName += $"  [{pDiscountTag}]";

                var pTitle = Text(card.transform, pDisplayName, pTextX, 10f, pTextW, 34f, 23f, featured ? GoldAccent : Ink);
                QdaoUguiTheme.ApplyEmphasisTypography(pTitle, true);
                pTitle.enableAutoSizing = true;
                pTitle.fontSizeMin = 17f;
                pTitle.fontSizeMax = 23f;
                pTitle.raycastTarget = false;

                uint pQty = GetSelectedCount(goods, group);
                string pItemsLine = SpiritShopModels.FormatItemsSummary(goods, pQty);
                var pItemsTxt = Text(card.transform, pItemsLine, pTextX, 46f, pTextW, 44f, 18f, Ink, wrap: true);
                pItemsTxt.raycastTarget = false;

                string pLimitStr = SpiritShopModels.LimitLabel(goods, group);
                string pTimeStr = goods.EndTimeMs > 0
                    ? SpiritShopModels.FormatRemainingTime(goods.EndTimeMs, _client?.EstimatedServerNowMs ?? 0)
                    : string.Empty;
                string pMetaLine = string.IsNullOrEmpty(pTimeStr) ? pLimitStr : $"{pLimitStr}  ·  {pTimeStr}";
                var pLimitTxt = Text(card.transform, pMetaLine, pTextX, 94f, pTextW, 28f, 17f, goods.EndTimeMs > 0 ? DangerInk : Muted);
                pLimitTxt.raycastTarget = false;
                if (goods.EndTimeMs > 0) _countdownLabels.Add((pLimitTxt, pLimitStr, goods.EndTimeMs));

                uint pMaxBuy = SpiritShopModels.MaxBuyableCount(goods, group);
                bool pInBattle = _client?.InBattle ?? false;
                bool pBlockedQuota = pMaxBuy == 0;
                bool pBusy = _client != null && _client.BuyPending;

                float actionRowY = 136f;
                if (!pBlockedQuota && pMaxBuy > 1)
                {
                    var minusP = Button(card.transform, "-", 14f, actionRowY + 4f, 52f, 56f, () => StepCount(goods, group, -1),
                        enabled: pQty > 1 && !pBusy, fontSize: 26f);
                    minusP.name = "SpiritShopMinus_" + goods.GoodsId;
                    var countLblP = Text(card.transform, pQty.ToString(CultureInfo.InvariantCulture), 70f, actionRowY + 4f, 52f, 56f,
                        24f, Ink, alignment: TextAlignmentOptions.Center);
                    countLblP.raycastTarget = false;
                    var plusP = Button(card.transform, "+", 126f, actionRowY + 4f, 52f, 56f, () => StepCount(goods, group, 1),
                        enabled: pQty < pMaxBuy && !pBusy, fontSize: 26f);
                    plusP.name = "SpiritShopPlus_" + goods.GoodsId;
                }

                ulong pTotalCost = goods.UnitPrice * Math.Max(1u, pQty);
                string pPriceStr = $"{pTotalCost.ToString(CultureInfo.InvariantCulture)} {SpiritShopModels.CurrencyName(goods.CurrencyType)}";
                float priceX = (!pBlockedQuota && pMaxBuy > 1) ? 186f : 18f;
                float buyW = 190f;
                float priceW = Mathf.Max(140f, w - buyW - priceX - 24f);
                var priceLblP = Text(card.transform, pPriceStr, priceX, actionRowY + 12f, priceW, 40f, 22f, GoldAccent,
                    alignment: TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyEmphasisTypography(priceLblP, true);
                priceLblP.raycastTarget = false;

                var pBlock = SpiritShopModels.EvaluateBuy(goods, group, Math.Max(1u, pQty), _client?.Ready ?? false, pInBattle,
                    _client?.EstimatedServerNowMs ?? 0);
                bool pCanOpenConfirm = pBlock == SpiritShopBuyBlock.None && !pBusy && !(_client?.RequiresReconnect ?? false);
                string pBtnText = pBusy && _client.BuyingGoodsId == goods.GoodsId ? UiText.Get(UiTextIds.UI_GAMEPLAY_1036)
                    : pBlock == SpiritShopBuyBlock.SaleEnded ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125)
                    : pBlock == SpiritShopBuyBlock.GroupLimitReached || pBlock == SpiritShopBuyBlock.LimitReached ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0021)
                    : pBlock == SpiritShopBuyBlock.InBattle ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0022)
                    : SpiritShopModels.IsChooseOne(goods) ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0023)
                    : UiText.Get(UiTextIds.UI_GAMEPLAY_1034);

                Sprite pBuyBg = LoadOptionalSkin("ui/btn_buy_primary");
                var buyBtnP = pBuyBg != null
                    ? CreateOptionalButton(card.transform, "SpiritShopBuy_" + goods.GoodsId, pBtnText,
                        w - buyW - 14f, actionRowY, buyW, 64f, pBuyBg, () => OpenConfirmModal(goods, Math.Max(1u, pQty)), Cream, 24f, pCanOpenConfirm)
                    : Button(card.transform, pBtnText, w - buyW - 14f, actionRowY, buyW, 64f,
                        () => OpenConfirmModal(goods, Math.Max(1u, pQty)), primary: true, enabled: pCanOpenConfirm, fontSize: 24f);
                buyBtnP.name = "SpiritShopBuy_" + goods.GoodsId.ToString(CultureInfo.InvariantCulture);
                return;
            }

            var iconImg = QdaoUguiFactory.CreateImage("Icon", card.transform, 20f, 27f, 112f, 112f, iconSprite);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            float textX = 152f;
            float textW = w - 620f;
            string displayName = string.IsNullOrWhiteSpace(goods.Name) ? UiText.Format(UiTextIds.UI_SPIRITSHOP_0018,goods.GoodsId) : goods.Name;
            if (!string.IsNullOrWhiteSpace(goods.BadgeText))
                displayName += $"  [{goods.BadgeText}]";
            else if (focused)
                displayName += UiText.Get(UiTextIds.UI_SPIRITSHOP_0019);
            string discountTag = SpiritShopModels.ComputeDiscountLabel(goods.UnitPrice, goods.OriginalPrice);
            if (!string.IsNullOrEmpty(discountTag) && !displayName.Contains(discountTag, StringComparison.Ordinal))
                displayName += $"  [{discountTag}]";

            var title = Text(card.transform, displayName, textX, 12f, textW, 38f, 28f, featured ? GoldAccent : Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(title, true);
            title.raycastTarget = false;

            uint qty = GetSelectedCount(goods, group);
            bool denseItems = (goods.Items != null && goods.Items.Count >= 3) || SpiritShopModels.IsChooseOne(goods);
            string itemsLine = SpiritShopModels.FormatItemsSummary(goods, qty);
            var itemsTxt = Text(card.transform, itemsLine, textX, 50f, textW, denseItems ? 48f : 34f,
                denseItems ? 20f : 23f, Ink, wrap: denseItems);
            itemsTxt.raycastTarget = false;

            string desc = string.IsNullOrWhiteSpace(goods.Description) ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0020) : goods.Description;
            var descTxt = Text(card.transform, desc, textX, denseItems ? 100f : 92f, textW, denseItems ? 26f : 32f,
                denseItems ? 18f : 20f, Muted);
            descTxt.raycastTarget = false;

            string limitStr = SpiritShopModels.LimitLabel(goods, group);
            string timeStr = goods.EndTimeMs > 0
                ? SpiritShopModels.FormatRemainingTime(goods.EndTimeMs, _client?.EstimatedServerNowMs ?? 0)
                : string.Empty;
            string metaLine = string.IsNullOrEmpty(timeStr) ? limitStr : $"{limitStr}  ·  {timeStr}";
            var limitTxt = Text(card.transform, metaLine, textX, denseItems ? 130f : 126f, textW, 28f,
                denseItems ? 19f : 20f, goods.EndTimeMs > 0 ? DangerInk : Muted);
            limitTxt.raycastTarget = false;
            if (goods.EndTimeMs > 0)
            {
                _countdownLabels.Add((limitTxt, limitStr, goods.EndTimeMs));
            }

            uint maxBuy = SpiritShopModels.MaxBuyableCount(goods, group);
            bool inBattle = _client?.InBattle ?? false;
            bool blockedQuota = maxBuy == 0;
            bool busy = _client != null && _client.BuyPending;

            // 多份步进器（不限购或单次允许 > 1 时显示 - / qty / +）
            if (!blockedQuota && maxBuy > 1)
            {
                var minus = Button(card.transform, "-", w - 456f, 52f, 56f, 58f, () => StepCount(goods, group, -1),
                    enabled: qty > 1 && !busy, fontSize: 28f);
                minus.name = "SpiritShopMinus_" + goods.GoodsId;

                var countLbl = Text(card.transform, qty.ToString(CultureInfo.InvariantCulture), w - 394f, 52f, 64f, 58f,
                    28f, Ink, alignment: TextAlignmentOptions.Center);
                countLbl.raycastTarget = false;

                var plus = Button(card.transform, "+", w - 324f, 52f, 56f, 58f, () => StepCount(goods, group, 1),
                    enabled: qty < maxBuy && !busy, fontSize: 28f);
                plus.name = "SpiritShopPlus_" + goods.GoodsId;
            }

            ulong totalCost = goods.UnitPrice * Math.Max(1u, qty);
            string priceStr = goods.OriginalPrice > goods.UnitPrice
                ? $"<size=19><color=#7A7265><s>{(goods.OriginalPrice * Math.Max(1u, qty)).ToString(CultureInfo.InvariantCulture)}</s></color></size>  {totalCost.ToString(CultureInfo.InvariantCulture)} {SpiritShopModels.CurrencyName(goods.CurrencyType)}"
                : $"{totalCost.ToString(CultureInfo.InvariantCulture)} {SpiritShopModels.CurrencyName(goods.CurrencyType)}";
            var priceLbl = Text(card.transform, priceStr, w - 274f, 18f, 260f, 34f, 24f, GoldAccent,
                alignment: TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(priceLbl, true);
            priceLbl.richText = true; // 原价划线靠标签；文字只有数字和币种名
            priceLbl.raycastTarget = false;

            var block = SpiritShopModels.EvaluateBuy(goods, group, Math.Max(1u, qty), _client?.Ready ?? false, inBattle,
                _client?.EstimatedServerNowMs ?? 0);
            bool canOpenConfirm = block == SpiritShopBuyBlock.None && !busy && !(_client?.RequiresReconnect ?? false);
            string btnText = busy && _client.BuyingGoodsId == goods.GoodsId ? UiText.Get(UiTextIds.UI_GAMEPLAY_1036)
                : block == SpiritShopBuyBlock.SaleEnded ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0125)
                : block == SpiritShopBuyBlock.GroupLimitReached || block == SpiritShopBuyBlock.LimitReached ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0021)
                : block == SpiritShopBuyBlock.InBattle ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0022)
                : SpiritShopModels.IsChooseOne(goods) ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0023)
                : UiText.Get(UiTextIds.UI_GAMEPLAY_1034);

            Sprite buyBg = LoadOptionalSkin("ui/btn_buy_primary");
            var buyBtn = buyBg != null
                ? CreateOptionalButton(card.transform, "SpiritShopBuy_" + goods.GoodsId, btnText,
                    w - 252f, 64f, 224f, 76f, buyBg, () => OpenConfirmModal(goods, Math.Max(1u, qty)), Cream, 28f, canOpenConfirm)
                : Button(card.transform, btnText, w - 252f, 64f, 224f, 76f,
                    () => OpenConfirmModal(goods, Math.Max(1u, qty)), primary: true, enabled: canOpenConfirm, fontSize: 28f);
            buyBtn.name = "SpiritShopBuy_" + goods.GoodsId.ToString(CultureInfo.InvariantCulture);
        }

        private uint GetSelectedCount(global::SpiritShopGoodsView goods, global::SpiritShopLimitGroupView group)
        {
            uint maxBuy = SpiritShopModels.MaxBuyableCount(goods, group);
            if (maxBuy == 0) return 1;
            if (_selectedCounts.TryGetValue(goods.GoodsId, out uint stored))
            {
                uint clamped = Math.Min(Math.Max(1u, stored), maxBuy);
                _selectedCounts[goods.GoodsId] = clamped;
                return clamped;
            }
            return 1;
        }

        private void StepCount(global::SpiritShopGoodsView goods, global::SpiritShopLimitGroupView group, int delta)
        {
            uint maxBuy = Math.Max(1u, SpiritShopModels.MaxBuyableCount(goods, group));
            uint current = GetSelectedCount(goods, group);
            long next = (long)current + delta;
            uint clamped = (uint)Math.Max(1L, Math.Min(next, maxBuy));
            _selectedCounts[goods.GoodsId] = clamped;
            Render();
        }

        private void OpenConfirmModal(global::SpiritShopGoodsView goods, uint count)
        {
            if (goods == null || _confirmOverlay == null) return;
            var quote = SpiritShopPurchaseQuote.Of(goods, 0u);
            if (!quote.IsValid) return;

            _confirmGoodsId = goods.GoodsId;
            _confirmCount = count;
            _confirmChosenIndex = 0u;
            _confirmQuote = quote;
            _confirmOverlay.gameObject.SetActive(true);
            RefreshConfirmModalState();
        }

        private void CloseConfirmModal()
        {
            _confirmGoodsId = 0;
            _confirmCount = 0;
            _confirmChosenIndex = 0;
            _confirmQuote = default;
            if (_confirmChoiceHost != null)
            {
                Clear(_confirmChoiceHost);
                _confirmChoiceHost.gameObject.SetActive(false);
            }
            if (_confirmOverlay != null) _confirmOverlay.gameObject.SetActive(false);
        }

        private void SelectConfirmChoice(global::SpiritShopGoodsView goods, uint index)
        {
            if (goods == null || !SpiritShopModels.IsChooseOne(goods)) return;
            var nextQuote = SpiritShopPurchaseQuote.Of(goods, index);
            if (!nextQuote.IsValid) return;
            _confirmChosenIndex = index;
            _confirmQuote = nextQuote;
            RefreshConfirmModalState();
        }

        private void RefreshConfirmModalState()
        {
            if (_confirmOverlay == null || !_confirmOverlay.gameObject.activeSelf) return;
            var goods = _client?.FindGoods(_confirmGoodsId);
            if (goods == null)
            {
                CloseConfirmModal();
                return;
            }
            bool chooseOne = SpiritShopModels.IsChooseOne(goods);
            if (chooseOne && _confirmChosenIndex >= (uint)goods.Items.Count)
            {
                _confirmChosenIndex = 0u;
            }
            ulong totalCost = goods.UnitPrice * _confirmCount;
            string currencyName = SpiritShopModels.CurrencyName(goods.CurrencyType);
            string itemsSummary = chooseOne
                ? SpiritShopModels.FormatItemsSummary(goods, _confirmCount, (int)_confirmChosenIndex)
                : SpiritShopModels.FormatItemsSummary(goods, _confirmCount);
            ulong balance = goods.CurrencyType == SpiritShopModels.CurrencyDiamond ? (_client?.DiamondBalance ?? 0) : 0;
            bool shortBalance = goods.CurrencyType == SpiritShopModels.CurrencyDiamond && balance < totalCost;

            string priceSummary = goods.OriginalPrice > goods.UnitPrice
                ? UiText.Format(UiTextIds.UI_SPIRITSHOP_0024,totalCost.ToString(CultureInfo.InvariantCulture),currencyName,(goods.OriginalPrice * _confirmCount).ToString(CultureInfo.InvariantCulture),balance.ToString(CultureInfo.InvariantCulture))
                : UiText.Format(UiTextIds.UI_SPIRITSHOP_0025,totalCost.ToString(CultureInfo.InvariantCulture),currencyName,balance.ToString(CultureInfo.InvariantCulture));

            _confirmTitle.text = chooseOne ? UiText.Format(UiTextIds.UI_SPIRITSHOP_0026,goods.Name) : UiText.Format(UiTextIds.UI_SPIRITSHOP_0027,goods.Name);
            _confirmBody.richText = true; // 原价划线靠标签；文字只来自本地表和数字
            _confirmBody.text =
                UiText.Format(UiTextIds.UI_SPIRITSHOP_0028,_confirmCount) +
                (chooseOne ? UiText.Format(UiTextIds.UI_SPIRITSHOP_0029,itemsSummary) : UiText.Format(UiTextIds.UI_SPIRITSHOP_0030,itemsSummary)) +
                UiText.Format(UiTextIds.UI_SPIRITSHOP_0031,priceSummary);

            if (_confirmChoiceHost != null)
            {
                Clear(_confirmChoiceHost);
                // 商品卡只放得下一行说明，竖屏卡不放说明，所以付款前在这里给全文；四选一的位置留给选项
                bool showDescription = !chooseOne && !string.IsNullOrWhiteSpace(goods.Description);
                _confirmChoiceHost.gameObject.SetActive(chooseOne || showDescription);
                Vector2 area = _confirmChoiceHost.sizeDelta;
                if (showDescription)
                    Text(_confirmChoiceHost, goods.Description, 0f, 0f, area.x, area.y, 22f, Muted, wrap: true);
                if (chooseOne)
                {
                    float choiceWidth = (area.x - 16f) * 0.5f;
                    var hint = Text(_confirmChoiceHost, UiText.Get(UiTextIds.UI_SPIRITSHOP_0032), 0f, 0f, area.x, 26f, 21f, Muted);
                    hint.raycastTarget = false;
                    Sprite activeSprite = LoadOptionalSkin("ui/tab_active") ?? Load("tab_selected");
                    Sprite normalSprite = LoadOptionalSkin("ui/tab_inactive") ?? Load("tab_normal");
                    for (int i = 0; i < goods.Items.Count; i++)
                    {
                        uint capturedIdx = (uint)i;
                        bool selected = capturedIdx == _confirmChosenIndex;
                        int col = i % 2;
                        int row = i / 2;
                        string label = (selected ? "✓ " : "") + SpiritShopModels.FormatSingleItem(goods.Items[i], _confirmCount);
                        var choiceBtn = CreateOptionalButton(
                            _confirmChoiceHost,
                            "SpiritShopChoice_" + capturedIdx.ToString(CultureInfo.InvariantCulture),
                            label,
                            col * (choiceWidth + 16f),
                            30f + row * 68f,
                            choiceWidth,
                            58f,
                            selected ? activeSprite : normalSprite,
                            () => SelectConfirmChoice(goods, capturedIdx),
                            selected ? Cream : Ink,
                            21f,
                            enabled: !(_client?.BuyPending ?? false));
                        choiceBtn.name = "SpiritShopChoice_" + capturedIdx.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }

            _confirmNotice.text = shortBalance
                ? UiText.Get(UiTextIds.UI_SPIRITSHOP_0033)
                : UiText.Get(UiTextIds.UI_SPIRITSHOP_0034);

            if (_confirmRechargeButton != null)
                _confirmRechargeButton.gameObject.SetActive(shortBalance && MmorpgClient.Game.RewardedAd.ClientDistributionPolicy.Current.IapEnabled);
            if (_confirmBuyButton != null)
                _confirmBuyButton.interactable = !(_client?.BuyPending ?? false);
        }

        private void ExecuteConfirmBuy()
        {
            if (_client == null || !_confirmQuote.IsValid || _confirmCount == 0) return;
            var quote = _confirmQuote;
            uint count = _confirmCount;
            CloseConfirmModal();
            _client.BuyGoods(quote, count);
        }

        private void HandleRechargeClicked()
        {
            Hide();
            _openRechargeAction?.Invoke();
        }

        private void HandleOpenAfkPassClicked()
        {
            Hide();
            _openAfkPassAction?.Invoke();
        }

        private Sprite ResolveGoodsIcon(global::SpiritShopGoodsView goods)
        {
            if (goods != null && !string.IsNullOrWhiteSpace(goods.IconKey) && !goods.IconKey.Contains(".."))
            {
                var custom = LoadOptionalSkin("icons/" + goods.IconKey) ?? LoadOptionalSkin(goods.IconKey)
                    ?? QdaoUguiTheme.LoadSprite(goods.IconKey);
                if (custom != null) return custom;
            }
            if (goods != null && goods.TabId == SpiritShopModels.TabFestival)
            {
                var festivalFallback = SpiritShopModels.IsChooseOne(goods)
                    ? (LoadOptionalSkin("pack_festival_choice") ?? SeasonEconomyUiArt.LoadCraftIcon("item_celestial_ink"))
                    : (LoadOptionalSkin("pack_festival_bundle") ?? LoadOptionalSkin("pack_starter_300"));
                if (festivalFallback != null) return festivalFallback;
            }
            uint firstItemId = goods?.Items != null && goods.Items.Count > 0 ? goods.Items[0].ItemConfigId : 0u;
            if (firstItemId == SpiritShopModels.ItemStarGuaranteeCharm)
            {
                var charm = SeasonEconomyUiArt.LoadCraftIcon("item_star_guarantee_charm");
                if (charm != null) return charm;
            }
            if (firstItemId == SpiritShopModels.ItemCelestialInk)
            {
                var ink = SeasonEconomyUiArt.LoadCraftIcon("item_celestial_ink");
                if (ink != null) return ink;
            }
            if (firstItemId == SpiritShopModels.ItemAppearanceCard)
            {
                var card = QdaoUguiTheme.LoadSprite("UI/Ugui/AppearanceV1/item_appearance_card")
                    ?? QdaoUguiTheme.LoadSprite("UI/Ugui/AppearanceChronicleV2/item_appearance_card")
                    ?? QdaoUguiTheme.LoadSprite("UI/Icons/item_appearance_card");
                if (card != null) return card;
            }
            if (firstItemId == SpiritShopModels.ItemRenameCard)
            {
                var rename = QdaoUguiTheme.LoadSprite("UI/Icons/item_rename_card");
                if (rename != null) return rename;
            }
            if (firstItemId == SpiritShopModels.ItemPetMorphCard)
            {
                var morph = QdaoUguiTheme.LoadSprite("UI/Ugui/WardrobeCosmetics/item_pet_morph_charm");
                if (morph != null) return morph;
            }
            if (firstItemId == SpiritShopModels.ItemSkillVfxCard)
            {
                var vfx = QdaoUguiTheme.LoadSprite("UI/Ugui/WardrobeCosmetics/item_skill_vfx_scroll");
                if (vfx != null) return vfx;
            }
            if (firstItemId == SpiritShopModels.ItemShowcaseVoucher)
            {
                var voucher = AppearanceUiArt.LoadShowcaseVoucherIcon();
                if (voucher != null) return voucher;
            }
            return Load("icon_scroll");
        }

        private static Sprite LoadOptionalSkin(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return null;
            return Resources.Load<Sprite>(SkinRoot + relativePath.TrimStart('/'));
        }

        private static Image CreateSkinOrFallbackArt(RectTransform parent, string name, string skinRelPath,
            string fallbackGameplayKey, float x, float y, float w, float h)
        {
            Sprite sprite = LoadOptionalSkin(skinRelPath) ?? Load(fallbackGameplayKey);
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite);
            img.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
            img.raycastTarget = false;
            return img;
        }

        private static Button CreateOptionalButton(UnityEngine.Transform parent, string name, string label,
            float x, float y, float w, float h, Sprite bg, Action click, Color ink, float fontSize, bool enabled = true)
        {
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, bg, out var image);
            if (bg != null && bg.border.sqrMagnitude > 0f) image.type = Image.Type.Sliced;
            btn.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            btn.interactable = enabled;
            if (click != null) btn.onClick.AddListener(() => click());
            var txt = Text(btn.transform, label, 16f, 0f, w - 32f, h, fontSize, ink, alignment: TextAlignmentOptions.Center);
            txt.raycastTarget = false;
            return btn;
        }

        private void ApplySafeArea()
        {
            if (_frame == null || Screen.width <= 0 || Screen.height <= 0) return;
            if (_portraitMode)
            {
                _frame.GetComponent<QdaoMaster1to1Fit>()?.Fit(force: true);
                return;
            }
            var safe = Screen.safeArea;
            float topPadL = Mathf.Clamp((Screen.height - (safe.y + safe.height)) / Screen.height * 1080f, 0f, 60f);
            _frame.anchoredPosition = new Vector2(0f, -topPadL * 0.5f);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Bind(null);
            Closed = null;
            if (_root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root.gameObject);
                else UnityEngine.Object.DestroyImmediate(_root.gameObject);
            }
        }
    }
}
