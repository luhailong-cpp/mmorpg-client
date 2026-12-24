using System;
using System.Collections.Generic;
using MmorpgClient.Localization;
using UnityEngine;

namespace MmorpgClient.Core
{
    /// <summary>仅本次进程生效的启动参数，不写入已保存的设置。</summary>
    public static class ClientLaunchArguments
    {
        public static bool ManualPlay => HasFlag(Environment.GetCommandLineArgs(), "-manual-play");
        public static string GatewayOverride => GetValue(Environment.GetCommandLineArgs(), "-gateway") ?? ResolveWebDevGatewayOverride();
        public static string PassportOriginOverride => GetValue(Environment.GetCommandLineArgs(), "-passport-origin");
        public static string PassportClientIdOverride => GetValue(Environment.GetCommandLineArgs(), "-passport-client-id");
        public static string PassportRedirectUriOverride => GetValue(Environment.GetCommandLineArgs(), "-passport-redirect-uri");
        public static string LanguageOverride => ParseLanguageOverride(Environment.GetCommandLineArgs());
        public static string WebAccountOverride => ResolveWebDevQueryValue("account");
        public static string WebPasswordOverride => ResolveWebDevQueryValue("password");

        public static string ParseLanguageOverride(IReadOnlyList<string> args) => ClientLocalizationBootstrap.ParseLanguageOverride(args);

        /// <summary>解析 URL 查询参数（忽略大小写，按 UTF-8 解码）。</summary>
        public static string ParseQueryValue(string url, string key)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key)) return null;
            int queryIndex = url.IndexOf('?');
            if (queryIndex < 0 || queryIndex + 1 >= url.Length) return null;
            int fragmentIndex = url.IndexOf('#', queryIndex + 1);
            string query = fragmentIndex >= 0
                ? url.Substring(queryIndex + 1, fragmentIndex - queryIndex - 1)
                : url.Substring(queryIndex + 1);
            foreach (var part in query.Split('&'))
            {
                if (string.IsNullOrEmpty(part)) continue;
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string name = Uri.UnescapeDataString(part.Substring(0, eq).Replace('+', ' '));
                if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase)) continue;
                string value = Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' ')).Trim();
                return value.Length == 0 ? null : value;
            }
            return null;
        }

        /// <summary>
        /// 仅限 WebGL 开发构建：解析浏览器地址里的 gateway 覆盖值。
        /// 支持 <c>?gateway=origin</c>（同源反代免 CORS）或显式 URL；回环页面未传时自动走同源。
        /// </summary>
        public static string ResolveWebUrlGateway(string absoluteUrl)
        {
            if (string.IsNullOrWhiteSpace(absoluteUrl)) return null;
            string raw = ParseQueryValue(absoluteUrl, "gateway");
            if (string.Equals(raw, "origin", StringComparison.OrdinalIgnoreCase))
                return ResolveOrigin(absoluteUrl);
            if (!string.IsNullOrEmpty(raw))
                return raw.TrimEnd('/');
            if (Uri.TryCreate(absoluteUrl, UriKind.Absolute, out var uri) &&
                uri.IsLoopback &&
                (string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)))
                return ResolveOrigin(absoluteUrl);
            return null;
        }

        public static string ResolveOrigin(string absoluteUrl)
        {
            if (string.IsNullOrWhiteSpace(absoluteUrl) || !Uri.TryCreate(absoluteUrl, UriKind.Absolute, out var uri))
                return null;
            return uri.IsDefaultPort ? $"{uri.Scheme}://{uri.Host}" : $"{uri.Scheme}://{uri.Host}:{uri.Port}";
        }

        private static string ResolveWebDevGatewayOverride()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Debug.isDebugBuild ? ResolveWebUrlGateway(Application.absoluteURL) : null;
#else
            return null;
#endif
        }

        private static string ResolveWebDevQueryValue(string key)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Debug.isDebugBuild ? ParseQueryValue(Application.absoluteURL, key) : null;
#else
            return null;
#endif
        }

        internal static bool HasFlag(IReadOnlyList<string> args, string flag)
        {
            if (args == null) return false;
            for (int i = 1; i < args.Count; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string GetValue(IReadOnlyList<string> args, string key)
        {
            if (args == null) return null;
            for (int i = 1; i < args.Count; i++)
            {
                var arg = args[i];
                if (string.Equals(arg, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith("-"))
                        return args[i + 1];
                }
                else if (arg != null && arg.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                {
                    var value = arg.Substring(key.Length + 1);
                    if (!string.IsNullOrWhiteSpace(value)) return value;
                }
            }
            return null;
        }
    }
}
