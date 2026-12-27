using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Game.Jianghu;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Team;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MmorpgClient.UI.Ugui.Gameplay.GameplayUiArt;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Jianghu
{
    public enum JianghuWindowTab
    {
        Challenge = 0,
        Grudges = 1,
        GuildWall = 2,
    }

    /// <summary>
    /// 天墉生死擂与江湖恩怨录 1:1 同源母图 uGUI 窗口（基准原生 1672×941，严格对齐 designs/ui-standard-references/jianghu-duel/01~04-approved.png）。
    /// - 所有外框、福字灯笼、顶部太极玉匾、朱砂关闭钮、左下玉兔花灯、金丝双栏内框、淡墨山水与控件均来自 Master1to1 同源切片；
    /// - 在 1920×1080 与 2560×1080 下以 1.000 原生整数像素居中渲染，零拉伸、零糊边、零遗留 .font= 覆盖；
    /// - 完整保留零强制约战、软惩罚、双方式洗尘、1V1~5V5 小队确认、宿敌连胜与帮派恩怨墙全部权威业务交互。
    /// </summary>
    public sealed class JianghuDuelWindow : IDisposable
    {
        public const string SkinRoot = "UI/Ugui/JianghuDuelV1/";
        public const string MasterRoot = "UI/Ugui/JianghuDuelV1/Master1to1/";

        public const float MasterWidth = 1672f;
        public const float MasterHeight = 941f;
        public const float InnerFrameX = 153f;
        public const float InnerFrameY = 238f;
        public const float InnerFrameWidth = 1388f;
        public const float InnerFrameHeight = 580f;

        public const float ClearPopupWidth = 1055f;
        public const float ClearPopupHeight = 460f;
        public const float InvitePopupWidth = 779f;
        public const float InvitePopupHeight = 426f;

        // 从审批母图 01~04-approved.png 与帮会主参考实测提取的墨色、玉绿与朱砂色
        private static readonly Color RichInk = QdaoUguiTheme.GuildRichInk;
        private static readonly Color BodyInk = QdaoUguiTheme.GuildInk;
        private static readonly Color MutedInk = QdaoUguiTheme.GuildMuted;
        private static readonly Color DeepJade = QdaoUguiTheme.GuildDeepJade;
        private static readonly Color JadeAccent = QdaoUguiTheme.Html("#1F6B4E");
        private static readonly Color DangerRed = QdaoUguiTheme.Html("#B23322");
        private static readonly Color GoldInk = QdaoUguiTheme.Html("#8E5E1A");
        private static readonly Color TitleCream = QdaoUguiTheme.GuildTitleCream;
        private static readonly Color TabCream = QdaoUguiTheme.GuildTabCream;
        private static readonly Color HairlineGold = new Color32(204, 183, 146, 200);
        private static readonly Color BackdropDim = new Color(0.010f, 0.036f, 0.030f, 0.86f);
        private static readonly Color ModalDim = new Color(0.010f, 0.034f, 0.028f, 0.80f);

        private readonly RectTransform _root, _frame, _contentHost, _clearOverlay;
        private readonly Image _innerFrameImage;
        private RectTransform _activeInvitesHost;
        private readonly TMP_Text _silverText, _goldWritText, _clearCharmText;
        private readonly TMP_Text _peaceToggleLabel;
        private readonly Button _peaceToggleBtn;
        private readonly TMP_Text _bannerText, _statusText;
        private readonly GameObject _statusDecorLeft, _statusDecorRight;
        private readonly Button _clearBannerBtn;
        private readonly Button[] _tabButtons = new Button[3];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[3];
        private readonly Image[] _tabImages = new Image[3];

        // Clear-mark modal widgets (1:1 aligned to 04-popups-approved.png bottom popup)
        private readonly TMP_Text _clearSubtitleText, _clearSilverCardDesc, _clearCharmCardDesc;
        private readonly Image _clearSilverCardBg, _clearCharmCardBg;
        private readonly Image _clearSilverCheck, _clearCharmCheck;
        private readonly Button _clearSilverBtn, _clearCharmBtn, _clearBuyCharmBtn;
        private readonly TMP_Text _clearSilverBtnLabel, _clearCharmBtnLabel;

        private JianghuClient _client;
        private Action<uint> _openSpiritShopAction;
        private Action<ulong> _playReplayAction;

        private JianghuWindowTab _activeTab = JianghuWindowTab.Challenge;
        private string _draftTargetPlayerId = string.Empty;
        private string _draftTargetMembers = string.Empty;
        private global::Match.JianghuWritTier _selectedWritTier = global::Match.JianghuWritTier.Silver;
        private float _lastCountdownRenderTime;
        private bool _disposed;

        public RectTransform Root => _root;
        public RectTransform Frame => _frame;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;
        public JianghuWindowTab ActiveTab => _activeTab;

        public event Action Closed;

        public JianghuDuelWindow(
            UnityEngine.Transform parent,
            Action<uint> openSpiritShopAction = null,
            Action<ulong> playReplayAction = null)
        {
            _openSpiritShopAction = openSpiritShopAction;
            _playReplayAction = playReplayAction;

            _root = QdaoUguiFactory.CreateStretch("JianghuDuelWindow", parent, Vector4.zero);
            _root.gameObject.SetActive(false);

            var shade = _root.gameObject.AddComponent<Image>();
            shade.color = BackdropDim;
            shade.raycastTarget = true;
            _root.gameObject.AddComponent<GameplayInputBlocker>();

            // TeamStyleCommon V2.1 模块化母壳（替换带红叉与中秋兔灯的 shell_master_1672x941）
            _frame = QdaoUguiFactory.CreateCenteredRect("JianghuDuelFrame", _root, MasterWidth, MasterHeight);
            QdaoMaster1to1.AttachSafeFit(_frame, MasterWidth, MasterHeight);
            var shellSprite = LoadMasterSprite("shell_master_1672x941") ?? LoadOptionalSkin("window_frame") ?? Load("main_frame");
            var shellImg = QdaoUguiFactory.CreateImage("JianghuFrameBg", _frame, 76f, 52f, MasterWidth - 152f, MasterHeight - 86f, shellSprite);
            shellImg.type = shellSprite != null && shellSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            shellImg.pixelsPerUnitMultiplier = 1f;
            shellImg.preserveAspect = false;
            shellImg.raycastTarget = false;
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(shellImg.rectTransform, MasterWidth - 152f, MasterHeight - 86f);
            var plaqueSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_title_plaque");
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("TeamTitlePlaque", _frame, (MasterWidth - 520f) * 0.5f, -6f, 520f, 96f, plaqueSp, false).preserveAspect = true;
            var closeTasselSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_tassel");
            if (closeTasselSp != null)
                QdaoUguiFactory.CreateImage("CloseTassel", _frame, MasterWidth - 96f, 86f, 62f, 142f, closeTasselSp, false).preserveAspect = true;

            // 顶部居中牌匾题字
            var title = StyledText(_frame, "JianghuTitle", UiText.Get(UiTextIds.UI_BATTLE_0470),
                626f, 16f, 420f, 52f, 36f, TitleCream, QdaoUiTypographyRole.Title, TextAlignmentOptions.Center);
            title.characterSpacing = 6f;

            var innerCardSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_card_9slice");
            if (innerCardSp != null)
            {
                var topAssetBar = QdaoUguiFactory.CreateImage("JianghuTopAssetBar", _frame, 156f, 96f, 1388f, 62f, innerCardSp, false);
                topAssetBar.type = Image.Type.Sliced;
            }

            // 右上青玉关闭钮
            Button closeBtn;
            var closeSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_close_btn");
            if (closeSp != null)
            {
                closeBtn = QdaoUguiFactory.CreateArtButton("JianghuClose", _frame, MasterWidth - 148f, -8f, 108f, 112f, closeSp, out var cImg);
                cImg.preserveAspect = true;
                closeBtn.onClick.AddListener(Hide);
            }
            else
            {
                closeBtn = QdaoUguiFactory.CreateHitButton("JianghuClose", _frame, 1542f, 26f, 98f, 96f);
                closeBtn.onClick.AddListener(Hide);
            }

            // 顶栏资产与快捷操作条（y=98..158，严格对齐 01-challenge-approved.png）
            CreateMasterIcon(_frame, "HeaderSilverCoin", "icon_silver_coin", 183f, 104f, 56f, 44f);
            _silverText = StyledText(_frame, "HeaderSilverText", UiText.Get(UiTextIds.UI_JIANGHU_0001),
                248f, 108f, 214f, 40f, 24f, RichInk, QdaoUiTypographyRole.Heading);

            CreateHairline(_frame, "HeaderSep1", 468f, 114f, 1.5f, 28f);
            CreateMasterIcon(_frame, "HeaderGoldWrit", "icon_gold_writ", 481f, 100f, 70f, 54f);
            _goldWritText = StyledText(_frame, "HeaderGoldWritText", UiText.Get(UiTextIds.UI_JIANGHU_0002),
                558f, 108f, 214f, 40f, 24f, RichInk, QdaoUiTypographyRole.Heading);

            CreateHairline(_frame, "HeaderSep2", 778f, 114f, 1.5f, 28f);
            CreateMasterIcon(_frame, "HeaderClearCharm", "icon_clear_charm", 790f, 102f, 58f, 52f);
            _clearCharmText = StyledText(_frame, "HeaderClearCharmText", UiText.Get(UiTextIds.UI_JIANGHU_0003),
                856f, 108f, 218f, 40f, 24f, RichInk, QdaoUiTypographyRole.Heading);

            CreateHairline(_frame, "HeaderSep3", 1082f, 114f, 1.5f, 28f);

            // 双色分离（零 richText）：深墨前缀「闭关免战：」+ 朱砂/玉绿状态词，配宣纸胶囊底板
            var peacePillSp = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/win_btn_secondary");
            if (peacePillSp != null)
            {
                _peaceToggleBtn = QdaoUguiFactory.CreateArtButton("JianghuPeaceToggle", _frame, 1090f, 104f, 266f, 46f, peacePillSp, out var pImg);
                pImg.type = peacePillSp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                TeamStyle.QdaoTeamWindowShell.ConfigureButtonFeedback(_peaceToggleBtn);
            }
            else
            {
                _peaceToggleBtn = QdaoUguiFactory.CreateHitButton("JianghuPeaceToggle", _frame, 1094f, 104f, 262f, 48f);
            }
            _peaceToggleBtn.onClick.AddListener(HandlePeaceToggleClicked);
            StyledText(_peaceToggleBtn.transform, "JianghuPeacePrefix", UiText.Get(UiTextIds.UI_JIANGHU_0004),
                14f, 0f, 122f, 46f, 21f, RichInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft);
            _peaceToggleLabel = StyledText(_peaceToggleBtn.transform, "JianghuPeaceToggleLabel", UiText.Get(UiTextIds.UI_JIANGHU_0005),
                130f, 0f, 126f, 46f, 21f, DangerRed, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft);

            var refreshBtn = MasterButton(_frame, "JianghuRefresh", UiText.Get(UiTextIds.UI_BATTLE_0456),
                1366f, 98f, 166f, 60f, () => _client?.RefreshAll(force: true),
                "btn_refresh_small", primary: false, fontSize: 25f);
            refreshBtn.name = "JianghuRefresh";
            closeBtn.transform.SetAsLastSibling();

            // 3 个同源母图页签（y=164..234，完整保留外圈亮金双边，切换页面零跳动）
            string[] tabTitles = { UiText.Get(UiTextIds.UI_JIANGHU_0006), UiText.Get(UiTextIds.UI_JIANGHU_0007), UiText.Get(UiTextIds.UI_JIANGHU_0008) };
            float[] tabXs = { 156f, 458f, 770f };
            float[] tabWs = { 299f, 309f, 309f };
            for (int i = 0; i < 3; i++)
            {
                var tab = (JianghuWindowTab)i;
                var btn = MasterButton(_frame, "JianghuTab_" + i, tabTitles[i],
                    tabXs[i], 164f, tabWs[i], 70f, () => SelectTab(tab),
                    "tab_normal", primary: false, fontSize: 28f);
                _tabButtons[i] = btn;
                _tabLabels[i] = btn.GetComponentInChildren<TMP_Text>(true);
                _tabImages[i] = btn.GetComponent<Image>();
            }

            // 中部同源双线金丝内框层（1388×580，按当前页签无缝切换 01/02/03 原生金框）
            _innerFrameImage = QdaoUguiFactory.CreateImage("JianghuInnerFrameBg", _frame,
                InnerFrameX, InnerFrameY, InnerFrameWidth, InnerFrameHeight,
                LoadMasterSprite("frame_tab1_challenge"));
            _innerFrameImage.type = _innerFrameImage.sprite != null && _innerFrameImage.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            _innerFrameImage.pixelsPerUnitMultiplier = 1f;
            _innerFrameImage.preserveAspect = false;
            _innerFrameImage.raycastTarget = false;

            _contentHost = QdaoUguiFactory.CreateRect("JianghuContentHost", _frame,
                InnerFrameX, InnerFrameY, InnerFrameWidth, InnerFrameHeight);

            // 底部淡墨山水状态条（精准落在母壳底部 154..1296, 827..896 内）
            _bannerText = StyledText(_frame, "JianghuBannerText", UiText.Get(UiTextIds.UI_JIANGHU_0009),
                194f, 836f, 1080f, 52f, 24f, DeepJade, QdaoUiTypographyRole.Heading);

            _clearBannerBtn = MasterButton(_frame, "JianghuOpenClearModal", UiText.Get(UiTextIds.UI_JIANGHU_0010),
                1304f, 828f, 224f, 66f, OpenClearModal,
                "btn_primary_compact", primary: true, fontSize: 26f);
            _clearBannerBtn.gameObject.SetActive(false);

            // 右栏底部状态反馈文字 + 母图原位左右金色云菱装饰线
            _statusDecorLeft = CreateMasterIcon(_frame, "StatusDecorLeft", "decor_note_line_left", 807f, 748f, 137f, 29f).gameObject;
            _statusDecorRight = CreateMasterIcon(_frame, "StatusDecorRight", "decor_note_line_right", 1313f, 748f, 149f, 29f).gameObject;
            _statusText = StyledText(_frame, "JianghuStatus", string.Empty,
                950f, 746f, 358f, 34f, 21f, MutedInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center);

            // 清风洗尘确认弹窗（1:1 对齐 04-popups-approved.png 底部 1055×460 弹窗）
            _clearOverlay = QdaoUguiFactory.CreateStretch("JianghuClearMarkOverlay", _root, Vector4.zero);
            _clearOverlay.gameObject.SetActive(false);
            var modalDim = _clearOverlay.gameObject.AddComponent<Image>();
            modalDim.color = ModalDim;
            modalDim.raycastTarget = true;

            var modalFrame = QdaoUguiFactory.CreateCenteredRect("JianghuClearModalFrame", _clearOverlay,
                ClearPopupWidth, ClearPopupHeight);
            var modalShell = LoadMasterSprite("popup_shell_clear") ?? LoadOptionalSkin("popup_frame") ?? Load("main_frame");
            var modalBg = QdaoUguiFactory.CreateImage("JianghuClearModalBg", modalFrame, 0f, 0f,
                ClearPopupWidth, ClearPopupHeight, modalShell);
            modalBg.type = modalShell != null && modalShell.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            modalBg.raycastTarget = false;
            Attribute.CharacterAttributeVisuals.DecorateTeamWindow(modalBg.rectTransform, ClearPopupWidth, ClearPopupHeight);
            if (plaqueSp != null)
                QdaoUguiFactory.CreateImage("ClearModalPlaque", modalFrame, (ClearPopupWidth - 460f) * 0.5f, -38f, 460f, 86f, plaqueSp, false).preserveAspect = true;

            var modalTitle = StyledText(modalFrame, "JianghuClearModalTitle", UiText.Get(UiTextIds.UI_JIANGHU_0011),
                320f, -18f, 415f, 48f, 32f, TitleCream, QdaoUiTypographyRole.Title, TextAlignmentOptions.Center);
            modalTitle.characterSpacing = 4f;

            var modalCloseBtn = closeSp != null
                ? QdaoUguiFactory.CreateArtButton("JianghuClearModalClose", modalFrame, ClearPopupWidth - 72f, -34f, 92f, 96f, closeSp, out var mcImg)
                : QdaoUguiFactory.CreateHitButton("JianghuClearModalClose", modalFrame, 960f, 24f, 78f, 78f);
            if (closeSp != null && modalCloseBtn.TryGetComponent<Image>(out var mci)) mci.preserveAspect = true;
            modalCloseBtn.onClick.AddListener(CloseClearModal);

            _clearSubtitleText = StyledText(modalFrame, "JianghuClearSubtitle", string.Empty,
                160f, 108f, 735f, 42f, 25f, RichInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

            // 左洗尘卡（普通银两洗尘）
            var silverCard = QdaoUguiFactory.CreateRect("ClearCardSilver", modalFrame, 100f, 168f, 418f, 162f);
            _clearSilverCardBg = QdaoUguiFactory.CreateImage("Bg", silverCard, 0f, 0f, 418f, 162f,
                LoadMasterSprite("card_writ_selected"));
            ApplySlicedIfBordered(_clearSilverCardBg);
            _clearSilverCheck = QdaoUguiFactory.CreateImage("Check", silverCard, 12f, 10f, 32f, 32f,
                LoadMasterSprite("badge_check_on"));
            _clearSilverCheck.preserveAspect = true;
            CreateMasterIcon(silverCard, "CoinsArt", "art_clear_coins", 28f, 34f, 126f, 108f);
            CreatePillWithText(silverCard, "SilverTag", "pill_tier_gold", 168f, 18f, 222f, 38f, UiText.Get(UiTextIds.UI_JIANGHU_0012), 22f, RichInk);
            _clearSilverCardDesc = StyledText(silverCard, "Desc", UiText.Get(UiTextIds.UI_JIANGHU_0013),
                172f, 64f, 232f, 84f, 21f, BodyInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.TopLeft, wrap: true);

            // 右洗尘卡（清风洗尘符）
            var charmCard = QdaoUguiFactory.CreateRect("ClearCardCharm", modalFrame, 538f, 168f, 418f, 162f);
            _clearCharmCardBg = QdaoUguiFactory.CreateImage("Bg", charmCard, 0f, 0f, 418f, 162f,
                LoadMasterSprite("card_writ_normal"));
            ApplySlicedIfBordered(_clearCharmCardBg);
            _clearCharmCheck = QdaoUguiFactory.CreateImage("Check", charmCard, 12f, 10f, 32f, 32f,
                LoadMasterSprite("badge_check_off"));
            _clearCharmCheck.preserveAspect = true;
            CreateMasterIcon(charmCard, "CharmArt", "art_clear_charm", 46f, 20f, 96f, 118f);
            CreatePillWithText(charmCard, "CharmTag", "pill_tier_gold", 168f, 18f, 222f, 38f, UiText.Get(UiTextIds.UI_JIANGHU_0014), 22f, RichInk);
            _clearCharmCardDesc = StyledText(charmCard, "Desc", UiText.Get(UiTextIds.UI_JIANGHU_0015),
                172f, 64f, 232f, 84f, 21f, BodyInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.TopLeft, wrap: true);

            // 弹窗底部三联手绘按钮
            _clearSilverBtn = MasterButton(modalFrame, "JianghuClearSilver", UiText.Get(UiTextIds.UI_JIANGHU_0016),
                86f, 360f, 356f, 60f, () => ExecuteClearMark(global::JianghuClearMarkMode.Silver),
                "btn_primary_ornate", primary: true, fontSize: 24f);
            _clearSilverBtnLabel = _clearSilverBtn.GetComponentInChildren<TMP_Text>(true);

            _clearCharmBtn = MasterButton(modalFrame, "JianghuClearCharm", UiText.Get(UiTextIds.UI_JIANGHU_0014),
                456f, 360f, 306f, 60f, () => ExecuteClearMark(global::JianghuClearMarkMode.ItemCharm),
                "btn_primary_ornate", primary: true, fontSize: 24f);
            _clearCharmBtnLabel = _clearCharmBtn.GetComponentInChildren<TMP_Text>(true);

            _clearBuyCharmBtn = MasterButton(modalFrame, "JianghuBuyCharm", UiText.Get(UiTextIds.UI_JIANGHU_0017),
                456f, 360f, 306f, 60f, () => JumpToSpiritShop(JianghuModels.SpiritShopGoodsClearCharm),
                "btn_primary_ornate", primary: true, fontSize: 24f);
            _clearBuyCharmBtn.gameObject.SetActive(false);

            MasterButton(modalFrame, "JianghuClearCancel", UiText.Get(UiTextIds.UI_JIANGHU_0018),
                776f, 360f, 196f, 60f, CloseClearModal,
                "btn_secondary_ornate", primary: false, fontSize: 24f);
        }

        public void Bind(JianghuClient client)
        {
            if (_client == client) return;
            if (_client != null) _client.Changed -= HandleClientChanged;
            _client = client;
            if (_client != null) _client.Changed += HandleClientChanged;
            if (IsVisible) Render();
        }

        public void Show(JianghuWindowTab initialTab = JianghuWindowTab.Challenge, ulong prefillTargetPlayerId = 0)
        {
            if (_root == null) return;
            ApplySafeArea();
            CloseClearModal();
            _activeTab = initialTab;
            if (prefillTargetPlayerId != 0)
                _draftTargetPlayerId = prefillTargetPlayerId.ToString(CultureInfo.InvariantCulture);
            _root.gameObject.SetActive(true);
            _client?.RefreshAll(force: true);
            Render();
        }

        public void Hide()
        {
            if (_root == null) return;
            bool wasVisible = _root.gameObject.activeSelf;
            CloseClearModal();
            _root.gameObject.SetActive(false);
            if (wasVisible)
            {
                EventSystem.current?.SetSelectedGameObject(null);
                Closed?.Invoke();
            }
        }

        public void TickCountdown(float unscaledTime)
        {
            if (!IsVisible || _client == null) return;
            if (unscaledTime - _lastCountdownRenderTime < 1.0f) return;
            _lastCountdownRenderTime = unscaledTime;
            RefreshHeaderAndBanner();
            if (_activeTab == JianghuWindowTab.Challenge && _activeInvitesHost != null && _client.ActiveInvites.Count > 0)
                RebuildActiveInvitesList();
        }

        public void Render()
        {
            if (_disposed || _root == null || !_root.gameObject.activeSelf) return;
            ApplySafeArea();
            RefreshHeaderAndBanner();
            RefreshTabStyles();
            RebuildActiveTab();
            RefreshClearModal();
            UpdateStatusLine();
        }

        private void HandleClientChanged()
        {
            if (_disposed || !IsVisible) return;
            Render();
        }

        private void SelectTab(JianghuWindowTab tab)
        {
            if (_activeTab == tab) return;
            _activeTab = tab;
            if (tab == JianghuWindowTab.Grudges) _client?.RequestGrudges(false);
            else if (tab == JianghuWindowTab.GuildWall) _client?.RequestGuildWall(false);
            Render();
        }

        private void RefreshHeaderAndBanner()
        {
            var profile = _client?.Profile;
            ulong silver = profile?.SilverBalance ?? 0;
            uint goldWrits = profile?.GoldWritItemCount ?? 0;
            uint clearCharms = profile?.ClearCharmItemCount ?? 0;

            _silverText.text = UiText.Format(UiTextIds.GAME_PLAYERFEATURES_0001,silver.ToString("N0", CultureInfo.InvariantCulture));
            _goldWritText.text = UiText.Format(UiTextIds.UI_JIANGHU_0019,goldWrits.ToString(CultureInfo.InvariantCulture));
            _clearCharmText.text = UiText.Format(UiTextIds.UI_JIANGHU_0020,clearCharms.ToString(CultureInfo.InvariantCulture));

            bool refuse = profile != null && profile.DuelRefuseStrangers;
            if (_peaceToggleLabel != null)
            {
                _peaceToggleLabel.text = refuse ? UiText.Get(UiTextIds.GAME_GUILD_0221) : UiText.Get(UiTextIds.UI_JIANGHU_0005);
                _peaceToggleLabel.color = refuse ? JadeAccent : DangerRed;
            }
            _peaceToggleBtn.interactable = _client != null && _client.Ready && !_client.WritePending && !_client.InBattle;

            ulong nowMs = _client?.EstimatedServerNowMs ?? 0;
            uint markRem = profile != null && profile.HasActiveDefeatMark
                ? JianghuModels.RemainingSeconds(profile.DefeatMarkExpiresAtMs, nowMs)
                : 0;
            uint clearRem = profile != null && profile.HasActiveClearBadge
                ? JianghuModels.RemainingSeconds(profile.ClearBadgeExpiresAtMs, nowMs)
                : 0;

            bool showDefeat = profile != null && profile.HasActiveDefeatMark && markRem > 0;
            bool showClear = !showDefeat && profile != null && profile.HasActiveClearBadge && clearRem > 0;

            if (showDefeat)
            {
                _bannerText.text = UiText.Format(UiTextIds.UI_JIANGHU_0021,JianghuModels.FormatDefeatMark(profile),JianghuModels.FormatMinutesSeconds(markRem));
                _bannerText.color = DangerRed;
                _clearBannerBtn.gameObject.SetActive(true);
                _clearBannerBtn.interactable = _client != null && _client.Ready && !_client.WritePending && !_client.InBattle;
            }
            else if (showClear)
            {
                _bannerText.text = UiText.Format(UiTextIds.UI_JIANGHU_0021,JianghuModels.FormatClearBadge(),JianghuModels.FormatMinutesSeconds(clearRem));
                _bannerText.color = GoldInk;
                _clearBannerBtn.gameObject.SetActive(false);
            }
            else
            {
                _bannerText.text = UiText.Get(UiTextIds.UI_JIANGHU_0022);
                _bannerText.color = DeepJade;
                _clearBannerBtn.gameObject.SetActive(false);
            }
        }

        private void RefreshTabStyles()
        {
            Sprite selSprite = LoadMasterSprite("tab_selected") ?? LoadOptionalSkin("tab_selected") ?? Load("tab_selected");
            Sprite normSprite = LoadMasterSprite("tab_normal") ?? LoadOptionalSkin("tab_normal") ?? Load("tab_normal");

            for (int i = 0; i < 3; i++)
            {
                bool selected = (int)_activeTab == i;
                var sprite = selected ? selSprite : normSprite;
                if (_tabImages[i] != null && sprite != null)
                {
                    _tabImages[i].sprite = sprite;
                    ApplySlicedIfBordered(_tabImages[i]);
                }
                if (_tabLabels[i] != null)
                {
                    _tabLabels[i].color = selected ? TabCream : RichInk;
                    QdaoUguiTheme.ApplyTypography(_tabLabels[i], selected ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
                }
            }

            if (_innerFrameImage != null)
            {
                string frameKey = _activeTab switch
                {
                    JianghuWindowTab.Grudges => "frame_tab2_grudges",
                    JianghuWindowTab.GuildWall => "frame_tab3_guild_wall",
                    _ => "frame_tab1_challenge",
                };
                var frameSprite = LoadMasterSprite(frameKey);
                if (frameSprite != null) _innerFrameImage.sprite = frameSprite;
            }
        }

        private void RebuildActiveTab()
        {
            _activeInvitesHost = null;
            Clear(_contentHost);

            bool isChallenge = _activeTab == JianghuWindowTab.Challenge;
            if (_statusText != null) _statusText.gameObject.SetActive(isChallenge);
            if (_statusDecorLeft != null) _statusDecorLeft.SetActive(isChallenge);
            if (_statusDecorRight != null) _statusDecorRight.SetActive(isChallenge);

            if (_client == null || !_client.IsSupported)
            {
                StyledText(_contentHost, "UnsupportedNotice", JianghuClient.UnsupportedMessage,
                    120f, 220f, InnerFrameWidth - 240f, 100f, 28f, MutedInk,
                    QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            switch (_activeTab)
            {
                case JianghuWindowTab.Challenge:
                    BuildChallengeTab();
                    break;
                case JianghuWindowTab.Grudges:
                    BuildGrudgesTab();
                    break;
                case JianghuWindowTab.GuildWall:
                    BuildGuildWallTab();
                    break;
            }
        }

        private void BuildChallengeTab()
        {
            // 左栏坐标全部以 _contentHost (原点 153, 238) 为基准，1:1 映射 01-challenge-approved.png
            // 目标玩家 ID
            StyledText(_contentHost, "LabelTargetId", UiText.Get(UiTextIds.UI_JIANGHU_0023),
                52f, 21f, 320f, 38f, 28f, RichInk, QdaoUiTypographyRole.Heading);

            var targetInput = CreateMasterInputField("TargetPlayerIdInput", _contentHost,
                52f, 65f, 485f, 48f, UiText.Get(UiTextIds.UI_JIANGHU_0024), 20);
            targetInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            targetInput.text = _draftTargetPlayerId;
            targetInput.onValueChanged.AddListener(v => _draftTargetPlayerId = v ?? string.Empty);

            var teamClient = TeamUiRoot.Instance?.Client;
            bool inSquad = teamClient != null && teamClient.HasTeam && teamClient.Snapshot.Members.Count >= 2;
            string squadHint = inSquad
                ? UiText.Format(UiTextIds.UI_JIANGHU_0025,teamClient.Snapshot.Members.Count)
                : UiText.Get(UiTextIds.UI_JIANGHU_0026);
            StyledText(_contentHost, "LabelSquadHint", squadHint,
                52f, 122f, 485f, 28f, 20f, inSquad ? JadeAccent : MutedInk, QdaoUiTypographyRole.Body);

            StyledText(_contentHost, "LabelMembersId", UiText.Get(UiTextIds.UI_JIANGHU_0027),
                52f, 157f, 420f, 38f, 27f, RichInk, QdaoUiTypographyRole.Heading);

            var membersInput = CreateMasterInputField("TargetSquadMembersInput", _contentHost,
                52f, 201f, 485f, 49f, UiText.Get(UiTextIds.UI_JIANGHU_0028), 80);
            membersInput.text = _draftTargetMembers;
            membersInput.onValueChanged.AddListener(v => _draftTargetMembers = v ?? string.Empty);

            // 两张同源手绘战书选择卡（普通战书 + 金帖生死状）
            var profile = _client.Profile;
            ulong silverCost = profile != null && profile.SilverWritCost > 0
                ? profile.SilverWritCost
                : JianghuModels.DefaultSilverWritCost;
            uint goldCount = profile?.GoldWritItemCount ?? 0;

            BuildWritTierCard(_contentHost, 34f, 268f, 262f, 213f,
                global::Match.JianghuWritTier.Silver,
                UiText.Get(UiTextIds.UI_JIANGHU_0029),
                UiText.Format(UiTextIds.UI_GAMEPLAY_0776,silverCost.ToString(CultureInfo.InvariantCulture)),
                "art_writ_silver_envelope", "icon_silver_coin");

            BuildWritTierCard(_contentHost, 303f, 268f, 256f, 213f,
                global::Match.JianghuWritTier.GoldItem,
                UiText.Get(UiTextIds.UI_JIANGHU_0030),
                UiText.Format(UiTextIds.UI_JIANGHU_0031,goldCount.ToString(CultureInfo.InvariantCulture)),
                "art_writ_gold_scroll", "icon_gold_writ");

            bool busy = _client.WritePending || _client.InBattle || !_client.Ready;
            var sendBtn = MasterButton(_contentHost, "JianghuSendInviteBtn", UiText.Get(UiTextIds.UI_JIANGHU_0006),
                40f, 496f, 265f, 66f, HandleSendInviteClicked,
                "btn_primary_ornate", primary: true, fontSize: 28f);
            sendBtn.interactable = !busy;

            var buyGoldBtn = MasterButton(_contentHost, "JianghuBuyGoldWritBtn", UiText.Get(UiTextIds.UI_JIANGHU_0032),
                320f, 498f, 243f, 61f, () => JumpToSpiritShop(JianghuModels.SpiritShopGoodsGoldWrit),
                "btn_secondary_ornate", primary: false, fontSize: 24f);
            buyGoldBtn.interactable = _openSpiritShopAction != null;

            // 右栏独立挂载，确保 1 秒倒计时刷新绝不销毁左侧输入框
            _activeInvitesHost = QdaoUguiFactory.CreateRect("ActiveInvitesHost", _contentHost,
                596f, 0f, 792f, InnerFrameHeight);
            RebuildActiveInvitesList();
        }

        private void BuildWritTierCard(
            RectTransform parent,
            float x,
            float y,
            float w,
            float h,
            global::Match.JianghuWritTier tier,
            string title,
            string costText,
            string artKey,
            string costIconKey)
        {
            bool selected = _selectedWritTier == tier;
            var rect = QdaoUguiFactory.CreateRect("WritTier_" + tier, parent, x, y, w, h);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.sprite = LoadMasterSprite(selected ? "card_writ_selected" : "card_writ_normal");
            ApplySlicedIfBordered(bg);
            bg.raycastTarget = true;

            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() =>
            {
                _selectedWritTier = tier;
                RebuildActiveTab();
            });

            var chk = QdaoUguiFactory.CreateImage("CheckBadge", rect, 12f, 12f, 34f, 34f,
                LoadMasterSprite(selected ? "badge_check_on" : "badge_check_off"));
            chk.preserveAspect = true;
            chk.raycastTarget = false;

            CreateMasterIcon(rect, "WritArt", artKey, (w - 150f) * 0.5f, 10f, 150f, 96f);

            StyledText(rect, "WritTitle", title, 12f, 112f, w - 24f, 36f,
                25f, RichInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

            var pill = QdaoUguiFactory.CreateImage("CostPill", rect, (w - 214f) * 0.5f, 154f, 214f, 42f,
                LoadMasterSprite("pill_cost"));
            ApplySlicedIfBordered(pill);
            pill.raycastTarget = false;

            bool compactCost = costText != null && costText.Length > 6;
            CreateMasterIcon(pill.transform, "CostIcon", costIconKey, compactCost ? 16f : 32f, 9f, 28f, 24f);
            StyledText(pill.transform, "CostLabel", costText, compactCost ? 46f : 62f, 0f, compactCost ? 156f : 124f, 42f,
                compactCost ? 19.5f : 21.5f, RichInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
        }

        private void RebuildActiveInvitesList()
        {
            if (_activeInvitesHost == null || _client == null) return;
            Clear(_activeInvitesHost);

            bool busy = _client.WritePending || _client.InBattle || !_client.Ready;
            int count = _client.ActiveInvites.Count;

            // 标题落在母图右框左上菱形徽记正右侧（x=644-596=48, y=254-238=16）
            string headingText = count > 0 ? UiText.Format(UiTextIds.UI_JIANGHU_0033,count.ToString(CultureInfo.InvariantCulture)) : UiText.Get(UiTextIds.UI_JIANGHU_0034);
            StyledText(_activeInvitesHost, "ActiveInvitesHeading", headingText,
                50f, 16f, 520f, 38f, 30f, DeepJade, QdaoUiTypographyRole.Heading);

            // 装饰滚动条（含同源玉绿滑块，对齐 01-challenge-approved.png）
            CreateMasterIcon(_activeInvitesHost, "InvitesScrollTrack", "scrollbar_track", 752f, 66f, 23f, 488f, preserveAspect: false);
            CreateMasterIcon(_activeInvitesHost, "InvitesScrollThumb", "scrollbar_thumb", 755f, 95f, 17f, 98f, preserveAspect: false);

            if (count == 0)
            {
                StyledText(_activeInvitesHost, "EmptyInvitesHint",
                    UiText.Get(UiTextIds.UI_JIANGHU_0035),
                    36f, 210f, 692f, 110f, 22f, MutedInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            const float rowW = 722f;
            const float rowH = 200f;
            const float rowPitch = 209f;
            var scrollContent = CreateVerticalScroll(_activeInvitesHost, "ActiveInvitesScroll",
                23f, 66f, rowW, 438f, count * rowPitch);

            ulong nowMs = _client.EstimatedServerNowMs;
            ulong myId = _client.PlayerId;

            for (int i = 0; i < count; i++)
            {
                var inv = _client.ActiveInvites[i];
                var row = QdaoUguiFactory.CreateRect("ActiveInvite_" + inv.DuelInviteId, scrollContent,
                    0f, i * rowPitch, rowW, rowH);
                var rowBg = QdaoUguiFactory.CreateImage("RowBg", row, 0f, 0f, rowW, rowH,
                    LoadMasterSprite("invite_row_bg"));
                ApplySlicedIfBordered(rowBg);
                rowBg.raycastTarget = false;

                bool isGold = inv.WritTier == global::Match.JianghuWritTier.GoldItem;
                string tierText = $"{JianghuModels.FormatWritShort(inv.WritTier)} · {inv.TeamSize}V{inv.TeamSize}";
                CreatePillWithText(row, "TierPill", isGold ? "pill_tier_gold" : "pill_tier_jade",
                    20f, 14f, 204f, 42f, tierText, 22f, isGold ? GoldInk : DeepJade);

                uint remSec = JianghuModels.RemainingSeconds(JianghuModels.InviteDeadlineMs(inv), nowMs);
                StyledText(row, "Countdown", remSec > 0 ? UiText.Format(UiTextIds.UI_JIANGHU_0036,remSec) : UiText.Get(UiTextIds.UI_JIANGHU_0037),
                    516f, 16f, 184f, 36f, 22f, DangerRed, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineRight);

                // 对阵双方头像环与姓名
                CreateAvatarMedallion(row, "ChallengerAvatar", 24f, 64f, 58f,
                    SafeName(inv.ChallengerCaptainName, inv.ChallengerCaptainId));
                StyledText(row, "ChallengerName", SafeName(inv.ChallengerCaptainName, inv.ChallengerCaptainId),
                    90f, 74f, 134f, 38f, 23f, RichInk, QdaoUiTypographyRole.Heading);

                StyledText(row, "VsLabel", UiText.Get(UiTextIds.UI_JIANGHU_0038),
                    224f, 74f, 36f, 38f, 23f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

                CreateAvatarMedallion(row, "TargetAvatar", 266f, 64f, 58f,
                    SafeName(inv.TargetCaptainName, inv.TargetCaptainId));
                StyledText(row, "TargetName", SafeName(inv.TargetCaptainName, inv.TargetCaptainId),
                    332f, 74f, 140f, 38f, 23f, RichInk, QdaoUiTypographyRole.Heading);

                CreateHairline(row, "VsDivider", 502f, 76f, 1.5f, 34f);

                string shortState = inv.State == global::Match.JianghuDuelInviteState.PendingTarget
                    ? UiText.Get(UiTextIds.UI_JIANGHU_0039)
                    : (inv.State == global::Match.JianghuDuelInviteState.AwaitingTargetTeam
                        ? UiText.Get(UiTextIds.UI_JIANGHU_0040)
                        : JianghuModels.FormatInviteState(inv.State));
                CreatePillWithText(row, "StatePill", "pill_state_sand",
                    524f, 72f, 174f, 42f, shortState, 19f, MutedInk);

                // 底部进度与操作按钮
                string progressText = inv.TeamSize > 1
                    ? FormatShortSquadProgress(inv)
                    : UiText.Get(UiTextIds.UI_JIANGHU_0041);
                StyledText(row, "SquadProgress", progressText,
                    24f, 142f, 250f, 36f, 21f, BodyInk, QdaoUiTypographyRole.Body);

                var actionKind = JianghuModels.InviteNeedsMyAction(inv, myId);
                ulong inviteId = inv.DuelInviteId;
                if (actionKind == JianghuInviteActionKind.CaptainRespond)
                {
                    var acceptBtn = MasterButton(row, "AcceptInvite_" + inviteId, UiText.Get(UiTextIds.UI_JIANGHU_0042),
                        282f, 132f, 210f, 54f, () => _client?.RespondDuelInvite(inviteId, true),
                        "btn_primary_compact", primary: true, fontSize: 24f);
                    acceptBtn.interactable = !busy;

                    var declineBtn = MasterButton(row, "DeclineInvite_" + inviteId, UiText.Get(UiTextIds.UI_GUILD_0100),
                        504f, 132f, 196f, 54f, () => _client?.RespondDuelInvite(inviteId, false),
                        "btn_secondary_compact", primary: false, fontSize: 24f);
                    declineBtn.interactable = !busy;
                }
                else if (actionKind == JianghuInviteActionKind.MemberConfirm)
                {
                    var agreeBtn = MasterButton(row, "ConfirmMember_" + inviteId, UiText.Get(UiTextIds.UI_JIANGHU_0043),
                        282f, 132f, 210f, 54f, () => _client?.ConfirmTeamMember(inviteId, true),
                        "btn_primary_compact", primary: true, fontSize: 24f);
                    agreeBtn.interactable = !busy;

                    var abortBtn = MasterButton(row, "AbortMember_" + inviteId, UiText.Get(UiTextIds.UI_JIANGHU_0044),
                        504f, 132f, 196f, 54f, () => _client?.ConfirmTeamMember(inviteId, false),
                        "btn_danger_compact", primary: true, fontSize: 24f);
                    abortBtn.interactable = !busy;
                }
                else
                {
                    StyledText(row, "WaitHint", UiText.Get(UiTextIds.UI_JIANGHU_0045),
                        282f, 142f, 418f, 36f, 20f, MutedInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineRight);
                }
            }
        }

        private void BuildGrudgesTab()
        {
            CreateMasterIcon(_contentHost, "GrudgesScrollTrack", "scrollbar_track", 1344f, 20f, 23f, 538f, preserveAspect: false);
            CreateMasterIcon(_contentHost, "GrudgesScrollThumb", "scrollbar_thumb", 1347f, 52f, 17f, 108f, preserveAspect: false);

            if (_client.Grudges.Count == 0)
            {
                StyledText(_contentHost, "EmptyGrudges",
                    _client.GrudgesPending
                        ? UiText.Get(UiTextIds.UI_JIANGHU_0046)
                        : UiText.Get(UiTextIds.UI_JIANGHU_0047),
                    100f, 210f, InnerFrameWidth - 220f, 120f, 24f, MutedInk,
                    QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            const float rowW = 1312f;
            const float rowH = 160f;
            const float rowPitch = 170f;
            var scrollContent = CreateVerticalScroll(_contentHost, "GrudgesScroll",
                22f, 20f, rowW, 540f, _client.Grudges.Count * rowPitch);
            bool busy = _client.WritePending || _client.InBattle || !_client.Ready;

            for (int i = 0; i < _client.Grudges.Count; i++)
            {
                var g = _client.Grudges[i];
                var row = QdaoUguiFactory.CreateRect("GrudgeRow_" + g.PeerPlayerId, scrollContent,
                    0f, i * rowPitch, rowW, rowH);
                var bg = QdaoUguiFactory.CreateImage("RowBg", row, 0f, 0f, rowW, rowH,
                    LoadMasterSprite("grudge_row_bg"));
                ApplySlicedIfBordered(bg);
                bg.raycastTarget = false;

                string peerName = SafeName(g.PeerName, g.PeerPlayerId);
                CreateAvatarMedallion(row, "PeerAvatar", 24f, 20f, 118f, peerName);

                StyledText(row, "PeerName", peerName, 160f, 24f, 188f, 40f, 28f, DeepJade, QdaoUiTypographyRole.Heading);
                StyledText(row, "PeerId", $"ID {g.PeerPlayerId.ToString(CultureInfo.InvariantCulture)}",
                    160f, 70f, 188f, 30f, 20f, MutedInk, QdaoUiTypographyRole.Body);
                StyledText(row, "PeerOnline", g.PeerOnline ? UiText.Get(UiTextIds.UI_JIANGHU_0048) : UiText.Get(UiTextIds.UI_JIANGHU_0049),
                    160f, 106f, 140f, 30f, 20f, g.PeerOnline ? JadeAccent : MutedInk, QdaoUiTypographyRole.Heading);

                CreateHairline(row, "RowSep", 358f, 22f, 1.5f, 116f);

                string recordLine = UiText.Format(UiTextIds.UI_JIANGHU_0050,g.Wins,g.Losses,g.Draws);
                StyledText(row, "RecordLine", recordLine, 386f, 30f, 230f, 40f, 26f, RichInk, QdaoUiTypographyRole.Heading);

                string streakBadge = JianghuModels.FormatStreakBadge(g.WinStreak, g.LoseStreak);
                if (!string.IsNullOrEmpty(streakBadge))
                {
                    bool isHot = g.WinStreak >= JianghuModels.StreakHighlightThreshold;
                    CreatePillWithText(row, "StreakBadge", "badge_streak_gold",
                        622f, 26f, 204f, 46f, streakBadge, 21f, isHot ? DangerRed : GoldInk);
                }

                ulong latestBattleId = 0;
                string latestText;
                if (g.RecentLogs.Count > 0 && g.RecentLogs[0] != null)
                {
                    var latest = g.RecentLogs[0];
                    latestBattleId = latest.BattleId;
                    latestText = UiText.Format(UiTextIds.UI_JIANGHU_0051,JianghuModels.FormatWritShort(latest.WritTier),latest.TeamSize,latest.TeamSize,JianghuModels.FormatOutcome(latest.OutcomeForSelf),latest.TotalRounds);
                }
                else
                {
                    latestText = UiText.Get(UiTextIds.UI_JIANGHU_0052);
                }
                CreatePillWithText(row, "RecentPill", "pill_state_sand",
                    384f, 88f, 444f, 44f, latestText, 19f, BodyInk);

                ulong peerId = g.PeerPlayerId;
                if (latestBattleId != 0 && _playReplayAction != null)
                {
                    var replayBtn = MasterButton(row, "GrudgeReplay_" + latestBattleId, UiText.Get(UiTextIds.UI_JIANGHU_0053),
                        848f, 50f, 122f, 60f, () => _playReplayAction(latestBattleId),
                        "btn_refresh_small", primary: false, fontSize: 23f);
                    replayBtn.interactable = !_client.InBattle;
                }

                var rematchBtn = MasterButton(row, "GrudgeRematch_" + peerId, UiText.Get(UiTextIds.UI_JIANGHU_0054),
                    978f, 50f, 168f, 60f, () =>
                    {
                        _draftTargetPlayerId = peerId.ToString(CultureInfo.InvariantCulture);
                        _activeTab = JianghuWindowTab.Challenge;
                        Render();
                    }, "btn_primary_compact", primary: true, fontSize: 23f);
                rematchBtn.interactable = !busy;

                var dismissBtn = MasterButton(row, "GrudgeDismiss_" + peerId, UiText.Get(UiTextIds.UI_JIANGHU_0055),
                    1154f, 50f, 144f, 60f, () => _client?.DismissGrudge(peerId),
                    "btn_secondary_compact", primary: false, fontSize: 22f);
                dismissBtn.interactable = !busy;
            }
        }

        private void BuildGuildWallTab()
        {
            var wall = _client.GuildWall;
            if (wall == null || wall.GuildId == 0)
            {
                string hint = !string.IsNullOrEmpty(_client.GuildWallHint)
                    ? _client.GuildWallHint
                    : (_client.GuildWallPending ? UiText.Get(UiTextIds.UI_JIANGHU_0056) : UiText.Get(UiTextIds.UI_JIANGHU_0057));
                StyledText(_contentHost, "GuildWallEmpty", hint,
                    120f, 220f, InnerFrameWidth - 240f, 100f, 25f, MutedInk,
                    QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            // 左栏：宿敌帮派榜（x=0..412，对齐 frame_tab3_guild_wall 左金框）
            StyledText(_contentHost, "GuildRivalsTitle", UiText.Format(UiTextIds.UI_JIANGHU_0058,wall.Rivals.Count.ToString(CultureInfo.InvariantCulture)),
                54f, 16f, 330f, 38f, 28f, DeepJade, QdaoUiTypographyRole.Heading);
            CreateMasterIcon(_contentHost, "RivalsScrollTrack", "scrollbar_track", 374f, 68f, 20f, 490f, preserveAspect: false);
            CreateMasterIcon(_contentHost, "RivalsScrollThumb", "scrollbar_thumb", 377f, 98f, 14f, 96f, preserveAspect: false);

            if (wall.Rivals.Count == 0)
            {
                StyledText(_contentHost, "NoRivalsHint", UiText.Get(UiTextIds.UI_JIANGHU_0059),
                    28f, 200f, 340f, 80f, 21f, MutedInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
            }
            else
            {
                var rScroll = CreateVerticalScroll(_contentHost, "GuildRivalsScroll",
                    18f, 68f, 350f, 490f, wall.Rivals.Count * 144f);
                for (int i = 0; i < wall.Rivals.Count; i++)
                {
                    var r = wall.Rivals[i];
                    var card = QdaoUguiFactory.CreateRect("GuildRival_" + r.RivalGuildId, rScroll, 0f, i * 144f, 348f, 134f);
                    var img = QdaoUguiFactory.CreateImage("CardBg", card, 0f, 0f, 348f, 134f,
                        LoadMasterSprite("guild_rival_card"));
                    ApplySlicedIfBordered(img);
                    img.raycastTarget = false;

                    string gName = SafeName(r.RivalGuildName, r.RivalGuildId);
                    CreateAvatarMedallion(card, "GuildEmblem", 18f, 19f, 96f, gName);
                    StyledText(card, "GuildName", gName, 128f, 24f, 204f, 38f, 26f, DeepJade, QdaoUiTypographyRole.Heading);
                    StyledText(card, "GuildRecord", UiText.Format(UiTextIds.UI_JIANGHU_0050,r.Wins,r.Losses,r.Draws),
                        128f, 74f, 204f, 34f, 21f, DangerRed, QdaoUiTypographyRole.Body);
                }
            }

            // 右栏：近 20 场帮派战绩（x=428..1388，对齐 frame_tab3_guild_wall 右金框）
            StyledText(_contentHost, "GuildRecordsTitle", UiText.Format(UiTextIds.UI_JIANGHU_0060,wall.RecentRecords.Count.ToString(CultureInfo.InvariantCulture)),
                482f, 16f, 520f, 38f, 28f, DeepJade, QdaoUiTypographyRole.Heading);
            CreateMasterIcon(_contentHost, "RecordsScrollTrack", "scrollbar_track", 1348f, 122f, 20f, 434f, preserveAspect: false);
            CreateMasterIcon(_contentHost, "RecordsScrollThumb", "scrollbar_thumb", 1351f, 152f, 14f, 92f, preserveAspect: false);

            // 表头暖米色条（对齐 03-guild-wall-approved.png 5 列）
            var hdrBar = QdaoUguiFactory.CreateImage("RecordsHeaderBar", _contentHost,
                448f, 68f, 892f, 46f, LoadMasterSprite("table_header_bar"));
            ApplySlicedIfBordered(hdrBar);
            hdrBar.raycastTarget = false;
            StyledText(hdrBar.transform, "ColOutcome", UiText.Get(UiTextIds.UI_JIANGHU_0061), 12f, 0f, 80f, 46f, 21f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            StyledText(hdrBar.transform, "ColGuild", UiText.Get(UiTextIds.UI_JIANGHU_0062), 104f, 0f, 136f, 46f, 21f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            StyledText(hdrBar.transform, "ColTier", UiText.Get(UiTextIds.UI_JIANGHU_0063), 248f, 0f, 148f, 46f, 21f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            StyledText(hdrBar.transform, "ColCaptains", UiText.Get(UiTextIds.UI_JIANGHU_0064), 408f, 0f, 268f, 46f, 21f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            StyledText(hdrBar.transform, "ColRounds", UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0059), 682f, 0f, 82f, 46f, 21f, MutedInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

            if (wall.RecentRecords.Count == 0)
            {
                StyledText(_contentHost, "NoRecordsHint", UiText.Get(UiTextIds.UI_JIANGHU_0065),
                    474f, 230f, 840f, 90f, 22f, MutedInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
                return;
            }

            const float recH = 98f;
            var lScroll = CreateVerticalScroll(_contentHost, "GuildRecordsScroll",
                448f, 120f, 892f, 438f, wall.RecentRecords.Count * recH);

            for (int i = 0; i < wall.RecentRecords.Count; i++)
            {
                var rec = wall.RecentRecords[i];
                var row = QdaoUguiFactory.CreateRect("GuildRec_" + rec.BattleId, lScroll, 0f, i * recH, 892f, recH);

                // 八角手绘胜/负/平印章
                string sealKey = rec.OutcomeForGuild == 1 ? "seal_win" : (rec.OutcomeForGuild == 2 ? "seal_lose" : "seal_draw");
                CreateMasterIcon(row, "OutcomeSeal", sealKey, 16f, 25f, 70f, 46f);

                StyledText(row, "RivalName", SafeName(rec.RivalGuildName, rec.RivalGuildId),
                    102f, 28f, 140f, 40f, 23f, RichInk, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

                bool isGold = rec.WritTier == (uint)global::Match.JianghuWritTier.GoldItem;
                CreatePillWithText(row, "RecTier", isGold ? "pill_tier_gold" : "pill_tier_jade",
                    248f, 30f, 148f, 38f,
                    $"{JianghuModels.FormatWritShort(rec.WritTier)} · {rec.TeamSize}V{rec.TeamSize}",
                    19f, isGold ? GoldInk : DeepJade);

                StyledText(row, "Captains", UiText.Format(UiTextIds.UI_JIANGHU_0066,CaptainName(rec.OurCaptainName),CaptainName(rec.RivalCaptainName)),
                    406f, 28f, 272f, 40f, 20f, BodyInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center);

                StyledText(row, "Rounds", UiText.Format(UiTextIds.UI_BATTLE_0272,rec.TotalRounds),
                    680f, 28f, 86f, 40f, 21f, RichInk, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center);

                ulong battleId = rec.BattleId;
                if (battleId != 0 && _playReplayAction != null)
                {
                    var btn = MasterButton(row, "GuildReplay_" + battleId, UiText.Get(UiTextIds.UI_JIANGHU_0053),
                        772f, 22f, 114f, 52f, () => _playReplayAction(battleId),
                        "btn_replay_jade", primary: true, fontSize: 22f);
                    btn.interactable = !_client.InBattle;
                }

                if (i + 1 < wall.RecentRecords.Count)
                    CreateHairline(row, "RowBottomRule", 12f, recH - 2f, 868f, 1.5f);
            }
        }

        private void HandlePeaceToggleClicked()
        {
            if (_client == null) return;
            bool next = !(_client.Profile?.DuelRefuseStrangers ?? false);
            _client.SetRefuseStrangers(next);
        }

        private void HandleSendInviteClicked()
        {
            if (_client == null) return;
            string raw = (_draftTargetPlayerId ?? string.Empty).Trim();
            if (!ulong.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out ulong targetId) || targetId == 0)
            {
                _statusText.text = UiText.Get(UiTextIds.UI_JIANGHU_0067);
                _statusText.color = DangerRed;
                return;
            }

            List<ulong> challengerIds = null;
            List<ulong> targetIds = null;
            var teamClient = TeamUiRoot.Instance?.Client;
            if (teamClient != null && teamClient.HasTeam && teamClient.Snapshot.Members.Count >= 2)
            {
                challengerIds = new List<ulong>(teamClient.Snapshot.Members.Count);
                for (int i = 0; i < teamClient.Snapshot.Members.Count; i++)
                {
                    var m = teamClient.Snapshot.Members[i];
                    if (m != null && m.PlayerId != 0) challengerIds.Add(m.PlayerId);
                }
                targetIds = new List<ulong> { targetId };
                if (!string.IsNullOrWhiteSpace(_draftTargetMembers))
                {
                    var parts = _draftTargetMembers.Split(new[] { ',', '，', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (ulong.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong mid)
                            && mid != 0 && !targetIds.Contains(mid))
                        {
                            targetIds.Add(mid);
                        }
                    }
                }
            }

            _client.CreateDuelInvite(targetId, _selectedWritTier, challengerIds, targetIds);
        }

        private void OpenClearModal()
        {
            if (_clearOverlay == null || _client?.Profile == null || !_client.Profile.HasActiveDefeatMark) return;
            _clearOverlay.gameObject.SetActive(true);
            RefreshClearModal();
        }

        private void CloseClearModal()
        {
            if (_clearOverlay != null) _clearOverlay.gameObject.SetActive(false);
        }

        private void RefreshClearModal()
        {
            if (_clearOverlay == null || !_clearOverlay.gameObject.activeSelf) return;
            var profile = _client?.Profile;
            if (profile == null || !profile.HasActiveDefeatMark)
            {
                CloseClearModal();
                return;
            }

            ulong nowMs = _client?.EstimatedServerNowMs ?? 0;
            uint remSec = JianghuModels.RemainingSeconds(profile.DefeatMarkExpiresAtMs, nowMs);
            ulong silverCost = profile.SilverClearCost > 0 ? profile.SilverClearCost : JianghuModels.DefaultSilverClearCost;
            uint charms = profile.ClearCharmItemCount;

            _clearSubtitleText.text = UiText.Format(UiTextIds.UI_JIANGHU_0021,JianghuModels.FormatDefeatMark(profile),JianghuModels.FormatMinutesSeconds(remSec));
            _clearSilverCardDesc.text = UiText.Format(UiTextIds.UI_JIANGHU_0068,silverCost.ToString(CultureInfo.InvariantCulture),profile.SilverBalance.ToString("N0", CultureInfo.InvariantCulture));
            _clearCharmCardDesc.text = UiText.Format(UiTextIds.UI_JIANGHU_0069,charms.ToString(CultureInfo.InvariantCulture));

            bool hasCharm = charms > 0;
            bool canSilver = profile.SilverBalance >= silverCost;
            if (_clearSilverCardBg != null) _clearSilverCardBg.sprite = LoadMasterSprite(canSilver && !hasCharm ? "card_writ_selected" : "card_writ_normal");
            if (_clearCharmCardBg != null) _clearCharmCardBg.sprite = LoadMasterSprite(hasCharm ? "card_writ_selected" : "card_writ_normal");
            if (_clearSilverCheck != null) _clearSilverCheck.sprite = LoadMasterSprite(canSilver && !hasCharm ? "badge_check_on" : "badge_check_off");
            if (_clearCharmCheck != null) _clearCharmCheck.sprite = LoadMasterSprite(hasCharm ? "badge_check_on" : "badge_check_off");

            if (_clearSilverBtnLabel != null)
                _clearSilverBtnLabel.text = UiText.Format(UiTextIds.UI_JIANGHU_0070,silverCost.ToString(CultureInfo.InvariantCulture));
            if (_clearCharmBtnLabel != null)
                _clearCharmBtnLabel.text = UiText.Get(UiTextIds.UI_JIANGHU_0014);

            bool busy = _client.WritePending || _client.InBattle;
            _clearSilverBtn.interactable = !busy && canSilver;
            _clearCharmBtn.gameObject.SetActive(hasCharm);
            _clearCharmBtn.interactable = !busy && hasCharm;
            _clearBuyCharmBtn.gameObject.SetActive(!hasCharm && _openSpiritShopAction != null);
        }

        private void ExecuteClearMark(global::JianghuClearMarkMode mode)
        {
            CloseClearModal();
            _client?.ClearDefeatMark(mode);
        }

        private void JumpToSpiritShop(uint goodsId)
        {
            Hide();
            _openSpiritShopAction?.Invoke(goodsId);
        }

        private void UpdateStatusLine()
        {
            if (_statusText == null) return;
            string msg = _client?.Status ?? string.Empty;
            bool isErr = _client?.StatusIsError ?? false;
            if (string.IsNullOrEmpty(msg) && _client != null && _client.InBattle)
                msg = UiText.Get(UiTextIds.UI_JIANGHU_0071);
            if (string.IsNullOrEmpty(msg))
                msg = UiText.Get(UiTextIds.UI_JIANGHU_0072);
            _statusText.text = msg;
            _statusText.color = isErr ? DangerRed : MutedInk;
        }

        private static string FormatShortSquadProgress(global::Match.JianghuDuelInviteView inv)
        {
            var members = inv.State == global::Match.JianghuDuelInviteState.AwaitingTargetTeam
                ? inv.TargetMembers
                : inv.ChallengerMembers;
            int confirmed = 0;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] != null && members[i].Confirmed) confirmed++;
            }
            return UiText.Format(UiTextIds.UI_JIANGHU_0073,confirmed,members.Count);
        }

        private static string SafeName(string name, ulong id)
            => !string.IsNullOrWhiteSpace(name) ? name.Trim() : UiText.Format(UiTextIds.GAME_APPEARANCE_0163,id.ToString(CultureInfo.InvariantCulture));

        // 服务端查不到队长昵称时发空串；恩怨墙记录里没有队长 ID，显示本地化的「无名道友」。
        private static string CaptainName(string name)
            => !string.IsNullOrWhiteSpace(name) ? name.Trim() : UiText.Get(UiTextIds.GAME_JIANGHU_0039);

        private static TextMeshProUGUI StyledText(
            UnityEngine.Transform parent,
            string name,
            string value,
            float x,
            float y,
            float w,
            float h,
            float fontSize,
            Color color,
            QdaoUiTypographyRole role,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool wrap = false)
        {
            var txt = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value, fontSize, color, alignment);
            txt.richText = false;
            txt.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            QdaoUguiTheme.ApplyTypography(txt, role);
            return txt;
        }

        private static TMP_InputField CreateMasterInputField(
            string name,
            RectTransform parent,
            float x,
            float y,
            float w,
            float h,
            string placeholder,
            int maxLength)
        {
            var input = QdaoUguiFactory.CreateInputField(name, parent, x, y, w, h, placeholder, maxLength);
            var bg = input.GetComponent<Image>();
            var sprite = LoadMasterSprite("input_field_bg");
            if (bg != null && sprite != null)
            {
                bg.sprite = sprite;
                bg.color = Color.white;
                ApplySlicedIfBordered(bg);
            }
            if (input.textComponent != null)
            {
                input.textComponent.fontSize = 22f;
                input.textComponent.color = RichInk;
                QdaoUguiTheme.ApplyTypography(input.textComponent, QdaoUiTypographyRole.Body);
            }
            if (input.placeholder is TMP_Text ph)
            {
                ph.fontSize = 21f;
                ph.color = MutedInk;
                QdaoUguiTheme.ApplyTypography(ph, QdaoUiTypographyRole.Body);
            }
            return input;
        }

        private static void CreateHairline(UnityEngine.Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = HairlineGold;
            img.raycastTarget = false;
        }

        private static Image CreateMasterIcon(
            UnityEngine.Transform parent,
            string name,
            string masterKey,
            float x,
            float y,
            float w,
            float h,
            bool preserveAspect = true)
        {
            var sprite = LoadMasterSprite(masterKey);
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite);
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;
            return img;
        }

        private static void CreatePillWithText(
            UnityEngine.Transform parent,
            string name,
            string masterPillKey,
            float x,
            float y,
            float w,
            float h,
            string text,
            float fontSize,
            Color textColor)
        {
            var pill = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, LoadMasterSprite(masterPillKey));
            ApplySlicedIfBordered(pill);
            pill.raycastTarget = false;
            StyledText(pill.transform, name + "Label", text, 10f, 0f, w - 20f, h,
                fontSize, textColor, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
        }

        private static void CreateAvatarMedallion(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float size,
            string displayName)
        {
            var host = QdaoUguiFactory.CreateRect(name, parent, x, y, size, size);

            // 圆形淡玉底盘（不溢角），上方压同源手绘金环 avatar_frame_ring
            var discSprite = LoadMasterSprite("avatar_inner_circle");
            var fill = QdaoUguiFactory.CreateImage("InnerFill", host, size * 0.08f, size * 0.08f, size * 0.84f, size * 0.84f, discSprite);
            if (discSprite == null) fill.color = new Color32(236, 232, 218, 255);
            fill.preserveAspect = true;
            fill.raycastTarget = false;

            string glyph = string.IsNullOrWhiteSpace(displayName) ? UiText.Get(UiTextIds.UI_GAMEPLAY_0969) : displayName.Trim().Substring(0, 1);
            StyledText(host, "Initial", glyph, 0f, 0f, size, size,
                Mathf.Round(size * 0.40f), DeepJade, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);

            var ring = QdaoUguiFactory.CreateImage("GoldRing", host, 0f, 0f, size, size,
                LoadMasterSprite("avatar_frame_ring"));
            ring.preserveAspect = true;
            ring.raycastTarget = false;
        }

        private static void ApplySlicedIfBordered(Image img)
        {
            if (img == null || img.sprite == null) return;
            img.type = img.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
        }

        private static RectTransform CreateVerticalScroll(
            UnityEngine.Transform parent,
            string name,
            float x,
            float y,
            float w,
            float h,
            float contentHeight)
        {
            var viewport = QdaoUguiFactory.CreateRect(name, parent, x, y, w, h);
            var maskImg = viewport.gameObject.AddComponent<Image>();
            maskImg.color = new Color(1f, 1f, 1f, 0.001f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = QdaoUguiFactory.CreateRect(name + "Content", viewport, 0f, 0f, w, Mathf.Max(h, contentHeight));
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;
            return content;
        }

        internal static Sprite LoadMasterSprite(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            string clean = key.TrimStart('/');
            string teamKey = clean switch
            {
                "shell_master_1672x941" or "popup_shell_clear" or "popup_shell_invite" => "win_frame_9slice",
                "frame_tab1_challenge" or "frame_tab2_grudges" or "frame_tab3_guild_wall" or "row_normal" or "card_normal" => "win_card_9slice",
                "row_selected" or "card_selected" => "win_card_selected_9slice",
                "tab_selected" or "btn_primary" or "btn_challenge_primary" => "win_btn_primary",
                "tab_normal" or "btn_refresh_small" or "btn_secondary" => "win_btn_secondary",
                _ => null
            };
            if (teamKey != null)
            {
                var ts = QdaoUguiTheme.LoadSprite("UI/Ugui/TeamStyleCommon/" + teamKey);
                if (ts != null) return ts;
            }
            return QdaoUguiTheme.LoadSprite(MasterRoot + clean);
        }

        internal static Sprite LoadOptionalSkin(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return null;
            return Resources.Load<Sprite>(SkinRoot + relativePath.TrimStart('/'));
        }

        internal static Image CreateSkinOrFallbackArt(RectTransform parent, string name, string skinRelPath,
            string fallbackGameplayKey, float x, float y, float w, float h)
        {
            Sprite sprite = LoadOptionalSkin(skinRelPath) ?? Load(fallbackGameplayKey);
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, w, h, sprite);
            ApplySlicedIfBordered(img);
            img.raycastTarget = false;
            return img;
        }

        internal static Button MasterButton(
            RectTransform parent,
            string name,
            string label,
            float x,
            float y,
            float w,
            float h,
            Action onClick,
            string masterSpriteKey,
            bool primary,
            float fontSize)
        {
            Sprite sprite = LoadMasterSprite(masterSpriteKey) ?? Load(primary ? "button_primary" : "button_secondary");
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sprite, out var img);
            ApplySlicedIfBordered(img);
            btn.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            float padX = Mathf.Min(18f, w * 0.12f);
            StyledText(btn.transform, name + "Label", label, padX, 0f, w - padX * 2f, h,
                fontSize, primary ? TabCream : RichInk,
                primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center);
            return btn;
        }

        internal static Button SkinButton(RectTransform parent, string name, string label,
            float x, float y, float w, float h, Action onClick,
            string skinRelPath, string fallbackKey, bool primary, float fontSize)
        {
            Sprite sprite = LoadOptionalSkin(skinRelPath) ?? Load(fallbackKey);
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sprite, out var img);
            ApplySlicedIfBordered(img);
            btn.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            bool hasDangerSkin = string.Equals(skinRelPath, "btn_danger", StringComparison.Ordinal) && LoadOptionalSkin("btn_danger") != null;
            bool lightLabel = primary || hasDangerSkin;
            float padX = Mathf.Min(18f, w * 0.14f);
            StyledText(btn.transform, name + "Label", label, padX, 0f, w - padX * 2f, h,
                fontSize, lightLabel ? TabCream : RichInk,
                lightLabel ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                TextAlignmentOptions.Center);
            return btn;
        }

        private void ApplySafeArea()
        {
            if (_frame == null) return;
            // 在 1920×1080 与 2560×1080 下严格保持 scale = 1.000 原生像素渲染；仅当视口过窄时整体等比缩放防止裁切
            float parentW = _root != null && _root.rect.width > 1f ? _root.rect.width : 1920f;
            float parentH = _root != null && _root.rect.height > 1f ? _root.rect.height : 1080f;
            float scale = 1f;
            if (parentW < MasterWidth + 16f || parentH < MasterHeight + 16f)
            {
                scale = Mathf.Min(parentW / MasterWidth, parentH / MasterHeight);
                if (Mathf.Abs(parentW - MasterWidth) <= 1f && Mathf.Abs(parentH - MasterHeight) <= 1f)
                    scale = 1f;
            }
            _frame.localScale = new UnityEngine.Vector3(scale, scale, 1f);

            float topOffset = 0f;
            if (Screen.width > 0 && Screen.height > 0)
            {
                var safe = Screen.safeArea;
                topOffset = Mathf.Clamp((Screen.height - (safe.y + safe.height)) / Screen.height * 1080f, 0f, 48f) * 0.5f;
            }
            _frame.anchoredPosition = new Vector2(0f, -Mathf.Round(topOffset));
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
