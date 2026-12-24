using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.UI.Ugui.TeamStyle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 战斗道具背包弹窗（统一收敛至 QdaoTeamWindowShell + UI_Common_TeamStyle / WorldHudV3 共享图集 + UI_Icons_Items 丹药图集）：
    /// - 仅列出本场战斗可用道具（BattleStateS2C.SelfItems），支持「全部 / 回血 / 回蓝 / 双补」页签筛选；
    /// - 右侧展示选中道具详情与友方目标列表（己方角色、己方灵宠、队友角色、队友灵宠），
    ///   支持「确认使用」直接对所选友方角色/灵宠施药，或「战场点选」收起背包在战场点选友方单位；
    /// - 严格在 BattleFidelityArt.ApplyHud 之后构造，依托 QdaoTeamWindowShell 9-slice 窗壳与 QdaoMaster1to1Fit
    ///   确保 1920×1080 横屏 scale=1.000 清晰显示、竖屏/窄屏安全等比缩放零裁切，零整屏死图与重复散切片。
    /// </summary>
    public sealed class BattleItemBagPanel
    {
        public const string ArtRoot = "UI/Ugui/Battle/ItemBag";
        public const float NativeWidth = 1680f;
        public const float NativeHeight = 944f;

        private const float BodyWidth = 1440f;
        private const float BodyHeight = 804f;
        private const int MinVisibleSlots = 12;
        private const int SlotColumns = 4;
        private const float SlotSpacingX = 10f;
        private const float SlotSpacingY = 8f;
        private const float TargetRowHeight = 94f;
        private const float TargetRowSpacing = 6f;

        private static readonly Color InkDark = QdaoTeamWindowShell.Ink;
        private static readonly Color InkBrown = QdaoTeamWindowShell.MutedInk;
        private static readonly Color Ivory = QdaoTeamWindowShell.Ivory;
        private static readonly Color HpGreen = QdaoUguiTheme.Html("#18803E");
        private static readonly Color MpBlue = QdaoUguiTheme.Html("#1A6DB3");
        private static readonly Color RemainRed = QdaoUguiTheme.Html("#B62E26");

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

        private readonly Image _detailIconSlot;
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
            public TMP_Text NameText;
            public TMP_Text CountText;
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
            _barTrackSprite = QdaoTeamWindowShell.LoadHud("bar_track");
            _barFillHpSprite = QdaoTeamWindowShell.LoadHud("bar_fill_hp");
            _barFillMpSprite = QdaoTeamWindowShell.LoadHud("bar_fill_mp");
            _scrollTrackSprite = QdaoTeamWindowShell.LoadCommon("win_input_field") ?? _targetRowNormalSprite;
            _scrollThumbSprite = _btnPrimarySprite;

            _backdropRoot = QdaoMaster1to1.CreateDimBackdrop(parent, "BattleItemBagPanel", new Color(0.05f, 0.08f, 0.06f, 0.68f));
            var dismissBtn = _backdropRoot.gameObject.AddComponent<Button>();
            dismissBtn.transition = Selectable.Transition.None;
            dismissBtn.onClick.AddListener(Hide);

            // 1. 公共 TeamStyle 窗壳（9-slice 外框 + 平铺宣纸纹 + 顶中云匾 + 圆玉关闭钮 + 流苏 + 桃花 + 淡墨远山）
            var window = QdaoTeamWindowShell.CreateWindow(
                _backdropRoot,
                "BattleItemBag",
                BodyWidth,
                BodyHeight,
                UiText.Get(UiTextIds.UI_BATTLE_0542),
                Hide);

            _frame = window.StageRoot;
            _fit = window.StageRoot.GetComponent<QdaoMaster1to1Fit>();
            _titleText = window.TitleText;
            _titleText.name = "BagTitle";
            _closeButton = window.CloseButton;
            _closeButton.name = "BagClose";

            var content = window.ContentRoot;

            // 2. 顶部摘要信息条
            QdaoTeamWindowShell.CreateCard(content, "SummaryBarCard", 36f, 48f, 1368f, 54f);
            var taijiSprite = QdaoTeamWindowShell.LoadHud("icon_level_taiji");
            if (taijiSprite != null)
            {
                var taijiImg = QdaoUguiFactory.CreateImage("ActorTalisman", content, 52f, 57f, 36f, 36f, taijiSprite, raycastTarget: false);
                taijiImg.preserveAspect = true;
            }

            _actorText = QdaoMaster1to1.CreateStyledText(content, "ActorLabel", string.Empty,
                96f, 54f, 278f, 42f,
                23f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 16f);

            _itemCountText = QdaoMaster1to1.CreateStyledText(content, "ItemCountLabel", string.Empty,
                384f, 54f, 216f, 42f,
                23f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 16f);

            var scopeImg = CreateSliceImage(content, "ScopePill", new Rect(614f, 55f, 424f, 40f),
                _pillRoleSprite, new Color(0.20f, 0.44f, 0.34f, 0.95f));
            _scopePillText = QdaoMaster1to1.CreateStyledText(scopeImg.transform, "ScopePillText", UiText.Get(UiTextIds.UI_BATTLE_0545),
                14f, 0f, 396f, 40f,
                19f, _pillRoleSprite != null ? Ivory : Ivory, QdaoUiTypographyRole.Primary,
                TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            var limitImg = CreateSliceImage(content, "LimitPill", new Rect(1052f, 55f, 336f, 40f),
                _targetRowSelectedSprite, new Color(0.94f, 0.91f, 0.82f, 0.96f));
            _limitPillText = QdaoMaster1to1.CreateStyledText(limitImg.transform, "LimitPillText", string.Empty,
                14f, 0f, 308f, 40f,
                19f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            // 3. 左栏底卡 + 4 个分类页签
            QdaoTeamWindowShell.CreateCard(content, "LeftBagCard", 36f, 114f, 744f, 656f);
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
                float tabX = 52f + i * 180f;
                const float tabY = 128f;
                const float tabW = 172f;
                const float tabH = 54f;
                var initSprite = i == 0 ? _tabSelectedSprite : _tabNormalSprite;
                var btn = QdaoUguiFactory.CreateArtButton("Tab_" + spec.Cat, content, tabX, tabY, tabW, tabH, initSprite, out var img);
                ApplySlicedOrSimple(img, initSprite, i == 0 ? QdaoUguiTheme.GuildDeepJade : QdaoUguiTheme.PanelPaper);
                QdaoTeamWindowShell.ConfigureButtonFeedback(btn);
                var cat = spec.Cat;
                btn.onClick.AddListener(() => SelectCategory(cat));
                var lbl = QdaoMaster1to1.CreateStyledText(btn.transform, "Label", UiText.Get(spec.LabelId),
                    10f, 0f, tabW - 20f, tabH, 25f, i == 0 ? Ivory : InkDark,
                    i == 0 ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 17f);
                _tabButtons[i] = btn;
                _tabImages[i] = img;
                _tabLabels[i] = lbl;
            }

            // 4. 左侧 4×3 可滚动战斗道具格
            _slotViewport = QdaoUguiFactory.CreateRect("BagGridViewport", content, 52f, 192f, 690f, 524f);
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
            BuildScrollbar(content, "BagScrollbar", _slotScroll, new Rect(748f, 196f, 16f, 516f), _scrollTrackSprite, _scrollThumbSprite);

            var emptyCard = QdaoTeamWindowShell.CreateCard(content, "BagEmptyOverlay", 138f, 384f, 540f, 126f);
            _emptyOverlay = emptyCard.gameObject;
            _emptyOverlayText = QdaoMaster1to1.CreateStyledText(emptyCard.transform, "BagEmptyText",
                UiText.Get(UiTextIds.UI_BATTLE_0564), 18f, 10f, 504f, 106f,
                24f, InkBrown, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, wrap: true, autoSize: true, minFontSize: 17f);
            _emptyOverlay.SetActive(false);

            _footerText = QdaoMaster1to1.CreateStyledText(content, "BagFooterText", UiText.Get(UiTextIds.UI_BATTLE_0551),
                54f, 724f, 708f, 36f,
                19f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, autoSize: true, minFontSize: 14f);

            // 5. 右上：选中道具详情卡
            QdaoTeamWindowShell.CreateCard(content, "DetailCard", 796f, 114f, 608f, 208f);
            _detailIconSlot = QdaoTeamWindowShell.CreateSlot(content, "DetailIconSlot", 816f, 142f, 152f, selected: true);
            _detailIcon = QdaoUguiFactory.CreateImage("DetailIcon", content, 832f, 158f, 120f, 120f, null, raycastTarget: false);
            _detailIcon.preserveAspect = true;

            _detailName = QdaoMaster1to1.CreateStyledText(content, "DetailName", string.Empty,
                986f, 128f, 248f, 42f,
                30f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 20f);

            var detailPillSprite = QdaoTeamWindowShell.LoadCommon("win_section_header") ?? _pillRoleSprite;
            _detailTypePill = CreateSliceImage(content, "DetailTypePill", new Rect(1242f, 131f, 144f, 36f),
                detailPillSprite, new Color(0.20f, 0.44f, 0.34f, 0.95f));
            _detailTypeText = QdaoMaster1to1.CreateStyledText(_detailTypePill.transform, "DetailTypeText", string.Empty,
                10f, 0f, 124f, 36f,
                18f, Ivory, QdaoUiTypographyRole.Primary, TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);

            _detailEffect = QdaoMaster1to1.CreateStyledText(content, "DetailEffect", string.Empty,
                986f, 176f, 244f, 32f,
                22f, HpGreen, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            _detailRemain = QdaoMaster1to1.CreateStyledText(content, "DetailRemain", string.Empty,
                1236f, 176f, 148f, 32f,
                21f, RemainRed, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 15f);

            _detailScope = QdaoMaster1to1.CreateStyledText(content, "DetailScope", UiText.Get(UiTextIds.UI_BATTLE_0558),
                986f, 212f, 398f, 30f,
                20f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

            _detailDesc = QdaoMaster1to1.CreateStyledText(content, "DetailDesc", string.Empty,
                986f, 246f, 398f, 62f,
                18f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.TopLeft, wrap: true, autoSize: true, minFontSize: 14f);

            _detailEmptyText = QdaoMaster1to1.CreateStyledText(content, "DetailEmptyText", UiText.Get(UiTextIds.UI_BATTLE_0565),
                820f, 180f, 560f, 76f,
                26f, InkBrown, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center);
            _detailEmptyText.gameObject.SetActive(false);

            // 6. 右中：友方存活角色 & 灵宠目标列表
            QdaoTeamWindowShell.CreateCloudDivider(content, "TargetCloudDivider", 808f, 320f, 584f);
            if (_targetCheckSprite != null)
            {
                var dImg = QdaoUguiFactory.CreateImage("TargetHeadingIcon", content, 800f, 344f, 22f, 22f, _targetCheckSprite, raycastTarget: false);
                dImg.preserveAspect = true;
            }

            _targetHeading = QdaoMaster1to1.CreateStyledText(content, "TargetHeading", UiText.Get(UiTextIds.UI_BATTLE_0559),
                828f, 336f, 304f, 36f,
                25f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 18f);

            _targetSubHint = QdaoMaster1to1.CreateStyledText(content, "TargetSubHint", UiText.Get(UiTextIds.UI_BATTLE_0560),
                1140f, 338f, 260f, 32f,
                19f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 14f);

            _targetViewport = QdaoUguiFactory.CreateRect("TargetViewport", content, 796f, 376f, 584f, 304f);
            var tvImg = _targetViewport.gameObject.AddComponent<Image>();
            tvImg.color = new Color(0f, 0f, 0f, 0.001f);
            tvImg.raycastTarget = true;
            _targetViewport.gameObject.AddComponent<RectMask2D>();
            _targetContent = QdaoUguiFactory.CreateRect("TargetContent", _targetViewport, 0f, 0f, 584f, 304f);
            _targetScroll = _targetViewport.gameObject.AddComponent<ScrollRect>();
            _targetScroll.viewport = _targetViewport;
            _targetScroll.content = _targetContent;
            _targetScroll.horizontal = false;
            _targetScroll.vertical = true;
            _targetScroll.movementType = ScrollRect.MovementType.Clamped;
            _targetScroll.scrollSensitivity = 48f;
            BuildScrollbar(content, "TargetScrollbar", _targetScroll, new Rect(1386f, 378f, 16f, 300f), _scrollTrackSprite, _scrollThumbSprite);

            _targetEmptyText = QdaoMaster1to1.CreateStyledText(content, "TargetEmptyText", UiText.Get(UiTextIds.UI_BATTLE_0566),
                812f, 486f, 552f, 80f,
                22f, InkBrown, QdaoUiTypographyRole.Body, TextAlignmentOptions.Center, wrap: true);
            _targetEmptyText.gameObject.SetActive(false);

            // 7. 右下双操作按钮：「战场点选」与「确认使用」
            _pickOnFieldButton = QdaoUguiFactory.CreateArtButton("BattleItemPickOnField", content,
                796f, 694f, 282f, 72f, _btnSecondarySprite, out var secImg);
            ApplySlicedOrSimple(secImg, _btnSecondarySprite, QdaoUguiTheme.PanelPaper);
            QdaoTeamWindowShell.ConfigureButtonFeedback(_pickOnFieldButton);
            _pickOnFieldButton.onClick.AddListener(OnPickOnFieldClicked);
            _pickOnFieldLabel = QdaoMaster1to1.CreateStyledText(_pickOnFieldButton.transform, "Label", UiText.Get(UiTextIds.UI_BATTLE_0562),
                18f, 0f, 246f, 72f,
                26f, InkDark, QdaoUiTypographyRole.Heading, TextAlignmentOptions.Center, autoSize: true, minFontSize: 18f);

            _confirmUseButton = QdaoUguiFactory.CreateArtButton("BattleItemConfirmUse", content,
                1094f, 694f, 310f, 72f, _btnPrimarySprite, out var priImg);
            ApplySlicedOrSimple(priImg, _btnPrimarySprite, QdaoUguiTheme.GuildDeepJade);
            QdaoTeamWindowShell.ConfigureButtonFeedback(_confirmUseButton);
            _confirmUseButton.onClick.AddListener(OnConfirmUseClicked);
            _confirmUseLabel = QdaoMaster1to1.CreateStyledText(_confirmUseButton.transform, "Label", UiText.Get(UiTextIds.UI_BATTLE_0563),
                20f, 0f, 270f, 72f,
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
                _tabLabels[i].color = active ? Ivory : InkDark;
                QdaoUguiTheme.ApplyTypography(_tabLabels[i], active ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
        }

        private void RefreshSlots(int totalKinds)
        {
            int slotCount = Math.Max(MinVisibleSlots, ((_filteredItems.Count + SlotColumns - 1) / SlotColumns) * SlotColumns);
            EnsureSlotPool(slotCount);

            const float cellW = 160f;
            const float cellH = 148f;
            const float startX = 10f;
            const float startY = 8f;

            for (int i = 0; i < _slotViews.Count; i++)
            {
                var view = _slotViews[i];
                bool show = i < slotCount;
                view.Root.gameObject.SetActive(show);
                if (!show) continue;

                int row = i / SlotColumns;
                int col = i % SlotColumns;
                float x = startX + col * (cellW + SlotSpacingX);
                float y = startY + row * (cellH + SlotSpacingY);
                view.Root.anchoredPosition = new Vector2(x, -y);
                view.Root.sizeDelta = new Vector2(cellW, cellH);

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
                    view.NameText.text = string.Empty;
                    view.CountText.text = string.Empty;
                }
            }

            int totalRows = (slotCount + SlotColumns - 1) / SlotColumns;
            float contentH = startY * 2f + totalRows * cellH + Math.Max(0, totalRows - 1) * SlotSpacingY;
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
                selected ? new Color(0.76f, 0.92f, 0.78f, 0.98f) : new Color(0.95f, 0.90f, 0.80f, 0.95f));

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
                var root = QdaoUguiFactory.CreateRect("BagSlot_" + idx, _slotContent, 0f, 0f, 160f, 148f);
                var frameGo = QdaoUguiFactory.CreateStretch("Frame", root, Vector4.zero);
                var frameImg = frameGo.gameObject.AddComponent<Image>();
                frameImg.raycastTarget = true;
                var btn = root.gameObject.AddComponent<Button>();
                btn.targetGraphic = frameImg;
                QdaoTeamWindowShell.ConfigureButtonFeedback(btn);

                var icon = QdaoUguiFactory.CreateImage("Icon", root, 34f, 10f, 92f, 92f, null, raycastTarget: false);
                icon.preserveAspect = true;

                var nameTxt = QdaoMaster1to1.CreateStyledText(root, "Name", string.Empty,
                    12f, 108f, 102f, 30f, 19f, InkDark, QdaoUiTypographyRole.Body,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 13f);
                var countTxt = QdaoMaster1to1.CreateStyledText(root, "Count", string.Empty,
                    108f, 108f, 40f, 30f, 20f, InkDark, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 14f);

                var view = new ItemSlotView
                {
                    Root = root,
                    FrameImage = frameImg,
                    Button = btn,
                    IconImage = icon,
                    NameText = nameTxt,
                    CountText = countTxt,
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
            _detailIconSlot.gameObject.SetActive(hasItem);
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
                    t.IsPet ? new Color(0.95f, 0.84f, 0.62f, 0.95f) : new Color(0.82f, 0.90f, 0.78f, 0.95f));
                bool darkPill = t.RoleKind == BattleAllyRoleKind.SelfHero && pillSprite != null;
                row.RolePillText.color = darkPill ? Ivory : InkDark;
                QdaoUguiTheme.ApplyTypography(row.RolePillText, darkPill ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Body);

                row.HpLabel.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0096);
                row.MpLabel.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0097);
                row.HpFill.fillAmount = t.HealthRatio;
                row.MpFill.fillAmount = t.ManaRatio;
                row.HpValue.text = $"{t.Health}/{t.MaxHealth}";
                row.MpValue.text = $"{t.Mana}/{t.MaxMana}";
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

                var check = QdaoUguiFactory.CreateImage("Check", root, 12f, 33f, 28f, 28f, _targetCheckSprite, raycastTarget: false);
                check.preserveAspect = true;
                if (_targetCheckSprite == null) check.color = HpGreen;

                QdaoTeamWindowShell.CreateSlot(root, "AvatarSlot", 46f, 8f, 78f);
                var avatarMask = QdaoUguiFactory.CreateRect("AvatarMask", root, 52f, 14f, 66f, 66f);
                avatarMask.gameObject.AddComponent<RectMask2D>();
                var avatar = QdaoUguiFactory.CreateImage("Avatar", avatarMask, 0f, 0f, 66f, 66f, null, raycastTarget: false);
                avatar.preserveAspect = true;

                var nameTxt = QdaoMaster1to1.CreateStyledText(root, "Name", string.Empty,
                    136f, 12f, 152f, 34f, 22f, InkDark, QdaoUiTypographyRole.Heading,
                    TextAlignmentOptions.MidlineLeft, autoSize: true, minFontSize: 15f);

                var rolePill = CreateSliceImage(root, "RolePill", new Rect(136f, 50f, 96f, 30f), _pillRoleSprite, new Color(0.84f, 0.91f, 0.80f, 0.95f));
                var roleText = QdaoMaster1to1.CreateStyledText(rolePill.transform, "RoleText", string.Empty,
                    6f, 0f, 84f, 30f, 17f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var hpLabel = QdaoMaster1to1.CreateStyledText(root, "HpLabel", string.Empty,
                    294f, 14f, 52f, 26f, 18f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft);
                var hpTrack = CreateSliceImage(root, "HpTrack", new Rect(350f, 16f, 214f, 24f), _barTrackSprite, new Color(0.32f, 0.28f, 0.22f, 0.88f));
                var hpFill = QdaoUguiFactory.CreateImage("HpFill", hpTrack.transform, 3f, 2f, 208f, 20f, _barFillHpSprite, raycastTarget: false);
                ConfigureHorizontalBarFill(hpFill, _barFillHpSprite, HpGreen);
                var hpValue = QdaoMaster1to1.CreateStyledText(hpTrack.transform, "HpValue", string.Empty,
                    4f, 0f, 206f, 24f, 15f, Ivory, QdaoUiTypographyRole.Primary,
                    TextAlignmentOptions.Center, autoSize: true, minFontSize: 12f);

                var mpLabel = QdaoMaster1to1.CreateStyledText(root, "MpLabel", string.Empty,
                    294f, 50f, 52f, 26f, 18f, InkDark, QdaoUiTypographyRole.Body, TextAlignmentOptions.MidlineLeft);
                var mpTrack = CreateSliceImage(root, "MpTrack", new Rect(350f, 52f, 214f, 24f), _barTrackSprite, new Color(0.32f, 0.28f, 0.22f, 0.88f));
                var mpFill = QdaoUguiFactory.CreateImage("MpFill", mpTrack.transform, 3f, 2f, 208f, 20f, _barFillMpSprite, raycastTarget: false);
                ConfigureHorizontalBarFill(mpFill, _barFillMpSprite, MpBlue);
                var mpValue = QdaoMaster1to1.CreateStyledText(mpTrack.transform, "MpValue", string.Empty,
                    4f, 0f, 206f, 24f, 15f, Ivory, QdaoUiTypographyRole.Primary,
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
