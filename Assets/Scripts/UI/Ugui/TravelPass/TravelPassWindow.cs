using System;
using System.Globalization;
using MmorpgClient.Game.RewardedAd;
using MmorpgClient.Game.TravelPass;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.TravelPass
{
    /// <summary>
    /// 青云游历手记可交互 uGUI 窗口（零强制、零日常签到、先玩后买、解锁永不过期）。
    /// 优先加载 Assets/Resources/UI/Ugui/TravelPassV1/ 专属皮肤切片，缺省无缝回落至 GameplayUiArt。
    /// </summary>
    public sealed class TravelPassWindow : IDisposable
    {
        public const string SkinRoot = "UI/Ugui/TravelPassV1/";
        public const string CloseButtonName = "TravelPassClose";
        public const string RefreshButtonName = "TravelPassRefresh";
        public const string ClaimAllButtonName = "TravelPassClaimAll";
        public const string UnlockButtonName = "TravelPassUnlockPremium";
        public const string ConfirmUnlockButtonName = "TravelPassConfirmUnlock";
        public const string ConfirmCancelButtonName = "TravelPassConfirmCancel";
        public const string ConfirmRechargeButtonName = "TravelPassConfirmRecharge";

        private const float FrameWidth = 1860f;
        private const float FrameHeight = 960f;
        private const float BannerY = 152f;
        private const float BannerHeight = 144f;
        private const float ProgressTrackX = 20f;
        private const float ProgressTrackY = 102f;
        private const float ProgressTrackWidth = 1128f;
        private const float ProgressFillMaxWidth = 1124f;
        private const float ProgressFillMinWidth = 24f;
        private const float ContentX = 56f;
        private const float ContentY = 306f;
        private const float ContentWidth = FrameWidth - 112f;
        private const float ContentHeight = 568f;
        private const float RowMarginX = 22f;
        private const float RowWidth = ContentWidth - RowMarginX * 2f; // 1704px，与 tier_row_*.png 像素对齐
        private const float RowColFreeX = 328f;                         // tier_row_*.png 左侧竖线位置
        private const float RowColPremiumX = 1016f;                     // tier_row_*.png 右侧竖线位置

        private static readonly Color DangerInk = QdaoUguiTheme.Html("#A94735");
        private static readonly Color JadeAccent = QdaoUguiTheme.Html("#1F6B52");
        private static readonly Color GoldAccent = QdaoUguiTheme.Html("#9A6B22");
        private static readonly Color ReachedTint = new Color(0.96f, 0.94f, 0.85f, 0.96f);
        private static readonly Color LockedTint = new Color(0.92f, 0.90f, 0.84f, 0.88f);
        private static readonly Color PremiumTint = new Color(0.99f, 0.95f, 0.84f, 0.98f);

        private readonly RectTransform _root, _frame, _contentHost, _confirmOverlay, _progressFill;
        private readonly Image _bannerBg;
        private readonly TMP_Text _titleText, _diamondText, _bindDiamondText, _progressText, _statusText;
        private readonly TMP_Text _confirmTitle, _confirmBody, _confirmNotice;
        private readonly Button _claimAllButton, _unlockButton, _giftButton, _selectActiveButton, _confirmUnlockButton, _confirmRechargeButton;
        private readonly TMP_Text _claimAllLabel, _unlockLabel, _selectActiveLabel;

        private TravelPassClient _client;
        private Action _openRechargeAction;
        private TravelPassUnlockQuote _confirmQuote;
        private bool _disposed;

        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public event Action Closed;

        public TravelPassWindow(UnityEngine.Transform parent, Action openRechargeAction = null)
        {
            _openRechargeAction = openRechargeAction;

            _root = QdaoUguiFactory.CreateStretch("TravelPassWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);

            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = new Color(0.025f, 0.10f, 0.08f, 0.72f);
            shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();

            _frame = QdaoUguiFactory.CreateCenteredRect("TravelPassFrame", _root, FrameWidth, FrameHeight);
            QdaoMaster1to1.AttachSafeFit(_frame, 2228f, 1044f);
            var shell = QdaoWindowShellV3.MountCenteredOnFrame(
                _frame, FrameWidth, FrameHeight, QdaoWindowShellKind.ShopTreasure, 1044f,
                UiText.Get(UiTextIds.UI_TRAVELPASS_0001), Hide,
                shellObjectName: "TravelPassFrameBg",
                titleObjectName: "TravelPassTitleText",
                closeButtonName: CloseButtonName,
                titleFontMax: 36f, titleFontMin: 20f,
                verticalOffset: -8f);
            if (shell.Mounted)
            {
                _titleText = shell.TitleText;
            }
            else
            {
                CreateSkinOrFallbackArt(_frame, "TravelPassFrameBg", "window_frame", "main_frame", 0f, 0f, FrameWidth, FrameHeight);
                bool hasDedicatedTitlePlate = LoadOptionalSkin("title_plate") != null;
                var plaque = CreateSkinOrFallbackArt(_frame, "TravelPassTitlePlaque", "title_plate", "title_plate", 90f, 20f, 520f, 110f);
                _titleText = Text(plaque.transform, UiText.Get(UiTextIds.UI_TRAVELPASS_0001),
                    hasDedicatedTitlePlate ? 86f : 76f,
                    hasDedicatedTitlePlate ? 28f : 14f,
                    hasDedicatedTitlePlate ? 348f : 368f,
                    hasDedicatedTitlePlate ? 58f : 68f,
                    32f,
                    hasDedicatedTitlePlate ? Ink : Cream,
                    alignment: TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyEmphasisTypography(_titleText, true);
                _titleText.raycastTarget = false;
                var fallbackClose = Button(_frame, UiText.Get(UiTextIds.COMMON_CLOSE), 1692f, 42f, 110f, 66f, Hide, fontSize: 25f);
                fallbackClose.name = CloseButtonName;
            }

            // 双余额独立展示：严禁把绑定灵石混算成可解锁额度；排在居中翠玉匾下方宣纸顶栏
            _diamondText = Text(_frame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0002), 56f, 100f, 300f, 40f, 26f, Ink);
            _diamondText.name = "TravelPassDiamondBalance";
            QdaoUguiTheme.ApplyEmphasisTypography(_diamondText, true);
            _diamondText.raycastTarget = false;

            _bindDiamondText = Text(_frame, UiText.Get(UiTextIds.UI_TRAVELPASS_0002), 368f, 104f, 780f, 34f, 20f, Muted);
            _bindDiamondText.name = "TravelPassBindDiamondBalance";
            _bindDiamondText.enableAutoSizing = true;
            _bindDiamondText.fontSizeMin = 15f;
            _bindDiamondText.fontSizeMax = 20f;
            _bindDiamondText.raycastTarget = false;

            var refreshBtn = Button(_frame, UiText.Get(UiTextIds.UI_BATTLE_0456), 1676f, 96f, 128f, 48f, () => _client?.RequestState(force: true), fontSize: 24f);
            refreshBtn.name = RefreshButtonName;

            // 承诺条与游历进度条（严格对齐 travel_pass_banner.png 左右分栏线 x=1150）
            var bannerBg = QdaoUguiFactory.CreateImage("TravelPassBanner", _frame, ContentX, BannerY, ContentWidth, BannerHeight,
                LoadOptionalSkin("travel_pass_banner"));
            bannerBg.type = bannerBg.sprite != null && bannerBg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            bannerBg.pixelsPerUnitMultiplier = 1f;
            if (bannerBg.sprite == null) bannerBg.color = new Color(0.93f, 0.89f, 0.79f, 0.94f);
            bannerBg.raycastTarget = false;
            _bannerBg = bannerBg;

            _selectActiveButton = Button(bannerBg.transform, UiText.Get(UiTextIds.UI_TRAVELPASS_0003), 968f, 12f, 180f, 44f,
                () =>
                {
                    var cur = _client?.State;
                    if (cur != null && cur.PassId != 0u) _client.SelectActivePass(cur.PassId);
                }, primary: false, fontSize: 20f);
            _selectActiveButton.name = "TravelPassSelectActive";
            _selectActiveLabel = _selectActiveButton.GetComponentInChildren<TMP_Text>(true);
            _selectActiveButton.gameObject.SetActive(false);

            var promise = Text(bannerBg.transform,
                UiText.Get(UiTextIds.UI_TRAVELPASS_0004),
                ProgressTrackX, 16f, 1120f, 34f, 19f, JadeAccent);
            QdaoUguiTheme.ApplyEmphasisTypography(promise, true);
            promise.raycastTarget = false;

            _progressText = Text(bannerBg.transform, UiText.Get(UiTextIds.UI_TRAVELPASS_0005),
                ProgressTrackX, 58f, 1120f, 36f, 23f, Ink);
            _progressText.name = "TravelPassProgressLabel";
            _progressText.raycastTarget = false;

            var trackBg = QdaoUguiFactory.CreateImage("TravelPassProgressTrack", bannerBg.transform, ProgressTrackX, ProgressTrackY,
                ProgressTrackWidth, 28f, LoadOptionalSkin("progress_track"));
            trackBg.type = trackBg.sprite != null && trackBg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            trackBg.pixelsPerUnitMultiplier = 1f;
            if (trackBg.sprite == null) trackBg.color = new Color(0.76f, 0.72f, 0.62f, 1f);
            trackBg.raycastTarget = false;

            var fillImg = QdaoUguiFactory.CreateImage("TravelPassProgressFill", bannerBg.transform, ProgressTrackX + 2f, ProgressTrackY + 2f,
                0f, 24f, LoadOptionalSkin("progress_fill"));
            fillImg.type = fillImg.sprite != null && fillImg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            fillImg.pixelsPerUnitMultiplier = 1f;
            if (fillImg.sprite == null) fillImg.color = JadeAccent;
            fillImg.raycastTarget = false;
            fillImg.gameObject.SetActive(false);
            _progressFill = fillImg.rectTransform;

            _claimAllButton = Button(bannerBg.transform, UiText.Get(UiTextIds.UI_MAIL_0010), 1172f, 41f, 232f, 66f,
                HandleClaimAllClicked, primary: false, fontSize: 24f);
            _claimAllButton.name = ClaimAllButtonName;
            _claimAllLabel = _claimAllButton.GetComponentInChildren<TMP_Text>(true);
            if (_claimAllLabel != null) { _claimAllLabel.enableAutoSizing = true; _claimAllLabel.fontSizeMin = 15f; _claimAllLabel.fontSizeMax = 24f; }

            _unlockButton = Button(bannerBg.transform, UiText.Get(UiTextIds.UI_TRAVELPASS_0006), 1416f, 41f, 248f, 66f,
                OpenUnlockConfirmModal, primary: true, fontSize: 21f);
            _unlockButton.name = UnlockButtonName;
            _unlockLabel = _unlockButton.GetComponentInChildren<TMP_Text>(true);
            if (_unlockLabel != null) { _unlockLabel.enableAutoSizing = true; _unlockLabel.fontSizeMin = 14f; _unlockLabel.fontSizeMax = 21f; }

            _giftButton = Button(bannerBg.transform, UiText.Get(UiTextIds.UI_GAMEPLAY_0051), 1676f, 41f, 64f, 66f,
                HandleGiftTravelPassClicked, primary: false, fontSize: 18f);
            _giftButton.name = "TravelPassGiftFriend";
            var giftSprite = AppearanceUiArt.LoadFriendGiftIcon();
            if (giftSprite != null)
            {
                var giftIcon = QdaoUguiFactory.CreateImage("GiftIcon", _giftButton.transform, 14f, 4f, 36f, 36f, giftSprite);
                giftIcon.preserveAspect = true;
                giftIcon.raycastTarget = false;
                var giftLbl = _giftButton.GetComponentInChildren<TMP_Text>(true);
                if (giftLbl != null)
                {
                    giftLbl.rectTransform.anchoredPosition = new Vector2(0f, -18f);
                    giftLbl.fontSize = 15f;
                }
            }

            CreateSkinOrFallbackArt(_frame, "TravelPassContentBg", "content_panel", "content_panel",
                ContentX, ContentY, ContentWidth, ContentHeight);
            _contentHost = QdaoUguiFactory.CreateRect("TravelPassContentHost", _frame,
                ContentX + RowMarginX, ContentY + 18f, RowWidth, ContentHeight - 36f);

            _statusText = Text(_frame, "", 60f, 880f, 1740f, 36f, 22f, Muted);
            _statusText.name = "TravelPassStatus";
            _statusText.raycastTarget = false;

            // 典藏解锁二次确认浮层
            _confirmOverlay = QdaoUguiFactory.CreateStretch("TravelPassUnlockConfirmOverlay", _root, Vector4.zero);
            _confirmOverlay.gameObject.SetActive(false);
            var modalDim = _confirmOverlay.gameObject.AddComponent<Image>();
            modalDim.color = new Color(0.02f, 0.06f, 0.05f, 0.72f);
            modalDim.raycastTarget = true;

            var modalFrame = QdaoUguiFactory.CreateCenteredRect("TravelPassConfirmFrame", _confirmOverlay, 980f, 560f);
            var confirmShell = QdaoWindowShellV3.MountCenteredOnFrame(
                modalFrame, 980f, 560f, QdaoWindowShellKind.CoreHub, 680f,
                UiText.Get(UiTextIds.UI_TRAVELPASS_0007), CloseConfirmModal,
                shellObjectName: "TravelPassConfirmBg",
                titleObjectName: "TravelPassConfirmTitle",
                closeButtonName: "TravelPassConfirmClose",
                titleFontMax: 30f, titleFontMin: 18f,
                verticalOffset: -8f);
            if (confirmShell.Mounted)
            {
                _confirmTitle = confirmShell.TitleText;
            }
            else
            {
                Art(modalFrame, "main_frame", 0f, 0f, 980f, 560f);
                _confirmTitle = Text(modalFrame, UiText.Get(UiTextIds.UI_TRAVELPASS_0007), 56f, 34f, 868f, 52f, 36f, Ink, alignment: TextAlignmentOptions.Center);
                _confirmTitle.raycastTarget = false;
            }

            _confirmBody = Text(modalFrame, "", 64f, 108f, 852f, 206f, 26f, Ink, wrap: true);
            _confirmBody.raycastTarget = false;

            _confirmNotice = Text(modalFrame, "", 64f, 326f, 852f, 86f, 23f, DangerInk, wrap: true);
            _confirmNotice.raycastTarget = false;

            var cancelBtn = Button(modalFrame, UiText.Get(UiTextIds.UI_TRAVELPASS_0008), 64f, 442f, 240f, 74f, CloseConfirmModal, fontSize: 26f);
            cancelBtn.name = ConfirmCancelButtonName;

            _confirmRechargeButton = Button(modalFrame, UiText.Get(UiTextIds.UI_SPIRITSHOP_0005), 332f, 442f, 240f, 74f, () =>
            {
                CloseConfirmModal();
                HandleRechargeClicked();
            }, fontSize: 26f);
            _confirmRechargeButton.name = ConfirmRechargeButtonName;

            _confirmUnlockButton = Button(modalFrame, UiText.Get(UiTextIds.UI_TRAVELPASS_0009), 600f, 442f, 316f, 74f, ExecuteConfirmUnlock, primary: true, fontSize: 27f);
            _confirmUnlockButton.name = ConfirmUnlockButtonName;
        }

        public void SetRechargeCallback(Action openRechargeAction) => _openRechargeAction = openRechargeAction;

        public void Bind(TravelPassClient client)
        {
            if (_client == client) return;
            if (_client != null) _client.Changed -= HandleClientChanged;
            _client = client;
            if (_client != null) _client.Changed += HandleClientChanged;
            if (IsVisible) Render();
        }

        public void Show()
        {
            if (_root == null) return;
            ApplySafeArea();
            CloseConfirmModal();
            _root.gameObject.SetActive(true);
            _client?.RequestState(force: true);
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

        public void Render()
        {
            if (_disposed || _root == null || !_root.gameObject.activeSelf) return;

            var snap = _client?.State;
            _titleText.text = !string.IsNullOrWhiteSpace(snap?.Name) ? snap.Name : UiText.Get(UiTextIds.UI_TRAVELPASS_0001);
            if (_bannerBg != null)
            {
                Sprite bannerSprite = AppearanceUiArt.LoadTravelPassBanner(snap?.PassId ?? 0u, snap?.BannerAssetKey)
                    ?? LoadOptionalSkin("travel_pass_banner");
                _bannerBg.sprite = bannerSprite;
                _bannerBg.type = bannerSprite != null && bannerSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                _bannerBg.color = bannerSprite != null ? Color.white : new Color(0.93f, 0.89f, 0.79f, 0.94f);
            }
            if (_selectActiveButton != null)
            {
                bool showBookshelfSwitch = snap != null && snap.Available && snap.Bookshelf.Count > 1 && (_client?.SupportsSelectActive ?? false);
                bool isActiveBook = snap != null && snap.ActivePassId == snap.PassId;
                _selectActiveButton.gameObject.SetActive(showBookshelfSwitch);
                if (showBookshelfSwitch)
                {
                    if (_selectActiveLabel != null)
                        _selectActiveLabel.text = isActiveBook ? UiText.Get(UiTextIds.UI_TRAVELPASS_0010) : UiText.Get(UiTextIds.UI_TRAVELPASS_0003);
                    _selectActiveButton.interactable = !isActiveBook && snap.OpenForProgress && !(_client?.AnyWritePending ?? false);
                }
            }
            _diamondText.text = UiText.Format(UiTextIds.UI_SPIRITSHOP_0006,(snap?.DiamondBalance ?? 0).ToString(CultureInfo.InvariantCulture));
            _bindDiamondText.text = UiText.Format(UiTextIds.UI_TRAVELPASS_0011,(snap?.BindDiamondBalance ?? 0).ToString(CultureInfo.InvariantCulture));

            uint pts = snap?.ProgressPoints ?? 0u;
            uint maxPts = snap != null && snap.MaxPoints > 0 ? snap.MaxPoints : 300u;
            uint pvePts = snap != null && snap.PveWinPoints > 0 ? snap.PveWinPoints : 20u;
            uint hardPts = snap != null && snap.HardOrPvpWinPoints > 0 ? snap.HardOrPvpWinPoints : 30u;
            uint qualPts = snap != null && snap.PvpQualifiedOtherPoints > 0 ? snap.PvpQualifiedOtherPoints : 15u;
            _progressText.text = UiText.Format(UiTextIds.UI_TRAVELPASS_0012,pts,maxPts,pvePts,hardPts,qualPts);

            float ratio = maxPts > 0 ? Mathf.Clamp01((float)pts / maxPts) : 0f;
            float fillW = ProgressFillMaxWidth * ratio;
            bool showFill = pts > 0u && fillW > 0.001f;
            _progressFill.gameObject.SetActive(showFill);
            _progressFill.sizeDelta = new Vector2(showFill ? Math.Max(ProgressFillMinWidth, fillW) : 0f, 24f);

            uint claimable = TravelPassModels.TotalClaimable(snap);
            bool busy = _client?.AnyWritePending ?? false;
            bool inBattle = _client?.InBattle ?? false;

            if (_claimAllLabel != null)
                _claimAllLabel.text = claimable > 0 ? UiText.Format(UiTextIds.UI_TRAVELPASS_0013,claimable) : UiText.Get(UiTextIds.UI_TRAVELPASS_0014);
            _claimAllButton.interactable = snap != null && snap.Available && claimable > 0 && !busy && !inBattle;

            var distPolicy = ClientDistributionPolicy.Current;
            bool showIap = distPolicy.IapEnabled;
            _unlockButton.gameObject.SetActive(showIap || (snap != null && snap.PremiumUnlocked));
            if (snap != null && snap.PremiumUnlocked)
            {
                if (_unlockLabel != null) _unlockLabel.text = UiText.Get(UiTextIds.UI_TRAVELPASS_0015);
                _unlockButton.interactable = false;
            }
            else if (showIap)
            {
                ulong price = snap != null && snap.PremiumPrice > 0 ? snap.PremiumPrice : 180UL;
                if (_unlockLabel != null) _unlockLabel.text = UiText.Format(UiTextIds.UI_TRAVELPASS_0016,price);
                _unlockButton.interactable = snap != null && snap.Available && snap.OpenForUnlock && !busy && !inBattle;
            }
            if (_giftButton != null)
            {
                // 赠礼价由服务端给，0 = 这一期现在不能送。
                bool showGift = (AppearanceUiRoot.Instance?.CosmeticGiftAvailable ?? false) && snap != null && snap.PremiumGiftPriceDiamond != 0;
                _giftButton.gameObject.SetActive(showGift);
                _giftButton.interactable = showGift && !busy && !inBattle;
            }

            UpdateStatusLine();
            RebuildBody(snap);
            RefreshConfirmModalState();
        }

        private void HandleClientChanged()
        {
            if (_disposed || _root == null || !_root.gameObject.activeSelf) return;
            Render();
        }

        private void UpdateStatusLine()
        {
            string msg = _client?.Status ?? string.Empty;
            bool isErr = _client?.StatusIsError ?? false;
            if (string.IsNullOrEmpty(msg) && _client != null && _client.InBattle)
            {
                msg = UiText.Get(UiTextIds.UI_TRAVELPASS_0017);
                isErr = false;
            }
            _statusText.text = msg;
            _statusText.color = isErr ? DangerInk : Muted;
        }

        private void RebuildBody(global::TravelPassSnapshot snap)
        {
            Clear(_contentHost);
            float viewW = RowWidth;
            float viewH = ContentHeight - 36f;

            if (_client == null || !_client.IsSupported)
            {
                Text(_contentHost, TravelPassClient.UnsupportedMessage, 40f, 120f, viewW - 80f, 90f,
                    30f, Muted, alignment: TextAlignmentOptions.Center).raycastTarget = false;
                return;
            }
            if (snap == null)
            {
                string tip = _client.StatePending ? TravelPassClient.StatePendingMessage : UiText.Get(UiTextIds.UI_TRAVELPASS_0018);
                Text(_contentHost, tip, 40f, 120f, viewW - 80f, 90f,
                    30f, Muted, alignment: TextAlignmentOptions.Center).raycastTarget = false;
                return;
            }
            if (!snap.Available)
            {
                string reason = string.IsNullOrWhiteSpace(snap.UnavailableReason) ? UiText.Get(UiTextIds.UI_TRAVELPASS_0019) : UiText.ResolveServerText(snap.UnavailableReason);
                Text(_contentHost, reason, 40f, 120f, viewW - 80f, 90f,
                    30f, Muted, alignment: TextAlignmentOptions.Center).raycastTarget = false;
                return;
            }

            float headerY = 0f;
            if (snap.Bookshelf.Count > 1)
            {
                DrawBookshelfBar(_contentHost, snap, 0f, 0f, viewW, 54f, _client.AnyWritePending);
                headerY = 60f;
            }

            // 顶部表头（三列坐标严格对齐 tier_row_*.png 竖线 x=328、x=1016）
            var header = QdaoUguiFactory.CreateRect("TravelPassHeaderRow", _contentHost, 0f, headerY, viewW, 38f);
            Text(header, UiText.Get(UiTextIds.UI_TRAVELPASS_0020), 20f, 2f, RowColFreeX - 36f, 34f, 24f, Ink, alignment: TextAlignmentOptions.Center).raycastTarget = false;
            Text(header, UiText.Get(UiTextIds.UI_TRAVELPASS_0021), RowColFreeX + 20f, 2f, RowColPremiumX - RowColFreeX - 40f, 34f, 24f, JadeAccent).raycastTarget = false;
            Text(header, UiText.Get(UiTextIds.UI_TRAVELPASS_0022), RowColPremiumX + 20f, 2f, viewW - RowColPremiumX - 36f, 34f, 23f, GoldAccent).raycastTarget = false;

            float scrollTop = headerY + 42f;
            float cosmeticBarH = snap.UnlockedCosmeticKeys.Count > 0 ? 74f : 0f;
            float scrollH = viewH - scrollTop - cosmeticBarH;

            var viewport = QdaoUguiFactory.CreateRect("TravelPassViewport", _contentHost, 0f, scrollTop, viewW, scrollH);
            var maskImg = viewport.gameObject.AddComponent<Image>();
            maskImg.color = new Color(1f, 1f, 1f, 0.001f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = QdaoUguiFactory.CreateRect("TravelPassScrollContent", viewport, 0f, 0f, viewW, scrollH);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            const float rowH = 92f;
            const float rowGap = 8f;
            float y = 2f;
            bool busy = _client.AnyWritePending;
            bool inBattle = _client.InBattle;

            for (int i = 0; i < snap.Tiers.Count; ++i)
            {
                var tier = snap.Tiers[i];
                DrawTierRow(content, snap, tier, 0f, y, viewW, rowH, busy, inBattle);
                y += rowH + rowGap;
            }
            content.sizeDelta = new Vector2(viewW, Math.Max(scrollH, y + 4f));

            // 底部纪念外显佩戴栏（头像框/称谓，零战力纯外显，随时切换或卸下）
            if (cosmeticBarH > 0f)
            {
                DrawCosmeticBar(_contentHost, snap, 0f, scrollTop + scrollH + 8f, viewW, cosmeticBarH - 8f, busy, inBattle);
            }
        }

        private void DrawBookshelfBar(RectTransform parent, global::TravelPassSnapshot snap, float x, float y, float w, float h, bool busy)
        {
            var bar = QdaoUguiFactory.CreateRect("TravelPassBookshelfBar", parent, x, y, w, h);
            int count = snap.Bookshelf.Count;
            float gap = 10f;
            float tabW = Math.Min(276f, (w - gap * Math.Max(0, count - 1)) / Math.Max(1, count));
            float cursorX = 0f;
            for (int i = 0; i < count; ++i)
            {
                var book = snap.Bookshelf[i];
                bool viewing = book.PassId == snap.PassId;
                string shortName = !string.IsNullOrWhiteSpace(book.Name) ? book.Name : UiText.Format(UiTextIds.UI_TRAVELPASS_0023,book.PassId);
                int dotIdx = shortName.IndexOf('·');
                if (dotIdx > 0) shortName = shortName.Substring(0, dotIdx).Trim();
                string prefix = book.IsActive ? "★" : "";
                string claimTag = book.ClaimableCount > 0 ? $" +{book.ClaimableCount}" : "";
                string label = $"{prefix}{shortName} {book.ProgressPoints}/{book.MaxPoints}{claimTag}";
                uint capturedPassId = book.PassId;
                var tabBtn = Button(bar, label, cursorX, 4f, tabW, h - 8f,
                    () => _client?.RequestState(force: true, passId: capturedPassId),
                    primary: viewing, enabled: !busy, fontSize: 19f);
                tabBtn.name = $"TravelPassBookshelfTab_{book.PassId}";
                cursorX += tabW + gap;
            }
        }

        private void DrawTierRow(
            RectTransform parent,
            global::TravelPassSnapshot snap,
            global::TravelPassTierView tier,
            float x,
            float y,
            float w,
            float h,
            bool busy,
            bool inBattle)
        {
            var rowBg = QdaoUguiFactory.CreateImage("TravelPassTier_" + tier.TierIndex, parent, x, y, w, h,
                LoadOptionalSkin(tier.Reached ? "tier_row_reached" : "tier_row_locked"));
            bool hasRowArt = rowBg.sprite != null;
            rowBg.type = hasRowArt && rowBg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            rowBg.pixelsPerUnitMultiplier = 1f;
            if (!hasRowArt) rowBg.color = tier.Reached ? ReachedTint : LockedTint;
            rowBg.raycastTarget = false;

            // 左栏（0..328）：档位与所需点数
            string tierBadge = UiText.Format(UiTextIds.UI_TRAVELPASS_0024,tier.TierIndex,tier.RequiredPoints);
            var badgeTxt = Text(rowBg.transform, tierBadge, 20f, 10f, RowColFreeX - 36f, h - 20f, 24f,
                tier.Reached ? JadeAccent : Muted, alignment: TextAlignmentOptions.Center, wrap: true);
            QdaoUguiTheme.ApplyEmphasisTypography(badgeTxt, tier.Reached);
            badgeTxt.raycastTarget = false;

            // 中栏（328..1016）：免费轨（使用切片原图时不再叠加实心遮挡底框，保留原图竖线与纸面质感）
            float freeInnerX = RowColFreeX + 20f;
            float freeInnerW = RowColPremiumX - RowColFreeX - 40f;
            UnityEngine.Transform freeHost = rowBg.transform;
            float freeTextX = freeInnerX;
            float freeBtnX = RowColPremiumX - 164f;
            if (!hasRowArt)
            {
                var freeBox = QdaoUguiFactory.CreateImage("FreeBox_" + tier.TierIndex, rowBg.transform, RowColFreeX + 8f, 8f, RowColPremiumX - RowColFreeX - 16f, h - 16f, null);
                freeBox.color = new Color(1f, 0.99f, 0.95f, 0.85f);
                freeBox.raycastTarget = false;
                freeHost = freeBox.transform;
                freeTextX = 12f;
                freeBtnX = (RowColPremiumX - RowColFreeX - 16f) - 156f;
            }

            float freeTextWidth = freeInnerW - 162f;
            if (!string.IsNullOrWhiteSpace(tier.FreeItemIconKey))
            {
                ItemIcon(freeHost, tier.FreeItemIconKey, freeTextX, hasRowArt ? 18f : 10f, 56f);
                freeTextX += 66f;
                freeTextWidth -= 66f;
            }
            string freeSummary = TravelPassModels.FormatTrackReward(
                tier.FreeItemId, tier.FreeItemCount, tier.FreeItemName, tier.FreeGold,
                tier.FreeCosmeticKey, tier.FreeCosmeticName);
            Text(freeHost, freeSummary, freeTextX, hasRowArt ? 14f : 8f, freeTextWidth, h - 28f, 22f, Ink, wrap: true).raycastTarget = false;

            uint capturedTier = tier.TierIndex;
            string freeBtnLabel = tier.FreeClaimed ? UiText.Get(UiTextIds.UI_CORELOOP_0292) : tier.FreeCanClaim ? UiText.Get(UiTextIds.UI_TRAVELPASS_0025) : UiText.Get(UiTextIds.UI_CORELOOP_0293);
            var freeBtn = Button(freeHost, freeBtnLabel, freeBtnX, hasRowArt ? 22f : 14f, 144f, 48f,
                () => _client?.ClaimReward(capturedTier, false),
                primary: tier.FreeCanClaim, enabled: tier.FreeCanClaim && !busy && !inBattle, fontSize: 22f);
            freeBtn.name = $"ClaimFreeTier_{tier.TierIndex}";

            // 右栏（1016..1704）：典藏轨（典藏首档等含纪念头像框时直接展示真实切图预览）
            float premInnerX = RowColPremiumX + 20f;
            float premInnerW = w - RowColPremiumX - 40f;
            UnityEngine.Transform premHost = rowBg.transform;
            float premTextX = premInnerX;
            float premBtnX = w - 164f;
            if (!hasRowArt)
            {
                var premBox = QdaoUguiFactory.CreateImage("PremiumBox_" + tier.TierIndex, rowBg.transform, RowColPremiumX + 8f, 8f, w - RowColPremiumX - 16f, h - 16f, null);
                premBox.color = snap.PremiumUnlocked ? PremiumTint : new Color(0.95f, 0.91f, 0.82f, 0.72f);
                premBox.raycastTarget = false;
                premHost = premBox.transform;
                premTextX = 12f;
                premBtnX = (w - RowColPremiumX - 16f) - 156f;
            }

            float premTextWidth = premInnerW - 162f;
            Sprite premCosmeticSprite = LoadOptionalSkin(tier.PremiumCosmeticKey);
            if (premCosmeticSprite != null)
            {
                var cosIcon = QdaoUguiFactory.CreateImage("PremiumCosmeticIcon_" + tier.TierIndex, premHost,
                    premTextX, hasRowArt ? 12f : 4f, 68f, 68f, premCosmeticSprite, false);
                cosIcon.preserveAspect = true;
                premTextX += 80f;
                premTextWidth -= 80f;
            }
            else if (!string.IsNullOrWhiteSpace(tier.PremiumItemIconKey))
            {
                ItemIcon(premHost, tier.PremiumItemIconKey, premTextX, hasRowArt ? 18f : 10f, 56f);
                premTextX += 66f;
                premTextWidth -= 66f;
            }

            string premSummary = TravelPassModels.FormatTrackReward(
                tier.PremiumItemId, tier.PremiumItemCount, tier.PremiumItemName, tier.PremiumGold,
                tier.PremiumCosmeticKey, tier.PremiumCosmeticName);
            Text(premHost, premSummary, premTextX, hasRowArt ? 14f : 8f, premTextWidth, h - 28f, 22f, Ink, wrap: true).raycastTarget = false;

            string premBtnLabel = tier.PremiumClaimed ? UiText.Get(UiTextIds.UI_CORELOOP_0292)
                : tier.PremiumCanClaim ? UiText.Get(UiTextIds.UI_TRAVELPASS_0025)
                : !snap.PremiumUnlocked ? (tier.Reached ? UiText.Get(UiTextIds.UI_TRAVELPASS_0026) : UiText.Get(UiTextIds.UI_TRAVELPASS_0027))
                : UiText.Get(UiTextIds.UI_CORELOOP_0293);
            var premBtn = Button(premHost, premBtnLabel, premBtnX, hasRowArt ? 22f : 14f, 144f, 48f,
                () => _client?.ClaimReward(capturedTier, true),
                primary: tier.PremiumCanClaim, enabled: tier.PremiumCanClaim && !busy && !inBattle, fontSize: 21f);
            premBtn.name = $"ClaimPremiumTier_{tier.TierIndex}";
        }

        private void DrawCosmeticBar(
            RectTransform parent,
            global::TravelPassSnapshot snap,
            float x,
            float y,
            float w,
            float h,
            bool busy,
            bool inBattle)
        {
            var bar = QdaoUguiFactory.CreateImage("TravelPassCosmeticBar", parent, x, y, w, h, null);
            bar.color = new Color(0.91f, 0.88f, 0.79f, 0.92f);
            bar.raycastTarget = false;

            Text(bar.transform, UiText.Get(UiTextIds.UI_TRAVELPASS_0028), 18f, 14f, 380f, 38f, 22f, JadeAccent).raycastTarget = false;

            float cursorX = 406f;
            for (int i = 0; i < snap.UnlockedCosmeticKeys.Count; ++i)
            {
                string key = snap.UnlockedCosmeticKeys[i];
                uint slot = TravelPassModels.SlotOfCosmetic(key);
                if (slot == 0u) continue;
                bool equipped = (slot == TravelPassModels.CosmeticSlotFrame && string.Equals(snap.EquippedFrameKey, key, StringComparison.Ordinal))
                    || (slot == TravelPassModels.CosmeticSlotTitle && string.Equals(snap.EquippedTitleKey, key, StringComparison.Ordinal));
                string displayName = TravelPassModels.ResolveCosmeticName(snap, key);
                string btnText = equipped ? UiText.Format(UiTextIds.UI_TRAVELPASS_0029,displayName) : UiText.Format(UiTextIds.UI_TRAVELPASS_0030,displayName);
                Sprite cosSprite = LoadOptionalSkin(key);
                float iconOffset = cosSprite != null ? 54f : 0f;
                float btnW = Math.Min(360f, Math.Max(220f, btnText.Length * 22f + 36f));
                if (cursorX + iconOffset + btnW > w - 16f) break;

                if (cosSprite != null)
                {
                    var preview = QdaoUguiFactory.CreateImage("CosmeticPreview_" + key, bar.transform, cursorX, 10f, 46f, 46f, cosSprite, false);
                    preview.preserveAspect = true;
                    cursorX += iconOffset;
                }

                uint capturedSlot = slot;
                string nextKey = equipped ? string.Empty : key;
                var btn = Button(bar.transform, btnText, cursorX, 10f, btnW, 46f,
                    () => _client?.EquipCosmetic(capturedSlot, nextKey),
                    primary: equipped, enabled: !busy && !inBattle, fontSize: 20f);
                btn.name = "EquipCosmetic_" + key;
                cursorX += btnW + 14f;
            }
        }

        private void HandleClaimAllClicked() => _client?.ClaimReward(0u, false);

        private void OpenUnlockConfirmModal()
        {
            if (_client == null || _client.State == null) return;
            _confirmQuote = _client.CurrentUnlockQuote();
            if (!_confirmQuote.IsValid) return;
            _confirmOverlay.gameObject.SetActive(true);
            RefreshConfirmModalState();
        }

        private void CloseConfirmModal()
        {
            _confirmQuote = default;
            if (_confirmOverlay != null) _confirmOverlay.gameObject.SetActive(false);
        }

        private void RefreshConfirmModalState()
        {
            if (_confirmOverlay == null || !_confirmOverlay.gameObject.activeSelf) return;
            var snap = _client?.State;
            if (snap == null || !snap.Available || snap.PremiumUnlocked)
            {
                CloseConfirmModal();
                return;
            }

            ulong price = snap.PremiumPrice;
            ulong diamond = snap.DiamondBalance;
            bool shortBalance = diamond < price;
            uint retro = snap.RetroactivePremiumCount;

            _confirmTitle.text = UiText.Format(UiTextIds.UI_TRAVELPASS_0031,snap.Name);
            _confirmBody.text =
                UiText.Format(UiTextIds.UI_TRAVELPASS_0032,price.ToString(CultureInfo.InvariantCulture),price / 10,diamond.ToString(CultureInfo.InvariantCulture)) +
                UiText.Format(UiTextIds.UI_TRAVELPASS_0033,snap.ProgressPoints,snap.MaxPoints,retro) +
                UiText.Get(UiTextIds.UI_TRAVELPASS_0034);

            _confirmNotice.text = shortBalance
                ? UiText.Get(UiTextIds.UI_TRAVELPASS_0035)
                : UiText.Get(UiTextIds.UI_TRAVELPASS_0036);

            if (_confirmRechargeButton != null)
                _confirmRechargeButton.gameObject.SetActive(shortBalance);
            if (_confirmUnlockButton != null)
                _confirmUnlockButton.interactable = !(_client?.AnyWritePending ?? false);
        }

        private void ExecuteConfirmUnlock()
        {
            if (_client == null || !_confirmQuote.IsValid) return;
            var quote = _confirmQuote;
            CloseConfirmModal();
            _client.UnlockPremium(quote);
        }

        private void HandleGiftTravelPassClicked()
        {
            var snap = _client?.State;
            if (snap == null || snap.PremiumGiftPriceDiamond == 0) return;
            string name = !string.IsNullOrWhiteSpace(snap.Name) ? snap.Name : UiText.Format(UiTextIds.UI_TRAVELPASS_0037,snap.PassId);
            AppearanceUiRoot.Instance?.OpenCosmeticGiftModal(
                global::CosmeticGiftTargetKind.CosmeticGiftTargetTravelPass,
                snap.PassId,
                string.Empty,
                UiText.Format(UiTextIds.UI_TRAVELPASS_0038,name),
                snap.PremiumGiftPriceDiamond);
        }

        private void HandleRechargeClicked()
        {
            Hide();
            _openRechargeAction?.Invoke();
        }

        private static Sprite LoadOptionalSkin(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return null;
            if (string.Equals(relativePath, "frame_lightcard_season_s1", StringComparison.Ordinal))
                return Resources.Load<Sprite>("UI/Ugui/AfkPassV2/frame_lightcard_season_s1");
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

        private void ApplySafeArea()
        {
            if (_frame == null || Screen.width <= 0 || Screen.height <= 0) return;
            var safe = Screen.safeArea;
            float topPad = Mathf.Clamp((Screen.height - (safe.y + safe.height)) / Screen.height * 1080f, 0f, 60f);
            _frame.anchoredPosition = new Vector2(0f, -topPad * 0.5f);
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
