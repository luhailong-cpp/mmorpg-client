using System;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using AOT;
#endif
using MmorpgClient.Localization;
using UnityEngine;
using UnityEngine.Scripting;

namespace MmorpgClient.Net
{
    /// <summary>
    /// 微信 / 抖音小游戏分享直达（getLaunchOptionsSync / onShow / shareAppMessage）与剪贴板双形态桥接。
    /// JS 层遵循先判 tt 再判 wx；App / Editor / 普通浏览器自动回落至 URL query 与系统剪贴板口令。
    /// </summary>
    [Preserve]
    public static class MiniGameShareBridge
    {
        public static event Action<string> OnHostQueryReceived;

        /// <summary>仅限 EditMode 测试覆盖：拦截小游戏宿主转发调用（返回 true 表示已由宿主拉起分享面板）。</summary>
        public static Func<string, string, bool> TestShareHandler { get; set; }

        /// <summary>仅限 EditMode 测试覆盖：拦截剪贴板写入结果。</summary>
        public static Action<string> TestClipboardSink { get; set; }

        private static bool _initialized;
        private static string _pendingLaunchQuery;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            OnHostQueryReceived = null;
            TestShareHandler = null;
            TestClipboardSink = null;
            _initialized = false;
            _pendingLaunchQuery = null;
        }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                MmorpgMiniGameGetLaunchQuery(OnLaunchQueryCallback);
                MmorpgMiniGameRegisterOnShowQuery(OnShowQueryCallback);
            }
            catch
            {
                CaptureAbsoluteUrlQueryFallback();
            }
#else
            CaptureAbsoluteUrlQueryFallback();
#endif
        }

        public static string ConsumeInitialQuery()
        {
            Initialize();
            string q = _pendingLaunchQuery;
            _pendingLaunchQuery = null;
            return q;
        }

        public static void InjectQueryForRuntimeOrTest(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            if (OnHostQueryReceived != null)
                OnHostQueryReceived.Invoke(query);
            else
                _pendingLaunchQuery = query;
        }

        public static bool TryShareAppMessage(string title, string query)
        {
            string safeTitle = title ?? string.Empty;
            string safeQuery = query ?? string.Empty;
            if (TestShareHandler != null)
                return TestShareHandler(safeTitle, safeQuery);
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                return MmorpgMiniGameShareAppMessage(safeTitle, safeQuery) != 0;
            }
            catch
            {
                return false;
            }
#else
            return false;
#endif
        }

        public static void CopyToClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (TestClipboardSink != null)
            {
                TestClipboardSink(text);
                return;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                if (MmorpgMiniGameSetClipboardData(text) != 0) return;
            }
            catch
            {
                // Fall back to GUIUtility below.
            }
#endif
            GUIUtility.systemCopyBuffer = text;
        }

        public static string ReadClipboard()
        {
            try
            {
                return GUIUtility.systemCopyBuffer ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// 在小游戏宿主内优先拉起原生带 query 的分享卡（同时写入剪贴板口令方便粘贴群聊）；
        /// 在 App / PC / 普通浏览器则自动复制口令到剪贴板并返回对应合规提示文案。
        /// </summary>
        public static bool ShareOrCopy(string title, string query, string fallbackTokenText, out string toastText)
        {
            string copyBody = !string.IsNullOrEmpty(fallbackTokenText) ? fallbackTokenText : (title ?? string.Empty);
            if (!string.IsNullOrEmpty(copyBody))
                CopyToClipboard(copyBody);

            if (TryShareAppMessage(title, query))
            {
                toastText = UiText.Get(UiTextIds.GAME_SHARE_SENT_HOST);
                return true;
            }

            toastText = UiText.Format(UiTextIds.GAME_SHARE_COPIED_CLIPBOARD_FMT, copyBody);
            return false;
        }

        private static void CaptureAbsoluteUrlQueryFallback()
        {
            try
            {
                string url = Application.absoluteURL;
                if (string.IsNullOrEmpty(url)) return;
                int qIdx = url.IndexOf('?');
                if (qIdx < 0 || qIdx + 1 >= url.Length) return;
                string query = url.Substring(qIdx + 1);
                int hashIdx = query.IndexOf('#');
                if (hashIdx >= 0) query = query.Substring(0, hashIdx);
                if (!string.IsNullOrWhiteSpace(query))
                    _pendingLaunchQuery = query;
            }
            catch
            {
                // Ignore malformed absoluteURL on desktop editor.
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private delegate void QueryCallback(string query);

        [DllImport("__Internal")]
        private static extern void MmorpgMiniGameGetLaunchQuery(QueryCallback callback);

        [DllImport("__Internal")]
        private static extern void MmorpgMiniGameRegisterOnShowQuery(QueryCallback callback);

        [DllImport("__Internal")]
        private static extern int MmorpgMiniGameShareAppMessage(string title, string query);

        [DllImport("__Internal")]
        private static extern int MmorpgMiniGameSetClipboardData(string text);

        [MonoPInvokeCallback(typeof(QueryCallback))]
        private static void OnLaunchQueryCallback(string query)
        {
            if (!string.IsNullOrWhiteSpace(query))
                _pendingLaunchQuery = query;
        }

        [MonoPInvokeCallback(typeof(QueryCallback))]
        private static void OnShowQueryCallback(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            if (OnHostQueryReceived != null)
                OnHostQueryReceived.Invoke(query);
            else
                _pendingLaunchQuery = query;
        }
#endif
    }
}
