using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using MmorpgClient.World.CurrentMaps;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>处理 QdaoMaps20261102 正式地图分片与总览底图导入设置。</summary>
    public sealed class CurrentMapTileImporter : AssetPostprocessor
    {
        public static bool IsTilePath(string path) => IsModernTilePath(path);

        public static bool IsModernTilePath(string path)
        {
            const string prefix = "Assets/Resources/";
            return path != null && path.StartsWith(prefix, StringComparison.Ordinal) &&
                path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && path.Contains("/tiles/") &&
                MapDeliveryContract.IsResourcePath(path.Substring(prefix.Length, path.Length - prefix.Length - 4));
        }

        public static bool IsModernLayoutPath(string path)
        {
            const string prefix = "Assets/Resources/";
            return path != null && path.StartsWith(prefix, StringComparison.Ordinal) &&
                path.EndsWith("/layout.png", StringComparison.Ordinal) &&
                MapDeliveryContract.IsResourcePath(path.Substring(prefix.Length, path.Length - prefix.Length - 4));
        }

        private static CurrentMapTilesManifest TryReadManifest(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(dir)) return null;
            if (dir.EndsWith("/tiles", StringComparison.OrdinalIgnoreCase))
                dir = Path.GetDirectoryName(dir)?.Replace('\\', '/');
            string manifestPath = string.IsNullOrEmpty(dir) ? null : dir + "/tiles.json";
            // A signed Plan 2 layout declares its alpha in source.json without a legacy tile set.
            if (!File.Exists(manifestPath) && IsModernLayoutPath(assetPath))
                manifestPath = dir + "/source.json";
            if (string.IsNullOrEmpty(manifestPath) || !File.Exists(manifestPath)) return null;
            return JsonUtility.FromJson<CurrentMapTilesManifest>(File.ReadAllText(manifestPath));
        }

        /// <summary>按同目录 tiles.json 声明决定是否保留透明通道；未声明的既有地图保持 RGB24 不变。</summary>
        public static bool ResolveHasAlpha(string assetPath)
        {
            var manifest = TryReadManifest(assetPath);
            return manifest != null && manifest.hasAlpha;
        }

        /// <summary>按同目录 tiles.json 声明决定运行分片原尺寸（支持 1024 或 2048，缺省 1024）。</summary>
        public static int ResolveTilePixels(string assetPath)
        {
            var manifest = TryReadManifest(assetPath);
            return manifest != null && MapDeliveryContract.IsSupportedRuntimeTilePixels(manifest.tilePixels)
                ? manifest.tilePixels
                : MapDeliveryContract.RuntimeTilePixels;
        }

        private void OnPreprocessTexture()
        {
            bool modernLayout = IsModernLayoutPath(assetPath);
            if (!IsTilePath(assetPath) && !modernLayout) return;
            var importer = (TextureImporter)assetImporter;
            bool hasAlpha = ResolveHasAlpha(assetPath);
            int pixels = modernLayout ? 8192 : ResolveTilePixels(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.maxTextureSize = pixels;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            // 当前独立分片没有 mip 边缘扩展，不能由 Unity 自动生成独立 mip 后声称接缝通过。
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = hasAlpha;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            var defaults = importer.GetDefaultPlatformTextureSettings();
            defaults.maxTextureSize = pixels;
            defaults.format = hasAlpha ? TextureImporterFormat.RGBA32 : TextureImporterFormat.RGB24;
            defaults.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(defaults);
            foreach (var platform in new[] { "Standalone", "Android", "iPhone", "WebGL" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                settings.overridden = false;
                importer.SetPlatformTextureSettings(settings);
            }
        }
    }
}
