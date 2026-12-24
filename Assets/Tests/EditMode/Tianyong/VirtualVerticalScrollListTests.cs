using System.Collections.Generic;
using MmorpgClient.UI.Ugui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.Tests.EditMode.Tianyong
{
    public sealed class VirtualVerticalScrollListTests
    {
        [Test]
        public void FixedRangeDirectThresholdBindsAllSmallListsAndVirtualizesLargeLists()
        {
            VirtualScrollRange.ComputeFixedRange(
                itemCount: 10, itemHeight: 98f, spacing: 10f, topPadding: 6f,
                scrollOffset: 0f, viewportHeight: 366f, overscan: 2, directThreshold: 12,
                out int smallFirst, out int smallLast);
            Assert.That(smallFirst, Is.EqualTo(0));
            Assert.That(smallLast, Is.EqualTo(9));

            VirtualScrollRange.ComputeFixedRange(
                itemCount: 238, itemHeight: 98f, spacing: 10f, topPadding: 6f,
                scrollOffset: 0f, viewportHeight: 660f, overscan: 2, directThreshold: 12,
                out int largeFirst, out int largeLast);
            Assert.That(largeFirst, Is.EqualTo(0));
            Assert.That(largeLast, Is.EqualTo(8));

            VirtualScrollRange.ComputeFixedRange(
                itemCount: 238, itemHeight: 98f, spacing: 10f, topPadding: 6f,
                scrollOffset: 10800f, viewportHeight: 660f, overscan: 2, directThreshold: 12,
                out int midFirst, out int midLast);
            Assert.That(midFirst, Is.InRange(96, 99));
            Assert.That(midLast - midFirst + 1, Is.LessThanOrEqualTo(12));
        }

        [Test]
        public void VariableRangeBinarySearchFindsExactVisibleWindow()
        {
            const int count = 120;
            var tops = new float[count];
            var heights = new float[count];
            float y = 4f;
            for (int i = 0; i < count; i++)
            {
                tops[i] = y;
                heights[i] = (i % 3 == 0) ? 140f : 98f;
                y += heights[i] + 10f;
            }

            VirtualScrollRange.ComputeVariableRange(
                tops, heights, scrollOffset: tops[50], viewportHeight: 492f,
                overscan: 2, directThreshold: 12, out int first, out int last);
            Assert.That(first, Is.EqualTo(48));
            Assert.That(last, Is.InRange(55, 58));
        }

        [Test]
        public void FixedVirtualListReusesSmallSlotPoolAcross240Items()
        {
            var canvasGo = new GameObject("VirtualListTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var vp = QdaoUguiFactory.CreateRect("Viewport", canvasGo.transform, 0f, 0f, 594f, 660f);
                vp.gameObject.AddComponent<RectMask2D>();
                var content = QdaoUguiFactory.CreateRect("Content", vp, 0f, 0f, 594f, 660f);
                var scroll = vp.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = vp;
                scroll.content = content;
                scroll.vertical = true;
                scroll.horizontal = false;

                int created = 0, recycled = 0;
                var boundIndices = new HashSet<int>();
                var list = new VirtualFixedList<RectTransform>(
                    scroll, content,
                    itemHeight: 98f, spacing: 10f, topPadding: 6f, bottomPadding: 12f,
                    rowX: 6f, contentWidth: 594f, minViewportHeight: 660f,
                    createSlot: (parent, poolIndex) =>
                    {
                        created++;
                        return QdaoUguiFactory.CreateRect("Slot_" + poolIndex, parent, 6f, 0f, 580f, 98f);
                    },
                    bindSlot: (slot, dataIndex) =>
                    {
                        slot.name = "Item_" + dataIndex;
                        boundIndices.Add(dataIndex);
                    },
                    recycleSlot: slot =>
                    {
                        recycled++;
                        slot.gameObject.SetActive(false);
                    },
                    getSlotRect: slot => slot);

                list.Refresh(240);
                Assert.That(created, Is.LessThanOrEqualTo(12));
                Assert.That(list.ActiveSlotCount, Is.LessThanOrEqualTo(12));
                Assert.That(list.FirstVisibleIndex, Is.EqualTo(0));

                // 滚动到中段应复用池槽，不再无限新建 GameObject
                list.SetVerticalNormalizedPosition(0.5f);
                Assert.That(list.FirstVisibleIndex, Is.GreaterThan(100));
                Assert.That(list.TotalPoolSlotCount, Is.LessThanOrEqualTo(14));
                Assert.That(recycled, Is.GreaterThan(0));

                // 滚动到底部应能覆盖末项 239
                list.SetVerticalNormalizedPosition(0f);
                Assert.That(list.LastVisibleIndex, Is.EqualTo(239));
                Assert.That(list.TryGetActiveSlot(239, out var lastSlot), Is.True);
                Assert.That(lastSlot.name, Is.EqualTo("Item_239"));

                list.Dispose();
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void DynamicVirtualListOnlyMountsVisibleRows()
        {
            var canvasGo = new GameObject("DynamicListTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var vp = QdaoUguiFactory.CreateRect("Viewport", canvasGo.transform, 0f, 0f, 800f, 400f);
                var content = QdaoUguiFactory.CreateRect("Content", vp, 0f, 0f, 800f, 400f);
                var scroll = vp.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = vp;
                scroll.content = content;
                scroll.vertical = true;
                scroll.horizontal = false;

                var dynamicList = new VirtualDynamicList(scroll, content);
                dynamicList.SetFixed(100, 100f, 0f, 0f, 0f, 800f, 400f,
                    (rowRoot, index) => QdaoUguiFactory.CreateRect("Row_" + index, rowRoot, 0f, 0f, 800f, 100f));

                Assert.That(dynamicList.ActiveRowCount, Is.LessThanOrEqualTo(10));
                Assert.That(content.childCount, Is.LessThanOrEqualTo(10));

                content.anchoredPosition = new Vector2(0f, 5000f);
                dynamicList.SyncNow();
                Assert.That(dynamicList.FirstVisibleIndex, Is.InRange(47, 50));
                Assert.That(dynamicList.ActiveRowCount, Is.LessThanOrEqualTo(10));

                dynamicList.Dispose();
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }
    }
}
