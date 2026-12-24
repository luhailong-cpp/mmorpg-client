using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MmorpgClient.Editor
{
    /// <summary>
    /// 正式出包资源净度门禁：
    /// 阻断任何 *.generation.json 开发期生图回执混入 Assets/Resources 或 Assets/StreamingAssets 被打包进发行客户端；
    /// 合法来源回执统一留档在 Assets/ 外的 Docs/Provenance/generations/，不影响商店如实披露 AI 内容。
    /// </summary>
    public sealed class ReleaseProvenanceBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => 10;

        private static readonly string[] PackagedRoots =
        {
            "Assets/Resources",
            "Assets/StreamingAssets",
        };

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null) return;
            if ((report.summary.options & BuildOptions.Development) != 0) return;

            var leaked = FindPackagedGenerationReceipts(Directory.GetCurrentDirectory());
            if (leaked.Count > 0)
            {
                string preview = string.Join(", ", leaked.GetRange(0, System.Math.Min(leaked.Count, 5)));
                throw new BuildFailedException(
                    $"[ReleaseProvenanceBuildGuard] release build refused: found {leaked.Count} *.generation.json file(s) " +
                    $"inside packaged Unity directories ({preview}). Move receipts to Docs/Provenance/generations/ outside Assets/.");
            }

            Debug.Log("[ReleaseProvenanceBuildGuard] Release build verified: zero *.generation.json receipts in Resources/StreamingAssets.");
        }

        public static List<string> FindPackagedGenerationReceipts(string projectRoot)
        {
            var hits = new List<string>();
            if (string.IsNullOrEmpty(projectRoot)) return hits;

            foreach (string relRoot in PackagedRoots)
            {
                string absRoot = Path.Combine(projectRoot, relRoot.Replace('/', Path.DirectorySeparatorChar));
                if (!Directory.Exists(absRoot)) continue;

                foreach (string file in Directory.GetFiles(absRoot, "*.generation.json", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(projectRoot, file).Replace('\\', '/');
                    hits.Add(rel);
                }
            }

            hits.Sort(System.StringComparer.Ordinal);
            return hits;
        }
    }
}
