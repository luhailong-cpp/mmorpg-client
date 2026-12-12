using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Skills
{
    /// <summary>技能表现层入口。业务自行绑定来源；未绑定时仅提供只读职业图鉴。</summary>
    public sealed class SkillUiRoot : MonoBehaviour
    {
        public static SkillUiRoot Instance { get; private set; }
        public ISkillBookSource Source { get; private set; }
        public MmorpgClient.Game.Skills.SkillCraftClient CraftSource { get; private set; }
        public SkillBookContext Context { get; private set; } = SkillBookContext.Character();
        public bool IsVisible => _panel?.IsVisible == true || _craftWindow?.IsVisible == true;
        private SkillPanel _panel;
        private SkillCraftWindow _craftWindow;
        private Canvas _canvas;
        private RectTransform _skillWindowRoot;
        private bool BattleReadOnly => MmorpgClient.Game.Battle.BattleClient.Instance?.HasActiveBattle == true ||
            Battle.BattleUiRoot.Instance?.IsBattleLayerVisible == true;
        private uint _previewClass = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();
        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var root = new GameObject("[SkillUi]");
            DontDestroyOnLoad(root);
            root.AddComponent<SkillUiRoot>();
        }
        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);
        }
        public static void Open()
        {
            EnsureSpawned();
            Instance.ShowContext(SkillBookContext.Character());
        }
        public static void OpenPet(ulong petId, string name)
        {
            EnsureSpawned();
            Instance.ShowContext(SkillBookContext.Pet(petId, name));
        }
        public static void OpenCrafting(uint scrollId = 0)
        {
            EnsureSpawned();
            Instance.ShowCraftWindow(SkillCraftPage.Scrolls, scrollId);
        }
        public static void OpenProxyStalls()
        {
            EnsureSpawned();
            Instance.ShowCraftWindow(SkillCraftPage.ProxyStalls, 0);
        }
        /// <summary>战斗列表仅取展示元数据；不据此判断技能归属或施放合法性。</summary>
        public static SkillDefinition FindPresentation(uint id)
        {
            var owned = Instance?.Source?.State?.Snapshot?.Find(id)?.Definition ??
                MmorpgClient.Game.Skills.SkillBookClient.Instance?.FindBattlePresentation(id);
            if (owned != null) return owned;
            // 战斗可能先于技能窗口打开：表只补展示，归属以 battle actor 的已学列表为准。
            var row = MmorpgClient.Table.SkillTableManager.Instance.FindById(id);
            if (row != null && !string.IsNullOrEmpty(row.Name))
                return new SkillDefinition { id = id, name = row.Name, classId = row.ClassId,
                    type = row.BattleModel == 1 ? (row.AbilityKind == 1 ? "active" : "passive") :
                        (string.IsNullOrEmpty(row.PassiveStat) ? "active" : "passive"),
                    actionTags = row.ActionTags, description = row.Description, maxRank = row.MaxRank,
                    targetTeam = MmorpgClient.Game.Skills.SkillBookMapper.TargetTeamName(row.TargetTeam),
                    allowDeadTarget = row.AllowDeadTarget != 0, maxTargets = row.MaxTargets,
                    manaPercent = row.ManaPercent, cooldownRounds = row.CooldownRounds,
                    abilityKind = row.AbilityKind, secondaryTargetPolicy = row.SecondaryTargetPolicy, exclusiveGroup = row.ExclusiveGroup,
                    iconResource = MmorpgClient.Game.Skills.SkillBookMapper.NormalizeIconKey(row.IconKey, id) };
            return SkillCatalog.Find(id);
        }
        private void ShowContext(SkillBookContext context)
        {
            CityPanelRegistry.HideOthers(this);
            _craftWindow?.Hide();
            Context = context;
            EnsurePanel();
            ApplySource();
            _panel.Show();
            ApplySkillSafeArea();
            RequestRefresh();
        }
        private void ShowCraftWindow(SkillCraftPage page, uint scrollId)
        {
            CityPanelRegistry.HideOthers(this);
            _panel?.Hide();
            EnsurePanel();
            _craftWindow.Bind(CraftSource ?? MmorpgClient.Game.Skills.SkillCraftClient.Instance);
            _craftWindow.Show(page, scrollId);
        }
        public void HidePanel() { _panel?.Hide(); _craftWindow?.Hide(); }
        public void BindCraft(MmorpgClient.Game.Skills.SkillCraftClient source)
        {
            CraftSource = source;
            _craftWindow?.Bind(source);
        }
        public void Bind(ISkillBookSource source)
        {
            if (ReferenceEquals(Source, source)) return;
            if (Source != null) Source.Changed -= ApplySource;
            Source = source;
            if (Source != null) Source.Changed += ApplySource;
            ApplySource();
            if (IsVisible) RequestRefresh();
        }
        public void Unbind(ISkillBookSource source)
        {
            if (!ReferenceEquals(Source, source)) return;
            Bind(null);
            HidePanel();
        }
        public void RequestRefresh()
        {
            if (Source == null) { ApplySource(); return; }
            var state = Source.State;
            if (state != null && Context.Matches(state.Context) && (state.IsBusy || state.IsLoading)) return;
            Source.Refresh(Context);
            ApplySource();
        }
        public void RequestUpgrade(uint id, uint expectedRank, uint count)
        {
            if (BattleReadOnly) return;
            var state = Source?.State;
            if (state == null || !Context.Matches(state.Context) || !state.IsConnected || state.IsReadOnly ||
                state.IsBusy || state.IsLoading || (count != 1 && count != 10)) return;
            var entry = state.Snapshot?.Find(id);
            if (entry == null || entry.Rank != expectedRank || !SkillPanel.CanUpgrade(state, entry)) return;
            Source.Upgrade(Context, id, expectedRank, count);
            ApplySource();
        }
        public void SelectPreviewClass(uint classId)
        {
            if (Source != null || Context.IsPet || classId < 1 || classId > 4) return;
            _previewClass = classId;
            ApplySource();
        }
        private void ApplySource()
        {
            if (_panel == null) return;
            RefreshBattleLock();
            if (Source == null)
            {
                var snapshot = new SkillBookSnapshot { ClassId = _previewClass };
                if (!Context.IsPet)
                    foreach (var definition in SkillCatalog.ForClass(_previewClass))
                        snapshot.Entries.Add(new SkillEntryState { Id = definition.id, Definition = definition });
                _panel.Apply(new SkillBookViewState { Context = Context, Snapshot = snapshot, IsReadOnly = true,
                    Message = Context.IsPet ? UiText.Get(UiTextIds.UI_SKILLS_0408) : UiText.Get(UiTextIds.UI_SKILLS_0381) });
                return;
            }
            var state = Source.State;
            // 不展示其他身份的快照，也不能把迟到回包变成永久 loading；刷新必须可用。
            _panel.Apply(state != null && Context.Matches(state.Context) ? state :
                new SkillBookViewState { Context = Context,
                    Error = UiText.Get(UiTextIds.UI_SKILLS_0409) });
        }
        private void EnsurePanel()
        {
            if (_panel != null) return;
            var canvasObject = new GameObject("[SkillUgui]", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = _canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 162;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _skillWindowRoot = QdaoUguiFactory.CreateCenteredRect("SkillWindowRoot", canvasObject.transform,
                QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            Viewport.UiViewportHost.Attach(canvasObject, _skillWindowRoot, Viewport.UiViewportLayoutKind.PortraitFitWrapper);
            _panel = new SkillPanel(this, _skillWindowRoot);
            _craftWindow = new SkillCraftWindow(canvasObject.transform);
            _craftWindow.RequestProxyEquipmentPolish += masterId =>
                Gameplay.GameplayUiRoot.Instance?.OpenEquipmentPolish(masterId);
            if (CraftSource != null) _craftWindow.Bind(CraftSource);
        }
        private void Update()
        {
            if (!IsVisible) return;
            var game = AppBootstrap.Instance?.GameClient;
            if (game != null && (!game.InGame || !game.IsGateReady)) { HidePanel(); return; }
            RefreshBattleLock();
            if (_panel?.IsVisible == true) ApplySkillSafeArea();
            if (CityPanelRegistry.IsTyping()) return;
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true) HidePanel();
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) HidePanel();
#endif
        }
        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            if (Source != null) Source.Changed -= ApplySource;
            Source = null;
            CraftSource = null;
            _craftWindow?.Dispose();
            _craftWindow = null;
            if (Instance == this) Instance = null;
        }

        private void RefreshBattleLock()
        {
            bool locked = BattleReadOnly;
            if (_canvas != null) _canvas.sortingOrder = Battle.BattleUiRoot.Instance?.IsBattleLayerVisible == true ? 210 : 162;
            _panel?.SetBattleLocked(locked);
        }

        private void ApplySkillSafeArea()
        {
            var pixels = _canvas.pixelRect;
            if (pixels.width <= 0 || pixels.height <= 0 || _canvas.scaleFactor <= 0) return;
            var screenSafe = Screen.safeArea;
            var safe = Rect.MinMaxRect(
                Mathf.Max(pixels.xMin, screenSafe.xMin), Mathf.Max(pixels.yMin, screenSafe.yMin),
                Mathf.Min(pixels.xMax, screenSafe.xMax), Mathf.Min(pixels.yMax, screenSafe.yMax));
            if (safe.width <= 0 || safe.height <= 0) safe = pixels;

            float unit = _canvas.scaleFactor;
            _skillWindowRoot.anchoredPosition = (safe.center - pixels.center) / unit;
            // Including the title plaque and the close tassel, the painted window
            // fits within 1660 x 1010, centered inside the existing design canvas.
            float scale = Mathf.Min(1, Mathf.Min(safe.width / (1660f * unit), safe.height / (1010f * unit)));
            _skillWindowRoot.localScale = new UnityEngine.Vector3(scale, scale, 1f);
#if UNITY_WEBGL && !UNITY_EDITOR
            _panel.SetCloseOnLeft(true);
#endif
        }
    }
}
