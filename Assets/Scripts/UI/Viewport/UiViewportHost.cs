using System;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Viewport
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 统一挂载到各 *UiRoot Overlay Canvas 的视口宿主组件：
    /// - Landscape 模式下严格维持 2560×1080 Expand（与既有横屏 1:1 验收零偏差）；
    /// - Portrait 模式下自动切换 1080×1920 MatchWidthOrHeight（全面屏贴宽、方屏贴高防裁切），
    ///   并按 UiViewportLayoutKind 驱动原生竖屏重建或安全区等比居中适配，绝不压刘海与小游戏胶囊。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiViewportHost : MonoBehaviour
    {
        private CanvasScaler _scaler;
        private RectTransform _designRoot;
        private Image _portraitBackdrop;
        private UiViewportLayoutKind _layoutKind;
        private float _sourceDesignWidthPx = UiViewportConstants.LandscapeDesignWidthPx;
        private float _sourceDesignHeightPx = UiViewportConstants.LandscapeDesignHeightPx;
        private float _effectiveContentWidthPx = 2200f;
        private bool _useFixedMatchModeInLandscape;
        private float _landscapeMatchWidthOrHeight = 1f;
        private Action<ViewportSnapshot> _onViewportApplied;
        private int _lastAppliedGeneration = -1;
        private bool _subscribed;
        private bool _lastBackdropActive;

        public ViewportSnapshot LastSnapshot { get; private set; }
        public UiViewportLayoutKind LayoutKind => _layoutKind;
        public RectTransform DesignRoot => _designRoot;

        public static UiViewportHost Attach(
            GameObject canvasObject,
            RectTransform designRoot,
            UiViewportLayoutKind layoutKind,
            Action<ViewportSnapshot> onViewportApplied = null,
            float sourceDesignWidthPx = UiViewportConstants.LandscapeDesignWidthPx,
            float sourceDesignHeightPx = UiViewportConstants.LandscapeDesignHeightPx,
            float effectiveContentWidthPx = 0f)
        {
            if (canvasObject == null) return null;
            var host = canvasObject.GetComponent<UiViewportHost>() ?? canvasObject.AddComponent<UiViewportHost>();
            host.Configure(designRoot, layoutKind, onViewportApplied, sourceDesignWidthPx, sourceDesignHeightPx, effectiveContentWidthPx);
            return host;
        }

        /// <summary>
        /// 专用于独立 1920×1080 MatchWidthOrHeight 窗口画布（如 GuildUiRoot / JianghuUiRoot / PetUiRoot 养成页）：
        /// 横屏保持原 matchWidthOrHeight（零像素变化），竖屏切 matchWidthOrHeight = 0 贴宽防左右裁切。
        /// </summary>
        public static UiViewportHost AttachFixedAspectWindowCanvas(
            GameObject canvasObject,
            float landscapeWidthPx = 1920f,
            float landscapeHeightPx = 1080f,
            float landscapeMatchWidthOrHeight = 1f,
            Action<ViewportSnapshot> onViewportApplied = null)
        {
            if (canvasObject == null) return null;
            var host = canvasObject.GetComponent<UiViewportHost>() ?? canvasObject.AddComponent<UiViewportHost>();
            host._useFixedMatchModeInLandscape = true;
            host._landscapeMatchWidthOrHeight = landscapeMatchWidthOrHeight;
            host.Configure(null, UiViewportLayoutKind.PortraitFitWrapper, onViewportApplied, landscapeWidthPx, landscapeHeightPx, landscapeWidthPx);
            return host;
        }

        public void Configure(
            RectTransform designRoot,
            UiViewportLayoutKind layoutKind,
            Action<ViewportSnapshot> onViewportApplied = null,
            float sourceDesignWidthPx = UiViewportConstants.LandscapeDesignWidthPx,
            float sourceDesignHeightPx = UiViewportConstants.LandscapeDesignHeightPx,
            float effectiveContentWidthPx = 0f)
        {
            _scaler = GetComponent<CanvasScaler>();
            _designRoot = designRoot;
            _layoutKind = layoutKind;
            _sourceDesignWidthPx = Mathf.Max(320f, sourceDesignWidthPx);
            _sourceDesignHeightPx = Mathf.Max(320f, sourceDesignHeightPx);
            _effectiveContentWidthPx = effectiveContentWidthPx > 100f
                ? Mathf.Min(_sourceDesignWidthPx, effectiveContentWidthPx)
                : (_sourceDesignWidthPx > 2000f ? 2160f : _sourceDesignWidthPx);
            _onViewportApplied = onViewportApplied;
            Subscribe();
            Apply(ViewportProfileService.Current, force: true);
        }

        private void OnEnable()
        {
            Subscribe();
            if (_scaler != null || _layoutKind == UiViewportLayoutKind.ExternalManaged)
                Apply(ViewportProfileService.Current, force: false);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            _onViewportApplied = null;
        }

        private void LateUpdate()
        {
            if (_layoutKind != UiViewportLayoutKind.PortraitFitWrapper) return;
            SyncPortraitModalBackdrop();
        }

        private void SyncPortraitModalBackdrop()
        {
            bool shouldShow = LastSnapshot.IsPortrait && HasVisibleModalChild(_designRoot);
            if (!shouldShow && _portraitBackdrop == null) return;
            if (shouldShow && _portraitBackdrop == null)
            {
                var go = new GameObject("PortraitFullCanvasBackdrop", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                go.transform.SetAsFirstSibling();
                var rect = (RectTransform)go.transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _portraitBackdrop = go.GetComponent<Image>();
                _portraitBackdrop.color = new Color(0.025f, 0.08f, 0.07f, 0.80f);
                _portraitBackdrop.raycastTarget = true;
            }
            if (_portraitBackdrop != null && _lastBackdropActive != shouldShow)
            {
                _portraitBackdrop.gameObject.SetActive(shouldShow);
                _lastBackdropActive = shouldShow;
            }
        }

        private static bool HasVisibleModalChild(RectTransform designRoot)
        {
            if (designRoot == null || !designRoot.gameObject.activeInHierarchy) return false;
            int count = designRoot.childCount;
            for (int i = 0; i < count; i++)
            {
                var child = designRoot.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;
                string name = child.name;
                // 主城常驻入口层（HudRoot / SideHud）不是全屏弹窗，绝不能触发全屏暗罩挡住大世界行走
                if (name.IndexOf("HudRoot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("HudCanvas", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("SideHud", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                return true;
            }
            return false;
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            ViewportProfileService.OnViewportChanged += HandleViewportChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            ViewportProfileService.OnViewportChanged -= HandleViewportChanged;
            _subscribed = false;
        }

        private void HandleViewportChanged(ViewportSnapshot snapshot)
        {
            if (this == null) return;
            Apply(snapshot, force: false);
        }

        public void Apply(ViewportSnapshot snapshot, bool force)
        {
            if (!force && _lastAppliedGeneration == snapshot.Generation) return;
            _lastAppliedGeneration = snapshot.Generation;
            LastSnapshot = snapshot;

            if (_layoutKind != UiViewportLayoutKind.ExternalManaged && _scaler != null)
            {
                if (_useFixedMatchModeInLandscape)
                {
                    _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    _scaler.referencePixelsPerUnit = 100f;
                    _scaler.referenceResolution = new Vector2(_sourceDesignWidthPx, _sourceDesignHeightPx);
                    _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    _scaler.matchWidthOrHeight = snapshot.IsPortrait ? 0f : _landscapeMatchWidthOrHeight;
                }
                else
                {
                    ApplyCanvasScaler(_scaler, snapshot, _sourceDesignWidthPx, _sourceDesignHeightPx);
                }
            }

            if (_designRoot != null)
            {
                if (_layoutKind == UiViewportLayoutKind.NativeDual)
                {
                    ApplyNativeDualDesignRoot(_designRoot, snapshot);
                }
                else if (_layoutKind == UiViewportLayoutKind.PortraitFitWrapper)
                {
                    ApplyPortraitFitDesignRoot(_designRoot, snapshot, _sourceDesignWidthPx, _sourceDesignHeightPx, _effectiveContentWidthPx);
                    SyncPortraitModalBackdrop();
                }
            }

            _onViewportApplied?.Invoke(snapshot);
        }

        /// <summary>纯静态配置逻辑，便于 EditMode 单测与外部 Canvas 复用。</summary>
        public static void ApplyCanvasScaler(
            CanvasScaler scaler,
            ViewportSnapshot snapshot,
            float landscapeWidthPx = UiViewportConstants.LandscapeDesignWidthPx,
            float landscapeHeightPx = UiViewportConstants.LandscapeDesignHeightPx)
        {
            if (scaler == null) return;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referencePixelsPerUnit = 100f;

            if (snapshot.IsPortrait)
            {
                scaler.referenceResolution = new Vector2(
                    UiViewportConstants.PortraitDesignWidthPx,
                    UiViewportConstants.PortraitDesignHeightPx);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                // 全面屏长竖屏贴宽铺满（上下延展安全区），方屏/折叠屏按高防止上下溢出
                scaler.matchWidthOrHeight = snapshot.ScreenAspect <= UiViewportConstants.PortraitReferenceAspect + 0.005f
                    ? 0f
                    : 1f;
            }
            else
            {
                scaler.referenceResolution = new Vector2(landscapeWidthPx, landscapeHeightPx);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
        }

        private static void ApplyNativeDualDesignRoot(RectTransform designRoot, ViewportSnapshot snapshot)
        {
            designRoot.anchorMin = new Vector2(0.5f, 0.5f);
            designRoot.anchorMax = new Vector2(0.5f, 0.5f);
            designRoot.pivot = new Vector2(0.5f, 0.5f);
            designRoot.anchoredPosition = Vector2.zero;
            designRoot.localScale = Vector3.one;
            designRoot.sizeDelta = new Vector2(snapshot.DesignWidthPx, snapshot.DesignHeightPx);
        }

        /// <summary>
        /// 既有横版窗口（2560×1080 或 1920×1080）在竖屏下的安全自适应包装：
        /// - 横屏：100% 维持原始设计尺寸、scale=1、居零偏移（零破坏既有横屏 1:1 验收）；
        /// - 竖屏：按有效内容宽度与总高度等比缩放并居中落入 1080×1920 安全区（顶部避开刘海与小游戏胶囊底边、底部避开 Home 条），
        ///   保证全仓 30 个 *UiRoot 窗口立即可点、完整可见、零越界、零被胶囊遮挡。
        /// </summary>
        private static void ApplyPortraitFitDesignRoot(
            RectTransform designRoot,
            ViewportSnapshot snapshot,
            float sourceWidthPx,
            float sourceHeightPx,
            float effectiveContentWidthPx)
        {
            designRoot.anchorMin = new Vector2(0.5f, 0.5f);
            designRoot.anchorMax = new Vector2(0.5f, 0.5f);
            designRoot.pivot = new Vector2(0.5f, 0.5f);
            designRoot.sizeDelta = new Vector2(sourceWidthPx, sourceHeightPx);

            if (!snapshot.IsPortrait)
            {
                bool hasInsets = snapshot.LogicalSafeLeftInsetPx > 0.5f ||
                    snapshot.LogicalSafeRightInsetPx > 0.5f ||
                    snapshot.LogicalSafeTopInsetPx > 0.5f ||
                    snapshot.LogicalSafeBottomInsetPx > 0.5f ||
                    snapshot.HasMinigameCapsule;
                if (!hasInsets)
                {
                    designRoot.anchoredPosition = Vector2.zero;
                    designRoot.localScale = Vector3.one;
                    return;
                }

                float lLeft = snapshot.LogicalSafeLeftInsetPx;
                float lRight = Mathf.Max(snapshot.LogicalSafeRightInsetPx,
                    snapshot.HasMinigameCapsule ? snapshot.LogicalCapsuleWidthFromRightPx + 12f : 0f);
                float lTop = Mathf.Max(snapshot.LogicalSafeTopInsetPx,
                    snapshot.HasMinigameCapsule ? snapshot.LogicalCapsuleBottomFromTopPx + 8f : 0f);
                float lBottom = snapshot.LogicalSafeBottomInsetPx;

                float canvasW = snapshot.DesignWidthPx;
                float canvasH = snapshot.DesignHeightPx;
                float safeW = Mathf.Max(640f, canvasW - lLeft - lRight);
                float safeH = Mathf.Max(420f, canvasH - lTop - lBottom);
                float lFitScale = Mathf.Clamp(Mathf.Min(safeW / sourceWidthPx, safeH / sourceHeightPx), 0.55f, 1f);
                float safeCx = lLeft + safeW * 0.5f - canvasW * 0.5f;
                float safeCy = canvasH * 0.5f - (lTop + safeH * 0.5f);
                designRoot.localScale = new Vector3(lFitScale, lFitScale, 1f);
                designRoot.anchoredPosition = new Vector2(safeCx, safeCy);
                return;
            }

            const float marginX = 16f;
            const float marginY = 20f;
            float topReserve = Mathf.Max(snapshot.LogicalSafeTopInsetPx, snapshot.LogicalCapsuleBottomFromTopPx) + marginY;
            float bottomReserve = snapshot.LogicalSafeBottomInsetPx + marginY;
            float availW = Mathf.Max(320f, UiViewportConstants.PortraitDesignWidthPx - snapshot.LogicalSafeLeftInsetPx - snapshot.LogicalSafeRightInsetPx - marginX * 2f);
            float availH = Mathf.Max(480f, UiViewportConstants.PortraitDesignHeightPx - topReserve - bottomReserve);

            float fitWidth = Mathf.Max(640f, effectiveContentWidthPx);
            float scale = Mathf.Min(availW / fitWidth, availH / sourceHeightPx);
            scale = Mathf.Clamp(scale, 0.38f, 1f);
            designRoot.localScale = new Vector3(scale, scale, 1f);

            // 竖向重心落在安全区垂直中线，偏离顶部胶囊与底部 Home 条
            float safeCenterFromTop = topReserve + availH * 0.5f;
            float designCenterFromTop = UiViewportConstants.PortraitDesignHeightPx * 0.5f;
            float offsetY = designCenterFromTop - safeCenterFromTop;
            designRoot.anchoredPosition = new Vector2(0f, offsetY);
        }
    }
}
