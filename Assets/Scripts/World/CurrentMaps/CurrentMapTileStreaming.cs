using System;
using System.Collections.Generic;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    using Vector3 = UnityEngine.Vector3;

    /// <summary>在新布局底图上按需覆盖已完成分片；缺片不阻断进图或其它分片。</summary>
    [DisallowMultipleComponent]
    public sealed class CurrentMapTileStreaming : MonoBehaviour
    {
        // 桌面端放宽至 80 片以覆盖拉远/宽屏视口下的 1024/2048 切片与预取，避免边缘回退低清总览；移动端与 WebGL 保持 12 片显存护栏。
        public const int DesktopMaxResidentAndPendingTiles = 80;
        public const int CompactMaxResidentAndPendingTiles = 12;
        public static int MaxResidentAndPendingTiles =>
            Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer
                ? CompactMaxResidentAndPendingTiles
                : DesktopMaxResidentAndPendingTiles;
        public const int MaxConcurrentLoads = 4;
        private const float GroundHeight = -.04f;
        private const float ReleaseDelay = 2f;
        private const float RetryDelay = 10f;

        private sealed class Lease
        {
            public string Path;
            public ResourceRequest Request;
            public Texture2D Texture;
            public int References;
            public bool Completed;
        }

        private sealed class Tile
        {
            public CurrentMapTilesManifest.Entry Entry;
            public Rect Rect;
            public Lease Lease;
            public GameObject Quad;
            public Material Material;
            public float LastWanted;
            public float RetryAfter;
            public bool Wanted;
            public bool Visible;
            public float Score;
        }

        private struct PooledQuad
        {
            public GameObject Quad;
            public MeshRenderer Renderer;
        }

        // 请求不可取消。无引用的在途请求仍占全局预算，完成后立即释放，跨图不会突破上限。
        private static readonly Dictionary<string, Lease> Cache = new(StringComparer.Ordinal);
        private readonly Stack<PooledQuad> _quadPool = new();
        private readonly Stack<Material> _materialPool = new();
        private Tile[] _tiles = Array.Empty<Tile>();
        private readonly List<Tile> _ranked = new();
        private readonly List<int> _candidates = new();
        private CurrentMapHexTileIndex _hexIndex;
        private Matrix4x4 _hexIndexTransform;
        private Vector2? _focusPoint;
        private Vector2 _prefetchAnchor;
        private Vector2 _prefetchDirection;
        private bool _hasPrefetchAnchor;
        public CurrentMapTilesManifest Manifest { get; private set; }
        public int ResidentTileCount { get; private set; }
        public int PendingTileCount { get; private set; }
        /// <summary>实际相机视域的分片计数；供验收区分底图回退和运行分片就绪。</summary>
        public int VisibleTileCount
        {
            get { int count = 0; foreach (var tile in _tiles) if (tile.Visible) count++; return count; }
        }
        public string[] LoadedVisibleTilePaths
        {
            get
            {
                var paths = new List<string>();
                foreach (var tile in _tiles)
                    if (tile.Visible && tile.Quad != null && tile.Quad.activeInHierarchy &&
                        tile.Material != null && tile.Lease?.Texture != null &&
                        tile.Material.mainTexture == tile.Lease.Texture)
                        paths.Add(tile.Entry.resourcePath);
                return paths.ToArray();
            }
        }
        public static int GlobalLeaseCount => Cache.Count;
        public static int GlobalPendingCount
        {
            get { int count = 0; foreach (var lease in Cache.Values) if (!lease.Completed) count++; return count; }
        }

        public void Configure(string key)
            => Configure(CurrentMapCatalog.Find(key));

        public void Configure(CurrentMapDefinition definition)
        {
            ReleaseAll();
            if (definition == null) return;
            string key = definition.Key;
            string assetKey = definition.AssetKey;
            string root = definition.ResourceFolder;
            var manifestText = Resources.Load<TextAsset>(root + "tiles");
            if (manifestText == null) return;
            try
            {
                var source = Resources.Load<TextAsset>(root + "source");
                if (source == null) throw new InvalidOperationException("source.json of the current layout is missing.");
                Prepare(CurrentMapTilesManifest.Parse(assetKey, source.text, manifestText.text,
                    definition.IsModern ? root : null, definition.IsModern ? definition.Revision : null,
                    definition.IsModern ? definition.Appearance : null));
            }
            catch (Exception error)
            { Debug.LogError($"[CurrentMapTiles] {key}: {error.Message} Keeping the current base map."); }
        }

        private void Prepare(CurrentMapTilesManifest manifest)
        {
            ClearPools();
            Manifest = manifest;
            _hasPrefetchAnchor = false;
            _prefetchDirection = Vector2.zero;
            _focusPoint = null;
            _tiles = new Tile[manifest.tiles.Length];
            for (int i = 0; i < _tiles.Length; i++)
                _tiles[i] = new Tile { Entry = manifest.tiles[i], Rect = manifest.TileWorldRect(manifest.tiles[i].row, manifest.tiles[i].column) };
            RebuildHexIndex(Matrix4x4.identity);
        }

        private void RebuildHexIndex(Matrix4x4 localToWorld)
        {
            // 只索引原有 16×16 / 14×14 分片的矩形元数据，不加载图片或重切整张地图。
            var rectangles = new Rect[_tiles.Length];
            for (int i = 0; i < _tiles.Length; i++) rectangles[i] = _tiles[i].Rect;
            _hexIndex = new CurrentMapHexTileIndex(rectangles, localToWorld);
            _hexIndexTransform = localToWorld;
        }

        public void Tick(Camera camera, Vector3? worldFocus = null)
        {
            if (Manifest == null || camera == null || !isActiveAndEnabled || !TryGetView(camera, out var view)) return;
            var localToWorld = transform.localToWorldMatrix;
            if (_hexIndexTransform != localToWorld) RebuildHexIndex(localToWorld);
            if (worldFocus.HasValue)
            {
                var local = transform.InverseTransformPoint(worldFocus.Value);
                _focusPoint = new Vector2(local.x, local.z);
            }
            else _focusPoint = null;
            TickView(view, Time.unscaledTime);
        }

        private void TickView(Rect view, float now)
        {
            UpdateCompleted(now);
            SelectTiles(view, now);
            foreach (var tile in _tiles)
                if (!tile.Wanted && tile.Lease != null && now - tile.LastWanted >= ReleaseDelay) Release(tile);
            foreach (var tile in _ranked)
            {
                if (!tile.Wanted || tile.Lease != null) continue;
                try
                {
                    MakeRoomForVisibleTile(tile, view.center);
                    var lease = Acquire(tile.Entry.resourcePath);
                    if (lease == null) continue;
                    tile.Lease = lease;
                    tile.LastWanted = now;
                }
                catch (Exception error)
                {
                    tile.RetryAfter = now + RetryDelay;
                    Debug.LogError($"[CurrentMapTiles] Tile request failed: {tile.Entry.resourcePath}: {error.Message}");
                }
            }
            ResidentTileCount = PendingTileCount = 0;
            foreach (var tile in _tiles)
            {
                if (tile.Quad != null) ResidentTileCount++;
                if (tile.Lease != null && !tile.Lease.Completed) PendingTileCount++;
            }
        }

        private void SelectTiles(Rect view, float now)
        {
            _ranked.Clear();
            float width = Manifest.worldRect.width / Manifest.columns;
            float height = Manifest.worldRect.height / Manifest.rows;
            UpdatePrefetchDirection(view.center, Math.Min(width, height));
            // 预取锚点对准视口前沿而非中心，宽屏下优先加载即将入画的前进方向分片，避免移动露底图发糊。
            var prefetchCenter = view.center + new Vector2(
                _prefetchDirection.x * (view.width * 0.5f + width * 0.5f),
                _prefetchDirection.y * (view.height * 0.5f + height * 0.5f));
            var renderRect = Manifest.RenderWorldRect;
            foreach (var tile in _tiles)
            {
                tile.Wanted = false;
                tile.Visible = tile.Rect.Overlaps(view) && tile.Rect.Overlaps(renderRect);
            }
            var queryView = view;
            if (_prefetchDirection.sqrMagnitude > 0.0001f)
            {
                float leadX = _prefetchDirection.x * width;
                float leadY = _prefetchDirection.y * height;
                queryView = Rect.MinMaxRect(
                    view.xMin + Mathf.Min(0f, leadX),
                    view.yMin + Mathf.Min(0f, leadY),
                    view.xMax + Mathf.Max(0f, leadX),
                    view.yMax + Mathf.Max(0f, leadY));
            }
            _hexIndex.Query(queryView, _focusPoint ?? view.center, _candidates);
            foreach (int index in _candidates)
            {
                var tile = _tiles[index];
                if (tile.RetryAfter > now || !tile.Rect.Overlaps(renderRect)) continue;
                bool visible = tile.Visible;
                // 六边形确定候选区域，纹理预算独立计数；可见块优先，再预取前进方向的邻片。
                float distance = (tile.Rect.center - (visible ? view.center : prefetchCenter)).sqrMagnitude;
                // 同优先级已驻留块有小幅滞回，避免相机在排名分界附近抖动时反复卸载。
                tile.Score = distance * (tile.Lease == null ? 1f : .85f) + (visible ? 0f : 100000000f);
                _ranked.Add(tile);
            }
            _ranked.Sort((a, b) =>
            {
                int score = a.Score.CompareTo(b.Score);
                return score != 0 ? score : string.CompareOrdinal(a.Entry.resourcePath, b.Entry.resourcePath);
            });
            for (int i = 0; i < Math.Min(MaxResidentAndPendingTiles, _ranked.Count); i++)
            { _ranked[i].Wanted = true; _ranked[i].LastWanted = now; }
        }

        private bool MakeRoomForVisibleTile(Tile requested, Vector2 viewCenter)
        {
            if (!requested.Visible || Cache.Count < MaxResidentAndPendingTiles ||
                GlobalPendingCount >= MaxConcurrentLoads || Cache.ContainsKey(requested.Entry.resourcePath)) return false;
            Tile victim = null;
            float farthest = float.NegativeInfinity;
            foreach (var tile in _tiles)
            {
                // 只有真正能释放预算的独占完成块可以提前让位；在途请求和其它地图引用继续计数。
                if (tile.Wanted || tile.Lease == null || !tile.Lease.Completed || tile.Lease.References != 1) continue;
                float score = (tile.Rect.center - viewCenter).sqrMagnitude + (tile.Visible ? 0f : 100000000f);
                if (score <= farthest) continue;
                victim = tile;
                farthest = score;
            }
            if (victim == null) return false;
            // 无压力时仍保留两秒滞后；满额时新可见块不应被已不需要的完成块挡住。
            Release(victim);
            return true;
        }

        private void UpdatePrefetchDirection(Vector2 center, float tileSpan)
        {
            if (!_hasPrefetchAnchor)
            {
                _prefetchAnchor = center;
                _hasPrefetchAnchor = true;
                return;
            }
            var delta = center - _prefetchAnchor;
            // 累积移动超过一小段格宽才换方向，避免相机微抖导致邻片反复替换。
            if (delta.sqrMagnitude < tileSpan * tileSpan * .0025f) return;
            // 传送不代表持续前进方向，落点先按距离预取。
            _prefetchDirection = delta.sqrMagnitude > tileSpan * tileSpan * 4f ? Vector2.zero : delta.normalized;
            _prefetchAnchor = center;
        }

        private void UpdateCompleted(float now)
        {
            foreach (var tile in _tiles)
            {
                if (tile.Lease == null || !tile.Lease.Completed || tile.Quad != null) continue;
                var texture = tile.Lease.Texture;
                var expectedFormat = Manifest.hasAlpha ? TextureFormat.RGBA32 : TextureFormat.RGB24;
                if (texture == null || texture.width != Manifest.tilePixels || texture.height != Manifest.tilePixels ||
                    texture.format != expectedFormat || texture.mipmapCount != 1)
                {
                    Debug.LogError($"[CurrentMapTiles] Tile is missing or imported in the wrong format: {tile.Entry.resourcePath}; keeping the current base map.");
                    Release(tile);
                    tile.RetryAfter = now + RetryDelay;
                    continue;
                }
                try { CreateQuad(tile, texture); }
                catch (Exception error)
                {
                    Debug.LogError($"[CurrentMapTiles] Failed to create tile: {tile.Entry.resourcePath}: {error.Message}");
                    Release(tile);
                    tile.RetryAfter = now + RetryDelay;
                }
            }
        }

        private bool TryGetView(Camera camera, out Rect view)
        {
            var plane = new Plane(transform.up, transform.TransformPoint(new Vector3(0f, GroundHeight, 0f)));
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int corner = 0; corner < 4; corner++)
            {
                var ray = camera.ViewportPointToRay(new Vector3(corner & 1, corner >> 1, 0f));
                if (!plane.Raycast(ray, out float distance)) { view = default; return false; }
                var point = transform.InverseTransformPoint(ray.GetPoint(distance));
                var flat = new Vector2(point.x, point.z);
                min = Vector2.Min(min, flat);
                max = Vector2.Max(max, flat);
            }
            view = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        /// <summary>
        /// 按地图有效像素边界裁剪运行块渲染矩形与 UV；对落入 RGB24 透明填充区的裁切边内缩半纹素，
        /// 避免双线性采样混入填充区黑色像素，同时保持图块内部拼缝精确对齐。
        /// 测试程序集没有 InternalsVisibleTo，所以公开供 EditMode 单测直接校验。
        /// </summary>
        public static bool TryComputeEffectiveTileQuad(Rect tileRect, Rect effectiveWorldRect, int tilePixels,
            out Rect quadRect, out Vector2 uvOffset, out Vector2 uvScale)
        {
            if (tileRect.width <= 0f || tileRect.height <= 0f || tilePixels < 1)
            {
                quadRect = default;
                uvOffset = Vector2.zero;
                uvScale = Vector2.one;
                return false;
            }
            if (effectiveWorldRect.width <= 0f || effectiveWorldRect.height <= 0f)
            {
                quadRect = tileRect;
                uvOffset = Vector2.zero;
                uvScale = Vector2.one;
                return true;
            }
            float xMin = Mathf.Max(tileRect.xMin, effectiveWorldRect.xMin);
            float xMax = Mathf.Min(tileRect.xMax, effectiveWorldRect.xMax);
            float yMin = Mathf.Max(tileRect.yMin, effectiveWorldRect.yMin);
            float yMax = Mathf.Min(tileRect.yMax, effectiveWorldRect.yMax);
            if (xMax <= xMin || yMax <= yMin)
            {
                quadRect = default;
                uvOffset = Vector2.zero;
                uvScale = Vector2.one;
                return false;
            }
            quadRect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            float uMin = Mathf.Clamp01((xMin - tileRect.xMin) / tileRect.width);
            float uMax = Mathf.Clamp01((xMax - tileRect.xMin) / tileRect.width);
            float vMin = Mathf.Clamp01((yMin - tileRect.yMin) / tileRect.height);
            float vMax = Mathf.Clamp01((yMax - tileRect.yMin) / tileRect.height);
            float halfTexel = 0.5f / tilePixels;
            float epsX = tileRect.width * (0.01f / tilePixels);
            float epsY = tileRect.height * (0.01f / tilePixels);
            if (xMin > tileRect.xMin + epsX) uMin = Mathf.Min(uMax, uMin + halfTexel);
            if (xMax < tileRect.xMax - epsX) uMax = Mathf.Max(uMin, uMax - halfTexel);
            if (yMin > tileRect.yMin + epsY) vMin = Mathf.Min(vMax, vMin + halfTexel);
            if (yMax < tileRect.yMax - epsY) vMax = Mathf.Max(vMin, vMax - halfTexel);
            uvOffset = new Vector2(uMin, vMin);
            uvScale = new Vector2(uMax - uMin, vMax - vMin);
            return true;
        }

        private void CreateQuad(Tile tile, Texture2D texture)
        {
            if (!TryComputeEffectiveTileQuad(tile.Rect, Manifest.RenderWorldRect, Manifest.tilePixels,
                out var quadRect, out var uvOffset, out var uvScale))
            {
                Release(tile);
                return;
            }
            // 透明分片使用不依赖 unity_SpriteColor 的 URP 透明混合着色器并置于 Geometry+1，
            // 确保覆盖同在 Geometry 队列的透明底图且仍早于角色透明层。
            int queue = (int)UnityEngine.Rendering.RenderQueue.Geometry + (Manifest.hasAlpha ? 1 : 0);
            var quadName = $"CurrentMapTile_r{tile.Entry.row:00}_c{tile.Entry.column:00}";
            Material material = PopPooledMaterial();
            if (material != null)
            {
                material.name = quadName;
                material.mainTexture = texture;
                material.renderQueue = queue;
            }
            else
            {
                material = CurrentMapSurfaceMaterial.Create(quadName, texture, Manifest.hasAlpha, queue);
            }
            CurrentMapSurfaceMaterial.ApplyGroundLayerSeparation(material, Manifest.appearance);
            material.mainTextureOffset = uvOffset;
            material.mainTextureScale = uvScale;

            GameObject quad;
            MeshRenderer renderer;
            if (TryPopPooledQuad(out var pooled))
            {
                quad = pooled.Quad;
                renderer = pooled.Renderer;
                quad.SetActive(true);
            }
            else
            {
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var collider = quad.GetComponent<Collider>();
                if (collider != null)
                {
                    collider.enabled = false;
                    DestroyOwned(collider);
                }
                renderer = quad.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            tile.Quad = quad;
            quad.name = quadName;
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(quadRect.center.x, GroundHeight, quadRect.center.y);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(quadRect.width, quadRect.height, 1f);
            tile.Material = material;
            renderer.sharedMaterial = tile.Material;
        }

        private Material PopPooledMaterial()
        {
            while (_materialPool.Count > 0)
            {
                var candidate = _materialPool.Pop();
                if (candidate != null) return candidate;
            }
            return null;
        }

        private bool TryPopPooledQuad(out PooledQuad pooled)
        {
            while (_quadPool.Count > 0)
            {
                pooled = _quadPool.Pop();
                if (pooled.Quad != null && pooled.Renderer != null) return true;
            }
            pooled = default;
            return false;
        }

        private void ClearPools()
        {
            while (_quadPool.Count > 0) DestroyOwned(_quadPool.Pop().Quad);
            while (_materialPool.Count > 0)
            {
                var mat = _materialPool.Pop();
                if (mat != null) mat.mainTexture = null;
                DestroyOwned(mat);
            }
        }

        private static Lease Acquire(string path)
        {
            if (Cache.TryGetValue(path, out var shared)) { shared.References++; return shared; }
            if (Cache.Count >= MaxResidentAndPendingTiles || GlobalPendingCount >= MaxConcurrentLoads) return null;
            var lease = new Lease { Path = path, References = 1 };
            Cache.Add(path, lease);
            try
            {
                lease.Request = Resources.LoadAsync<Texture2D>(path);
                lease.Request.completed += _ =>
                {
                    lease.Texture = lease.Request.asset as Texture2D;
                    lease.Completed = true;
                    lease.Request = null;
                    Evict(lease);
                };
            }
            catch { Cache.Remove(path); throw; }
            return lease;
        }

        private static void Evict(Lease lease)
        {
            if (lease.References != 0 || !lease.Completed) return;
            Cache.Remove(lease.Path);
            if (lease.Texture != null) Resources.UnloadAsset(lease.Texture);
            lease.Texture = null;
        }

        private void Release(Tile tile)
        {
            if (tile.Material != null)
            {
                tile.Material.mainTexture = null;
                _materialPool.Push(tile.Material);
            }
            if (tile.Quad != null)
            {
                tile.Quad.SetActive(false);
                if (tile.Quad.TryGetComponent<MeshRenderer>(out var renderer))
                {
                    renderer.sharedMaterial = null;
                    _quadPool.Push(new PooledQuad { Quad = tile.Quad, Renderer = renderer });
                }
                else
                {
                    DestroyOwned(tile.Quad);
                }
            }
            tile.Quad = null;
            tile.Material = null;
            if (tile.Lease == null) return;
            tile.Lease.References--;
            Evict(tile.Lease);
            tile.Lease = null;
        }

        public void ReleaseAll()
        {
            foreach (var tile in _tiles) Release(tile);
            ClearPools();
            _tiles = Array.Empty<Tile>();
            _ranked.Clear();
            _candidates.Clear();
            _hexIndex = null;
            _focusPoint = null;
            Manifest = null;
            ResidentTileCount = PendingTileCount = 0;
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }

        private void OnDestroy() => ReleaseAll();
    }
}
