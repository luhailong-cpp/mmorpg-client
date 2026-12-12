using System;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.CurrentMaps
{
    /// <summary>自动锁定路线 A 共享模块化地图库地表（Repeat/Aniso8）、SplatMap（Linear/非透明预乘）与透明 Prop 导入设置。</summary>
    public sealed class CurrentMapModularImporter : AssetPostprocessor
    {
        private const string Prefix = "Assets/Resources/World/ModularMaps/";

        private void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return;

            var importer = (TextureImporter)assetImporter;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;

            if (assetPath.EndsWith("/splatmap.png", StringComparison.OrdinalIgnoreCase))
            {
                // SplatMap 必须关闭 sRGB 与 alphaIsTransparency，防止 alpha=0 处 RGB 权重被预乘清零
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 1024;
                SetDefaultFormat(importer, 1024, TextureImporterFormat.RGBA32);
                return;
            }

            if (assetPath.IndexOf("/terrain/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.alphaIsTransparency = false;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.maxTextureSize = 1024;
                SetDefaultFormat(importer, 1024, TextureImporterFormat.RGB24);
                return;
            }

            if (assetPath.IndexOf("/props/", StringComparison.OrdinalIgnoreCase) >= 0
                || assetPath.IndexOf("/plates/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.maxTextureSize = 2048;
                SetDefaultFormat(importer, 2048, TextureImporterFormat.RGBA32);
            }
        }

        private static void SetDefaultFormat(TextureImporter importer, int maxSize, TextureImporterFormat format)
        {
            var def = importer.GetDefaultPlatformTextureSettings();
            def.maxTextureSize = maxSize;
            def.format = format;
            def.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(def);
        }
    }
}
