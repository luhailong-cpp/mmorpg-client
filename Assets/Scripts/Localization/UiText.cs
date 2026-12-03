using System;
using System.Collections.Generic;
using System.Globalization;
using MmorpgClient.Localization.Generated;

namespace MmorpgClient.Localization
{
    /// <summary>
    /// 全客户端统一的 UI 与 Tip 多语言读取门面（Facade）。
    ///
    /// 业务代码一律通过自动生成的常量 ID（<see cref="UiTextIds"/>）调用：
    /// <code>
    ///   string ok = UiText.Get(UiTextIds.COMMON_CONFIRM);
    ///   string msg = UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, seconds);
    /// </code>
    /// 底层委托给纯 C# 的 <see cref="UiLocalizationStore"/>，无锁、零 <c>UnityEngine</c> 依赖，
    /// 任何格式化模板异常或缺失 ID 均安全兜底，绝不因文案异常崩溃。
    /// </summary>
    public static class UiText
    {
        public static UiLocalizationStore DefaultStore { get; } = new UiLocalizationStore();

        /// <summary>当前生效语种代码（如 <c>"zh_cn"</c>、<c>"en"</c>）。</summary>
        public static string CurrentLanguage => DefaultStore.CurrentLanguage;

        /// <summary>当前是否已加载任意语种包。</summary>
        public static bool IsLoaded => DefaultStore.IsLoaded;

        /// <summary>语种快照单调递增版本号。</summary>
        public static int SnapshotVersion => DefaultStore.SnapshotVersion;

        /// <summary>运行时切换语种完成时触发，参数为新语种代码。</summary>
        public static event Action<string> LanguageChanged
        {
            add => DefaultStore.LanguageChanged += value;
            remove => DefaultStore.LanguageChanged -= value;
        }

        /// <summary>按常量 ID 获取当前语种的 UI 文案；缺条时返回 <c>"#&lt;id&gt;"</c>。</summary>
        public static string Get(uint id)
        {
            if (id == UiTextIds.None)
                return string.Empty;

            return DefaultStore.TryGetUiText(id, out string text)
                ? text
                : "#" + id.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>尝试按常量 ID 获取当前语种的 UI 文案。</summary>
        public static bool TryGet(uint id, out string text)
        {
            return DefaultStore.TryGetUiText(id, out text);
        }

        /// <summary>按常量 ID 获取 UI 文案，若未命中则返回显式回退文本。</summary>
        public static string GetOrFallback(uint id, string fallback)
        {
            return DefaultStore.TryGetUiText(id, out string text)
                ? text
                : (fallback ?? string.Empty);
        }

        /// <summary>获取模板并填充 1 个参数（避免 <c>params object[]</c> 堆分配）。</summary>
        public static string Format(uint id, object arg0)
        {
            string template = Get(id);
            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, arg0);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        /// <summary>获取模板并填充 2 个参数（避免 <c>params object[]</c> 堆分配）。</summary>
        public static string Format(uint id, object arg0, object arg1)
        {
            string template = Get(id);
            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, arg0, arg1);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        /// <summary>获取模板并填充 3 个参数（避免 <c>params object[]</c> 堆分配）。</summary>
        public static string Format(uint id, object arg0, object arg1, object arg2)
        {
            string template = Get(id);
            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, arg0, arg1, arg2);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        /// <summary>获取模板并填充任意个数参数；模板格式异常时安全回退原文。</summary>
        public static string Format(uint id, params object[] args)
        {
            string template = Get(id);
            if (args == null || args.Length == 0)
                return template;

            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        /// <summary>按服务端 <c>TipInfoMessage.id</c> 获取当前语种提示文案；缺条时返回 <c>"#tip:&lt;id&gt;"</c>。</summary>
        public static string GetTip(uint tipId)
        {
            if (tipId == 0u)
                return string.Empty;

            return DefaultStore.TryGetTipText(tipId, out string text)
                ? text
                : "#tip:" + tipId.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>尝试按服务端 <c>TipInfoMessage.id</c> 获取当前语种提示文案。</summary>
        public static bool TryGetTip(uint tipId, out string text)
        {
            return DefaultStore.TryGetTipText(tipId, out text);
        }

        /// <summary>
        /// 按服务端 <c>TipInfoMessage.id</c> 与 <c>parameters</c> 格式化提示文案。
        /// 未在语种包中查到该 <paramref name="tipId"/> 时返回 <c>null</c>，便于调用方执行业务兜底。
        /// </summary>
        public static string FormatTip(uint tipId, IList<string> parameters)
        {
            if (!DefaultStore.TryGetTipText(tipId, out string template))
                return null;

            if (parameters == null || parameters.Count == 0)
                return template;

            var args = new object[parameters.Count];
            for (int i = 0; i < parameters.Count; i++)
            {
                args[i] = parameters[i] ?? string.Empty;
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        /// <summary>向默认存储加载已解析的语种包。</summary>
        public static void LoadPack(LocalePack pack, bool asFallback = false)
        {
            DefaultStore.LoadPack(pack, asFallback);
        }

        /// <summary>从二进制字节向默认存储加载语种包。</summary>
        public static void LoadPackBytes(byte[] bytes, bool asFallback = false)
        {
            DefaultStore.LoadPackBytes(bytes, asFallback);
        }

        /// <summary>复位默认存储状态，供 PlayMode 重载与单元测试隔离清理。</summary>
        public static void ResetForTests(bool disableAutoProbe = false)
        {
            DefaultStore.Reset(disableAutoProbe);
        }
    }
}
