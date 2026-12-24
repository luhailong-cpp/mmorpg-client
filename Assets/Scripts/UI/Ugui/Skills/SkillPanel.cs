using System;
using System.Collections.Generic;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Skills
{
    /// <summary>角色和宠物共用的原生技能簿；只展示快照并转发操作意图。</summary>
    public sealed partial class SkillPanel
    {
        private sealed class Row
        {
            public int PoolIndex;
            public int DataIndex = -1;
            public uint Id;
            public UiTextButton Button;
            public Image Icon;
            public RectTransform SeasonCornerBadge, EquippedBadge;
            public TMP_Text Name, Rank, Kind, Mana, Target;
            public UnityEngine.Transform SelectedMark;
        }
        private readonly RectTransform _root, _studyRoot, _content, _descriptionContent, _seasonFreeBadge;
        private readonly ScrollRect _scroll, _descriptionScroll;
        private readonly VirtualFixedList<Row> _listVirtual;
        private readonly TMP_Text _title, _classLabel, _classInfo, _empty, _description, _condition,
            _balance, _cost, _status, _selectedName;
        private readonly Image _selectedIcon;
        private readonly UiTextButton _upgrade, _upgradeTen, _refresh, _skillVfxBtn, _allocationNavigation, _skillTab, _loadoutTab;
        private readonly SkillLoadoutSubPanel _loadoutPanel;
        private bool _loadoutMode;
        private bool _closeOnLeft;
        private readonly bool _canNavigate;
        private readonly UiTextButton[] _filters = new UiTextButton[6];
        private readonly UiTextButton[] _classes = new UiTextButton[4];
        private readonly List<SkillEntryState> _visible = new();
        private static readonly Dictionary<string, Sprite> IconCache = new(StringComparer.Ordinal);
        private readonly Action _refreshAction;
        private readonly Action<uint, uint, uint> _upgradeAction;
        private readonly Action<uint> _openSupportDetail;
        private bool _battleLocked;
        private SkillBookViewState _state;
        private bool _hadContext, _lastIsPet;
        private ulong _lastPetId;
        private uint _lastClassId;
        private uint _selectedId;
        private int _filter;
        private static readonly UiLocalizationCache<string[]> __FilterNamesLocCache = new UiLocalizationCache<string[]>(() => new string[] { UiText.Get(UiTextIds.UI_BATTLE_0091), UiText.Get(UiTextIds.UI_SKILLS_0350), UiText.Get(UiTextIds.UI_SKILLS_0351), UiText.Get(UiTextIds.UI_BATTLE_0176), UiText.Get(UiTextIds.GAME_BATTLE_0167), UiText.Get(UiTextIds.UI_SKILLS_0352) });
        private static string[] FilterNames => __FilterNamesLocCache.Value;
        private const float ListHeight = 573.125f, RowHeight = 66.390625f, RowStep = 72.390625f;
        public bool IsVisible => _root.gameObject.activeSelf;

        public SkillPanel(SkillUiRoot owner, UnityEngine.Transform parent) : this(parent,
            owner.RequestRefresh, owner.RequestUpgrade, owner.SelectPreviewClass, owner.HidePanel,
            allocation =>
            {
                owner.HidePanel();
                if (owner.Context.IsPet) Pet.PetUiRoot.Instance?.OpenPanel(allocation);
                else AttributeUiRoot.Instance?.OpenPanel(allocation);
            }, id =>
            {
                AttributeUiRoot.EnsureSpawned();
                AttributeUiRoot.Instance?.OpenSkillDetails(id);
            }, () => owner.Source as ISkillLoadoutSource) { }

        /// <summary>无单例构造供离线预览使用；回调与生产网络完全分离。</summary>
        public SkillPanel(UnityEngine.Transform parent, Action refresh, Action<uint, uint, uint> upgrade,
            Action<uint> previewClass = null, Action close = null, Action<bool> navigate = null,
            Action<uint> openSupportDetail = null, Func<ISkillLoadoutSource> getLoadoutSource = null)
        {
            _refreshAction = refresh;
            _upgradeAction = upgrade;
            _openSupportDetail = openSupportDetail;
            _canNavigate = navigate != null;
            _fidelityCanPreviewClasses = previewClass != null;
            var frame = BattleUiWidgets.CreatePanel("CharacterSkillWindow", parent,
                CharacterAttributeVisuals.WindowX, CharacterAttributeVisuals.WindowY,
                CharacterAttributeVisuals.WindowW, CharacterAttributeVisuals.WindowH, Color.white);
            CharacterAttributeVisuals.Skin(frame, "window_frame");
            _root = frame.rectTransform;
            _root.gameObject.AddComponent<MmorpgClient.World.Tianyong.GameplayInputBlocker>();
            Tweening.UiInteractiveFeedback.AttachPopupReveal(_root);
            CharacterAttributeVisuals.Panel("TitlePlate", _root, 598f, -64f, 820f, 138f, "title_plate");
            _title = Text("Title", _root, 678f, -22f, 660f, 65f, UiText.Get(UiTextIds.GAME_SKILLS_0054), 44f,
                QdaoRefreshArt.Ivory, TextAlignmentOptions.Center);
            var closeButton = CharacterAttributeVisuals.Button("Close", _root, 1980f, -24f, 88f, 88f, UiText.Get(UiTextIds.COMMON_CLOSE));
            CharacterAttributeVisuals.Skin(closeButton.Plate, "close_button");
            closeButton.Label.gameObject.SetActive(false);
            closeButton.Button.onClick.AddListener(() => { Hide(); close?.Invoke(); });
            CharacterAttributeVisuals.Panel("CloseTassel", _root, 2052f, 24f, 32f, 80f, "close_tassel");
            _studyRoot = QdaoUguiFactory.CreateRect("SkillStudyContent", _root, 0, 0, 1660, 940);

            _classLabel = Text("Class", _studyRoot, 105f, 68f, 1740f, 50f, UiText.Get(UiTextIds.UI_SKILLS_0353), 32f);
            _classInfo = Text("ClassInfo", _studyRoot, 105f, 125f, 810f, 50f, string.Empty, 27f);
            string[] classNames = { UiText.Get(UiTextIds.GAME_BATTLE_0131), UiText.Get(UiTextIds.GAME_BATTLE_0132), UiText.Get(UiTextIds.GAME_BATTLE_0133), UiText.Get(UiTextIds.GAME_BATTLE_0134) };
            for (int i = 0; i < _classes.Length; i++)
            {
                uint classId = (uint)i + 1;
                var button = CharacterAttributeVisuals.Button("PreviewClass" + classId, _studyRoot,
                    105f + i * 168f, 124f, 154f, 54f, classNames[i], false, 28f);
                button.Button.onClick.AddListener(() => previewClass?.Invoke(classId));
                button.SetInteractable(previewClass != null);
                _classes[i] = button;
            }
            for (int i = 0; i < _filters.Length; i++)
            {
                int captured = i;
                _filters[i] = CharacterAttributeVisuals.Button("Filter" + i, _studyRoot,
                    985f + i * 184f, 120f, 172f, 60f, FilterNames[i], i == 0, 29f);
                _filters[i].Button.onClick.AddListener(() =>
                {
                    _filter = captured;
                    _listVirtual?.SetVerticalNormalizedPosition(1f);
                    Rebuild();
                });
            }
            Text("NameHeader", _studyRoot, 238f, 183f, 400f, 42f, UiText.Get(UiTextIds.UI_SKILLS_0354), 27f);
            Text("RankHeader", _studyRoot, 693f, 183f, 180f, 42f, UiText.Get(UiTextIds.UI_GUILD_0231), 27f);
            Text("KindHeader", _studyRoot, 938f, 183f, 180f, 42f, UiText.Get(UiTextIds.UI_SKILLS_0355), 27f);
            Text("ManaHeader", _studyRoot, 1198f, 183f, 360f, 42f, UiText.Get(UiTextIds.UI_SKILLS_0356), 27f);
            Text("TargetHeader", _studyRoot, 1663f, 183f, 230f, 42f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0130), 27f);

            var viewport = QdaoUguiFactory.CreateRect("SkillListViewport", _studyRoot, 100f, 228f, 1800f, ListHeight);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.001f);
            hit.raycastTarget = true;
            _content = QdaoUguiFactory.CreateRect("SkillListContent", viewport, 0f, 0f, 1800f, ListHeight);
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 38f;
            AddScrollbar(_studyRoot, _scroll, "SkillListScrollbar", 1907f, 228f, ListHeight);
            _listVirtual = new VirtualFixedList<Row>(
                _scroll, _content,
                itemHeight: RowHeight, spacing: RowStep - RowHeight, topPadding: 0f, bottomPadding: 0f,
                rowX: 0f, contentWidth: 957f, minViewportHeight: ListHeight,
                createSlot: CreateRowSlot,
                bindSlot: BindRowSlot,
                recycleSlot: RecycleRowSlot,
                getSlotRect: row => row.Button.Rect);
            _empty = Text("Empty", viewport, 110f, 132f, 1580f, 126f,
                UiText.Get(UiTextIds.UI_SKILLS_0353), 31f, QdaoRefreshArt.Ink, TextAlignmentOptions.Center);
            _empty.textWrappingMode = TextWrappingModes.Normal;

            _selectedIcon = QdaoUguiFactory.CreateImage("SelectedIcon", _studyRoot, 105f, 687f, 112f, 112f, null);
            _selectedIcon.preserveAspect = true;
            var supportDetails = _selectedIcon.gameObject.AddComponent<Button>();
            supportDetails.targetGraphic = _selectedIcon;
            _selectedIcon.raycastTarget = true;
            supportDetails.onClick.AddListener(() =>
            {
                if (_state?.Context?.IsPet == false && (_selectedId == CharacterSupportModel.HealingSkillId ||
                    _selectedId == CharacterSupportModel.ShieldSkillId)) _openSupportDetail?.Invoke(_selectedId);
            });
            _selectedName = Text("SelectedName", _studyRoot, 242f, 678f, 442f, 50f, UiText.Get(UiTextIds.UI_SKILLS_0357), 32f);
            _condition = Text("Condition", _studyRoot, 242f, 731f, 450f, 76f, string.Empty, 25f);
            _condition.textWrappingMode = TextWrappingModes.Normal;
            var detailViewport = QdaoUguiFactory.CreateRect("DescriptionViewport", _studyRoot, 720f, 678f, 1160f, 126f);
            detailViewport.gameObject.AddComponent<RectMask2D>();
            var detailHit = detailViewport.gameObject.AddComponent<Image>();
            detailHit.color = new Color(1f, 1f, 1f, .001f);
            _descriptionContent = QdaoUguiFactory.CreateRect("DescriptionContent", detailViewport, 0f, 0f, 1150f, 126f);
            _description = Text("Description", _descriptionContent, 0f, 0f, 1140f, 126f, string.Empty, 28f);
            _description.textWrappingMode = TextWrappingModes.Normal;
            _description.overflowMode = TextOverflowModes.Overflow;
            _description.alignment = TextAlignmentOptions.TopLeft;
            _descriptionScroll = detailViewport.gameObject.AddComponent<ScrollRect>();
            _descriptionScroll.viewport = detailViewport;
            _descriptionScroll.content = _descriptionContent;
            _descriptionScroll.horizontal = false;
            _descriptionScroll.movementType = ScrollRect.MovementType.Clamped;
            _descriptionScroll.scrollSensitivity = 30f;
            AddScrollbar(_studyRoot, _descriptionScroll, "DescriptionScrollbar", 1890f, 678f, 126f);

            _status = Text("Status", _root, 105f, 810f, 1790f, 34f, string.Empty, 24f);
            _balance = Text("Balance", _studyRoot, 105f, 852f, 520f, 46f, UiText.Get(UiTextIds.UI_SKILLS_0358), 27f);
            _cost = Text("Cost", _studyRoot, 620f, 852f, 460f, 46f, UiText.Get(UiTextIds.UI_SKILLS_0359), 26f);
            _refresh = CharacterAttributeVisuals.Button("Refresh", _root, 1080f, 846f, 220f, 65f, UiText.Get(UiTextIds.UI_BATTLE_0456));
            _refresh.Button.onClick.AddListener(() => _refreshAction?.Invoke());
            _skillVfxBtn = CharacterAttributeVisuals.Button("SkillVfx", _studyRoot, 1365f, 879f, 134f, 39f, UiText.Get(UiTextIds.UI_GAMEPLAY_0084), false, 16f);
            _skillVfxBtn.Button.onClick.AddListener(() =>
            {
                if (_selectedId == 0u || _state?.Context?.IsPet == true) return;
                Hide();
                MmorpgClient.UI.Ugui.Gameplay.AppearanceUiRoot.Instance?.OpenSkillEffectCosmetics(_selectedId);
            });
            _skillVfxBtn.SetVisible(false);
            _upgrade = CharacterAttributeVisuals.Button("Upgrade", _studyRoot, 1320f, 846f, 260f, 65f, UiText.Get(UiTextIds.UI_SKILLS_0360), true);
            _upgrade.Button.onClick.AddListener(() => SubmitUpgrade(1));
            _upgradeTen = CharacterAttributeVisuals.Button("UpgradeTen", _studyRoot, 1600f, 846f, 290f, 65f, UiText.Get(UiTextIds.UI_SKILLS_0361), true);
            _upgradeTen.Button.onClick.AddListener(() => SubmitUpgrade(10));
            _seasonFreeBadge = SeasonV1UiArt.CreateBadgePill(_studyRoot, "SeasonFreeDetailBadge",
                1320f, 852f, 240f, 52f, "season_badge_free", UiText.Get(UiTextIds.UI_CORELOOP_0279), 22f,
                QdaoUguiTheme.Html("#285D4D"), SeasonV1UiArt.BadgeIvoryText);
            _seasonFreeBadge.gameObject.SetActive(false);
            var attribute = CharacterAttributeVisuals.SideTab("AttributeTab", _root, 116f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0024), false);
            attribute.Button.onClick.AddListener(() => navigate?.Invoke(false));
            attribute.SetInteractable(navigate != null);
            var allocation = _allocationNavigation = CharacterAttributeVisuals.SideTab("AllocationTab", _root, 302f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0025), false);
            allocation.Button.onClick.AddListener(() => navigate?.Invoke(true));
            allocation.SetInteractable(navigate != null);
            _skillTab = CharacterAttributeVisuals.SideTab("SkillTab", _root, 488f, UiText.Get(UiTextIds.UI_ATTRIBUTE_0026), true);
            _skillTab.Button.onClick.AddListener(() => { if (_loadoutMode) SetLoadoutMode(false); });
            _skillTab.SetInteractable(false);
            _loadoutTab = CharacterAttributeVisuals.Button("LoadoutTab", _root, 1170f, 25f, 126f, 40f, UiText.Get(UiTextIds.UI_SKILLS_0362), false, 18f);
            _loadoutTab.Button.onClick.AddListener(() => SetLoadoutMode(true));
            _loadoutPanel = new SkillLoadoutSubPanel(_root, getLoadoutSource);
            Hide();
            Apply(null);
        }

        public void Show() => _root.gameObject.SetActive(true);
        public void Hide()
        {
            _loadoutMode = false;
            _studyRoot.gameObject.SetActive(true);
            _loadoutPanel?.Hide();
            _root.gameObject.SetActive(false);
        }
        private bool HasLoadout => _state?.Context?.IsPet == false && _state.Snapshot?.Loadout != null;

        public void SetLoadoutMode(bool enabled)
        {
            bool showLoadout = enabled && HasLoadout;
            if (_loadoutMode == showLoadout) return;
            _loadoutMode = showLoadout;
            Rebuild();
        }

        internal void SetCloseOnLeft(bool enabled)
        {
            if (_closeOnLeft == enabled) return;
            _closeOnLeft = enabled;
            PlaceClose();
        }

        public void SetBattleLocked(bool locked)
        {
            if (_battleLocked == locked) return;
            _battleLocked = locked;
            _allocationNavigation.SetInteractable(!locked && _canNavigate);
            Rebuild();
        }
        public void Apply(SkillBookViewState state)
        {
            // 缓存身份值而非旧对象引用，兼容适配器复用展示对象的情况。
            var context = state?.Context;
            uint classId = state?.Snapshot?.ClassId ?? 0;
            ulong petId = context?.IsPet == true ? context.PetId : 0;
            bool changedContext = !_hadContext || context == null || _lastIsPet != context.IsPet ||
                _lastPetId != petId || _lastClassId != classId;
            _hadContext = context != null;
            _lastIsPet = context?.IsPet == true;
            _lastPetId = petId;
            _lastClassId = classId;
            _state = state;
            if (changedContext)
            {
                _selectedId = 0;
                _filter = 0;
                _loadoutMode = false;
                _loadoutPanel.Reset();
                _listVirtual?.SetVerticalNormalizedPosition(1f);
                _descriptionScroll.verticalNormalizedPosition = 1f;
            }
            Rebuild();
        }
        public void SetStatus(string message, bool error = false)
        {
            _status.text = message ?? string.Empty;
            _status.color = error ? AttributeUiStyle.WarnText : QdaoRefreshArt.Ink;
        }
        public static bool CanUpgrade(SkillBookViewState state, SkillEntryState entry) =>
            SkillBookViewState.CanUpgrade(state, entry);

        private void SubmitUpgrade(uint count)
        {
            if (_battleLocked) return;
            var entry = _state?.Snapshot?.Find(_selectedId);
            if (CanUpgrade(_state, entry)) _upgradeAction?.Invoke(entry.Id, entry.Rank, count);
        }
        private Row CreateRowSlot(RectTransform parent, int poolIndex)
        {
            var row = new Row { PoolIndex = poolIndex };
            row.Button = CharacterAttributeVisuals.Button("SkillRow_Pool" + poolIndex, parent,
                0f, 0f, 957f, RowHeight, string.Empty);
            row.Button.Label.gameObject.SetActive(false);
            row.Icon = QdaoUguiFactory.CreateImage("Icon", row.Button.Rect, 8f, 4f, 50f, 50f, null);
            row.Icon.preserveAspect = true;
            row.SeasonCornerBadge = SeasonV1UiArt.CreateSeasonCornerBadge(row.Icon.transform, "SeasonCornerBadge", 28f, 0f, 22f);
            row.SeasonCornerBadge.gameObject.SetActive(false);
            var equippedBadge = CharacterAttributeVisuals.Panel("EquippedBadge", row.Button.Rect, 658f, 16f, 78f, 28f, "stat_field");
            row.EquippedBadge = equippedBadge.rectTransform;
            Text("EquippedLabel", equippedBadge.transform, 0, 0, 78, 28, UiText.Get(UiTextIds.UI_SKILLS_0307), 15,
                QdaoUguiTheme.Html("#205B46"), TextAlignmentOptions.Center).raycastTarget = false;
            row.Name = Text("Name", row.Button.Rect, 73f, 2f, 544f, 36f, string.Empty, 23f);
            row.Rank = Text("Rank", row.Button.Rect, 759f, 21f, 63f, 26f, string.Empty, 13f);
            row.Kind = Text("Kind", row.Button.Rect, 73f, 36f, 612f, 26f, string.Empty, 11f);
            row.Mana = Text("Mana", row.Button.Rect, 834f, 10f, 111f, 25f, string.Empty, 13f);
            row.Target = Text("Target", row.Button.Rect, 834f, 35f, 111f, 23f, string.Empty, 11f);
            row.Mana.alignment = row.Target.alignment = TextAlignmentOptions.MidlineRight;
            row.Button.Button.onClick.AddListener(() =>
            {
                if (row.Id == 0u) return;
                _selectedId = row.Id;
                _descriptionScroll.verticalNormalizedPosition = 1f;
                Rebuild();
            });
            // 键盘焦点移到列表外的行时，把对应行滚入可视区域。
            var focus = row.Button.Rect.gameObject.AddComponent<SkillRowFocusRelay>();
            focus.Selected = () =>
            {
                if (row.DataIndex >= 0) _listVirtual?.EnsureIndexVisible(row.DataIndex);
            };
            return row;
        }

        private void BindRowSlot(Row row, int index)
        {
            if (row == null || index < 0 || index >= _visible.Count) return;
            bool readOnly = _state == null || _state.IsReadOnly;
            bool pet = _state?.Context?.IsPet == true;
            var entry = _visible[index];
            var definition = entry.Definition;
            row.DataIndex = index;
            row.Id = entry.Id;
            row.Button.Rect.name = "SkillRow" + index + "Plate";
            row.Button.SetVisible(true);

            row.Icon.sprite = LoadIcon(definition);
            row.Icon.enabled = row.Icon.sprite != null;
            row.Icon.color = !readOnly && entry.Rank == 0 ? new Color(.72f, .72f, .72f, 1f) : Color.white;
            if (row.SeasonCornerBadge != null) row.SeasonCornerBadge.gameObject.SetActive(entry.IsSeasonal);
            row.EquippedBadge.gameObject.SetActive(ShowEquipped(entry, pet));

            row.Name.text = definition.name;
            row.Rank.text = readOnly ? UiText.Get(UiTextIds.GAME_FESTIVALBEAST_0054) : entry.Rank == 0 ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0091) :
                definition.maxRank > 0 ? $"{Math.Min(entry.Rank, definition.maxRank)}/{definition.maxRank}" : entry.Rank.ToString(); // 存储重数可能高于本版本上限(回滚窗口),按上限显示,与服务端「按本版本上限生效」一致;修习请求仍带存储重数
            row.Kind.text = FormatRowMeta(entry, definition);
            row.Mana.text = definition.IsPassive ? UiText.Get(UiTextIds.UI_PET_0167) :
                UiText.Format(UiTextIds.UI_SKILLS_0364, definition.manaPercent * 100);
            row.Target.text = definition.TargetLabel +
                (definition.IsPassive || definition.targetTeam == "self" || definition.maxTargets == 0 ? string.Empty : " " + definition.maxTargets);

            ApplyFidelityRowStyle(row, entry.Id == _selectedId);
        }

        private static void RecycleRowSlot(Row row)
        {
            if (row == null) return;
            row.DataIndex = -1;
            row.Id = 0u;
            if (row.Button != null)
            {
                row.Button.Rect.name = "SkillRow_Pool" + row.PoolIndex + "Plate";
                row.Button.SetVisible(false);
            }
        }
        private bool MatchesFilter(SkillEntryState entry) => _filter switch
        {
            1 => !entry.Definition.IsPassive,
            2 => entry.Definition.IsPassive,
            3 => entry.Definition.IsObstacle,
            4 => entry.Definition.IsSupport,
            5 => entry.IsSeasonal,
            _ => true,
        };
        private void Rebuild()
        {
            var snapshot = _state?.Snapshot;
            bool readOnly = _state == null || _state.IsReadOnly;
            bool pet = _state?.Context?.IsPet == true;
            if (!HasLoadout) _loadoutMode = false;
            _studyRoot.gameObject.SetActive(!_loadoutMode);
            _skillTab.SetText(HasLoadout ? UiText.Get(UiTextIds.UI_SKILLS_0363) : UiText.Get(UiTextIds.GAME_SKILLS_0088));
            _skillTab.SetInteractable(HasLoadout);
            _loadoutTab.SetVisible(HasLoadout);
            _loadoutTab.SetInteractable(HasLoadout);
            bool hasObstacle = snapshot?.Entries.Exists(entry => entry?.Definition?.IsObstacle == true) == true;
            bool hasSupport = snapshot?.Entries.Exists(entry => entry?.Definition?.IsSupport == true) == true;
            bool hasSeasonal = !pet && snapshot?.Entries.Exists(entry => entry != null && entry.IsSeasonal) == true;
            if ((_filter == 3 && !hasObstacle) || (_filter == 4 && !hasSupport) || (_filter == 5 && !hasSeasonal)) _filter = 0;
            int visibleFilter = 0;
            for (int i = 0; i < _filters.Length; i++)
            {
                bool visible = i < 3 || (i == 3 ? hasObstacle : i == 4 ? hasSupport : hasSeasonal);
                _filters[i].SetVisible(visible);
                if (visible) _filters[i].Rect.anchoredPosition = new Vector2(985f + visibleFilter++ * 160f, -120f);
                bool activeFilter = _filter == i;
                _filters[i].SetText((activeFilter ? "✓ " : string.Empty) + FilterNames[i]);
                CharacterAttributeVisuals.Skin(_filters[i].Plate, activeFilter ? "button_primary" : "button_secondary");
                _filters[i].Label.color = activeFilter ? QdaoRefreshArt.Ivory : QdaoRefreshArt.Ink;
            }
            _visible.Clear();
            if (snapshot != null)
                foreach (var entry in snapshot.Entries)
                    if (entry?.Definition != null && MatchesFilter(entry)) _visible.Add(entry);
            uint previousSelectedId = _selectedId;
            if (!_visible.Exists(entry => entry.Id == _selectedId))
                _selectedId = _visible.Count > 0 ? _visible[0].Id : 0;
            _empty.gameObject.SetActive(_visible.Count == 0);
            _empty.text = _state?.IsLoading == true ? UiText.Get(UiTextIds.UI_PET_0158) : pet && (readOnly || snapshot == null) ?
                UiText.Get(UiTextIds.UI_SKILLS_0365) : snapshot == null ?
                UiText.Get(UiTextIds.UI_SKILLS_0366) : snapshot.Entries.Count == 0 ?
                UiText.Get(UiTextIds.UI_SKILLS_0367) : UiText.Get(UiTextIds.UI_PET_0160);

            for (int i = 0; i < _classes.Length; i++)
            {
                _classes[i].SetVisible(readOnly && !pet);
                CharacterAttributeVisuals.Skin(_classes[i].Plate,
                    snapshot?.ClassId == i + 1 ? "button_primary" : "button_secondary");
                _classes[i].Label.color = snapshot?.ClassId == i + 1 ? QdaoRefreshArt.Ivory : QdaoRefreshArt.Ink;
            }
            _classInfo.gameObject.SetActive(!readOnly || pet);
            _classInfo.text = pet ? UiText.Get(UiTextIds.UI_SKILLS_0368) :
                snapshot == null ? UiText.Get(UiTextIds.UI_SKILLS_0369) : UiText.Format(UiTextIds.UI_SKILLS_0370,snapshot.PlayerLevel,snapshot.Entries.Count);
            _title.text = pet ? UiText.Get(UiTextIds.UI_SKILLS_0371) : UiText.Get(UiTextIds.GAME_SKILLS_0054);
            var selected = snapshot?.Find(_selectedId);
            var skill = selected?.Definition;
            string className = !string.IsNullOrEmpty(snapshot?.Title) ? snapshot.Title : pet ?
                _state.Context.DisplayName : skill?.className ?? UiText.Get(UiTextIds.UI_SKILLS_0372);
            _classLabel.text = readOnly ? UiText.Format(UiTextIds.UI_SKILLS_0373,className) : $"{className} · {(_battleLocked ? UiText.Get(UiTextIds.UI_SKILLS_0374) : UiText.Get(UiTextIds.UI_SKILLS_0363))}";
            _selectedIcon.sprite = skill == null ? null : LoadIcon(skill);
            _selectedIcon.enabled = _selectedIcon.sprite != null;
            _selectedName.text = skill?.name ?? UiText.Get(UiTextIds.UI_SKILLS_0357);
            _description.text = skill?.description ?? (pet ? UiText.Get(UiTextIds.UI_SKILLS_0375) : UiText.Get(UiTextIds.UI_SKILLS_0376));
            float descriptionHeight = Mathf.Max(126f, _description.GetPreferredValues(_description.text, 1140f, 0f).y + 4f);
            _description.rectTransform.sizeDelta = new Vector2(1140f, descriptionHeight);
            _descriptionContent.sizeDelta = new Vector2(1150f, descriptionHeight);
            if (_selectedId != previousSelectedId)
            {
                _descriptionContent.anchoredPosition = Vector2.zero;
                _descriptionScroll.velocity = Vector2.zero;
            }
            bool isSeasonalSelected = selected != null && selected.IsSeasonal;
            _condition.text = Condition(skill, selected, readOnly);
            _balance.text = readOnly || snapshot == null ? UiText.Get(UiTextIds.UI_SKILLS_0358) : UiText.Format(UiTextIds.UI_SKILLS_0377,snapshot.CurrencyBalance);
            _cost.text = isSeasonalSelected
                ? UiText.Get(UiTextIds.UI_SKILLS_0378)
                : readOnly || selected == null || selected.Rank >= selected.RankLimit
                    ? UiText.Get(UiTextIds.UI_SKILLS_0359)
                    : UiText.Format(UiTextIds.UI_SKILLS_0379,selected.NextRankCost);
            bool maxed = !readOnly && selected != null && skill?.maxRank > 0 && selected.Rank >= skill.maxRank;
            _upgrade.SetText(maxed ? UiText.Get(UiTextIds.GAME_CORELOOP_0271) : selected?.Rank > 0 ? UiText.Get(UiTextIds.UI_GUILD_0206) : UiText.Get(UiTextIds.UI_SKILLS_0360));
            bool canUpgrade = !isSeasonalSelected && !_battleLocked && CanUpgrade(_state, selected) && _upgradeAction != null;
            _upgrade.SetVisible(!isSeasonalSelected);
            _upgradeTen.SetVisible(!isSeasonalSelected);
            _upgrade.SetInteractable(canUpgrade);
            _upgradeTen.SetInteractable(canUpgrade);
            if (_seasonFreeBadge != null) _seasonFreeBadge.gameObject.SetActive(isSeasonalSelected);
            _refresh.SetInteractable(_refreshAction != null && _state?.IsLoading != true && _state?.IsBusy != true && !readOnly);
            bool showSkillVfx = !pet && !_loadoutMode && _selectedId != 0u && HasSkillVfxCosmetic(_selectedId);
            _skillVfxBtn.SetVisible(showSkillVfx);
            _skillVfxBtn.SetInteractable(showSkillVfx && !_battleLocked);
            if (!string.IsNullOrEmpty(_state?.Error)) SetStatus(_state.Error, true);
            else if (_state?.IsLoading == true) SetStatus(UiText.Get(UiTextIds.UI_PET_0158));
            else if (_state?.IsBusy == true) SetStatus(UiText.Get(UiTextIds.UI_SKILLS_0380));
            else if (readOnly) SetStatus(_state?.Message ?? UiText.Get(UiTextIds.UI_SKILLS_0381));
            else if (_state?.IsConnected != true) SetStatus(UiText.Get(UiTextIds.UI_SKILLS_0382), true);
            else if (_battleLocked) SetStatus(UiText.Get(UiTextIds.GAME_SKILLS_0008));
            else SetStatus(_state?.Message ?? string.Empty);
            ApplyFidelityLayout();
            _listVirtual?.Refresh(_visible.Count, rebindVisible: true);
            _loadoutPanel.Apply(_state, _battleLocked, _loadoutMode);
        }
        private static bool ShowEquipped(SkillEntryState entry, bool pet) =>
            !pet && entry.Equipped && SkillLoadoutDraft.IsConfigurable(entry.Definition);

        private static string FormatRowMeta(SkillEntryState entry, SkillDefinition def)
        {
            string meta = entry.IsSeasonal ? UiText.Get(UiTextIds.UI_SKILLS_0383) + def.KindLabel : def.KindLabel;
            if (!string.IsNullOrEmpty(def.SecondaryTargetLabel)) meta += " · " + def.SecondaryTargetLabel;
            if (def.exclusiveGroup > 0) meta += UiText.Get(UiTextIds.UI_SKILLS_0302);
            return meta;
        }
        private string Condition(SkillDefinition skill, SkillEntryState entry, bool readOnly)
        {
            if (skill == null) return string.Empty;
            if (entry != null && entry.IsSeasonal)
                return UiText.Get(UiTextIds.GAME_SKILLS_0084);
            if (readOnly) return UiText.Get(UiTextIds.UI_SKILLS_0384);
            if (!string.IsNullOrEmpty(entry.LockedReason)) return entry.LockedReason;
            if (skill.maxRank > 0 && entry.Rank >= skill.maxRank) return UiText.Get(UiTextIds.UI_SKILLS_0385);
            if (entry.Rank >= entry.RankLimit) return UiText.Get(UiTextIds.UI_PET_0170);
            if (entry.NextRankCost > _state.Snapshot.CurrencyBalance) return UiText.Get(UiTextIds.UI_SKILLS_0386);
            return UiText.Format(UiTextIds.UI_SKILLS_0387,skill.unlockLevel,entry.RankLimit);
        }
        private static void AddScrollbar(UnityEngine.Transform parent, ScrollRect scroll, string name,
            float x, float y, float height)
        {
            var track = QdaoUguiFactory.CreateImage(name, parent, x, y, 14f, height, null, true);
            track.color = new Color(.49f, .39f, .22f, .12f);
            var handle = QdaoUguiFactory.CreateImage("Handle", track.transform, 0f, 0f, 14f, height, null, true);
            // Scrollbar 会按可见比例驱动锚点，不能再叠加固定尺寸，否则滑块会超出轨道。
            handle.rectTransform.anchorMin = Vector2.zero;
            handle.rectTransform.anchorMax = Vector2.one;
            handle.rectTransform.offsetMin = Vector2.zero;
            handle.rectTransform.offsetMax = Vector2.zero;
            handle.color = new Color(.32f, .59f, .49f, .8f);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }
        private static TMP_Text Text(string name, UnityEngine.Transform parent, float x, float y,
            float width, float height, string value, float size, Color? color = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var text = QdaoUguiFactory.CreateText(name, parent, x, y, width, height, value,
                size, color ?? QdaoRefreshArt.Ink, alignment);
            text.richText = false;
            return text;
        }
        private static bool HasSkillVfxCosmetic(uint skillTableId)
        {
            if (skillTableId == 0u) return false;
            var all = MmorpgClient.Table.SkillVfxCosmeticTableManager.Instance.FindAll();
            if (all == null) return false;
            for (int i = 0; i < all.Count; i++)
            {
                var row = all[i];
                if (row != null && row.Enabled != 0u && row.SkillTableId == skillTableId) return true;
            }
            return false;
        }

        private static Sprite LoadIcon(SkillDefinition definition)
        {
            string key = !string.IsNullOrEmpty(definition.IconResource) ? definition.IconResource : ("#id:" + definition.id);
            if (IconCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var sprite = (string.IsNullOrEmpty(definition.IconResource) ? null : Resources.Load<Sprite>(definition.IconResource)) ??
                SeasonEconomyUiArt.LoadGrowthSkillIcon(definition.id) ??
                QdaoUguiTheme.LoadSprite("UI/Ugui/GameplayV1/icon_scroll");
            if (sprite != null) IconCache[key] = sprite;
            return sprite;
        }
    }
}

