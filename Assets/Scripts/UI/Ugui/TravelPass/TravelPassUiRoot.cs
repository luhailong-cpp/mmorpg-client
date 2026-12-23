using MmorpgClient.Game;
using MmorpgClient.Game.TravelPass;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Jubaozhai;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.TravelPass
{
    /// <summary>
    /// 青云游历手记城内独立 UI 宿主（不额外侵占主城 HUD 按钮，统一由既有「活动」UI 卡片进入）。
    /// </summary>
    public sealed class TravelPassUiRoot : MonoBehaviour
    {
        public static TravelPassUiRoot Instance { get; private set; }

        public const int CanvasSortingOrder = 186;

        private GameClient _game;
        private TravelPassClient _client;
        private TravelPassWindow _window;
        private bool _available;
        private bool _giftAvailable;

        public TravelPassWindow Window => _window;
        public TravelPassClient Client => _client;
        public bool IsPanelVisible => _window != null && _window.IsVisible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();

        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var go = new GameObject("[TravelPassUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<TravelPassUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);

            var canvasObject = QdaoMaster1to1.CreateWindowCanvas(transform, "TravelPassCanvas", CanvasSortingOrder);
            _window = new TravelPassWindow(canvasObject.transform, OpenRechargeMall);
        }

        private void Update()
        {
            if (_window == null) { Unbind(); return; }
            Bind(AppBootstrap.Instance?.GameClient);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer && (_client?.IsSupported ?? false);
            if (!_available && _window.IsVisible)
            {
                _window.Hide();
                return;
            }
            // 赠礼按钮看角色形象快照（本区开不开放），它可能比手记的状态晚到：变了就重画。
            bool giftAvailable = AppearanceUiRoot.Instance?.CosmeticGiftAvailable ?? false;
            if (_window.IsVisible && giftAvailable != _giftAvailable)
            {
                _giftAvailable = giftAvailable;
                _window.Render();
            }
            if (!_window.IsVisible || CityPanelRegistry.IsTyping()) return;
            bool esc = false;
#if ENABLE_INPUT_SYSTEM
            esc = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            esc = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (esc) HidePanel();
        }

        private void OnDestroy()
        {
            CityPanelRegistry.Unregister(this);
            Unbind();
            _window?.Dispose();
            _window = null;
            if (Instance == this) Instance = null;
        }

        public void OpenWindow()
        {
            Bind(AppBootstrap.Instance?.GameClient);
            bool battleLayer = BattleUiRoot.Instance?.IsBattleLayerVisible ?? false;
            _available = _game != null && _game.InGame && _game.IsGateReady && !battleLayer && (_client?.IsSupported ?? false);
            if (!_available || _window == null) return;
            CityPanelRegistry.HideOthers(this);
            // 进场时那次形象快照没拉到的话在这里补拉，否则赠礼按钮一直不出现。
            var appearance = AppearanceUiRoot.Instance?.Client;
            if (appearance != null && appearance.Info == null) appearance.RequestInfo();
            _window.Show();
        }

        public void HidePanel() => _window?.Hide();

        private void OpenRechargeMall() => JubaozhaiUiRoot.Instance?.OpenOfficialMall();

        private void Bind(GameClient game)
        {
            if (_game == game) return;
            _game = game;
            _client = game?.TravelPass;
            _window?.Bind(_client);
        }

        private void Unbind()
        {
            _game = null;
            _client = null;
            _window?.Bind(null);
        }
    }
}
