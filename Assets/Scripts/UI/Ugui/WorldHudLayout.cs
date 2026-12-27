using System.Collections.Generic;
using MmorpgClient.UI.Viewport;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 主城大世界 HUD 单一布局权威（V4 紧凑图标坞 + 5 大均衡分组 + 双形态数学级零重叠）：
    /// - 横屏模式（Landscape，基准 1920×1080）：顶左定位+独立设置钮、顶中无灯笼轻玉匾、顶右 5 分组（修行/游历/论剑/仙友/交易）、左栏经验/任务/进度、右下紧凑图标坞（释放右侧 >82% 视野）；
    /// - 竖屏模式（Portrait，基准 1080×1920）：顶左合拢定位+设置钮+经验+商人（避让右上胶囊）、右下窄拇指列、下沿进度+角色+福袋、底部玉座等宽 5 大分类页签。
    /// 各功能按钮仍留在原属 Canvas/会话祖先内，由 CopyBounds 同步包围盒，不改变所有权。
    /// </summary>
    public sealed class WorldHudLayout
    {
        private const float Margin = 20f;
        private const float Gap = 10f;
        private const float HeaderRowHeight = 68f;
        private const float LocationWidth = 376f;
        private const float SettingsBtnWidth = 56f;
        private const float MerchantWidth = 360f;
        private const float TopCollapseWidth = 48f;
        private const float CategoryTabWidth = 106f;
        private const float CategoryTabGap = 6f;
        private const float CategoriesTotalWidth = CategoryTabWidth * 5f + CategoryTabGap * 4f; // 554
        private const float QuickTileWidth = 78f;
        private const float QuickTileHeight = 80f;
        private const float BattleOrbSize = 96f;
        private const float BagWidth = 88f;
        private const float BagHeight = 96f;
        private const float LeftExpWidth = 440f;
        private const float LeftExpHeight = 62f;
        private const float LeftProgressMaxWidth = 540f;
        private const float LeftProgressHeight = 58f;

        // 竖屏专属人机工程尺寸（1080×1920 逻辑空间）
        private const float PortraitDockHeight = 118f;
        private const float PortraitDockButtonHeight = 78f;
        private const float PortraitDockMaxWidth = 1040f;
        private const float PortraitDockTabMaxWidth = 156f;
        private const string PortraitDockSpritePath = "UI/Ugui/WindowShellsV3/Portrait/portrait_hud_dock";

        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly Button[] _tabs;
        private readonly RectTransform _collapseButton;
        private readonly RectTransform _safe, _header, _topRow, _secondRow, _categories;
        private readonly RectTransform _headerLeftSpacer, _headerRightSpacer;
        private readonly RectTransform _body, _leftColumn, _leftBottomSpacer;
        private readonly RectTransform _bottomRightDock, _dockAuxRow, _dockMainRow, _portraitRightRail;
        private readonly RectTransform _panel, _tiles;
        private readonly RectTransform _portraitDock, _portraitTopColumn, _portraitTopRow, _portraitLowerStrip;
        private readonly Image _portraitDockBg;
        private readonly GridLayoutGroup _grid;
        private readonly ScrollRect _scroll;
        private readonly Dictionary<WorldHudEntry, RectTransform> _proxies = new();
        private static readonly Vector3[] Corners = new Vector3[4];
        private Rect _lastPixels, _lastSafe, _lastCapsule;
        private int _lastTileCount = -1;
        private bool _dirty = true, _lastLocation, _lastCategory, _lastSideCollapsed, _lastPortraitMode, _lastCategoriesCollapsed;
        private float _lastExpHeight = LeftExpHeight, _lastProgressHeight = LeftProgressHeight;

        public RectTransform Location { get; }
        public RectTransform Side { get; }
        public RectTransform TileViewport { get; }
        public ScrollRect TileScroll => _scroll;
        public float PanelWidth { get; private set; }
        public int Columns { get; private set; } = 2;
        public bool LeftColumnCollidesWithPanel { get; private set; }
        public bool IsPortraitMode { get; private set; }

        public WorldHudLayout(RectTransform root, RectTransform panel, Button[] tabs, GameObject locationPaper, Button collapseButton = null)
        {
            _canvas = root.GetComponentInParent<Canvas>();
            _scaler = _canvas.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _tabs = tabs;
            _collapseButton = collapseButton != null ? (RectTransform)collapseButton.transform : null;
            _safe = QdaoUguiFactory.CreateStretch("HudSafeArea", root, Vector4.zero);

            // ── 顶栏（横屏：左定位+独立设置钮 → 中置无灯笼轻玉匾 → 右上 5 分组+收折）────
            _header = QdaoUguiFactory.CreateRect("HudHeader", _safe, Margin, Margin, 1, HeaderRowHeight);
            var headerGroup = _header.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(headerGroup, TextAnchor.UpperRight);
            headerGroup.spacing = Gap;

            _topRow = Row("HudTopRow", _header, HeaderRowHeight);
            // 左定位牌（与紧邻 56px 设置齿轮钮合宽 440px，左对齐 PlayerExp 与 SideHud）
            Location = Element("LocationLayout", _topRow, LocationWidth, HeaderRowHeight);
            var locationGroup = Location.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(locationGroup, TextAnchor.MiddleLeft);
            locationGroup.padding = new RectOffset(96, 10, 2, 2);
            locationGroup.spacing = 4;
            locationPaper.transform.SetParent(Location, false);
            var paperRect = (RectTransform)locationPaper.transform;
            paperRect.anchorMin = Vector2.zero;
            paperRect.anchorMax = Vector2.one;
            paperRect.offsetMin = new Vector2(0f, -12f);
            paperRect.offsetMax = Vector2.zero;
            locationPaper.AddComponent<LayoutElement>().ignoreLayout = true;
            _proxies[WorldHudEntry.Map] = Element("MapLayout", Location, 152f, 64f);
            _proxies[WorldHudEntry.Channel] = Element("ChannelLayout", Location, 98f, 64f);

            _proxies[WorldHudEntry.CitySettings] = Element("CitySettingsLayout", _topRow, SettingsBtnWidth, 64f);

            _headerLeftSpacer = Element("HeaderLeftFlex", _topRow, 0, 0);
            _headerLeftSpacer.GetComponent<LayoutElement>().flexibleWidth = 1;
            _proxies[WorldHudEntry.MysteryMerchant] = Element("MerchantLayout", _topRow, MerchantWidth, HeaderRowHeight);
            _headerRightSpacer = Element("HeaderRightFlex", _topRow, 0, 0);
            _headerRightSpacer.GetComponent<LayoutElement>().flexibleWidth = 1;

            _categories = Element("CategoryTabsLayout", _topRow, CategoriesTotalWidth, HeaderRowHeight);
            var categoryGroup = _categories.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(categoryGroup, TextAnchor.MiddleRight);
            categoryGroup.spacing = CategoryTabGap;
            foreach (var tab in tabs)
            {
                tab.transform.SetParent(_categories, false);
                Size((RectTransform)tab.transform, CategoryTabWidth, HeaderRowHeight);
            }

            if (_collapseButton != null)
            {
                _collapseButton.SetParent(_topRow, false);
                Size(_collapseButton, TopCollapseWidth, HeaderRowHeight);
            }

            _secondRow = Row("HudSecondRow", _header, HeaderRowHeight);
            ((HorizontalLayoutGroup)_secondRow.GetComponent<HorizontalLayoutGroup>()).childAlignment = TextAnchor.MiddleRight;
            _secondRow.gameObject.SetActive(false);

            // ── 竖屏专用顶栏容器、下沿条、右窄列与底部 5 分组玉座（横屏默认隐藏）─────
            _portraitTopColumn = QdaoUguiFactory.CreateRect("HudPortraitTopColumn", _safe, Margin, Margin, 480f, 240f);
            var portraitTopGroup = _portraitTopColumn.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(portraitTopGroup, TextAnchor.UpperLeft);
            portraitTopGroup.childControlWidth = false;
            portraitTopGroup.childControlHeight = true;
            portraitTopGroup.spacing = Gap;
            _portraitTopRow = Element("HudPortraitTopRow", _portraitTopColumn, 440f, HeaderRowHeight);
            var portraitRowGroup = _portraitTopRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(portraitRowGroup, TextAnchor.MiddleLeft);
            portraitRowGroup.spacing = 8f;
            _portraitTopColumn.gameObject.SetActive(false);

            _portraitLowerStrip = QdaoUguiFactory.CreateRect("HudPortraitLowerStrip", _safe, Margin, 0f, 1040f, BagHeight);
            _portraitLowerStrip.gameObject.SetActive(false);

            _portraitDock = QdaoUguiFactory.CreateRect("HudPortraitBottomDock", _safe, Margin, 0f, 1040f, PortraitDockHeight);
            var dockSprite = Resources.Load<Sprite>(PortraitDockSpritePath) ?? Resources.Load<Sprite>("UI/Ugui/WorldHudV3/side_frame");
            _portraitDockBg = QdaoUguiFactory.CreateImage("PortraitDockBackdrop", _portraitDock, 0f, 0f, 1040f, PortraitDockHeight, dockSprite, raycastTarget: false);
            _portraitDockBg.rectTransform.anchorMin = Vector2.zero;
            _portraitDockBg.rectTransform.anchorMax = Vector2.one;
            _portraitDockBg.rectTransform.offsetMin = _portraitDockBg.rectTransform.offsetMax = Vector2.zero;
            if (dockSprite != null)
            {
                _portraitDockBg.type = dockSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                _portraitDockBg.color = Color.white;
            }
            else
            {
                _portraitDockBg.color = new Color(0.11f, 0.24f, 0.20f, 0.92f);
            }
            _portraitDock.gameObject.SetActive(false);

            // ── 主体区（左栏 + 右下紧凑双行坞 + 竖屏右窄列 + 分类展开抽屉）────────────
            _body = QdaoUguiFactory.CreateRect("HudBody", _safe, Margin, Margin + HeaderRowHeight + Gap, 1, 1);

            _leftColumn = QdaoUguiFactory.CreateRect("HudLeftColumn", _body, 0, 0, LeftExpWidth, 1);
            var leftGroup = _leftColumn.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(leftGroup, TextAnchor.UpperLeft);
            leftGroup.childControlWidth = false;
            leftGroup.childControlHeight = true;
            leftGroup.spacing = Gap;
            _proxies[WorldHudEntry.PlayerExp] = Element("PlayerExpLayout", _leftColumn, LeftExpWidth, LeftExpHeight);
            Side = Element("SideHudLayout", _leftColumn, WorldSideHudRoot.Width, 420f);
            _leftBottomSpacer = Element("LeftFlexibleSpace", _leftColumn, 10f, Gap);
            _leftBottomSpacer.GetComponent<LayoutElement>().flexibleHeight = 1;
            _proxies[WorldHudEntry.CoreProgressPill] = Element("CoreProgressPillLayout", _leftColumn, LeftProgressMaxWidth, LeftProgressHeight);

            // 横屏右下紧凑图标坞（辅行：暂离/观战/八友；主行：角色/玩法/背包/战斗圆玉钮）
            _bottomRightDock = QdaoUguiFactory.CreateRect("BottomRightCompactDock", _body, 0, 0, 382f, 186f);
            var dockVGroup = _bottomRightDock.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(dockVGroup, TextAnchor.LowerRight);
            dockVGroup.spacing = DockGapSafe();
            _dockAuxRow = Element("DockAuxRow", _bottomRightDock, 382f, QuickTileHeight);
            var auxGroup = _dockAuxRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(auxGroup, TextAnchor.LowerRight);
            auxGroup.spacing = DockGapSafe();
            _dockMainRow = Element("DockMainRow", _bottomRightDock, 382f, BattleOrbSize);
            var mainGroup = _dockMainRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(mainGroup, TextAnchor.LowerRight);
            mainGroup.spacing = DockGapSafe();

            _proxies[WorldHudEntry.TeamFollow] = Element("TeamFollowLayout", _dockAuxRow, QuickTileWidth, QuickTileHeight);
            _proxies[WorldHudEntry.Spectate] = Element("SpectateLayout", _dockAuxRow, QuickTileWidth, QuickTileHeight);
            _proxies[WorldHudEntry.CityNpc] = Element("CityNpcLayout", _dockAuxRow, QuickTileWidth, QuickTileHeight);

            _proxies[WorldHudEntry.Role] = Element("RoleLayout", _dockMainRow, QuickTileWidth, QuickTileHeight);
            _proxies[WorldHudEntry.CoreHub] = Element("CoreHubLayout", _dockMainRow, QuickTileWidth, QuickTileHeight);
            _proxies[WorldHudEntry.Bag] = Element("BagLayout", _dockMainRow, BagWidth, BagHeight);
            _proxies[WorldHudEntry.Battle] = Element("BattleLayout", _dockMainRow, BattleOrbSize, BattleOrbSize);

            // 竖屏右下窄拇指单列（横屏默认隐藏）
            _portraitRightRail = QdaoUguiFactory.CreateRect("PortraitRightThumbRail", _body, 0, 0, BattleOrbSize, 460f);
            var railGroup = _portraitRightRail.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(railGroup, TextAnchor.LowerCenter);
            railGroup.spacing = DockGapSafe();
            _portraitRightRail.gameObject.SetActive(false);

            // 分类展开抽屉
            _panel = panel;
            _panel.SetParent(_body, false);
            TileViewport = QdaoUguiFactory.CreateRect("CategoryViewport", panel, 46, 118, 616, 240);
            var hit = TileViewport.gameObject.AddComponent<Image>();
            hit.color = new Color(1, 1, 1, .001f);
            TileViewport.gameObject.AddComponent<RectMask2D>();
            _tiles = QdaoUguiFactory.CreateRect("CategoryGrid", TileViewport, 0, 0, 616, 240);
            _grid = _tiles.gameObject.AddComponent<GridLayoutGroup>();
            _grid.cellSize = new Vector2(300, 102);
            _grid.spacing = new Vector2(16, 12);
            _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _grid.constraintCount = 2;
            var fitter = _tiles.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = TileViewport.gameObject.AddComponent<ScrollRect>();
            _scroll = scroll;
            scroll.viewport = TileViewport;
            scroll.content = _tiles;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;
            AddScrollbar(scroll);

            foreach (WorldHudEntry id in System.Enum.GetValues(typeof(WorldHudEntry)))
                if (!_proxies.ContainsKey(id)) Entry(id, false);
            foreach (var proxy in _proxies.Values) proxy.gameObject.SetActive(false);
        }

        public void MarkDirty() => _dirty = true;

        public void ResetScroll()
        {
            _scroll.velocity = Vector2.zero;
            _scroll.verticalNormalizedPosition = 1;
            _tiles.anchoredPosition = Vector2.zero;
        }

        public RectTransform Entry(WorldHudEntry id, bool shown)
        {
            if (!_proxies.TryGetValue(id, out var proxy))
            {
                proxy = Element(id + "Layout", _tiles, 300, 102);
                _proxies.Add(id, proxy);
            }
            if (proxy.gameObject.activeSelf != shown)
            {
                proxy.gameObject.SetActive(shown);
                _dirty = true;
            }
            return proxy;
        }

        public void Rebuild(
            int tileCount,
            bool locationAvailable,
            bool categoryOpen,
            bool categoriesCollapsed = false,
            float expPreferredHeight = LeftExpHeight,
            float progressPreferredHeight = LeftProgressHeight)
        {
            // pixelRect 跟随当前窗口或离屏渲染目标；Screen.safeArea 仅用于真屏 Overlay。
            var pixels = _canvas.pixelRect;
            if (pixels.width <= 0 || pixels.height <= 0) return;

            var viewportSnapshot = ViewportProfileService.Current;
            Rect safe = pixels;
            Rect capsule = Rect.zero;
            if (_canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                Rect sourceSafe = viewportSnapshot.HasMinigameCapsule ? viewportSnapshot.SafeAreaPx : Screen.safeArea;
                if (sourceSafe.width > 0f && sourceSafe.height > 0f)
                {
                    safe = Rect.MinMaxRect(
                        Mathf.Max(pixels.xMin, sourceSafe.xMin),
                        Mathf.Max(pixels.yMin, sourceSafe.yMin),
                        Mathf.Min(pixels.xMax, sourceSafe.xMax),
                        Mathf.Min(pixels.yMax, sourceSafe.yMax));
                }
                if (viewportSnapshot.HasMinigameCapsule)
                    capsule = viewportSnapshot.MinigameCapsulePx;
            }

            // 真屏 Overlay 严格服从 ViewportProfileService 单一方向事实源，杜绝主城与战斗屏横竖状态劈叉；
            // 仅离屏 WorldSpace/Camera 测试画布允许按画布宽高比兜底。
            bool portraitMode = _canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? viewportSnapshot.IsPortrait
                : (viewportSnapshot.IsPortrait || pixels.height > pixels.width);
            bool sideCollapsed = WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.IsCollapsed;
            float expH = Mathf.Clamp(expPreferredHeight > 0f ? expPreferredHeight : LeftExpHeight, LeftExpHeight, 124f);
            float progH = Mathf.Clamp(progressPreferredHeight > 0f ? progressPreferredHeight : LeftProgressHeight, LeftProgressHeight, 112f);

            if (!_dirty && pixels == _lastPixels && safe == _lastSafe && capsule == _lastCapsule &&
                tileCount == _lastTileCount && locationAvailable == _lastLocation &&
                categoryOpen == _lastCategory && sideCollapsed == _lastSideCollapsed &&
                portraitMode == _lastPortraitMode && categoriesCollapsed == _lastCategoriesCollapsed &&
                Mathf.Approximately(expH, _lastExpHeight) && Mathf.Approximately(progH, _lastProgressHeight))
                return;

            _lastPixels = pixels;
            _lastSafe = safe;
            _lastCapsule = capsule;
            _lastTileCount = tileCount;
            _lastLocation = locationAvailable;
            _lastCategory = categoryOpen;
            _lastSideCollapsed = sideCollapsed;
            _lastPortraitMode = portraitMode;
            _lastCategoriesCollapsed = categoriesCollapsed;
            _lastExpHeight = expH;
            _lastProgressHeight = progH;
            _dirty = false;
            IsPortraitMode = portraitMode;

            if (portraitMode)
                RebuildPortrait(pixels, safe, capsule, tileCount, locationAvailable, categoryOpen, sideCollapsed, expH, progH);
            else
                RebuildLandscape(pixels, safe, capsule, tileCount, locationAvailable, categoryOpen, sideCollapsed, categoriesCollapsed, expH, progH);
        }

        private void RebuildLandscape(
            Rect pixels,
            Rect safe,
            Rect capsule,
            int tileCount,
            bool locationAvailable,
            bool categoryOpen,
            bool sideCollapsed,
            bool categoriesCollapsed,
            float expH,
            float progH)
        {
            RestoreLandscapeHierarchy();

            // 基准 1920×1080 下严格 scale = 1.0；最小逻辑安全区 1040×900 保证 640×480 下全部常驻按钮 ≥40px 且零重叠。
            float scale = Mathf.Min(Mathf.Min(Mathf.Clamp(pixels.height / 1080f, .53f, 2f),
                safe.width / 1040f), safe.height / 900f);
            scale = Mathf.Max(.001f, scale);
            ApplyScaleAndSafeArea(pixels, safe, scale);

            // 微信/抖音小游戏右上角胶囊避让（优先使用真实宿主胶囊宽度，桌面/编辑器保持对称 Margin）
            float topRightInset = Margin;
            if (capsule.width > 0.5f)
            {
                float capsuleInsetFromSafeRight = Mathf.Max(0f, (safe.xMax - capsule.xMin) / scale + Gap);
                topRightInset = Mathf.Max(Margin, capsuleInsetFromSafeRight);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            topRightInset = Mathf.Max(topRightInset, 184f);
#endif
            float width = Mathf.Max(1, safe.width / scale - Margin - topRightInset);
            float fullWidth = Mathf.Max(1, safe.width / scale - Margin * 2f);
            float height = Mathf.Max(1, safe.height / scale - Margin * 2f);

            Location.gameObject.SetActive(locationAvailable);
            Size(Location, LocationWidth, HeaderRowHeight);
            Size(_proxies[WorldHudEntry.CitySettings], SettingsBtnWidth, 64f);
            bool merchant = _proxies[WorldHudEntry.MysteryMerchant].gameObject.activeSelf;
            Size(_proxies[WorldHudEntry.MysteryMerchant], MerchantWidth, HeaderRowHeight);
            bool showCategories = !categoriesCollapsed;
            _categories.gameObject.SetActive(showCategories);
            Size(_categories, CategoriesTotalWidth, HeaderRowHeight);
            foreach (var tab in _tabs)
                if (tab != null) Size((RectTransform)tab.transform, CategoryTabWidth, HeaderRowHeight);
            if (_collapseButton != null)
            {
                _collapseButton.gameObject.SetActive(true);
                Size(_collapseButton, TopCollapseWidth, HeaderRowHeight);
            }

            float collapseWidth = _collapseButton != null ? TopCollapseWidth + Gap : 0f;
            float firstRowWidth = (locationAvailable ? LocationWidth + Gap : 0f) +
                (_proxies[WorldHudEntry.CitySettings].gameObject.activeSelf ? SettingsBtnWidth + Gap : 0f) +
                (merchant ? MerchantWidth + Gap : 0f) +
                collapseWidth +
                (showCategories ? CategoriesTotalWidth : 0f);
            bool wrap = showCategories && firstRowWidth > width;
            var categoryParent = wrap ? _secondRow : _topRow;
            if (_categories.parent != categoryParent) _categories.SetParent(categoryParent, false);
            if (!wrap && _categories.parent == _topRow)
            {
                int idx = 0;
                if (Location.parent == _topRow) Location.SetSiblingIndex(idx++);
                _proxies[WorldHudEntry.CitySettings].SetSiblingIndex(idx++);
                _headerLeftSpacer.SetSiblingIndex(idx++);
                _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(idx++);
                _headerRightSpacer.SetSiblingIndex(idx++);
                _categories.SetSiblingIndex(idx++);
                if (_collapseButton != null) _collapseButton.SetSiblingIndex(idx);
            }
            _secondRow.gameObject.SetActive(wrap);

            float wrapRowGap = wrap && merchant ? 14f : Gap;
            ((VerticalLayoutGroup)_header.GetComponent<VerticalLayoutGroup>()).spacing = wrapRowGap;
            float headerHeight = HeaderRowHeight + (wrap ? wrapRowGap + HeaderRowHeight : 0);
            Place(_header, Margin, Margin, width, headerHeight);
            float bodyY = Margin + headerHeight + Gap;
            float bodyHeight = Mathf.Max(180f, height - headerHeight - Gap);
            Place(_body, Margin, bodyY, fullWidth, bodyHeight);

            // ── 右下紧凑双行图标坞（释放右侧 >82% 纵深视野）───────────────────────
            foreach (var id in new[] { WorldHudEntry.TeamFollow, WorldHudEntry.Spectate, WorldHudEntry.CityNpc,
                WorldHudEntry.Role, WorldHudEntry.CoreHub })
                Size(_proxies[id], QuickTileWidth, QuickTileHeight);
            Size(_proxies[WorldHudEntry.Bag], BagWidth, BagHeight);
            Size(_proxies[WorldHudEntry.Battle], BattleOrbSize, BattleOrbSize);

            bool hasAux = _proxies[WorldHudEntry.TeamFollow].gameObject.activeSelf ||
                _proxies[WorldHudEntry.Spectate].gameObject.activeSelf ||
                _proxies[WorldHudEntry.CityNpc].gameObject.activeSelf;
            _dockAuxRow.gameObject.SetActive(hasAux);
            float dockW = 382f;
            float dockH = (hasAux ? QuickTileHeight + DockGapSafe() : 0f) + BattleOrbSize;
            float dockY = Mathf.Max(0f, bodyHeight - dockH);
            Place(_bottomRightDock, fullWidth - dockW, dockY, dockW, dockH);

            // ── 左栏（道行经验条 + 任务/组队侧栏 + 左下聊天与轻进度胶囊）───────────
            bool expVisible = _proxies[WorldHudEntry.PlayerExp].gameObject.activeSelf;
            bool progressVisible = _proxies[WorldHudEntry.CoreProgressPill].gameObject.activeSelf;
            float maxLeftWidth = Mathf.Max(280f, fullWidth - dockW - 24f);
            float expW = Mathf.Min(LeftExpWidth, maxLeftWidth);
            Size(_proxies[WorldHudEntry.PlayerExp], expW, expH);
            float progW = Mathf.Min(LeftProgressMaxWidth, Mathf.Max(300f, fullWidth - dockW - 24f));
            Size(_proxies[WorldHudEntry.CoreProgressPill], progW, progH);

            float reservedLeftH = (expVisible ? expH + Gap : 0f) +
                (progressVisible ? progH + Gap : 0f) + Gap;
            float maxSideH = Mathf.Clamp(bodyHeight - reservedLeftH, 120f, 420f);
            float sideH = sideCollapsed ? 66f : maxSideH;
            bool showSideInLayout = !categoryOpen && (WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.Panel != null);
            Side.gameObject.SetActive(showSideInLayout);
            Size(Side, WorldSideHudRoot.Width, sideH);
            Place(_leftColumn, 0, 0, Mathf.Max(expW, WorldSideHudRoot.Width), bodyHeight);

            // ── 分类抽屉（展开于右上方 5 分组页签正下方，零遮挡右下紧凑坞）─────────
            float panelSpace = fullWidth - 20f;
            Columns = panelSpace >= 708f ? 2 : 1;
            PanelWidth = Columns == 2 ? 708f : Mathf.Min(392f, Mathf.Max(320f, panelSpace));
            float contentHeight = Mathf.Ceil(tileCount / (float)Columns) * 114f - 12f;
            float maxDrawerH = Mathf.Max(180f, dockY - Gap);
            float panelHeight = Mathf.Min(maxDrawerH, 148f + Mathf.Max(0, contentHeight));
            float panelX = Mathf.Max(0, fullWidth - PanelWidth);
            float leftRightEdge = Mathf.Max(expVisible ? expW : 0f, progressVisible ? progW : 0f);
            LeftColumnCollidesWithPanel = categoryOpen && leftRightEdge > 0f && panelX < leftRightEdge + Gap;
            Place(_panel, panelX, 0, PanelWidth, panelHeight);
            Place(TileViewport, 46, 118, PanelWidth - 92, Mathf.Max(1, panelHeight - 144));
            Place((RectTransform)_scroll.verticalScrollbar.transform, PanelWidth - 32, 118, 10,
                Mathf.Max(1, panelHeight - 144));
            _tiles.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, PanelWidth - 92);
            _grid.cellSize = new Vector2(300f, 102f);
            _grid.spacing = new Vector2(16f, 12f);
            _grid.constraintCount = Columns;
            _panel.gameObject.SetActive(categoryOpen);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_header);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_leftColumn);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_bottomRightDock);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tiles);
        }

        /// <summary>
        /// 竖屏单手人机工程布局（1080×1920 逻辑基准）：
        /// - 顶左合拢：行 1 定位牌 + 独立设置钮（合宽 440px，避让右上胶囊）→ 经验条 → 无灯笼轻玉匾；
        /// - 底部玉座：等宽 5 大分类页签（修行/游历/论剑/仙友/交易，156×78 居中青玉托槽）；
        /// - 下沿条：左轻进度胶囊 + 右「角色 (78×80)」+「背包 (88×96)」；
        /// - 右下窄拇指列：96px 单列下沉停靠（暂离/观战/八友/玩法/战斗圆玉钮）。
        /// </summary>
        private void RebuildPortrait(
            Rect pixels,
            Rect safe,
            Rect capsule,
            int tileCount,
            bool locationAvailable,
            bool categoryOpen,
            bool sideCollapsed,
            float expH,
            float progH)
        {
            EnterPortraitHierarchy();

            float scale = safe.width > safe.height
                ? Mathf.Clamp(safe.height / 1120f, 0.45f, 1.5f)
                : Mathf.Clamp(Mathf.Min(safe.width / UiViewportConstants.PortraitDesignWidthPx,
                    safe.height / UiViewportConstants.PortraitDesignHeightPx), 0.25f, 2f);
            ApplyScaleAndSafeArea(pixels, safe, scale);

            float fullWidth = Mathf.Max(640f, safe.width / scale - Margin * 2f);
            float height = Mathf.Max(900f, safe.height / scale - Margin * 2f);

            float capsuleRightInset = 0f;
            float capsuleBottomFromTop = 0f;
            if (capsule.width > 0.5f && capsule.height > 0.5f)
            {
                capsuleRightInset = Mathf.Max(0f, (safe.xMax - capsule.xMin) / scale - Margin + Gap);
                capsuleBottomFromTop = Mathf.Max(0f, (safe.yMax - capsule.yMin) / scale - Margin + Gap);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            capsuleRightInset = Mathf.Max(capsuleRightInset, 220f);
            capsuleBottomFromTop = Mathf.Max(capsuleBottomFromTop, 96f);
#endif

            // ── 1. 顶左合拢区（行1 定位+设置钮 → 行2 经验条 → 行3 无灯笼轻玉匾）──────
            float topAvailWidth = Mathf.Max(340f, fullWidth - capsuleRightInset);
            bool settingsVisible = _proxies[WorldHudEntry.CitySettings].gameObject.activeSelf;
            float locW = locationAvailable ? Mathf.Min(LocationWidth, topAvailWidth - (settingsVisible ? SettingsBtnWidth + 8f : 0f)) : 0f;
            Location.gameObject.SetActive(locationAvailable);
            Size(Location, locW, HeaderRowHeight);
            Size(_proxies[WorldHudEntry.CitySettings], SettingsBtnWidth, 64f);
            float row1W = locW + (settingsVisible ? SettingsBtnWidth + (locationAvailable ? 8f : 0f) : 0f);
            bool row1Visible = locationAvailable || settingsVisible;
            _portraitTopRow.gameObject.SetActive(row1Visible);
            Size(_portraitTopRow, Mathf.Max(1f, row1W), HeaderRowHeight);

            bool expVisible = _proxies[WorldHudEntry.PlayerExp].gameObject.activeSelf;
            float expW = Mathf.Min(LeftExpWidth, topAvailWidth);
            Size(_proxies[WorldHudEntry.PlayerExp], expW, expH);

            bool merchantVisible = _proxies[WorldHudEntry.MysteryMerchant].gameObject.activeSelf;
            float merchantW = Mathf.Min(MerchantWidth, fullWidth);
            Size(_proxies[WorldHudEntry.MysteryMerchant], merchantW, HeaderRowHeight);

            float topHeight = 0f;
            if (row1Visible) topHeight += HeaderRowHeight;
            if (expVisible) topHeight += (topHeight > 0f ? Gap : 0f) + expH;
            if (merchantVisible) topHeight += (topHeight > 0f ? Gap : 0f) + HeaderRowHeight;
            float topColW = Mathf.Max(row1W, Mathf.Max(expVisible ? expW : 0f, merchantVisible ? merchantW : 0f));
            Place(_portraitTopColumn, Margin, Margin, Mathf.Max(340f, topColW), Mathf.Max(1f, topHeight));

            // ── 2. 底部 5 分组导航玉座（居中限宽，避让左右祥云耳饰）──────────────────
            float dockW = Mathf.Min(fullWidth, PortraitDockMaxWidth);
            float dockX = Margin + Mathf.Floor((fullWidth - dockW) * 0.5f);
            float dockY = Margin + height - PortraitDockHeight;
            Place(_portraitDock, dockX, dockY, dockW, PortraitDockHeight);

            int dockCount = _tabs.Length;
            float innerDockW = Mathf.Max(320f, dockW - 228f);
            float slotW = Mathf.Min(PortraitDockTabMaxWidth,
                Mathf.Floor((innerDockW - 8f * (dockCount - 1)) / dockCount));
            float tabsActualW = slotW * dockCount + 8f * (dockCount - 1);
            float startX = Mathf.Floor((dockW - tabsActualW) * 0.5f);
            float dockInnerY = Mathf.Floor((PortraitDockHeight - PortraitDockButtonHeight) * 0.5f);
            ((HorizontalLayoutGroup)_categories.GetComponent<HorizontalLayoutGroup>()).spacing = 8f;
            Size(_categories, tabsActualW, PortraitDockButtonHeight);
            Place(_categories, startX, dockInnerY, tabsActualW, PortraitDockButtonHeight);
            foreach (var tab in _tabs)
            {
                if (tab == null) continue;
                var tabRect = (RectTransform)tab.transform;
                Size(tabRect, slotW, PortraitDockButtonHeight);
                tabRect.sizeDelta = new Vector2(slotW, PortraitDockButtonHeight);
            }

            // ── 3. 下沿条（左轻进度胶囊 + 右「角色」方块 + 「背包」福袋）─────────────
            bool bagVisible = _proxies[WorldHudEntry.Bag].gameObject.activeSelf;
            bool roleVisible = _proxies[WorldHudEntry.Role].gameObject.activeSelf;
            bool progressVisible = _proxies[WorldHudEntry.CoreProgressPill].gameObject.activeSelf;
            float rightLowerW = (bagVisible ? BagWidth : 0f) + (roleVisible ? QuickTileWidth + (bagVisible ? Gap : 0f) : 0f);
            float lowerHeight = Mathf.Max(bagVisible ? BagHeight : 0f,
                Mathf.Max(roleVisible ? QuickTileHeight : 0f, progressVisible ? progH : 0f));
            float lowerTopY = lowerHeight > 0f ? dockY - Gap - lowerHeight : dockY;
            _portraitLowerStrip.gameObject.SetActive(lowerHeight > 0f);
            if (lowerHeight > 0f)
            {
                Place(_portraitLowerStrip, Margin, lowerTopY, fullWidth, lowerHeight);
                float cursorRight = fullWidth;
                if (bagVisible)
                {
                    cursorRight -= BagWidth;
                    Place(_proxies[WorldHudEntry.Bag], cursorRight, lowerHeight - BagHeight, BagWidth, BagHeight);
                    cursorRight -= Gap;
                }
                if (roleVisible)
                {
                    cursorRight -= QuickTileWidth;
                    Place(_proxies[WorldHudEntry.Role], cursorRight, lowerHeight - QuickTileHeight, QuickTileWidth, QuickTileHeight);
                    cursorRight -= Gap;
                }
                if (progressVisible)
                {
                    float progW = Mathf.Min(LeftProgressMaxWidth, Mathf.Max(260f, fullWidth - rightLowerW - (rightLowerW > 0f ? Gap : 0f)));
                    Place(_proxies[WorldHudEntry.CoreProgressPill], 0f, lowerHeight - progH, progW, progH);
                }
            }

            // ── 4. 中段开阔大世界主区（左任务侧栏 + 右下窄拇指列 + 分类抽屉）────────
            float bodyY = Margin + (topHeight > 0f ? topHeight + Gap : 0f);
            float bodyBottomY = lowerHeight > 0f ? lowerTopY - Gap : dockY - Gap;
            float bodyHeight = Mathf.Max(240f, bodyBottomY - bodyY);
            Place(_body, Margin, bodyY, fullWidth, bodyHeight);

            float actionsTopOffset = Mathf.Max(0f, capsuleBottomFromTop - (bodyY - Margin));
            float actionsAvailH = Mathf.Max(180f, bodyHeight - actionsTopOffset);
            foreach (var id in new[] { WorldHudEntry.TeamFollow, WorldHudEntry.Spectate, WorldHudEntry.CityNpc, WorldHudEntry.CoreHub })
                Size(_proxies[id], QuickTileWidth, QuickTileHeight);
            Size(_proxies[WorldHudEntry.Battle], BattleOrbSize, BattleOrbSize);
            Place(_portraitRightRail, fullWidth - BattleOrbSize, actionsTopOffset, BattleOrbSize, actionsAvailH);

            bool showSideInLayout = !categoryOpen && (WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.Panel != null);
            Side.gameObject.SetActive(showSideInLayout);
            float sideW = Mathf.Min(WorldSideHudRoot.Width, fullWidth - BattleOrbSize - Gap * 2f);
            float sideH = sideCollapsed ? 66f : Mathf.Clamp(bodyHeight, 120f, 420f);
            Size(Side, sideW, sideH);
            Place(_leftColumn, 0f, 0f, sideW, bodyHeight);

            float drawerSpaceW = fullWidth - BattleOrbSize - Gap * 2f;
            Columns = drawerSpaceW >= 660f ? 2 : 1;
            PanelWidth = Columns == 2 ? Mathf.Min(708f, drawerSpaceW) : Mathf.Max(320f, drawerSpaceW);
            float innerGridW = Mathf.Max(220f, PanelWidth - 92f);
            float cellW = Columns == 2 ? Mathf.Floor((innerGridW - 14f) * 0.5f) : innerGridW;
            float cellH = 102f;
            float contentHeight = Mathf.Ceil(tileCount / (float)Columns) * (cellH + 12f) - 12f;
            float panelHeight = Mathf.Min(bodyHeight, 148f + Mathf.Max(0f, contentHeight));
            float panelY = Mathf.Max(0f, bodyHeight - panelHeight);
            LeftColumnCollidesWithPanel = false;
            Place(_panel, 0f, panelY, PanelWidth, panelHeight);
            Place(TileViewport, 46f, 118f, innerGridW, Mathf.Max(1f, panelHeight - 144f));
            Place((RectTransform)_scroll.verticalScrollbar.transform, PanelWidth - 32f, 118f, 10f,
                Mathf.Max(1f, panelHeight - 144f));
            _tiles.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, innerGridW);
            _grid.cellSize = new Vector2(cellW, cellH);
            _grid.spacing = new Vector2(14f, 12f);
            _grid.constraintCount = Columns;
            _panel.gameObject.SetActive(categoryOpen);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_portraitTopColumn);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_categories);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_leftColumn);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_portraitRightRail);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tiles);
        }

        private void ApplyScaleAndSafeArea(Rect pixels, Rect safe, float scale)
        {
            _scaler.scaleFactor = scale;
            _canvas.scaleFactor = scale;
            _safe.anchorMin = new Vector2((safe.xMin - pixels.xMin) / pixels.width,
                (safe.yMin - pixels.yMin) / pixels.height);
            _safe.anchorMax = new Vector2((safe.xMax - pixels.xMin) / pixels.width,
                (safe.yMax - pixels.yMin) / pixels.height);
            Canvas.ForceUpdateCanvases();
        }

        private void EnterPortraitHierarchy()
        {
            _header.gameObject.SetActive(false);
            _bottomRightDock.gameObject.SetActive(false);
            _portraitTopColumn.gameObject.SetActive(true);
            _portraitRightRail.gameObject.SetActive(true);
            _portraitDock.gameObject.SetActive(true);
            _categories.gameObject.SetActive(true);
            if (_collapseButton != null) _collapseButton.gameObject.SetActive(false);
            _leftBottomSpacer.gameObject.SetActive(false);

            if (Location.parent != _portraitTopRow) Location.SetParent(_portraitTopRow, false);
            Location.SetSiblingIndex(0);
            if (_proxies[WorldHudEntry.CitySettings].parent != _portraitTopRow)
                _proxies[WorldHudEntry.CitySettings].SetParent(_portraitTopRow, false);
            _proxies[WorldHudEntry.CitySettings].SetSiblingIndex(1);

            _portraitTopRow.SetSiblingIndex(0);
            if (_proxies[WorldHudEntry.PlayerExp].parent != _portraitTopColumn)
                _proxies[WorldHudEntry.PlayerExp].SetParent(_portraitTopColumn, false);
            _proxies[WorldHudEntry.PlayerExp].SetSiblingIndex(1);
            if (_proxies[WorldHudEntry.MysteryMerchant].parent != _portraitTopColumn)
                _proxies[WorldHudEntry.MysteryMerchant].SetParent(_portraitTopColumn, false);
            _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(2);

            if (_categories.parent != _portraitDock) _categories.SetParent(_portraitDock, false);

            var railIds = new[]
            {
                WorldHudEntry.TeamFollow, WorldHudEntry.Spectate,
                WorldHudEntry.CityNpc, WorldHudEntry.CoreHub, WorldHudEntry.Battle
            };
            for (int i = 0; i < railIds.Length; i++)
            {
                var p = _proxies[railIds[i]];
                if (p.parent != _portraitRightRail) p.SetParent(_portraitRightRail, false);
                p.SetSiblingIndex(i);
            }

            if (_proxies[WorldHudEntry.Bag].parent != _portraitLowerStrip)
                _proxies[WorldHudEntry.Bag].SetParent(_portraitLowerStrip, false);
            if (_proxies[WorldHudEntry.Role].parent != _portraitLowerStrip)
                _proxies[WorldHudEntry.Role].SetParent(_portraitLowerStrip, false);
            if (_proxies[WorldHudEntry.CoreProgressPill].parent != _portraitLowerStrip)
                _proxies[WorldHudEntry.CoreProgressPill].SetParent(_portraitLowerStrip, false);
        }

        private void RestoreLandscapeHierarchy()
        {
            _portraitTopColumn.gameObject.SetActive(false);
            _portraitLowerStrip.gameObject.SetActive(false);
            _portraitRightRail.gameObject.SetActive(false);
            _portraitDock.gameObject.SetActive(false);
            _header.gameObject.SetActive(true);
            _bottomRightDock.gameObject.SetActive(true);
            _leftBottomSpacer.gameObject.SetActive(true);
            ((HorizontalLayoutGroup)_categories.GetComponent<HorizontalLayoutGroup>()).spacing = CategoryTabGap;

            if (Location.parent != _topRow) Location.SetParent(_topRow, false);
            Location.SetSiblingIndex(0);
            if (_proxies[WorldHudEntry.CitySettings].parent != _topRow)
                _proxies[WorldHudEntry.CitySettings].SetParent(_topRow, false);
            _proxies[WorldHudEntry.CitySettings].SetSiblingIndex(1);
            _headerLeftSpacer.SetSiblingIndex(2);
            if (_proxies[WorldHudEntry.MysteryMerchant].parent != _topRow)
                _proxies[WorldHudEntry.MysteryMerchant].SetParent(_topRow, false);
            _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(3);
            _headerRightSpacer.SetSiblingIndex(4);
            if (_categories.parent != _topRow && _categories.parent != _secondRow)
                _categories.SetParent(_topRow, false);
            if (_categories.parent == _topRow) _categories.SetSiblingIndex(5);
            if (_collapseButton != null)
            {
                if (_collapseButton.parent != _topRow) _collapseButton.SetParent(_topRow, false);
                _collapseButton.SetSiblingIndex(_categories.parent == _topRow ? 6 : 5);
            }

            if (_proxies[WorldHudEntry.PlayerExp].parent != _leftColumn)
                _proxies[WorldHudEntry.PlayerExp].SetParent(_leftColumn, false);
            _proxies[WorldHudEntry.PlayerExp].SetSiblingIndex(0);
            Side.SetSiblingIndex(1);
            _leftBottomSpacer.SetSiblingIndex(2);
            if (_proxies[WorldHudEntry.CoreProgressPill].parent != _leftColumn)
                _proxies[WorldHudEntry.CoreProgressPill].SetParent(_leftColumn, false);
            _proxies[WorldHudEntry.CoreProgressPill].SetSiblingIndex(3);

            var auxIds = new[] { WorldHudEntry.TeamFollow, WorldHudEntry.Spectate, WorldHudEntry.CityNpc };
            for (int i = 0; i < auxIds.Length; i++)
            {
                var p = _proxies[auxIds[i]];
                if (p.parent != _dockAuxRow) p.SetParent(_dockAuxRow, false);
                p.SetSiblingIndex(i);
            }
            var mainIds = new[] { WorldHudEntry.Role, WorldHudEntry.CoreHub, WorldHudEntry.Bag, WorldHudEntry.Battle };
            for (int i = 0; i < mainIds.Length; i++)
            {
                var p = _proxies[mainIds[i]];
                if (p.parent != _dockMainRow) p.SetParent(_dockMainRow, false);
                p.SetSiblingIndex(i);
            }
        }

        private static float DockGapSafe() => 10f;

        /// <summary>跨独立 Canvas 复制布局槽位边界而不夺取所有权。</summary>
        public static void CopyBounds(RectTransform source, RectTransform target, bool copySize = true)
        {
            if (source == null || target == null || target.parent == null) return;
            source.GetWorldCorners(Corners);
            var parent = target.parent;
            var topLeft = parent.InverseTransformPoint(Corners[1]);
            var bottomRight = parent.InverseTransformPoint(Corners[3]);
            var anchor = new Vector2(0, 1);
            if (target.anchorMin != anchor) target.anchorMin = anchor;
            if (target.anchorMax != anchor) target.anchorMax = anchor;
            if (target.pivot != anchor) target.pivot = anchor;
            if (copySize && target.sizeDelta != source.rect.size) target.sizeDelta = source.rect.size;
            if (target.localPosition != topLeft) target.localPosition = topLeft;
            if (target.localRotation != Quaternion.identity) target.localRotation = Quaternion.identity;
            var scale = new Vector3((bottomRight.x - topLeft.x) / Mathf.Max(.001f, source.rect.width),
                (topLeft.y - bottomRight.y) / Mathf.Max(.001f, source.rect.height), 1);
            if (target.localScale != scale) target.localScale = scale;
        }

        private static void Configure(HorizontalOrVerticalLayoutGroup group, TextAnchor alignment)
        {
            group.childAlignment = alignment;
            group.childControlWidth = group.childControlHeight = true;
            group.childForceExpandWidth = group.childForceExpandHeight = false;
        }

        private static RectTransform Row(string name, RectTransform parent, float height)
        {
            var rect = Element(name, parent, 0, height);
            rect.GetComponent<LayoutElement>().flexibleWidth = 1;
            var group = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(group, TextAnchor.MiddleRight);
            group.spacing = Gap;
            return rect;
        }

        private static RectTransform Element(string name, RectTransform parent, float width, float height)
        {
            var rect = QdaoUguiFactory.CreateRect(name, parent, 0, 0, width, height);
            Size(rect, width, height);
            return rect;
        }

        private static void Size(RectTransform rect, float width, float height)
        {
            var element = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = width;
            element.minHeight = element.preferredHeight = height;
            if (rect.sizeDelta.x <= 1f || rect.sizeDelta.y <= 1f)
                rect.sizeDelta = new Vector2(width, height);
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static void AddScrollbar(ScrollRect scroll)
        {
            var rail = QdaoUguiFactory.CreateRect("CategoryScrollbar", scroll.viewport.parent, 0, 0, 10, 1);
            var railImage = rail.gameObject.AddComponent<Image>();
            railImage.color = QdaoUguiTheme.Html("#E7D6B2");
            var handle = QdaoUguiFactory.CreateStretch("Handle", rail, Vector4.zero);
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = QdaoUguiTheme.Html("#AA803E");
            var bar = rail.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle;
            bar.targetGraphic = handleImage;
            bar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }
    }
}
