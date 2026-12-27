using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.UI.Viewport
{
    using Transform = UnityEngine.Transform;
    using Vector3 = UnityEngine.Vector3;

    /// <summary>
    /// 非破坏式横竖同树重排几何快照器：
    /// 在首次改动任意 RectTransform 前自动记录其横屏原始锚点、位置、尺寸与缩放；
    /// 切回横屏时逐节点精确还原，保证既有横屏 1:1 像素基准与延迟创建节点零漂移。
    /// </summary>
    public sealed class PortraitLayoutSnapshot
    {
        private readonly struct RectState
        {
            public readonly Vector2 AnchorMin;
            public readonly Vector2 AnchorMax;
            public readonly Vector2 Pivot;
            public readonly Vector2 AnchoredPosition;
            public readonly Vector2 SizeDelta;
            public readonly Vector3 LocalScale;

            public RectState(RectTransform rt)
            {
                AnchorMin = rt.anchorMin;
                AnchorMax = rt.anchorMax;
                Pivot = rt.pivot;
                AnchoredPosition = rt.anchoredPosition;
                SizeDelta = rt.sizeDelta;
                LocalScale = rt.localScale;
            }

            public void ApplyTo(RectTransform rt)
            {
                rt.anchorMin = AnchorMin;
                rt.anchorMax = AnchorMax;
                rt.pivot = Pivot;
                rt.anchoredPosition = AnchoredPosition;
                rt.sizeDelta = SizeDelta;
                rt.localScale = LocalScale;
            }
        }

        private readonly Dictionary<RectTransform, RectState> _states = new Dictionary<RectTransform, RectState>(64);

        public int CapturedCount => _states.Count;

        public void CaptureOnce(RectTransform rt)
        {
            if (rt == null || _states.ContainsKey(rt)) return;
            _states[rt] = new RectState(rt);
        }

        public void CaptureSubtreeOnce(Transform root)
        {
            if (root == null) return;
            var rects = root.GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < rects.Length; i++)
                CaptureOnce(rects[i]);
        }

        public void RestoreAll()
        {
            if (_states.Count == 0) return;
            List<RectTransform> dead = null;
            foreach (var kv in _states)
            {
                if (kv.Key == null)
                {
                    dead ??= new List<RectTransform>();
                    dead.Add(kv.Key);
                    continue;
                }
                kv.Value.ApplyTo(kv.Key);
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                    _states.Remove(dead[i]);
            }
        }

        public void PlaceTopLeft(RectTransform rt, float x, float y, float width, float height)
        {
            if (rt == null) return;
            CaptureOnce(rt);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            rt.localScale = Vector3.one;
        }

        public void PlaceCentered(RectTransform rt, float width, float height, float offsetX = 0f, float offsetY = 0f, float scale = 1f)
        {
            if (rt == null) return;
            CaptureOnce(rt);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(offsetX, offsetY);
            rt.sizeDelta = new Vector2(width, height);
            rt.localScale = new Vector3(scale, scale, 1f);
        }

        public void PlaceStretch(RectTransform rt, float inset = 0f)
        {
            if (rt == null) return;
            CaptureOnce(rt);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            rt.localScale = Vector3.one;
        }
    }
}
