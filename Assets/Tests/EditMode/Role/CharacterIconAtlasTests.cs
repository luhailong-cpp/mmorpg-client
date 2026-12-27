using System;
using System.IO;
using Google.Protobuf;
using MmorpgClient.Table;
using MmorpgClient.World;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Role
{
    public sealed class CharacterIconAtlasTests
    {
        [Test]
        public void All241EnabledWardrobeCharacters_HaveDedicated128IconAndIsolatedCharacterSpriteAtlas()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string iconsDir = Path.Combine(Application.dataPath, "Resources", "UI", "CharacterIcons");
            string atlasPath = Path.Combine(Application.dataPath, "Resources", "UI", "Atlases", "UI_Icons_Characters.spriteatlasv2");
            string generatorPath = Path.Combine(projectRoot, "Assets", "Editor", "SpriteAtlas", "UiSpriteAtlasPrebuildGenerator.cs");

            Assert.That(Directory.Exists(iconsDir), Is.True, "Dedicated character icon folder must exist");
            Assert.That(File.Exists(iconsDir + ".meta"), Is.True, "CharacterIcons.meta must exist");
            Assert.That(File.Exists(atlasPath), Is.True, "UI_Icons_Characters.spriteatlasv2 must exist");
            Assert.That(File.Exists(atlasPath + ".meta"), Is.True, "UI_Icons_Characters.spriteatlasv2.meta must exist");
            Assert.That(File.Exists(generatorPath), Is.True, "UiSpriteAtlasPrebuildGenerator.cs must exist");

            string genSrc = File.ReadAllText(generatorPath);
            Assert.That(genSrc, Does.Contain("UI_Icons_Characters.spriteatlasv2"));
            Assert.That(genSrc, Does.Contain("Assets/Resources/UI/CharacterIcons"));

            byte[] prevBytes = CharacterAppearanceTableManager.Instance.Container.ToByteArray();
            try
            {
                string pbPath = Path.Combine(Application.streamingAssetsPath, "Tables", CharacterAppearanceTableManager.BinaryFileName);
                Assert.That(File.Exists(pbPath), Is.True, "Missing characterappearance.pb");
                CharacterAppearanceTableManager.Instance.LoadFromBytes(File.ReadAllBytes(pbPath));

                int enabledCount = 0;
                foreach (var row in CharacterAppearanceTableManager.Instance.FindAll())
                {
                    if (row.Enabled == 0) continue;
                    enabledCount++;
                    string visualId = QdaoCharacterCatalog.ResolveVisualId(row.AppearanceId);
                    string pngPath = Path.Combine(iconsDir, visualId + ".png");
                    Assert.That(File.Exists(pngPath), Is.True, "Missing character icon PNG: " + pngPath);
                    Assert.That(File.Exists(pngPath + ".meta"), Is.True, "Missing character icon .meta: " + pngPath + ".meta");
                    Assert.That(File.ReadAllText(pngPath + ".meta"), Does.Contain("textureType: 8"), "Must import as Sprite: " + pngPath);

                    ReadPngDimensions(pngPath, out int w, out int h);
                    Assert.That(w, Is.EqualTo(128), "Icon width must be 128: " + pngPath);
                    Assert.That(h, Is.EqualTo(128), "Icon height must be 128: " + pngPath);

                    var icon = QdaoCharacterCatalog.LoadIcon(row.AppearanceId);
                    Assert.That(icon, Is.Not.Null, "LoadIcon returned null for " + row.AppearanceId);
                }

                Assert.That(enabledCount, Is.EqualTo(241));
            }
            finally
            {
                CharacterAppearanceTableManager.Instance.LoadFromBytes(prevBytes);
            }
        }

        private static void ReadPngDimensions(string pngPath, out int width, out int height)
        {
            byte[] header = new byte[24];
            using var fs = File.OpenRead(pngPath);
            int read = fs.Read(header, 0, header.Length);
            Assert.That(read, Is.EqualTo(24), "Invalid PNG header: " + pngPath);
            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        }
    }
}
