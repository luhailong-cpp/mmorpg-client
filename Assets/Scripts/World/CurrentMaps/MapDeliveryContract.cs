using System;
using System.Collections.Generic;

namespace MmorpgClient.World.CurrentMaps
{
    /// <summary>Portable delivery rules shared by the runtime and offline validation.</summary>
    public static class MapDeliveryContract
    {
        public const int RuntimeTilePixels = 1024;
        public const int RuntimeTilePixels2048 = 2048;
        public const int MaximumTiles = 288;
        public const string ResourceRoot = "World/QdaoMaps20261102/";
        public const string CatalogPath = ResourceRoot + "catalog";
        public const string SingleNativeSourceKind = "single_native_source";
        public const string MultiSourceDerivedCanvasKind = "multi_source_derived_canvas";

        public static bool IsSupportedRuntimeTilePixels(int tilePixels)
            => tilePixels == RuntimeTilePixels || tilePixels == RuntimeTilePixels2048;

        public static bool IsAppearance(string value)
            => value == "normal" || value == "spring" || value == "lantern" || value == "mid-autumn";

        public static bool IsSha256(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F')) return false;
            return true;
        }

        public static bool IsResourcePath(string value, bool folder = false)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith(ResourceRoot, StringComparison.Ordinal) ||
                value.Contains("//") || value.EndsWith("/", StringComparison.Ordinal) != folder) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') &&
                    c != '/' && c != '-' && c != '_') return false;
            return value.Length > ResourceRoot.Length;
        }

        public static bool IsKey(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') &&
                    c != '-' && c != '_') return false;
            return true;
        }

        public static string ValidateGeometry(int columns, int rows, int tilePixels,
            MapDeliveryRect world, MapDeliveryRect effective, MapDeliveryRect image,
            int referenceWidth, int referenceHeight)
        {
            if (columns < 1 || rows < 1 || (long)columns * rows > MaximumTiles)
                return "A positive rectangular grid of at most 288 tiles is required; axes are not fixed.";
            if (!IsSupportedRuntimeTilePixels(tilePixels)) return "New runtime tiles must be 1024 or 2048 square.";
            if (!world.Valid || !effective.Valid || !image.Valid || !world.Contains(effective))
                return "Finite positive world/effective/image rectangles are required.";
            var raster = new MapDeliveryRect { width = columns * (float)tilePixels, height = rows * (float)tilePixels };
            if (!raster.Contains(image)) return "The effective image rectangle must stay inside the tile raster.";
            double tileWidth = world.width / columns, tileHeight = world.height / rows;
            if (Math.Abs(tileWidth - tileHeight) > Math.Max(tileWidth, tileHeight) * .00001)
                return "Square artwork tiles must not stretch in world space.";
            double scale = tileWidth / tilePixels;
            double x = world.x + image.x * scale;
            // Image rectangles use north-west pixel coordinates; world y denotes Unity Z south edge.
            double y = world.y + world.height - (image.y + image.height) * scale;
            double tolerance = Math.Max(Math.Max(world.width, world.height) * .00001, scale);
            if (Math.Abs(effective.x - x) > tolerance || Math.Abs(effective.y - y) > tolerance ||
                Math.Abs(effective.width - image.width * scale) > tolerance ||
                Math.Abs(effective.height - image.height * scale) > tolerance)
                return "Effective image and world rectangles must use the same uniform scale.";
            if (referenceWidth < 1 || referenceHeight < 1 ||
                Math.Abs((double)image.width * referenceHeight - (double)image.height * referenceWidth) >
                Math.Max(referenceWidth, referenceHeight))
                return "The full reference aspect ratio must be preserved within one edge pixel.";
            return null;
        }

        public static bool IsRelativeEvidencePath(string value)
        {
            if (string.IsNullOrEmpty(value) || value.StartsWith("/", StringComparison.Ordinal) ||
                value.EndsWith("/", StringComparison.Ordinal) || value.Contains("//") || value.Contains(".."))
                return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') &&
                    c != '/' && c != '-' && c != '_' && c != '.')
                    return false;
            return true;
        }

        public static string ValidateDerivedCanvasSource(MapDerivedCanvasSource source, int tilePixels,
            MapDeliveryRect imageRect, int referenceWidth, int referenceHeight)
        {
            if (source == null)
                return "Multi-source derived tile manifests require derivedCanvasSource.";
            if (!IsRelativeEvidencePath(source.artMasterPath) || !IsSha256(source.artMasterSha256) ||
                source.artMasterWidth < 1 || source.artMasterHeight < 1)
                return "Multi-source derived canvas requires valid art master path, SHA-256 and dimensions.";
            if (referenceWidth < 1 || referenceHeight < 1 ||
                Math.Abs((double)source.artMasterWidth * referenceHeight - (double)source.artMasterHeight * referenceWidth) >
                Math.Max(referenceWidth, referenceHeight))
                return "Derived art master aspect ratio must match reference dimensions within one edge pixel.";
            if (!IsRelativeEvidencePath(source.scaledMasterPath) || !IsSha256(source.scaledMasterSha256) ||
                source.scaledMasterWidth < 1 || source.scaledMasterHeight < 1)
                return "Multi-source derived canvas requires valid scaled master path, SHA-256 and dimensions.";
            int imageWidth = (int)Math.Round(imageRect.width);
            int imageHeight = (int)Math.Round(imageRect.height);
            if (Math.Abs(imageRect.width - imageWidth) > 0.0001f || Math.Abs(imageRect.height - imageHeight) > 0.0001f ||
                source.scaledMasterWidth != imageWidth || source.scaledMasterHeight != imageHeight)
                return "Derived scaled master dimensions must match integer imageRect width and height.";
            if (source.generationRecords == null || source.generationRecords.Length == 0)
                return "Multi-source derived canvas requires at least one real native generation record.";
            var seenRecords = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in source.generationRecords)
            {
                if (record == null || !IsRelativeEvidencePath(record.recordPath) || !seenRecords.Add(record.recordPath) ||
                    !IsSha256(record.nativeSha256) || record.nativeWidth < 1 || record.nativeHeight < 1 ||
                    Math.Max(record.nativeWidth, record.nativeHeight) < RuntimeTilePixels)
                    return "Each derived generation record requires a unique relative path, SHA-256 and native dimensions.";
                if (string.Equals(record.nativeSha256, source.scaledMasterSha256, StringComparison.OrdinalIgnoreCase))
                    return "Scaled export master SHA-256 must not masquerade as a native generation receipt.";
            }
            return null;
        }

        public static string ValidateDerivedTileSource(MapTileDerivedSource derived, MapDerivedCanvasSource canvas,
            int row, int column, int tilePixels, MapDeliveryRect imageRect, string tileSha256)
        {
            if (derived == null || canvas == null)
                return "Each derived runtime tile requires derivedFrom metadata.";
            if (!IsSha256(derived.masterSha256) ||
                !string.Equals(derived.masterSha256, canvas.scaledMasterSha256, StringComparison.OrdinalIgnoreCase))
                return "Derived tile masterSha256 must match derivedCanvasSource.scaledMasterSha256.";
            if (string.Equals(derived.masterSha256, tileSha256, StringComparison.OrdinalIgnoreCase))
                return "Derived tile SHA-256 must not masquerade as the scaled master SHA-256.";
            if (string.IsNullOrWhiteSpace(derived.operation))
                return "Derived tile requires a non-empty derivation operation.";
            int imgX0 = (int)Math.Round(imageRect.x);
            int imgY0 = (int)Math.Round(imageRect.y);
            int imgX1 = imgX0 + canvas.scaledMasterWidth;
            int imgY1 = imgY0 + canvas.scaledMasterHeight;
            int tileX0 = (column - 1) * tilePixels;
            int tileY0 = (row - 1) * tilePixels;
            int tileX1 = tileX0 + tilePixels;
            int tileY1 = tileY0 + tilePixels;
            int interX0 = Math.Max(tileX0, imgX0);
            int interY0 = Math.Max(tileY0, imgY0);
            int interX1 = Math.Min(tileX1, imgX1);
            int interY1 = Math.Min(tileY1, imgY1);
            int expectedW = Math.Max(0, interX1 - interX0);
            int expectedH = Math.Max(0, interY1 - interY0);
            int expectedX = expectedW > 0 ? interX0 - imgX0 : 0;
            int expectedY = expectedH > 0 ? interY0 - imgY0 : 0;
            var rect = derived.sourcePixelRect;
            if (rect.x != expectedX || rect.y != expectedY || rect.width != expectedW || rect.height != expectedH)
                return "Derived tile sourcePixelRect does not match its intersection with imageRect.";
            long expectedEffective = (long)expectedW * expectedH;
            long totalPixels = (long)tilePixels * tilePixels;
            if (derived.effectivePixels != expectedEffective || derived.paddingPixels < 0 ||
                derived.effectivePixels + derived.paddingPixels != totalPixels)
                return "Derived tile effectivePixels and paddingPixels must sum to tilePixels squared.";
            return null;
        }
    }

    [Serializable]
    public struct MapPixelRect
    {
        public int x, y, width, height;
    }

    [Serializable]
    public sealed class MapGenerationRecord
    {
        public string recordPath, nativeSha256;
        public int nativeWidth, nativeHeight;
    }

    [Serializable]
    public sealed class MapDerivedCanvasSource
    {
        public string artMasterPath, artMasterSha256;
        public int artMasterWidth, artMasterHeight;
        public string scaledMasterPath, scaledMasterSha256;
        public int scaledMasterWidth, scaledMasterHeight;
        public MapGenerationRecord[] generationRecords;
    }

    [Serializable]
    public sealed class MapTileDerivedSource
    {
        public string masterSha256, operation;
        public MapPixelRect sourcePixelRect;
        public long effectivePixels, paddingPixels;
    }

    [Serializable]
    public struct MapDeliveryRect
    {
        public float x, y, width, height;
        public bool Valid => Finite(x) && Finite(y) && Finite(width) && Finite(height) &&
            Finite(x + width) && Finite(y + height) && width > 0 && height > 0;
        public bool Contains(MapDeliveryRect other) => Valid && other.Valid && other.x >= x && other.y >= y &&
            other.x + other.width <= x + width && other.y + other.height <= y + height;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [Serializable]
    public sealed class MapDeliveryCatalog
    {
        public int schemaVersion;
        public MapDeliveryRegistration[] maps;

        public void Validate()
        {
            if (schemaVersion != 2 || maps == null) throw new InvalidOperationException("Map delivery catalog requires schemaVersion2 and maps.");
            var scenes = new HashSet<uint>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var map in maps)
            {
                if (map == null) throw new InvalidOperationException("Null map registration.");
                map.Validate();
                if (!scenes.Add(map.sceneId) || !keys.Add(map.key)) throw new InvalidOperationException("Duplicate map identity or sceneId.");
            }
        }
    }

    [Serializable]
    public sealed class MapDeliveryRegistration
    {
        public string key, name, revision, defaultAppearance, plan2SceneSha256;
        public uint sceneId;
        // 临时复用已有正式图资产（如新主城出图前 sceneId=1 复用碧渊水宫），缺省与 key/sceneId 一致。
        public string assetKey;
        public uint assetSceneId;
        // Client-only identities are not authoritative server scene registrations.
        public bool clientOnly;
        public MapAppearanceDelivery[] appearances;

        // Earlier schemaVersion2 catalogs did not serialize a default and selected normal.
        // A holiday-only formal delivery must opt in explicitly rather than invent normal art.
        public string DefaultAppearance => string.IsNullOrEmpty(defaultAppearance) ? "normal" : defaultAppearance;
        public string AssetKey => string.IsNullOrEmpty(assetKey) ? key : assetKey;
        public uint AssetSceneId => assetSceneId != 0 ? assetSceneId : sceneId;

        public void Validate()
        {
            if (sceneId == 0 || !MapDeliveryContract.IsKey(key) || string.IsNullOrWhiteSpace(name) ||
                !MapDeliveryContract.IsKey(revision) || appearances == null || appearances.Length == 0)
                throw new InvalidOperationException("Map identity, authoritative sceneId, revision and appearances are required.");
            if (!string.IsNullOrEmpty(plan2SceneSha256) &&
                (!MapDeliveryContract.IsSha256(plan2SceneSha256) || appearances.Length != 1 || !string.IsNullOrEmpty(assetKey)))
                throw new InvalidOperationException("A signed Plan 2 delivery needs one dedicated map and appearance.");
            if (!string.IsNullOrEmpty(assetKey) && !MapDeliveryContract.IsKey(assetKey))
                throw new InvalidOperationException("Invalid shared map assetKey.");
            if (!string.IsNullOrEmpty(assetKey) && assetSceneId == 0)
                throw new InvalidOperationException("Shared map assetKey requires non-zero assetSceneId.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var roots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var appearance in appearances)
            {
                if (appearance == null || !MapDeliveryContract.IsAppearance(appearance.id) || !ids.Add(appearance.id) ||
                    !roots.Add(appearance.resourceRoot ?? "") ||
                    appearance.artStatus != "formal_art_delivery" ||
                    !MapDeliveryContract.IsResourcePath(appearance.resourceRoot, true) ||
                    !MapDeliveryContract.IsSha256(appearance.layoutSha256) || appearance.resourceRoot !=
                        MapDeliveryContract.ResourceRoot + AssetKey + "/" + revision + "/" + appearance.id + "/" + appearance.layoutSha256 + "/")
                    throw new InvalidOperationException("Only explicit source-bound formal appearances can enter the runtime catalog.");
            }
            if (!MapDeliveryContract.IsAppearance(DefaultAppearance) || !ids.Contains(DefaultAppearance))
                throw new InvalidOperationException("The default appearance must be an explicitly delivered formal appearance.");
        }

        public MapAppearanceDelivery Find(string id)
        {
            foreach (var appearance in appearances ?? Array.Empty<MapAppearanceDelivery>())
                if (appearance.id == id) return appearance;
            return null;
        }

        public MapDeliveryRegistration Snapshot()
        {
            var copy = new MapDeliveryRegistration { key = key, name = name, revision = revision, sceneId = sceneId,
                assetKey = assetKey, assetSceneId = assetSceneId,
                clientOnly = clientOnly,
                defaultAppearance = defaultAppearance, plan2SceneSha256 = plan2SceneSha256,
                appearances = new MapAppearanceDelivery[appearances.Length] };
            for (int i = 0; i < appearances.Length; i++)
            {
                var value = appearances[i];
                copy.appearances[i] = new MapAppearanceDelivery { id = value.id, resourceRoot = value.resourceRoot,
                    layoutSha256 = value.layoutSha256, artStatus = value.artStatus };
            }
            return copy;
        }
    }

    [Serializable]
    public sealed class MapAppearanceDelivery
    {
        public string id, resourceRoot, layoutSha256, artStatus;
    }
}
