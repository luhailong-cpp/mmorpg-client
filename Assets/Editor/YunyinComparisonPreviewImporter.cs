using System;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>
    /// 隔离预览目录 Assets/Resources/World/ShowcasePreview/ 的无损 RGBA32 贴图导入器。
    /// 方案 2 16K/32K 分片底图（/tiles/）禁用 mipmap 防瓦片边缝渗色；
    /// 共享透明摆件（shared_props/，非微纹）同样禁用 mipmap 并用 Bilinear，由 MapPropOcclusionSprite 的 ddx/ddy 4 档预乘超采样保证与主角同款极清；
    /// 世界空间纸石微纹启用 Trilinear + mipmap + Repeat 保证远景平滑。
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
            => (path.IndexOf("/Plan2_16K_CharStyle/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Plan2_32K_CharStyle/", StringComparison.OrdinalIgnoreCase) >= 0) &&
               path.IndexOf("/tiles/", StringComparison.OrdinalIgnoreCase) >= 0;

        // 32K/16K 分片在 WebGL 端自动降半为 16K/8K（2048 -> 1024），无需磁盘另存第二套 WebGL 重复贴图。
        private static bool ShouldHalveOnWebGl(string path)
            => IsTiledPlate(path);

        private static bool IsMicroDetail(string path)
            => path.IndexOf("micro_detail", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsSharedPropSprite(string path)
            => path.IndexOf("/shared_props/", StringComparison.OrdinalIgnoreCase) >= 0 && !IsMicroDetail(path);

        private static int ResolveMaxTextureSize(string path) => 2048;

        private void OnPreprocessTexture()
        {
            if (!IsPreviewTexture(assetPath)) return;
            bool disableMip = IsTiledPlate(assetPath) || IsSharedPropSprite(assetPath);
            ApplySettings((TextureImporter)assetImporter, disableMip, IsMicroDetail(assetPath), ResolveMaxTextureSize(assetPath), ShouldHalveOnWebGl(assetPath));
        }

        private static void ApplySettings(TextureImporter importer, bool disableMipmap, bool isMicroDetail, int maxTextureSize, bool halveOnWebGl)
        {
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.maxTextureSize = maxTextureSize;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.wrapMode = isMicroDetail ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = disableMipmap ? FilterMode.Bilinear : FilterMode.Trilinear;
            importer.mipmapEnabled = !disableMipmap;
            importer.anisoLevel = disableMipmap ? 1 : 4;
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

            foreach (var platform in new[] { "Standalone", "Android", "iPhone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                settings.overridden = false;
                importer.SetPlatformTextureSettings(settings);
            }

            var webgl = importer.GetPlatformTextureSettings("WebGL");
            if (halveOnWebGl)
            {
                webgl.overridden = true;
                webgl.maxTextureSize = 1024;
                webgl.format = TextureImporterFormat.Automatic;
                webgl.textureCompression = TextureImporterCompression.Compressed;
            }
            else
            {
                webgl.overridden = false;
            }
            importer.SetPlatformTextureSettings(webgl);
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
                    bool disableMip = isTiled || IsSharedPropSprite(path);
                    bool wantWebGlHalf = ShouldHalveOnWebGl(path);
                    int wantMaxSize = ResolveMaxTextureSize(path);
                    bool wantMipmap = !disableMip;
                    var wantFilter = disableMip ? FilterMode.Bilinear : FilterMode.Trilinear;
                    var wantWrap = isMicro ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                    var defaults = importer.GetDefaultPlatformTextureSettings();
                    var webgl = importer.GetPlatformTextureSettings("WebGL");
                    bool webglNeedsFix = wantWebGlHalf
                        ? (!webgl.overridden || webgl.maxTextureSize != 1024 || webgl.textureCompression != TextureImporterCompression.Compressed)
                        : webgl.overridden;
                    bool needsFix =
                        importer.maxTextureSize != wantMaxSize ||
                        defaults.maxTextureSize != wantMaxSize ||
                        importer.wrapMode != wantWrap ||
                        importer.filterMode != wantFilter ||
                        importer.mipmapEnabled != wantMipmap ||
                        importer.textureCompression != TextureImporterCompression.Uncompressed ||
                        !importer.alphaIsTransparency ||
                        defaults.format != TextureImporterFormat.RGBA32 ||
                        webglNeedsFix;
                    if (!needsFix) continue;
                    ApplySettings(importer, disableMip, isMicro, wantMaxSize, wantWebGlHalf);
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
