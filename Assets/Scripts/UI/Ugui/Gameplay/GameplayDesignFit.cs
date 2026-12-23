using System;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>One scale for the entire approved composition, in both Edit Mode capture and the live game.</summary>
    [ExecuteAlways]
    public sealed class GameplayDesignFit : MonoBehaviour
    {
        private RectTransform _rect;
        internal bool SuppressAutoFit;
        private void Awake() { _rect = (RectTransform)transform; Fit(); }
        private void OnEnable() => Fit();
        private void OnRectTransformDimensionsChange() => Fit();
        private void LateUpdate() => Fit();

        public float CurrentTargetScale()
        {
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return 1f;
            return QdaoMaster1to1Fit.ComputeScale(parent.rect.width, parent.rect.height, 1932f, 814f, 1840f, 814f);
        }

        public void Fit()
        {
            if (SuppressAutoFit) return;
            if (_rect == null) _rect = transform as RectTransform;
            if (_rect == null || !(_rect.parent is RectTransform parent)) return;
            float scale = QdaoMaster1to1Fit.ComputeScale(parent.rect.width, parent.rect.height, 1932f, 814f, 1840f, 814f);
            if (scale > 0 && Math.Abs(_rect.localScale.x - scale) > .0001f) _rect.localScale = new UnityEngine.Vector3(scale, scale, 1);
        }
    }
}
