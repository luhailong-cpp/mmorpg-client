using System;
using System.Collections.Generic;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 纯 C# 虚拟滚动可见区间计算（不依赖 UnityEngine，便于单测与 WebGL2/IL2CPP 零分配复用）。
    /// 支持等高行（O(1)）与变高行（O(log N) 二分），并在条目数不超过直出阈值时直接全绑，兼容小列表与验收夹具。
    /// </summary>
    public static class VirtualScrollRange
    {
        public const int DefaultOverscan = 2;
        public const int DefaultDirectThreshold = 12;

        public static float ComputeFixedContentHeight(
            int itemCount,
            float itemHeight,
            float spacing,
            float topPadding,
            float bottomPadding,
            float minHeight)
        {
            if (itemCount <= 0)
                return Math.Max(0f, minHeight);
            float h = Math.Max(1f, itemHeight);
            float gap = Math.Max(0f, spacing);
            float total = Math.Max(0f, topPadding) + itemCount * h + Math.Max(0, itemCount - 1) * gap + Math.Max(0f, bottomPadding);
            return Math.Max(Math.Max(0f, minHeight), total);
        }

        public static float ComputeFixedItemTop(int index, float itemHeight, float spacing, float topPadding)
        {
            float stride = Math.Max(1f, itemHeight) + Math.Max(0f, spacing);
            return Math.Max(0f, topPadding) + Math.Max(0, index) * stride;
        }

        public static void ComputeFixedRange(
            int itemCount,
            float itemHeight,
            float spacing,
            float topPadding,
            float scrollOffset,
            float viewportHeight,
            int overscan,
            int directThreshold,
            out int firstIndex,
            out int lastIndex)
        {
            if (itemCount <= 0)
            {
                firstIndex = 0;
                lastIndex = -1;
                return;
            }
            if (directThreshold > 0 && itemCount <= directThreshold)
            {
                firstIndex = 0;
                lastIndex = itemCount - 1;
                return;
            }

            float h = Math.Max(1f, itemHeight);
            float gap = Math.Max(0f, spacing);
            float stride = h + gap;
            float padTop = Math.Max(0f, topPadding);
            float offset = Math.Max(0f, scrollOffset);
            float viewH = Math.Max(1f, viewportHeight);
            int extra = Math.Max(0, overscan);

            // 首可见项：底部 > offset，即 padTop + i * stride + h > offset
            float firstRaw = (offset - padTop - h) / stride;
            int firstVisible = firstRaw < 0f ? 0 : (int)Math.Floor(firstRaw) + 1;
            if (firstVisible < 0) firstVisible = 0;
            if (firstVisible >= itemCount) firstVisible = itemCount - 1;

            // 末可见项：顶部 < offset + viewH，即 padTop + i * stride < offset + viewH
            float viewBottom = offset + viewH;
            float lastRaw = (viewBottom - padTop) / stride;
            int lastVisible = lastRaw < 0f ? 0 : (int)Math.Floor(lastRaw);
            if (lastVisible >= itemCount) lastVisible = itemCount - 1;
            if (lastVisible < firstVisible) lastVisible = firstVisible;

            firstIndex = Math.Max(0, firstVisible - extra);
            lastIndex = Math.Min(itemCount - 1, lastVisible + extra);
        }

        public static void ComputeVariableRange(
            IReadOnlyList<float> itemTops,
            IReadOnlyList<float> itemHeights,
            float scrollOffset,
            float viewportHeight,
            int overscan,
            int directThreshold,
            out int firstIndex,
            out int lastIndex)
        {
            int count = itemTops != null && itemHeights != null
                ? Math.Min(itemTops.Count, itemHeights.Count)
                : 0;
            if (count <= 0)
            {
                firstIndex = 0;
                lastIndex = -1;
                return;
            }
            if (directThreshold > 0 && count <= directThreshold)
            {
                firstIndex = 0;
                lastIndex = count - 1;
                return;
            }

            float offset = Math.Max(0f, scrollOffset);
            float viewBottom = offset + Math.Max(1f, viewportHeight);
            int extra = Math.Max(0, overscan);

            // 二分查找首个 bottom > offset 的条目（itemTops 单调递增；允许极小重叠时再向左保底）
            int lo = 0, hi = count - 1, firstVisible = count - 1;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                float bottom = itemTops[mid] + Math.Max(1f, itemHeights[mid]);
                if (bottom > offset)
                {
                    firstVisible = mid;
                    hi = mid - 1;
                }
                else
                {
                    lo = mid + 1;
                }
            }

            // 二分查找最后一个 top < viewBottom 的条目
            lo = firstVisible;
            hi = count - 1;
            int lastVisible = firstVisible;
            while (lo <= hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (itemTops[mid] < viewBottom)
                {
                    lastVisible = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            firstIndex = Math.Max(0, firstVisible - extra);
            lastIndex = Math.Min(count - 1, lastVisible + extra);
        }
    }
}
