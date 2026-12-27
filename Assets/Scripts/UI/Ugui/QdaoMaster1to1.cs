using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using MmorpgClient.World.Tianyong;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    using Transform = UnityEngine.Transform;

    /// <summary>
    /// 1:1 清晰窗口缩放护栏：在 1920×1080 与 2560×1080 视口下严格锁定 localScale = 1.000 原生整数像素，
    /// 绝不向上放大造成糊边；仅当父容器窄于可见内容宽高（如 4:3/竖屏/宽壳）时等比缩小防裁切。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class QdaoMaster1to1Fit : MonoBehaviour
    {
        public float nativeWidth = 1920f;
        public float nativeHeight = 1080f;
        public float visibleWidth;
        public float visibleHeight;
        public float portraitOverhangWidth = 64f;
        public float portraitOverhangHeight = 76f;
        public float portraitOverhangBiasX = -11f;
        public float portraitOverhangBiasY = -24f;

        private RectTransform _rect;
        private Vector2 _lastParentSize = new Vector2(-1f, -1f);
        private Vector2 _landscapeAnchoredPosition;
        private bool _capturedLandscapePosition;
        private int _lastViewportGen = -1;
        private bool _appliedSafeOffset;
        private bool _subscribed;
        internal bool SuppressAutoFit;

        private void Awake() { _rect = (RectTransform)transform; Fit(force: true); }
        private void OnEnable()
        {
            if (!_subscribed)
            {
                Viewport.ViewportProfileService.OnViewportChanged += HandleViewportChanged;
                _subscribed = true;
            }
            Fit(force: true);
        }
        private void OnDisable()
        {
            if (_subscribed)
            {
                Viewport.ViewportProfileService.OnViewportChanged -= HandleViewportChanged;
                _subscribed = false;
            }
        }
        private void OnDestroy()
        {
            if (_subscribed)
            {
                Viewport.ViewportProfileService.OnViewportChanged -= HandleViewportChanged;
                _subscribed = false;
            }
        }
        private void OnRectTransformDimensionsChange() => Fit(force: false);
        private void LateUpdate() => Fit(force: false);
        private void HandleViewportChanged(Viewport.ViewportSnapshot _) => Fit(force: true);

        public void Configure(float width, float height, float visibleW = 0f, float visibleH = 0f)
        {
            nativeWidth = Mathf.Max(1f, width);
            nativeHeight = Mathf.Max(1f, height);
            visibleWidth = Mathf.Max(0f, visibleW);
            visibleHeight = Mathf.Max(0f, visibleH);
            Fit(force: true);
        }

        public float CurrentTargetScale()
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return 1f;
            EvaluatePlacement(parent, out float scale, out _, out _);
            return scale;
        }

        public void Fit(bool force = false)
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return;
            if (!force && SuppressAutoFit) return;
            var parentSize = parent.rect.size;
            int vpGen = Viewport.ViewportProfileService.Current.Generation;
            EvaluatePlacement(parent, out float scale, out Vector2 targetOffset, out bool useSafeOffset);

            bool scaleMatches = Mathf.Abs(_rect.localScale.x - scale) <= 0.0001f
                && Mathf.Abs(_rect.localScale.y - scale) <= 0.0001f;
            bool posMatches = (!useSafeOffset && !_appliedSafeOffset)
                || Vector2.SqrMagnitude(_rect.anchoredPosition - targetOffset) <= 0.01f;
            if (!force && parentSize == _lastParentSize && vpGen == _lastViewportGen && scaleMatches && posMatches) return;
            _lastParentSize = parentSize;
            _lastViewportGen = vpGen;

            if (!scaleMatches)
                _rect.localScale = new UnityEngine.Vector3(scale, scale, 1f);

            bool isCenteredAnchor = Mathf.Abs(_rect.anchorMin.x - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMin.y - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMax.x - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMax.y - 0.5f) <= 0.001f;
            if (isCenteredAnchor)
            {
                if (useSafeOffset)
                {
                    if (!_appliedSafeOffset)
                    {
                        _landscapeAnchoredPosition = _rect.anchoredPosition;
                        _capturedLandscapePosition = true;
                    }
                    _rect.anchoredPosition = targetOffset;
                    _appliedSafeOffset = true;
                }
                else if (_appliedSafeOffset)
                {
                    _rect.anchoredPosition = _landscapeAnchoredPosition;
                    _appliedSafeOffset = false;
                }
                else if (force && _capturedLandscapePosition)
                {
                    _rect.anchoredPosition = _landscapeAnchoredPosition;
                }
            }
        }

        private void EvaluatePlacement(RectTransform parent, out float scale, out Vector2 centerOffset, out bool useSafeOffset)
        {
            var parentSize = parent.rect.size;
            centerOffset = Vector2.zero;
            useSafeOffset = false;

            var snap = Viewport.ViewportProfileService.Current;
            var canvas = parent.GetComponentInParent<Canvas>();
            RectTransform rootCanvasRt = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;

            if (Viewport.UiSafeFrame.TryComputeParentModalSafeFrame(snap, parent, rootCanvasRt, out var safeFrame))
            {
                float effVisW = visibleWidth > 1f
                    ? visibleWidth + (snap.IsPortrait ? portraitOverhangWidth : 0f)
                    : nativeWidth + (snap.IsPortrait ? portraitOverhangWidth : 0f);
                float effVisH = visibleHeight > 1f
                    ? visibleHeight + (snap.IsPortrait ? portraitOverhangHeight : 0f)
                    : nativeHeight + (snap.IsPortrait ? portraitOverhangHeight : 0f);
                scale = ComputeScale(
                    safeFrame.SafeTopLeftRect.width,
                    safeFrame.SafeTopLeftRect.height,
                    nativeWidth,
                    nativeHeight,
                    effVisW,
                    effVisH);
                centerOffset = snap.IsPortrait
                    ? safeFrame.CenterOffset + new Vector2(portraitOverhangBiasX * scale, portraitOverhangBiasY * scale)
                    : safeFrame.CenterOffset;
                useSafeOffset = true;
                return;
            }

            scale = ComputeScale(parentSize.x, parentSize.y, nativeWidth, nativeHeight, visibleWidth, visibleHeight);
        }

        /// <summary>纯计算入口（供单元测试与运行时共用）：永不放大 > 1.0，仅在视口小于可见宽高时等比缩。</summary>
        public static float ComputeScale(
            float parentW, float parentH,
            float nativeW, float nativeH,
            float visibleW = 0f, float visibleH = 0f)
        {
            if (parentW <= 1f || parentH <= 1f) return 1f;
            float fitW = visibleW > 1f ? visibleW : Mathf.Max(1f, nativeW);
            float fitH = visibleH > 1f ? visibleH : Mathf.Max(1f, nativeH);
            if (parentW >= fitW - 0.5f && parentH >= fitH - 0.5f) return 1f;
            float scale = Mathf.Min(parentW / fitW, parentH / fitH);
            return scale > 0.05f ? Mathf.Min(1f, scale) : 1f;
        }
    }

    /// <summary>
    /// 全游 1:1 清晰窗口画布与 Master1to1 同源母图极简助手（参照 JianghuUiRoot / GuildUiRoot 标杆）。
    /// </summary>
    public static class QdaoMaster1to1
    {
        public const float WindowCanvasWidth = 1920f;
        public const float WindowCanvasHeight = 1080f;

        private static readonly Dictionary<string, Sprite> OptionalSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Dictionary<string, Rect>> LayoutCache = new Dictionary<string, Dictionary<string, Rect>>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCaches()
        {
            OptionalSprites.Clear();
            LayoutCache.Clear();
        }

        /// <summary>
        /// 创建独立 1920×1080 窗口画布：横屏 1920×1080 与 2560×1080 严格以 scale = 1.000 整数渲染，
        /// 竖屏自动按宽贴合防左右裁切（不干扰原 2560×1080 HudRoot）。
        /// </summary>
        public static GameObject CreateWindowCanvas(
            Transform parent,
            string canvasName,
            int sortingOrder,
            Action<Viewport.ViewportSnapshot> onViewport = null)
        {
            var go = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(WindowCanvasWidth, WindowCanvasHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            Viewport.UiViewportHost.AttachFixedAspectWindowCanvas(go, WindowCanvasWidth, WindowCanvasHeight, 1f, onViewport);
            return go;
        }

        /// <summary>创建原生横竖双方向 1920×1080 / 1080×1920 窗口画布（如 SpiritShopUiRoot）。</summary>
        public static GameObject CreateDualWindowCanvas(
            Transform parent,
            string canvasName,
            int sortingOrder,
            out RectTransform designRoot,
            Action<Viewport.ViewportSnapshot> onViewport = null)
        {
            var go = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(WindowCanvasWidth, WindowCanvasHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            designRoot = QdaoUguiFactory.CreateStretch("WindowDesignRoot", go.transform, Vector4.zero);
            Viewport.UiViewportHost.Attach(go, null, Viewport.UiViewportLayoutKind.NativeDual,
                onViewport, WindowCanvasWidth, WindowCanvasHeight, WindowCanvasWidth);
            return go;
        }

        /// <summary>挂载不放大、仅超窄缩防裁切的 1:1 缩放护栏。</summary>
        public static QdaoMaster1to1Fit AttachSafeFit(
            RectTransform frame,
            float nativeW,
            float nativeH,
            float visibleW = 0f,
            float visibleH = 0f)
        {
            if (frame == null) return null;
            var fit = frame.gameObject.GetComponent<QdaoMaster1to1Fit>() ?? frame.gameObject.AddComponent<QdaoMaster1to1Fit>();
            fit.Configure(nativeW, nativeH, visibleW, visibleH);
            return fit;
        }

        public static Sprite LoadOptionalSprite(string masterRoot, string key)
        {
            if (string.IsNullOrWhiteSpace(masterRoot) || string.IsNullOrWhiteSpace(key)) return null;
            string fullPath = masterRoot.TrimEnd('/') + "/" + key.TrimStart('/');
            if (OptionalSprites.TryGetValue(fullPath, out var cached) && cached != null) return cached;
            var sprite = Resources.Load<Sprite>(fullPath);
            if (sprite != null) OptionalSprites[fullPath] = sprite;
            return sprite;
        }

        /// <summary>从 Master1to1/layout.json 读取指定控件整数矩形 [x, y, w, h]；缺失时返回 false。</summary>
        public static bool TryGetLayoutRect(string masterRoot, string rectKey, out Rect rect)
        {
            rect = default;
            if (string.IsNullOrWhiteSpace(masterRoot) || string.IsNullOrWhiteSpace(rectKey)) return false;
            string key = masterRoot.TrimEnd('/');
            if (!LayoutCache.TryGetValue(key, out var map))
            {
                map = ParseLayoutRects(key + "/layout");
                LayoutCache[key] = map;
            }
            return map.TryGetValue(rectKey, out rect);
        }

        /// <summary>
        /// 在独立 1:1 画布或全屏容器上居中挂载同源母壳（透明外边 + Simple 整数渲染 + 防溢出护栏）。
        /// 缺图时返回 null，便于调用方回落旧布局。
        /// </summary>
        public static RectTransform MountMasterFrame(
            Transform parent,
            string frameName,
            string masterRoot,
            string shellKey,
            float masterW,
            float masterH,
            out Image shellImage,
            float visibleW = 0f,
            float visibleH = 0f,
            bool attachReveal = true)
        {
            shellImage = null;
            var sprite = LoadOptionalSprite(masterRoot, shellKey);
            if (sprite == null) return null;

            var frame = QdaoUguiFactory.CreateCenteredRect(frameName, parent, masterW, masterH);
            AttachSafeFit(frame, masterW, masterH, visibleW, visibleH);
            if (attachReveal) Tweening.UiInteractiveFeedback.AttachPopupReveal(frame);

            shellImage = QdaoUguiFactory.CreateImage(frameName + "Bg", frame, 0f, 0f, masterW, masterH, sprite, raycastTarget: true);
            shellImage.type = Image.Type.Simple;
            shellImage.preserveAspect = false;
            shellImage.color = Color.white;
            return frame;
        }

        public static Button CreateMasterButton(
            Transform parent,
            string name,
            string label,
            float x, float y, float w, float h,
            string masterRoot,
            string spriteKey,
            Action onClick,
            bool primary,
            float fontSize,
            bool enabled = true)
        {
            var sprite = LoadOptionalSprite(masterRoot, spriteKey);
            var btn = QdaoUguiFactory.CreateArtButton(name, parent, x, y, w, h, sprite, out var img);
            if (sprite != null)
            {
                img.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                img.preserveAspect = false;
                img.color = Color.white;
            }
            else
            {
                img.color = primary ? QdaoUguiTheme.GuildDeepJade : QdaoUguiTheme.PanelPaper;
            }
            btn.interactable = enabled;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            if (label != null)
            {
                float padX = Mathf.Min(18f, w * 0.12f);
                var txt = QdaoUguiFactory.CreateText(name + "Label", btn.transform, padX, 0f, w - padX * 2f, h,
                    label, fontSize, primary ? QdaoUguiTheme.GuildTabCream : QdaoUguiTheme.GuildRichInk,
                    TextAlignmentOptions.Center);
                txt.richText = false;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = Mathf.Max(14f, fontSize - 8f);
                txt.fontSizeMax = fontSize;
                QdaoUguiTheme.ApplyTypography(txt, primary ? QdaoUiTypographyRole.Primary : QdaoUiTypographyRole.Heading);
            }
            return btn;
        }

        public static TextMeshProUGUI CreateStyledText(
            Transform parent,
            string name,
            string value,
            float x, float y, float w, float h,
            float fontSize,
            Color color,
            QdaoUiTypographyRole role,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool wrap = false,
            bool autoSize = false,
            float minFontSize = 14f)
        {
            var txt = QdaoUguiFactory.CreateText(name, parent, x, y, w, h, value, fontSize, color, alignment);
            txt.richText = false;
            txt.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            txt.overflowMode = wrap ? TextOverflowModes.Truncate : TextOverflowModes.Ellipsis;
            if (autoSize)
            {
                txt.enableAutoSizing = true;
                txt.fontSizeMin = Mathf.Min(minFontSize, fontSize);
                txt.fontSizeMax = fontSize;
            }
            QdaoUguiTheme.ApplyTypography(txt, role);
            return txt;
        }

        public static RectTransform CreateDimBackdrop(Transform parent, string name, Color dimColor)
        {
            var root = QdaoUguiFactory.CreateStretch(name, parent, Vector4.zero);
            var shade = root.gameObject.AddComponent<Image>();
            shade.color = dimColor;
            shade.raycastTarget = true;
            root.gameObject.AddComponent<GameplayInputBlocker>();
            return root;
        }

        private static Dictionary<string, Rect> ParseLayoutRects(string resourcePath)
        {
            var map = new Dictionary<string, Rect>(StringComparer.Ordinal);
            var asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null || string.IsNullOrEmpty(asset.text)) return map;

            // 轻量提取 "key": [x, y, w, h] 整数或浮点坐标，零额外序列化依赖
            var matches = Regex.Matches(asset.text,
                "\"([A-Za-z0-9_\\-]+)\"\\s*:\\s*\\[\\s*(-?[0-9.]+)\\s*,\\s*(-?[0-9.]+)\\s*,\\s*(-?[0-9.]+)\\s*,\\s*(-?[0-9.]+)\\s*\\]");
            for (int i = 0; i < matches.Count; i++)
            {
                var m = matches[i];
                if (float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                    float.TryParse(m.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float w) &&
                    float.TryParse(m.Groups[5].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float h))
                {
                    map[m.Groups[1].Value] = new Rect(x, y, w, h);
                }
            }
            return map;
        }
    }
}
