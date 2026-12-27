using System.Collections.Generic;
using MmorpgClient.UI.Viewport;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui
{
    public enum WorldHudCategory { Cultivation, Adventure, Arena, Social, Trade }
    public enum WorldHudEntry
    {
        Role, Pet, Bag, Missions, Activities, Battle, Spectate, Rank,
        Team, Guild, Social, Mail, Trade, Map, Channel, Skills, MysteryMerchant, TeamFollow,
        BattleScript, // 追加在末尾:不挪动已有入口的枚举值
        AfkPass, // 挂机月卡(AfkPassUiRoot);落在「游历」
        BattleReport, // PVP 战报回放(BattleUiRoot);落在「论剑」
        Appearance, // 角色形象切换与 1 小时免费试用(AppearanceUiRoot);落在「修行」
        Ranked, // 论剑排位首发 V1(RankedUiRoot);落在「论剑」
        Tournament, // 全服赛季战队锦标赛《群仙问道赛》V1(TournamentUiRoot);落在「论剑」
        SkillCraft, // 率土式分卷宗技能制书与未学书架(SkillUiRoot.OpenCrafting);落在「修行」
        ProxyCraft, // 主城西市名匠代打摊位(SkillUiRoot.OpenProxyStalls);落在「交易」
        SpiritShop, // 官方灵石百宝阁 V1(SpiritShopUiRoot);落在「交易」
        JianghuDuel, // 天墉生死擂与江湖恩怨录(JianghuUiRoot);落在「论剑」
        PlayerExp, // 主城左上道行经验迷你玉带(CoreGameplayUiRoot);常驻
        CoreHub, // 主城右下紧凑坞「五行玩法」入口(CoreGameplayUiRoot);常驻
        CoreProgressPill, // 主城左下轻进度胶囊(CoreGameplayUiRoot);常驻
        CityNpc, // 主城右下紧凑坞「归元八友」入口(CityNpcUiRoot);归元城常驻
        CitySettings // 顶左独立游戏设置齿轮钮(CitySettingsUiRoot);常驻
    }

    /// <summary>
    /// 统一组织主城全部常驻与分类入口（采用 WorldHudV3 同源母图切件），不夺取各系统会话状态与事件所有权。
    /// 各按钮仍保留在原所属 HUD Canvas 下，借由 CanvasGroup 与 WorldHudLayout 统一实现数学级零重叠。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldHudNavigation : MonoBehaviour
    {
        private sealed class Slot
        {
            public WorldHudEntry Id;
            public RectTransform Source, Container, Proxy, Clip;
            public CanvasGroup Visibility;
            public Button Button;
            public TMP_Text Label;
            public Image Icon, HitImage;
            public GameObject NoticeDot;
            public float PreferredHeight;
            public bool Available => Source != null && Source.gameObject.activeInHierarchy;
        }

        private const float PanelX = 1420f, PanelY = 188f, PanelWidth = 708f;
        private const float TileWidth = 300f, TileHeight = 102f;
        private const float CategoryFirstX = 1320f, CategoryY = 20f;
        public const float MerchantEntryWidth = 360f;
        public static Rect MerchantEntryBounds => new Rect(
            CategoryFirstX - MerchantEntryWidth - 32f, CategoryY, MerchantEntryWidth, 68f);

        private static readonly WorldHudEntry[] EntryOrder =
            (WorldHudEntry[])System.Enum.GetValues(typeof(WorldHudEntry));
        private const string NewArt = "UI/Ugui/WorldHud20261022/";
        private const string V3Art = "UI/Ugui/WorldHudV3/";
        private static readonly Color Ink = QdaoUguiTheme.Html("#244C3E");
        private static readonly Color SecondaryInk = QdaoUguiTheme.Html("#6B604A");
        private static readonly Color MerchantIvory = QdaoUguiTheme.Html("#FAF2DC");
        private static readonly Color DividerGold = new Color(0.75f, 0.62f, 0.36f, 0.65f);
        private static readonly UiLocalizationCache<string[]> CategoryNamesCache = new UiLocalizationCache<string[]>(() => new[]
        {
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0001),
            UiText.Get(UiTextIds.UI_GAMEPLAY_0289),
            UiText.Get(UiTextIds.UI_RANKED_0160),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0003),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0004)
        });
        private static string[] CategoryNames => CategoryNamesCache.Value;
        private static readonly UiLocalizationCache<string[]> CategoryDescriptionsCache = new UiLocalizationCache<string[]>(() => new[]
        {
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0005),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0006),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0023),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0007),
            UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0008)
        });
        private static string[] CategoryDescriptions => CategoryDescriptionsCache.Value;
        private static readonly string[] CategoryV3Icons =
        {
            V3Art + "icon_cat_cultivation",
            V3Art + "icon_cat_adventure",
            V3Art + "icon_cat_arena",
            V3Art + "icon_cat_social",
            V3Art + "icon_cat_trade"
        };
        private static readonly string[] CategoryFallbackIcons =
        {
            NewArt + "skills", NewArt + "missions", NewArt + "battle", NewArt + "team", NewArt + "trade"
        };

        private readonly List<Slot> _slots = new();
        private readonly Dictionary<WorldHudEntry, bool> _entryNotices = new();
        private readonly Button[] _tabs = new Button[5];
        private readonly Image[] _tabPlates = new Image[5];
        private readonly Image[] _tabIcons = new Image[5];
        private readonly TMP_Text[] _tabNames = new TMP_Text[5];
        private readonly bool[] _categoryAvailable = new bool[5];
        private readonly Sprite[] _categorySprites = new Sprite[5];
        private Sprite _normalTab, _selectedTab, _actionCard, _actionCardPrimary, _goldDot;
        private Sprite _battleOrbBg, _quickTileBg, _settingsBtnBg, _settingsIcon, _merchantCompactSprite;
        private GameObject _socialNotice;
        private RectTransform _socialNoticeRect;
        private RectTransform _chrome, _panel, _close;
        private GameObject _dismiss;
        private TMP_Text _title, _description;
        private Image _categoryIllustration;
        private GameObject _locationBoard;
        private Button _topCollapseButton;
        private TMP_Text _topCollapseLabel;
        private bool _categoriesCollapsed;
        private Slot _skills, _skillCraft, _proxyCraft, _citySettings;
        private WorldHudLayout _layout;
        private int _lastAppliedLanguageVersion = -1;

        public static WorldHudNavigation Instance { get; private set; }
        public RectTransform Root { get; private set; }
        public WorldHudCategory? CurrentCategory { get; private set; }

        public static void Register(WorldHudEntry id, RectTransform rect, Button button, TMP_Text label)
        {
            if (rect == null || button == null || label == null) return;
            EnsureInstance();
            Instance.AddSlot(id, rect, button, label);
        }

        /// <summary>注册带内部复合控件的常驻 HUD 条（如左上经验条、左下轻进度胶囊），不覆盖其内部皮肤与子按钮。</summary>
        public static void RegisterComposite(WorldHudEntry id, RectTransform rect)
        {
            if (rect == null) return;
            EnsureInstance();
            Instance.AddSlot(id, rect, null, null);
        }

        public static void SetCompositePreferredHeight(WorldHudEntry id, float height)
        {
            if (Instance == null) return;
            bool changed = false;
            foreach (var slot in Instance._slots)
            {
                if (slot.Id != id) continue;
                if (!Mathf.Approximately(slot.PreferredHeight, height))
                {
                    slot.PreferredHeight = height;
                    changed = true;
                }
            }
            if (changed)
            {
                Instance._layout?.MarkDirty();
                Instance.RefreshPresentation();
            }
        }

        public static void SetEntryNotice(WorldHudEntry id, bool active)
        {
            if (Instance == null) return;
            Instance._entryNotices[id] = active;
            Instance.ApplyEntryNotices();
        }

        private static void EnsureInstance()
        {
            if (Instance != null) return;
            var owner = new GameObject("[WorldHudNavigation]");
            if (Application.isPlaying) DontDestroyOnLoad(owner);
            var navigation = owner.AddComponent<WorldHudNavigation>();
            if (Instance == null)
            {
                Instance = navigation;
                navigation.Build();
            }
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
            Build();
        }

        private void Build()
        {
            var canvasObject = new GameObject("WorldHudCanvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 底板层排序 139，位于各业务源 HUD (140) 之下、全部正式窗口 (160+) 之下。
            canvas.sortingOrder = 139;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            Root = QdaoUguiFactory.CreateStretch("WorldHudDesign", canvasObject.transform, Vector4.zero);
            _chrome = QdaoUguiFactory.CreateStretch("Navigation", Root, Vector4.zero);

            _normalTab = LoadPreferred(V3Art + "tab_normal", NewArt + "chrome/tab-normal");
            _selectedTab = LoadPreferred(V3Art + "tab_selected", NewArt + "chrome/tab-selected");
            _actionCard = LoadPreferred(V3Art + "action_card", NewArt + "chrome/entry-card");
            _actionCardPrimary = LoadPreferred(V3Art + "action_card_primary", V3Art + "action_card");
            _goldDot = LoadPreferred(V3Art + "gold_dot_badge", "UI/Ugui/RefreshV8/status_dot_orange");
            _battleOrbBg = Resources.Load<Sprite>(V3Art + "battle_orb_bg") ?? _actionCardPrimary;
            _quickTileBg = Resources.Load<Sprite>(V3Art + "quick_tile_bg") ?? _actionCard;
            _settingsBtnBg = Resources.Load<Sprite>(V3Art + "settings_btn_bg") ?? LoadPreferred(V3Art + "side_collapse_btn", V3Art + "tab_normal");
            _settingsIcon = Resources.Load<Sprite>(V3Art + "icon_settings") ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");
            _merchantCompactSprite = Resources.Load<Sprite>(V3Art + "merchant_banner_compact") ?? Resources.Load<Sprite>(V3Art + "merchant_pill");

            var dismiss = QdaoUguiFactory.CreateHitButton("CloseCategoriesOutside", _chrome, 0, 0, 2560, 1080);
            dismiss.onClick.AddListener(() => ShowCategory(null));
            _dismiss = dismiss.gameObject;
            var dismissRect = (RectTransform)dismiss.transform;
            dismissRect.anchorMin = Vector2.zero;
            dismissRect.anchorMax = Vector2.one;
            dismissRect.offsetMin = dismissRect.offsetMax = Vector2.zero;

            // 分类展开宣纸卷轴面板（使用同源 WorldHudV3/side_frame）
            _panel = QdaoUguiFactory.CreateRect("SystemCategoryPanel", _chrome,
                PanelX, PanelY, PanelWidth, 424);
            var paper = _panel.gameObject.AddComponent<Image>();
            paper.sprite = LoadPreferred(V3Art + "side_frame", NewArt + "chrome/frame");
            paper.type = Image.Type.Sliced;
            paper.raycastTarget = true;
            _title = QdaoUguiFactory.CreateText("CategoryTitle", _panel, 56, 22, 340, 46,
                UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0001), 36, Ink);
            QdaoUguiTheme.ApplyEmphasisTypography(_title, true);
            _description = QdaoUguiFactory.CreateText("CategoryDescription", _panel, 56, 70, 500, 30,
                CategoryDescriptions[0], 22, SecondaryInk);
            _categoryIllustration = QdaoUguiFactory.CreateImage("CategoryIllustration", _panel,
                536, 18, 76, 76, EntryIcon(WorldHudEntry.Skills));
            _categoryIllustration.preserveAspect = true;
            var close = QdaoUguiFactory.CreateArtButton("CloseCategory", _panel, 630, 22, 52, 54,
                LoadPreferred("UI/Ugui/TeamStyleCommon/win_close_btn", "UI/Ugui/TeamV2/close"), out var closeImage);
            closeImage.preserveAspect = true;
            _close = (RectTransform)close.transform;
            close.onClick.AddListener(() => ShowCategory(null));
            close.gameObject.name = UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0009);

            for (int i = 0; i < _tabs.Length; i++)
            {
                int index = i;
                _categorySprites[i] = LoadPreferred(CategoryV3Icons[i], CategoryFallbackIcons[i]);
                var tab = QdaoUguiFactory.CreateArtButton("WorldHudCategory_" + (WorldHudCategory)i,
                    _chrome, CategoryFirstX + i * 112, CategoryY, 106, 68,
                    _normalTab, out var plate);
                plate.type = Image.Type.Sliced;
                var icon = QdaoUguiFactory.CreateImage("CategoryIcon", tab.transform, 10, 14, 40, 40,
                    _categorySprites[i]);
                icon.preserveAspect = true;
                var name = QdaoUguiFactory.CreateText("CategoryName", tab.transform, 52, 10, 48, 48,
                    CategoryNames[i], 24, Ink, TextAlignmentOptions.Center);
                QdaoUguiTheme.ApplyEmphasisTypography(name, true);
                if (i == (int)WorldHudCategory.Social)
                {
                    var notice = QdaoUguiFactory.CreateImage("PendingMailOrTeamNotice", tab.transform,
                        82, 4, 20, 20, _goldDot);
                    notice.preserveAspect = true;
                    _socialNotice = notice.gameObject;
                    _socialNoticeRect = (RectTransform)notice.transform;
                }
                ConfigureFeedback(tab);
                tab.onClick.AddListener(() =>
                    ShowCategory(CurrentCategory == (WorldHudCategory)index ? null : (WorldHudCategory)index));
                _tabs[i] = tab;
                _tabPlates[i] = plate;
                _tabIcons[i] = icon;
                _tabNames[i] = name;
            }

            // 顶左紧凑地图与线路整合宣纸横牌（与右侧 56px 设置齿轮钮合宽 440px，严丝合缝对齐左栏）
            var location = QdaoUguiFactory.CreateImage("LocationPaper", _chrome, 20, 20, 376, 68,
                LoadPreferred(V3Art + "location_plate", NewArt + "chrome/location"));
            location.type = Image.Type.Sliced;
            var minimapFrame = QdaoUguiFactory.CreateImage("MinimapThumbFrame", location.transform, 52, 15, 38, 38,
                QdaoWindowShellV3.LoadPaperCard(), false);
            if (minimapFrame.sprite != null && minimapFrame.sprite.border.sqrMagnitude > 0f)
                minimapFrame.type = Image.Type.Sliced;
            var minimapArt = QdaoUguiFactory.CreateImage("MinimapThumbArt", minimapFrame.transform, 3, 3, 32, 32,
                Resources.Load<Sprite>("UI/Ugui/WorldMapV2/world_map_paper_panel")
                ?? QdaoWindowShellV3.LoadPaperCard(), false);
            minimapArt.preserveAspect = true;
            var minimapPin = QdaoUguiFactory.CreateImage("MinimapThumbPin", minimapFrame.transform, 9, 9, 20, 20,
                Resources.Load<Sprite>("UI/Ugui/WorldMapV2/map_pin_base_normal") ?? Resources.Load<Sprite>(V3Art + "icon_map"), false);
            minimapPin.preserveAspect = true;
            var divider = QdaoUguiFactory.CreateImage("LocationDivider", location.transform, 262, 16, 2, 36, null);
            divider.color = DividerGold;
            divider.raycastTarget = false;
            _locationBoard = location.gameObject;

            _topCollapseButton = QdaoUguiFactory.CreateArtButton("TopCategoryCollapseBtn", _chrome,
                0, 0, 48, 68, LoadPreferred(V3Art + "side_collapse_btn", V3Art + "tab_normal"), out var collapsePlate);
            collapsePlate.type = Image.Type.Sliced;
            _topCollapseLabel = QdaoUguiFactory.CreateText("TopCategoryCollapseLabel", _topCollapseButton.transform,
                4, 0, 40, 68, UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0031), 20, Ink, TextAlignmentOptions.Center);
            QdaoUguiTheme.ApplyEmphasisTypography(_topCollapseLabel, true);
            _topCollapseLabel.enableAutoSizing = true;
            _topCollapseLabel.fontSizeMin = 14;
            _topCollapseLabel.fontSizeMax = 22;
            _topCollapseLabel.raycastTarget = false;
            ConfigureFeedback(_topCollapseButton);
            _topCollapseButton.onClick.AddListener(ToggleTopCategories);

            _layout = new WorldHudLayout(_chrome, _panel, _tabs, _locationBoard, _topCollapseButton);
            Canvas.preWillRenderCanvases += SyncAllLayout;
            ViewportProfileService.OnViewportChanged += HandleViewportChanged;

            var skills = QdaoUguiFactory.CreateHitButton("SkillsEntry", Root, 0, 0, TileWidth, TileHeight);
            var skillLabel = QdaoUguiFactory.CreateText("SkillsLabel", skills.transform, 0, 0,
                TileWidth, 36, UiText.Get(UiTextIds.GAME_SKILLS_0088), 28, QdaoCoreFidelityArt.Ink, TextAlignmentOptions.Center);
            skills.onClick.AddListener(Skills.SkillUiRoot.Open);
            _skills = CreateSlot(WorldHudEntry.Skills, (RectTransform)skills.transform, skills, skillLabel);
            skills.onClick.AddListener(() => ShowCategory(null));

            var skillCraft = QdaoUguiFactory.CreateHitButton("SkillCraftEntry", Root, 0, 0, TileWidth, TileHeight);
            var skillCraftLabel = QdaoUguiFactory.CreateText("SkillCraftLabel", skillCraft.transform, 0, 0,
                TileWidth, 36, UiText.Get(UiTextIds.UI_SKILLS_0130), 28, QdaoCoreFidelityArt.Ink, TextAlignmentOptions.Center);
            skillCraft.onClick.AddListener(() => Skills.SkillUiRoot.OpenCrafting());
            _skillCraft = CreateSlot(WorldHudEntry.SkillCraft, (RectTransform)skillCraft.transform, skillCraft, skillCraftLabel);
            skillCraft.onClick.AddListener(() => ShowCategory(null));

            var proxyCraft = QdaoUguiFactory.CreateHitButton("ProxyCraftEntry", Root, 0, 0, TileWidth, TileHeight);
            var proxyCraftLabel = QdaoUguiFactory.CreateText("ProxyCraftLabel", proxyCraft.transform, 0, 0,
                TileWidth, 36, UiText.Get(UiTextIds.UI_SKILLS_0131), 28, QdaoCoreFidelityArt.Ink, TextAlignmentOptions.Center);
            proxyCraft.onClick.AddListener(Skills.SkillUiRoot.OpenProxyStalls);
            _proxyCraft = CreateSlot(WorldHudEntry.ProxyCraft, (RectTransform)proxyCraft.transform, proxyCraft, proxyCraftLabel);
            proxyCraft.onClick.AddListener(() => ShowCategory(null));

            var citySettings = QdaoUguiFactory.CreateHitButton("CitySettingsEntry", Root, 0, 0, 56f, 64f);
            var citySettingsLabel = QdaoUguiFactory.CreateText("CitySettingsLabel", citySettings.transform, 0, 0,
                56f, 64f, UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003), 18, Ink, TextAlignmentOptions.Center);
            citySettings.onClick.AddListener(CitySettingsUiRoot.Open);
            _citySettings = CreateSlot(WorldHudEntry.CitySettings, (RectTransform)citySettings.transform, citySettings, citySettingsLabel);
            citySettings.onClick.AddListener(() => ShowCategory(null));
            RefreshPresentation();
        }

        private void AddSlot(WorldHudEntry id, RectTransform rect, Button button, TMP_Text label)
        {
            _slots.RemoveAll(slot =>
            {
                if (slot.Source != null) return false;
                _layout.Entry(slot.Id, false);
                return true;
            });
            foreach (var slot in _slots)
                if (slot.Source == rect) return;
            _slots.Add(CreateSlot(id, rect, button, label));
            if (button != null) button.onClick.AddListener(() => ShowCategory(null));
            RefreshPresentation();
        }

        private Slot CreateSlot(WorldHudEntry id, RectTransform rect, Button button, TMP_Text label)
        {
            RectTransform clip = null;
            var parent = rect.parent;
            if (!IsQuick(id))
            {
                clip = QdaoUguiFactory.CreateRect("WorldHudClip_" + id, parent, 0, 0, TileWidth, TileHeight);
                clip.gameObject.AddComponent<RectMask2D>();
                parent = clip;
            }
            var container = QdaoUguiFactory.CreateRect("WorldHudSlot_" + id, parent,
                0, 0, TileWidth, TileHeight);
            var group = container.gameObject.AddComponent<CanvasGroup>();
            if (clip != null)
                container.gameObject.AddComponent<WorldHudScrollRelay>().Target = _layout.TileScroll;
            rect.SetParent(container, false);

            // 复合自绘常驻控件（左上道行经验条/头像框、左下聊天+轻进度胶囊）：保留内部所有控件与同源皮肤
            if (id == WorldHudEntry.PlayerExp || id == WorldHudEntry.CoreProgressPill)
            {
                float initialHeight = rect.sizeDelta.y;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0f, 1f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.localScale = UnityEngine.Vector3.one;
                return new Slot
                {
                    Id = id, Source = rect, Container = container, Button = button, Label = label,
                    Visibility = group, Clip = clip, Proxy = _layout.Entry(id, false),
                    PreferredHeight = initialHeight
                };
            }

            // 顶中神秘商人：无下垂灯笼紧凑青玉轻玉匾（360×68 零越界）
            if (id == WorldHudEntry.MysteryMerchant)
            {
                Place(rect, 0, 0, MerchantEntryWidth, 68f);
                if (_merchantCompactSprite != null && button != null)
                {
                    var hitImg = button.GetComponent<Image>();
                    if (hitImg != null)
                    {
                        hitImg.sprite = null;
                        hitImg.color = new Color(1f, 1f, 1f, 0.001f);
                        hitImg.raycastTarget = true;
                    }
                    var visual = QdaoUguiFactory.CreateImage("MerchantPlaqueV3", button.transform,
                        2f, -3f, 356f, 74f, _merchantCompactSprite, raycastTarget: false);
                    visual.preserveAspect = true;
                    visual.transform.SetAsFirstSibling();
                    if (label != null)
                    {
                        label.transform.SetAsLastSibling();
                        Place(label.rectTransform, 50f, 16f, 260f, 38f);
                        label.color = MerchantIvory;
                        QdaoUguiTheme.ApplyEmphasisTypography(label, true);
                        label.alignment = TextAlignmentOptions.Center;
                        label.enableAutoSizing = true;
                        label.fontSizeMin = 14f;
                        label.fontSizeMax = 20f;
                        label.textWrappingMode = TextWrappingModes.NoWrap;
                        label.overflowMode = TextOverflowModes.Overflow;
                        QdaoUguiTheme.ApplyTypographyAuto(label);
                    }
                }
                return new Slot
                {
                    Id = id, Source = rect, Container = container, Button = button, Label = label,
                    Visibility = group, Clip = clip, Proxy = _layout.Entry(id, false)
                };
            }

            Place(rect, 0, 0, TileWidth, TileHeight);
            var buttonRect = (RectTransform)button.transform;
            if (buttonRect != rect) Place(buttonRect, 0, 0, TileWidth, TileHeight);
            var hit = button.GetComponent<Image>();
            foreach (var decoration in button.GetComponentsInChildren<Image>(true))
                if (decoration != hit) decoration.enabled = false;
            if (hit != null)
            {
                hit.sprite = _actionCard;
                hit.type = Image.Type.Sliced;
                hit.color = Color.white;
                hit.raycastTarget = true;
            }
            var icon = QdaoUguiFactory.CreateImage("SystemIcon_" + id, button.transform,
                14, 11, 78, 78, EntryIcon(id));
            icon.preserveAspect = true;
            label.transform.SetAsLastSibling();
            Place(label.rectTransform, 98, 12, TileWidth - 114, 38);
            label.fontSize = 28;
            label.enableAutoSizing = true;
            label.fontSizeMin = 19;
            label.fontSizeMax = 28;
            QdaoUguiTheme.ApplyEmphasisTypography(label, true);
            label.color = Ink;
            QdaoUguiTheme.ApplyTypographyAuto(label);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            button.targetGraphic = hit;
            ConfigureFeedback(button);

            GameObject noticeDot = null;
            if (id == WorldHudEntry.CitySettings)
            {
                Place(rect, 0, 0, 56f, 64f);
                if (buttonRect != rect) Place(buttonRect, 0, 0, 56f, 64f);
                if (hit != null)
                {
                    hit.sprite = _settingsBtnBg;
                    hit.type = hit.sprite != null && hit.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    hit.color = Color.white;
                }
                icon.sprite = _settingsIcon;
                Place(icon.rectTransform, 11f, 15f, 34f, 34f);
                Place(label.rectTransform, 0f, 0f, 56f, 64f);
                label.alpha = 0f; // 仅保留节点与文案供测试及无障碍语义读取
            }
            else if (id == WorldHudEntry.Battle)
            {
                Place(rect, 0, 0, 96f, 96f);
                if (buttonRect != rect) Place(buttonRect, 0, 0, 96f, 96f);
                if (hit != null)
                {
                    hit.sprite = _battleOrbBg;
                    hit.type = Image.Type.Simple;
                    hit.preserveAspect = true;
                    hit.color = Color.white;
                }
                Place(icon.rectTransform, 22f, 13f, 52f, 42f);
                Place(label.rectTransform, 8f, 55f, 80f, 26f);
                label.alignment = TextAlignmentOptions.Center;
                label.color = QdaoUguiTheme.Cream;
                label.fontStyle = FontStyles.Normal;
                label.fontSize = label.fontSizeMax = 21f;
                label.fontSizeMin = 15f;
                QdaoUguiTheme.ApplyTypography(label, QdaoUiTypographyRole.Primary);
            }
            else if (IsCompactTile(id))
            {
                Place(rect, 0, 0, 78f, 80f);
                if (buttonRect != rect) Place(buttonRect, 0, 0, 78f, 80f);
                if (hit != null)
                {
                    hit.sprite = _quickTileBg;
                    hit.type = hit.sprite != null && hit.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    hit.color = Color.white;
                }
                Place(icon.rectTransform, 17f, 7f, 44f, 44f);
                Place(label.rectTransform, 3f, 51f, 72f, 24f);
                label.alignment = TextAlignmentOptions.Center;
                label.color = Ink;
                label.fontSize = label.fontSizeMax = 18f;
                label.fontSizeMin = 12f;
                if (id == WorldHudEntry.CoreHub)
                {
                    var dot = QdaoUguiFactory.CreateImage("CoreHubNoticeDot", button.transform, 56f, 2f, 18f, 18f, _goldDot);
                    dot.preserveAspect = true;
                    dot.raycastTarget = false;
                    noticeDot = dot.gameObject;
                    noticeDot.SetActive(_entryNotices.TryGetValue(id, out bool on) && on);
                }
            }
            else if (id == WorldHudEntry.Map || id == WorldHudEntry.Channel)
            {
                bool map = id == WorldHudEntry.Map;
                float width = map ? 152f : 98f;
                Place(rect, 0, 0, width, 64f);
                if (buttonRect != rect) Place(buttonRect, 0, 0, width, 64f);
                if (hit != null) { hit.sprite = null; hit.color = new Color(1, 1, 1, .001f); }
                icon.enabled = false;
                Place(label.rectTransform, 4f, 0f, width - 8f, 64f);
                label.alignment = TextAlignmentOptions.Center;
                label.fontSize = label.fontSizeMax = map ? 24f : 22f;
                label.fontSizeMin = 16f;
                button.targetGraphic = label;
            }
            else if (id == WorldHudEntry.Bag)
            {
                Place(rect, 0, 0, 88f, 96f);
                if (buttonRect != rect) Place(buttonRect, 0, 0, 88f, 96f);
                if (hit != null) { hit.sprite = null; hit.color = new Color(1, 1, 1, .001f); }
                Place(icon.rectTransform, 6f, 0f, 76f, 64f);
                var plate = QdaoUguiFactory.CreateImage("QuickEntryPlaque", button.transform,
                    2f, 64f, 84f, 30f, LoadPreferred(V3Art + "bag_plaque", NewArt + "chrome/name-tag"));
                plate.type = Image.Type.Sliced;
                plate.transform.SetAsLastSibling();
                Place(label.rectTransform, 4f, 64f, 80f, 30f);
                label.color = QdaoUguiTheme.Cream;
                label.fontStyle = FontStyles.Normal;
                label.alignment = TextAlignmentOptions.Center;
                label.fontSize = label.fontSizeMax = 19f;
                label.fontSizeMin = 14f;
                QdaoUguiTheme.ApplyTypography(label, QdaoUiTypographyRole.Primary);
                label.transform.SetAsLastSibling();
                button.targetGraphic = icon;
            }
            else
            {
                QdaoUguiFactory.CreateText("SystemPurpose", button.transform, 99f, 54f,
                    TileWidth - 115f, 28f, Purpose(id), 21f, SecondaryInk);
            }

            return new Slot
            {
                Id = id, Source = rect, Container = container, Button = button, Label = label,
                Icon = icon, HitImage = hit,
                Visibility = group, Clip = clip, NoticeDot = noticeDot, Proxy = _layout.Entry(id, false)
            };
        }

        private void ApplyEntryNotices()
        {
            for (int i = 0; i < _slots.Count; ++i)
            {
                var slot = _slots[i];
                if (slot?.NoticeDot == null) continue;
                bool active = _entryNotices.TryGetValue(slot.Id, out bool on) && on;
                if (slot.NoticeDot.activeSelf != active) slot.NoticeDot.SetActive(active);
            }
        }

        private static void ConfigureFeedback(Button button)
        {
            button.transition = Selectable.Transition.ColorTint;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1, .95f, .82f, 1);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.78f, .88f, .80f, 1);
            colors.disabledColor = new Color(.6f, .6f, .6f, .65f);
            colors.fadeDuration = .08f;
            button.colors = colors;
            Tweening.UiInteractiveFeedback.AttachButtonPress(button);
        }

        private void ToggleTopCategories()
        {
            _categoriesCollapsed = !_categoriesCollapsed;
            if (_categoriesCollapsed && CurrentCategory.HasValue)
            {
                CurrentCategory = null;
                _layout?.ResetScroll();
            }
            _layout?.MarkDirty();
            RefreshPresentation();
        }

        public void ShowCategory(WorldHudCategory? category)
        {
            if (category.HasValue && _categoriesCollapsed)
                _categoriesCollapsed = false;
            if (CurrentCategory != category) _layout?.ResetScroll();
            CurrentCategory = category;
            RefreshPresentation();
        }

        private void LateUpdate()
        {
#if ENABLE_INPUT_SYSTEM
            if (CurrentCategory.HasValue && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                CurrentCategory = null;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (CurrentCategory.HasValue && Input.GetKeyDown(KeyCode.Escape)) CurrentCategory = null;
#endif
            RefreshPresentation();
        }

        public void RefreshPresentation()
        {
            if (_chrome == null) return;
            if (_layout == null || _skills == null || _skillCraft == null || _proxyCraft == null ||
                _dismiss == null || _panel == null ||
                _locationBoard == null || _socialNotice == null || _title == null ||
                _description == null || _categoryIllustration == null || _close == null)
            {
                _chrome.gameObject.SetActive(false);
                return;
            }
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (_tabs[i] != null && _tabPlates[i] != null && _tabNames[i] != null) continue;
                _chrome.gameObject.SetActive(false);
                return;
            }
            _slots.RemoveAll(slot =>
            {
                if (slot.Source != null) return false;
                _layout.Entry(slot.Id, false);
                return true;
            });

            bool available = false, roleAvailable = false, locationAvailable = false;
            System.Array.Clear(_categoryAvailable, 0, _categoryAvailable.Length);
            bool socialNotice = false;
            foreach (var slot in _slots)
            {
                if (!slot.Available) continue;
                available = true;
                if (slot.Id == WorldHudEntry.Role) roleAvailable = true;
                if (slot.Id == WorldHudEntry.Map || slot.Id == WorldHudEntry.Channel) locationAvailable = true;
                if (!IsQuick(slot.Id)) _categoryAvailable[(int)Category(slot.Id)] = true;
                if ((slot.Id == WorldHudEntry.Team || slot.Id == WorldHudEntry.Mail || slot.Id == WorldHudEntry.Social) &&
                    slot.Label != null && slot.Label.text.Contains("·")) socialNotice = true;
            }
            if (roleAvailable)
            {
                _categoryAvailable[(int)WorldHudCategory.Cultivation] = true;
                _categoryAvailable[(int)WorldHudCategory.Trade] = true;
            }
            if (!available || (CurrentCategory.HasValue && !_categoryAvailable[(int)CurrentCategory.Value]))
                CurrentCategory = null;

            if (_lastAppliedLanguageVersion != UiText.SnapshotVersion)
            {
                _lastAppliedLanguageVersion = UiText.SnapshotVersion;
                var catNames = CategoryNames;
                for (int i = 0; i < _tabNames.Length && i < catNames.Length; i++)
                {
                    if (_tabNames[i] != null) _tabNames[i].text = catNames[i];
                }
                if (_skills?.Label != null) _skills.Label.text = UiText.Get(UiTextIds.GAME_SKILLS_0088);
                if (_skillCraft?.Label != null) _skillCraft.Label.text = UiText.Get(UiTextIds.UI_SKILLS_0130);
                if (_proxyCraft?.Label != null) _proxyCraft.Label.text = UiText.Get(UiTextIds.UI_SKILLS_0131);
                if (_citySettings?.Label != null) _citySettings.Label.text = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWLOGINUTILITIES_0003);
            }

            _chrome.gameObject.SetActive(available);
            _dismiss.SetActive(available && CurrentCategory.HasValue);
            _panel.gameObject.SetActive(available && CurrentCategory.HasValue);
            _locationBoard.SetActive(locationAvailable);
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].interactable = _categoryAvailable[i];
                bool selected = CurrentCategory == (WorldHudCategory)i;
                _tabPlates[i].sprite = selected ? _selectedTab : _normalTab;
                _tabNames[i].color = selected ? QdaoUguiTheme.Cream : Ink;
                _tabNames[i].fontStyle = FontStyles.Normal;
                QdaoUguiTheme.ApplyTypography(_tabNames[i], selected ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
            _socialNotice.SetActive(socialNotice);

            int position = 0;
            foreach (var entry in EntryOrder)
            {
                foreach (var slot in _slots)
                {
                    if (slot.Id != entry) continue;
                    bool show = slot.Available && (IsQuick(slot.Id) || CurrentCategory == Category(slot.Id));
                    SetShown(slot, show);
                    _layout.Entry(slot.Id, show);
                    if (!IsQuick(slot.Id) && show) position++;
                }
            }
            bool skillsShown = roleAvailable && CurrentCategory == WorldHudCategory.Cultivation;
            SetShown(_skills, skillsShown);
            _layout.Entry(WorldHudEntry.Skills, skillsShown);
            if (skillsShown) position++;
            SetShown(_skillCraft, skillsShown);
            _layout.Entry(WorldHudEntry.SkillCraft, skillsShown);
            if (skillsShown) position++;
            bool proxyShown = roleAvailable && CurrentCategory == WorldHudCategory.Trade;
            SetShown(_proxyCraft, proxyShown);
            _layout.Entry(WorldHudEntry.ProxyCraft, proxyShown);
            if (proxyShown) position++;
            // 游戏设置提拔为顶左常驻齿轮钮，不再占分类抽屉格子
            SetShown(_citySettings, available);
            _layout.Entry(WorldHudEntry.CitySettings, available);

            if (_topCollapseLabel != null)
                _topCollapseLabel.text = UiText.Get(_categoriesCollapsed ? UiTextIds.UI_WORLDHUDNAVIGATION_0032 : UiTextIds.UI_WORLDHUDNAVIGATION_0031);
            float expPrefH = 0f;
            float progPrefH = 0f;
            foreach (var s in _slots)
            {
                if (s.Id == WorldHudEntry.PlayerExp && s.PreferredHeight > expPrefH) expPrefH = s.PreferredHeight;
                if (s.Id == WorldHudEntry.CoreProgressPill && s.PreferredHeight > progPrefH) progPrefH = s.PreferredHeight;
            }
            _layout.Rebuild(position, locationAvailable, available && CurrentCategory.HasValue,
                _categoriesCollapsed, expPrefH, progPrefH);

            // 极窄屏打开分类抽屉时若横坐标触及左栏，临时自动隐去左栏经验条与轻进度胶囊，确保数学零重叠。
            if (_layout.LeftColumnCollidesWithPanel)
            {
                for (int i = 0; i < _slots.Count; ++i)
                {
                    var id = _slots[i].Id;
                    if (id == WorldHudEntry.PlayerExp || id == WorldHudEntry.CoreProgressPill)
                        SetShown(_slots[i], false);
                }
            }

            SyncAllLayout();
            LayoutCategoryTabs();
            ApplyEntryNotices();
            WorldSideHudRoot.Instance?.ApplyResponsiveLayout(_layout.Side);
            if (CurrentCategory.HasValue)
            {
                _title.text = CategoryNames[(int)CurrentCategory.Value];
                _description.text = CategoryDescriptions[(int)CurrentCategory.Value];
                _categoryIllustration.sprite = _categorySprites[(int)CurrentCategory.Value];
                bool compact = _layout.Columns == 1;
                float width = _layout.PanelWidth;
                _title.rectTransform.sizeDelta = new Vector2(width - 196, 46);
                _description.rectTransform.sizeDelta = new Vector2(width - 110, 30);
                _description.enableAutoSizing = true;
                _description.fontSizeMin = 16;
                _description.fontSizeMax = 22;
                _categoryIllustration.gameObject.SetActive(!compact);
                Place(_close, width - 70, 26, 44, 44);
            }
        }

        private static void SetShown(Slot slot, bool visible)
        {
            if (slot == null || slot.Visibility == null) return;
            slot.Visibility.alpha = visible ? 1f : 0f;
            slot.Visibility.interactable = visible;
            slot.Visibility.blocksRaycasts = visible;
        }

        private void SyncLayout(Slot slot)
        {
            if (slot == null || slot.Container == null || _layout == null) return;
            if (slot.Clip != null) WorldHudLayout.CopyBounds(_layout.TileViewport, slot.Clip);
            WorldHudLayout.CopyBounds(slot.Proxy, slot.Container);
        }

        private void SyncAllLayout()
        {
            foreach (var slot in _slots) SyncLayout(slot);
            SyncLayout(_skills);
            SyncLayout(_skillCraft);
            SyncLayout(_proxyCraft);
            SyncLayout(_citySettings);
        }

        private void LayoutCategoryTabs()
        {
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (_tabs[i] == null || _tabNames[i] == null) continue;
                var tabRect = (RectTransform)_tabs[i].transform;
                float tw = tabRect.rect.width > 1f ? tabRect.rect.width : 106f;
                float th = tabRect.rect.height > 1f ? tabRect.rect.height : 68f;
                bool compact = tw < 130f;
                CenterIconAndLabel(_tabIcons[i], _tabNames[i], tw, th,
                    compact ? 30f : 36f, compact ? 38f : 44f, compact ? 4f : 6f,
                    compact ? 16f : 18f, compact ? 22f : 26f);
                if (i == (int)WorldHudCategory.Social && _socialNoticeRect != null)
                    Place(_socialNoticeRect, Mathf.Max(8f, tw - 24f), 4f, 18f, 18f);
            }
        }

        private static void CenterIconAndLabel(Image icon, TMP_Text label, float width, float height,
            float minIconSize, float maxIconSize, float gap, float minFontSize = 18f, float maxFontSize = 28f)
        {
            if (label == null) return;
            float iconSize = icon != null ? Mathf.Clamp(height * 0.56f, minIconSize, maxIconSize) : 0f;
            float availTextW = Mathf.Max(32f, width - iconSize - (icon != null ? gap : 0f) - 18f);
            float prefW = Mathf.Min(availTextW, label.GetPreferredValues(label.text ?? string.Empty).x + 6f);
            float groupW = iconSize + (icon != null ? gap : 0f) + prefW;
            float startX = Mathf.Max(9f, (width - groupW) * 0.5f);
            if (icon != null)
                Place(icon.rectTransform, startX, (height - iconSize) * 0.5f, iconSize, iconSize);
            Place(label.rectTransform, startX + iconSize + (icon != null ? gap : 0f), 0f, prefW, height);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableAutoSizing = true;
            label.fontSizeMin = minFontSize;
            label.fontSizeMax = maxFontSize;
        }

        private void HandleViewportChanged(ViewportSnapshot snapshot)
        {
            if (this == null) return;
            _layout?.MarkDirty();
            RefreshPresentation();
        }

        private static bool IsQuick(WorldHudEntry id)
            => IsCompactTile(id) || id == WorldHudEntry.Battle || id == WorldHudEntry.Bag ||
                id == WorldHudEntry.Map || id == WorldHudEntry.Channel ||
                id == WorldHudEntry.MysteryMerchant || id == WorldHudEntry.PlayerExp ||
                id == WorldHudEntry.CoreProgressPill || id == WorldHudEntry.CitySettings;

        private static bool IsCompactTile(WorldHudEntry id)
            => id == WorldHudEntry.Spectate || id == WorldHudEntry.Role ||
                id == WorldHudEntry.CoreHub || id == WorldHudEntry.CityNpc ||
                id == WorldHudEntry.TeamFollow;

        private static WorldHudCategory Category(WorldHudEntry id) => id switch
        {
            WorldHudEntry.Pet or WorldHudEntry.Skills or WorldHudEntry.SkillCraft or WorldHudEntry.Appearance => WorldHudCategory.Cultivation,
            WorldHudEntry.Missions or WorldHudEntry.Activities or WorldHudEntry.BattleScript or WorldHudEntry.AfkPass => WorldHudCategory.Adventure,
            WorldHudEntry.Ranked or WorldHudEntry.Tournament or WorldHudEntry.JianghuDuel or WorldHudEntry.Rank or WorldHudEntry.BattleReport => WorldHudCategory.Arena,
            WorldHudEntry.Team or WorldHudEntry.Guild or WorldHudEntry.Social or WorldHudEntry.Mail => WorldHudCategory.Social,
            WorldHudEntry.Trade or WorldHudEntry.ProxyCraft or WorldHudEntry.SpiritShop => WorldHudCategory.Trade,
            _ => WorldHudCategory.Adventure
        };

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = UnityEngine.Vector3.one;
        }

        private static Sprite LoadPreferred(string primaryPath, string fallbackPath)
            => Resources.Load<Sprite>(primaryPath)
                ?? Resources.Load<Sprite>(fallbackPath)
                ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");

        private static Sprite LoadIcon(string path, string fallback)
            => Resources.Load<Sprite>(path) ?? QdaoUguiTheme.RequireSprite(fallback);

        private static Sprite EntryIcon(WorldHudEntry id)
        {
            // 主城常驻核心图标优先加载与预览图 100% 同源的 WorldHudV3 切片
            string v3Icon = id switch
            {
                WorldHudEntry.Map => V3Art + "icon_map",
                WorldHudEntry.Battle => V3Art + "icon_battle",
                WorldHudEntry.Spectate => V3Art + "icon_spectate",
                WorldHudEntry.Role => V3Art + "icon_role",
                WorldHudEntry.CoreHub => V3Art + "icon_core_hub",
                WorldHudEntry.CityNpc => V3Art + "icon_city_npc",
                WorldHudEntry.Bag => V3Art + "icon_bag",
                _ => null
            };
            if (!string.IsNullOrEmpty(v3Icon))
            {
                var v3Sprite = Resources.Load<Sprite>(v3Icon);
                if (v3Sprite != null) return v3Sprite;
            }

            if (id == WorldHudEntry.Tournament)
                return Resources.Load<Sprite>("UI/Ugui/MailV1/round_badge_taiji")
                    ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");
            if (id == WorldHudEntry.SkillCraft)
                return SeasonEconomyUiArt.LoadCraftIcon("item_enlightenment_page")
                    ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");
            if (id == WorldHudEntry.ProxyCraft)
                return SeasonEconomyUiArt.LoadCraftControl("mastery_badge_grandmaster")
                    ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");
            if (id == WorldHudEntry.SpiritShop)
                return Resources.Load<Sprite>("UI/Ugui/SpiritShopV1/ui/hud_entry_spirit_shop")
                    ?? SeasonEconomyUiArt.LoadTradeSlice("badge_item_tradable_t")
                    ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");
            if (id == WorldHudEntry.JianghuDuel)
                return Resources.Load<Sprite>("UI/Ugui/JianghuDuelV1/hud_entry_jianghu")
                    ?? QdaoUguiTheme.RequireSprite("UI/Ugui/RefreshV8/round_badge_taiji");

            var path = NewArt + id.ToString().ToLowerInvariant();
            return LoadIcon(path, "UI/Ugui/RefreshV8/round_badge_taiji");
        }

        private static string Purpose(WorldHudEntry id) => id switch
        {
            WorldHudEntry.Pet => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0010), WorldHudEntry.Skills => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0011),
            WorldHudEntry.Missions => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0012), WorldHudEntry.Activities => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0013),
            WorldHudEntry.Rank => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0014), WorldHudEntry.Team => UiText.Get(UiTextIds.UI_TEAM_0015),
            WorldHudEntry.Guild => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0015), WorldHudEntry.Social => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0016),
            WorldHudEntry.Mail => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0017), WorldHudEntry.Trade => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0018),
            WorldHudEntry.BattleScript => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0019),
            WorldHudEntry.AfkPass => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0020),
            WorldHudEntry.BattleReport => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0021),
            WorldHudEntry.Appearance => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0022),
            WorldHudEntry.Ranked => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0023),
            WorldHudEntry.Tournament => UiText.Get(UiTextIds.GAME_TOURNAMENT_0246),
            WorldHudEntry.SkillCraft => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0024),
            WorldHudEntry.ProxyCraft => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0025),
            WorldHudEntry.SpiritShop => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0026),
            WorldHudEntry.JianghuDuel => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0027),
            WorldHudEntry.CoreHub => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0028),
            WorldHudEntry.CityNpc => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0029),
            WorldHudEntry.CitySettings => UiText.Get(UiTextIds.UI_WORLDHUDNAVIGATION_0030),
            _ => string.Empty
        };

        private void OnDestroy()
        {
            Canvas.preWillRenderCanvases -= SyncAllLayout;
            ViewportProfileService.OnViewportChanged -= HandleViewportChanged;
            _layout = null;
            if (Instance == this) Instance = null;
        }
    }
}
