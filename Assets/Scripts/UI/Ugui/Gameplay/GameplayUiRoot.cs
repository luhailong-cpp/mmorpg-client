using MmorpgClient.Game.Attribute;
using MmorpgClient.Game.PlayerFeatures;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Pet;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>City entry points and lifecycle binding for player feature windows.</summary>
    public sealed class GameplayUiRoot : MonoBehaviour
    {
        public static GameplayUiRoot Instance { get; private set; }
        /// <summary>
        /// 强化 / 镶嵌面板的按钮逻辑。这里只负责它的生命周期:跟着 GameClient.Features 换绑、每帧 Tick、窗口关闭时关上;
        /// 面板本身(打开入口、画面、把按钮接到它的意图方法)见 Docs/EquipmentForgeUI-handoff-20261015.md。
        /// </summary>
        public EquipForgeUiState Forge => _forge;
        private readonly EquipForgeUiState _forge = new EquipForgeUiState();
        // 背包页状态行上此刻挂着的是强化结果(兜底提示)。
        private bool _forgeNoticeShown;
        private PlayerFeaturesClient _client;
        private GameplayWindow _window;
        private EquipmentWindow _equipmentWindow;
        private RectTransform _hud;
        private ulong _playerId;
        private bool _available;
        // 上一次通知时临时格是不是已满:由不满变满时飘字提示一次(服务端 bag-rule-policy-layering.md §6.6 (5))。
        private bool _temporaryFullNotified;
        private bool HasView => _window != null && _window.Root != null && _hud != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (Instance != null) return;
            var go = new GameObject("[PlayerFeaturesUi]");
            DontDestroyOnLoad(go); go.AddComponent<GameplayUiRoot>();
        }
        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);
            var canvasObject = new GameObject("PlayerFeaturesCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 180;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(2560, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var design = QdaoUguiFactory.CreateCenteredRect("DesignRoot", canvasObject.transform, 2560, 1080);
            Viewport.UiViewportHost.Attach(canvasObject, design, Viewport.UiViewportLayoutKind.PortraitFitWrapper);
            _hud = QdaoUguiFactory.CreateStretch("HudRoot", design, Vector4.zero);
            QdaoUguiFactory.ConfigureHudCanvas(_hud);
            string[] names = { UiText.Get(UiTextIds.GAME_TRIALJOURNAL_0088), UiText.Get(UiTextIds.UI_GAMEPLAY_0868), UiText.Get(UiTextIds.UI_GAMEPLAY_0869) };
            string[] icons = { "icon_bag", "icon_scroll", "icon_lantern" };
            for (int i = 0; i < 3; ++i)
            {
                var page = (GameplayPage)i;
                var b = GameplayUiArt.Button(_hud, names[i], BattleUiStyle.HudEntryX, BattleUiStyle.HudEntryY(i + 4),
                    BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, () => Toggle(page), true, fontSize: 32);
                GameplayUiArt.Art(b.transform, icons[i], 34, 12, 54, 54, true);
                var entryLabel = b.GetComponentInChildren<TMP_Text>().rectTransform;
                entryLabel.anchoredPosition = new Vector2(94, 0);
                entryLabel.sizeDelta = new Vector2(210, 80);
                var entryId = i == 0 ? WorldHudEntry.Bag : i == 1 ? WorldHudEntry.Missions : WorldHudEntry.Activities;
                WorldHudNavigation.Register(entryId, (RectTransform)b.transform, b, b.GetComponentInChildren<TMP_Text>());
            }
            var windowCanvas = QdaoMaster1to1.CreateWindowCanvas(transform, "PlayerFeaturesWindowCanvas", 180);
            _window = new GameplayWindow(windowCanvas.transform, _forge);
            _equipmentWindow = new EquipmentWindow(windowCanvas.transform);
            _window.EquipmentOverviewRequested += OpenEquipment;
            _window.BagRequested += type => _client?.RequestBag(type);
            _window.WarehouseExpandRequested += (expectedCap, price) => _client?.ExpandWarehouseCapacity(expectedCap, price);
            _window.SortRequested += () => _client?.SortBag();
            _window.EquipmentRequested += () => _client?.RequestEquipment();
            _window.TemporaryRequested += () => _client?.RequestTemporary();
            _window.TemporaryRetrieveRequested += id => _client?.RetrieveTemporaryItem(id);
            _window.TemporaryRetrieveAllRequested += () => _client?.RetrieveAllTemporaryItems();
            _window.EquipRequested += id => _client?.EquipItem(id);
            _window.UnequipRequested += id => _client?.UnequipItem(id);
            _window.AttributesRequested += () => AttributeUiRoot.Instance?.OpenPanel();
            _window.EquipmentShareRequested += item =>
            {
                if (!(Social.SocialUiRoot.Instance?.TryComposeEquipment(item) ?? false))
                {
                    _forgeNoticeShown = false; // 状态行换成了分享的提示,不再是强化结果
                    _window.SetEquipmentNotice(Social.SocialUiRoot.Instance?.State?.Status ?? UiText.Get(UiTextIds.UI_GAMEPLAY_0870));
                }
            };
            _window.MissionsRequested += () => _client?.RequestMissions();
            _window.ActivitiesRequested += () => _client?.RequestActivities();
            _window.MissionAcceptRequested += (scope, id) => _client?.AcceptMission(scope, id);
            _window.MissionClaimRequested += (scope, id) => _client?.ClaimMissionReward(scope, id);
            _window.TrackingChanged += mission => { if (mission != null) _client?.MissionTracking.Track(mission); };
            _window.ActivityRewardClaimRequested += (ruleId, periodId, thresholdId, revision) =>
                _client?.ClaimActivityVitalityReward(ruleId, periodId, thresholdId, revision);
            _window.FestivalBeastRequested += () =>
            {
                HidePanel();
                FestivalBeast.FestivalBeastUiRoot.EnsureSpawned();
                FestivalBeast.FestivalBeastUiRoot.Instance?.OpenMainWindow();
            };
            _window.TravelPassRequested += () =>
            {
                HidePanel();
                TravelPass.TravelPassUiRoot.EnsureSpawned();
                TravelPass.TravelPassUiRoot.Instance?.OpenWindow();
            };
            _window.AppearanceShowcaseRequested += () =>
            {
                HidePanel();
                AppearanceUiRoot.Instance?.ShowPanel();
            };
            _window.SpiritShopShowcaseRequested += () =>
            {
                HidePanel();
                SpiritShop.SpiritShopUiRoot.Instance?.ShowPanel();
            };
            // 面板长在背包窗口里:窗口关掉(含换角色 / 断线时的 ResetSession)它跟着关。
            _window.Closed += _forge.Close;
            // 强化结果的兜底提示(面板关了也照样来)。背包页正在屏幕上:写进它的状态行,下一次装备操作开始时由 Changed 收起;
            // 窗口关着或在别的页:状态行会在重开时被 Show 清掉,改用飘字。掷骰没过不是错误,不用错误色。
            _forge.Announced += notice =>
            {
                if (!HasView) return;
                if (_window.IsVisible && _window.Page == GameplayPage.Bag)
                {
                    _forgeNoticeShown = true;
                    _window.SetEquipmentNotice(notice.Text);
                }
                else BattleUiRoot.Instance?.ShowToast(notice.Text);
            };
            _hud.gameObject.SetActive(false);
        }
        private void Update()
        {
            // 退出/销毁时普通 C# 窗口与原生 UI 的生命周期不一定同步。
            if (!HasView) { UnbindClient(); return; }
            var game = AppBootstrap.Instance?.GameClient;
            bool sessionChanged = _client != game?.Features;
            if (sessionChanged)
            {
                if (_client != null) _client.OnChanged -= Changed;
                _window.ResetSession();
                _equipmentWindow?.Hide();
                _client = game?.Features;
                _window.SetMissionTracking(_client?.MissionTracking);
                if (_client != null) _client.OnChanged += Changed;
                _forge.Bind(_client);
            }
            bool inGame = game != null && game.InGame && game.IsGateReady;
            if (_playerId != (inGame ? game.PlayerId : 0))
            { _window.ResetSession(); _equipmentWindow?.Hide(); _playerId = inGame ? game.PlayerId : 0; sessionChanged = true; }
            _equipmentWindow?.Bind(_client, AttributeClient.Instance);
            if (sessionChanged) Changed();
            // 装备 tooltip 的等级要求标红用:属性面板拉到过才有等级,没有就是 0(不标红)。值没变时窗口不重画。
            _window.SetCharacterLevel(AttributeClient.Instance?.Panel?.Level ?? 0);
            bool wasAvailable = _available;
            _available = inGame && _client != null && !(BattleUiRoot.Instance?.IsBattleLayerVisible ?? false);
            _hud.gameObject.SetActive(_available);
            if (!_available) { HidePanel(); return; }
            // 进游戏、从战斗界面回到大世界时补拉一次临时格:放不进人物背包的战斗掉落会进临时格,满了要让玩家马上知道。
            if (!wasAvailable) _client.RequestTemporary();
            // 发包间隔按时间走完,数据层不为它发通知:面板开着时每帧看一眼,冷却结束才重画。
            _forge.Tick();
            _equipmentWindow?.Tick();
            // The equipment window owns Escape/Tab and modal focus while visible.
            if (_equipmentWindow?.IsVisible == true) return;
            // 子弹窗独占键盘；Esc 由弹窗自己的输入组件处理，避免同一按键把背包一起关掉。
            if (_window.EquipmentModalOwnsKeyboard) return;
            if (CityPanelRegistry.IsTyping()) return;
            if (!_window.IsVisible && MmorpgClient.World.Tianyong.GameplayInputGate.IsKeyboardBlocked) return;
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.escapeKey.wasPressedThisFrame) _window.Back();
            else if (keys.bKey.wasPressedThisFrame) Toggle(GameplayPage.Bag);
            else if (keys.jKey.wasPressedThisFrame) Toggle(GameplayPage.Missions);
            else if (keys.oKey.wasPressedThisFrame) Toggle(GameplayPage.Activities);
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) _window.Back();
            else if (Input.GetKeyDown(KeyCode.B)) Toggle(GameplayPage.Bag);
            else if (Input.GetKeyDown(KeyCode.J)) Toggle(GameplayPage.Missions);
            else if (Input.GetKeyDown(KeyCode.O)) Toggle(GameplayPage.Activities);
#endif
        }
        public void HidePanel() { if (_window?.Root != null) _window.Hide(); _equipmentWindow?.Hide(); }
        public void OpenBag() => Open(GameplayPage.Bag);
        public void OpenMissions() => Open(GameplayPage.Missions);

        public void OpenMission(uint scope, uint missionId)
        {
            if (!HasView || !_available || _client?.Missions == null) return;
            bool found = false;
            foreach (var mission in _client.Missions.Missions)
                if (mission.Scope == scope && mission.MissionId == missionId) { found = true; break; }
            if (!found) return;
            PrepareOpen();
            Changed();
            _window.ShowMission(scope, missionId);
        }
        public void OpenEquipment()
        {
            if (!HasView || !_available) return;
            PrepareOpen(); _window.Hide(); Changed();
            _equipmentWindow.Bind(_client, AttributeClient.Instance);
            _equipmentWindow.Show();
            AttributeClient.Instance?.RequestPanel();
        }
        public void OpenEquipmentPolish(ulong proxyMasterPlayerId = 0)
        {
            if (!HasView || !_available) return;
            PrepareOpen(); _window.Hide(); Changed();
            _equipmentWindow.Bind(_client, AttributeClient.Instance);
            _equipmentWindow.OpenPolishForItem(0, proxyMasterPlayerId);
            AttributeClient.Instance?.RequestPanel();
        }
        public void OpenEquipmentMaterials()
        {
            if (!HasView || !_available) return;
            PrepareOpen(); _window.Hide(); Changed();
            _equipmentWindow.Bind(_client, AttributeClient.Instance);
            _equipmentWindow.OpenMaterialRewardModal();
            AttributeClient.Instance?.RequestPanel();
        }
        public void OpenStarterWeaponCraft(uint preferredRecipeConfigId = 0u)
        {
            if (!HasView || !_available) return;
            PrepareOpen(); _window.Hide(); Changed();
            _equipmentWindow.Bind(_client, AttributeClient.Instance);
            _equipmentWindow.OpenStarterWeaponCraft(preferredRecipeConfigId);
            AttributeClient.Instance?.RequestPanel();
        }
        private void Toggle(GameplayPage page)
        { if (!HasView) return; if (_window.IsVisible && _window.Page == page) HidePanel(); else Open(page); }
        private void Open(GameplayPage page)
        {
            if (!HasView || !_available) return;
            PrepareOpen();
            _equipmentWindow?.Hide();
            Changed(); _window.Show(page);
            if (page == GameplayPage.Bag) AttributeClient.Instance?.RequestPanel();
        }
        private void PrepareOpen() => CityPanelRegistry.HideOthers(this);
        private void Changed()
        {
            if (!HasView) { UnbindClient(); return; }
            if (_client == null) return;
            // 状态行上的强化结果与数据层的 LastEnhanceOutcome 同生同灭:下一次装备操作一开始(或断线 / 换角色)就收起,
            // 免得一次失败的镶嵌之后状态行上还挂着上一次的「强化成功」。
            if (_forgeNoticeShown && !_client.LastEnhanceOutcome.HasValue)
            {
                _forgeNoticeShown = false;
                _window.SetEquipmentNotice(null);
            }
            _window.SetBagPage(_client.Bag, _client.BagLoading, _client.BagError, _client.BusySort,
                _client.Equipment, _client.EquipmentLoading, _client.EquipmentError, _client.BusyEquip);
            _window.SetTemporary(_client.Temporary, _client.TemporaryLoading, _client.TemporaryError, _client.BusyTemporary);
            // 临时格由不满变满:飘字提示一次(背包页状态行另有常驻提醒)。战斗界面开着时先不提示,回到大世界补拉之后再提示;
            // 快照作废(断线 / 换角色)或取回到不满之后从头算。
            if (!TemporaryBagModel.IsFull(_client.Temporary)) _temporaryFullNotified = false;
            else if (!_temporaryFullNotified && _available)
            {
                _temporaryFullNotified = true;
                BattleUiRoot.Instance?.ShowToast(TemporaryBagModel.FullToast);
            }
            _window.SetMissions(_client.Missions, _client.MissionsLoading, _client.MissionsError, _client.BusyMissionAction);
            _window.SetMissionTracking(_client.MissionTracking);
            _window.SetActivityContext(_client.SnapshotPlayerId);
            _window.SetActivities(_client.Activities, _client.ActivitiesLoading, _client.ActivitiesError,
                _client.BusyActivityReward, _client.ActivityRewardError);
        }
        private void UnbindClient()
        {
            if (_client != null)
            {
                _client.OnChanged -= Changed;
                _window?.SetMissionTracking(null);
            }
            _client = null;
            _playerId = 0;
            _available = _forgeNoticeShown = _temporaryFullNotified = false;
            _forge.Bind(null);
            _equipmentWindow?.Bind(null, null);
        }
        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            UnbindClient();
            _window?.Dispose(); _window = null;
            _equipmentWindow?.Dispose(); _equipmentWindow = null;
            _forge.Dispose();
            if (Instance == this) Instance = null;
        }
        private void OnDisable() { HidePanel(); UnbindClient(); }
    }
}
