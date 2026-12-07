using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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

        /// <summary>服务端系统邮件/系统公告多语言内联令牌前缀。</summary>
        public const string WireTokenPrefix = "@@i18n:";

        /// <summary>引用业务配置表单元格的多语言令牌前缀：<c>@@i18n:tbl:&lt;TableName&gt;:&lt;RowId&gt;:&lt;FieldName&gt;</c>。</summary>
        public const string WireTableTokenPrefix = "@@i18n:tbl:";

        /// <summary>按 (配置表名, 行主键 ID, 字段名) 查询业务配置表多语言译文。</summary>
        public static bool TryGetTableText(string tableName, uint rowId, string fieldName, out string text)
        {
            return DefaultStore.TryGetTableText(tableName, rowId, fieldName, out text);
        }

        /// <summary>按 (配置表名, 行主键 ID, 字段名) 获取业务配置表多语言译文，未命中时回退 <paramref name="fallback"/>。</summary>
        public static string GetTableText(string tableName, uint rowId, string fieldName, string fallback = null)
        {
            return DefaultStore.TryGetTableText(tableName, rowId, fieldName, out string text)
                ? text
                : (fallback ?? string.Empty);
        }

        /// <summary>判断字符串是否为服务端多语言内联令牌。</summary>
        public static bool IsServerLocalizedToken(string raw)
        {
            return !string.IsNullOrEmpty(raw) && raw.StartsWith(WireTokenPrefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// 解析并按当前客户端语种渲染服务端下发的多语言令牌（用于系统邮件标题/正文与全服系统公告）。
        ///
        /// 安全边界：<paramref name="allowLocalizedToken"/> 为 <c>false</c> 时（如普通玩家聊天消息）一律原样返回，
        /// 严禁玩家伪造 <c>@@i18n:</c> 令牌；传统纯文本邮件/公告不以前缀开头，亦自动原样返回保持 100% 向后兼容。
        /// </summary>
        public static string ResolveServerText(string raw, bool allowLocalizedToken = true)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;
            if (!allowLocalizedToken || !raw.StartsWith(WireTokenPrefix, StringComparison.Ordinal))
                return raw;

            if (raw.StartsWith(WireTableTokenPrefix, StringComparison.Ordinal))
            {
                return TryResolveTableToken(raw, out string tableText) ? tableText : raw;
            }

            string payload = raw.Substring(WireTokenPrefix.Length);
            List<string> parts = SplitEscapedTokenParts(payload);
            if (parts.Count == 0 ||
                !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint textId) ||
                textId == UiTextIds.None)
            {
                return raw;
            }

            if (parts.Count == 1)
                return Get(textId);

            var args = new object[parts.Count - 1];
            for (int i = 1; i < parts.Count; i++)
            {
                string part = parts[i];
                if (part.StartsWith(WireTableTokenPrefix, StringComparison.Ordinal) &&
                    TryResolveTableToken(part, out string resolvedTableArg))
                {
                    args[i - 1] = resolvedTableArg;
                }
                else
                {
                    args[i - 1] = part;
                }
            }
            return Format(textId, args);
        }

        private static bool TryResolveTableToken(string token, out string tableText)
        {
            tableText = null;
            if (string.IsNullOrEmpty(token) || !token.StartsWith(WireTableTokenPrefix, StringComparison.Ordinal))
                return false;

            string spec = token.Substring(WireTableTokenPrefix.Length);
            int c1 = spec.IndexOf(':');
            int c2 = c1 > 0 ? spec.IndexOf(':', c1 + 1) : -1;
            if (c1 > 0 && c2 > c1 + 1 && c2 + 1 < spec.Length)
            {
                string tableName = spec.Substring(0, c1);
                string rowIdStr = spec.Substring(c1 + 1, c2 - c1 - 1);
                string fieldName = spec.Substring(c2 + 1);
                if (uint.TryParse(rowIdStr, NumberStyles.None, CultureInfo.InvariantCulture, out uint rowId) &&
                    TryGetTableText(tableName, rowId, fieldName, out tableText))
                {
                    return true;
                }
            }
            return false;
        }

        private static List<string> SplitEscapedTokenParts(string payload)
        {
            var result = new List<string>(4);
            var sb = new StringBuilder(payload.Length);
            for (int i = 0; i < payload.Length; i++)
            {
                char ch = payload[i];
                if (ch == '\\' && i + 1 < payload.Length)
                {
                    char next = payload[++i];
                    switch (next)
                    {
                        case '\\': sb.Append('\\'); break;
                        case '|': sb.Append('|'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        default: sb.Append('\\').Append(next); break;
                    }
                }
                else if (ch == '|')
                {
                    result.Add(sb.ToString());
                    sb.Length = 0;
                }
                else
                {
                    sb.Append(ch);
                }
            }
            result.Add(sb.ToString());
            return result;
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
