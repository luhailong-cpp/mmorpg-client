using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MmorpgClient.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MmorpgClient.Editor
{
    /// <summary>
    /// WebGL 客户端构建入口（对齐 ClientPlayerBuild 契约；不永久改写 ProjectSettings）。
    /// 供 tools/build_webgl.ps1 在 -buildTarget WebGL 下批处理调用。
    /// </summary>
    public static class WebGLPlayerBuild
    {
        private const BuildTarget Target = BuildTarget.WebGL;
        private const string Tag = "[WebGLPlayerBuild]";

        [Serializable]
        private sealed class Manifest
        {
            public int schemaVersion = 1;
            public string result = "Failed";
            public string startedUtc;
            public string finishedUtc;
            public string unityVersion;
            public string target = Target.ToString();
            public string scriptingBackend;
            public string buildFlavor;
            public string requestedBuildOptions;
            public string actualBuildOptions;
            public int requestedBuildOptionsValue;
            public int actualBuildOptionsValue;
            public bool development;
            public string compressionFormat;
            public string[] scenes;
            public string outputDirectory;
            public string indexHtml;
            public string buildSettingsSha256;
            public string playerSettingsSha256;
            public int errors;
            public int warnings;
            public string gatewayBaseUrl;
            public ulong sizeBytes;
            public double durationSeconds;
            public string error;
        }

        public static void Build()
        {
            try
            {
                string output = null, gatewayUrl = null, passportOrigin = null, termsUrl = null, privacyUrl = null;
                bool development = false;
                var args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "-clientOutputDirectory")
                        output = SingleValue(args, ref i, output);
                    else if (args[i] == "-clientGatewayUrl")
                        gatewayUrl = SingleValue(args, ref i, gatewayUrl);
                    else if (args[i] == "-clientPassportOrigin")
                        passportOrigin = SingleValue(args, ref i, passportOrigin);
                    else if (args[i] == "-clientTermsUrl")
                        termsUrl = SingleValue(args, ref i, termsUrl);
                    else if (args[i] == "-clientPrivacyUrl")
                        privacyUrl = SingleValue(args, ref i, privacyUrl);
                    else if (args[i] == "-clientDevelopment")
                    {
                        if (development) throw new ArgumentException("Duplicate development option.");
                        development = true;
                    }
                }
                if (string.IsNullOrWhiteSpace(output))
                    throw new ArgumentException("-clientOutputDirectory is required.");
                ClientEndpoints.Values endpoints = null;
                if (gatewayUrl != null || passportOrigin != null || termsUrl != null || privacyUrl != null)
                {
                    var current = ClientEndpointsBuildGuard.ReadProjectEndpoints();
                    endpoints = new ClientEndpoints.Values
                    {
                        gatewayBaseUrl = gatewayUrl ?? current.gatewayBaseUrl,
                        passportOrigin = passportOrigin ?? current.passportOrigin,
                        termsUrl = termsUrl ?? current.termsUrl,
                        privacyUrl = privacyUrl ?? current.privacyUrl,
                    };
                }
                BuildWebGL(output, development, endpoints);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        private static string SingleValue(string[] args, ref int i, string current)
        {
            if (current != null || i + 1 >= args.Length || args[i + 1].StartsWith("-", StringComparison.Ordinal))
                throw new ArgumentException("Exactly one value is required for " + args[i] + ".");
            return args[++i];
        }

        public static void BuildWebGL(string outputDirectory, bool development, ClientEndpoints.Values endpoints = null)
        {
            var options = development ? BuildOptions.Development : BuildOptions.None;
            var manifest = new Manifest
            {
                startedUtc = DateTime.UtcNow.ToString("O"),
                unityVersion = Application.unityVersion,
                buildFlavor = development ? "development" : "release",
                requestedBuildOptions = options.ToString(),
                requestedBuildOptionsValue = (int)options,
            };
            bool ownsDirectory = false;
            string endpointsBackup = null;

            // 保存并在 finally 还原工程 WebGL 设置，避免污染 ProjectSettings.asset。
            var prevInsecureHttp = PlayerSettings.insecureHttpOption;
            var prevRunInBackground = PlayerSettings.runInBackground;
            var prevCompression = PlayerSettings.WebGL.compressionFormat;
            var prevDecompressionFallback = PlayerSettings.WebGL.decompressionFallback;
            var prevDataCaching = PlayerSettings.WebGL.dataCaching;
            var prevExceptions = PlayerSettings.WebGL.exceptionSupport;
            var prevTemplate = PlayerSettings.WebGL.template;
            var prevMaxMem = PlayerSettings.WebGL.maximumMemorySize;
            var prevMemGrowth = PlayerSettings.WebGL.memoryGrowthMode;
            var prevDebugSymbols = PlayerSettings.WebGL.debugSymbols;

            try
            {
                if (endpoints != null)
                {
                    endpointsBackup = File.Exists(ClientEndpointsBuildGuard.ProjectFile)
                        ? File.ReadAllText(ClientEndpointsBuildGuard.ProjectFile)
                        : string.Empty;
                    File.WriteAllText(ClientEndpointsBuildGuard.ProjectFile, JsonUtility.ToJson(endpoints) + "\n", new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(ClientEndpointsBuildGuard.ProjectFile, ImportAssetOptions.ForceUpdate);
                }
                var effective = ClientEndpointsBuildGuard.ReadProjectEndpoints();
                manifest.gatewayBaseUrl = effective.gatewayBaseUrl;
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("Build requires Edit mode.");
                if (EditorUserBuildSettings.activeBuildTarget != Target)
                    throw new InvalidOperationException("Start Unity with -buildTarget WebGL before building.");
                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, Target))
                    throw new InvalidOperationException("WebGL build support is missing.");

                var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL)
                    .Split(new[] { ';', ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (defines.Contains("DEVELOPMENT_BUILD") || defines.Contains("UNITY_EDITOR"))
                    throw new InvalidOperationException("Reserved development/editor symbols must not be manually configured.");

                outputDirectory = Path.GetFullPath(outputDirectory);
                if (Directory.Exists(outputDirectory) && Directory.GetFileSystemEntries(outputDirectory).Length != 0)
                    throw new InvalidOperationException("Output directory must be empty: " + outputDirectory);
                Directory.CreateDirectory(outputDirectory);
                ownsDirectory = true;

                manifest.outputDirectory = outputDirectory;
                manifest.indexHtml = Path.Combine(outputDirectory, "index.html");
                manifest.scenes = EditorBuildSettings.scenes
                    .Where(scene => scene != null && scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
                    .Select(scene => scene.path)
                    .ToArray();
                if (manifest.scenes.Length == 0 || manifest.scenes.Any(scene => !File.Exists(scene)))
                    throw new InvalidOperationException("Enabled saved build scenes are missing.");

                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                manifest.buildSettingsSha256 = Sha256(Path.Combine(projectRoot, "ProjectSettings/EditorBuildSettings.asset"));
                manifest.playerSettingsSha256 = Sha256(Path.Combine(projectRoot, "ProjectSettings/ProjectSettings.asset"));
                manifest.scriptingBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.WebGL).ToString();

                PlayerSettings.runInBackground = true;
                PlayerSettings.insecureHttpOption = development ? InsecureHttpOption.DevelopmentOnly : InsecureHttpOption.NotAllowed;
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.decompressionFallback = false;
                PlayerSettings.WebGL.dataCaching = false;
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
                PlayerSettings.WebGL.template = "PROJECT:MmorpgResponsive";
                PlayerSettings.WebGL.maximumMemorySize = 2048;
                PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
                PlayerSettings.WebGL.debugSymbols = false;
#if UNITY_WEBGL
                UnityEditor.WebGL.UserBuildSettings.codeOptimization = development
                    ? UnityEditor.WebGL.WasmCodeOptimization.BuildTimes
                    : UnityEditor.WebGL.WasmCodeOptimization.DiskSize;
#endif
                manifest.compressionFormat = PlayerSettings.WebGL.compressionFormat.ToString();

                Debug.Log($"{Tag} target={Target} options={options} output={outputDirectory}");
                ClearDontSaveOnResourceFontAtlases();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = manifest.scenes,
                    locationPathName = outputDirectory,
                    target = Target,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = options,
                });
                if (report == null) throw new InvalidOperationException("BuildPipeline returned no report.");
                var summary = report.summary;
                manifest.actualBuildOptions = summary.options.ToString();
                manifest.actualBuildOptionsValue = (int)summary.options;
                manifest.development = (summary.options & BuildOptions.Development) != 0;
                manifest.errors = summary.totalErrors;
                manifest.warnings = summary.totalWarnings;
                manifest.sizeBytes = summary.totalSize;
                manifest.durationSeconds = summary.totalTime.TotalSeconds;
                if (summary.result != BuildResult.Succeeded || manifest.development != development)
                    throw new InvalidOperationException($"Build result={summary.result}; requested development={development}, actual={manifest.development}.");
                if (!File.Exists(manifest.indexHtml) || !Directory.Exists(Path.Combine(outputDirectory, "Build")))
                    throw new InvalidOperationException("WebGL build output is incomplete.");
                manifest.result = "Succeeded";
            }
            catch (Exception error)
            {
                manifest.error = error.ToString();
                throw;
            }
            finally
            {
                PlayerSettings.insecureHttpOption = prevInsecureHttp;
                PlayerSettings.runInBackground = prevRunInBackground;
                PlayerSettings.WebGL.compressionFormat = prevCompression;
                PlayerSettings.WebGL.decompressionFallback = prevDecompressionFallback;
                PlayerSettings.WebGL.dataCaching = prevDataCaching;
                PlayerSettings.WebGL.exceptionSupport = prevExceptions;
                PlayerSettings.WebGL.template = prevTemplate;
                PlayerSettings.WebGL.maximumMemorySize = prevMaxMem;
                PlayerSettings.WebGL.memoryGrowthMode = prevMemGrowth;
                PlayerSettings.WebGL.debugSymbols = prevDebugSymbols;
                AssetDatabase.SaveAssets();

                if (endpointsBackup != null)
                {
                    File.WriteAllText(ClientEndpointsBuildGuard.ProjectFile, endpointsBackup, new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(ClientEndpointsBuildGuard.ProjectFile, ImportAssetOptions.ForceUpdate);
                }
                manifest.finishedUtc = DateTime.UtcNow.ToString("O");
                if (ownsDirectory)
                {
                    using (var file = new FileStream(Path.Combine(outputDirectory, "build-manifest.json"), FileMode.CreateNew, FileAccess.Write))
                    using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                        writer.Write(JsonUtility.ToJson(manifest, true));
                }
            }
            Debug.Log($"{Tag} result={manifest.result} sizeBytes={manifest.sizeBytes} manifest={Path.Combine(outputDirectory, "build-manifest.json")}");
        }

        private static void ClearDontSaveOnResourceFontAtlases()
        {
            bool dirty = false;
            foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets/Resources/Fonts" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (sub != null && (sub.hideFlags & HideFlags.DontSave) != 0)
                    {
                        sub.hideFlags &= ~HideFlags.DontSave;
                        EditorUtility.SetDirty(sub);
                        dirty = true;
                    }
                }
            }
            if (dirty) AssetDatabase.SaveAssets();
        }

        private static string Sha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }

#if UNITY_WEBGL
    /// <summary>
    /// 仅在 WebGL 构建目标编译启用：在不改动任何磁盘 .meta 且不影响 PC/编辑器无损资产的前提下，
    /// 把 Assets/Resources 下强制 Uncompressed RGBA32 的贴图压缩为 WebGL 硬件原生格式（DXT1/DXT5/RGBA16），
    /// 防止 .data 超过浏览器 2 GB 上限并支持 10 个浏览器标签同时运行 5v5。
    /// </summary>
    internal sealed class WebGLTextureCompressionPostprocessor : AssetPostprocessor
    {
        // 高于 QdaoUiTextureQuality (1000000)，确保 WebGL 平台覆盖在最后生效。
        public override int GetPostprocessOrder() => 1000100;

        private void OnPreprocessTexture()
        {
            if (context.selectedBuildTarget != BuildTarget.WebGL) return;
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/Resources/", StringComparison.OrdinalIgnoreCase))
                return;

            var importer = (TextureImporter)assetImporter;
            importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
            if (srcW <= 0 || srcH <= 0) return;

            bool isUi = assetPath.StartsWith("Assets/Resources/UI/", StringComparison.OrdinalIgnoreCase);
            bool isMapLayout = assetPath.StartsWith("Assets/Resources/World/QdaoMaps20261102/", StringComparison.OrdinalIgnoreCase);
            bool keepExactSize = !isUi
                || assetPath.StartsWith("Assets/Resources/UI/Ugui/GuiyuanNpcV1/", StringComparison.OrdinalIgnoreCase)
                || assetPath.StartsWith("Assets/Resources/UI/Ugui/Battle/", StringComparison.OrdinalIgnoreCase)
                || assetPath.StartsWith("Assets/Resources/UI/qdao_v3/", StringComparison.OrdinalIgnoreCase);

            int maxSize = importer.maxTextureSize;
            if (!keepExactSize)
            {
                // 超宽底栏（如 6679x413）保留 2048，其余大尺寸 UI 在 WebGL 限 1024 控制 10 开内存。
                int cap = (srcW > 4096 && srcH <= 512) ? 2048 : 1024;
                if (maxSize > cap) maxSize = cap;
            }

            int outW = srcW;
            int outH = srcH;
            int largest = Math.Max(srcW, srcH);
            if (largest > maxSize && maxSize > 0)
            {
                float scale = (float)maxSize / largest;
                outW = Math.Max(1, Mathf.RoundToInt(srcW * scale));
                outH = Math.Max(1, Mathf.RoundToInt(srcH * scale));
            }

            bool divBy4 = (outW % 4 == 0) && (outH % 4 == 0);
            bool opaque = importer.alphaSource == TextureImporterAlphaSource.None || (isMapLayout && !importer.DoesSourceTextureHaveAlpha());

            var webgl = importer.GetPlatformTextureSettings("WebGL");
            webgl.name = "WebGL";
            webgl.overridden = true;
            webgl.maxTextureSize = maxSize;
            webgl.crunchedCompression = false;
            if (divBy4)
            {
                webgl.format = opaque ? TextureImporterFormat.DXT1 : TextureImporterFormat.DXT5;
                webgl.textureCompression = TextureImporterCompression.Compressed;
                webgl.compressionQuality = 50;
            }
            else
            {
                webgl.format = opaque ? TextureImporterFormat.RGB16 : TextureImporterFormat.RGBA16;
                webgl.textureCompression = TextureImporterCompression.Uncompressed;
            }
            importer.SetPlatformTextureSettings(webgl);
        }
    }
#endif
}
