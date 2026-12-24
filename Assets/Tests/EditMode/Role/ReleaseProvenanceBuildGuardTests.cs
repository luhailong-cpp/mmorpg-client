using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Role
{
    /// <summary>
    /// 发行客户端包体净度回归守卫：
    /// 1. Assets/Resources 与 Assets/StreamingAssets 内不得残留 *.generation.json（须存放于 Docs/Provenance/generations/）；
    /// 2. ReleaseProvenanceBuildGuard 与其 .meta 必须存在；
    /// 3. 角色目录 PNG 不得嵌入原始 AI 文本元数据块（tEXt/iTXt 含 image_gen / gpt-image- / C2PA）。
    /// </summary>
    public sealed class ReleaseProvenanceBuildGuardTests
    {
        private static readonly string[] ForbiddenPngMetadataTokens =
        {
            "image_gen",
            "imagegen",
            "gpt-image-",
            "c2pa",
        };

        private static string ResolveClientRoot()
        {
            string cwd = Directory.GetCurrentDirectory();
            if (Directory.Exists(Path.Combine(cwd, "Assets", "Resources")))
                return cwd;
            string sub = Path.Combine(cwd, "mmorpg-client");
            if (Directory.Exists(Path.Combine(sub, "Assets", "Resources")))
                return sub;
            Assert.Fail("Could not locate mmorpg-client root from: " + cwd);
            return cwd;
        }

        [Test]
        public void PackagedDirectories_ContainZeroGenerationReceipts()
        {
            string root = ResolveClientRoot();
            string guardScript = Path.Combine(root, "Assets", "Editor", "ReleaseProvenanceBuildGuard.cs");
            Assert.That(File.Exists(guardScript), Is.True, "Missing ReleaseProvenanceBuildGuard.cs");
            Assert.That(File.Exists(guardScript + ".meta"), Is.True, "Missing ReleaseProvenanceBuildGuard.cs.meta");

            var leaked = new List<string>();
            foreach (string relDir in new[] { Path.Combine("Assets", "Resources"), Path.Combine("Assets", "StreamingAssets") })
            {
                string absDir = Path.Combine(root, relDir);
                if (!Directory.Exists(absDir)) continue;
                foreach (string file in Directory.GetFiles(absDir, "*.generation.json", SearchOption.AllDirectories))
                    leaked.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }

            Assert.That(leaked, Is.Empty,
                "Found *.generation.json inside packaged Unity directories (move to Docs/Provenance/generations/): "
                + string.Join(", ", leaked));
        }

        [Test]
        public void CharacterRigAndPortraitPngs_ContainNoRawAiTextChunks()
        {
            string root = ResolveClientRoot();
            string[] scanDirs =
            {
                Path.Combine(root, "Assets", "Resources", "World", "Characters", "2DRig"),
                Path.Combine(root, "Assets", "Resources", "UI", "qdao_v3", "characters"),
            };

            var hits = new List<string>();
            foreach (string dir in scanDirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string png in Directory.GetFiles(dir, "*.png", SearchOption.TopDirectoryOnly))
                {
                    if (ContainsForbiddenPngTextChunk(png))
                        hits.Add(Path.GetRelativePath(root, png).Replace('\\', '/'));
                }
            }

            Assert.That(hits, Is.Empty, "Found raw AI text metadata chunks inside PNGs: " + string.Join(", ", hits));
        }

        private static bool ContainsForbiddenPngTextChunk(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 8 || data[0] != 0x89 || data[1] != 0x50 || data[2] != 0x4E || data[3] != 0x47)
                return false;

            int pos = 8;
            while (pos + 12 <= data.Length)
            {
                int length = (data[pos] << 24) | (data[pos + 1] << 16) | (data[pos + 2] << 8) | data[pos + 3];
                if (length < 0 || pos + 12 + length > data.Length) break;

                string chunkType = Encoding.ASCII.GetString(data, pos + 4, 4);
                if (chunkType == "tEXt" || chunkType == "iTXt" || chunkType == "zTXt" || chunkType == "eXIf" || chunkType == "c2pa")
                {
                    int inspectLen = Math.Min(length, 512);
                    string text = Encoding.ASCII.GetString(data, pos + 8, inspectLen).ToLowerInvariant();
                    foreach (string token in ForbiddenPngMetadataTokens)
                    {
                        if (text.IndexOf(token, StringComparison.Ordinal) >= 0)
                            return true;
                    }
                }
                else if (chunkType == "IEND")
                {
                    break;
                }

                pos += 12 + length;
            }

            return false;
        }
    }
}
