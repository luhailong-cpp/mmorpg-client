using System;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>
    /// 隔离预览目录 Assets/Resources/World/ShowcasePreview/ 的无损 RGBA32 贴图导入器。
    /// 方案 1（16K 40×2048px 分片）禁用 mipmap 防止独立瓦片边缝渗色；
    /// 方案 2（HD-2D v2 底盘与透明物件）启用 Trilinear + mipmap 保证缩放平滑。
    /// </summary>
    [InitializeOnLoad]
    public sealed class YunyinComparisonPreviewImporter : AssetPostprocessor
    {
        private const string PreviewRoot = "Assets/Resources/World/ShowcasePreview/";
        private const string Plan1TileSegment = "/Plan1_16K/tiles/";

        static YunyinComparisonPreviewImporter()
        {
            // 若新图先于本脚本编译被 Unity 用默认压缩/Repeat 导入，首次域重载自动修正一次。
            EditorApplication.delayCall += EnsureImportedSettings;
        }

        private static bool IsPreviewTexture(string path)
            => !string.IsNullOrEmpty(path) &&
               path.StartsWith(PreviewRoot, StringComparison.OrdinalIgnoreCase) &&
               path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        private static bool IsPlan1Tile(string path)
            => path.IndexOf(Plan1TileSegment, StringComparison.OrdinalIgnoreCase) >= 0;

        private void OnPreprocessTexture()
        {
            if (!IsPreviewTexture(assetPath)) return;
            ApplySettings((TextureImporter)assetImporter, IsPlan1Tile(assetPath));
        }

        private static void ApplySettings(TextureImporter importer, bool isPlan1Tile)
        {
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.maxTextureSize = 2048;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = isPlan1Tile ? FilterMode.Bilinear : FilterMode.Trilinear;
            importer.mipmapEnabled = !isPlan1Tile;
            importer.anisoLevel = isPlan1Tile ? 1 : 4;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;

            var defaults = importer.GetDefaultPlatformTextureSettings();
            defaults.maxTextureSize = 2048;
            defaults.format = TextureImporterFormat.RGBA32;
            defaults.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(defaults);

            foreach (var platform in new[] { "Standalone", "Android", "iPhone", "WebGL" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                settings.overridden = false;
                importer.SetPlatformTextureSettings(settings);
            }
        }

        private static void EnsureImportedSettings()
        {
            if (Application.isPlaying || !AssetDatabase.IsValidFolder(PreviewRoot.TrimEnd('/'))) return;
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { PreviewRoot.TrimEnd('/') });
            int fixedCount = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!IsPreviewTexture(path)) continue;
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;
                    bool isPlan1 = IsPlan1Tile(path);
                    bool wantMipmap = !isPlan1;
                    var defaults = importer.GetDefaultPlatformTextureSettings();
                    bool needsFix =
                        importer.maxTextureSize != 2048 ||
                        importer.wrapMode != TextureWrapMode.Clamp ||
                        importer.mipmapEnabled != wantMipmap ||
                        importer.textureCompression != TextureImporterCompression.Uncompressed ||
                        !importer.alphaIsTransparency ||
                        defaults.format != TextureImporterFormat.RGBA32;
                    if (!needsFix) continue;
                    ApplySettings(importer, isPlan1);
                    importer.SaveAndReimport();
                    fixedCount++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (fixedCount > 0)
                Debug.Log($"[YunyinComparisonPreviewImporter] Updated {fixedCount} ShowcasePreview textures to lossless RGBA32.");
        }
    }
}
