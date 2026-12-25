using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.UI.Ugui.TeamStyle;
using MmorpgClient.UI.Ugui.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 战斗道具背包弹窗（V4 原画级精装 · QdaoTeamWindowShell + UI_Common_TeamStyle + UI_Icons_Items 共享图集）：
    /// - 1:1 对齐 OpenAI API 直出母图 designs/battle-item-bag-v2/master_battle_item_bag_v2.png（1680×944）；
    /// - 挂载于独立 1920×1080 窗口画布（横屏 1920×1080 / 2560×1080 严格锁定 scale=1.000 零 0.75x 缩图发虚，窄屏/竖屏安全等比适配）；
    /// - 仅列出本场战斗可用丹药（BattleStateS2C.SelfItems），支持「全部 / 回血 / 回蓝 / 双补」4 页签与 3×3 宽敞宣纸丹格（带铜金余量圆章）；
    /// - 右上详情卡搭载同源 128×128 圆玉祥云丹托（icon_detail_pedestal）与祥云暗纹（icon_detail_cloud_motif），根治平涂表单感；
    /// - 右下展示友方存活角色与出战灵宠列表（己方角色 → 己方灵宠 → 队友角色 → 队友灵宠），支持「确认使用」直接对角色/灵宠施药或「战场点选」。
    /// </summary>
    public sealed class BattleItemBagPanel
    {
        public const string ArtRoot = "UI/Ugui/Battle/ItemBag";
        public const string DetailPedestalResourcePath = "UI/Ugui/Battle/ItemBag/Icons/icon_detail_pedestal";
        public const string DetailCloudMotifResourcePath = "UI/Ugui/Battle/ItemBag/Icons/icon_detail_cloud_motif";
        public const float NativeWidth = 1680f;
        public const float NativeHeight = 944f;

        private const float BodyWidth = 1440f;
        private const float BodyHeight = 804f;
        private const int MinVisibleSlots = 9;
        private const int SlotColumns = 3;
        private const float SlotCellWidth = 190f;
        private const float SlotCellHeight = 162f;
        private const float SlotSpacingX = 10f;
        private const float SlotSpacingY = 10f;
        private const float TargetRowHeight = 94f;
        private const float TargetRowSpacing = 8f;

        private static readonly Color InkDark = QdaoTeamWindowShell.Ink;
        private static readonly Color InkBrown = QdaoTeamWindowShell.MutedInk;
        private static readonly Color Ivory = QdaoTeamWindowShell.Ivory;
        private static readonly Color HpGreen = QdaoUguiTheme.Html("#18803E");
        private static readonly Color MpBlue = QdaoUguiTheme.Html("#1A6DB3");
        private static readonly Color RemainRed = QdaoUguiTheme.Html("#B62E26");
        private static readonly Color CountBadgeBronze = QdaoUguiTheme.Html("#8A6234");

        private readonly RectTransform _backdropRoot;
        private readonly RectTransform _frame;
        private readonly QdaoMaster1to1Fit _fit;
        private readonly TMP_Text _titleText;
        private readonly TMP_Text _actorText;
        private readonly TMP_Text _itemCountText;
        private readonly TMP_Text _scopePillText;
        private readonly TMP_Text _limitPillText;
        private readonly TMP_Text _footerText;

        private readonly Button[] _tabButtons = new Button[4];
        private readonly Image[] _tabImages = new Image[4];
        private readonly TMP_Text[] _tabLabels = new TMP_Text[4];

        private readonly RectTransform _slotViewport;
        private readonly RectTransform _slotContent;
        private readonly ScrollRect _slotScroll;
        private readonly List<ItemSlotView> _slotViews = new List<ItemSlotView>();
        private readonly GameObject _emptyOverlay;
        private readonly TMP_Text _emptyOverlayText;

        private readonly Image _detailCloudMotif;
        private readonly Image _detailPedestal;
        private readonly Image _detailIcon;
        private readonly TMP_Text _detailName;
        private readonly Image _detailTypePill;
        private readonly TMP_Text _detailTypeText;
        private readonly TMP_Text _detailEffect;
        private readonly TMP_Text _detailRemain;
        private readonly TMP_Text _detailScope;
        private readonly TMP_Text _detailDesc;
        private readonly TMP_Text _detailEmptyText;

        private readonly TMP_Text _targetHeading;
        private readonly TMP_Text _targetSubHint;
        private readonly RectTransform _targetViewport;
        private readonly RectTransform _targetContent;
        private readonly ScrollRect _targetScroll;
        private readonly List<TargetRowView> _targetRows = new List<TargetRowView>();
        private readonly TMP_Text _targetEmptyText;

        private readonly Button _pickOnFieldButton;
        private readonly TMP_Text _pickOnFieldLabel;
        private readonly Button _confirmUseButton;
        private readonly TMP_Text _confirmUseLabel;
        private readonly Button _closeButton;

        private readonly Sprite _tabSelectedSprite;
        private readonly Sprite _tabNormalSprite;
        private readonly Sprite _slotNormalSprite;
        private readonly Sprite _slotSelectedSprite;
        private readonly Sprite _targetRowSelectedSprite;
        private readonly Sprite _targetRowNormalSprite;
        private readonly Sprite _targetCheckSprite;
        private readonly Sprite _pillRoleSprite;
        private readonly Sprite _pillPetSprite;
        private readonly Sprite _pillTeammateSprite;
        private readonly Sprite _countBadgeSprite;
        private readonly Sprite _detailPedestalSprite;
        private readonly Sprite _detailCloudSprite;
        private readonly Sprite _barTrackSprite;
        private readonly Sprite _barFillHpSprite;
        private readonly Sprite _barFillMpSprite;
        private readonly Sprite _btnPrimarySprite;
        private readonly Sprite _btnSecondarySprite;
        private readonly Sprite _scrollTrackSprite;
        private readonly Sprite _scrollThumbSprite;
        private readonly Dictionary<string, Sprite> _iconCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        private readonly Action<uint, ulong> _onConfirmUse;
        private readonly Action<uint, string> _onPickOnField;
        private readonly Action _onClosed;

        private BattleStateS2C _lastState;
        private ulong _lastMyId;
        private uint _lastMyTeam;
        private bool _lastIsPve = true;
        private uint _lastPvpUsedCount;
        private Func<ulong, BattleTileInfo> _lastResolveTile;
        private Func<ulong, string> _lastResolveName;

        private BattleItemCategory _activeCategory = BattleItemCategory.All;
        private uint _selectedItemId;
        private ulong _selectedTargetId;
        private List<BattleItemViewEntry> _filteredItems = new List<BattleItemViewEntry>();
        private List<BattleAllyTargetEntry> _allyTargets = new List<BattleAllyTargetEntry>();

        public bool IsVisible => _backdropRoot != null && _backdropRoot.gameObject.activeSelf;
        public RectTransform Root => _backdropRoot;
        public RectTransform Frame => _frame;
        public uint SelectedItemId => _selectedItemId;
        public ulong SelectedTargetId => _selectedTargetId;

        private sealed class ItemSlotView
        {
            public RectTransform Root;
            public Image FrameImage;
            public Button Button;
            public Image IconImage;
            public Image CountBadgeImage;
            public TMP_Text CountText;
            public TMP_Text NameText;
            public uint ItemTableId;
        }

        private sealed class TargetRowView
        {
            public RectTransform Root;
            public Image BgImage;
            public Button Button;
            public Image CheckImage;
            public Image AvatarImage;
            public TMP_Text NameText;
            public Image RolePillImage;
            public TMP_Text RolePillText;
            public TMP_Text HpLabel;
            public Image HpFill;
            public TMP_Text HpValue;
            public TMP_Text MpLabel;
            public Image MpFill;
            public TMP_Text MpValue;
            public ulong ActorId;
        }

        public BattleItemBagPanel(
            UnityEngine.Transform parent,
            Action<uint, ulong> onConfirmUse,
            Action<uint, string> onPickOnField,
            Action onClosed = null)
        {
            _onConfirmUse = onConfirmUse;
            _onPickOnField = onPickOnField;
            _onClosed = onClosed;

            _btnPrimarySprite = QdaoTeamWindowShell.LoadCommon("win_btn_primary") ?? QdaoTeamWindowShell.LoadHud("pill_btn_jade");
            _btnSecondarySprite = QdaoTeamWindowShell.LoadCommon("win_btn_secondary") ?? QdaoTeamWindowShell.LoadHud("side_collapse_btn");
            _tabSelectedSprite = _btnPrimarySprite ?? QdaoTeamWindowShell.LoadHud("tab_selected");
            _tabNormalSprite = _btnSecondarySprite ?? QdaoTeamWindowShell.LoadHud("tab_normal");
            _slotNormalSprite = QdaoTeamWindowShell.LoadCommon("win_slot_normal");
            _slotSelectedSprite = QdaoTeamWindowShell.LoadCommon("win_slot_selected");
            _targetRowSelectedSprite = QdaoTeamWindowShell.LoadCommon("win_card_selected_9slice") ?? QdaoTeamWindowShell.LoadHud("quest_card_tracked");
            _targetRowNormalSprite = QdaoTeamWindowShell.LoadCommon("win_card_9slice") ?? QdaoTeamWindowShell.LoadHud("quest_card_normal");
            _targetCheckSprite = QdaoTeamWindowShell.LoadHud("gold_dot_badge");
            _pillRoleSprite = QdaoTeamWindowShell.LoadHud("pill_btn_jade") ?? _btnPrimarySprite;
            _pillPetSprite = QdaoTeamWindowShell.LoadHud("merchant_pill") ?? _btnSecondarySprite;
            _pillTeammateSprite = QdaoTeamWindowShell.LoadHud("side_collapse_btn") ?? _targetRowSelectedSprite;
            _countBadgeSprite = QdaoTeamWindowShell.LoadHud("merchant_pill") ?? _targetCheckSprite;
            _detailPedestalSprite = LoadIcon(DetailPedestalResourcePath) ?? _slotSelectedSprite;
            _detailCloudSprite = LoadIcon(DetailCloudMotifResourcePath);
            _barTrackSprite = QdaoTeamWindowShell.LoadHud("bar_track");
            _barFillHpSprite = QdaoTeamWindowShell.LoadHud("bar_fill_hp");
            _barFillMpSprite = QdaoTeamWindowShell.LoadHud("bar_fill_mp");
            _scrollTrackSprite = QdaoTeamWindowShell.LoadCommon("win_input_field") ?? _targetRowNormalSprite;
            _scrollThumbSprite = _btnPrimarySprite;

            _backdropRoot = QdaoMaster1to1.CreateDimBackdrop(parent, "BattleItemBagPanel", new Color(0.04f, 0.08f, 0.06f, 0.70f));
            var dismissBtn = _backdropRoot.gameObject.AddComponent<Button>();
            dismissBtn.transition = Selectable.Transition.None;
            dismissBtn.onClick.AddListener(Hide);

            // 1. V4 四层公共 TeamStyle 窗壳（15px 青玉香槟金框 + 平铺宣纸纹 + 内腔微沉凹槽 + 顶中太极云匾 + 圆玉关闭钮 + 流苏 + 桃花 + 淡墨远山）
            var window = QdaoTeamWindowShell.CreateWindow(
                _backdropRoot,
                "BattleItemBag",
                BodyWidth,
                BodyHeight,
                UiText.Get(UiTextIds.UI_BATTLE_0542),
                Hide);

            _frame = window.StageRoot;
            _fit = window.StageRoot.GetComponent<QdaoMaster1to1Fit>();
            UiInteractiveFeedback.AttachPopupReveal(_frame);
            _titleText = window.TitleText;
            _titleText.name = "BagTitle";
            _closeButton = window.CloseButton;
            _closeButton.name = "BagClose";

            var content = window.ContentRoot;

            // 2. 顶部摘要信息条 [36, 48, 1368, 56]
            QdaoTeamWindowShell.CreateCard(content, "SummaryBarCard", 36f, 48f, 1368f, 56f);
            var taijiSprite = QdaoTeamWindowShell.LoadHud("icon_level_taiji");
            if (taijiSprite != null)
            {
                var taijiImg = QdaoUguiFactory.CreateImage("ActorTalisman", content, 52f, 58f, 36f, 36f, taijiSprite, raycastTarget: false);
                taijiImg.preserveAspect = true;
            }

            _actorText = QdaoMaster1to1.CreateStyledText(content, "ActorLabel", string.Empty,
                96f, 55f, 274f, 42f,
                23f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 16f);

            CreateVerticalHairline(content, "SummaryDiv1", 376f, 62f, 28f);

            _itemCountText = QdaoMaster1to1.CreateStyledText(content, "ItemCountLabel", string.Empty,
                388f, 55f, 212f, 42f,
                23f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);

            CreateVerticalHairline(content, "SummaryDiv2", 606f, 62f, 28f);

            var scopeImg = CreateSliceImage(content, "ScopePill", new Rect(620f, 56f, 412f, 40f),
                _pillRoleSprite, new Color(0.20f, 0.44f, 0.34f, 0.95f));
            QdaoTeamWindowShell.AttachContactShadow(scopeImg, -2f, 0.18f, jadeShadow: true);
            _scopePillText = QdaoMaster1to1.CreateStyledText(scopeImg.transform, "ScopePillText", UiText.Get(UiTextIds.UI_BATTLE_0545),
                14f, 0f, 384f, 40f,
                19f, Ivory, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            CreateVerticalHairline(content, "SummaryDiv3", 1044f, 62f, 28f);

            var limitImg = CreateSliceImage(content, "LimitPill", new Rect(1056f, 56f, 332f, 40f),
                _btnSecondarySprite, new Color(0.95f, 0.92f, 0.84f, 0.96f));
            QdaoTeamWindowShell.AttachContactShadow(limitImg, -2f, 0.12f, jadeShadow: false);
            _limitPillText = QdaoMaster1to1.CreateStyledText(limitImg.transform, "LimitPillText", string.Empty,
                14f, 0f, 304f, 40f,
                19f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            // 3. 左栏丹药袋底卡 [36, 116, 652, 648] + 4 个分类金扣页签
            QdaoTeamWindowShell.CreateCard(content, "LeftBagCard", 36f, 116f, 652f, 648f);
            var tabSpecs = new (BattleItemCategory Cat, uint LabelId)[]
            {
                (BattleItemCategory.All, UiTextIds.UI_BATTLE_0091),
                (BattleItemCategory.HealHp, UiTextIds.UI_BATTLE_0548),
                (BattleItemCategory.HealMp, UiTextIds.UI_BATTLE_0549),
                (BattleItemCategory.Dual, UiTextIds.UI_BATTLE_0550),
            };
            for (int i = 0; i < tabSpecs.Length; i++)
            {
                var spec = tabSpecs[i];
                float tabX = 54f + i * 156f;
                const float tabY = 130f;
                const float tabW = 148f;
                const float tabH = 50f;
                var initSprite = i == 0 ? _tabSelectedSprite : _tabNormalSprite;
                var btn = QdaoUguiFactory.CreateArtButton("Tab_" + spec.Cat, content, tabX, tabY, tabW, tabH, initSprite, out var img);
                ApplySlicedOrSimple(img, initSprite, i == 0 ? QdaoUguiTheme.GuildDeepJade : QdaoUguiTheme.PanelPaper);
                QdaoTeamWindowShell.AttachContactShadow(img, -2f, i == 0 ? 0.20f : 0.12f, jadeShadow: i == 0);
                QdaoTeamWindowShell.ConfigureButtonFeedback(btn);
                var cat = spec.Cat;
                btn.onClick.AddListener(() => SelectCategory(cat));
                var lbl = QdaoMaster1to1.CreateStyledText(btn.transform, "Label", UiText.Get(spec.LabelId),
                    10f, 0f, tabW - 20f, tabH, 24f, i == 0 ? Ivory : InkDark,
                    i == 0 ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);
                _tabButtons[i] = btn;
                _tabImages[i] = img;
                _tabLabels[i] = lbl;
            }

            // 4. 左侧 3×3 宽敞宣纸战斗丹药网格 [52, 192, 606, 522]
            _slotViewport = QdaoUguiFactory.CreateRect("BagGridViewport", content, 52f, 192f, 606f, 522f);
            var svImg = _slotViewport.gameObject.AddComponent<Image>();
            svImg.color = new Color(0f, 0f, 0f, 0.001f);
            svImg.raycastTarget = true;
            _slotViewport.gameObject.AddComponent<RectMask2D>();
            _slotContent = QdaoUguiFactory.CreateRect("BagGridContent", _slotViewport, 0f, 0f, _slotViewport.sizeDelta.x, _slotViewport.sizeDelta.y);
            _slotScroll = _slotViewport.gameObject.AddComponent<ScrollRect>();
            _slotScroll.viewport = _slotViewport;
            _slotScroll.content = _slotContent;
            _slotScroll.horizontal = false;
            _slotScroll.vertical = true;
            _slotScroll.movementType = ScrollRect.MovementType.Clamped;
            _slotScroll.scrollSensitivity = 48f;
            BuildScrollbar(content, "BagScrollbar", _slotScroll, new Rect(662f, 196f, 14f, 514f), _scrollTrackSprite, _scrollThumbSprite);

            var emptyCard = QdaoTeamWindowShell.CreateCard(content, "BagEmptyOverlay", 92f, 384f, 540f, 126f);
            _emptyOverlay = emptyCard.gameObject;
            _emptyOverlayText = QdaoMaster1to1.CreateStyledText(emptyCard.transform, "BagEmptyText",
                UiText.Get(UiTextIds.UI_BATTLE_0564), 18f, 10f, 504f, 106f,
                23f, InkBrown, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 16f);
            _emptyOverlay.SetActive(false);

            _footerText = QdaoMaster1to1.CreateStyledText(content, "BagFooterText", UiText.Get(UiTextIds.UI_BATTLE_0551),
                54f, 722f, 616f, 34f,
                18f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            // 5. 右上：选中丹药精装详情卡 [704, 116, 700, 204]（含祥云暗纹与圆玉祥云丹托）
            QdaoTeamWindowShell.CreateCard(content, "DetailCard", 704f, 116f, 700f, 204f);
            _detailCloudMotif = QdaoUguiFactory.CreateImage("DetailCloudMotif", content,
                1228f, 152f, 164f, 156f, _detailCloudSprite, raycastTarget: false);
            _detailCloudMotif.preserveAspect = true;
            _detailCloudMotif.color = _detailCloudSprite != null ? new Color(1f, 1f, 1f, 0.46f) : Color.clear;

            _detailPedestal = QdaoUguiFactory.CreateImage("DetailPedestal", content,
                724f, 138f, 160f, 160f, _detailPedestalSprite, raycastTarget: false);
            _detailPedestal.preserveAspect = true;
            _detailPedestal.color = _detailPedestalSprite != null ? Color.white : new Color(0.95f, 0.91f, 0.82f, 0.96f);
            QdaoTeamWindowShell.AttachContactShadow(_detailPedestal, -2.5f, 0.16f, jadeShadow: false);

            _detailIcon = QdaoUguiFactory.CreateImage("DetailIcon", content, 745f, 159f, 118f, 118f, null, raycastTarget: false);
            _detailIcon.preserveAspect = true;

            _detailName = QdaoMaster1to1.CreateStyledText(content, "DetailName", string.Empty,
                902f, 128f, 310f, 42f,
                30f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 20f);

            var detailPillSprite = QdaoTeamWindowShell.LoadCommon("win_section_header") ?? _pillRoleSprite;
            _detailTypePill = CreateSliceImage(content, "DetailTypePill", new Rect(1224f, 131f, 160f, 36f),
                detailPillSprite, new Color(0.20f, 0.44f, 0.34f, 0.95f));
            QdaoTeamWindowShell.AttachContactShadow(_detailTypePill, -2f, 0.18f, jadeShadow: true);
            _detailTypeText = QdaoMaster1to1.CreateStyledText(_detailTypePill.transform, "DetailTypeText", string.Empty,
                10f, 0f, 140f, 36f,
                18f, Ivory, QdaoUiTypographyRole.Primary, TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            _detailEffect = QdaoMaster1to1.CreateStyledText(content, "DetailEffect", string.Empty,
                902f, 176f, 296f, 32f,
                22f, HpGreen, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            _detailRemain = QdaoMaster1to1.CreateStyledText(content, "DetailRemain", string.Empty,
                1206f, 176f, 178f, 32f,
                21f, RemainRed, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 15f);

            _detailScope = QdaoMaster1to1.CreateStyledText(content, "DetailScope", UiText.Get(UiTextIds.UI_BATTLE_0558),
                902f, 212f, 482f, 30f,
                20f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            _detailDesc = QdaoMaster1to1.CreateStyledText(content, "DetailDesc", string.Empty,
                902f, 246f, 482f, 62f,
                18f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 14f);

            _detailEmptyText = QdaoMaster1to1.CreateStyledText(content, "DetailEmptyText", UiText.Get(UiTextIds.UI_BATTLE_0565),
                734f, 180f, 640f, 76f,
                25f, InkBrown, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            _detailEmptyText.gameObject.SetActive(false);

            // 6. 右中：友方存活角色 & 灵宠施药目标列表 [704, 330..680]
            QdaoTeamWindowShell.CreateCloudDivider(content, "TargetCloudDivider", 708f, 332f, 688f);
            var targetHeaderPlate = CreateSliceImage(content, "TargetHeaderPlate", new Rect(784f, 330f, 352f, 40f),
                _btnSecondarySprite, new Color(0.96f, 0.92f, 0.84f, 0.98f));
            QdaoTeamWindowShell.AttachContactShadow(targetHeaderPlate, -2f, 0.14f, jadeShadow: false);

            _targetHeading = QdaoMaster1to1.CreateStyledText(targetHeaderPlate.transform, "TargetHeading", UiText.Get(UiTextIds.UI_BATTLE_0559),
                14f, 0f, 324f, 40f,
                22f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);

            _targetSubHint = QdaoMaster1to1.CreateStyledText(content, "TargetSubHint", UiText.Get(UiTextIds.UI_BATTLE_0560),
                1146f, 334f, 254f, 32f,
                18f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 13f);

            _targetViewport = QdaoUguiFactory.CreateRect("TargetViewport", content, 704f, 380f, 676f, 300f);
            var tvImg = _targetViewport.gameObject.AddComponent<Image>();
            tvImg.color = new Color(0f, 0f, 0f, 0.001f);
            tvImg.raycastTarget = true;
            _targetViewport.gameObject.AddComponent<RectMask2D>();
            _targetContent = QdaoUguiFactory.CreateRect("TargetContent", _targetViewport, 0f, 0f, 676f, 300f);
            _targetScroll = _targetViewport.gameObject.AddComponent<ScrollRect>();
            _targetScroll.viewport = _targetViewport;
            _targetScroll.content = _targetContent;
            _targetScroll.horizontal = false;
            _targetScroll.vertical = true;
            _targetScroll.movementType = ScrollRect.MovementType.Clamped;
            _targetScroll.scrollSensitivity = 48f;
            BuildScrollbar(content, "TargetScrollbar", _targetScroll, new Rect(1386f, 382f, 14f, 296f), _scrollTrackSprite, _scrollThumbSprite);

            _targetEmptyText = QdaoMaster1to1.CreateStyledText(content, "TargetEmptyText", UiText.Get(UiTextIds.UI_BATTLE_0566),
                742f, 488f, 600f, 80f,
                22f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
            _targetEmptyText.gameObject.SetActive(false);

            // 7. 右下双操作金扣按钮：「战场点选」[704, 694, 334, 70] 与「确认使用」[1056, 694, 348, 70]
            _pickOnFieldButton = QdaoUguiFactory.CreateArtButton("BattleItemPickOnField", content,
                704f, 694f, 334f, 70f, _btnSecondarySprite, out var secImg);
            ApplySlicedOrSimple(secImg, _btnSecondarySprite, QdaoUguiTheme.PanelPaper);
            QdaoTeamWindowShell.AttachContactShadow(secImg, -2.5f, 0.14f, jadeShadow: false);
            QdaoTeamWindowShell.ConfigureButtonFeedback(_pickOnFieldButton);
            _pickOnFieldButton.onClick.AddListener(OnPickOnFieldClicked);
            _pickOnFieldLabel = QdaoMaster1to1.CreateStyledText(_pickOnFieldButton.transform, "Label", UiText.Get(UiTextIds.UI_BATTLE_0562),
                20f, 0f, 294f, 70f,
                26f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

            _confirmUseButton = QdaoUguiFactory.CreateArtButton("BattleItemConfirmUse", content,
                1056f, 694f, 348f, 70f, _btnPrimarySprite, out var priImg);
            ApplySlicedOrSimple(priImg, _btnPrimarySprite, QdaoUguiTheme.GuildDeepJade);
            QdaoTeamWindowShell.AttachContactShadow(priImg, -2.5f, 0.22f, jadeShadow: true);
            QdaoTeamWindowShell.ConfigureButtonFeedback(_confirmUseButton);
            _confirmUseButton.onClick.AddListener(OnConfirmUseClicked);
            _confirmUseLabel = QdaoMaster1to1.CreateStyledText(_confirmUseButton.transform, "Label", UiText.Get(UiTextIds.UI_BATTLE_0563),
                22f, 0f, 304f, 70f,
                27f, Ivory, QdaoUiTypographyRole.Primary, TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

            _backdropRoot.gameObject.SetActive(false);
        }

        public void Show(
            BattleStateS2C state,
            ulong myId,
            uint myTeam,
            bool isPve,
            uint pvpUsedCount,
            Func<ulong, BattleTileInfo> resolveTile,
            Func<ulong, string> resolveName)
        {
            _lastState = state;
            _lastMyId = myId;
            _lastMyTeam = myTeam;
            _lastIsPve = isPve;
            _lastPvpUsedCount = pvpUsedCount;
            _lastResolveTile = resolveTile;
            _lastResolveName = resolveName;

            RefreshAll();
            _backdropRoot.gameObject.SetActive(true);
            _backdropRoot.SetAsLastSibling();
            _fit?.Fit(force: true);
        }

        public void RefreshIfVisible(
            BattleStateS2C state,
            ulong myId,
            uint myTeam,
            bool isPve,
            uint pvpUsedCount,
            Func<ulong, BattleTileInfo> resolveTile,
            Func<ulong, string> resolveName)
        {
            _lastState = state;
            _lastMyId = myId;
            _lastMyTeam = myTeam;
            _lastIsPve = isPve;
            _lastPvpUsedCount = pvpUsedCount;
            _lastResolveTile = resolveTile;
            _lastResolveName = resolveName;
            if (IsVisible) RefreshAll();
        }

        public void Hide()
        {
            if (!IsVisible) return;
            _backdropRoot.gameObject.SetActive(false);
            _onClosed?.Invoke();
        }

        public void ApplyOrientation()
        {
            _fit?.Fit(force: true);
        }

        private void SelectCategory(BattleItemCategory category)
        {
            if (_activeCategory == category) return;
            _activeCategory = category;
            RefreshAll();
        }

        private void RefreshAll()
        {
            RefreshStaticLabels();
            RefreshTabsVisual();

            int totalKinds = BattleItemBagModel.CountAllUsableItemKinds(_lastState, null);
            string actorName = _lastResolveName != null && _lastMyId != 0UL ? _lastResolveName(_lastMyId) : string.Empty;
            _actorText.text = UiText.Format(UiTextIds.UI_BATTLE_0543, actorName);
            _itemCountText.text = UiText.Format(UiTextIds.UI_BATTLE_0544, totalKinds);
            _limitPillText.text = BattleItemBagModel.FormatUseLimitPill(_lastIsPve, _lastPvpUsedCount);

            _filteredItems = BattleItemBagModel.BuildUsableItems(_lastState, null, _activeCategory);
            _selectedItemId = BattleItemBagModel.ResolveSelectedItemId(_filteredItems, _selectedItemId);

            _allyTargets = BattleItemBagModel.BuildAllyTargets(_lastState, _lastMyId, _lastMyTeam, _lastResolveName);
            _selectedTargetId = BattleItemBagModel.ResolveSelectedTargetId(_allyTargets, _selectedTargetId, _lastMyId);

            RefreshSlots(totalKinds);
            RefreshDetailCard();
            RefreshTargets();
            RefreshActionButtons();
        }

        private void RefreshStaticLabels()
        {
            _titleText.text = UiText.Get(UiTextIds.UI_BATTLE_0542);
            _scopePillText.text = UiText.Get(UiTextIds.UI_BATTLE_0545);
            _footerText.text = UiText.Get(UiTextIds.UI_BATTLE_0551);
            _detailScope.text = UiText.Get(UiTextIds.UI_BATTLE_0558);
            _targetHeading.text = UiText.Get(UiTextIds.UI_BATTLE_0559);
            _targetSubHint.text = UiText.Get(UiTextIds.UI_BATTLE_0560);
            _pickOnFieldLabel.text = UiText.Get(UiTextIds.UI_BATTLE_0562);
            _confirmUseLabel.text = UiText.Get(UiTextIds.UI_BATTLE_0563);
            _tabLabels[0].text = UiText.Get(UiTextIds.UI_BATTLE_0091);
            _tabLabels[1].text = UiText.Get(UiTextIds.UI_BATTLE_0548);
            _tabLabels[2].text = UiText.Get(UiTextIds.UI_BATTLE_0549);
            _tabLabels[3].text = UiText.Get(UiTextIds.UI_BATTLE_0550);
        }

        private void RefreshTabsVisual()
        {
            for (int i = 0; i < _tabImages.Length; i++)
            {
                bool active = i == (int)_activeCategory;
                var sprite = active ? _tabSelectedSprite : _tabNormalSprite;
                ApplySlicedOrSimple(_tabImages[i], sprite, active ? QdaoUguiTheme.GuildDeepJade : QdaoUguiTheme.PanelPaper);
                QdaoTeamWindowShell.AttachContactShadow(_tabImages[i], -2f, active ? 0.20f : 0.12f, jadeShadow: active);
                _tabLabels[i].color = active ? Ivory : InkDark;
                QdaoUguiTheme.ApplyTypography(_tabLabels[i], active ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
        }

        private void RefreshSlots(int totalKinds)
        {
            int slotCount = Math.Max(MinVisibleSlots, ((_filteredItems.Count + SlotColumns - 1) / SlotColumns) * SlotColumns);
            EnsureSlotPool(slotCount);

            const float startX = 8f;
            const float startY = 6f;

            for (int i = 0; i < _slotViews.Count; i++)
            {
                var view = _slotViews[i];
                bool show = i < slotCount;
                view.Root.gameObject.SetActive(show);
                if (!show) continue;

                int row = i / SlotColumns;
                int col = i % SlotColumns;
                float x = startX + col * (SlotCellWidth + SlotSpacingX);
                float y = startY + row * (SlotCellHeight + SlotSpacingY);
                view.Root.anchoredPosition = new Vector2(x, -y);
                view.Root.sizeDelta = new Vector2(SlotCellWidth, SlotCellHeight);

                if (i < _filteredItems.Count)
                {
                    var item = _filteredItems[i];
                    bool selected = item.ItemTableId == _selectedItemId;
                    view.ItemTableId = item.ItemTableId;
                    view.Button.interactable = true;
                    ApplySlotFrame(view.FrameImage, selected);

                    var icon = LoadIcon(item.IconResourcePath);
                    view.IconImage.sprite = icon;
                    view.IconImage.color = icon != null ? Color.white : new Color(0.82f, 0.72f, 0.56f, 0.7f);
                    view.IconImage.gameObject.SetActive(true);
                    view.CountBadgeImage.gameObject.SetActive(true);
                    view.NameText.text = item.DisplayName;
                    view.CountText.text = item.Count.ToString();
                }
                else
                {
                    view.ItemTableId = 0u;
                    view.Button.interactable = false;
                    ApplySlotFrame(view.FrameImage, selected: false);
                    view.IconImage.sprite = null;
                    view.IconImage.gameObject.SetActive(false);
                    view.CountBadgeImage.gameObject.SetActive(false);
                    view.NameText.text = string.Empty;
                    view.CountText.text = string.Empty;
                }
            }

            int totalRows = (slotCount + SlotColumns - 1) / SlotColumns;
            float contentH = startY * 2f + totalRows * SlotCellHeight + Math.Max(0, totalRows - 1) * SlotSpacingY;
            _slotContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(_slotViewport.sizeDelta.y, contentH));
            _slotScroll.verticalNormalizedPosition = 1f;

            bool showEmpty = _filteredItems.Count == 0;
            _emptyOverlay.SetActive(showEmpty);
            if (showEmpty)
            {
                _emptyOverlayText.text = totalKinds == 0
                    ? UiText.Get(UiTextIds.UI_BATTLE_0564)
                    : UiText.Get(UiTextIds.UI_BATTLE_0567);
            }
        }

        private void ApplySlotFrame(Image frameImg, bool selected)
        {
            var sprite = selected ? _slotSelectedSprite : _slotNormalSprite;
            ApplySlicedOrSimple(frameImg, sprite,
                selected ? new Color(0.80f, 0.92f, 0.80f, 0.98f) : new Color(0.96f, 0.92f, 0.84f, 0.96f));
            QdaoTeamWindowShell.AttachContactShadow(frameImg, -2f, selected ? 0.18f : 0.12f, jadeShadow: selected);

            var rt = frameImg.rectTransform;
            if (selected)
            {
                rt.offsetMin = new Vector2(-4f, -4f);
                rt.offsetMax = new Vector2(4f, 4f);
            }
            else
            {
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
        }

        private void EnsureSlotPool(int count)
        {
            while (_slotViews.Count < count)
            {
                int idx = _slotViews.Count;
                var root = QdaoUguiFactory.CreateRect("BagSlot_" + idx, _slotContent, 0f, 0f, SlotCellWidth, SlotCellHeight);
                var frameGo = QdaoUguiFactory.CreateStretch("Frame", root, Vector4.zero);
                var frameImg = frameGo.gameObject.AddComponent<Image>();
                frameImg.raycastTarget = true;
                var btn = root.gameObject.AddComponent<Button>();
                btn.targetGraphic = frameImg;
                QdaoTeamWindowShell.ConfigureButtonFeedback(btn);

                var icon = QdaoUguiFactory.CreateImage("Icon", root, 43f, 10f, 104f, 104f, null, raycastTarget: false);
                icon.preserveAspect = true;

                var badge = CreateSliceImage(root, "CountBadge", new Rect(130f, 88f, 48f, 30f),
                    _countBadgeSprite, CountBadgeBronze);
                badge.color = _countBadgeSprite != null ? new Color(0.76f, 0.58f, 0.34f, 0.98f) : CountBadgeBronze;
                QdaoTeamWindowShell.AttachContactShadow(badge, -1.5f, 0.18f, jadeShadow: false);

                var countTxt = QdaoMaster1to1.CreateStyledText(badge.transform, "Count", string.Empty,
                    4f, 0f, 40f, 30f, 17f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var nameTxt = QdaoMaster1to1.CreateStyledText(root, "Name", string.Empty,
                    10f, 122f, 170f, 32f, 20f, InkDark, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

                var view = new ItemSlotView
                {
                    Root = root,
                    FrameImage = frameImg,
                    Button = btn,
                    IconImage = icon,
                    CountBadgeImage = badge,
                    CountText = countTxt,
                    NameText = nameTxt,
                };
                btn.onClick.AddListener(() => OnSlotClicked(view));
                _slotViews.Add(view);
            }
        }

        private void OnSlotClicked(ItemSlotView view)
        {
            if (view == null || view.ItemTableId == 0u) return;
            if (_selectedItemId == view.ItemTableId) return;
            _selectedItemId = view.ItemTableId;
            for (int i = 0; i < _slotViews.Count; i++)
            {
                if (_slotViews[i].Root.gameObject.activeSelf && _slotViews[i].ItemTableId != 0u)
                    ApplySlotFrame(_slotViews[i].FrameImage, _slotViews[i].ItemTableId == _selectedItemId);
            }
            RefreshDetailCard();
            RefreshActionButtons();
        }

        private BattleItemViewEntry FindSelectedItem()
        {
            for (int i = 0; i < _filteredItems.Count; i++)
                if (_filteredItems[i].ItemTableId == _selectedItemId) return _filteredItems[i];
            return null;
        }

        private void RefreshDetailCard()
        {
            var item = FindSelectedItem();
            bool hasItem = item != null;
            _detailEmptyText.gameObject.SetActive(!hasItem);
            _detailPedestal.gameObject.SetActive(hasItem);
            _detailIcon.gameObject.SetActive(hasItem);
            _detailName.gameObject.SetActive(hasItem);
            _detailTypePill.gameObject.SetActive(hasItem);
            _detailEffect.gameObject.SetActive(hasItem);
            _detailRemain.gameObject.SetActive(hasItem);
            _detailScope.gameObject.SetActive(hasItem);
            _detailDesc.gameObject.SetActive(hasItem);
            if (!hasItem)
            {
                _detailEmptyText.text = UiText.Get(UiTextIds.UI_BATTLE_0565);
                return;
            }

            var icon = LoadIcon(item.IconResourcePath);
            _detailIcon.sprite = icon;
            _detailIcon.color = icon != null ? Color.white : new Color(0.82f, 0.72f, 0.56f, 0.7f);
            _detailName.text = item.DisplayName;
            _detailTypeText.text = item.CategoryTag;
            _detailEffect.text = item.EffectSummary;
            _detailEffect.color = item.Category == BattleItemCategory.HealMp ? MpBlue : HpGreen;
            _detailRemain.text = UiText.Format(UiTextIds.UI_BATTLE_0557, item.Count);
            _detailDesc.text = item.Description;
        }

        private void RefreshTargets()
        {
            bool showTargets = _allyTargets.Count > 0;
            _targetEmptyText.gameObject.SetActive(!showTargets);
            EnsureTargetPool(_allyTargets.Count);

            for (int i = 0; i < _targetRows.Count; i++)
            {
                var row = _targetRows[i];
                bool active = i < _allyTargets.Count;
                row.Root.gameObject.SetActive(active);
                if (!active) continue;

                var t = _allyTargets[i];
                bool selected = t.ActorId == _selectedTargetId;
                row.ActorId = t.ActorId;
                row.Root.anchoredPosition = new Vector2(0f, -(i * (TargetRowHeight + TargetRowSpacing)));
                row.Root.sizeDelta = new Vector2(_targetViewport.sizeDelta.x, TargetRowHeight);
                ApplyTargetRowSelectedVisual(row, selected);

                var tile = _lastResolveTile != null ? _lastResolveTile(t.ActorId) : default;
                row.AvatarImage.sprite = tile.Portrait;
                row.AvatarImage.color = tile.Portrait != null ? Color.white : new Color(0.45f, 0.55f, 0.48f, 0.85f);

                row.NameText.text = t.DisplayName;
                row.RolePillText.text = t.RoleTag;
                var pillSprite = t.RoleKind switch
                {
                    BattleAllyRoleKind.SelfHero => _pillRoleSprite,
                    BattleAllyRoleKind.AllyPet => _pillPetSprite,
                    _ => _pillTeammateSprite,
                };
                ApplySlicedOrSimple(row.RolePillImage, pillSprite,
                    t.IsPet ? new Color(0.92f, 0.78f, 0.50f, 0.96f) : new Color(0.80f, 0.90f, 0.78f, 0.96f));
                if (t.IsPet && pillSprite != null)
                    row.RolePillImage.color = new Color(0.86f, 0.69f, 0.40f, 1f);
                bool lightTextOnPill = (t.RoleKind == BattleAllyRoleKind.SelfHero || t.IsPet) && pillSprite != null;
                row.RolePillText.color = lightTextOnPill ? Ivory : InkDark;
                QdaoUguiTheme.ApplyTypography(row.RolePillText, lightTextOnPill ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Body);

                row.HpLabel.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0096);
                row.MpLabel.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0097);
                row.HpFill.fillAmount = t.HealthRatio;
                row.MpFill.fillAmount = t.ManaRatio;
                row.HpValue.text = $"{t.Health} / {t.MaxHealth}";
                row.MpValue.text = $"{t.Mana} / {t.MaxMana}";
            }

            float contentH = _allyTargets.Count * TargetRowHeight + Math.Max(0, _allyTargets.Count - 1) * TargetRowSpacing;
            _targetContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(_targetViewport.sizeDelta.y, contentH));
            _targetScroll.verticalNormalizedPosition = 1f;
        }

        private void ApplyTargetRowSelectedVisual(TargetRowView row, bool selected)
        {
            var bgSprite = selected ? _targetRowSelectedSprite : _targetRowNormalSprite;
            ApplySlicedOrSimple(row.BgImage, bgSprite,
                selected ? new Color(0.86f, 0.93f, 0.82f, 0.98f) : new Color(0.96f, 0.92f, 0.85f, 0.95f));
            QdaoTeamWindowShell.AttachContactShadow(row.BgImage, -2f, selected ? 0.18f : 0.12f, jadeShadow: selected);
            row.CheckImage.gameObject.SetActive(selected);
        }

        private void EnsureTargetPool(int count)
        {
            while (_targetRows.Count < count)
            {
                int idx = _targetRows.Count;
                float rowW = _targetViewport.sizeDelta.x;
                var root = QdaoUguiFactory.CreateRect("TargetRow_" + idx, _targetContent, 0f, 0f, rowW, TargetRowHeight);
                var bg = root.gameObject.AddComponent<Image>();
                bg.raycastTarget = true;
                var btn = root.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                QdaoTeamWindowShell.ConfigureButtonFeedback(btn);

                var check = QdaoUguiFactory.CreateImage("Check", root, 14f, 33f, 28f, 28f, _targetCheckSprite, raycastTarget: false);
                check.preserveAspect = true;
                check.color = _targetCheckSprite != null ? new Color(0.45f, 0.86f, 0.56f, 1f) : HpGreen;

                var avatarPedestal = QdaoUguiFactory.CreateImage("AvatarSlot", root, 48f, 8f, 78f, 78f,
                    _detailPedestalSprite ?? _slotNormalSprite, raycastTarget: false);
                avatarPedestal.preserveAspect = true;
                QdaoTeamWindowShell.AttachContactShadow(avatarPedestal, -1.5f, 0.14f, jadeShadow: false);

                var avatarMask = QdaoUguiFactory.CreateRect("AvatarMask", root, 56f, 16f, 62f, 62f);
                avatarMask.gameObject.AddComponent<RectMask2D>();
                var avatar = QdaoUguiFactory.CreateImage("Avatar", avatarMask, 0f, 0f, 62f, 62f, null, raycastTarget: false);
                avatar.preserveAspect = true;

                var nameTxt = QdaoMaster1to1.CreateStyledText(root, "Name", string.Empty,
                    138f, 12f, 200f, 34f, 23f, InkDark, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 16f);

                var rolePill = CreateSliceImage(root, "RolePill", new Rect(138f, 50f, 108f, 30f),
                    _pillRoleSprite, new Color(0.84f, 0.91f, 0.80f, 0.95f));
                QdaoTeamWindowShell.AttachContactShadow(rolePill, -1.5f, 0.14f, jadeShadow: false);
                var roleText = QdaoMaster1to1.CreateStyledText(rolePill.transform, "RoleText", string.Empty,
                    8f, 0f, 92f, 30f, 17f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var hpLabel = QdaoMaster1to1.CreateStyledText(root, "HpLabel", string.Empty,
                    348f, 14f, 54f, 26f, 18f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft);
                var hpTrack = CreateSliceImage(root, "HpTrack", new Rect(406f, 16f, 250f, 24f),
                    _barTrackSprite, new Color(0.32f, 0.28f, 0.22f, 0.88f));
                var hpFill = QdaoUguiFactory.CreateImage("HpFill", hpTrack.transform, 3f, 2f, 244f, 20f, _barFillHpSprite, raycastTarget: false);
                ConfigureHorizontalBarFill(hpFill, _barFillHpSprite, HpGreen);
                var hpValue = QdaoMaster1to1.CreateStyledText(hpTrack.transform, "HpValue", string.Empty,
                    6f, 0f, 238f, 24f, 15f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var mpLabel = QdaoMaster1to1.CreateStyledText(root, "MpLabel", string.Empty,
                    348f, 50f, 54f, 26f, 18f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft);
                var mpTrack = CreateSliceImage(root, "MpTrack", new Rect(406f, 52f, 250f, 24f),
                    _barTrackSprite, new Color(0.32f, 0.28f, 0.22f, 0.88f));
                var mpFill = QdaoUguiFactory.CreateImage("MpFill", mpTrack.transform, 3f, 2f, 244f, 20f, _barFillMpSprite, raycastTarget: false);
                ConfigureHorizontalBarFill(mpFill, _barFillMpSprite, MpBlue);
                var mpValue = QdaoMaster1to1.CreateStyledText(mpTrack.transform, "MpValue", string.Empty,
                    6f, 0f, 238f, 24f, 15f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var row = new TargetRowView
                {
                    Root = root,
                    BgImage = bg,
                    Button = btn,
                    CheckImage = check,
                    AvatarImage = avatar,
                    NameText = nameTxt,
                    RolePillImage = rolePill,
                    RolePillText = roleText,
                    HpLabel = hpLabel,
                    HpFill = hpFill,
                    HpValue = hpValue,
                    MpLabel = mpLabel,
                    MpFill = mpFill,
                    MpValue = mpValue,
                };
                btn.onClick.AddListener(() => OnTargetRowClicked(row));
                _targetRows.Add(row);
            }
        }

        private void OnTargetRowClicked(TargetRowView row)
        {
            if (row == null || row.ActorId == 0UL) return;
            _selectedTargetId = row.ActorId;
            for (int i = 0; i < _targetRows.Count; i++)
            {
                if (_targetRows[i].Root.gameObject.activeSelf)
                    ApplyTargetRowSelectedVisual(_targetRows[i], _targetRows[i].ActorId == _selectedTargetId);
            }
            RefreshActionButtons();
        }

        private void RefreshActionButtons()
        {
            var item = FindSelectedItem();
            bool hasUsesLeft = _lastIsPve || BattleItemBagModel.RemainingPvpUses(_lastPvpUsedCount) > 0u;
            bool canPick = item != null && hasUsesLeft;
            bool canConfirm = canPick && _selectedTargetId != 0UL;

            _pickOnFieldButton.interactable = canPick;
            _confirmUseButton.interactable = canConfirm;
            if (_pickOnFieldButton.targetGraphic is Image secImg)
                secImg.color = canPick ? Color.white : new Color(0.84f, 0.84f, 0.84f, 0.65f);
            if (_confirmUseButton.targetGraphic is Image priImg)
                priImg.color = canConfirm ? Color.white : new Color(0.75f, 0.78f, 0.76f, 0.65f);
        }

        private void OnPickOnFieldClicked()
        {
            var item = FindSelectedItem();
            if (item == null) return;
            uint itemId = item.ItemTableId;
            string itemName = item.DisplayName;
            _backdropRoot.gameObject.SetActive(false);
            _onPickOnField?.Invoke(itemId, itemName);
        }

        private void OnConfirmUseClicked()
        {
            var item = FindSelectedItem();
            if (item == null || _selectedTargetId == 0UL) return;
            uint itemId = item.ItemTableId;
            ulong targetId = _selectedTargetId;
            _backdropRoot.gameObject.SetActive(false);
            _onConfirmUse?.Invoke(itemId, targetId);
        }

        private Sprite LoadIcon(string resourcePath)
        {
            if (string.IsNullOrWhiteSpace(resourcePath)) return null;
            if (_iconCache.TryGetValue(resourcePath, out var cached) && cached != null) return cached;
            var sp = Resources.Load<Sprite>(resourcePath);
            if (sp != null) _iconCache[resourcePath] = sp;
            return sp;
        }

        private static void CreateVerticalHairline(UnityEngine.Transform parent, string name, float x, float y, float height)
        {
            var img = QdaoUguiFactory.CreateImage(name, parent, x, y, 2f, height, null, raycastTarget: false);
            img.color = QdaoTeamWindowShell.HairlineGold;
        }

        private static void ApplySlicedOrSimple(Image img, Sprite sprite, Color fallbackColor)
        {
            if (img == null) return;
            img.sprite = sprite;
            if (sprite != null)
            {
                img.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = 1f;
                img.preserveAspect = false;
                img.color = Color.white;
            }
            else
            {
                img.type = Image.Type.Simple;
                img.color = fallbackColor;
            }
        }

        private static Image CreateSliceImage(UnityEngine.Transform parent, string name, Rect rect, Sprite sprite, Color fallbackColor)
        {
            var img = QdaoUguiFactory.CreateImage(name, parent, rect.x, rect.y, rect.width, rect.height, sprite, raycastTarget: false);
            ApplySlicedOrSimple(img, sprite, fallbackColor);
            return img;
        }

        private static void ConfigureHorizontalBarFill(Image fill, Sprite sprite, Color fallbackColor)
        {
            if (sprite != null)
            {
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.color = Color.white;
            }
            else
            {
                fill.color = fallbackColor;
            }
        }

        private static void BuildScrollbar(UnityEngine.Transform parent, string name, ScrollRect scroll, Rect rect, Sprite trackSprite, Sprite thumbSprite)
        {
            var track = QdaoUguiFactory.CreateImage(name, parent, rect.x, rect.y, rect.width, rect.height, trackSprite, raycastTarget: true);
            if (trackSprite != null)
            {
                track.type = trackSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                track.color = new Color(1f, 1f, 1f, 0.72f);
            }
            else
            {
                track.color = new Color(0.58f, 0.48f, 0.34f, 0.22f);
            }

            var handle = QdaoUguiFactory.CreateImage("Handle", track.transform, 2f, 0f, rect.width - 4f, rect.height, thumbSprite, raycastTarget: true);
            handle.rectTransform.anchorMin = Vector2.zero;
            handle.rectTransform.anchorMax = Vector2.one;
            handle.rectTransform.offsetMin = new Vector2(2f, 12f);
            handle.rectTransform.offsetMax = new Vector2(-2f, -12f);
            ApplySlicedOrSimple(handle, thumbSprite, new Color(0.28f, 0.56f, 0.38f, 0.9f));

            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }
    }
}
