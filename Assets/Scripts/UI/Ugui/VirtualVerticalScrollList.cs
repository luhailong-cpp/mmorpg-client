using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MmorpgClient.UI.Ugui
{
    /// <summary>
    /// 等高纵向循环虚拟列表：只创建并复用「可见行数 + 缓冲」个槽位对象，滚动时 O(1) 增量回收与重绑，零 Destroy 抖动。
    /// 适用于长列表（易容形象、衣柜外观、邮件、技能等），WebGL2 / IL2CPP 单线程安全。
    /// </summary>
    public sealed class VirtualFixedList<TSlot> : IDisposable where TSlot : class
    {
        private readonly ScrollRect _scroll;
        private readonly RectTransform _content;
        private readonly Func<RectTransform, int, TSlot> _createSlot;
        private readonly Action<TSlot, int> _bindSlot;
        private readonly Action<TSlot> _recycleSlot;
        private readonly Func<TSlot, RectTransform> _getSlotRect;
        private readonly int _overscan;
        private readonly int _directThreshold;

        private readonly List<TSlot> _allSlots = new();
        private readonly Stack<TSlot> _freeSlots = new();
        private readonly Dictionary<int, TSlot> _activeByIndex = new();
        private readonly List<int> _recycleKeysBuffer = new();

        private int _itemCount;
        private float _itemHeight;
        private float _spacing;
        private float _topPadding;
        private float _bottomPadding;
        private float _rowX;
        private float _contentWidth;
        private float _minViewportHeight;

        private int _firstVisible = 0;
        private int _lastVisible = -1;
        private bool _disposed;

        public event Action<int, int> VisibleRangeChanged;

        public int ItemCount => _itemCount;
        public int FirstVisibleIndex => _firstVisible;
        public int LastVisibleIndex => _lastVisible;
        public int ActiveSlotCount => _activeByIndex.Count;
        public int TotalPoolSlotCount => _allSlots.Count;
        public IReadOnlyList<TSlot> PoolSlots => _allSlots;

        public VirtualFixedList(
            ScrollRect scroll,
            RectTransform content,
            float itemHeight,
            float spacing,
            float topPadding,
            float bottomPadding,
            float rowX,
            float contentWidth,
            float minViewportHeight,
            Func<RectTransform, int, TSlot> createSlot,
            Action<TSlot, int> bindSlot,
            Action<TSlot> recycleSlot,
            Func<TSlot, RectTransform> getSlotRect,
            int overscan = VirtualScrollRange.DefaultOverscan,
            int directThreshold = VirtualScrollRange.DefaultDirectThreshold)
        {
            _scroll = scroll ?? throw new ArgumentNullException(nameof(scroll));
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _createSlot = createSlot ?? throw new ArgumentNullException(nameof(createSlot));
            _bindSlot = bindSlot ?? throw new ArgumentNullException(nameof(bindSlot));
            _recycleSlot = recycleSlot;
            _getSlotRect = getSlotRect ?? throw new ArgumentNullException(nameof(getSlotRect));
            _overscan = Math.Max(0, overscan);
            _directThreshold = Math.Max(0, directThreshold);

            _itemHeight = Math.Max(1f, itemHeight);
            _spacing = Math.Max(0f, spacing);
            _topPadding = Math.Max(0f, topPadding);
            _bottomPadding = Math.Max(0f, bottomPadding);
            _rowX = rowX;
            _contentWidth = Math.Max(1f, contentWidth);
            _minViewportHeight = Math.Max(1f, minViewportHeight);

            _scroll.onValueChanged.AddListener(OnScrollChanged);
        }

        public void SetLayout(
            float itemHeight,
            float spacing,
            float topPadding,
            float bottomPadding,
            float rowX,
            float contentWidth,
            float minViewportHeight)
        {
            _itemHeight = Math.Max(1f, itemHeight);
            _spacing = Math.Max(0f, spacing);
            _topPadding = Math.Max(0f, topPadding);
            _bottomPadding = Math.Max(0f, bottomPadding);
            _rowX = rowX;
            _contentWidth = Math.Max(1f, contentWidth);
            _minViewportHeight = Math.Max(1f, minViewportHeight);
            if (_content != null)
                UpdateContentSizeAndClamp();
        }

        public void Refresh(int itemCount, bool rebindVisible = true)
        {
            if (_disposed || _scroll == null || _content == null) return;
            _itemCount = Math.Max(0, itemCount);
            UpdateContentSizeAndClamp();
            SyncVisibleRange(forceRebind: rebindVisible, notifyEvenIfSame: rebindVisible);
        }

        public void SetVerticalNormalizedPosition(float normalized)
        {
            if (_disposed || _scroll == null || _content == null) return;
            float clamped = Mathf.Clamp01(normalized);
            float viewH = ResolveViewportHeight();
            float maxScroll = Mathf.Max(0f, _content.sizeDelta.y - viewH);
            _scroll.velocity = Vector2.zero;
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, (1f - clamped) * maxScroll);
            _scroll.verticalNormalizedPosition = clamped;
            SyncVisibleRange(forceRebind: false, notifyEvenIfSame: false);
        }

        public void EnsureIndexVisible(int index)
        {
            if (_disposed || _scroll == null || _content == null || index < 0 || index >= _itemCount) return;
            float viewH = ResolveViewportHeight();
            float top = VirtualScrollRange.ComputeFixedItemTop(index, _itemHeight, _spacing, _topPadding);
            float bottom = top + _itemHeight;
            float pos = _content.anchoredPosition.y;
            if (top < pos) pos = top;
            else if (bottom > pos + viewH) pos = bottom - viewH;
            float maxScroll = Mathf.Max(0f, _content.sizeDelta.y - viewH);
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, Mathf.Clamp(pos, 0f, maxScroll));
            SyncVisibleRange(forceRebind: false, notifyEvenIfSame: false);
        }

        public bool TryGetActiveSlot(int index, out TSlot slot) => _activeByIndex.TryGetValue(index, out slot);

        public void RecycleAll()
        {
            if (_activeByIndex.Count == 0)
            {
                _firstVisible = 0;
                _lastVisible = -1;
                return;
            }
            _recycleKeysBuffer.Clear();
            foreach (var key in _activeByIndex.Keys) _recycleKeysBuffer.Add(key);
            for (int i = 0; i < _recycleKeysBuffer.Count; i++)
            {
                int idx = _recycleKeysBuffer[i];
                if (_activeByIndex.TryGetValue(idx, out var slot))
                {
                    _activeByIndex.Remove(idx);
                    _recycleSlot?.Invoke(slot);
                    _freeSlots.Push(slot);
                }
            }
            _firstVisible = 0;
            _lastVisible = -1;
        }

        public void ClearAndDestroyPool()
        {
            RecycleAll();
            for (int i = 0; i < _allSlots.Count; i++)
            {
                var rect = _getSlotRect(_allSlots[i]);
                if (rect == null) continue;
                var go = rect.gameObject;
                go.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }
            _allSlots.Clear();
            _freeSlots.Clear();
            _itemCount = 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_scroll != null) _scroll.onValueChanged.RemoveListener(OnScrollChanged);
            RecycleAll();
        }

        private void OnScrollChanged(Vector2 _)
        {
            if (_disposed || _scroll == null || _content == null) return;
            SyncVisibleRange(forceRebind: false, notifyEvenIfSame: false);
        }

        private float ResolveViewportHeight()
        {
            if (_scroll != null && _scroll.viewport != null)
            {
                float r = _scroll.viewport.rect.height;
                if (r > 1f) return r;
                float sd = _scroll.viewport.sizeDelta.y;
                if (sd > 1f) return sd;
            }
            return _minViewportHeight;
        }

        private void UpdateContentSizeAndClamp()
        {
            float viewH = ResolveViewportHeight();
            float contentH = VirtualScrollRange.ComputeFixedContentHeight(
                _itemCount, _itemHeight, _spacing, _topPadding, _bottomPadding, Mathf.Max(_minViewportHeight, viewH));
            _content.sizeDelta = new Vector2(_contentWidth, contentH);
            float maxScroll = Mathf.Max(0f, contentH - viewH);
            var pos = _content.anchoredPosition;
            if (pos.y > maxScroll)
                _content.anchoredPosition = new Vector2(pos.x, maxScroll);
            else if (pos.y < 0f)
                _content.anchoredPosition = new Vector2(pos.x, 0f);
        }

        private void SyncVisibleRange(bool forceRebind, bool notifyEvenIfSame)
        {
            if (_itemCount <= 0)
            {
                bool hadRange = _lastVisible >= _firstVisible;
                RecycleAll();
                if (hadRange || notifyEvenIfSame) VisibleRangeChanged?.Invoke(0, -1);
                return;
            }

            float viewH = ResolveViewportHeight();
            float scrollY = Mathf.Clamp(_content.anchoredPosition.y, 0f, Mathf.Max(0f, _content.sizeDelta.y - viewH));
            VirtualScrollRange.ComputeFixedRange(
                _itemCount, _itemHeight, _spacing, _topPadding,
                scrollY, viewH, _overscan, _directThreshold,
                out int first, out int last);

            bool rangeChanged = first != _firstVisible || last != _lastVisible;
            if (!forceRebind && !rangeChanged) return;

            // 先回收离屏槽位，使同一帧可复用释放出来的槽位对象
            _recycleKeysBuffer.Clear();
            foreach (var key in _activeByIndex.Keys)
            {
                if (key < first || key > last)
                    _recycleKeysBuffer.Add(key);
            }
            for (int i = 0; i < _recycleKeysBuffer.Count; i++)
            {
                int idx = _recycleKeysBuffer[i];
                var slot = _activeByIndex[idx];
                _activeByIndex.Remove(idx);
                _recycleSlot?.Invoke(slot);
                _freeSlots.Push(slot);
            }

            for (int i = first; i <= last; i++)
            {
                bool isNew = !_activeByIndex.TryGetValue(i, out var slot);
                if (isNew)
                {
                    if (_freeSlots.Count > 0)
                    {
                        slot = _freeSlots.Pop();
                    }
                    else
                    {
                        slot = _createSlot(_content, _allSlots.Count);
                        _allSlots.Add(slot);
                    }
                    _activeByIndex[i] = slot;
                }

                var rect = _getSlotRect(slot);
                if (rect != null)
                {
                    if (!rect.gameObject.activeSelf) rect.gameObject.SetActive(true);
                    float y = VirtualScrollRange.ComputeFixedItemTop(i, _itemHeight, _spacing, _topPadding);
                    rect.anchoredPosition = new Vector2(_rowX, -y);
                }

                if (isNew || forceRebind)
                    _bindSlot(slot, i);
            }

            _firstVisible = first;
            _lastVisible = last;
            if (rangeChanged || notifyEvenIfSame)
                VisibleRangeChanged?.Invoke(first, last);
        }
    }

    /// <summary>
    /// 轻量按需虚拟化列表：适用于变高列表（聊天消息、传闻）以及即时重建式面板里的多行列表（装备、技能抄录、装配技能池）。
    /// 只在 Content 中挂载当前可见窗口（+缓冲）的行容器，滚动时自动卸载离屏行并补建新进入行。
    /// </summary>
    public sealed class VirtualDynamicList : IDisposable
    {
        private readonly ScrollRect _scroll;
        private readonly RectTransform _content;
        private readonly int _overscan;
        private readonly int _directThreshold;

        private readonly Dictionary<int, RectTransform> _activeRows = new();
        private readonly List<int> _removeBuffer = new();

        private bool _isVariable;
        private int _count;
        private float _itemHeight;
        private float _spacing;
        private float _topPadding;
        private float _bottomPadding;
        private float _contentWidth;
        private float _minViewportHeight;

        private float[] _tops;
        private float[] _heights;
        private float _variableTotalHeight;

        private Action<RectTransform, int> _buildRow;
        private Action<int, RectTransform> _onRowRemoved;

        private int _firstVisible = 0;
        private int _lastVisible = -1;
        private bool _disposed;

        public int ActiveRowCount => _activeRows.Count;
        public int FirstVisibleIndex => _firstVisible;
        public int LastVisibleIndex => _lastVisible;

        public VirtualDynamicList(
            ScrollRect scroll,
            RectTransform content,
            int overscan = VirtualScrollRange.DefaultOverscan,
            int directThreshold = VirtualScrollRange.DefaultDirectThreshold)
        {
            _scroll = scroll ?? throw new ArgumentNullException(nameof(scroll));
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _overscan = Math.Max(0, overscan);
            _directThreshold = Math.Max(0, directThreshold);
            _scroll.onValueChanged.AddListener(OnScrollChanged);
        }

        public void SetFixed(
            int count,
            float itemHeight,
            float spacing,
            float topPadding,
            float bottomPadding,
            float contentWidth,
            float minViewportHeight,
            Action<RectTransform, int> buildRow,
            Action<int, RectTransform> onRowRemoved = null)
        {
            if (_disposed || _scroll == null || _content == null) return;
            ClearActiveRows();
            _isVariable = false;
            _count = Math.Max(0, count);
            _itemHeight = Math.Max(1f, itemHeight);
            _spacing = Math.Max(0f, spacing);
            _topPadding = Math.Max(0f, topPadding);
            _bottomPadding = Math.Max(0f, bottomPadding);
            _contentWidth = Math.Max(1f, contentWidth);
            _minViewportHeight = Math.Max(1f, minViewportHeight);
            _tops = null;
            _heights = null;
            _buildRow = buildRow;
            _onRowRemoved = onRowRemoved;

            float viewH = ResolveViewportHeight();
            float totalH = VirtualScrollRange.ComputeFixedContentHeight(
                _count, _itemHeight, _spacing, _topPadding, _bottomPadding, Mathf.Max(_minViewportHeight, viewH));
            _content.sizeDelta = new Vector2(_contentWidth, totalH);
            ClampScroll(totalH, viewH);
            SyncVisibleRange(force: true);
        }

        public void SetVariable(
            float[] itemTops,
            float[] itemHeights,
            float totalHeight,
            float contentWidth,
            float minViewportHeight,
            Action<RectTransform, int> buildRow,
            Action<int, RectTransform> onRowRemoved = null,
            bool preserveExistingRows = false)
        {
            if (_disposed || _scroll == null || _content == null) return;
            if (!preserveExistingRows) ClearActiveRows();
            _isVariable = true;
            _tops = itemTops;
            _heights = itemHeights;
            _count = itemTops != null && itemHeights != null ? Math.Min(itemTops.Length, itemHeights.Length) : 0;
            _variableTotalHeight = Math.Max(0f, totalHeight);
            _contentWidth = Math.Max(1f, contentWidth);
            _minViewportHeight = Math.Max(1f, minViewportHeight);
            _buildRow = buildRow;
            _onRowRemoved = onRowRemoved;

            float viewH = ResolveViewportHeight();
            float finalH = Mathf.Max(Mathf.Max(_minViewportHeight, viewH), _variableTotalHeight);
            _content.sizeDelta = new Vector2(_contentWidth, finalH);
            ClampScroll(finalH, viewH);
            SyncVisibleRange(force: true);
        }

        /// <summary>同步滚动位置后强制刷新可见窗（常用于恢复旧滚动条位置或定位到底部）。</summary>
        public void SyncNow()
        {
            if (_disposed || _scroll == null || _content == null) return;
            SyncVisibleRange(force: false);
        }

        public void ClearActiveRows()
        {
            if (_activeRows.Count == 0)
            {
                _firstVisible = 0;
                _lastVisible = -1;
                return;
            }
            _removeBuffer.Clear();
            foreach (var key in _activeRows.Keys) _removeBuffer.Add(key);
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                int idx = _removeBuffer[i];
                var rect = _activeRows[idx];
                _activeRows.Remove(idx);
                DestroyRow(idx, rect);
            }
            _firstVisible = 0;
            _lastVisible = -1;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_scroll != null) _scroll.onValueChanged.RemoveListener(OnScrollChanged);
            ClearActiveRows();
        }

        private void OnScrollChanged(Vector2 _)
        {
            if (_disposed || _scroll == null || _content == null) return;
            SyncVisibleRange(force: false);
        }

        private float ResolveViewportHeight()
        {
            if (_scroll != null && _scroll.viewport != null)
            {
                float r = _scroll.viewport.rect.height;
                if (r > 1f) return r;
                float sd = _scroll.viewport.sizeDelta.y;
                if (sd > 1f) return sd;
            }
            return _minViewportHeight;
        }

        private void ClampScroll(float contentHeight, float viewportHeight)
        {
            float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
            var pos = _content.anchoredPosition;
            if (pos.y > maxScroll)
                _content.anchoredPosition = new Vector2(pos.x, maxScroll);
            else if (pos.y < 0f)
                _content.anchoredPosition = new Vector2(pos.x, 0f);
        }

        private void SyncVisibleRange(bool force)
        {
            if (_count <= 0 || _buildRow == null)
            {
                ClearActiveRows();
                return;
            }

            float viewH = ResolveViewportHeight();
            float scrollY = Mathf.Clamp(_content.anchoredPosition.y, 0f, Mathf.Max(0f, _content.sizeDelta.y - viewH));

            int first, last;
            if (_isVariable)
            {
                VirtualScrollRange.ComputeVariableRange(
                    _tops, _heights, scrollY, viewH, _overscan, _directThreshold, out first, out last);
            }
            else
            {
                VirtualScrollRange.ComputeFixedRange(
                    _count, _itemHeight, _spacing, _topPadding, scrollY, viewH, _overscan, _directThreshold, out first, out last);
            }

            if (!force && first == _firstVisible && last == _lastVisible) return;

            _removeBuffer.Clear();
            foreach (var key in _activeRows.Keys)
            {
                if (key < first || key > last)
                    _removeBuffer.Add(key);
            }
            for (int i = 0; i < _removeBuffer.Count; i++)
            {
                int idx = _removeBuffer[i];
                var rect = _activeRows[idx];
                _activeRows.Remove(idx);
                DestroyRow(idx, rect);
            }

            for (int i = first; i <= last; i++)
            {
                if (_activeRows.TryGetValue(i, out var existing) && existing != null)
                {
                    float y = _isVariable ? _tops[i] : VirtualScrollRange.ComputeFixedItemTop(i, _itemHeight, _spacing, _topPadding);
                    float h = _isVariable ? _heights[i] : _itemHeight;
                    existing.anchoredPosition = new Vector2(0f, -y);
                    existing.sizeDelta = new Vector2(_contentWidth, h);
                    continue;
                }

                float top = _isVariable ? _tops[i] : VirtualScrollRange.ComputeFixedItemTop(i, _itemHeight, _spacing, _topPadding);
                float height = _isVariable ? _heights[i] : _itemHeight;
                var rowRoot = QdaoUguiFactory.CreateRect("VRow_" + i, _content, 0f, top, _contentWidth, height);
                _activeRows[i] = rowRoot;
                _buildRow(rowRoot, i);
            }

            _firstVisible = first;
            _lastVisible = last;
        }

        private void DestroyRow(int index, RectTransform row)
        {
            _onRowRemoved?.Invoke(index, row);
            if (row == null) return;
            var go = row.gameObject;
            go.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
