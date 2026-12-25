using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace MmorpgClient.Localization
{
    /// <summary>
    /// 客户端多语言启动加载与运行时热切换引导器（与 <see cref="MmorpgClient.Table.ClientTableBootstrap"/> 同架构）。
    ///
    /// <list type="bullet">
    ///   <item>桌面 / Editor / iOS 走本地 <see cref="Application.streamingAssetsPath"/> 同步读取单个活动语种包；</item>
    ///   <item>WebGL2（微信/抖音小游戏）与 Android APK 的 StreamingAssets 禁止 <c>System.IO</c> 与多线程，统一走单线程 <see cref="UnityWebRequest"/> 协程拉取；</item>
    ///   <item>连续切换语种通过单调递增 <c>_switchGeneration</c> 防乱序回写，确保慢返回的旧语种不会覆盖玩家最新选择。</item>
    /// </list>
    /// </summary>
    public static class ClientLocalizationBootstrap
    {
        public const string StreamingLocalizationFolder = "Localization";
        public const string UiLanguagePrefsKey = "mmorpg.ui.language";
        private const string LanguageArgKey = "-lang";

        private static bool _bootstrapped;
        private static bool _switching;
        private static int _switchGeneration;

        public static bool IsLoaded => UiText.IsLoaded;
        public static bool IsSwitching => _switching;
        public static string LastError { get; private set; }
        public static event Action<string> OnLoaded;

        public static string DefaultStreamingLocalizationDir
            => Path.Combine(Application.streamingAssetsPath, StreamingLocalizationFolder);

        /// <summary>玩家选择的界面语种代码（持久化于 PlayerPrefs，与 <c>ClientSettings.UiLanguage</c> 共用同一键）。</summary>
        public static string SavedUiLanguage
        {
            get => UiLanguageCatalog.NormalizeOrDefault(PlayerPrefs.GetString(UiLanguagePrefsKey, UiLanguageCatalog.DefaultLanguage));
            set
            {
                PlayerPrefs.SetString(UiLanguagePrefsKey, UiLanguageCatalog.NormalizeOrDefault(value));
                PlayerPrefs.Save();
            }
        }

        /// <summary>解析命令行 <c>-lang</c> 参数，不写入已保存设置。</summary>
        public static string ParseLanguageOverride(IReadOnlyList<string> args)
        {
            if (args == null) return null;
            for (int i = 1; i < args.Count; i++)
            {
                var arg = args[i];
                if (string.Equals(arg, LanguageArgKey, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith("-"))
                        return args[i + 1];
                }
                else if (arg != null && arg.StartsWith(LanguageArgKey + "=", StringComparison.OrdinalIgnoreCase))
                {
                    var value = arg.Substring(LanguageArgKey.Length + 1);
                    if (!string.IsNullOrWhiteSpace(value)) return value;
                }
            }
            return null;
        }

        /// <summary>
        /// 解析本次启动首选语种：编辑器/开发包命令行 <c>-lang</c> 优先，其次持久化设置 <see cref="SavedUiLanguage"/>，最后默认语种。
        /// </summary>
        public static string ResolvePreferredLanguage()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string cliOverride = ParseLanguageOverride(Environment.GetCommandLineArgs());
            if (!string.IsNullOrWhiteSpace(cliOverride) && UiLanguageCatalog.IsSupported(cliOverride))
            {
                return UiLanguageCatalog.NormalizeOrDefault(cliOverride);
            }
#endif
            return SavedUiLanguage;
        }

        /// <summary>
        /// 幂等触发启动多语言加载。已引导或切换中时直接返回。
        /// </summary>
        public static void EnsureLoaded(MonoBehaviour coroutineHost)
        {
            TableLocalizationApplier.EnsureRegistered();
            if (_bootstrapped || _switching) return;
            _bootstrapped = true;

            string preferred = ResolvePreferredLanguage();

#if (UNITY_WEBGL || UNITY_ANDROID) && !UNITY_EDITOR
            if (coroutineHost == null)
            {
                LastError = "ClientLocalizationBootstrap requires a MonoBehaviour host on WebGL/Android.";
                Debug.LogWarning("[ClientLocalizationBootstrap] " + LastError);
                return;
            }

            int generation = ++_switchGeneration;
            string baseUrl = Application.streamingAssetsPath.TrimEnd('/', '\\') + "/" + StreamingLocalizationFolder;
            coroutineHost.StartCoroutine(LoadFromUrlCoroutine(
                baseUrl,
                preferred,
                generation,
                persistPreference: false,
                allowFallbackToDefault: true,
                onCompleted: null));
#else
            TryLoadInitialFromDirectory(DefaultStreamingLocalizationDir, preferred);
#endif
        }

        /// <summary>
        /// 运行时热切换界面语种，加载完成后自动持久化偏好并触发 <see cref="UiText.LanguageChanged"/>。
        /// </summary>
        public static void SwitchLanguage(
            string languageCode,
            MonoBehaviour coroutineHost,
            Action<bool> onCompleted = null,
            bool persistPreference = true)
        {
            string targetLang = UiLanguageCatalog.NormalizeOrDefault(languageCode);
            int generation = ++_switchGeneration;
            _bootstrapped = true;

            if (UiText.IsLoaded &&
                !_switching &&
                string.Equals(UiText.CurrentLanguage, targetLang, StringComparison.OrdinalIgnoreCase))
            {
                if (persistPreference)
                {
                    SavedUiLanguage = targetLang;
                }
                onCompleted?.Invoke(true);
                return;
            }

#if (UNITY_WEBGL || UNITY_ANDROID) && !UNITY_EDITOR
            if (coroutineHost == null)
            {
                LastError = "ClientLocalizationBootstrap.SwitchLanguage requires a MonoBehaviour host on WebGL/Android.";
                Debug.LogWarning("[ClientLocalizationBootstrap] " + LastError);
                onCompleted?.Invoke(false);
                return;
            }

            string baseUrl = Application.streamingAssetsPath.TrimEnd('/', '\\') + "/" + StreamingLocalizationFolder;
            coroutineHost.StartCoroutine(LoadFromUrlCoroutine(
                baseUrl,
                targetLang,
                generation,
                persistPreference: persistPreference,
                allowFallbackToDefault: false,
                onCompleted: onCompleted));
#else
            bool ok = TryLoadLanguageFromDirectory(DefaultStreamingLocalizationDir, targetLang, persistPreference);
            onCompleted?.Invoke(ok);
#endif
        }

        /// <summary>按 <see cref="UiLanguageCatalog.All"/> 顺序切换到下一种语种，便于设置页或调试快捷切换。</summary>
        public static string SwitchToNextLanguage(
            MonoBehaviour coroutineHost,
            Action<bool> onCompleted = null,
            bool persistPreference = true)
        {
            var all = UiLanguageCatalog.All;
            if (all == null || all.Count == 0)
            {
                onCompleted?.Invoke(false);
                return UiLanguageCatalog.DefaultLanguage;
            }
            string current = UiText.CurrentLanguage;
            int nextIndex = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Code, current, StringComparison.OrdinalIgnoreCase))
                {
                    nextIndex = (i + 1) % all.Count;
                    break;
                }
            }
            string nextCode = all[nextIndex].Code;
            SwitchLanguage(nextCode, coroutineHost, onCompleted, persistPreference);
            return nextCode;
        }

        /// <summary>从本地目录同步加载指定语种包（适用于桌面/Editor/iOS 与本地工具测试）。</summary>
        public static bool TryLoadLanguageFromDirectory(
            string localizationDir,
            string languageCode,
            bool persistPreference = false)
        {
            string targetLang = UiLanguageCatalog.NormalizeOrDefault(languageCode);
            if (string.IsNullOrEmpty(localizationDir) || !Directory.Exists(localizationDir))
            {
                LastError = $"Localization directory not found: {localizationDir}";
                Debug.LogWarning("[ClientLocalizationBootstrap] " + LastError);
                return false;
            }

            string filePath = Path.Combine(localizationDir, UiLanguageCatalog.BinaryFileName(targetLang));
            if (!File.Exists(filePath))
            {
                LastError = $"Localization pack not found: {filePath}";
                Debug.LogWarning("[ClientLocalizationBootstrap] " + LastError);
                return false;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                LoadPackAndReplaceShownTexts(bytes);
                if (persistPreference)
                {
                    SavedUiLanguage = UiText.CurrentLanguage;
                }
                LastError = null;
                Debug.Log($"[ClientLocalizationBootstrap] Loaded localization pack '{UiText.CurrentLanguage}' ({bytes.Length} bytes) from {filePath}");
                OnLoaded?.Invoke(UiText.CurrentLanguage);
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Debug.LogError($"[ClientLocalizationBootstrap] Failed to load localization pack {filePath}: {ex}");
                return false;
            }
        }

        /// <summary>
        /// 换上语种包，再把场景里（含未激活的）仍显示旧语种固定文案的文字控件就地换成新语种，
        /// 这样各界面直接 <see cref="UiText.Get"/> 写上的固定标签不必各自订阅 <see cref="UiText.LanguageChanged"/>。
        /// 带参数或拼接出来的文字不在旧语种包里，换不到，仍由所属界面在 <see cref="UiText.LanguageChanged"/> 里重绘
        /// （该事件在换包时先触发，已重绘的标签显示的是新对象，这里自然跳过）。
        /// </summary>
        private static void LoadPackAndReplaceShownTexts(byte[] bytes)
        {
            var replacements = UiText.DefaultStore.SwitchActivePackBytes(bytes);
            // shortcut: TMP 的 text 赋同内容的字符串时保留旧对象，同一标签先后显示两条中文相同的条目时按先显示的那条换；真遇到这种界面，让它订阅 LanguageChanged 重画。
            // 首次异步加载（WebGL/Android）：构建早于语种包到达的控件上留有 "#<id>" / "#tip:<id>" 占位符，也要一并回填。
            foreach (var label in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                string shown = label.text;
                if (string.IsNullOrEmpty(shown)) continue;
                if (replacements.Count > 0 && replacements.TryGetValue(shown, out string text))
                {
                    label.text = text;
                }
                else if (TryResolvePlaceholderText(shown, out string resolved))
                {
                    label.text = resolved;
                }
            }
        }

        public static bool TryResolvePlaceholderText(string shown, out string resolved)
        {
            resolved = null;
            if (string.IsNullOrEmpty(shown) || shown.Length < 2 || shown[0] != '#') return false;
            if (shown.StartsWith("#tip:", StringComparison.Ordinal))
            {
                return uint.TryParse(shown.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out uint tipId)
                    && tipId != 0u
                    && UiText.DefaultStore.TryGetTipText(tipId, out resolved);
            }
            return uint.TryParse(shown.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                && id != 0u
                && UiText.DefaultStore.TryGetUiText(id, out resolved);
        }

        private static bool TryLoadInitialFromDirectory(string localizationDir, string preferredLanguage)
        {
            string defaultLang = UiLanguageCatalog.DefaultLanguage;
            string targetLang = UiLanguageCatalog.NormalizeOrDefault(preferredLanguage);

            // 启动首选不是默认语种时，先静默预加载默认语种作缺条回退层。
            if (!string.Equals(targetLang, defaultLang, StringComparison.OrdinalIgnoreCase))
            {
                TryLoadFallbackFromDirectory(localizationDir, defaultLang);
            }

            if (TryLoadLanguageFromDirectory(localizationDir, targetLang, persistPreference: false))
            {
                return true;
            }

            if (!string.Equals(targetLang, defaultLang, StringComparison.OrdinalIgnoreCase))
            {
                return TryLoadLanguageFromDirectory(localizationDir, defaultLang, persistPreference: false);
            }

            return false;
        }

        private static void TryLoadFallbackFromDirectory(string localizationDir, string defaultLang)
        {
            if (string.IsNullOrEmpty(localizationDir)) return;
            string fallbackPath = Path.Combine(localizationDir, UiLanguageCatalog.BinaryFileName(defaultLang));
            if (!File.Exists(fallbackPath)) return;

            try
            {
                byte[] bytes = File.ReadAllBytes(fallbackPath);
                if (bytes != null && bytes.Length > 0)
                {
                    UiText.LoadPackBytes(bytes, asFallback: true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ClientLocalizationBootstrap] Failed to preload fallback pack {fallbackPath}: {ex.Message}");
            }
        }

        /// <summary>
        /// 单线程协程通过 <see cref="UnityWebRequest"/> 拉取指定语种包，支持 WebGL2、Android APK 与远端 CDN。
        /// </summary>
        public static IEnumerator LoadFromUrlCoroutine(
            string baseUrl,
            string languageCode,
            int generation,
            bool persistPreference,
            bool allowFallbackToDefault,
            Action<bool> onCompleted)
        {
            _switching = true;
            string prefix = (baseUrl ?? string.Empty).TrimEnd('/', '\\');
            string targetLang = UiLanguageCatalog.NormalizeOrDefault(languageCode);
            bool succeeded = false;

            try
            {
                byte[] bytes = null;
                string fetchError = null;
                yield return FetchPackBytesCoroutine(prefix + "/" + UiLanguageCatalog.BinaryFileName(targetLang),
                    (data, err) =>
                    {
                        bytes = data;
                        fetchError = err;
                    });

                if (generation != _switchGeneration)
                {
                    yield break;
                }

                if ((bytes == null || bytes.Length == 0) &&
                    allowFallbackToDefault &&
                    !string.Equals(targetLang, UiLanguageCatalog.DefaultLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning($"[ClientLocalizationBootstrap] Failed to fetch '{targetLang}' ({fetchError}); falling back to '{UiLanguageCatalog.DefaultLanguage}'.");
                    targetLang = UiLanguageCatalog.DefaultLanguage;
                    yield return FetchPackBytesCoroutine(prefix + "/" + UiLanguageCatalog.BinaryFileName(targetLang),
                        (data, err) =>
                        {
                            bytes = data;
                            fetchError = err;
                        });

                    if (generation != _switchGeneration)
                    {
                        yield break;
                    }
                }

                if (bytes == null || bytes.Length == 0)
                {
                    LastError = fetchError ?? "Empty localization pack response.";
                    Debug.LogError("[ClientLocalizationBootstrap] Failed to fetch localization pack: " + LastError);
                    yield break;
                }

                try
                {
                    LoadPackAndReplaceShownTexts(bytes);
                    if (persistPreference)
                    {
                        SavedUiLanguage = UiText.CurrentLanguage;
                    }
                    LastError = null;
                    succeeded = true;
                    Debug.Log($"[ClientLocalizationBootstrap] Loaded localization pack '{UiText.CurrentLanguage}' ({bytes.Length} bytes) from {prefix}");
                    OnLoaded?.Invoke(UiText.CurrentLanguage);
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    Debug.LogError($"[ClientLocalizationBootstrap] Failed to parse fetched localization pack: {ex}");
                }
            }
            finally
            {
                if (generation == _switchGeneration)
                {
                    _switching = false;
                }
                onCompleted?.Invoke(succeeded);
            }
        }

        private static IEnumerator FetchPackBytesCoroutine(string url, Action<byte[], string> onResult)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    yield return null;
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    onResult?.Invoke(null, $"{url}: {req.error} (HTTP {req.responseCode})");
                }
                else
                {
                    onResult?.Invoke(req.downloadHandler.data, null);
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticStateOnPlayModeEnter()
        {
            _bootstrapped = false;
            _switching = false;
            _switchGeneration = 0;
            LastError = null;
            OnLoaded = null;
            UiText.ResetForTests();
        }

        /// <summary>复位静态状态，供单元测试隔离清理。</summary>
        public static void ResetForTests(bool disableAutoProbe = false)
        {
            _bootstrapped = false;
            _switching = false;
            _switchGeneration = 0;
            LastError = null;
            OnLoaded = null;
            UiText.ResetForTests(disableAutoProbe);
        }
    }
}
