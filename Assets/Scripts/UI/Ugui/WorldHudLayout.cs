using System.Collections.Generic;
using MmorpgClient.UI.Viewport;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 主城大世界 HUD 单一布局权威（双形态数学级零重叠）：
    /// - 横屏模式（Landscape，基准 1920×1080）：保留既有四象限布局（顶栏定位/神秘商人/四大分类 + 左栏经验/任务/进度 + 右栏核心入口/背包 + 侧展分类抽屉）；
    /// - 竖屏模式（Portrait，基准 1080×1920）：单手拇指人机工程布局（顶栏安全区与微信/抖音胶囊避让 + 左上可折叠任务栏 + 右侧拇指快捷列 + 下沿轻进度/招财福袋 + 底部拇指导航玉座承载「角色 + 四大分类」+ 自下而上分类抽屉）。
    /// 各功能按钮仍留在原属 Canvas/会话祖先内，由 CopyBounds 同步包围盒，不改变所有权。
    /// </summary>
    public sealed class WorldHudLayout
    {
        private const float Margin = 20f;
        private const float Gap = 10f;
        private const float HeaderRowHeight = 82f;
        private const float LocationWidth = 486f;
        private const float MerchantWidth = 480f;
        private const float TopCollapseWidth = 54f;
        private const float CategoryTabWidth = 134f;
        private const float CategoryTabGap = 8f;
        private const float CategoriesTotalWidth = CategoryTabWidth * 4f + CategoryTabGap * 3f; // 560
        private const float RightRailWidth = 264f;
        private const float RightActionHeight = 76f;
        private const float TeamFollowHeight = 76f;
        private const float BagWidth = 196f;
        private const float BagHeight = 148f;
        private const float LeftExpWidth = 440f;
        private const float LeftExpHeight = 62f;
        private const float LeftProgressMaxWidth = 540f;
        private const float LeftProgressHeight = 58f;

        // 竖屏专属人机工程尺寸（1080×1920 逻辑空间；所有复用源按钮的槽位保持 1:1 源尺寸杜绝子矩形溢出）
        private const float PortraitDockHeight = 104f;
        private const float PortraitDockButtonHeight = 84f;
        private const float PortraitRightRailWidth = RightRailWidth;       // 264（匹配 IsReferenceEntry 源宽）
        private const float PortraitRightActionHeight = RightActionHeight; // 76（匹配 IsReferenceEntry 源高）
        private const float PortraitBagWidth = BagWidth;                   // 196（匹配 Bag 源宽）
        private const float PortraitBagHeight = BagHeight;                 // 148（匹配 Bag 源高）
        private const string PortraitDockSpritePath = "UI/Ugui/WindowShellsV3/Portrait/portrait_hud_dock";

        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly Button[] _tabs;
        private readonly RectTransform _collapseButton;
        private readonly RectTransform _safe, _header, _topRow, _secondRow, _categories;
        private readonly RectTransform _headerLeftSpacer, _headerRightSpacer;
        private readonly RectTransform _body, _leftColumn, _leftBottomSpacer, _actions, _actionsBottomSpacer, _panel, _tiles;
        private readonly RectTransform _portraitDock, _portraitDockRow, _portraitTopColumn, _portraitLowerStrip;
        private readonly Image _portraitDockBg;
        private readonly VerticalLayoutGroup _leftGroup, _actionsGroup, _portraitTopGroup;
        private readonly HorizontalLayoutGroup _portraitDockGroup;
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

            // ── 顶栏（横屏：中置神秘商人 + 右上可折叠分类 + 右上小地图与换线卡）────────
            _header = QdaoUguiFactory.CreateRect("HudHeader", _safe, Margin, Margin, 1, HeaderRowHeight);
            var headerGroup = _header.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(headerGroup, TextAnchor.UpperRight);
            headerGroup.spacing = Gap;

            _topRow = Row("HudTopRow", _header, HeaderRowHeight);
            _headerLeftSpacer = Element("HeaderLeftFlex", _topRow, 0, 0);
            _headerLeftSpacer.GetComponent<LayoutElement>().flexibleWidth = 1;
            _proxies[WorldHudEntry.MysteryMerchant] = Element("MerchantLayout", _topRow, MerchantWidth, 78f);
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

            // 右上小地图与换线卡（预留红绸太极印章与缩略小地图左区 132px，确保文字零遮挡）
            Location = Element("LocationLayout", _topRow, LocationWidth, HeaderRowHeight);
            var locationGroup = Location.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(locationGroup, TextAnchor.MiddleLeft);
            locationGroup.padding = new RectOffset(132, 16, 4, 4);
            locationGroup.spacing = 4;
            locationPaper.transform.SetParent(Location, false);
            var paperRect = (RectTransform)locationPaper.transform;
            paperRect.anchorMin = Vector2.zero;
            paperRect.anchorMax = Vector2.one;
            paperRect.offsetMin = paperRect.offsetMax = Vector2.zero;
            locationPaper.AddComponent<LayoutElement>().ignoreLayout = true;
            _proxies[WorldHudEntry.Map] = Element("MapLayout", Location, 212, 76);
            _proxies[WorldHudEntry.Channel] = Element("ChannelLayout", Location, 122, 76);

            _secondRow = Row("HudSecondRow", _header, HeaderRowHeight);
            ((HorizontalLayoutGroup)_secondRow.GetComponent<HorizontalLayoutGroup>()).childAlignment = TextAnchor.MiddleRight;
            _secondRow.gameObject.SetActive(false);

            // ── 竖屏专用顶栏容器、下沿条与底部拇指导航玉座（横屏默认隐藏）──────────
            _portraitTopColumn = QdaoUguiFactory.CreateRect("HudPortraitTopColumn", _safe, Margin, Margin, 480f, 240f);
            _portraitTopGroup = _portraitTopColumn.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(_portraitTopGroup, TextAnchor.UpperLeft);
            _portraitTopGroup.childControlWidth = false;
            _portraitTopGroup.childControlHeight = true;
            _portraitTopGroup.spacing = Gap;
            _portraitTopColumn.gameObject.SetActive(false);

            _portraitLowerStrip = QdaoUguiFactory.CreateRect("HudPortraitLowerStrip", _safe, Margin, 0f, 1040f, PortraitBagHeight);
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
            _portraitDockRow = QdaoUguiFactory.CreateStretch("PortraitDockRow", _portraitDock, new Vector4(10f, 8f, 10f, 8f));
            _portraitDockGroup = _portraitDockRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(_portraitDockGroup, TextAnchor.MiddleCenter);
            _portraitDockGroup.spacing = CategoryTabGap;
            _portraitDock.gameObject.SetActive(false);

            // ── 主体区（左象限列 + 右象限列 + 分类展开抽屉）──────────────────────
            _body = QdaoUguiFactory.CreateRect("HudBody", _safe, Margin, Margin + HeaderRowHeight + Gap, 1, 1);

            // 左栏：道行经验条 → 任务/组队侧栏 → 弹性留白 → 左下轻进度胶囊
            _leftColumn = QdaoUguiFactory.CreateRect("HudLeftColumn", _body, 0, 0, LeftExpWidth, 1);
            _leftGroup = _leftColumn.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(_leftGroup, TextAnchor.UpperLeft);
            _leftGroup.childControlWidth = false;
            _leftGroup.childControlHeight = true;
            _leftGroup.spacing = Gap;
            _proxies[WorldHudEntry.PlayerExp] = Element("PlayerExpLayout", _leftColumn, LeftExpWidth, LeftExpHeight);
            Side = Element("SideHudLayout", _leftColumn, WorldSideHudRoot.Width, 500f);
            _leftBottomSpacer = Element("LeftFlexibleSpace", _leftColumn, 10f, Gap);
            _leftBottomSpacer.GetComponent<LayoutElement>().flexibleHeight = 1;
            _proxies[WorldHudEntry.CoreProgressPill] = Element("CoreProgressPillLayout", _leftColumn, LeftProgressMaxWidth, LeftProgressHeight);

            // 右栏：战斗 / 观战 / 角色 / 五行玩法 / 归元八友 / 暂离 → 弹性留白 → 背包
            _actions = QdaoUguiFactory.CreateRect("QuickActionsLayout", _body, 0, 0, RightRailWidth, 1);
            _actionsGroup = _actions.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(_actionsGroup, TextAnchor.UpperRight);
            _actionsGroup.spacing = 10f;
            foreach (var id in new[]
            {
                WorldHudEntry.Battle,
                WorldHudEntry.Spectate,
                WorldHudEntry.Role,
                WorldHudEntry.CoreHub,
                WorldHudEntry.CityNpc,
                WorldHudEntry.TeamFollow
            })
            {
                float w = id == WorldHudEntry.TeamFollow ? 196f : RightRailWidth;
                float h = id == WorldHudEntry.TeamFollow ? TeamFollowHeight : RightActionHeight;
                _proxies[id] = Element(id + "Layout", _actions, w, h);
            }
            _actionsBottomSpacer = Element("ActionsFlexibleSpace", _actions, 0, Gap);
            _actionsBottomSpacer.GetComponent<LayoutElement>().flexibleHeight = 1;
            _proxies[WorldHudEntry.Bag] = Element("BagLayout", _actions, BagWidth, BagHeight);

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

            bool portraitMode = viewportSnapshot.IsPortrait || pixels.height > pixels.width;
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
            bool merchant = _proxies[WorldHudEntry.MysteryMerchant].gameObject.activeSelf;
            Size(_proxies[WorldHudEntry.MysteryMerchant], MerchantWidth, 78f);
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
            float firstRowWidth = (locationAvailable ? LocationWidth + Gap : 0) +
                (merchant ? MerchantWidth + Gap : 0) +
                collapseWidth +
                (showCategories ? CategoriesTotalWidth : 0f);
            bool wrap = showCategories && firstRowWidth > width;
            var categoryParent = wrap ? _secondRow : _topRow;
            if (_categories.parent != categoryParent) _categories.SetParent(categoryParent, false);
            if (!wrap && _categories.parent == _topRow)
            {
                _headerLeftSpacer.SetSiblingIndex(0);
                _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(1);
                _headerRightSpacer.SetSiblingIndex(2);
                _categories.SetSiblingIndex(3);
                int nextIdx = 4;
                if (_collapseButton != null) _collapseButton.SetSiblingIndex(nextIdx++);
                Location.SetSiblingIndex(nextIdx);
            }
            _secondRow.gameObject.SetActive(wrap);

            float wrapRowGap = wrap && merchant ? 24f : Gap;
            ((VerticalLayoutGroup)_header.GetComponent<VerticalLayoutGroup>()).spacing = wrapRowGap;
            float headerHeight = HeaderRowHeight + (wrap ? wrapRowGap + HeaderRowHeight : 0);
            Place(_header, Margin, Margin, width, headerHeight);
            float bodyY = Margin + headerHeight + Gap;
            float bodyHeight = Mathf.Max(180f, height - headerHeight - Gap);
            Place(_body, Margin, bodyY, fullWidth, bodyHeight);

            // ── 右栏高度自洽检查（极矮屏安全收敛间距，保持按钮原高度防子矩形溢出）───
            int visibleActions = 0;
            foreach (var id in new[] { WorldHudEntry.Battle, WorldHudEntry.Spectate, WorldHudEntry.Role,
                WorldHudEntry.CoreHub, WorldHudEntry.CityNpc })
            {
                if (_proxies[id].gameObject.activeSelf) visibleActions++;
            }
            bool followVisible = _proxies[WorldHudEntry.TeamFollow].gameObject.activeSelf;
            bool bagVisible = _proxies[WorldHudEntry.Bag].gameObject.activeSelf;
            float neededNormal = visibleActions * RightActionHeight + (followVisible ? TeamFollowHeight : 0f) +
                (bagVisible ? BagHeight : 0f) + (visibleActions + (followVisible ? 1 : 0) + (bagVisible ? 1 : 0)) * 10f;
            _actionsGroup.spacing = neededNormal > bodyHeight ? 7f : 10f;
            foreach (var id in new[] { WorldHudEntry.Battle, WorldHudEntry.Spectate, WorldHudEntry.Role,
                WorldHudEntry.CoreHub, WorldHudEntry.CityNpc })
                Size(_proxies[id], RightRailWidth, RightActionHeight);
            Size(_proxies[WorldHudEntry.TeamFollow], 196f, TeamFollowHeight);
            Size(_proxies[WorldHudEntry.Bag], BagWidth, BagHeight);
            Place(_actions, fullWidth - RightRailWidth, 0, RightRailWidth, bodyHeight);

            // ── 左栏（道行经验条/头像框 + 任务/组队侧栏 + 左下聊天与轻进度胶囊）───────
            bool expVisible = _proxies[WorldHudEntry.PlayerExp].gameObject.activeSelf;
            bool progressVisible = _proxies[WorldHudEntry.CoreProgressPill].gameObject.activeSelf;
            float maxLeftWidth = Mathf.Max(280f, fullWidth - RightRailWidth - 24f);
            float expW = Mathf.Min(LeftExpWidth, maxLeftWidth);
            Size(_proxies[WorldHudEntry.PlayerExp], expW, expH);
            float progW = Mathf.Min(LeftProgressMaxWidth, Mathf.Max(300f, fullWidth - BagWidth - 36f));
            Size(_proxies[WorldHudEntry.CoreProgressPill], progW, progH);

            float reservedLeftH = (expVisible ? expH + Gap : 0f) +
                (progressVisible ? progH + Gap : 0f) + Gap;
            float maxSideH = Mathf.Clamp(bodyHeight - reservedLeftH, 120f, 540f);
            float sideH = sideCollapsed ? 66f : maxSideH;
            bool showSideInLayout = !categoryOpen && (WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.Panel != null);
            Side.gameObject.SetActive(showSideInLayout);
            Size(Side, WorldSideHudRoot.Width, sideH);
            Place(_leftColumn, 0, 0, Mathf.Max(expW, WorldSideHudRoot.Width), bodyHeight);

            // ── 分类抽屉（展开于右栏左侧，极窄屏标记是否与左栏重叠以便自动避让）───
            float panelSpace = fullWidth - RightRailWidth - 20f;
            Columns = panelSpace >= 708f ? 2 : 1;
            PanelWidth = Columns == 2 ? 708f : Mathf.Min(392f, Mathf.Max(320f, panelSpace));
            float contentHeight = Mathf.Ceil(tileCount / (float)Columns) * 114f - 12f;
            float panelHeight = Mathf.Min(bodyHeight, 148f + Mathf.Max(0, contentHeight));
            float panelX = Mathf.Max(0, fullWidth - RightRailWidth - 20f - PanelWidth);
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
            LayoutRebuilder.ForceRebuildLayoutImmediate(_actions);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tiles);
        }

        /// <summary>
        /// 竖屏单手人机工程布局（1080×1920 逻辑基准，零重叠、全避让刘海与微信/抖音右上胶囊）：
        /// - 顶栏：左上定位牌（自动留出右上胶囊避让区）→ 道行经验条 → 神秘商人玉匾；
        /// - 底部拇指导航玉座：贴安全区底边，承载「角色」+ 四大分类页签（全部触控高度 ≥84px）；
        /// - 玉座上方下沿条：左「轻进度胶囊」+ 右「招财福袋背包」；
        /// - 中段开阔大世界：左上可折叠任务侧栏（抽屉打开时自动隐藏）+ 右侧拇指快捷列（战斗/观战/五行玩法/归元八友/暂离，避让胶囊底边）；
        /// - 分类抽屉：自下而上在左走廊展开（严格位于右快捷列左侧、顶栏下方、下沿条上方，数学级零重叠）。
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

            // 1080×1920 下严格 scale = 1.0；720×1280 下 scale = 0.6667 保持逻辑宽 1080、逻辑高 1920
            float scale = Mathf.Min(safe.width / UiViewportConstants.PortraitDesignWidthPx,
                safe.height / UiViewportConstants.PortraitDesignHeightPx);
            scale = Mathf.Clamp(scale, 0.25f, 2f);
            ApplyScaleAndSafeArea(pixels, safe, scale);

            float fullWidth = Mathf.Max(640f, safe.width / scale - Margin * 2f);
            float height = Mathf.Max(900f, safe.height / scale - Margin * 2f);

            // 计算右上小游戏胶囊在安全区内的真实避让宽与底边高度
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

            // ── 1. 顶部安全区（左上定位 + 经验条 + 神秘商人）────────────────────
            float topAvailWidth = Mathf.Max(340f, fullWidth - capsuleRightInset);
            Location.gameObject.SetActive(locationAvailable);
            float locW = Mathf.Min(LocationWidth, topAvailWidth);
            Size(Location, locW, HeaderRowHeight);

            bool expVisible = _proxies[WorldHudEntry.PlayerExp].gameObject.activeSelf;
            float expW = Mathf.Min(LeftExpWidth, topAvailWidth);
            Size(_proxies[WorldHudEntry.PlayerExp], expW, expH);

            bool merchantVisible = _proxies[WorldHudEntry.MysteryMerchant].gameObject.activeSelf;
            float merchantW = Mathf.Min(MerchantWidth, fullWidth);
            Size(_proxies[WorldHudEntry.MysteryMerchant], merchantW, 78f);

            float topHeight = 0f;
            if (locationAvailable) topHeight += HeaderRowHeight;
            if (expVisible) topHeight += (topHeight > 0f ? Gap : 0f) + expH;
            if (merchantVisible) topHeight += (topHeight > 0f ? Gap : 0f) + 78f;
            float topColW = Mathf.Max(locW, Mathf.Max(expVisible ? expW : 0f, merchantVisible ? merchantW : 0f));
            Place(_portraitTopColumn, Margin, Margin, Mathf.Max(340f, topColW), Mathf.Max(1f, topHeight));

            // ── 2. 底部拇指导航玉座（角色 + 四大分类页签，显式精确像素定位确保数学级零重叠）───
            float dockY = Margin + height - PortraitDockHeight;
            Place(_portraitDock, Margin, dockY, fullWidth, PortraitDockHeight);

            bool roleVisible = _proxies[WorldHudEntry.Role].gameObject.activeSelf;
            float innerDockW = Mathf.Max(320f, fullWidth - 24f);
            // Role 源按钮固定 264×76，槽位必须严格 ≥264×76 避免子按钮向右溢出重叠首个分类页签
            float roleDockW = roleVisible ? RightRailWidth : 0f;
            float tabsStartX = 12f + (roleVisible ? roleDockW + CategoryTabGap : 0f);
            float tabsTotalW = innerDockW - (roleVisible ? roleDockW + CategoryTabGap : 0f);
            float tabW = Mathf.Floor((tabsTotalW - CategoryTabGap * 3f) / 4f);
            float tabsActualW = tabW * 4f + CategoryTabGap * 3f;
            float dockInnerY = Mathf.Floor((PortraitDockHeight - PortraitDockButtonHeight) * 0.5f);

            if (roleVisible)
            {
                Size(_proxies[WorldHudEntry.Role], roleDockW, RightActionHeight);
                Place(_proxies[WorldHudEntry.Role], 12f, Mathf.Floor((PortraitDockHeight - RightActionHeight) * 0.5f), roleDockW, RightActionHeight);
            }
            Size(_categories, tabsActualW, PortraitDockButtonHeight);
            Place(_categories, tabsStartX, dockInnerY, tabsActualW, PortraitDockButtonHeight);
            foreach (var tab in _tabs)
            {
                if (tab == null) continue;
                var tabRect = (RectTransform)tab.transform;
                Size(tabRect, tabW, PortraitDockButtonHeight);
                tabRect.sizeDelta = new Vector2(tabW, PortraitDockButtonHeight);
            }

            // ── 3. 玉座上方下沿条（左聊天+轻进度胶囊 + 右招财福袋背包）──────────────
            bool bagVisible = _proxies[WorldHudEntry.Bag].gameObject.activeSelf;
            bool progressVisible = _proxies[WorldHudEntry.CoreProgressPill].gameObject.activeSelf;
            float lowerHeight = Mathf.Max(bagVisible ? PortraitBagHeight : 0f, progressVisible ? progH : 0f);
            float lowerTopY = lowerHeight > 0f ? dockY - Gap - lowerHeight : dockY;
            _portraitLowerStrip.gameObject.SetActive(lowerHeight > 0f);
            if (lowerHeight > 0f)
            {
                Place(_portraitLowerStrip, Margin, lowerTopY, fullWidth, lowerHeight);
                if (bagVisible)
                    Place(_proxies[WorldHudEntry.Bag], fullWidth - PortraitBagWidth, 0f, PortraitBagWidth, PortraitBagHeight);
                if (progressVisible)
                {
                    float progW = Mathf.Min(LeftProgressMaxWidth, fullWidth - (bagVisible ? PortraitBagWidth + Gap * 2f : 0f));
                    float progY = lowerHeight - progH;
                    Place(_proxies[WorldHudEntry.CoreProgressPill], 0f, progY, Mathf.Max(260f, progW), progH);
                }
            }

            // ── 4. 中段开阔大世界主区（左侧任务侧栏 + 右侧拇指快捷列 + 分类抽屉）───
            float bodyY = Margin + (topHeight > 0f ? topHeight + Gap : 0f);
            float bodyBottomY = lowerHeight > 0f ? lowerTopY - Gap : dockY - Gap;
            float bodyHeight = Mathf.Max(240f, bodyBottomY - bodyY);
            Place(_body, Margin, bodyY, fullWidth, bodyHeight);

            // 右侧拇指快捷列（避让右上胶囊底边）
            float actionsTopOffset = Mathf.Max(0f, capsuleBottomFromTop - (bodyY - Margin));
            float actionsAvailH = Mathf.Max(140f, bodyHeight - actionsTopOffset);
            int visibleRightActions = 0;
            foreach (var id in new[] { WorldHudEntry.Battle, WorldHudEntry.Spectate, WorldHudEntry.CoreHub, WorldHudEntry.CityNpc })
            {
                if (_proxies[id].gameObject.activeSelf) visibleRightActions++;
            }
            bool followVisible = _proxies[WorldHudEntry.TeamFollow].gameObject.activeSelf;
            int totalRightItems = visibleRightActions + (followVisible ? 1 : 0);
            float actionH = PortraitRightActionHeight;
            if (totalRightItems > 0)
            {
                float maxPerItem = (actionsAvailH - Mathf.Max(0, totalRightItems - 1) * 8f) / totalRightItems;
                actionH = Mathf.Clamp(maxPerItem, 54f, PortraitRightActionHeight);
            }
            _actionsGroup.spacing = 8f;
            foreach (var id in new[] { WorldHudEntry.Battle, WorldHudEntry.Spectate, WorldHudEntry.CoreHub, WorldHudEntry.CityNpc })
                Size(_proxies[id], PortraitRightRailWidth, actionH);
            Size(_proxies[WorldHudEntry.TeamFollow], 196f, actionH);
            Place(_actions, fullWidth - PortraitRightRailWidth, actionsTopOffset, PortraitRightRailWidth, actionsAvailH);

            // 左侧可折叠任务/组队侧栏
            bool showSideInLayout = !categoryOpen && (WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.Panel != null);
            Side.gameObject.SetActive(showSideInLayout);
            float sideW = Mathf.Min(WorldSideHudRoot.Width, fullWidth - PortraitRightRailWidth - Gap * 2f);
            float sideH = sideCollapsed ? 66f : Mathf.Clamp(bodyHeight, 120f, 440f);
            Size(Side, sideW, sideH);
            Place(_leftColumn, 0f, 0f, sideW, bodyHeight);

            // 分类抽屉（自下而上展开在左侧开阔区，严格位于右快捷列之左、顶栏之下、下沿条之上）
            float drawerSpaceW = fullWidth - PortraitRightRailWidth - Gap * 2f;
            Columns = drawerSpaceW >= 660f ? 2 : 1;
            PanelWidth = Columns == 2 ? Mathf.Min(708f, drawerSpaceW) : Mathf.Max(320f, drawerSpaceW);
            float innerGridW = Mathf.Max(220f, PanelWidth - 92f);
            float cellW = Columns == 2 ? Mathf.Floor((innerGridW - 14f) * 0.5f) : innerGridW;
            float cellH = 102f;
            float contentHeight = Mathf.Ceil(tileCount / (float)Columns) * (cellH + 12f) - 12f;
            float panelHeight = Mathf.Min(bodyHeight, 148f + Mathf.Max(0f, contentHeight));
            float panelY = Mathf.Max(0f, bodyHeight - panelHeight); // 贴底部上弹，方便拇指点选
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
            LayoutRebuilder.ForceRebuildLayoutImmediate(_actions);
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
            _categories.gameObject.SetActive(true);
            if (_collapseButton != null) _collapseButton.gameObject.SetActive(false);
            _portraitTopColumn.gameObject.SetActive(true);
            _portraitDock.gameObject.SetActive(true);
            _leftBottomSpacer.gameObject.SetActive(false);
            _actionsBottomSpacer.gameObject.SetActive(false);

            if (Location.parent != _portraitTopColumn) Location.SetParent(_portraitTopColumn, false);
            Location.SetSiblingIndex(0);
            if (_proxies[WorldHudEntry.PlayerExp].parent != _portraitTopColumn)
                _proxies[WorldHudEntry.PlayerExp].SetParent(_portraitTopColumn, false);
            _proxies[WorldHudEntry.PlayerExp].SetSiblingIndex(1);
            if (_proxies[WorldHudEntry.MysteryMerchant].parent != _portraitTopColumn)
                _proxies[WorldHudEntry.MysteryMerchant].SetParent(_portraitTopColumn, false);
            _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(2);

            if (_proxies[WorldHudEntry.Role].parent != _portraitDock)
                _proxies[WorldHudEntry.Role].SetParent(_portraitDock, false);
            if (_categories.parent != _portraitDock)
                _categories.SetParent(_portraitDock, false);
            _portraitDockRow.gameObject.SetActive(false);

            if (_proxies[WorldHudEntry.Bag].parent != _portraitLowerStrip)
                _proxies[WorldHudEntry.Bag].SetParent(_portraitLowerStrip, false);
            if (_proxies[WorldHudEntry.CoreProgressPill].parent != _portraitLowerStrip)
                _proxies[WorldHudEntry.CoreProgressPill].SetParent(_portraitLowerStrip, false);
        }

        private void RestoreLandscapeHierarchy()
        {
            _portraitTopColumn.gameObject.SetActive(false);
            _portraitLowerStrip.gameObject.SetActive(false);
            _portraitDock.gameObject.SetActive(false);
            _header.gameObject.SetActive(true);
            _leftBottomSpacer.gameObject.SetActive(true);
            _actionsBottomSpacer.gameObject.SetActive(true);

            _headerLeftSpacer.SetSiblingIndex(0);
            if (_proxies[WorldHudEntry.MysteryMerchant].parent != _topRow)
                _proxies[WorldHudEntry.MysteryMerchant].SetParent(_topRow, false);
            _proxies[WorldHudEntry.MysteryMerchant].SetSiblingIndex(1);
            _headerRightSpacer.SetSiblingIndex(2);
            if (_categories.parent != _topRow && _categories.parent != _secondRow)
                _categories.SetParent(_topRow, false);
            if (_categories.parent == _topRow) _categories.SetSiblingIndex(3);
            int nextHeaderIndex = _categories.parent == _topRow ? 4 : 3;
            if (_collapseButton != null)
            {
                if (_collapseButton.parent != _topRow) _collapseButton.SetParent(_topRow, false);
                _collapseButton.SetSiblingIndex(nextHeaderIndex++);
            }
            if (Location.parent != _topRow) Location.SetParent(_topRow, false);
            Location.SetSiblingIndex(nextHeaderIndex);

            if (_proxies[WorldHudEntry.PlayerExp].parent != _leftColumn)
                _proxies[WorldHudEntry.PlayerExp].SetParent(_leftColumn, false);
            _proxies[WorldHudEntry.PlayerExp].SetSiblingIndex(0);
            Side.SetSiblingIndex(1);
            _leftBottomSpacer.SetSiblingIndex(2);
            if (_proxies[WorldHudEntry.CoreProgressPill].parent != _leftColumn)
                _proxies[WorldHudEntry.CoreProgressPill].SetParent(_leftColumn, false);
            _proxies[WorldHudEntry.CoreProgressPill].SetSiblingIndex(3);

            if (_proxies[WorldHudEntry.Role].parent != _actions)
                _proxies[WorldHudEntry.Role].SetParent(_actions, false);
            _proxies[WorldHudEntry.Battle].SetSiblingIndex(0);
            _proxies[WorldHudEntry.Spectate].SetSiblingIndex(1);
            _proxies[WorldHudEntry.Role].SetSiblingIndex(2);
            _proxies[WorldHudEntry.CoreHub].SetSiblingIndex(3);
            _proxies[WorldHudEntry.CityNpc].SetSiblingIndex(4);
            _proxies[WorldHudEntry.TeamFollow].SetSiblingIndex(5);
            _actionsBottomSpacer.SetSiblingIndex(6);
            if (_proxies[WorldHudEntry.Bag].parent != _actions)
                _proxies[WorldHudEntry.Bag].SetParent(_actions, false);
            _proxies[WorldHudEntry.Bag].SetSiblingIndex(7);
        }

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
