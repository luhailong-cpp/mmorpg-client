using System;
using System.Globalization;
using MmorpgClient.Game.Appearance;
using MmorpgClient.Game.RewardedAd;
using MmorpgClient.Game.SpiritShop;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.World;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 批次 B2 + V2 主城「烟花与醒狮」庆典 HUD/快捷施放面板/场景舞台协调 + 好友纯外观/游历手记赠礼浮层（挂载于同一 AppearanceUiRoot）。
    /// </summary>
    public sealed partial class AppearanceUiRoot
    {
        private sealed class CelebrationCardView
        {
            public CityCelebrationCatalogEntry Spec;
            public TMP_Text DetailText;
            public Button CastButton;
            public Button ShopButton;
        }

        private Button _cityCelebrationQuickEntryBtn;
        private RectTransform _cityCelebrationHud;
        private Image _cityCelebrationPropIcon;
        private TMP_Text _cityCelebrationTitle;
        private TMP_Text _cityCelebrationSub;
        private Button _cityCelebrationClaimBtn;
        private TMP_Text _cityCelebrationClaimLabel;
        private Button _cityCelebrationMuteBtn;
        private TMP_Text _cityCelebrationMuteLabel;
        private ulong _shownCelebrationId;

        private RectTransform _celebrationWindow;
        private TMP_Text _celebrationSummaryText;
        private TMP_Text _celebrationBlessingText;
        private TMP_Text _celebrationStatusText;
        private TMP_Text _celebrationPanelMuteLabel;
        private CelebrationCardView[] _celebrationCards;
        private uint _selectedBlessingTemplateId = CityCelebrationModels.BlessingTemplateMin;
        private bool _celebrationQuietMode;
        private bool _celebrationQuietLoaded;
        private CityCelebrationStage _celebrationStage;

        private RectTransform _showcaseCelebrationCastBar;
        private Button _charGiftBtn;
        private Button _cosmeticGiftBtn;

        // 好友赠礼确认浮层（仅真实灵石，满 7 天好友，每周 5 笔，绑定自用）
        private GameObject _giftOverlay;
        private TMP_Text _giftTitleText;
        private TMP_Text _giftDetailText;
        private TMP_InputField _giftTargetInput;
        private GiftFriendPicker _giftFriends;
        private TMP_Text _giftStatusText;
        private Button _giftConfirmBtn;
        private global::CosmeticGiftTargetKind _giftTargetKind;
        private uint _giftTargetIdU32;
        private string _giftTargetIdStr = "";
        private ulong _giftExpectedPriceDiamond;

        public bool IsCelebrationPanelVisible => _celebrationWindow != null && _celebrationWindow.gameObject.activeSelf;

        private bool IsInSafeCelebrationCity()
        {
            uint sceneId = _game != null ? _game.CurrentSceneConfigId : 0u;
            return sceneId == 0u || CityCelebrationModels.IsSafeCelebrationScene(sceneId);
        }

        private void EnsureCelebrationQuietModeLoaded()
        {
            if (_celebrationQuietLoaded) return;
            _celebrationQuietLoaded = true;
            _celebrationQuietMode = PlayerPrefs.GetInt(CityCelebrationModels.QuietModePrefsKey, 0) != 0;
        }

        private void ToggleCelebrationQuietMode()
        {
            EnsureCelebrationQuietModeLoaded();
            _celebrationQuietMode = !_celebrationQuietMode;
            PlayerPrefs.SetInt(CityCelebrationModels.QuietModePrefsKey, _celebrationQuietMode ? 1 : 0);
            PlayerPrefs.Save();
            RefreshCityCelebrationHud();
            RefreshCelebrationPanel();
            SyncCelebrationStage();
        }

        private CityCelebrationStage EnsureCelebrationStage()
        {
            if (_celebrationStage != null) return _celebrationStage;
            var go = new GameObject("CityCelebrationStage");
            go.transform.SetParent(transform, false);
            _celebrationStage = go.AddComponent<CityCelebrationStage>();
            return _celebrationStage;
        }

        private void SyncCelebrationStage()
        {
            if (_externalVerificationClient) return;
            EnsureCelebrationQuietModeLoaded();
            bool activeSafeCity = _available && _game != null && _game.InGame
                && CityCelebrationModels.IsSafeCelebrationScene(_game.CurrentSceneConfigId);
            if (_celebrationStage == null && !activeSafeCity) return;
            EnsureCelebrationStage().SyncState(_game, _client, activeSafeCity, _celebrationQuietMode);
        }

        private void HandleCelebrationVisualBuffGranted(uint visualBuffId, ulong expiresAtSec)
        {
            _celebrationStage?.NotifyCheerSucceeded();
        }

        private void BuildCelebrationHud(RectTransform hudRoot)
        {
            if (hudRoot == null) return;
            EnsureCelebrationQuietModeLoaded();

            _cityCelebrationQuickEntryBtn = AppearanceUiArt.ActionButton(hudRoot, "CityCelebrationQuickEntry",
                UiText.Get(UiTextIds.UI_CELEBRATION_0001), 840f, 54f, 144f, 52f, ToggleCelebrationPanel, primary: true, fontSize: 22f);
            _cityCelebrationQuickEntryBtn.gameObject.SetActive(false);

            var bar = QdaoUguiFactory.CreateImage("CityCelebrationHud", hudRoot,
                840f, 118f, 920f, 104f, AppearanceUiArt.LoadGameplay("section_header"));
            bar.type = bar.sprite != null && bar.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            bar.color = bar.sprite != null ? Color.white : new Color(0.14f, 0.34f, 0.27f, 0.94f);
            _cityCelebrationHud = bar.rectTransform;

            _cityCelebrationPropIcon = QdaoUguiFactory.CreateImage("CityCelebrationPropIcon", _cityCelebrationHud,
                16f, 12f, 80f, 80f, AppearanceUiArt.LoadCelebrationWorldProp(3423u));
            _cityCelebrationPropIcon.preserveAspect = true;
            _cityCelebrationPropIcon.raycastTarget = false;

            _cityCelebrationTitle = QdaoUguiFactory.CreateText("CityCelebrationTitle", _cityCelebrationHud,
                108f, 14f, 496f, 36f, UiText.Get(UiTextIds.UI_GAMEPLAY_0048), 23f, AppearanceUiArt.WarmCream, TextAlignmentOptions.MidlineLeft);
            _cityCelebrationTitle.richText = false;
            QdaoUguiTheme.ApplyEmphasisTypography(_cityCelebrationTitle, true);

            _cityCelebrationSub = QdaoUguiFactory.CreateText("CityCelebrationSub", _cityCelebrationHud,
                108f, 54f, 496f, 34f, UiText.Get(UiTextIds.UI_GAMEPLAY_0049), 18f, AppearanceUiArt.WarmCream, TextAlignmentOptions.MidlineLeft);
            _cityCelebrationSub.richText = false;

            _cityCelebrationClaimBtn = AppearanceUiArt.ActionButton(_cityCelebrationHud, "CityCelebrationClaimBtn",
                UiText.Get(UiTextIds.UI_GAMEPLAY_0050), 614f, 20f, 178f, 64f, HandleClaimCityCelebrationClicked, primary: true, fontSize: 21f);
            _cityCelebrationClaimLabel = _cityCelebrationClaimBtn.GetComponentInChildren<TMP_Text>(true);

            _cityCelebrationMuteBtn = AppearanceUiArt.ActionButton(_cityCelebrationHud, "CityCelebrationMuteBtn",
                UiText.Get(UiTextIds.UI_CELEBRATION_0005), 802f, 20f, 102f, 64f, ToggleCelebrationQuietMode, primary: false, fontSize: 18f);
            _cityCelebrationMuteLabel = _cityCelebrationMuteBtn.GetComponentInChildren<TMP_Text>(true);

            _cityCelebrationHud.gameObject.SetActive(false);
        }

        private void BuildCelebrationPanelWindow(UnityEngine.Transform canvasRoot)
        {
            if (canvasRoot == null || _celebrationWindow != null) return;
            _celebrationWindow = QdaoUguiFactory.CreateStretch("CityCelebrationWindow", canvasRoot, Vector4.zero);
            var backdrop = _celebrationWindow.gameObject.AddComponent<Image>();
            backdrop.color = AppearanceUiArt.OverlayShade;
            backdrop.raycastTarget = true;
            _celebrationWindow.gameObject.AddComponent<GameplayInputBlocker>();

            var fitted = QdaoUguiFactory.CreateCenteredRect("CityCelebrationFitted", _celebrationWindow, 1680f, 860f);
            var fit = fitted.gameObject.AddComponent<AppearanceWindowFit>();
            fit.referenceSize = new Vector2(1680f, 860f);

            var frame = AppearanceUiArt.Frame(fitted, "CityCelebrationFrame", 0f, 0f, 1680f, 860f);
            var title = QdaoUguiFactory.CreateText("CelebrationPanelTitle", frame.transform,
                60f, 28f, 1400f, 52f, UiText.Get(UiTextIds.UI_CELEBRATION_0002), 36f, AppearanceUiArt.DeepJade, TextAlignmentOptions.MidlineLeft);
            QdaoUguiTheme.ApplyEmphasisTypography(title, true);
            title.richText = false;

            AppearanceUiArt.CloseButton(frame.transform, "CelebrationPanelClose", 1590f, 24f, 64f, HideCelebrationPanel);

            _celebrationSummaryText = QdaoUguiFactory.CreateText("CelebrationSummary", frame.transform,
                60f, 92f, 1560f, 38f, string.Empty, 23f, AppearanceUiArt.JadeInk, TextAlignmentOptions.MidlineLeft);
            _celebrationSummaryText.richText = false;

            var milestoneText = QdaoUguiFactory.CreateText("CelebrationMilestones", frame.transform,
                60f, 132f, 1560f, 32f, UiText.Get(UiTextIds.UI_CELEBRATION_0011), 20f, AppearanceUiArt.SeriesGoldInk, TextAlignmentOptions.MidlineLeft);
            milestoneText.richText = false;

            // 预置白名单吉利话选择器（无自由文本输入框，杜绝 UGC 审核风险）+ 静默观礼开关
            AppearanceUiArt.ActionButton(frame.transform, "BlessingPrevBtn", "<", 60f, 176f, 56f, 52f,
                () => CycleBlessingTemplate(-1), primary: false, fontSize: 24f);
            _celebrationBlessingText = QdaoUguiFactory.CreateText("BlessingLabel", frame.transform,
                126f, 176f, 760f, 52f, string.Empty, 22f, AppearanceUiArt.DeepJade, TextAlignmentOptions.MidlineLeft);
            _celebrationBlessingText.richText = false;
            AppearanceUiArt.ActionButton(frame.transform, "BlessingNextBtn", ">", 896f, 176f, 56f, 52f,
                () => CycleBlessingTemplate(1), primary: false, fontSize: 24f);

            var muteBtn = AppearanceUiArt.ActionButton(frame.transform, "CelebrationPanelMuteBtn",
                UiText.Get(UiTextIds.UI_CELEBRATION_0004), 1020f, 176f, 600f, 52f,
                ToggleCelebrationQuietMode, primary: false, fontSize: 20f);
            _celebrationPanelMuteLabel = muteBtn.GetComponentInChildren<TMP_Text>(true);

            // 6 档庆典道具 2×3 网格卡片
            var catalog = CityCelebrationModels.Catalog;
            _celebrationCards = new CelebrationCardView[catalog.Length];
            for (int i = 0; i < catalog.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float cx = 60f + col * 524f;
                float cy = 248f + row * 268f;
                var spec = catalog[i];

                var card = AppearanceUiArt.BorderedParchmentCard(frame.transform, $"CelebrationCard_{spec.ItemConfigId}",
                    cx, cy, 504f, 248f);

                var icon = QdaoUguiFactory.CreateImage("Icon", card.transform,
                    20f, 20f, 84f, 84f, AppearanceUiArt.LoadCelebrationIcon(spec.ItemConfigId));
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                var nameText = QdaoUguiFactory.CreateText("Name", card.transform,
                    118f, 22f, 366f, 40f, CityCelebrationModels.GetItemDisplayName(spec.ItemConfigId),
                    26f, AppearanceUiArt.DeepJade, TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyEmphasisTypography(nameText, true);
                nameText.richText = false;

                var detailText = QdaoUguiFactory.CreateText("Detail", card.transform,
                    118f, 66f, 366f, 86f, string.Empty, 19f, AppearanceUiArt.MutedInk, TextAlignmentOptions.TopLeft);
                detailText.richText = false;
                detailText.textWrappingMode = TextWrappingModes.Normal;

                uint itemId = spec.ItemConfigId;
                uint goodsId = spec.GoodsId;
                var castBtn = AppearanceUiArt.ActionButton(card.transform, "CastBtn",
                    UiText.Get(UiTextIds.UI_CELEBRATION_0008), 20f, 170f, 224f, 58f,
                    () => HandleCastFromCelebrationPanel(itemId), primary: true, fontSize: 22f);
                var shopBtn = AppearanceUiArt.ActionButton(card.transform, "ShopBtn",
                    UiText.Get(UiTextIds.UI_CELEBRATION_0009), 260f, 170f, 224f, 58f,
                    () => HandleOpenCelebrationGoodsInSpiritShop(goodsId), primary: false, fontSize: 21f);

                _celebrationCards[i] = new CelebrationCardView
                {
                    Spec = spec,
                    DetailText = detailText,
                    CastButton = castBtn,
                    ShopButton = shopBtn,
                };
            }

            _celebrationStatusText = QdaoUguiFactory.CreateText("CelebrationPanelStatus", frame.transform,
                60f, 796f, 1560f, 40f, string.Empty, 20f, AppearanceUiArt.MutedInk, TextAlignmentOptions.MidlineLeft);
            _celebrationStatusText.richText = false;

            _celebrationWindow.gameObject.SetActive(false);
        }

        public void ToggleCelebrationPanel()
        {
            if (IsCelebrationPanelVisible) HideCelebrationPanel();
            else OpenCityCelebrationPanel();
        }

        public void OpenCityCelebrationPanel()
        {
            if (!_available || _celebrationWindow == null) return;
            CityPanelRegistry.HideOthers(this);
            HidePanel();
            _celebrationWindow.gameObject.SetActive(true);
            if (!_externalVerificationClient)
            {
                _client?.RequestInfo(force: true);
                _game?.Features?.RequestBag(MmorpgClient.Game.PlayerFeatures.PlayerFeaturesClient.CharacterBagType);
            }
            RefreshCelebrationPanel();
        }

        public void HideCelebrationPanel()
        {
            if (_celebrationWindow != null) _celebrationWindow.gameObject.SetActive(false);
        }

        private void CycleBlessingTemplate(int delta)
        {
            int range = (int)(CityCelebrationModels.BlessingTemplateMax - CityCelebrationModels.BlessingTemplateMin + 1u);
            int zeroBased = (int)(_selectedBlessingTemplateId - CityCelebrationModels.BlessingTemplateMin);
            zeroBased = (zeroBased + delta % range + range) % range;
            _selectedBlessingTemplateId = CityCelebrationModels.BlessingTemplateMin + (uint)zeroBased;
            RefreshCelebrationPanel();
        }

        private void HandleCastFromCelebrationPanel(uint itemConfigId)
        {
            if (_client == null) return;
            if (_client.CastCityCelebration(itemConfigId, _selectedBlessingTemplateId))
            {
                HideCelebrationPanel();
            }
            else
            {
                RefreshCelebrationPanel();
            }
        }

        private void HandleOpenCelebrationGoodsInSpiritShop(uint goodsId)
        {
            if (!CityCelebrationModels.ShouldShowPurchaseEntry(ClientDistributionPolicy.Current))
                return;
            var shopRoot = MmorpgClient.UI.Ugui.SpiritShop.SpiritShopUiRoot.Instance;
            if (shopRoot == null || shopRoot.Client?.IsSupported != true) return;
            HideCelebrationPanel();
            shopRoot.OpenTab(SpiritShopModels.TabAppearanceAndConvenience, goodsId);
        }

        private void RefreshCelebrationPanel()
        {
            if (_celebrationWindow == null || !_celebrationWindow.gameObject.activeSelf) return;
            EnsureCelebrationQuietModeLoaded();

            ulong fortune = _client?.TotalFortunePoints ?? 0ul;
            uint cheers = _client?.TotalCheerReceived ?? 0u;
            if (_celebrationSummaryText != null)
                _celebrationSummaryText.text = UiText.Format(UiTextIds.UI_CELEBRATION_0003, fortune, cheers);
            if (_celebrationBlessingText != null)
                _celebrationBlessingText.text = UiText.Format(UiTextIds.UI_CELEBRATION_0006,
                    CityCelebrationModels.GetBlessingText(_selectedBlessingTemplateId));
            if (_celebrationPanelMuteLabel != null)
            {
                string quietBase = UiText.Get(UiTextIds.UI_CELEBRATION_0004);
                _celebrationPanelMuteLabel.text = _celebrationQuietMode
                    ? $"[✓] {quietBase}"
                    : $"[ ] {quietBase}";
            }

            bool allowShop = CityCelebrationModels.ShouldShowPurchaseEntry(ClientDistributionPolicy.Current);
            bool inSafeCity = IsInSafeCelebrationCity();
            bool pending = _client?.ActionPending ?? false;
            var bag = _game?.Features?.CharacterBag;

            if (_celebrationCards != null)
            {
                for (int i = 0; i < _celebrationCards.Length; i++)
                {
                    var card = _celebrationCards[i];
                    uint owned = CityCelebrationModels.CountBagItem(bag, card.Spec.ItemConfigId);
                    if (card.DetailText != null)
                    {
                        card.DetailText.text = UiText.Format(UiTextIds.UI_CELEBRATION_0007,
                            owned, card.Spec.DurationSec, card.Spec.FortunePoints);
                    }
                    if (card.CastButton != null)
                        card.CastButton.interactable = inSafeCity && owned > 0u && !pending;
                    if (card.ShopButton != null)
                        card.ShopButton.gameObject.SetActive(allowShop);
                }
            }

            if (_celebrationStatusText != null)
            {
                _celebrationStatusText.text = _client?.Status ?? string.Empty;
                _celebrationStatusText.color = (_client?.StatusIsError ?? false)
                    ? AppearanceUiArt.CrimsonInk
                    : AppearanceUiArt.MutedInk;
            }
        }

        private void BuildCelebrationAndGiftPanelControls(RectTransform mainRoot, RectTransform fittedRoot)
        {
            // 1) 人物详情页「赠予好友」图标按钮（受 M-8 门控，见 CosmeticGiftAvailable）
            _charGiftBtn = AppearanceUiArt.ActionButton(mainRoot, "AppearanceCharGiftBtn",
                UiText.Get(UiTextIds.UI_GAMEPLAY_0051), 1978f, 594f, 114f, 56f, HandleGiftSelectedCharacterClicked, primary: false, fontSize: 20f);
            AttachGiftIcon(_charGiftBtn);

            // 2) 排面页签底部「主城庆典」快捷施放条（迎春爆竹 3422 / 祥狮献瑞 3423 / 满城烟火 3424）与「赠予好友」按钮
            if (_cosmeticsRoot != null)
            {
                _showcaseCelebrationCastBar = QdaoUguiFactory.CreateRect("ShowcaseCelebrationCastBar", _cosmeticsRoot,
                    64f, 804f, 1210f, 68f);
                var castTitle = QdaoUguiFactory.CreateText("CastTitle", _showcaseCelebrationCastBar,
                    0f, 12f, 200f, 44f, UiText.Get(UiTextIds.UI_GAMEPLAY_0052), 22f, AppearanceUiArt.DeepJade, TextAlignmentOptions.MidlineLeft);
                QdaoUguiTheme.ApplyEmphasisTypography(castTitle, true);
                castTitle.richText = false;
                BuildCelebrationCastButton(_showcaseCelebrationCastBar, "CastFirecrackerBtn", 204f, SpiritShopModels.ItemSpringFirecracker, UiText.Get(UiTextIds.UI_GAMEPLAY_0053));
                BuildCelebrationCastButton(_showcaseCelebrationCastBar, "CastLionDanceBtn", 520f, SpiritShopModels.ItemLionDance, UiText.Get(UiTextIds.UI_GAMEPLAY_0054));
                BuildCelebrationCastButton(_showcaseCelebrationCastBar, "CastGrandFireworkBtn", 836f, SpiritShopModels.ItemGrandFireworks, UiText.Get(UiTextIds.UI_GAMEPLAY_0055));
                _showcaseCelebrationCastBar.gameObject.SetActive(false);

                if (_cosmeticDetailPanel != null)
                {
                    _cosmeticGiftBtn = AppearanceUiArt.ActionButton(_cosmeticDetailPanel, "CosmeticGiftBtn",
                        UiText.Get(UiTextIds.UI_GAMEPLAY_0056), 548f, 10f, 152f, 52f, HandleGiftSelectedCosmeticClicked, primary: false, fontSize: 20f);
                    AttachGiftIcon(_cosmeticGiftBtn);
                }
            }

            // 3) 好友赠礼二次确认浮层（挂于 _window 根下，保证游历手记打开赠礼时也可独立可见）
            var overlayRoot = CreateOverlayBackdrop(fittedRoot, "AppearanceCosmeticGiftOverlay");
            var card = AppearanceUiArt.Frame(overlayRoot, "GiftModalFrame", 590f, 130f, 980f, 750f);
            _giftTitleText = QdaoUguiFactory.CreateText("GiftTitle", card.transform,
                40f, 30f, 900f, 48f, UiText.Get(UiTextIds.UI_GAMEPLAY_0057), 34f, AppearanceUiArt.DeepJade, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_giftTitleText, true);
            _giftTitleText.richText = false;

            _giftDetailText = QdaoUguiFactory.CreateText("GiftDetail", card.transform,
                56f, 92f, 868f, 128f, "", 22f, AppearanceUiArt.JadeInk, TextAlignmentOptions.TopLeft);
            _giftDetailText.richText = false;
            _giftDetailText.textWrappingMode = TextWrappingModes.Normal;

            var idCaption = QdaoUguiFactory.CreateText("GiftTargetCaption", card.transform,
                56f, 236f, 240f, 44f, UiText.Get(UiTextIds.UI_GAMEPLAY_0058), 24f, AppearanceUiArt.DeepJade, TextAlignmentOptions.MidlineLeft);
            idCaption.richText = false;

            _giftTargetInput = QdaoUguiFactory.CreateInputField("GiftTargetPlayerIdInput", card.transform,
                300f, 232f, 624f, 54f, UiText.Get(UiTextIds.UI_GAMEPLAY_0059), 24, null);
            _giftFriends = new GiftFriendPicker(card.transform, 56f, 304f, _giftTargetInput, () => _client?.ServerNowSec ?? 0ul);

            _giftStatusText = QdaoUguiFactory.CreateText("GiftStatus", card.transform,
                56f, 504f, 868f, 92f, "", 20f, AppearanceUiArt.MutedInk, TextAlignmentOptions.TopLeft);
            _giftStatusText.richText = false;
            _giftStatusText.textWrappingMode = TextWrappingModes.Normal;

            AppearanceUiArt.ActionButton(card.transform, "GiftCancelBtn", UiText.Get(UiTextIds.COMMON_CANCEL),
                210f, 628f, 240f, 74f, CloseCosmeticGiftModal, primary: false, fontSize: 26f);
            _giftConfirmBtn = AppearanceUiArt.ActionButton(card.transform, "GiftConfirmBtn", UiText.Get(UiTextIds.UI_GAMEPLAY_0060),
                520f, 628f, 260f, 74f, HandleConfirmCosmeticGiftClicked, primary: true, fontSize: 26f);

            _giftOverlay = overlayRoot.gameObject;
            _giftOverlay.SetActive(false);
        }

        private static void AttachGiftIcon(Button btn)
        {
            if (btn == null) return;
            var sprite = AppearanceUiArt.LoadFriendGiftIcon();
            if (sprite == null) return;
            var icon = QdaoUguiFactory.CreateImage("GiftIcon", btn.transform, 10f, 10f, 32f, 32f, sprite);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        private void BuildCelebrationCastButton(RectTransform parent, string name, float x, uint itemConfigId, string label)
        {
            var btn = AppearanceUiArt.ActionButton(parent, name, label, x, 4f, 296f, 60f,
                () => _client?.CastCityCelebration(itemConfigId, _selectedBlessingTemplateId), primary: false, fontSize: 21f);
            var sprite = AppearanceUiArt.LoadCelebrationIcon(itemConfigId);
            if (sprite != null)
            {
                var icon = QdaoUguiFactory.CreateImage("Icon", btn.transform, 12f, 10f, 40f, 40f, sprite);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
        }

        private void RefreshCityCelebrationHud()
        {
            EnsureCelebrationQuietModeLoaded();
            bool showQuickEntry = _available && (_client?.IsCelebrationSupported ?? false) && IsInSafeCelebrationCity();
            if (_cityCelebrationQuickEntryBtn != null)
                _cityCelebrationQuickEntryBtn.gameObject.SetActive(showQuickEntry);

            if (_cityCelebrationHud == null) return;
            var list = _client?.ActiveCityCelebrations;
            if (!showQuickEntry || list == null || list.Count == 0)
            {
                _cityCelebrationHud.gameObject.SetActive(false);
                _shownCelebrationId = 0ul;
                return;
            }
            var active = list[list.Count - 1];
            _shownCelebrationId = active.CelebrationId;
            if (_cityCelebrationPropIcon != null)
                _cityCelebrationPropIcon.sprite = AppearanceUiArt.LoadCelebrationWorldProp(active.ItemConfigId);
            string caster = string.IsNullOrWhiteSpace(active.CasterName)
                ? UiText.Format(UiTextIds.UI_BATTLE_0228, active.CasterPlayerId)
                : active.CasterName;
            string itemLabel = CityCelebrationModels.GetItemDisplayName(active.ItemConfigId);
            string blessingText = CityCelebrationModels.GetBlessingText(active.BlessingTemplateId, active.ItemConfigId);
            _cityCelebrationTitle.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0061, caster, itemLabel, blessingText);

            ulong nowSec = _client?.ServerNowSec ?? 0ul;
            ulong remainingSec = nowSec > 0ul && active.ExpiresAtSec > nowSec
                ? active.ExpiresAtSec - nowSec
                : (active.ExpiresAtSec > active.StartedAtSec ? active.ExpiresAtSec - active.StartedAtSec : 0ul);
            _cityCelebrationSub.text = active.ClaimedByMe
                ? UiText.Format(UiTextIds.UI_GAMEPLAY_0062, active.CheerCount)
                : UiText.Format(UiTextIds.UI_GAMEPLAY_0063, active.CheerCount, remainingSec);

            uint kind = active.CelebrationKind;
            if (kind == 0u && CityCelebrationModels.TryFindByItemId(active.ItemConfigId, out var spec))
                kind = spec.Kind;
            if (_cityCelebrationClaimBtn != null)
            {
                _cityCelebrationClaimBtn.interactable = !active.ClaimedByMe && !(_client?.ActionPending ?? false);
                if (_cityCelebrationClaimLabel != null)
                {
                    _cityCelebrationClaimLabel.text = active.ClaimedByMe
                        ? UiText.Get(UiTextIds.UI_GAMEPLAY_0064)
                        : (kind == CityCelebrationKind.LionDance
                            ? UiText.Get(UiTextIds.UI_CELEBRATION_0010)
                            : UiText.Get(UiTextIds.UI_GAMEPLAY_0050));
                }
            }
            if (_cityCelebrationMuteLabel != null)
            {
                _cityCelebrationMuteLabel.text = _celebrationQuietMode
                    ? UiText.Get(UiTextIds.UI_CELEBRATION_0005)
                    : UiText.Get(UiTextIds.UI_CELEBRATION_0001);
            }
            _cityCelebrationHud.gameObject.SetActive(true);
        }

        private void HandleClaimCityCelebrationClicked()
        {
            if (_shownCelebrationId == 0ul) return;
            _client?.ClaimCityCelebrationGift(_shownCelebrationId);
        }

        /// <summary>能不能显示好友赠礼入口（衣柜与游历手记共用）。</summary>
        public bool CosmeticGiftAvailable => _client?.CosmeticGiftAvailable ?? false;

        private void RefreshCelebrationAndGiftPanelState()
        {
            bool allowGift = CosmeticGiftAvailable;
            if (_charGiftBtn != null)
            {
                bool showCharGift = allowGift && _cosmeticState.ActiveCategory == WardrobeCategoryTab.Character
                    && AppearanceModels.CharacterGiftPrice(_client?.Info, _state.SelectedAppearanceId) != 0ul;
                _charGiftBtn.gameObject.SetActive(showCharGift);
            }
            if (_showcaseCelebrationCastBar != null)
            {
                bool showCast = _cosmeticState.ActiveCategory == WardrobeCategoryTab.Showcase
                    && (_client?.IsCelebrationSupported ?? false);
                _showcaseCelebrationCastBar.gameObject.SetActive(showCast);
            }
            if (_cosmeticGiftBtn != null)
            {
                var sel = _cosmeticState.SyncSelectedRow(_cosmeticState.ActiveCategory, _currentCosmeticRowViews);
                bool showCosmeticGift = allowGift && _cosmeticState.ActiveCategory != WardrobeCategoryTab.Character
                    && sel != null && !sel.IsBaseDefault && sel.GiftPriceDiamond != 0ul;
                _cosmeticGiftBtn.gameObject.SetActive(showCosmeticGift);
            }
        }

        /// <summary>打开好友纯外观 / 游历手记赠礼确认弹窗（供衣柜与游历手记复用）。</summary>
        public void OpenCosmeticGiftModal(
            global::CosmeticGiftTargetKind targetKind,
            uint targetIdU32,
            string targetIdStr,
            string displayName,
            ulong expectedPriceDiamond)
        {
            if (!CosmeticGiftAvailable || _giftOverlay == null) return;
            if (!IsPanelVisible && _window != null) ShowPanel();
            _giftTargetKind = targetKind;
            _giftTargetIdU32 = targetIdU32;
            _giftTargetIdStr = targetIdStr ?? string.Empty;
            _giftExpectedPriceDiamond = expectedPriceDiamond;
            _giftTitleText.text = UiText.Format(UiTextIds.UI_GAMEPLAY_0065, displayName);
            _giftDetailText.text =
                UiText.Format(UiTextIds.UI_GAMEPLAY_0066, expectedPriceDiamond.ToString(CultureInfo.InvariantCulture)) +
                UiText.Get(UiTextIds.UI_GAMEPLAY_0067) +
                UiText.Get(UiTextIds.UI_GAMEPLAY_0068);
            _giftStatusText.text = string.Empty;
            _giftTargetInput.text = string.Empty;
            _giftOverlay.SetActive(true);
            _giftFriends.Open(Social.SocialUiRoot.Instance?.Friends);
        }

        private void CloseCosmeticGiftModal()
        {
            _giftFriends?.Close();
            if (_giftOverlay != null) _giftOverlay.SetActive(false);
        }

        private void HandleGiftSelectedCharacterClicked()
        {
            string selId = _state.SelectedAppearanceId;
            ulong price = AppearanceModels.CharacterGiftPrice(_client?.Info, selId);
            if (price == 0ul) return;
            string title = selId;
            if (_client?.Info != null)
            {
                foreach (var item in _client.Info.Appearances)
                {
                    if (item.AppearanceId == selId && !string.IsNullOrWhiteSpace(item.Name))
                    {
                        title = item.Name;
                        break;
                    }
                }
            }
            OpenCosmeticGiftModal(global::CosmeticGiftTargetKind.CosmeticGiftTargetCharacter, 0u, selId, title, price);
        }

        private void HandleGiftSelectedCosmeticClicked()
        {
            var sel = _cosmeticState.SyncSelectedRow(_cosmeticState.ActiveCategory, _currentCosmeticRowViews);
            if (sel == null || sel.IsBaseDefault) return;
            var kind = _cosmeticState.ActiveCategory switch
            {
                WardrobeCategoryTab.Pet => global::CosmeticGiftTargetKind.CosmeticGiftTargetPetCosmetic,
                WardrobeCategoryTab.SkillEffect => global::CosmeticGiftTargetKind.CosmeticGiftTargetSkillVfx,
                WardrobeCategoryTab.Showcase => global::CosmeticGiftTargetKind.CosmeticGiftTargetShowcase,
                _ => global::CosmeticGiftTargetKind.CosmeticGiftTargetUnspecified,
            };
            if (kind == global::CosmeticGiftTargetKind.CosmeticGiftTargetUnspecified || sel.GiftPriceDiamond == 0ul) return;
            OpenCosmeticGiftModal(kind, sel.ConfigId, string.Empty, sel.Name, sel.GiftPriceDiamond);
        }

        private void HandleConfirmCosmeticGiftClicked()
        {
            string raw = _giftTargetInput != null ? _giftTargetInput.text.Trim() : string.Empty;
            if (!ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out ulong targetPlayerId) || targetPlayerId == 0ul)
            {
                if (_giftStatusText != null) _giftStatusText.text = UiText.Get(UiTextIds.UI_GAMEPLAY_0069);
                return;
            }
            if (_client == null) return;
            if (_client.SendCosmeticGift(targetPlayerId, _giftTargetKind, _giftTargetIdU32, _giftTargetIdStr, _giftExpectedPriceDiamond))
                CloseCosmeticGiftModal();
            else if (_giftStatusText != null)
                _giftStatusText.text = _client.Status;
        }
    }
}
