using MmorpgClient.Game.WorldTravel;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui.Gameplay
{
    /// <summary>
    /// 支持不规则多边形精确点击命中的 uGUI Image（不开启 Texture Read/Write，零显存翻倍，WebGL2 / App 通用）。
    /// 点击不规则城市轮廓之外的透明区域自动穿透，不误触相邻城市。
    /// </summary>
    public sealed class IrregularPolygonImage : Image
    {
        private float[] _normalizedPolygon;

        public float[] NormalizedPolygon => _normalizedPolygon;

        public void SetNormalizedPolygon(float[] flatPolygon)
        {
            _normalizedPolygon = flatPolygon;
        }

        public override bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!base.IsRaycastLocationValid(screenPoint, eventCamera)) return false;
            if (_normalizedPolygon == null || _normalizedPolygon.Length < 6) return true;

            var rect = rectTransform.rect;
            if (rect.width <= 0.001f || rect.height <= 0.001f) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var localPoint))
                return false;

            float normX = (localPoint.x - rect.xMin) / rect.width;
            float normY = (rect.yMax - localPoint.y) / rect.height;
            return WorldMapIrregularPolygonHitTest.ContainsPoint(normX, normY, _normalizedPolygon);
        }
    }
}
