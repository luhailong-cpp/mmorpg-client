using UnityEditor;
using UnityEngine;

namespace MmorpgClient.Editor.Tianyong
{
    /// <summary>Retain the delivered transparent artwork and its clean full-body edges.</summary>
    public sealed class TianyongNpcTextureImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            var isNpcSprite = assetPath.StartsWith("Assets/Resources/World/Tianyong/Npcs/Sprites/",
                System.StringComparison.Ordinal);
            var isPureQPetSprite = assetPath.StartsWith("Assets/Resources/World/Pets/QdaoPureQPets20261203/",
                System.StringComparison.Ordinal);
            var isRigPortrait = (assetPath.StartsWith("Assets/Resources/World/Characters/2DRig/",
                    System.StringComparison.Ordinal) ||
                assetPath.StartsWith("Assets/Resources/World/Pets/2DRig/",
                    System.StringComparison.Ordinal) ||
                assetPath.StartsWith("Assets/Resources/World/Monsters/2DRig/",
                    System.StringComparison.Ordinal) ||
                assetPath.StartsWith("Assets/Resources/World/Mounts/2DRig/",
                    System.StringComparison.Ordinal)) && assetPath.EndsWith("_portrait.png",
                System.StringComparison.Ordinal);
            if (!isNpcSprite && !isPureQPetSprite && !isRigPortrait) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            importer.maxTextureSize = 2048;
        }
    }
}
