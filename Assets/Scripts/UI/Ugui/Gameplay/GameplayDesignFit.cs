using System;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>One scale for the entire approved composition, in both Edit Mode capture and the live game.</summary>
    [ExecuteAlways]
    public sealed class GameplayDesignFit : MonoBehaviour
    {
        private RectTransform _rect;
        private bool _appliedSafeOffset;
        private bool _subscribed;
        internal bool SuppressAutoFit;
        private void Awake() { _rect = (RectTransform)transform; Fit(); }
        private void OnEnable()
        {
            if (!_subscribed)
            {
                Viewport.ViewportProfileService.OnViewportChanged += HandleViewportChanged;
                _subscribed = true;
            }
            Fit();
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
        private void OnRectTransformDimensionsChange() => Fit();
        private void LateUpdate() => Fit();
        private void HandleViewportChanged(Viewport.ViewportSnapshot _) => Fit();

        public float CurrentTargetScale()
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return 1f;
            Evaluate(parent, out float scale, out _, out _);
            return scale;
        }

        public void Fit()
        {
            if (SuppressAutoFit) return;
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return;
            Evaluate(parent, out float scale, out Vector2 offset, out bool useSafeOffset);
            if (scale > 0 && Math.Abs(_rect.localScale.x - scale) > .0001f)
                _rect.localScale = new UnityEngine.Vector3(scale, scale, 1);

            bool centered = Mathf.Abs(_rect.anchorMin.x - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMin.y - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMax.x - 0.5f) <= 0.001f
                && Mathf.Abs(_rect.anchorMax.y - 0.5f) <= 0.001f;
            if (centered)
            {
                if (useSafeOffset)
                {
                    if (Vector2.SqrMagnitude(_rect.anchoredPosition - offset) > 0.01f)
                        _rect.anchoredPosition = offset;
                    _appliedSafeOffset = true;
                }
                else if (_appliedSafeOffset)
                {
                    _rect.anchoredPosition = Vector2.zero;
                    _appliedSafeOffset = false;
                }
            }
        }

        private static void Evaluate(RectTransform parent, out float scale, out Vector2 offset, out bool useSafeOffset)
        {
            offset = Vector2.zero;
            useSafeOffset = false;
            float pw = parent.rect.width;
            float ph = parent.rect.height;
            var snap = Viewport.ViewportProfileService.Current;
            var canvas = parent.GetComponentInParent<Canvas>();
            RectTransform rootCanvasRt = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;

            if (Viewport.UiSafeFrame.TryComputeParentModalSafeFrame(snap, parent, rootCanvasRt, out var safeFrame))
            {
                scale = QdaoMaster1to1Fit.ComputeScale(
                    safeFrame.SafeTopLeftRect.width,
                    safeFrame.SafeTopLeftRect.height,
                    1932f, 814f,
                    snap.IsPortrait ? 1896f : 1840f,
                    880f);
                offset = safeFrame.CenterOffset;
                useSafeOffset = true;
                return;
            }

            scale = QdaoMaster1to1Fit.ComputeScale(pw, ph, 1932f, 814f, 1840f, 814f);
        }
    }
}
