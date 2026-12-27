using System;
using MmorpgClient.Core;
using MmorpgClient.UI.Ugui;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Viewport
{
    /// <summary>
    /// 全客户端唯一权威视口与横竖屏方向状态服务（主线程单源，100% 兼容 WebGL2 单线程与 IL2CPP）。
    /// 核心规则：
    /// - PC / 平板 / 手机 App 默认均为横屏（Auto -> Landscape），设置页支持随时手动切换横/竖屏并持久化；
    /// - 微信/抖音小游戏按构建构型硬锁方向并自动隐藏设置页切换入口；
    /// - 不启用局内自由重力旋转，切屏时受控关闭非必要城内窗、锁定系统方向、闪现 200ms 暖宣纸过渡幕并广播不可变 ViewportSnapshot；
    /// - 战斗播片 / 支付 / 注销等关键流程进行中自动延迟切换，待回到空闲态第一时间生效，绝不断网、绝不丢会话。
    /// </summary>
    public static class ViewportProfileService
    {
        private sealed class Driver : MonoBehaviour
        {
            private CanvasGroup _veilGroup;
            private float _veilFadeEndUnscaledSec;

            private void Update()
            {
                PollDeferredAndGeometry();
                TickVeil();
            }

            public void FlashTransitionVeil()
            {
                if (!Application.isPlaying) return;
                EnsureVeil();
                if (_veilGroup == null) return;
                _veilGroup.gameObject.SetActive(true);
                _veilGroup.alpha = 0.88f;
                _veilFadeEndUnscaledSec = Time.unscaledTime + UiViewportConstants.OrientationTransitionDurationMs * 0.001f;
            }

            private void EnsureVeil()
            {
                if (_veilGroup != null) return;
                var go = new GameObject("OrientationTransitionVeil", typeof(RectTransform), typeof(Canvas),
                    typeof(CanvasGroup), typeof(Image));
                go.transform.SetParent(transform, false);
                var canvas = go.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 9999;
                var img = go.GetComponent<Image>();
                img.color = QdaoUguiTheme.Html("#141F1C");
                img.raycastTarget = false;
                var rect = (RectTransform)go.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _veilGroup = go.GetComponent<CanvasGroup>();
                _veilGroup.blocksRaycasts = false;
                _veilGroup.interactable = false;
                go.SetActive(false);
            }

            private void TickVeil()
            {
                if (_veilGroup == null || !_veilGroup.gameObject.activeSelf) return;
                float remaining = _veilFadeEndUnscaledSec - Time.unscaledTime;
                if (remaining <= 0f)
                {
                    _veilGroup.alpha = 0f;
                    _veilGroup.gameObject.SetActive(false);
                    return;
                }
                float durationSec = Mathf.Max(0.01f, UiViewportConstants.OrientationTransitionDurationMs * 0.001f);
                _veilGroup.alpha = Mathf.Clamp01(remaining / durationSec) * 0.88f;
            }
        }

        private static Driver _driver;
        private static bool _initialized;
        private static int _generation;
        private static ViewportSnapshot _current;
        private static UiOrientationMode? _editorPreviewOverride;
        private static UiOrientationMode? _testLockedModeOverride;
        private static UiOrientationPreference? _pendingDeferredPreference;
        private static Vector2Int _lastLandscapeWindowSize = new Vector2Int(1280, 720);

        /// <summary>关键流程（如回合战斗播片、实名/注销/支付确认）进行中返回 true，延迟方向切换至空闲。</summary>
        public static Func<bool> DeferSwitchPredicate { get; set; }

        /// <summary>不可变视口快照广播事件（订阅方须在 OnDisable / OnDestroy 对称退订）。</summary>
        public static event Action<ViewportSnapshot> OnViewportChanged;

        /// <summary>当方向切换因战斗/关键流程被延后时通知 UI 弹出轻提示。</summary>
        public static event Action<UiOrientationPreference> OnSwitchDeferred;

        public static ViewportSnapshot Current
        {
            get
            {
                if (!_initialized) Initialize(applyPlatformOrientation: false);
                return _current;
            }
        }

        public static UiOrientationMode CurrentMode => Current.Mode;
        public static bool IsPortrait => Current.IsPortrait;
        public static bool IsLandscape => Current.IsLandscape;
        public static bool CanUserSwitchOrientation => Current.CanUserSwitchOrientation;
        public static bool HasPendingDeferredSwitch => _pendingDeferredPreference.HasValue;
        public static UiOrientationPreference? PendingDeferredPreference => _pendingDeferredPreference;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _driver = null;
            _initialized = false;
            _generation = 0;
            _current = default;
            _editorPreviewOverride = null;
            _testLockedModeOverride = null;
            _pendingDeferredPreference = null;
            _lastLandscapeWindowSize = new Vector2Int(1280, 720);
            DeferSwitchPredicate = null;
            OnViewportChanged = null;
            OnSwitchDeferred = null;
        }

        /// <summary>在 AppBootstrap.Awake 最早期调用，按平台规则初始化并锁定方向。</summary>
        public static void EnsureInitialized(bool applyPlatformOrientation = true)
        {
            if (!_initialized)
            {
                Initialize(applyPlatformOrientation);
            }
            else if (applyPlatformOrientation)
            {
                ApplyPlatformOrientation(_current.Mode, resizeDesktopWindow: false);
            }
            EnsureDriver();
        }

        /// <summary>纯函数方向裁决（便于单测完整覆盖全部平台与偏好组合）。</summary>
        public static UiOrientationMode ResolveEffectiveMode(
            UiOrientationPreference preference,
            bool isMiniGameHost,
            UiOrientationMode miniGameLockedMode,
            UiOrientationMode? editorOverride)
        {
            return ResolveEffectiveMode(
                preference,
                isMiniGameHost,
                miniGameLockedMode,
                editorOverride,
                screenWidthPx: 0,
                screenHeightPx: 0,
                isWebGlRuntime: false);
        }

        /// <summary>带真实窗口像素与 WebGL 运行态的权威纯函数方向裁决。</summary>
        public static UiOrientationMode ResolveEffectiveMode(
            UiOrientationPreference preference,
            bool isMiniGameHost,
            UiOrientationMode miniGameLockedMode,
            UiOrientationMode? editorOverride,
            int screenWidthPx,
            int screenHeightPx,
            bool isWebGlRuntime)
        {
            if (editorOverride.HasValue) return editorOverride.Value;
            if (isMiniGameHost) return miniGameLockedMode;
            if (preference == UiOrientationPreference.Portrait) return UiOrientationMode.Portrait;
            if (preference == UiOrientationPreference.Landscape) return UiOrientationMode.Landscape;
            // WebGL 移动浏览器竖屏视口在 Auto 偏好下自动对齐真实竖屏窗口，与主城/战斗统一单源
            if (isWebGlRuntime && screenWidthPx > 0 && screenHeightPx > screenWidthPx)
                return UiOrientationMode.Portrait;
            return UiOrientationMode.Landscape; // PC / 平板 / 手机原生 App 默认横屏（统一口径）
        }

        /// <summary>玩家在设置页切换方向偏好；非小游戏宿主下写入持久化并轻量重建 UI 布局。</summary>
        public static OrientationSwitchResult RequestPreference(UiOrientationPreference preference)
        {
            if (!_initialized) Initialize(applyPlatformOrientation: false);
            EnsureDriver();

            if (MiniGameViewportBridge.IsMiniGameHost)
            {
                Debug.Log("[ViewportProfile] Orientation switch blocked: mini-game host locks single orientation");
                return OrientationSwitchResult.BlockedByMiniGameHost;
            }

            UiOrientationPreference prevPref = ClientSettings.UiOrientation;
            UiOrientationMode targetMode = ResolveEffectiveMode(
                preference,
                false,
                GetMiniGameLockedMode(Screen.width, Screen.height),
                _editorPreviewOverride);

            if (prevPref == preference && _current.Mode == targetMode && !_pendingDeferredPreference.HasValue)
                return OrientationSwitchResult.Unchanged;

            ClientSettings.UiOrientation = preference;

            if (DeferSwitchPredicate != null && DeferSwitchPredicate())
            {
                _pendingDeferredPreference = preference;
                Debug.Log($"[ViewportProfile] Deferred orientation switch to {preference} until busy flow finishes");
                OnSwitchDeferred?.Invoke(preference);
                return OrientationSwitchResult.DeferredUntilIdle;
            }

            _pendingDeferredPreference = null;
            ApplyOrientationTransition(targetMode, preference, flashVeil: true, resizeDesktopWindow: true);
            return OrientationSwitchResult.Applied;
        }

        /// <summary>快捷在横屏与竖屏间切换（用于设置页二选一按钮或调试快捷键）。</summary>
        public static OrientationSwitchResult ToggleOrientation()
        {
            var next = CurrentMode == UiOrientationMode.Portrait
                ? UiOrientationPreference.Landscape
                : UiOrientationPreference.Portrait;
            return RequestPreference(next);
        }

        /// <summary>仅供编辑器预览菜单与自动化 QA 测试强制指定方向（传 null 恢复正常规则）。</summary>
        public static void SetEditorPreviewOverride(UiOrientationMode? mode)
        {
            _editorPreviewOverride = mode;
            if (!_initialized)
            {
                Initialize(applyPlatformOrientation: false);
                return;
            }
            RefreshSnapshot(forceNotify: true);
        }

        /// <summary>仅供 EditMode 单测指定模拟小游戏锁死方向（传 null 恢复构建默认）。</summary>
        public static void SetTestMiniGameLockedMode(UiOrientationMode? lockedMode)
        {
            _testLockedModeOverride = lockedMode;
            if (_initialized) RefreshSnapshot(forceNotify: true);
        }

        /// <summary>单测专用重置入口。</summary>
        public static void ResetForTests() => ResetStaticState();

        /// <summary>强制重新采集屏幕尺寸/安全区/胶囊并在几何变化时广播快照。</summary>
        public static void RefreshSnapshot(bool forceNotify = false)
        {
            var next = BuildSnapshot(_generation + 1);
            if (!forceNotify && _initialized && _current.GeometricallyEquals(next))
                return;
            _generation = next.Generation;
            _current = next;
            _initialized = true;
            OnViewportChanged?.Invoke(_current);
        }

        private static void Initialize(bool applyPlatformOrientation)
        {
            _generation = 1;
            _current = BuildSnapshot(_generation);
            _initialized = true;
            if (applyPlatformOrientation)
                ApplyPlatformOrientation(_current.Mode, resizeDesktopWindow: false);
        }

        private static void EnsureDriver()
        {
            if (_driver != null || !Application.isPlaying) return;
            var go = new GameObject("[ViewportProfileService]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _driver = go.AddComponent<Driver>();
        }

        private static UiOrientationMode GetMiniGameLockedMode(int screenWidthPx, int screenHeightPx)
            => _testLockedModeOverride ?? MiniGameViewportBridge.ResolveRuntimeMiniGameMode(screenWidthPx, screenHeightPx);

        private static bool IsWebGlRuntime
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        private static ViewportSnapshot BuildSnapshot(int generation)
        {
            bool isMiniGame = MiniGameViewportBridge.IsMiniGameHost;
            int screenW = Mathf.Max(1, Screen.width);
            int screenH = Mathf.Max(1, Screen.height);
            Rect safeArea = Screen.safeArea;
            Rect capsule = Rect.zero;

            // 先采集微信/抖音宿主真实窗口尺寸与右上胶囊，再以此权威几何裁决小游戏横/竖方向
            if (MiniGameViewportBridge.TryGetViewportInsets(out var mini))
            {
                screenW = Mathf.Max(1, mini.ScreenWidthPx);
                screenH = Mathf.Max(1, mini.ScreenHeightPx);
                safeArea = mini.SafeAreaPx;
                capsule = mini.CapsulePx;
            }

            UiOrientationMode lockedMode = GetMiniGameLockedMode(screenW, screenH);
            UiOrientationPreference pref = ClientSettings.UiOrientation;
            UiOrientationMode mode = ResolveEffectiveMode(
                pref,
                isMiniGame,
                lockedMode,
                _editorPreviewOverride,
                screenW,
                screenH,
                IsWebGlRuntime);

            bool canSwitch = !isMiniGame;
            return ViewportSnapshot.Create(
                mode,
                pref,
                screenW,
                screenH,
                safeArea,
                capsule,
                canSwitch,
                isMiniGame,
                generation);
        }

        private static void ApplyOrientationTransition(
            UiOrientationMode targetMode,
            UiOrientationPreference preference,
            bool flashVeil,
            bool resizeDesktopWindow)
        {
            if (flashVeil) _driver?.FlashTransitionVeil();
            // 受控收起城内浮窗，确保不会残留另一方向坐标的半成品弹窗
            CityPanelRegistry.HideOthers(null);
            ApplyPlatformOrientation(targetMode, resizeDesktopWindow);

            var next = BuildSnapshot(_generation + 1);
            // 若移动 OS 旋转尚未在同帧回报新宽高，仍立即以目标 Mode 广播一次，随后 Update 自动同步新像素
            if (next.Mode != targetMode)
            {
                next = ViewportSnapshot.Create(
                    targetMode,
                    preference,
                    next.ScreenWidthPx,
                    next.ScreenHeightPx,
                    next.SafeAreaPx,
                    next.MinigameCapsulePx,
                    next.CanUserSwitchOrientation,
                    next.IsHostLockedOrientation,
                    _generation + 1);
            }

            _generation = next.Generation;
            _current = next;
            _initialized = true;
            Debug.Log($"[ViewportProfile] Switched orientation mode={_current.Mode} pref={preference} screen={_current.ScreenWidthPx}x{_current.ScreenHeightPx} gen={_current.Generation}");
            OnViewportChanged?.Invoke(_current);
        }

        private static void PollDeferredAndGeometry()
        {
            if (!_initialized) return;

            if (_pendingDeferredPreference.HasValue && (DeferSwitchPredicate == null || !DeferSwitchPredicate()))
            {
                var pending = _pendingDeferredPreference.Value;
                _pendingDeferredPreference = null;
                var target = ResolveEffectiveMode(
                    pending,
                    MiniGameViewportBridge.IsMiniGameHost,
                    GetMiniGameLockedMode(Screen.width, Screen.height),
                    _editorPreviewOverride,
                    Screen.width,
                    Screen.height,
                    IsWebGlRuntime);
                ApplyOrientationTransition(target, pending, flashVeil: true, resizeDesktopWindow: true);
                return;
            }

            RefreshSnapshot(forceNotify: false);
        }

        private static void ApplyPlatformOrientation(UiOrientationMode mode, bool resizeDesktopWindow)
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (mode == UiOrientationMode.Portrait)
            {
                Screen.autorotateToPortrait = true;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = false;
                Screen.autorotateToLandscapeRight = false;
                Screen.orientation = ScreenOrientation.Portrait;
            }
            else
            {
                Screen.autorotateToPortrait = false;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                if (Screen.orientation != ScreenOrientation.LandscapeLeft && Screen.orientation != ScreenOrientation.LandscapeRight)
                    Screen.orientation = ScreenOrientation.LandscapeLeft;
                Screen.orientation = ScreenOrientation.AutoRotation;
            }
#elif !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX)
            if (!resizeDesktopWindow || Screen.fullScreen) return;
            if (mode == UiOrientationMode.Portrait)
            {
                if (Screen.width >= Screen.height)
                    _lastLandscapeWindowSize = new Vector2Int(Mathf.Max(960, Screen.width), Mathf.Max(540, Screen.height));
                int maxH = Mathf.Clamp(Display.main.systemHeight - 120, 720, 1080);
                int targetH = Mathf.Clamp(Screen.height, 800, maxH);
                int targetW = Mathf.Max(450, Mathf.RoundToInt(targetH * UiViewportConstants.PortraitReferenceAspect));
                Screen.SetResolution(targetW, targetH, false);
            }
            else
            {
                int w = Mathf.Max(960, _lastLandscapeWindowSize.x);
                int h = Mathf.Max(540, _lastLandscapeWindowSize.y);
                Screen.SetResolution(w, h, false);
            }
#endif
        }
    }
}
