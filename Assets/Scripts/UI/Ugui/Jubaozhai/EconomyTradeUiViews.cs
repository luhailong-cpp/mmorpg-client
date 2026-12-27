using System;
using System.Collections.Generic;
using MmorpgClient.Game.Jubaozhai;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.UI.Ugui.Gameplay;
using Paymentpb;
using TMPro;
using Trade;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Jubaozhai
{
    using Transform = UnityEngine.Transform;

    /// <summary>
    /// 《五行奇谈》经济防骗、卖家信用、近 7 日 p50 与官方 95:5 直售商城的道家 Q 版 uGUI 子视图。
    /// 全部切片取自 Assets/Resources/UI/Ugui/EconomyTradeV1/（无烘焙动态文字，不依赖 Hover）。
    /// </summary>
    internal static class EconomyTradeUiViews
    {
        private static readonly Color IvoryScrim = new Color(1.00f, 0.96f, 0.87f, 0.92f);
        private static readonly Color JadeTint = new Color(0.14f, 0.30f, 0.24f, 1f);
        private static readonly Color AmberAlertTint = new Color(0.99f, 0.93f, 0.78f, 1f);
        private static readonly Color CinnabarAlertTint = new Color(0.99f, 0.84f, 0.80f, 1f);
        private static readonly Color CinnabarText = QdaoUguiTheme.Html("#8E2B1D");
        private static readonly Color AmberText = QdaoUguiTheme.Html("#6B460B");

        /// <summary>在容器背景安全叠加固定比例无字面板艺术图（不拉伸变形），优先 V1 切片并兼容 EconomyTradeV2 切片。</summary>
        public static void DrawPanelBackdrop(RectTransform parent, string sliceName, float alpha = 0.26f)
        {
            // TeamStyle V2.1 已由外层母壳提供干净宣纸肌理与水墨远山，不再叠加旧 panel_01..09 擦字半透明水印。
        }

        private static RectTransform CreateCard(Transform parent, string name, float x, float y, float w, float h, Color? bg = null)
        {
            var rect = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var img = rect.gameObject.AddComponent<Image>();
            var cardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (cardSp != null)
            {
                img.sprite = cardSp;
                img.type = cardSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = 1f;
                img.color = Color.white;
            }
            else
            {
                img.color = bg ?? IvoryScrim;
            }
            img.raycastTarget = false;
            return rect;
        }

        /// <summary>绘制横向三段拉伸警示横幅（diff_alert_banner.png）。</summary>
        public static RectTransform DrawAlertBanner(
            Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string text,
            bool highDanger)
        {
            var holder = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var bannerSprite = SeasonEconomyUiArt.LoadTradeSlice("diff_alert_banner");
            var img = SeasonEconomyUiArt.CreateSlicedOrSimple(holder, "BannerArt", 0f, 0f, w, h,
                bannerSprite, highDanger ? CinnabarAlertTint : AmberAlertTint);
            if (bannerSprite != null)
            {
                img.color = highDanger ? new Color(1f, 0.88f, 0.86f, 1f) : Color.white;
            }
            var lbl = GameplayUiArt.Text(holder, text, 42f, 6f, w - 84f, h - 12f, 23f,
                highDanger ? CinnabarText : AmberText, wrap: true);
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            return holder;
        }

        /// <summary>官方 95:5 小额直售商城与「仙途轻享卡」四页签视图（严禁第三方扫码/微信/支付宝图标）。</summary>
        public static void RenderOfficialShop(
            RectTransform body,
            int activeSubTab,
            int page,
            IReadOnlyList<OfficialSkuView> skus,
            Action<int> onSelectSubTab,
            Action<OfficialSkuView> onBuySku,
            Action onOpenLightCard,
            Action<Button> registerWriteButton,
            ulong selectedSkuId = 0UL,
            Action<OfficialSkuView> onSelectSku = null)
        {
            DrawPanelBackdrop(body, "panel_07_official_shop", 0.22f);

            // 顶部四页签：仙途轻享卡 / 永久衣柜 / 匠心配套 / 限量追赶包
            for (int i = 0; i < OfficialShopCatalogModel.TabTitles.Length; i++)
            {
                int idx = i;
                bool selected = idx == activeSubTab;
                GameplayUiArt.Button(body, OfficialShopCatalogModel.TabTitles[idx],
                    24f + idx * 330f, 8f, 314f, 52f, () => onSelectSubTab(idx),
                    primary: selected, fontSize: 23f);
            }
            GameplayUiArt.Text(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0177) + OfficialShopCatalogModel.PlatformPurchaseComplianceNote(PaymentClient.Platform),
                1360f, 8f, 740f, 54f, 19f, GameplayUiArt.Muted, wrap: true);

            // 左侧主推卡：仙途轻享卡（使用 PaymentCashierV1/lightcard_hero_frame 九宫底框，联动实时 AfkPassClient）
            var left = QdaoUguiFactory.CreateRect("LightCardHero", body, 24f, 74f, 700f, 504f);
            SeasonEconomyUiArt.CreateSlicedOrSimple(left, "LightCardHeroBg", 0f, 0f, 700f, 504f,
                SeasonEconomyUiArt.LoadPaymentCashierSlice("lightcard_hero_frame"), IvoryScrim);
            GameplayUiArt.Text(left, UiText.Get(UiTextIds.UI_JUBAOZHAI_0178), 36f, 28f, 628f, 44f, 29f, JadeTint);
            var afk = AfkPassUiRoot.Instance?.Client;
            string liveState = afk == null
                ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0179)
                : (afk.Active ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0180) + afk.RemainingText : UiText.Get(UiTextIds.UI_JUBAOZHAI_0181));
            GameplayUiArt.Text(left, liveState, 36f, 78f, 628f, 40f, 22f, GameplayUiArt.Gold);
            GameplayUiArt.Text(left,
                UiText.Get(UiTextIds.UI_JUBAOZHAI_0182)
                + UiText.Get(UiTextIds.UI_JUBAOZHAI_0183)
                + UiText.Get(UiTextIds.UI_JUBAOZHAI_0184)
                + UiText.Get(UiTextIds.UI_JUBAOZHAI_0185),
                36f, 124f, 628f, 174f, 21f, GameplayUiArt.Ink, wrap: true);

            var talisman = SeasonEconomyUiArt.LoadTradeSlice("icon_unseal_talisman");
            var inheritTalisman = SeasonEconomyUiArt.LoadTradeV2Slice("icon_inherit_talisman");
            if (talisman != null)
            {
                var icon = QdaoUguiFactory.CreateImage("ShopTalismanPreview", left, 36f, 304f, 84f, 84f, talisman, false);
                icon.preserveAspect = true;
            }
            if (inheritTalisman != null)
            {
                var icon2 = QdaoUguiFactory.CreateImage("ShopInheritPreview", left, 128f, 304f, 84f, 84f, inheritTalisman, false);
                icon2.preserveAspect = true;
            }
            GameplayUiArt.Text(left, UiText.Get(UiTextIds.UI_JUBAOZHAI_0186),
                (talisman != null || inheritTalisman != null) ? 224f : 36f, 306f,
                (talisman != null || inheritTalisman != null) ? 440f : 628f, 92f, 19f, GameplayUiArt.Muted, wrap: true);
            SeasonEconomyUiArt.CreateCashierButton(left, UiText.Get(UiTextIds.UI_JUBAOZHAI_0187), 36f, 418f, 380f, 56f, onOpenLightCard, primary: true, fontSize: 22f);

            // 右侧官方在售商品列表（使用 PaymentCashierV1 商品行九宫底卡 + 礼盒图标 + 主按钮）
            var right = CreateCard(body, "OfficialSkuPanel", 748f, 74f, 1348f, 504f);
            var displayList = OfficialShopCatalogModel.SkusInTab(skus, activeSubTab, out bool showingAllFallback);
            string heading = showingAllFallback
                ? UiText.Format(UiTextIds.UI_JUBAOZHAI_0188,OfficialShopCatalogModel.TabTitles[activeSubTab])
                : UiText.Format(UiTextIds.UI_JUBAOZHAI_0189,OfficialShopCatalogModel.TabTitles[activeSubTab]);
            GameplayUiArt.Text(right, heading, 24f, 14f, 1300f, 38f, 22f, JadeTint);

            if (displayList.Count == 0)
            {
                GameplayUiArt.Text(right, UiText.Get(UiTextIds.UI_JUBAOZHAI_0190), 24f, 72f, 1280f, 70f, 24f, GameplayUiArt.Muted, wrap: true);
                return;
            }

            var rowNormalSprite = SeasonEconomyUiArt.LoadPaymentCashierSlice("sku_row_card");
            var rowHighlightSprite = SeasonEconomyUiArt.LoadPaymentCashierSlice("sku_row_card_highlight");
            var defaultGiftSprite = SeasonEconomyUiArt.LoadPaymentCashierSlice("icon_gift_chest_gold");

            int first = page * OfficialShopCatalogModel.RowsPerPage;
            for (int i = 0; i < OfficialShopCatalogModel.RowsPerPage && first + i < displayList.Count; i++)
            {
                var sku = displayList[first + i].Clone();
                float y = 58f + i * 72f;
                bool highlighted = PaymentCashierViewModel.IsSkuRowHighlighted(sku, selectedSkuId, i);
                var rowRect = QdaoUguiFactory.CreateRect("OfficialSkuRow_" + i, right, 16f, y, 1316f, 66f);
                var rowBg = SeasonEconomyUiArt.CreateSlicedOrSimple(rowRect, "RowBg", 0f, 0f, 1316f, 66f,
                    highlighted ? (rowHighlightSprite ?? rowNormalSprite) : rowNormalSprite,
                    highlighted ? AmberAlertTint : IvoryScrim, raycast: onSelectSku != null);
                if (onSelectSku != null)
                {
                    var rowBtn = rowBg.gameObject.AddComponent<Button>();
                    rowBtn.transition = Selectable.Transition.None;
                    rowBtn.onClick.AddListener(() => onSelectSku(sku));
                }

                Sprite rowIcon = defaultGiftSprite;
                if (sku.GrantItemConfigId == SpiritShopModels.ItemUnsealTalisman && talisman != null)
                    rowIcon = talisman;
                else if (sku.GrantItemConfigId == SpiritShopModels.ItemInheritTalisman && inheritTalisman != null)
                    rowIcon = inheritTalisman;
                float textX = 24f;
                if (rowIcon != null)
                {
                    var iconImg = QdaoUguiFactory.CreateImage("SkuIcon_" + i, rowRect, 18f, 8f, 50f, 50f, rowIcon, false);
                    iconImg.preserveAspect = true;
                    textX = 82f;
                }
                string catName = OfficialShopCatalogModel.TabTitles[(int)OfficialShopCatalogModel.ClassifySku(sku)];
                string line = UiText.Format(UiTextIds.UI_JUBAOZHAI_0192,catName,OfficialShopCatalogModel.SkuTitle(sku),EconomyFormat.FormatMoney(sku.PriceMinor, sku.Currency),EconomyFormat.FormatInteger(sku.Available));
                GameplayUiArt.Text(rowRect, line, textX, 6f, 990f - textX, 54f, 22f);
                var buyBtn = SeasonEconomyUiArt.CreateCashierButton(rowRect, UiText.Get(UiTextIds.UI_JUBAOZHAI_0193), 1002f, 7f, 296f, 52f, () => onBuySku(sku), primary: true, fontSize: 22f);
                registerWriteButton?.Invoke(buyBtn);
            }
        }

        /// <summary>官方订单收银台倒计时条运行时句柄（仅原地更新宽度与文案，避免每秒重建界面）。</summary>
        internal struct OfficialCashierCountdownHandles
        {
            public string OrderId;
            public float TrackWidthPx;
            public RectTransform FillRect;
            public GameObject FillObject;
            public TMP_Text Label;

            public bool IsValid => !string.IsNullOrEmpty(OrderId) && FillRect != null && FillObject != null && Label != null;
        }

        /// <summary>官方直售订单收银台视图（全量接入 PaymentCashierV1 底板、徽章、礼盒图标、服务端倒计时条与主次按钮）。</summary>
        public static OfficialCashierCountdownHandles RenderOfficialOrderCashier(
            RectTransform body,
            CommerceOrderView order,
            string kindLabel,
            string stateLabel,
            string amountLabel,
            PaymentClient payment,
            Action onRefreshOrder,
            Action onCancelOrder,
            Action onBackOrders,
            Action<Button> registerWriteButton,
            Action<Button> registerPaymentButton,
            out Button cancelOrderButton,
            out Button stopWaitButton)
        {
            cancelOrderButton = null;
            stopWaitButton = null;
            var handles = default(OfficialCashierCountdownHandles);

            var card = QdaoUguiFactory.CreateRect("OfficialCashierCard", body, 24f, 10f, 2072f, 566f);
            SeasonEconomyUiArt.CreateSlicedOrSimple(card, "CashierCardBg", 0f, 0f, 2072f, 566f,
                SeasonEconomyUiArt.LoadPaymentCashierSlice("cashier_card_bg"), IvoryScrim);

            var chestSprite = SeasonEconomyUiArt.LoadPaymentCashierSlice("icon_gift_chest_gold");
            if (chestSprite != null)
            {
                var chestImg = QdaoUguiFactory.CreateImage("CashierChestIcon", card, 48f, 44f, 112f, 112f, chestSprite, false);
                chestImg.preserveAspect = true;
            }

            bool isWatching = payment != null && payment.PendingOrder == order.OrderId;
            string badgeKey = PaymentCashierViewModel.ResolveBadgeSliceKey(order.State, isWatching);
            var badgeSprite = string.IsNullOrEmpty(badgeKey) ? null : SeasonEconomyUiArt.LoadPaymentCashierSlice(badgeKey);
            if (badgeSprite != null)
            {
                var badgeImg = QdaoUguiFactory.CreateImage("CashierStatusBadge", card, 1884f, 36f, 136f, 136f, badgeSprite, false);
                badgeImg.preserveAspect = true;
            }

            float infoX = chestSprite != null ? 184f : 48f;
            float infoW = badgeSprite != null ? 1660f : 1940f;
            GameplayUiArt.Text(card, $"{kindLabel}  ·  {stateLabel}", infoX, 38f, infoW, 44f, 30f, JadeTint);
            GameplayUiArt.Text(card, UiText.Format(UiTextIds.UI_JUBAOZHAI_0195, order.OrderId, amountLabel),
                infoX, 90f, infoW, 128f, 24f, GameplayUiArt.Ink, wrap: true);

            // 仅在服务端下发了真实 PayIntentView.ExpireMs + ServerNowMs 时展示倒计时条；绝不用 90 秒轮询窗伪造过期时间。
            if (order.State == CommerceOrderState.AwaitingPayment
                && payment != null
                && payment.TryGetServerDeadline(order.OrderId, out ulong remainingMs, out ulong totalWindowMs))
            {
                const float trackWidth = 640f;
                const float trackHeight = 28f;
                var label = GameplayUiArt.Text(card, PaymentCashierViewModel.FormatCountdownText(remainingMs),
                    infoX, 224f, 1080f, 36f, 22f, remainingMs == 0UL ? CinnabarText : AmberText);

                var trackHolder = QdaoUguiFactory.CreateRect("PayCountdownTrackHolder", card, infoX, 266f, trackWidth, trackHeight);
                SeasonEconomyUiArt.CreateSlicedOrSimple(trackHolder, "TrackBg", 0f, 0f, trackWidth, trackHeight,
                    SeasonEconomyUiArt.LoadPaymentCashierSlice("pay_countdown_track"), new Color(0.84f, 0.80f, 0.70f, 1f));

                float fillWidth = PaymentCashierViewModel.ComputeCountdownFillWidth(trackWidth, remainingMs, totalWindowMs);
                var fillImg = SeasonEconomyUiArt.CreateSlicedOrSimple(trackHolder, "TrackFill", 0f, 0f,
                    Mathf.Max(PaymentCashierViewModel.CountdownMinVisibleWidthPx, fillWidth), trackHeight,
                    SeasonEconomyUiArt.LoadPaymentCashierSlice("pay_countdown_fill"), SeasonEconomyUiArt.GoldHighlight);
                fillImg.gameObject.SetActive(fillWidth > 0f);

                handles = new OfficialCashierCountdownHandles
                {
                    OrderId = order.OrderId,
                    TrackWidthPx = trackWidth,
                    FillRect = fillImg.rectTransform,
                    FillObject = fillImg.gameObject,
                    Label = label,
                };
            }

            // 操作区（次级按钮）
            SeasonEconomyUiArt.CreateCashierButton(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0053), 48f, 330f, 260f, 58f, onRefreshOrder, primary: false, fontSize: 23f);
            float nextX = 334f;
            if (order.State == CommerceOrderState.WaitingConfirmation || order.State == CommerceOrderState.AwaitingPayment)
            {
                cancelOrderButton = SeasonEconomyUiArt.CreateCashierButton(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0054), nextX, 330f, 260f, 58f, onCancelOrder, primary: false, fontSize: 23f);
                registerWriteButton?.Invoke(cancelOrderButton);
                nextX += 286f;
            }
            SeasonEconomyUiArt.CreateCashierButton(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0007), nextX, 330f, 260f, 58f, onBackOrders, primary: false, fontSize: 23f);

            // 支付渠道拉起区（仅待支付态展示；严守平台合规，不渲染第三方图标或二维码）
            if (order.State == CommerceOrderState.AwaitingPayment)
            {
                if (payment == null)
                {
                    GameplayUiArt.Text(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0012), 48f, 430f, 1940f, 64f, 24f, GameplayUiArt.Muted, wrap: true);
                }
                else if (isWatching)
                {
                    GameplayUiArt.Text(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0013), 48f, 434f, 1420f, 56f, 24f, AmberText);
                    stopWaitButton = SeasonEconomyUiArt.CreateCashierButton(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0014), 1500f, 428f, 280f, 60f, payment.CancelWatching, primary: false, fontSize: 23f);
                }
                else if (payment.Channels.Count == 0)
                {
                    var loadBtn = SeasonEconomyUiArt.CreateCashierButton(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0015), 48f, 428f, 320f, 60f, payment.ListChannels, primary: true, fontSize: 24f);
                    registerPaymentButton?.Invoke(loadBtn);
                }
                else
                {
                    int rendered = 0;
                    for (int i = 0; i < payment.Channels.Count && rendered < 6; i++)
                    {
                        var channel = payment.Channels[i];
                        if (!OfficialShopCatalogModel.IsChannelAllowedOnPlatform(channel, PaymentClient.Platform)) continue;
                        var payBtn = SeasonEconomyUiArt.CreateCashierButton(card, PaymentClient.ChannelName(channel),
                            48f + rendered * 324f, 428f, 304f, 60f, () => payment.Pay(order.OrderId, channel), primary: true, fontSize: 24f);
                        registerPaymentButton?.Invoke(payBtn);
                        rendered++;
                    }
                    if (rendered == 0)
                    {
                        GameplayUiArt.Text(card, OfficialShopCatalogModel.PlatformPurchaseComplianceNote(PaymentClient.Platform),
                            48f, 432f, 1940f, 64f, 23f, GameplayUiArt.Muted, wrap: true);
                    }
                }
            }

            return handles;
        }

        /// <summary>卖家店铺信用档案与高危状态单显（官方过户换人 vs 异地陌生新设备清 0）。</summary>
        public static void RenderSellerCreditProfile(
            RectTransform body,
            SellerCreditView profile,
            Action onRefresh,
            Action onBack)
        {
            var model = SellerCreditDisplayModel.FromProto(profile);
            DrawPanelBackdrop(body, model.AlertMode != SellerCreditAlertMode.None ? "panel_04_credit_alerts" : "panel_03_credit_review", 0.25f);

            var card = CreateCard(body, "SellerCreditCard", 24f, 12f, 2072f, 560f);
            GameplayUiArt.Text(card, UiText.Format(UiTextIds.UI_JUBAOZHAI_0196,model.SellerPlayerId), 28f, 18f, 1200f, 48f, 30f, JadeTint);

            // 信用档位玉牌徽标
            var tierSprite = SeasonEconomyUiArt.LoadTradeSlice(model.TierBadgeKey);
            if (tierSprite != null)
            {
                var badge = QdaoUguiFactory.CreateImage("TierBadge", card, 28f, 82f, 136f, 136f, tierSprite, false);
                badge.preserveAspect = true;
            }

            // 5 枚暖金玉星
            for (int i = 0; i < model.StarSliceKeys.Length; i++)
            {
                var starSprite = SeasonEconomyUiArt.LoadTradeSlice(model.StarSliceKeys[i]);
                if (starSprite != null)
                {
                    var starImg = QdaoUguiFactory.CreateImage("CreditStar_" + i, card, 188f + i * 62f, 92f, 54f, 54f, starSprite, false);
                    starImg.preserveAspect = true;
                }
            }
            GameplayUiArt.Text(card, $"{model.StarText}  /  {model.ScoreText}  ·  {model.TierLabel}",
                512f, 94f, 920f, 50f, 28f, model.AlertMode == SellerCreditAlertMode.RemoteNewDevice ? CinnabarText : JadeTint);

            ulong completed = profile?.CompletedOrders ?? 0UL;
            ulong violations = profile?.ViolationCount ?? 0UL;
            uint listingLimit = profile?.ListingLimit ?? 0u; // 只有看自己的店铺时服务端才给,看别人的是 0
            GameplayUiArt.Text(card,
                UiText.Format(UiTextIds.UI_JUBAOZHAI_0197,EconomyFormat.FormatInteger(completed),model.PositiveRateText)
                + UiText.Format(UiTextIds.UI_JUBAOZHAI_0198,model.ReviewCountsText,EconomyFormat.FormatInteger(violations))
                + UiText.Format(UiTextIds.UI_JUBAOZHAI_0199,model.HolderSinceText,profile?.OwnerRevision ?? 0)
                + (listingLimit > 0u ? UiText.Format(UiTextIds.UI_JUBAOZHAI_0341, listingLimit) : string.Empty),
                188f, 156f, 1820f, 124f, 24f, GameplayUiArt.Ink, wrap: true);

            // 运行时按实际状态单显高危警示横幅（绝不同时并排展示伪状态）
            if (model.AlertMode != SellerCreditAlertMode.None)
            {
                bool remoteClear = model.AlertMode == SellerCreditAlertMode.RemoteNewDevice;
                DrawAlertBanner(card, "SellerCreditRiskBanner", 28f, 294f, 2016f, 82f, model.AlertBannerText, highDanger: remoteClear);
                string howToRestore = remoteClear && listingLimit > 0u ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0342) : string.Empty;
                GameplayUiArt.Text(card, model.AlertDetailText + howToRestore, 36f, 388f, 1996f, 108f, 22f,
                    remoteClear ? CinnabarText : AmberText, wrap: true);
            }
            else
            {
                GameplayUiArt.Text(card,
                    UiText.Get(UiTextIds.UI_JUBAOZHAI_0200)
                    + UiText.Get(UiTextIds.UI_JUBAOZHAI_0201)
                    + UiText.Get(UiTextIds.UI_JUBAOZHAI_0202),
                    28f, 304f, 2000f, 160f, 22f, GameplayUiArt.Muted, wrap: true);
            }

            GameplayUiArt.Text(card, model.AntiWashNote, 28f, 508f, 1480f, 40f, 20f, GameplayUiArt.Muted);
            GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0203), 24f, 592f, 260f, 54f, onRefresh, fontSize: 24f);
            GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_GAMEPLAY_0140), 310f, 592f, 240f, 54f, onBack, fontSize: 24f);
        }

        /// <summary>官方托管成交后 7 日内评价卖家弹窗（好评/中评/差评 + 防刷分说明）。</summary>
        public static void RenderSellerReviewDialog(
            RectTransform body,
            CommerceOrderView order,
            SellerReviewRating selectedRating,
            string currentComment,
            Action<SellerReviewRating> onSelectRating,
            Action<SellerReviewRating, string> onSubmit,
            Action onBack,
            Action<Button> registerWriteButton)
        {
            DrawPanelBackdrop(body, "panel_03_credit_review", 0.24f);
            var card = CreateCard(body, "SellerReviewCard", 24f, 14f, 2072f, 560f);

            GameplayUiArt.Text(card, UiText.Format(UiTextIds.UI_JUBAOZHAI_0204,order.OrderId), 28f, 18f, 1600f, 46f, 30f, JadeTint);
            GameplayUiArt.Text(card,
                UiText.Format(UiTextIds.UI_JUBAOZHAI_0205,order.SellerPlayerId,EconomyFormat.FormatMoney(order.Amount, order.Currency)),
                28f, 70f, 1980f, 42f, 23f, GameplayUiArt.Muted);

            GameplayUiArt.Button(card, selectedRating == SellerReviewRating.Positive ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0206) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0207),
                28f, 134f, 320f, 64f, () => onSelectRating(SellerReviewRating.Positive),
                primary: selectedRating == SellerReviewRating.Positive, fontSize: 25f);
            GameplayUiArt.Button(card, selectedRating == SellerReviewRating.Neutral ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0208) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0209),
                378f, 134f, 300f, 64f, () => onSelectRating(SellerReviewRating.Neutral),
                primary: selectedRating == SellerReviewRating.Neutral, fontSize: 25f);
            GameplayUiArt.Button(card, selectedRating == SellerReviewRating.Negative ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0210) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0211),
                708f, 134f, 300f, 64f, () => onSelectRating(SellerReviewRating.Negative),
                primary: selectedRating == SellerReviewRating.Negative, fontSize: 25f);

            GameplayUiArt.Text(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0212), 28f, 226f, 1200f, 38f, 22f);
            var commentInput = QdaoUguiFactory.CreateInputField("ReviewComment", card, 28f, 270f, 1400f, 68f, UiText.Get(UiTextIds.UI_JUBAOZHAI_0213), 200);
            commentInput.SetTextWithoutNotify(currentComment ?? string.Empty);
            commentInput.textComponent.richText = false;

            GameplayUiArt.Text(card,
                UiText.Get(UiTextIds.UI_JUBAOZHAI_0214),
                28f, 360f, 1980f, 56f, 21f, GameplayUiArt.Muted, wrap: true);

            var submitBtn = GameplayUiArt.Button(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0215), 28f, 444f, 360f, 62f,
                () => onSubmit(selectedRating, commentInput.text ?? string.Empty), primary: true, fontSize: 25f);
            registerWriteButton?.Invoke(submitBtn);
            GameplayUiArt.Button(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0216), 420f, 444f, 280f, 62f, onBack, fontSize: 24f);
        }

        /// <summary>材料市场近 7 日真实成交 p50 中位参考价条（不足 10 笔高亮隐藏）。</summary>
        public static void RenderMarketP50Strip(
            RectTransform body,
            GetMarketReferencePriceResponse p50,
            Action onRefreshP50)
        {
            var model = MarketP50DisplayModel.FromProto(p50);
            if (model.HideReferenceCurve)
            {
                DrawAlertBanner(body, "MarketP50GuardBanner", 24f, 4f, 1740f, 76f,
                    UiText.Format(UiTextIds.UI_JUBAOZHAI_0340, model.Headline, model.SampleText, model.SubNotice), highDanger: false);
            }
            else
            {
                var card = CreateCard(body, "MarketP50Card", 24f, 4f, 1740f, 76f);
                GameplayUiArt.Text(card, $"{model.Headline}    |    {model.SampleText}", 20f, 6f, 1690f, 34f, 23f, JadeTint);
                GameplayUiArt.Text(card, model.SubNotice, 20f, 40f, 1690f, 30f, 19f, GameplayUiArt.Muted);
            }
            GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0217), 1784f, 14f, 290f, 54f, onRefreshP50, fontSize: 22f);
        }

        /// <summary>集市心愿单与到价飞鸽提醒条（使用 EconomyTradeV2 icon_wishlist_dove，仅在 p50 样本充足且 ≤ 心愿价时高亮提醒）。</summary>
        public static void RenderMarketWishlistStrip(
            RectTransform body,
            string itemTitle,
            uint currencyType,
            MarketWishlistAlert alert,
            Action<ulong> onSetTarget,
            Action onClearTarget)
        {
            var cardBg = alert.BelowOrAtTarget ? new Color(0.84f, 0.91f, 0.85f, 0.94f) : IvoryScrim;
            var card = CreateCard(body, "MarketWishlistCard", 24f, 344f, 2050f, 68f, cardBg);
            var doveSprite = SeasonEconomyUiArt.LoadTradeV2Slice("icon_wishlist_dove");
            float leftX = 16f;
            if (doveSprite != null)
            {
                var doveImg = QdaoUguiFactory.CreateImage("WishlistDoveIcon", card, 14f, 6f, 56f, 56f, doveSprite, false);
                doveImg.preserveAspect = true;
                leftX = 80f;
            }
            string statusLine;
            if (alert.BelowOrAtTarget)
                statusLine = UiText.Format(UiTextIds.UI_JUBAOZHAI_0218,itemTitle,EconomyFormat.FormatCurrency(alert.TargetPrice, currencyType),EconomyFormat.FormatCurrency(alert.CurrentP50, currencyType));
            else if (alert.HasTarget)
                statusLine = UiText.Format(UiTextIds.UI_JUBAOZHAI_0219,itemTitle,EconomyFormat.FormatCurrency(alert.TargetPrice, currencyType))
                    + (alert.HasValidP50 ? UiText.Format(UiTextIds.UI_JUBAOZHAI_0220,EconomyFormat.FormatCurrency(alert.CurrentP50, currencyType)) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0221));
            else
                statusLine = UiText.Get(UiTextIds.UI_JUBAOZHAI_0222);

            GameplayUiArt.Text(card, statusLine, leftX, 14f, 1180f - leftX, 42f, 21f,
                alert.BelowOrAtTarget ? JadeTint : GameplayUiArt.Ink);

            var field = QdaoUguiFactory.CreateInputField("WishlistTargetInput", card, 1210f, 10f, 330f, 48f, UiText.Get(UiTextIds.UI_JUBAOZHAI_0223), 16);
            field.textComponent.richText = false;
            if (alert.HasTarget) field.SetTextWithoutNotify(alert.TargetPrice.ToString(System.Globalization.CultureInfo.InvariantCulture));
            GameplayUiArt.Button(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0224), 1560f, 10f, 230f, 48f, () =>
            {
                if (ulong.TryParse((field.text ?? string.Empty).Trim(), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out ulong price) && price > 0UL)
                    onSetTarget?.Invoke(price);
            }, primary: true, fontSize: 21f);
            var clearBtn = GameplayUiArt.Button(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0225), 1810f, 10f, 210f, 48f, () => onClearTarget?.Invoke(), fontSize: 21f);
            clearBtn.interactable = alert.HasTarget;
        }

        /// <summary>游戏内当面交易防骗主窗 + 条款变更强确认态（左右双列「我付出 / 我得到」+ 额度条 + 差异横幅 + 两步锁定确认）。</summary>
        public static void RenderFaceToFaceOrder(
            RectTransform body,
            CommerceOrderResponse response,
            ulong viewerPlayerId,
            GetPlayerTradeQuotaResponse quota,
            FaceToFaceTradeDiffResult diff,
            bool localTermsLocked,
            bool serverAllowsConfirm,
            Action onLockTerms,
            Action onFinalConfirm,
            Action onRefresh,
            Action onCancel,
            Action onViewCounterpartyCredit,
            Action onBackToOrders,
            Action<Button> registerWriteButton,
            out Button cancelButton)
        {
            var order = response.Order;
            bool isSeller = viewerPlayerId != 0UL && order.SellerPlayerId == viewerPlayerId;
            ulong counterpartyId = isSeller ? order.BuyerPlayerId : order.SellerPlayerId;

            DrawPanelBackdrop(body, diff.HasChanges ? "panel_02_diff_confirm" : "panel_01_trade_guard", 0.22f);

            // 顶部信息栏：对方服务端权威角色编号 + 好友不代表官方担保 + 今日剩余额度
            var header = CreateCard(body, "TradeGuardHeader", 24f, 4f, 2072f, 88f);
            GameplayUiArt.Text(header,
                UiText.Format(UiTextIds.UI_JUBAOZHAI_0226,order.OrderId,order.Version,counterpartyId),
                20f, 8f, 1700f, 36f, 23f, JadeTint);
            GameplayUiArt.Text(header, FaceToFaceTradeDiffModel.FormatQuotaSummary(quota),
                20f, 46f, 1700f, 34f, 21f, GameplayUiArt.Muted);
            if (counterpartyId != 0UL)
                GameplayUiArt.Button(header, UiText.Get(UiTextIds.UI_JUBAOZHAI_0227), 1760f, 18f, 290f, 52f, onViewCounterpartyCredit, fontSize: 22f);

            float columnsTop = 104f;
            if (diff.HasChanges)
            {
                string diffSummary = diff.BannerText + "\n" + string.Join(UiText.Get(UiTextIds.COMMON_CLAUSE_SEPARATOR), diff.DiffLines);
                DrawAlertBanner(body, "FaceToFaceDiffBanner", 24f, 100f, 2072f, 96f, diffSummary, highDanger: true);
                columnsTop = 206f;
            }
            else
            {
                GameplayUiArt.Text(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0228),
                    24f, 98f, 2072f, 36f, 20f, GameplayUiArt.Muted);
                columnsTop = 140f;
            }

            // 左右双列：「我付出」vs「我得到」
            var myAssets = isSeller ? response.SellerAssets : response.BuyerAssets;
            var myItems = isSeller ? response.SellerItemInstances : response.BuyerItemInstances;
            var myPet = isSeller ? response.SellerPet : response.BuyerPet;
            var theirAssets = isSeller ? response.BuyerAssets : response.SellerAssets;
            var theirItems = isSeller ? response.BuyerItemInstances : response.SellerItemInstances;
            var theirPet = isSeller ? response.BuyerPet : response.SellerPet;
            bool myServerConfirmed = isSeller ? order.SellerConfirmed : order.BuyerConfirmed;
            bool theirServerConfirmed = isSeller ? order.BuyerConfirmed : order.SellerConfirmed;

            float colH = 442f - columnsTop;
            RenderTradeSideCard(body, "TradeGiveCard", 24f, columnsTop, 1020f, colH,
                UiText.Get(UiTextIds.UI_JUBAOZHAI_0229), myAssets, myItems, myPet, myServerConfirmed, localTermsLocked);
            RenderTradeSideCard(body, "TradeReceiveCard", 1076f, columnsTop, 1020f, colH,
                UiText.Get(UiTextIds.UI_JUBAOZHAI_0230), theirAssets, theirItems, theirPet, theirServerConfirmed, theirServerConfirmed);

            // 底部两步确认区：「锁定条款」与「最终确认」清晰分离
            var lockBtn = GameplayUiArt.Button(body,
                localTermsLocked ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0231) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0232),
                24f, 456f, 450f, 56f, onLockTerms, primary: !localTermsLocked, enabled: serverAllowsConfirm, fontSize: 23f);
            if (!serverAllowsConfirm) lockBtn.interactable = false;

            var finalBtn = GameplayUiArt.Button(body,
                localTermsLocked ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0233) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0234),
                500f, 456f, 400f, 56f, onFinalConfirm, primary: localTermsLocked, enabled: serverAllowsConfirm && localTermsLocked, fontSize: 23f);
            if (serverAllowsConfirm && localTermsLocked) registerWriteButton?.Invoke(finalBtn);

            GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0235), 930f, 456f, 260f, 56f, onRefresh, fontSize: 23f);
            cancelButton = null;
            // 托管中也能撤:资产一直扣不出来时这是唯一的出路。双方都确认之后就不能了。
            if (order.State == CommerceOrderState.WaitingConfirmation
                || (order.State == CommerceOrderState.Escrowing && !(order.SellerConfirmed && order.BuyerConfirmed)))
            {
                cancelButton = GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0236), 1216f, 456f, 260f, 56f, onCancel, fontSize: 23f);
                registerWriteButton?.Invoke(cancelButton);
            }
            GameplayUiArt.Button(body, UiText.Get(UiTextIds.UI_JUBAOZHAI_0007), 24f, 592f, 260f, 54f, onBackToOrders, fontSize: 24f);
        }

        private static void RenderTradeSideCard(
            RectTransform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            string title,
            TradeAssetSelection assets,
            IEnumerable<TradeOfferInstance> instances,
            TradeOfferInstance pet,
            bool serverConfirmed,
            bool localLocked)
        {
            var card = CreateCard(parent, name, x, y, w, h);
            string lockTag = serverConfirmed ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0237) : (localLocked ? UiText.Get(UiTextIds.UI_JUBAOZHAI_0238) : UiText.Get(UiTextIds.UI_JUBAOZHAI_0239));
            GameplayUiArt.Text(card, $"{title}  ·  {lockTag}", 20f, 12f, w - 110f, 38f, 26f, JadeTint);

            var badgeT = SeasonEconomyUiArt.LoadTradeSlice("badge_item_tradable_t");
            if (badgeT != null)
            {
                var img = QdaoUguiFactory.CreateImage(name + "_BadgeT", card, w - 68f, 10f, 48f, 48f, badgeT, false);
                img.preserveAspect = true;
            }

            ulong silver = assets?.CurrencyAmount ?? 0UL;
            uint currType = assets?.CurrencyType ?? 0u;
            GameplayUiArt.Text(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0240) + EconomyFormat.FormatCurrency(silver, currType),
                20f, 56f, w - 40f, 38f, 24f, silver > 0UL ? GameplayUiArt.Gold : GameplayUiArt.Muted);
            GameplayUiArt.Text(card, UiText.Get(UiTextIds.UI_JUBAOZHAI_0241) + FaceToFaceTradeDiffModel.DescribeInstances(assets, instances, pet),
                20f, 100f, w - 40f, Math.Max(80f, h - 112f), 22f, GameplayUiArt.Ink, wrap: true);
        }
    }
}
