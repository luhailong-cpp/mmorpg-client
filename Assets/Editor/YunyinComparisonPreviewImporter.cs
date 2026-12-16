using System;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>
    /// 隔离预览目录 Assets/Resources/World/ShowcasePreview/ 的无损 RGBA32 贴图导入器。
    /// 方案 2 分片底图（Plan2_8K / Plan2_8K_WebGL / Plan2_16K 下所有 /tiles/ 分片）禁用 mipmap 防止独立瓦片边缝渗色；
    /// 方案 2（Plan2 / Plan2_4K / Plan2_HD2D 下底盘、微纹与透明物件）启用 Trilinear + mipmap 保证缩放平滑。
    /// </summary>
    [InitializeOnLoad]
    public sealed class YunyinComparisonPreviewImporter : AssetPostprocessor
    {
        private const string PreviewRoot = "Assets/Resources/World/ShowcasePreview/";

        static YunyinComparisonPreviewImporter()
        {
            EditorApplication.delayCall += EnsureImportedSettings;
        }

        private static bool IsPreviewTexture(string path)
            => !string.IsNullOrEmpty(path) &&
               path.StartsWith(PreviewRoot, StringComparison.OrdinalIgnoreCase) &&
               path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        private static bool IsTiledPlate(string path)
            => (path.IndexOf("/Plan2_8K/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Plan2_8K_WebGL/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Plan2_16K/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Plan2_16K_WebGL/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Plan2_32K/", StringComparison.OrdinalIgnoreCase) >= 0) &&
               path.IndexOf("/tiles/", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsMicroDetail(string path)
            => path.IndexOf("micro_detail", StringComparison.OrdinalIgnoreCase) >= 0;

        private static int ResolveMaxTextureSize(string path)
            => path.IndexOf("/Plan2_4K/", StringComparison.OrdinalIgnoreCase) >= 0 ? 4096 : 2048;

        private void OnPreprocessTexture()
        {
            if (!IsPreviewTexture(assetPath)) return;
            ApplySettings((TextureImporter)assetImporter, IsTiledPlate(assetPath), IsMicroDetail(assetPath), ResolveMaxTextureSize(assetPath));
        }

        private static void ApplySettings(TextureImporter importer, bool isTiledPlate, bool isMicroDetail, int maxTextureSize)
        {
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.maxTextureSize = maxTextureSize;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.wrapMode = isMicroDetail ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = isTiledPlate ? FilterMode.Bilinear : FilterMode.Trilinear;
            importer.mipmapEnabled = !isTiledPlate;
            importer.anisoLevel = isTiledPlate ? 1 : 4;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;

            var defaults = importer.GetDefaultPlatformTextureSettings();
            defaults.maxTextureSize = maxTextureSize;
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
                    bool isTiled = IsTiledPlate(path);
                    bool isMicro = IsMicroDetail(path);
                    int wantMaxSize = ResolveMaxTextureSize(path);
                    bool wantMipmap = !isTiled;
                    var wantWrap = isMicro ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                    var defaults = importer.GetDefaultPlatformTextureSettings();
                    bool needsFix =
                        importer.maxTextureSize != wantMaxSize ||
                        defaults.maxTextureSize != wantMaxSize ||
                        importer.wrapMode != wantWrap ||
                        importer.mipmapEnabled != wantMipmap ||
                        importer.textureCompression != TextureImporterCompression.Uncompressed ||
                        !importer.alphaIsTransparency ||
                        defaults.format != TextureImporterFormat.RGBA32;
                    if (!needsFix) continue;
                    ApplySettings(importer, isTiled, isMicro, wantMaxSize);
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
