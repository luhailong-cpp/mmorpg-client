using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Game.Attribute;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.UI.Ugui.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Attribute
{
    /// <summary>
    /// Native character window matching the approved affinity-free painted UI.
    /// All values, pool limits, schemes and allocation actions remain server-authoritative.
    /// Only pending allocation deltas live locally until the player confirms.
    /// </summary>
    public sealed partial class AttributePanel
    {
        private const float RowHeight = 76f;
        private const float RowGap = 32f;
        private const int MaxRows = 8;
        private const float CombatRowPitch = 62f;
        private const float CombatViewportH = 498f;
        private enum PanelPage { Overview, Allocation, Combat }

        private readonly AttributeUiRoot _owner;
        private readonly RectTransform _root;
        private UiTextButton _schemeButton;
        private RectTransform _schemeDropdown;
        private readonly List<UiTextButton> _schemeOptions = new();
        private readonly TMP_Text[] _statValues = new TMP_Text[6];
        private readonly TMP_Text[] _overviewValues = new TMP_Text[6];
        private UiTextButton _createSchemeButton;
        private UiTextButton _renameSchemeButton;
        private RectTransform _renamePopup;
        private TMP_InputField _renameInput;
        private TMP_Text _renameStatus;
        private uint _renameSchemeId;
        private readonly List<UiTextButton> _tabs = new();
        private readonly List<uint> _tabPoolIds = new();
        private TMP_Text _remainText;
        private UiTextButton _autoButton;
        private readonly UiPointRow[] _rows = new UiPointRow[MaxRows];
        private UiTextButton _resetButton;
        private UiTextButton _confirmButton;
        private TMP_Text _statusText;
        private RectTransform _allocationRoot;
        private RectTransform _overviewRoot;
        private RectTransform _rowsRoot;
        private RectTransform _combatRoot;
        private RectTransform _combatRows;
        private UiTextButton _attributeNavigation;
        private UiTextButton _allocationNavigation;
        private UiTextButton _combatNavigation;
        private PanelPage _page = PanelPage.Allocation;

        private readonly RectTransform _tooltip;
        private readonly TMP_Text _tooltipText;
        private AttributePanelInfo _panel;
        private uint _activePoolId;
        private bool _schemeListOpen;

        public RectTransform Root => _root;
        public bool IsVisible => _root != null && _root.gameObject.activeSelf;

        public AttributePanel(AttributeUiRoot owner, UnityEngine.Transform parent)
        {
            _owner = owner;
            var window = BattleUiWidgets.CreatePanel("AttributeWindow", parent,
                CharacterAttributeVisuals.WindowX, CharacterAttributeVisuals.WindowY,
                CharacterAttributeVisuals.WindowW, CharacterAttributeVisuals.WindowH, AttributeUiStyle.WindowPaper);
            CharacterAttributeVisuals.Skin(window, "window_frame");
            _root = (RectTransform)window.transform;
            _root.gameObject.AddComponent<MmorpgClient.World.Tianyong.GameplayInputBlocker>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_root);

            float titleX = (CharacterAttributeVisuals.WindowW - 820f) * 0.5f;
            CharacterAttributeVisuals.Panel("TitlePlate", _root, titleX, -64f, 820f, 138f, "title_plate");
            CharacterAttributeVisuals.Panel("Title", _root,
                (CharacterAttributeVisuals.WindowW - 288f) * 0.5f, -22f, 288f, 62f, "title_character");
            CharacterAttributeVisuals.Panel("CloseTassel", _root,
                CharacterAttributeVisuals.WindowW + 36f, 24f, 32f, 80f, "close_tassel");
            var close = BattleUiWidgets.CreateTextButton("Close", _root,
                CharacterAttributeVisuals.WindowW - 36f, -24f, 88f, 88f, string.Empty, 48f,
                AttributeUiStyle.ClosePlate, AttributeUiStyle.CloseText);
            CharacterAttributeVisuals.Skin(close.Plate, "close_button");
            close.Label.gameObject.SetActive(false);
            close.Button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            close.Button.onClick.AddListener(Hide);

            BuildLeftColumn();
            BuildRightColumn();
            BuildSideNavigation();

            _tooltip = QdaoUguiFactory.CreateRect("Tooltip", _root, 0f, 0f, 680f, 76f);
            var tooltipPlate = _tooltip.gameObject.AddComponent<Image>();
            tooltipPlate.color = AttributeUiStyle.TooltipPlate;
            tooltipPlate.raycastTarget = false;
            _tooltipText = QdaoUguiFactory.CreateText("TooltipText", _tooltip, 20f, 0f, 640f, 76f,
                string.Empty, 28f, AttributeUiStyle.TooltipText);
            _tooltip.gameObject.SetActive(false);
            BuildRenamePopup();
            ApplyFidelityLayout();
            Hide();
        }

        private void BuildLeftColumn()
        {
            float x = CharacterAttributeVisuals.LeftX;
            float w = CharacterAttributeVisuals.LeftW;
            _schemeButton = CharacterAttributeVisuals.Button("SchemeButton", _root, x, 76f, w, 88f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0007));
            CharacterAttributeVisuals.Skin(_schemeButton.Plate, "button_scheme");
            CharacterAttributeVisuals.Panel("SchemeArrow", _schemeButton.Rect,
                w - 66f, 32f, 36f, 27f, "dropdown_arrow");
            _schemeButton.Button.onClick.AddListener(ToggleSchemeList);
            _schemeDropdown = QdaoUguiFactory.CreateRect("SchemeDropdown", _root, x, 166f, w, 0f);
            _schemeDropdown.gameObject.SetActive(false);

            string[] labels = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0008), UiText.Get(UiTextIds.UI_ATTRIBUTE_0009), UiText.Get(UiTextIds.UI_ATTRIBUTE_0010), UiText.Get(UiTextIds.UI_ATTRIBUTE_0011), UiText.Get(UiTextIds.UI_ATTRIBUTE_0012), UiText.Get(UiTextIds.UI_ATTRIBUTE_0013) };
            for (int i = 0; i < labels.Length; i++)
                _statValues[i] = CharacterAttributeVisuals.Stat($"Stat{i}", _root,
                    x, 194f + i * 88f, w, labels[i]);

            _createSchemeButton = CharacterAttributeVisuals.Button("CreateScheme", _root,
                x, 792f, w, 96f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0014), true);
            _createSchemeButton.Button.onClick.AddListener(OnCreateSchemeClicked);
            _createSchemeButton.SetInteractable(false);
            _renameSchemeButton = CharacterAttributeVisuals.Button("RenameScheme", _root,
                x, 792f, w, 96f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0142));
            _renameSchemeButton.Button.onClick.AddListener(OpenRenamePopup);
            _renameSchemeButton.SetInteractable(false);

            CharacterAttributeVisuals.Panel("ColumnDivider", _root, 643f, 92f, 40f, 776f, "divider");
        }

        private void BuildRightColumn()
        {
            float x = CharacterAttributeVisuals.RightX;
            float w = CharacterAttributeVisuals.RightW;
            _allocationRoot = QdaoUguiFactory.CreateRect("AllocationPage", _root, 0f, 0f,
                CharacterAttributeVisuals.WindowW, CharacterAttributeVisuals.WindowH);

            // The latest accepted image has one attribute-points tab; no affinity page.
            var tab = CharacterAttributeVisuals.Button("AttributePoolTab", _allocationRoot,
                x, 98f, 356f, 80f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0015), true);
            CharacterAttributeVisuals.Skin(tab.Plate, "tab_horizontal");
            tab.Button.onClick.AddListener(() => OnTabClicked(0));
            _tabs.Add(tab);
            _tabPoolIds.Add(0);

            CharacterAttributeVisuals.Panel("RemainNotice", _allocationRoot, x, 221f, 47f, 47f, "notice_icon");
            _remainText = QdaoUguiFactory.CreateText("Remain", _allocationRoot, x + 64f, 210f, w - 364f, 68f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0016), 34f, AttributeUiStyle.RemainText);
            _autoButton = CharacterAttributeVisuals.Button("Auto", _allocationRoot,
                x + w - 276f, 204f, 276f, 80f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0017), false, 30f);
            _autoButton.Button.onClick.AddListener(OnAutoClicked);

            // Extra server-defined dimensions scroll within the same four-row visual space.
            var viewport = QdaoUguiFactory.CreateRect("PointsViewport", _allocationRoot, x, 304f, w, 418f);
            var viewportHit = viewport.gameObject.AddComponent<Image>();
            viewportHit.color = new Color(1f, 1f, 1f, 0.001f);
            viewportHit.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            _rowsRoot = QdaoUguiFactory.CreateRect("PointsRows", viewport, 0f, 0f, w, 418f);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = _rowsRoot;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 48f;
            for (int i = 0; i < MaxRows; i++)
            {
                _rows[i] = CharacterAttributeVisuals.PointRow($"Row{i}", _rowsRoot,
                    0f, i * (RowHeight + RowGap), w, RowHeight);
                _rows[i].Bind(OnRowChanged);
                // 装备加成标注保留完整数值；较长时在原字段内缩小字体。
                _rows[i].ValueLabel.enableAutoSizing = true;
                _rows[i].ValueLabel.fontSizeMax = _rows[i].ValueLabel.fontSize;
                _rows[i].ValueLabel.fontSizeMin = 20f;
                AttachRowTooltip(_rows[i]);
                CharacterAttributeScrollFocus.Bind(_rows[i].Minus, scroll, _rows[i].Rect);
                CharacterAttributeScrollFocus.Bind(_rows[i].Slider, scroll, _rows[i].Rect);
                CharacterAttributeScrollFocus.Bind(_rows[i].Plus, scroll, _rows[i].Rect);
                _rows[i].Rect.gameObject.SetActive(false);
            }

            _statusText = BattleUiWidgets.CreateWrappedText("Status", _root, x, 726f,
                w, 60f, string.Empty, 26f, AttributeUiStyle.HintText);
            _resetButton = CharacterAttributeVisuals.Button("Reset", _allocationRoot,
                x + 44f, 792f, 356f, 96f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0018));
            _resetButton.Button.onClick.AddListener(OnResetClicked);
            _confirmButton = CharacterAttributeVisuals.Button("Confirm", _allocationRoot,
                x + w - 590f, 792f, 488f, 96f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0019), true, 38f);
            _confirmButton.Button.onClick.AddListener(OnConfirmClicked);
            _autoButton.SetInteractable(false);
            _resetButton.SetInteractable(false);
            _confirmButton.SetInteractable(false);

            _overviewRoot = QdaoUguiFactory.CreateRect("OverviewPage", _root, x, 104f, w, 602f);
            QdaoUguiFactory.CreateText("OverviewHeading", _overviewRoot, 0f, 0f, w, 88f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0020), 40f, QdaoRefreshArt.Ink);
            string[] labels = { UiText.Get(UiTextIds.UI_ATTRIBUTE_0008), UiText.Get(UiTextIds.UI_ATTRIBUTE_0009), UiText.Get(UiTextIds.UI_ATTRIBUTE_0010), UiText.Get(UiTextIds.UI_ATTRIBUTE_0011), UiText.Get(UiTextIds.UI_ATTRIBUTE_0012), UiText.Get(UiTextIds.UI_ATTRIBUTE_0013) };
            for (int i = 0; i < labels.Length; i++)
                _overviewValues[i] = CharacterAttributeVisuals.Stat($"OverviewStat{i}", _overviewRoot,
                    (i % 2) * 602f, 152f + (i / 2) * 126f, 570f, labels[i]);
            _overviewRoot.gameObject.SetActive(false);

            // 战斗属性的名称、数值、顺序及百分比单位均以服务器面板为准。
            _combatRoot = QdaoUguiFactory.CreateRect("CombatPage", _root, x, 104f, w, 602f);
            QdaoUguiFactory.CreateText("CombatHeading", _combatRoot, 0f, 0f, w - 280f, 88f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0021), 40f, QdaoRefreshArt.Ink);
            var viewportCombat = QdaoUguiFactory.CreateRect("CombatViewport", _combatRoot, 0f, 104f, w, CombatViewportH);
            var combatHit = viewportCombat.gameObject.AddComponent<Image>();
            combatHit.color = new Color(1f, 1f, 1f, 0.001f);
            combatHit.raycastTarget = true;
            viewportCombat.gameObject.AddComponent<RectMask2D>();
            _combatRows = QdaoUguiFactory.CreateRect("CombatRows", viewportCombat, 0f, 0f, w, CombatViewportH);
            var combatScroll = viewportCombat.gameObject.AddComponent<ScrollRect>();
            combatScroll.viewport = viewportCombat;
            combatScroll.content = _combatRows;
            combatScroll.horizontal = false;
            combatScroll.vertical = true;
            combatScroll.movementType = ScrollRect.MovementType.Clamped;
            combatScroll.scrollSensitivity = 48f;
            _combatRoot.gameObject.SetActive(false);

            // 三页共用标题行右侧入口，不挤占属性行和既有侧页签。
            var equipment = CharacterAttributeVisuals.Button("EquipmentEntry", _root,
                x + w - 260f, 98f, 260f, 80f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0022));
            equipment.Button.onClick.AddListener(() =>
            {
                var gameplay = Gameplay.GameplayUiRoot.Instance;
                if (gameplay == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0023), true); return; }
                gameplay.OpenEquipment();
            });
        }

        private void BuildSideNavigation()
        {
            _attributeNavigation = CharacterAttributeVisuals.SideTab("AttributeTab", _root, 116f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0024), false);
            _allocationNavigation = CharacterAttributeVisuals.SideTab("AllocationTab", _root, 302f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0025), true);
            var skill = CharacterAttributeVisuals.SideTab("SkillTab", _root, 488f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0026), false);
            skill.Button.onClick.AddListener(Skills.SkillUiRoot.Open);
            _combatNavigation = CharacterAttributeVisuals.SideTab("CombatTab", _root, 674f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0027), false);
            _combatNavigation.SetVisible(false);
            _attributeNavigation.Button.onClick.AddListener(() => _owner.OpenPanel(false));
            _allocationNavigation.Button.onClick.AddListener(() => ShowPage(PanelPage.Allocation));
            _combatNavigation.Button.onClick.AddListener(() => ShowPage(PanelPage.Combat));
        }

        private void ShowPage(PanelPage page)
        {
            _page = page;
            _allocationRoot.gameObject.SetActive(page == PanelPage.Allocation);
            _overviewRoot.gameObject.SetActive(page == PanelPage.Overview);
            _combatRoot.gameObject.SetActive(page == PanelPage.Combat);
            CharacterAttributeVisuals.SelectSideTab(_attributeNavigation, page == PanelPage.Overview);
            CharacterAttributeVisuals.SelectSideTab(_allocationNavigation, page == PanelPage.Allocation);
            CharacterAttributeVisuals.SelectSideTab(_combatNavigation, page == PanelPage.Combat);
            HideTooltip();
            ApplyFidelityLayout();
        }

        /// <summary>给一行挂 hover 事件:显示服务器下发的维度说明(截图里的黑底提示条)。</summary>
        private void AttachRowTooltip(UiPointRow row)
        {
            if (row.Hover == null) return;
            row.Hover.OnEnter = () => ShowTooltipFor(row);
            row.Hover.OnExit = HideTooltip;
        }

        // ── 显隐 ────────────────────────────────────────────

        public void Show()
        {
            CityPanelRegistry.HideOthers(_owner);
            if (_root != null) _root.gameObject.SetActive(true);
            CloseSchemeList();
            CloseRenamePopup();
            HideTooltip();
            SetStatus(string.Empty);
            _owner.Client?.RequestPanel();
        }

        /// <summary>技能页返回时明确落到属性或加点页，不改变任何角色数据。</summary>
        public void ShowSection(bool allocation)
        {
            Show();
            ShowPage(allocation ? PanelPage.Allocation : PanelPage.Overview);
        }

        public void Hide()
        {
            CloseSchemeList();
            CloseRenamePopup();
            HideTooltip();
            if (_root != null) _root.gameObject.SetActive(false);
        }

        public void Toggle()
        {
            if (IsVisible) Hide();
            else Show();
        }

        /// <summary>先收起改名框或方案选择，再关闭人物面板，避免一次返回穿透两层。</summary>
        public void Back()
        {
            if (_renamePopup.gameObject.activeSelf) { CloseRenamePopup(); return; }
            if (_schemeListOpen) { CloseSchemeList(); return; }
            Hide();
        }

        /// <summary>退出、断线及换角色时清掉上个角色的显示和未提交加点。</summary>
        public void ResetSession()
        {
            _panel = null;
            _activePoolId = 0;
            Hide();
            for (int i = 0; i < _statValues.Length; i++) SetStat(i, "—");
            foreach (var row in _rows)
            {
                row.SetFromServer(0, string.Empty, 0, 0, 0, 0, false);
                row.Rect.gameObject.SetActive(false);
            }
            Gameplay.GameplayUiArt.Clear(_combatRows);
            _combatNavigation.SetVisible(false);
            ShowPage(PanelPage.Allocation);
            _schemeButton.SetText(UiText.Get(UiTextIds.UI_ATTRIBUTE_0007));
            _schemeButton.SetInteractable(false);
            _createSchemeButton.SetInteractable(false);
            _renameSchemeButton.SetInteractable(false);
            RefreshTabs();
            RefreshActionButtons();
            _remainText.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0016);
            SetStatus(string.Empty);
        }

        public void SetStatus(string value, bool warn = false)
        {
            if (_statusText == null) return;
            _statusText.text = value ?? string.Empty;
            _statusText.color = warn ? AttributeUiStyle.WarnText : AttributeUiStyle.HintText;
        }

        // ── 数据应用 ────────────────────────────────────────

        /// <summary>服务器面板到达:整体重建界面状态,丢弃所有未提交增量。</summary>
        public void ApplyPanel(AttributePanelInfo panel)
        {
            _panel = panel;
            if (panel == null) return;

            if (_activePoolId == 0 || FindPool(_activePoolId) == null)
            {
                _activePoolId = FindAttributePool()?.PoolId ?? 0;
            }

            RefreshSchemeButton();
            RefreshDerived();
            RefreshCombat();
            RefreshTabs();
            RebuildRows();
            RefreshActionButtons();
        }

        /// <summary>在途状态变化:按钮与加点行一起进/出 Busy(行控件只锁在 Busy 期间,失败回包后必须解锁)。</summary>
        public void ApplyBusy(bool busy)
        {
            RefreshRowRanges();
            RefreshActionButtons();
        }

        /// <summary>自动加点建议:只填本地待提交值,玩家点「确认」才落。</summary>
        public void ApplyAutoSuggestion(uint poolId, IReadOnlyDictionary<uint, uint> suggested)
        {
            if (poolId != _activePoolId)
            {
                return;
            }
            // 推荐是按服务器权威状态算的:先把本地未提交增量全部回落(否则各行滑条还留着上一次
            // 互相挤占后的旧上界,推荐值会被夹成错的),再从 committed 起写入
            RebuildRows();
            foreach (var row in ActiveRows())
            {
                if (suggested.TryGetValue(row.DimensionId, out uint target))
                {
                    row.SetPending(target);
                }
            }
            RefreshRowRanges();
            RefreshRemainText();
            RefreshActionButtons();
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0028));
        }

        private void RefreshSchemeButton()
        {
            if (_panel == null) return;
            var name = UiText.Get(UiTextIds.UI_ATTRIBUTE_0007);
            foreach (var scheme in _panel.Schemes)
            {
                if (scheme.SchemeId == _panel.ActiveSchemeId)
                {
                    name = UiText.ResolveServerText(scheme.Name);
                    break;
                }
            }
            _schemeButton?.SetText(name);
            _schemeButton?.SetInteractable(!(_owner.Client?.Busy ?? false));
            bool canCreate = _panel.Schemes.Count < _panel.MaxSchemes;
            _createSchemeButton?.SetInteractable(canCreate && !(_owner.Client?.Busy ?? false));
            _createSchemeButton?.SetText(canCreate && _panel.CreateSchemeCostGold > 0
                ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0029,_panel.CreateSchemeCostGold)
                : UiText.Get(UiTextIds.UI_ATTRIBUTE_0014));
            _renameSchemeButton?.SetInteractable(!(_owner.Client?.Busy ?? false));
        }

        private void RefreshDerived()
        {
            var derived = _panel.Derived;
            if (derived == null) return;
            // 气血/法力显示「当前/上限」,其余显示单值(与截图一致的六项)
            SetStat(0, $"{derived.Health}/{derived.MaxHealth}");
            SetStat(1, $"{derived.Mana}/{derived.MaxMana}");
            SetStat(2, derived.PhysicalAttack.ToString());
            SetStat(3, derived.MagicAttack.ToString());
            SetStat(4, derived.Speed.ToString());
            SetStat(5, derived.Defense.ToString());
        }

        private void RefreshCombat()
        {
            Gameplay.GameplayUiArt.Clear(_combatRows);
            var lines = _panel.Combat.OrderBy(line => line.Sort).ToList();
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                float x = (i % 2) * 602f, y = (i / 2) * CombatRowPitch;
                var name = QdaoUguiFactory.CreateText($"CombatName_{i}", _combatRows, x, y, 296f, 56f,
                    string.IsNullOrWhiteSpace(line.Name) ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0030,line.CombatId) : line.Name, 30f, QdaoRefreshArt.Ink);
                name.richText = false;
                CharacterAttributeVisuals.Panel($"CombatValuePlate_{i}", _combatRows, x + 310f, y, 260f, 56f, "stat_field");
                var value = QdaoUguiFactory.CreateText($"CombatValue_{i}", _combatRows, x + 330f, y, 220f, 56f,
                    EquipDisplay.FormatValue(line.Value, line.Percent), 28f, QdaoRefreshArt.Ink);
                value.richText = false;
            }
            _combatRows.sizeDelta = new Vector2(CharacterAttributeVisuals.RightW,
                Mathf.Max(CombatViewportH, (lines.Count + 1) / 2 * CombatRowPitch));
            _combatRows.anchoredPosition = Vector2.zero;
            _combatNavigation.SetVisible(lines.Count > 0);
            if (lines.Count == 0 && _page == PanelPage.Combat) ShowPage(PanelPage.Allocation);
        }

        private void SetStat(int index, string value)
        {
            if (index >= 0 && index < _statValues.Length && _statValues[index] != null)
            {
                _statValues[index].text = value;
                _overviewValues[index].text = value;
            }
        }

        /// <summary>按基础属性维度 ID（101..104）或池 ID 定位主属性点池，不依赖本地化名称。</summary>
        public static AttributePoolInfo ResolvePrimaryAttributePool(AttributePanelInfo panel)
        {
            if (panel == null || panel.Pools.Count == 0) return null;
            for (int i = 0; i < panel.Dimensions.Count; i++)
            {
                var d = panel.Dimensions[i];
                if (d == null || d.DimensionId < 101u || d.DimensionId > 104u) continue;
                for (int j = 0; j < panel.Pools.Count; j++)
                    if (panel.Pools[j] != null && panel.Pools[j].PoolId == d.PoolId) return panel.Pools[j];
            }
            for (int j = 0; j < panel.Pools.Count; j++)
                if (panel.Pools[j] != null && panel.Pools[j].PoolId == 1u) return panel.Pools[j];
            return panel.Pools[0];
        }

        private AttributePoolInfo FindAttributePool() => ResolvePrimaryAttributePool(_panel);

        private void RefreshTabs()
        {
            var pool = FindPool(_activePoolId);
            _tabPoolIds[0] = pool?.PoolId ?? 0;
            _tabs[0].SetText(pool == null ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0015) :
                pool.Unlocked ? pool.Name : UiText.Format(UiTextIds.UI_ATTRIBUTE_0034,pool.Name,pool.UnlockLevel));
            _tabs[0].SetInteractable(pool != null && pool.Unlocked);
            CharacterAttributeVisuals.Skin(_tabs[0].Plate, "tab_horizontal");
            _tabs[0].Label.color = pool != null && !pool.Unlocked ? AttributeUiStyle.TabLockedText : QdaoRefreshArt.Ivory;
        }

        private void RebuildRows()
        {
            var pool = FindPool(_activePoolId);
            bool interactable = pool != null && pool.Unlocked && !(_owner.Client?.Busy ?? false);
            int index = 0;
            foreach (var dimension in _panel.Dimensions)
            {
                if (dimension.PoolId != _activePoolId) continue;
                if (index >= MaxRows) break;
                var row = _rows[index];
                row.Rect.gameObject.SetActive(true);
                row.SetFromServer(dimension.DimensionId, dimension.Name, dimension.Value,
                    dimension.Allocated, dimension.Cap, pool?.Remaining ?? 0, interactable, dimension.Bonus);
                row.Rect.name = $"Row_{dimension.Name}";
                index++;
            }
            for (int i = index; i < MaxRows; i++)
            {
                _rows[i].Rect.gameObject.SetActive(false);
            }
            _rowsRoot.sizeDelta = new Vector2(CharacterAttributeVisuals.RightW,
                Mathf.Max(418f, index * (RowHeight + RowGap) - RowGap));
            _rowsRoot.anchoredPosition = Vector2.zero;
            RefreshRemainText();
            ApplyFidelityLayout();
        }

        private IEnumerable<UiPointRow> ActiveRows()
        {
            foreach (var row in _rows)
            {
                if (row.Rect != null && row.Rect.gameObject.activeSelf) yield return row;
            }
        }

        private uint PendingDelta()
        {
            uint delta = 0;
            foreach (var row in ActiveRows())
            {
                delta += row.Pending - row.Committed;
            }
            return delta;
        }

        private uint RemainingAfterPending()
        {
            var pool = FindPool(_activePoolId);
            if (pool == null) return 0;
            uint delta = PendingDelta();
            return pool.Remaining > delta ? pool.Remaining - delta : 0;
        }

        private void RefreshRowRanges()
        {
            var pool = FindPool(_activePoolId);
            if (pool == null) return;
            uint left = RemainingAfterPending();
            bool interactable = pool.Unlocked && !(_owner.Client?.Busy ?? false);
            foreach (var row in ActiveRows())
            {
                row.ApplyRange(FindCap(row.DimensionId), left, interactable);
            }
        }

        private void RefreshRemainText()
        {
            var pool = FindPool(_activePoolId);
            if (_remainText == null) return;
            if (pool == null) { _remainText.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0035); return; }
            uint left = RemainingAfterPending();
            string poolName = string.IsNullOrEmpty(pool.Name) ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0036) : pool.Name;
            if (!pool.Unlocked)
            {
                _remainText.text = UiText.Format(UiTextIds.UI_ATTRIBUTE_0037,poolName,pool.UnlockLevel);
                return;
            }
            uint delta = PendingDelta();
            _remainText.text = delta > 0
                ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0038,poolName,left,delta)
                : UiText.Format(UiTextIds.UI_ATTRIBUTE_0039,poolName,left);
        }

        private void RefreshActionButtons()
        {
            var pool = FindPool(_activePoolId);
            bool busy = _owner.Client?.Busy ?? false;
            bool unlocked = pool != null && pool.Unlocked;
            uint delta = PendingDelta();

            _confirmButton?.SetInteractable(!busy && unlocked && delta > 0);
            _autoButton?.SetInteractable(!busy && unlocked && (pool?.Remaining ?? 0) > 0);
            _resetButton?.SetInteractable(!busy && unlocked);
            _resetButton?.SetText(pool != null && pool.ResetCostGold > 0 ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0040,pool.ResetCostGold) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0018));
            RefreshSchemeButton();
            ApplyFidelityLayout();
        }

        private AttributePoolInfo FindPool(uint poolId)
        {
            if (_panel == null) return null;
            foreach (var pool in _panel.Pools)
            {
                if (pool.PoolId == poolId) return pool;
            }
            return null;
        }

        private uint FindCap(uint dimensionId)
        {
            if (_panel == null) return 0;
            foreach (var dimension in _panel.Dimensions)
            {
                if (dimension.DimensionId == dimensionId) return dimension.Cap;
            }
            return 0;
        }

        private string FindDesc(uint dimensionId)
        {
            if (_panel == null) return string.Empty;
            foreach (var dimension in _panel.Dimensions)
            {
                if (dimension.DimensionId == dimensionId) return dimension.Desc;
            }
            return string.Empty;
        }

        // ── 交互 ────────────────────────────────────────────

        private void OnRowChanged(UiPointRow row)
        {
            RefreshRowRanges();
            RefreshRemainText();
            RefreshActionButtons();
        }

        private void OnTabClicked(int index)
        {
            if (index < 0 || index >= _tabPoolIds.Count) return;
            uint poolId = _tabPoolIds[index];
            if (poolId == 0 || poolId == _activePoolId) return;
            if (PendingDelta() > 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0041), true);
                return;
            }
            _activePoolId = poolId;
            SetStatus(string.Empty);
            RefreshTabs();
            RebuildRows();
            RefreshActionButtons();
        }

        private void OnConfirmClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0042), true); return; }
            var target = new Dictionary<uint, uint>();
            foreach (var row in ActiveRows())
            {
                if (row.Pending != row.Committed)
                {
                    target[row.DimensionId] = row.Pending;
                }
            }
            if (target.Count == 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0043), true);
                return;
            }
            client.Allocate(_activePoolId, target);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0044));
        }

        private void OnResetClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0042), true); return; }
            if (PendingDelta() > 0)
            {
                // 先撤未提交的本地增量,不必花钱洗点
                RebuildRows();
                RefreshActionButtons();
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0045));
                return;
            }
            client.ResetPool(_activePoolId);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0046));
        }

        private void OnAutoClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0042), true); return; }
            client.AutoAllocate(_activePoolId);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0047));
        }

        private void OnCreateSchemeClicked()
        {
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0042), true); return; }
            if (PendingDelta() > 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0041), true);
                return;
            }
            client.CreateScheme(string.Empty); // 空名 = 服务器按「方案N」命名
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0048));
        }

        // ── 方案改名 ────────────────────────────────────────

        private void BuildRenamePopup()
        {
            _renamePopup = QdaoUguiFactory.CreateRect("SchemeRenamePopup", _root, 0f, 0f,
                AttributeFidelityLayout.Width, AttributeFidelityLayout.Height);
            _renamePopup.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.04f, 0.03f, 0.56f);
            var frame = CharacterAttributeVisuals.Panel("SchemeRenameFrame", _renamePopup,
                689f, 246f, 900f, 400f, "window_frame").rectTransform;
            QdaoUguiFactory.CreateText("SchemeRenameHeading", frame, 70f, 44f, 760f, 52f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0142), 34f, AttributeFidelityLayout.Ink, TextAlignmentOptions.Center);
            _renameInput = QdaoUguiFactory.CreateInputField("SchemeRenameInput", frame, 70f, 120f, 760f, 74f,
                UiText.Get(UiTextIds.UI_SKILLS_0277), Gameplay.EquipLoadoutModel.MaxNameCodePoints,
                CharacterPetArt.Get("mail_row_normal"));
            var plate = (Image)_renameInput.targetGraphic;
            plate.type = Image.Type.Sliced;
            plate.pixelsPerUnitMultiplier = 1.15f;
            _renameInput.textComponent.fontSize = 30f;
            _renameInput.textComponent.richText = false;
            _renameStatus = QdaoUguiFactory.CreateText("SchemeRenameStatus", frame, 70f, 212f, 760f, 48f,
                string.Empty, 24f, AttributeUiStyle.WarnText);
            CharacterAttributeVisuals.Button("ConfirmSchemeRename", frame, 120f, 290f, 300f, 66f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0119), true, 28f).Button.onClick.AddListener(OnRenameConfirmed);
            CharacterAttributeVisuals.Button("CancelSchemeRename", frame, 480f, 290f, 300f, 66f,
                UiText.Get(UiTextIds.UI_ATTRIBUTE_0120), false, 28f).Button.onClick.AddListener(CloseRenamePopup);
            _renamePopup.gameObject.SetActive(false);
        }

        /// <summary>给当前方案改名。改名回包是整张面板,会冲掉没确认的加点,所以和换方案一样先让玩家处理掉。</summary>
        private void OpenRenamePopup()
        {
            var scheme = _panel?.Schemes.FirstOrDefault(s => s.SchemeId == _panel.ActiveSchemeId);
            if (scheme == null) return;
            if (PendingDelta() > 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0041), true);
                return;
            }
            // 记住打开时的方案:面板可能在输入途中被推送更新,换了当前方案也不能改错对象。
            _renameSchemeId = scheme.SchemeId;
            _renameInput.SetTextWithoutNotify(UiText.ResolveServerText(scheme.Name));
            _renameStatus.text = string.Empty;
            _renamePopup.SetAsLastSibling();
            _renamePopup.gameObject.SetActive(true);
            _renameInput.ActivateInputField();
        }

        private void CloseRenamePopup()
        {
            if (_renamePopup != null) _renamePopup.gameObject.SetActive(false);
        }

        /// <summary>这里只挡空白、超长和控制字符;敏感词与最终裁决在服务端,被拒时走统一的错误提示。</summary>
        private void OnRenameConfirmed()
        {
            string name = _renameInput.text.Trim();
            string error = UiText.Get(UiTextIds.GAME_ATTRIBUTE_0035);
            if (name.Length == 0 || !Gameplay.EquipLoadoutModel.ValidateNameDraft(name, out error))
            {
                _renameStatus.text = error;
                return;
            }
            var client = _owner.Client;
            if (client == null) { _renameStatus.text = UiText.Get(UiTextIds.UI_ATTRIBUTE_0042); return; }
            CloseRenamePopup();
            client.RenameScheme(_renameSchemeId, name);
        }

        private void ToggleSchemeList()
        {
            if (_schemeListOpen) { CloseSchemeList(); return; }
            if (_panel == null || _panel.Schemes.Count == 0) return;

            foreach (var option in _schemeOptions)
            {
                Object.Destroy(option.Rect.gameObject);
            }
            _schemeOptions.Clear();

            float w = CharacterAttributeVisuals.LeftW;
            for (int i = 0; i < _panel.Schemes.Count; i++)
            {
                var scheme = _panel.Schemes[i];
                uint schemeId = scheme.SchemeId;
                var option = CharacterAttributeVisuals.Button($"SchemeOption{i}", _schemeDropdown,
                    0f, i * 84f, w, 80f, UiText.ResolveServerText(scheme.Name), schemeId == _panel.ActiveSchemeId, 30f);
                option.Button.onClick.AddListener(() => OnSchemeChosen(schemeId));
                _schemeOptions.Add(option);
            }
            _schemeDropdown.sizeDelta = new Vector2(w, _panel.Schemes.Count * 84f);
            // 下拉建在六项属性栏之前(兄弟序更早),展开时置顶,否则被不透明的 Stat 底板盖住
            _schemeDropdown.SetAsLastSibling();
            _schemeDropdown.gameObject.SetActive(true);
            _schemeListOpen = true;
            ApplyFidelityLayout();
        }

        private void CloseSchemeList()
        {
            _schemeListOpen = false;
            if (_schemeDropdown != null) _schemeDropdown.gameObject.SetActive(false);
        }

        private void OnSchemeChosen(uint schemeId)
        {
            CloseSchemeList();
            var client = _owner.Client;
            if (client == null) { SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0042), true); return; }
            if (_panel != null && schemeId == _panel.ActiveSchemeId) return;
            if (PendingDelta() > 0)
            {
                SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0041), true);
                return;
            }
            client.SwitchScheme(schemeId);
            SetStatus(UiText.Get(UiTextIds.UI_ATTRIBUTE_0049));
        }

        private void ShowTooltipFor(UiPointRow row)
        {
            string desc = FindDesc(row.DimensionId);
            if (string.IsNullOrEmpty(desc) || _tooltip == null) return;
            _tooltipText.text = desc;
            // 贴在该行下方偏左(截图里提示条压在下一行上方)
            UnityEngine.Vector3 local = _root.InverseTransformPoint(row.Rect.TransformPoint(UnityEngine.Vector3.zero));
            _tooltip.anchoredPosition = new Vector2(
                Mathf.Min(CharacterAttributeVisuals.WindowW - 700f, local.x + 100f), local.y - RowHeight);
            _tooltip.SetAsLastSibling();
            _tooltip.gameObject.SetActive(true);
        }

        private void HideTooltip()
        {
            if (_tooltip != null) _tooltip.gameObject.SetActive(false);
        }
    }
}
