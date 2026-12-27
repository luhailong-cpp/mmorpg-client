using MmorpgClient.Game.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using MmorpgClient.Localization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MmorpgClient.UI.Ugui.Attribute
{
    /// <summary>
    /// 属性 UI 层:平时 Canvas 160；战斗查看时 210，写入口锁定。
    ///
    /// 生命周期与绑定方式照 <see cref="BattleUiRoot"/>:`[RuntimeInitializeOnLoadMethod]`
    /// 自举单例 + `DontDestroyOnLoad`,每帧 `EnsureBound` 懒绑 <see cref="AttributeClient"/>
    /// (NET 路可能晚于 UI 路初始化)。
    /// </summary>
    public sealed class AttributeUiRoot : MonoBehaviour
    {
        public static AttributeUiRoot Instance { get; private set; }

        private AppBootstrap _app;
        private GameObject _canvasGo;
        private RectTransform _hudRoot;

        private AttributeClient _client;
        private MmorpgClient.Game.GameClient _boundGame;
        private bool _clientBound;
        private ulong _playerId;
        private bool _hadPanel;

        private UiTextButton _entryButton;
        private AttributePanel _panel;
        private CharacterSupportWindow _support;
        private TMP_Text _toastText;
        private Coroutine _toastCo;
        private bool _destroyed;
        private bool HasView => !_destroyed && _canvasGo != null && _hudRoot != null && _panel?.Root != null;

        /// <summary>供子面板取 AttributeClient(可能为 null:NET 路尚未初始化)。</summary>
        public AttributeClient Client => _client;
        internal MmorpgClient.UI.Ugui.Skills.ISkillBookSource SkillSource => _app?.GameClient?.Skills;
        internal MmorpgClient.Game.PlayerFeatures.PlayerFeaturesClient FeatureSource => _app?.GameClient?.Features;
        internal string RoleAppearanceId => _app?.GameClient?.InGame == true
            ? _app.GameClient.ResolveCharacterId(_app.GameClient.PlayerId) : null;
        public CharacterSupportWindow SupportWindow => _support;
        internal bool BattleReadOnly => _app?.GameClient?.Battle?.HasActiveBattle == true ||
            (BattleUiRoot.Instance?.IsBattleLayerVisible ?? false);
        internal SupportEffectSummary BattleSupportEffects
        {
            get
            {
                var game = _app?.GameClient;
                if (game?.Battle?.State == null || !game.InGame) return null;
                foreach (var actor in game.Battle.State.Actors)
                    if (actor.ActorId == game.PlayerId) return actor.SupportEffects;
                return null;
            }
        }

        // Identity is a read-only view of the current server-selected role, never preview data.
        internal string RoleName
        {
            get
            {
                var game = _app?.GameClient;
                return game != null && game.InGame && game.PlayerId != 0 ? game.ResolveRoleName(game.PlayerId) : null;
            }
        }
        internal uint RoleClassId
        {
            get
            {
                var game = _app?.GameClient;
                return game != null && game.InGame && game.PlayerId != 0 ? game.ResolveRoleClassId(game.PlayerId) : 0;
            }
        }


        /// <summary>
        /// 关掉属性窗。宝宝窗开的时候调:两个窗同位置同尺寸、Canvas 只差一层
        /// (属性 160 / 宝宝 161),不互斥的话后开的那个会把前一个整个盖住,
        /// 玩家以为自己关掉了、其实它还开着在下面吃点击。
        /// </summary>
        public void HidePanel() { HideLegacyPanel(); _support?.Hide(); }
        internal void HideLegacyPanel() { if (_panel?.Root != null) _panel.Hide(); }

        /// <summary>供装备详情跳回人物面板，沿用正式入口的可用状态和窗口互斥。</summary>
        public void OpenPanel()
        {
            EnsureBound();
            if (!HasView) return;
            RefreshEntryVisibility();
            if (_clientBound && _app?.GameClient != null && _app.GameClient.InGame &&
                _app.GameClient.IsGateReady)
            {
                _support?.ShowOverview();
                _client.RequestPanel();
            }
        }

        public void OpenPanel(bool allocation)
        {
            EnsureBound();
            if (!HasView) return;
            RefreshEntryVisibility();
            if (_clientBound && _app?.GameClient?.InGame == true && _app.GameClient.IsGateReady)
            {
                if (allocation && BattleReadOnly) { ShowToast(UiText.Get(UiTextIds.UI_ATTRIBUTE_0062), true); return; }
                if (allocation) { _support?.Hide(); _panel?.ShowSection(true); }
                else { _support?.ShowOverview(); _client.RequestPanel(); }
            }
        }

        public void OpenSkillDetails(uint skillId)
        {
            EnsureBound();
            if (!HasView || !_clientBound || _app?.GameClient?.InGame != true || !_app.GameClient.IsGateReady) return;
            RefreshEntryVisibility();
            _support?.ShowSkill(skillId);
            _client.RequestPanel();
        }

        // ── 生命周期 ────────────────────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn() => EnsureSpawned();

        public static void EnsureSpawned()
        {
            if (Instance != null) return;
            var go = new GameObject("[AttributeUi]");
            DontDestroyOnLoad(go);
            go.AddComponent<AttributeUiRoot>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            CityPanelRegistry.Register(this, HidePanel);
        }

        private void Update()
        {
            EnsureBound();
            if (!HasView) return;
            RefreshEntryVisibility();
            if (_panel?.IsVisible != true && _support?.IsVisible != true) return;
            if (_panel?.IsVisible == true) _panel.RefreshIdentity();
            _support?.RefreshState();
            if (CityPanelRegistry.IsTyping()) return;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) { if (_support?.IsVisible == true) _support.Back(); else _panel.Back(); }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) { if (_support?.IsVisible == true) _support.Back(); else _panel.Back(); }
#endif
        }

        private void OnDestroy()
        {
            _destroyed = true;
            CityPanelRegistry.Unregister(this);
            UnbindClient();
            if (Instance == this) Instance = null;
        }

        private void EnsureBound()
        {
            if (_destroyed) return;
            if (_app == null)
            {
                _app = FindAnyObjectByType<AppBootstrap>();
                if (_app == null) { UnbindClient(); return; }
            }
            if (_canvasGo == null)
            {
                // 已构建的原生视图被销毁后，不在退出回调中重新创建它。
                if (_panel != null) { UnbindClient(); return; }
                BuildCanvas();
            }
            if (!HasView) { UnbindClient(); return; }

            var game = _app.GameClient;
            if (game != _boundGame)
            {
                if (_boundGame != null) _boundGame.OnRoleRenameOutcome -= HandleRoleRenameOutcome;
                _boundGame = game;
                if (_boundGame != null) _boundGame.OnRoleRenameOutcome += HandleRoleRenameOutcome;
            }
            var current = game?.Attributes;
            ulong playerId = game != null && game.InGame && game.IsGateReady ? game.PlayerId : 0;
            if (_client != current || (_clientBound && _client == null))
            {
                UnbindClient();
                _client = current;
                _panel.ResetSession();
                _support?.ResetSession();
                _hadPanel = false;
            }
            if (_playerId != playerId || (_hadPanel && _client?.Panel == null))
            {
                _playerId = playerId;
                _panel.ResetSession();
                _support?.ResetSession();
                _hadPanel = false;
            }

            if (!_clientBound)
            {
                var client = current;
                if (client != null)
                {
                    _client = client;
                    _client.OnPanel += HandlePanel;
                    _client.OnAutoSuggestion += HandleAutoSuggestion;
                    _client.OnBusyChanged += HandleBusyChanged;
                    _client.OnError += HandleError;
                    _clientBound = true;
                }
            }
            if (playerId != 0 && !_hadPanel && _client?.Panel != null) HandlePanel(_client.Panel);
        }

        private void UnbindClient()
        {
            if (_boundGame != null)
            {
                _boundGame.OnRoleRenameOutcome -= HandleRoleRenameOutcome;
                _boundGame = null;
            }
            if (_client != null)
            {
                _client.OnPanel -= HandlePanel;
                _client.OnAutoSuggestion -= HandleAutoSuggestion;
                _client.OnBusyChanged -= HandleBusyChanged;
                _client.OnError -= HandleError;
            }
            _client = null;
            _clientBound = false;
            _playerId = 0;
            _hadPanel = false;
        }
        private void OnDisable() { UnbindClient(); HidePanel(); }

        // ── Canvas ──────────────────────────────────────────

        private void BuildCanvas()
        {
            EnsureEventSystem();

            _canvasGo = new GameObject(
                "[AttributeUgui]",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 160; // 选服 100 < 角色流 150 < 本层 < 战斗 200
            canvas.pixelPerfect = true;

            var scaler = _canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            // Expand 与 BattleUiRoot / QdaoUguiRuntime 一致:本层有贴右缘的 HUD 入口(x=2350),
            // MatchWidthOrHeight 0.5 在 16:9 / 16:10 会把设计面两侧裁掉 ~170/230 像素,入口直接出屏
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;

            _hudRoot = CreateDesignRoot("HudRoot", _canvasGo.transform);
            QdaoUguiFactory.ConfigureHudCanvas(_hudRoot);
            var windowRoot = CreateDesignRoot("WindowRoot", _canvasGo.transform);
            var toastRoot = CreateDesignRoot("ToastRoot", _canvasGo.transform);

            _entryButton = BattleUiWidgets.CreateFramedTextButton("AttributeEntry", _hudRoot,
                AttributeUiStyle.EntryX, AttributeUiStyle.EntryY,
                BattleUiStyle.HudEntryWidth, BattleUiStyle.HudEntryHeight, UiText.Get(UiTextIds.GAME_JUBAOZHAI_0129), BattleUiStyle.HudEntryFontSize,
                BattleUiStyle.HudEntryPlate, BattleUiStyle.HudEntryFrameColor, BattleUiStyle.HudEntryText,
                BattleUiStyle.HudEntryFrame);
            _entryButton.Button.onClick.AddListener(OnEntryClicked);
            _entryButton.SetVisible(false);
            WorldHudNavigation.Register(WorldHudEntry.Role, _entryButton.Rect, _entryButton.Button, _entryButton.Label);

            _panel = new AttributePanel(this, windowRoot);
            _support = new CharacterSupportWindow(this, windowRoot);

            _toastText = QdaoUguiFactory.CreateText("Toast", toastRoot, 680f, 210f, 1200f, 56f,
                string.Empty, 26f, QdaoUguiTheme.Cream, TextAlignmentOptions.Center);

            Viewport.UiViewportHost.Attach(_canvasGo, windowRoot, Viewport.UiViewportLayoutKind.NativeDual,
                snapshot => ApplyViewportLayout(snapshot, toastRoot));
        }

        private void ApplyViewportLayout(Viewport.ViewportSnapshot snapshot, RectTransform toastRoot)
        {
            _panel?.ApplyViewportLayout(snapshot);

            if (_support?.Root != null)
            {
                var supRt = _support.Root;
                if (snapshot.IsPortrait)
                {
                    var safeFrame = Viewport.UiSafeFrame.ComputeCanvasModalSafeFrame(snapshot, snapshot.DesignWidthPx, snapshot.DesignHeightPx);
                    float s = Mathf.Clamp(Mathf.Min(safeFrame.SafeTopLeftRect.width / 2360f, safeFrame.SafeTopLeftRect.height / 1020f), 0.38f, 1f);
                    supRt.anchorMin = supRt.anchorMax = supRt.pivot = new Vector2(0.5f, 0.5f);
                    supRt.sizeDelta = new Vector2(2560f, 1080f);
                    supRt.anchoredPosition = safeFrame.CenterOffset;
                    supRt.localScale = new UnityEngine.Vector3(s, s, 1f);
                }
                else
                {
                    supRt.anchorMin = supRt.anchorMax = new Vector2(0f, 1f);
                    supRt.pivot = new Vector2(0f, 1f);
                    supRt.anchoredPosition = Vector2.zero;
                    supRt.sizeDelta = new Vector2(2560f, 1080f);
                    supRt.localScale = UnityEngine.Vector3.one;
                }
            }

            if (toastRoot != null && _toastText != null)
            {
                toastRoot.sizeDelta = new Vector2(snapshot.DesignWidthPx, snapshot.DesignHeightPx);
                float tw = Mathf.Min(1200f, snapshot.DesignWidthPx - 96f);
                float ty = snapshot.IsPortrait
                    ? Mathf.Max(210f, Viewport.UiSafeFrame.ComputeTopHeaderSafeBand(snapshot).BelowCapsuleTopPx + 96f)
                    : 210f;
                _toastText.rectTransform.anchoredPosition = new Vector2((snapshot.DesignWidthPx - tw) * 0.5f, -ty);
                _toastText.rectTransform.sizeDelta = new Vector2(tw, 56f);
            }
        }

        private static RectTransform CreateDesignRoot(string name, UnityEngine.Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(QdaoUguiTheme.DesignWidth, QdaoUguiTheme.DesignHeight);
            return rect;
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("[EventSystem]", typeof(EventSystem), typeof(StandaloneInputModule));
            go.transform.SetParent(transform, false);
        }

        // ── 事件 ────────────────────────────────────────────

        private void HandlePanel(AttributePanelInfo panel)
        {
            if (!_clientBound || !HasView) return;
            _hadPanel = panel != null;
            _panel?.ApplyPanel(panel);
            _support?.ApplyPanel(panel);
        }

        private void HandleAutoSuggestion(uint poolId, IReadOnlyDictionary<uint, uint> suggested)
        { if (_clientBound && HasView) _panel.ApplyAutoSuggestion(poolId, suggested); }

        private void HandleBusyChanged(bool busy) { if (_clientBound && HasView) _panel.ApplyBusy(busy); }

        private void HandleError(string message)
        {
            if (!_clientBound || !HasView) return;
            _panel?.SetStatus(message, true);
            _support?.SetStatus(message);
            ShowToast(message, true);
        }

        internal bool TryRequestRoleRename(string rawName, System.Action<bool, string> onImmediateOutcome = null)
        {
            var game = _app?.GameClient;
            if (game == null)
            {
                onImmediateOutcome?.Invoke(false, UiText.Get(UiTextIds.UI_ATTRIBUTE_0063));
                return false;
            }
            return game.RequestRoleRename(rawName, onImmediateOutcome);
        }

        private void HandleRoleRenameOutcome(bool succeeded, string newName, string message, ulong nextRenameUnixSec)
        {
            if (!HasView) return;
            _support?.HandleRoleRenameOutcome(succeeded, message);
            ShowToast(message, !succeeded);
        }

        // ── HUD ─────────────────────────────────────────────

        private void OnEntryClicked()
        {
            if (!HasView) return;
            if (_panel?.IsVisible == true || _support?.IsVisible == true) HidePanel(); else OpenPanel();
        }

        private void RefreshEntryVisibility()
        {
            if (!HasView || _entryButton?.Rect == null) return;
            bool inGame = _app != null && _app.GameClient != null && _app.GameClient.InGame && _app.GameClient.IsGateReady;
            bool battleBusy = BattleUiRoot.Instance != null && BattleUiRoot.Instance.IsBattleLayerVisible;
            bool available = _clientBound && inGame;
            _entryButton.SetVisible(available && !battleBusy);
            _canvasGo.GetComponent<Canvas>().sortingOrder = battleBusy ? 210 : 160;
            if ((!available || BattleReadOnly) && _panel?.IsVisible == true) _panel.Hide();
            if (!available && _support?.IsVisible == true) _support.Hide();
        }

        public void ShowToast(string message, bool isError = false)
        {
            if (_toastText == null) return;
            _toastText.text = message ?? string.Empty;
            var color = isError ? BattleUiStyle.DamageText : QdaoUguiTheme.Cream;
            color.a = 1f;
            _toastText.color = color;
            if (_toastCo != null) StopCoroutine(_toastCo);
            _toastCo = StartCoroutine(CoToast());
        }

        private IEnumerator CoToast()
        {
            yield return new WaitForSecondsRealtime(2.2f);
            const float fade = 0.5f;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < fade)
            {
                if (_toastText == null) yield break;
                var color = _toastText.color;
                color.a = 1f - (Time.realtimeSinceStartup - start) / fade;
                _toastText.color = color;
                yield return null;
            }
            if (_toastText != null) _toastText.text = string.Empty;
            _toastCo = null;
        }
    }
}
