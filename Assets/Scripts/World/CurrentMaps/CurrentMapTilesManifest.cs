using System;
using System.Collections.Generic;
using MmorpgClient.World.Tianyong;
using UnityEngine;

namespace MmorpgClient.World.CurrentMaps
{
    /// <summary>正式地图运行分片清单（schemaVersion 2，1024×1024 formal_runtime_tiles）。</summary>
    [Serializable]
    public sealed class CurrentMapTilesManifest
    {
        public int schemaVersion;
        public string deliveryStatus;
        public bool hasAlpha;
        public string key;
        public uint sceneId;
        public string layoutSha256;
        public string revision;
        public string appearance;
        public string resourceRoot;
        public int columns;
        public int rows;
        public int tilePixels;
        public CityTileWorldRect worldRect;
        public MapDeliveryRect effectiveWorldRect;
        public MapDeliveryRect imageRect;
        public MapDeliveryRect artImageRect;
        public bool renderFullCanvas;
        public int referenceWidth;
        public int referenceHeight;
        public string sourceKind;
        public MapDerivedCanvasSource derivedCanvasSource;
        public Entry[] tiles;

        [Serializable]
        public sealed class Entry
        {
            public int row;
            public int column;
            public string resourcePath;
            public string sha256;
            public long bytes;
            public string nativeSha256;
            public int nativePixels;
            public MapTileDerivedSource derivedFrom;
        }

        [Serializable]
        private sealed class LayoutSource
        {
            public int schemaVersion;
            public string key;
            public uint sceneId;
            public string layoutSha256;
            public string revision;
            public string appearance;
            public string artStatus;
            public CityTileWorldRect worldRect;
            public MapDeliveryRect effectiveWorldRect;
        }

        public Rect WorldRect => worldRect;
        public Rect EffectiveWorldRect => new Rect(effectiveWorldRect.x, effectiveWorldRect.y, effectiveWorldRect.width, effectiveWorldRect.height);
        public bool HasArtImageRect => artImageRect.x != 0f || artImageRect.y != 0f || artImageRect.width != 0f || artImageRect.height != 0f;
        public MapDeliveryRect ActiveArtImageRect => HasArtImageRect ? artImageRect : imageRect;
        public Rect RenderWorldRect
        {
            get
            {
                if (renderFullCanvas) return WorldRect;
                if (!HasArtImageRect || columns < 1 || rows < 1 || tilePixels < 1) return EffectiveWorldRect;
                double scale = (double)worldRect.width / ((double)columns * tilePixels);
                float x = (float)(worldRect.x + artImageRect.x * scale);
                float y = (float)(worldRect.y + worldRect.height - (artImageRect.y + artImageRect.height) * scale);
                return new Rect(x, y, (float)(artImageRect.width * scale), (float)(artImageRect.height * scale));
            }
        }
        private MapDeliveryRect DeliveryWorldRect => new MapDeliveryRect
        { x = worldRect.x, y = worldRect.y, width = worldRect.width, height = worldRect.height };

        public static CurrentMapTilesManifest Parse(string expectedKey, string sourceJson, string manifestJson,
            string expectedResourceRoot = null, string expectedRevision = null, string expectedAppearance = null)
        {
            var source = JsonUtility.FromJson<LayoutSource>(sourceJson);
            var manifest = JsonUtility.FromJson<CurrentMapTilesManifest>(manifestJson);
            if (source == null || source.schemaVersion != 2 ||
                source.key != expectedKey || !IsSha256(source.layoutSha256))
                throw new InvalidOperationException("Source identity or SHA of the current layout is invalid.");
            if (manifest == null) throw new InvalidOperationException("Current map tile manifest is empty.");
            if (manifest.schemaVersion != 2)
                throw new InvalidOperationException("Map source and tile manifest versions differ; schemaVersion 2 is required.");
            if (source.artStatus != "formal_tiles_overview" ||
                source.revision != manifest.revision || source.appearance != manifest.appearance ||
                (Rect)source.worldRect != manifest.WorldRect ||
                !SameRect(source.effectiveWorldRect, manifest.effectiveWorldRect) ||
                expectedResourceRoot != manifest.resourceRoot || expectedRevision != manifest.revision ||
                expectedAppearance != manifest.appearance)
                throw new InvalidOperationException("New formal map must match the selected appearance, revision, source and effective bounds.");
            if (!manifest.Validate(expectedKey, source.sceneId, source.layoutSha256, out var error))
                throw new InvalidOperationException("Current map tile manifest is invalid: " + error);
            return manifest;
        }

        public bool Validate(string expectedKey, uint expectedSceneId, string expectedLayoutSha, out string error)
        {
            error = null;
            if (schemaVersion != 2 || deliveryStatus != "formal_runtime_tiles")
                error = "schemaVersion 2 and formal_runtime_tiles are required.";
            else if (expectedSceneId == 0 || key != expectedKey || sceneId != expectedSceneId)
                error = "Tiles do not match the identity of the current map.";
            else if (!IsSha256(layoutSha256) || !IsSha256(expectedLayoutSha) ||
                     !string.Equals(layoutSha256, expectedLayoutSha, StringComparison.OrdinalIgnoreCase))
                error = "Tiles must be bound to layoutSha256 of the current source.json.";
            else if (string.IsNullOrWhiteSpace(revision) || !MapDeliveryContract.IsAppearance(appearance) ||
                     !MapDeliveryContract.IsResourcePath(resourceRoot, true))
                error = "New map revision, appearance or resource directory is invalid.";
            else if (renderFullCanvas && HasArtImageRect)
                error = "Full-canvas rendering and explicit artImageRect are mutually exclusive.";
            else if (renderFullCanvas && (!DeliveryWorldRect.Contains(effectiveWorldRect) ||
                     imageRect.x != 0 || imageRect.y != 0 ||
                     imageRect.width != (long)columns * tilePixels || imageRect.height != (long)rows * tilePixels))
                error = "Full-canvas art must fill the tile raster and contain the effective gameplay bounds.";
            else if (HasArtImageRect && (!artImageRect.Valid ||
                     !new MapDeliveryRect { width = columns * (float)tilePixels, height = rows * (float)tilePixels }.Contains(artImageRect)))
                error = "Explicit artImageRect must be valid and stay inside the tile raster.";
            else if ((error = MapDeliveryContract.ValidateGeometry(columns, rows, tilePixels,
                     DeliveryWorldRect, renderFullCanvas ? DeliveryWorldRect : effectiveWorldRect,
                     imageRect, referenceWidth, referenceHeight)) != null) { }
            else if (tiles == null || tiles.Length != columns * rows)
                error = "New formal maps require a complete tile set; previews cannot fill gaps.";
            else
            {
                bool multiSourceDerived = string.Equals(sourceKind, MapDeliveryContract.MultiSourceDerivedCanvasKind, StringComparison.Ordinal);
                bool singleNative = string.IsNullOrEmpty(sourceKind) ||
                    string.Equals(sourceKind, MapDeliveryContract.SingleNativeSourceKind, StringComparison.Ordinal);
                if (!multiSourceDerived && !singleNative)
                {
                    error = "Unsupported tile source type.";
                    return false;
                }
                var activeArtRect = ActiveArtImageRect;
                int derivedRefW = HasArtImageRect ? (int)Math.Round(artImageRect.width) : referenceWidth;
                int derivedRefH = HasArtImageRect ? (int)Math.Round(artImageRect.height) : referenceHeight;
                if (multiSourceDerived)
                {
                    error = MapDeliveryContract.ValidateDerivedCanvasSource(derivedCanvasSource, tilePixels, activeArtRect,
                        derivedRefW, derivedRefH);
                    if (error != null) return false;
                }
                var occupied = new HashSet<int>();
                foreach (var tile in tiles)
                {
                    if (tile == null || tile.row < 1 || tile.row > rows || tile.column < 1 || tile.column > columns ||
                        !occupied.Add((tile.row - 1) * columns + tile.column - 1))
                    { error = "Tile coordinates are out of range or duplicated."; break; }
                    var expectedPath = $"{resourceRoot}tiles/r{tile.row:00}_c{tile.column:00}";
                    if (tile.resourcePath != expectedPath || !IsSha256(tile.sha256) || tile.bytes <= 0)
                    { error = "Tile path, source SHA or byte size is invalid."; break; }
                    if (multiSourceDerived)
                    {
                        if (!string.IsNullOrEmpty(tile.nativeSha256) || tile.nativePixels != 0)
                        { error = "Tiles derived from multiple sources must not claim a single native hash or pixel size."; break; }
                        error = MapDeliveryContract.ValidateDerivedTileSource(tile.derivedFrom, derivedCanvasSource,
                            tile.row, tile.column, tilePixels, activeArtRect, tile.sha256);
                        if (error != null) break;
                    }
                    else if (!IsSha256(tile.nativeSha256) || tile.nativePixels < tilePixels)
                    { error = "1024 runtime derivatives must keep the identity of the highest actual native source."; break; }
                }
            }
            return error == null;
        }

        public Rect TileWorldRect(int row, int column)
        {
            var bounds = WorldRect;
            // 清单从西北开始编号。先按整图比例用double计算共享分界，再一次转float；
            // 14格的单格宽高不能精确表示，先取float格长再相乘会把最后一行推出世界边界。
            float west = column == 1 ? bounds.xMin :
                (float)(worldRect.x + (double)worldRect.width * (column - 1) / columns);
            float east = column == columns ? bounds.xMax :
                (float)(worldRect.x + (double)worldRect.width * column / columns);
            float south = row == rows ? bounds.yMin :
                (float)(worldRect.y + worldRect.height - (double)worldRect.height * row / rows);
            float north = row == 1 ? bounds.yMax :
                (float)(worldRect.y + worldRect.height - (double)worldRect.height * (row - 1) / rows);
            return Rect.MinMaxRect(west, south, east, north);
        }

        public static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F')) return false;
            return true;
        }

        private static bool SameRect(MapDeliveryRect a, MapDeliveryRect b)
            => a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height;
    }
}
