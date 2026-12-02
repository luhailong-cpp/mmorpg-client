using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 主城大世界 HUD 单一布局权威（四象限零重叠）：
    /// - 顶栏：左上定位牌（地图+线路）、顶中神秘商人玉匾、右上四大分类页签（窄屏自动折行）；
    /// - 左栏：紧跟顶栏下方的道行经验条、任务/组队侧栏（收起贴左不悬空）、左下轻进度胶囊；
    /// - 右栏：战斗/观战/角色/五行玩法/归元八友/暂离竖排入口 + 右下独立背包招财福袋；
    /// - 分类抽屉：展开于右侧快捷栏左侧，按可用宽自动切换单/双列，与左右象限数学级零重叠。
    /// 各功能按钮仍留在原属 Canvas/会话祖先内，由 CopyBounds 同步包围盒，不改变所有权。
    /// </summary>
    public sealed class WorldHudLayout
    {
        private const float Margin = 20f;
        private const float Gap = 10f;
        private const float HeaderRowHeight = 82f;
        private const float LocationWidth = 408f;
        private const float MerchantWidth = 480f;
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

        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly RectTransform _safe, _header, _topRow, _secondRow, _categories;
        private readonly RectTransform _body, _leftColumn, _actions, _panel, _tiles;
        private readonly VerticalLayoutGroup _leftGroup, _actionsGroup;
        private readonly GridLayoutGroup _grid;
        private readonly ScrollRect _scroll;
        private readonly Dictionary<WorldHudEntry, RectTransform> _proxies = new();
        private static readonly Vector3[] Corners = new Vector3[4];
        private Rect _lastPixels, _lastSafe;
        private int _lastTileCount = -1;
        private bool _dirty = true, _lastLocation, _lastCategory, _lastSideCollapsed;

        public RectTransform Location { get; }
        public RectTransform Side { get; }
        public RectTransform TileViewport { get; }
        public ScrollRect TileScroll => _scroll;
        public float PanelWidth { get; private set; }
        public int Columns { get; private set; } = 2;
        public bool LeftColumnCollidesWithPanel { get; private set; }

        public WorldHudLayout(RectTransform root, RectTransform panel, Button[] tabs, GameObject locationPaper)
        {
            _canvas = root.GetComponentInParent<Canvas>();
            _scaler = _canvas.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _safe = QdaoUguiFactory.CreateStretch("HudSafeArea", root, Vector4.zero);

            // ── 顶栏（顶左定位牌 + 顶中神秘商人 + 顶右四大分类）────────────────
            _header = QdaoUguiFactory.CreateRect("HudHeader", _safe, Margin, Margin, 1, HeaderRowHeight);
            var headerGroup = _header.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(headerGroup, TextAnchor.UpperRight);
            headerGroup.spacing = Gap;

            _topRow = Row("HudTopRow", _header, HeaderRowHeight);
            Location = Element("LocationLayout", _topRow, LocationWidth, HeaderRowHeight);
            var locationGroup = Location.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(locationGroup, TextAnchor.MiddleLeft);
            // 左侧预留 48px 避让红绸中国结流苏，保证文字 100% 落在洁净暖宣纸内。
            locationGroup.padding = new RectOffset(48, 18, 4, 4);
            locationGroup.spacing = 4;
            locationPaper.transform.SetParent(Location, false);
            var paperRect = (RectTransform)locationPaper.transform;
            paperRect.anchorMin = Vector2.zero;
            paperRect.anchorMax = Vector2.one;
            paperRect.offsetMin = paperRect.offsetMax = Vector2.zero;
            locationPaper.AddComponent<LayoutElement>().ignoreLayout = true;
            _proxies[WorldHudEntry.Map] = Element("MapLayout", Location, 214, 76);
            _proxies[WorldHudEntry.Channel] = Element("ChannelLayout", Location, 124, 76);

            var leftSpacer = Element("HeaderLeftFlex", _topRow, 0, 0);
            leftSpacer.GetComponent<LayoutElement>().flexibleWidth = 1;
            _proxies[WorldHudEntry.MysteryMerchant] = Element("MerchantLayout", _topRow, MerchantWidth, 78f);
            var rightSpacer = Element("HeaderRightFlex", _topRow, 0, 0);
            rightSpacer.GetComponent<LayoutElement>().flexibleWidth = 1;

            _categories = Element("CategoryTabsLayout", _topRow, CategoriesTotalWidth, HeaderRowHeight);
            var categoryGroup = _categories.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(categoryGroup, TextAnchor.MiddleRight);
            categoryGroup.spacing = CategoryTabGap;
            foreach (var tab in tabs)
            {
                tab.transform.SetParent(_categories, false);
                Size((RectTransform)tab.transform, CategoryTabWidth, HeaderRowHeight);
            }

            _secondRow = Row("HudSecondRow", _header, HeaderRowHeight);
            _secondRow.gameObject.SetActive(false);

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
            var leftBottomSpacer = Element("LeftFlexibleSpace", _leftColumn, 10f, Gap);
            leftBottomSpacer.GetComponent<LayoutElement>().flexibleHeight = 1;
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
            var bottomSpace = Element("ActionsFlexibleSpace", _actions, 0, Gap);
            bottomSpace.GetComponent<LayoutElement>().flexibleHeight = 1;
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

        public void Rebuild(int tileCount, bool locationAvailable, bool categoryOpen)
        {
            // pixelRect 跟随当前窗口或离屏渲染目标；Screen.safeArea 仅用于真屏 Overlay。
            var pixels = _canvas.pixelRect;
            if (pixels.width <= 0 || pixels.height <= 0) return;
            var safe = pixels;
            if (_canvas.renderMode == RenderMode.ScreenSpaceOverlay && Screen.safeArea.width > 0)
                safe = Rect.MinMaxRect(Mathf.Max(pixels.xMin, Screen.safeArea.xMin),
                    Mathf.Max(pixels.yMin, Screen.safeArea.yMin), Mathf.Min(pixels.xMax, Screen.safeArea.xMax),
                    Mathf.Min(pixels.yMax, Screen.safeArea.yMax));
            bool sideCollapsed = WorldSideHudRoot.Instance != null && WorldSideHudRoot.Instance.IsCollapsed;
            if (!_dirty && pixels == _lastPixels && safe == _lastSafe && tileCount == _lastTileCount &&
                locationAvailable == _lastLocation && categoryOpen == _lastCategory &&
                sideCollapsed == _lastSideCollapsed) return;
            _lastPixels = pixels;
            _lastSafe = safe;
            _lastTileCount = tileCount;
            _lastLocation = locationAvailable;
            _lastCategory = categoryOpen;
            _lastSideCollapsed = sideCollapsed;
            _dirty = false;

            // 基准 1920×1080 下严格 scale = 1.0；最小逻辑安全区 1040×900 保证 640×480 下全部常驻按钮 ≥40px 且零重叠。
            float scale = Mathf.Min(Mathf.Min(Mathf.Clamp(pixels.height / 1080f, .53f, 2f),
                safe.width / 1040f), safe.height / 900f);
            scale = Mathf.Max(.001f, scale);
            _scaler.scaleFactor = scale;
            _canvas.scaleFactor = scale;
            _safe.anchorMin = new Vector2((safe.xMin - pixels.xMin) / pixels.width,
                (safe.yMin - pixels.yMin) / pixels.height);
            _safe.anchorMax = new Vector2((safe.xMax - pixels.xMin) / pixels.width,
                (safe.yMax - pixels.yMin) / pixels.height);
            Canvas.ForceUpdateCanvases();

            // 微信/抖音小游戏右上角胶囊避让（桌面/编辑器保持对称 Margin）
            float topRightInset = Margin;
#if UNITY_WEBGL && !UNITY_EDITOR
            topRightInset = Mathf.Max(Margin, 184f);
#endif
            float width = Mathf.Max(1, safe.width / scale - Margin - topRightInset);
            float fullWidth = Mathf.Max(1, safe.width / scale - Margin * 2f);
            float height = Mathf.Max(1, safe.height / scale - Margin * 2f);

            Location.gameObject.SetActive(locationAvailable);
            bool merchant = _proxies[WorldHudEntry.MysteryMerchant].gameObject.activeSelf;
            float firstRowWidth = (locationAvailable ? LocationWidth + Gap : 0) +
                (merchant ? MerchantWidth + Gap : 0) + CategoriesTotalWidth;
            bool wrap = firstRowWidth > width;
            var categoryParent = wrap ? _secondRow : _topRow;
            if (_categories.parent != categoryParent) _categories.SetParent(categoryParent, false);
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
            Place(_actions, fullWidth - RightRailWidth, 0, RightRailWidth, bodyHeight);

            // ── 左栏（道行经验条 + 任务/组队侧栏 + 左下轻进度胶囊）──────────────
            bool expVisible = _proxies[WorldHudEntry.PlayerExp].gameObject.activeSelf;
            bool progressVisible = _proxies[WorldHudEntry.CoreProgressPill].gameObject.activeSelf;
            float maxLeftWidth = Mathf.Max(280f, fullWidth - RightRailWidth - 24f);
            float expW = Mathf.Min(LeftExpWidth, maxLeftWidth);
            Size(_proxies[WorldHudEntry.PlayerExp], expW, LeftExpHeight);
            float progW = Mathf.Min(LeftProgressMaxWidth, Mathf.Max(300f, fullWidth - BagWidth - 36f));
            Size(_proxies[WorldHudEntry.CoreProgressPill], progW, LeftProgressHeight);

            float reservedLeftH = (expVisible ? LeftExpHeight + Gap : 0f) +
                (progressVisible ? LeftProgressHeight + Gap : 0f) + Gap;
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
            _grid.constraintCount = Columns;
            _panel.gameObject.SetActive(categoryOpen);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_header);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_leftColumn);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_actions);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tiles);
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
