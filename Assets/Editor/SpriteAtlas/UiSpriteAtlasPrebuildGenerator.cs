// [UNITY-SKILL:SPRITEATLAS]
// [TYPE:PREBUILD]
// Auto-generates SpriteAtlas V2 assets for TeamStyle Common Window Kit & HUD during prebuild,
// minimizing draw calls and VRAM/package size for WebGL / WeChat / Douyin MiniGames & App builds.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;

namespace MmorpgClient.UI.EditorTools
{
    public sealed class UiSpriteAtlasPrebuildGenerator : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public const string CommonTeamStyleAtlasPath = "Assets/Resources/UI/Atlases/UI_Common_TeamStyle.spriteatlasv2";
        public const string HudTeamStyleAtlasPath = "Assets/Resources/UI/Atlases/UI_Hud_TeamStyle.spriteatlasv2";
        public const string SkillIconsAtlasPath = "Assets/Resources/UI/Atlases/UI_Icons_Skills.spriteatlasv2";
        public const string ItemIconsAtlasPath = "Assets/Resources/UI/Atlases/UI_Icons_Items.spriteatlasv2";
        public const string CharacterIconsAtlasPath = "Assets/Resources/UI/Atlases/UI_Icons_Characters.spriteatlasv2";

        public void OnPreprocessBuild(BuildReport report)
        {
            GenerateCoreUiAtlases();
        }

        [MenuItem("MMORPG/UI/Generate Core TeamStyle SpriteAtlases")]
        public static void GenerateCoreUiAtlases()
        {
            // Enforce SpriteAtlas V2 packing mode so generated atlases actually pack on build, then verify read-back.
            if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
                EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            if (EditorSettings.spritePackerMode == SpritePackerMode.Disabled)
                Debug.LogError("[SpriteAtlas] EditorSettings.spritePackerMode remained Disabled after assignment.");

            GenerateAtlasFromFolders(
                new[]
                {
                    "Assets/Resources/UI/Ugui/TeamStyleCommon",
                    "Assets/Resources/UI/Ugui/TeamStyleCommon/Icons"
                },
                CommonTeamStyleAtlasPath,
                includeInBuild: true);

            // Pack compact HUD V5 slices into one shared atlas (excluding legacy 1493x985 core_hub_shell).
            GenerateAtlasFromFolders(
                new[]
                {
                    "Assets/Resources/UI/Ugui/WorldHudV3"
                },
                HudTeamStyleAtlasPath,
                includeInBuild: true,
                excludeFileNames: new HashSet<string> { "core_hub_shell" });

            // Pack all 128x128 skill & scroll icons into one shared ASTC/DXT5 SpriteAtlas V2 (84.8 MB -> ~1.5 MB).
            GenerateAtlasFromFolders(
                new[]
                {
                    "Assets/Resources/UI/Skills",
                    "Assets/Resources/UI/Ugui/Skills/Scrolls"
                },
                SkillIconsAtlasPath,
                includeInBuild: true);

            // Pack equipment, weapon, craft, battle medicine & season item icons into one shared ASTC/DXT5 SpriteAtlas V2.
            GenerateAtlasFromFolders(
                new[]
                {
                    "Assets/Resources/UI/Icons",
                    "Assets/Resources/UI/Ugui/AfkPassV2",
                    "Assets/Resources/UI/Ugui/CraftQualitySkill/Icons",
                    "Assets/Resources/UI/Ugui/EconomyTradeV1",
                    "Assets/Resources/UI/Ugui/EconomyTradeV2",
                    "Assets/Resources/UI/Ugui/Equipment20261117/Icons",
                    "Assets/Resources/UI/Ugui/GuildEmblemsV1",
                    "Assets/Resources/UI/Ugui/SeasonEconomy/Icons",
                    "Assets/Resources/UI/Ugui/SeasonEconomyV1/Icons",
                    "Assets/Resources/UI/Ugui/SeasonV1",
                    "Assets/Resources/UI/Ugui/ShowcaseCosmeticsV1",
                    "Assets/Resources/UI/Ugui/SkillBuildLoadoutV1",
                    "Assets/Resources/UI/Ugui/UtilityExpandV1",
                    "Assets/Resources/UI/qdao_v3/icons_weapon",
                    "Assets/Resources/UI/Ugui/Battle/ItemBag/Icons"
                },
                ItemIconsAtlasPath,
                includeInBuild: true);

            // Pack all 128x128 character head-and-shoulders icons into one dedicated ASTC/DXT5 SpriteAtlas V2.
            GenerateAtlasFromFolders(
                new[]
                {
                    "Assets/Resources/UI/CharacterIcons"
                },
                CharacterIconsAtlasPath,
                includeInBuild: true,
                maxTextureSize: 4096);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static bool IsValidProjectSprite(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath)
                && assetPath.StartsWith("Assets/")
                && !assetPath.Contains("/Packages/");
        }

        private static void GenerateAtlasFromFolders(
            string[] folders,
            string atlasPath,
            bool includeInBuild,
            HashSet<string> excludeFileNames = null,
            int maxTextureSize = 2048)
        {
            var existingFolders = folders.Where(AssetDatabase.IsValidFolder).ToArray();
            if (existingFolders.Length == 0)
            {
                Debug.LogWarning($"[SpriteAtlas] No valid folders found for {atlasPath}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Sprite", existingFolders);
            var sprites = new List<Object>(guids.Length);
            var seen = new HashSet<string>();
            for (int i = 0; i < guids.Length; ++i)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!IsValidProjectSprite(path) || !seen.Add(path)) continue;
                string stem = Path.GetFileNameWithoutExtension(path);
                if (excludeFileNames != null && excludeFileNames.Contains(stem)) continue;
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null) sprites.Add(sprite);
            }

            if (sprites.Count == 0)
            {
                Debug.LogWarning($"[SpriteAtlas] Zero sprites discovered for {atlasPath}");
                return;
            }

            string dir = Path.GetDirectoryName(atlasPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var atlasAsset = new SpriteAtlasAsset();
            atlasAsset.Add(sprites.ToArray());
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);

            ConfigureUiAtlasImporter(atlasPath, includeInBuild, maxTextureSize);
            Debug.Log($"[SpriteAtlas] Generated {atlasPath} with {sprites.Count} sprites (mode={EditorSettings.spritePackerMode}, includeInBuild={includeInBuild}, maxSize={maxTextureSize})");
        }

        private static void ConfigureUiAtlasImporter(string atlasPath, bool includeInBuild, int maxTextureSize = 2048)
        {
            var importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            if (importer == null) return;

            var textureSettings = importer.textureSettings;
            textureSettings.filterMode = FilterMode.Bilinear;
            textureSettings.generateMipMaps = false;
            textureSettings.sRGB = true;
            importer.textureSettings = textureSettings;

            // Keep UI 9-slice sprites unrotated and non-tight-packed to preserve crisp borders.
            var packingSettings = importer.packingSettings;
            packingSettings.padding = 4;
            packingSettings.enableRotation = false;
            packingSettings.enableTightPacking = false;
            packingSettings.enableAlphaDilation = true;
            importer.packingSettings = packingSettings;

            SetPlatformSettings(importer, "WebGL", TextureImporterFormat.ASTC_6x6, maxTextureSize);
            SetPlatformSettings(importer, "Android", TextureImporterFormat.ASTC_6x6, maxTextureSize);
            SetPlatformSettings(importer, "iPhone", TextureImporterFormat.ASTC_4x4, maxTextureSize);
            SetPlatformSettings(importer, "Standalone", TextureImporterFormat.DXT5, maxTextureSize);

            importer.includeInBuild = includeInBuild;
            importer.SaveAndReimport();
        }

        private static void SetPlatformSettings(
            SpriteAtlasImporter importer,
            string platformName,
            TextureImporterFormat format,
            int maxSize)
        {
            var settings = new TextureImporterPlatformSettings
            {
                name = platformName,
                overridden = true,
                maxTextureSize = maxSize,
                format = format,
                compressionQuality = 50
            };
            importer.SetPlatformSettings(settings);
        }
    }
}
