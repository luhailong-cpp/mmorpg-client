using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using MmorpgClient.Localization.Generated;

namespace MmorpgClient.Localization
{
    /// <summary>
    /// 纯 C# 多语言运行时只读快照存储（零 <c>UnityEngine</c> 依赖）。
    ///
    /// 设计要点：
    /// <list type="bullet">
    ///   <item>每次加载或热切语言都构建全新不可变 <see cref="Snapshot"/> 后通过 <c>volatile</c> 引用原子替换，读路径无锁且线程安全。</item>
    ///   <item>维护 <c>_active</c>（当前语种）与 <c>_fallback</c>（默认语种 <c>zh_cn</c>）两级查找；外部若加载精简语种包，缺省条目仍自动回退默认语种。</item>
    ///   <item>非 WebGL/Android 平台在未显式引导（例如 EditMode 单元测试直接调用纯 C# 模型）时，自动从磁盘探测默认语种包 <c>StreamingAssets/Localization/locale_zh_cn.pb</c> 一次。</item>
    /// </list>
    /// </summary>
    public sealed class UiLocalizationStore
    {
        private readonly struct TableTextKey : IEquatable<TableTextKey>
        {
            public readonly string TableName;
            public readonly uint RowId;
            public readonly string FieldName;

            public TableTextKey(string tableName, uint rowId, string fieldName)
            {
                TableName = tableName ?? string.Empty;
                RowId = rowId;
                FieldName = fieldName ?? string.Empty;
            }

            public bool Equals(TableTextKey other)
            {
                return RowId == other.RowId
                    && string.Equals(TableName, other.TableName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(FieldName, other.FieldName, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj) => obj is TableTextKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(TableName);
                    hash = (hash * 397) ^ (int)RowId;
                    hash = (hash * 397) ^ StringComparer.OrdinalIgnoreCase.GetHashCode(FieldName);
                    return hash;
                }
            }
        }

        private sealed class Snapshot
        {
            public readonly string LanguageCode;
            public readonly Dictionary<uint, string> UiTexts;
            public readonly Dictionary<uint, string> TipTexts;
            public readonly Dictionary<TableTextKey, string> TableTexts;
            public readonly int Version;

            public Snapshot(
                string languageCode,
                Dictionary<uint, string> uiTexts,
                Dictionary<uint, string> tipTexts,
                Dictionary<TableTextKey, string> tableTexts,
                int version)
            {
                LanguageCode = languageCode;
                UiTexts = uiTexts;
                TipTexts = tipTexts;
                TableTexts = tableTexts;
                Version = version;
            }
        }

        private volatile Snapshot _active;
        private volatile Snapshot _fallback;
        private int _versionCounter;
        private bool _autoProbed;
        private bool _autoProbeDisabled;

        /// <summary>当前生效语种代码（未加载时返回 <see cref="UiLanguageCatalog.DefaultLanguage"/>）。</summary>
        public string CurrentLanguage => _active?.LanguageCode ?? UiLanguageCatalog.DefaultLanguage;

        /// <summary>是否已成功加载任意语种包。</summary>
        public bool IsLoaded => _active != null;

        /// <summary>当前语种快照单调递增版本号（每次切换或重载递增，可用于缓存失效）。</summary>
        public int SnapshotVersion => _active?.Version ?? 0;

        /// <summary>当活动语种包加载或热切完成后触发，参数为新语种代码（如 <c>"zh_cn"</c>、<c>"en"</c>）。</summary>
        public event Action<string> LanguageChanged;

        /// <summary>加载已解析的 <see cref="LocalePack"/>。</summary>
        /// <param name="pack">导表器生成的语种包对象。</param>
        /// <param name="asFallback">
        /// 为 <c>true</c> 时仅写入兜底回退快照，不替换当前语种也不触发 <see cref="LanguageChanged"/>。
        /// </param>
        public void LoadPack(LocalePack pack, bool asFallback = false)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));

            string normalizedLang = UiLanguageCatalog.NormalizeOrDefault(pack.LanguageCode);
            var uiMap = new Dictionary<uint, string>(pack.UiTexts.Count);
            for (int i = 0; i < pack.UiTexts.Count; i++)
            {
                var entry = pack.UiTexts[i];
                if (entry != null && entry.Id != 0u)
                {
                    uiMap[entry.Id] = entry.Text ?? string.Empty;
                }
            }

            var tipMap = new Dictionary<uint, string>(pack.TipTexts.Count);
            for (int i = 0; i < pack.TipTexts.Count; i++)
            {
                var entry = pack.TipTexts[i];
                if (entry != null && entry.Id != 0u)
                {
                    tipMap[entry.Id] = entry.Text ?? string.Empty;
                }
            }

            var tableMap = new Dictionary<TableTextKey, string>(pack.TableTexts.Count);
            for (int i = 0; i < pack.TableTexts.Count; i++)
            {
                var entry = pack.TableTexts[i];
                if (entry != null && !string.IsNullOrEmpty(entry.TableName) && !string.IsNullOrEmpty(entry.FieldName))
                {
                    tableMap[new TableTextKey(entry.TableName, entry.RowId, entry.FieldName)] = entry.Text ?? string.Empty;
                }
            }

            if (asFallback)
            {
                _fallback = new Snapshot(normalizedLang, uiMap, tipMap, tableMap, 0);
                return;
            }

            int nextVersion = ++_versionCounter;
            var snapshot = new Snapshot(normalizedLang, uiMap, tipMap, tableMap, nextVersion);
            if (string.Equals(normalizedLang, UiLanguageCatalog.DefaultLanguage, StringComparison.OrdinalIgnoreCase))
            {
                _fallback = snapshot;
            }

            _active = snapshot;
            _autoProbed = true;
            LanguageChanged?.Invoke(snapshot.LanguageCode);
        }

        /// <summary>从 proto3 二进制字节解析并加载语种包。</summary>
        public void LoadPackBytes(byte[] bytes, bool asFallback = false)
        {
            if (bytes == null || bytes.Length == 0)
                throw new ArgumentException("Locale pack bytes must not be null or empty.", nameof(bytes));

            var pack = LocalePack.Parser.ParseFrom(bytes);
            LoadPack(pack, asFallback);
        }

        /// <summary>
        /// 换上新的活动语种包，返回「换之前查得到的每条文案对象 → 同一条目在新语种下的文案」，
        /// 供界面把仍显示旧语种的标签就地换掉（UI 文案、Tip 文案、配置表文字三类都在内）。
        /// 对照按字符串对象本身建立，不按内容：不同编号可能中文相同、英文不同，按内容会换错；
        /// <see cref="TryGetUiText"/> 每次返回快照里的同一个对象，所以标签上的对象认得出是哪一条。
        /// 首次加载（之前没有任何快照）返回空表。
        /// </summary>
        public IReadOnlyDictionary<string, string> SwitchActivePackBytes(byte[] bytes)
        {
            Snapshot previousActive = _active;
            Snapshot previousFallback = _fallback;
            LoadPackBytes(bytes, asFallback: false);

            var replacements = new Dictionary<string, string>(SameStringObject.Instance);
            AddReplacements(previousActive, replacements);
            if (previousFallback != previousActive) AddReplacements(previousFallback, replacements);
            return replacements;
        }

        private void AddReplacements(Snapshot previous, Dictionary<string, string> replacements)
        {
            if (previous == null) return;
            foreach (var entry in previous.UiTexts)
                if (entry.Value.Length > 0 && TryGetUiText(entry.Key, out string text) && !ReferenceEquals(text, entry.Value))
                    replacements[entry.Value] = text;
            foreach (var entry in previous.TipTexts)
                if (entry.Value.Length > 0 && TryGetTipText(entry.Key, out string text) && !ReferenceEquals(text, entry.Value))
                    replacements[entry.Value] = text;
            foreach (var entry in previous.TableTexts)
                if (entry.Value.Length > 0
                    && TryGetTableText(entry.Key.TableName, entry.Key.RowId, entry.Key.FieldName, out string text)
                    && !ReferenceEquals(text, entry.Value))
                    replacements[entry.Value] = text;
        }

        /// <summary>按对象身份比较字符串（Unity 的 .NET Standard 2.1 没有 <c>ReferenceEqualityComparer</c>）。</summary>
        private sealed class SameStringObject : IEqualityComparer<string>
        {
            public static readonly SameStringObject Instance = new SameStringObject();
            public bool Equals(string x, string y) => ReferenceEquals(x, y);
            public int GetHashCode(string text) => RuntimeHelpers.GetHashCode(text);
        }

        /// <summary>按常量 ID 查询 UI 文案（当前语种 → 默认语种兜底）。</summary>
        public bool TryGetUiText(uint id, out string text)
        {
            if (id == UiTextIds.None)
            {
                text = string.Empty;
                return false;
            }

            EnsureAutoProbed();

            var active = _active;
            if (active != null && active.UiTexts.TryGetValue(id, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            var fallback = _fallback;
            if (fallback != null && fallback.UiTexts.TryGetValue(id, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            text = null;
            return false;
        }

        /// <summary>按服务端 Tip ID 查询提示文案（当前语种 → 默认语种兜底）。</summary>
        public bool TryGetTipText(uint tipId, out string text)
        {
            if (tipId == 0u)
            {
                text = string.Empty;
                return false;
            }

            EnsureAutoProbed();

            var active = _active;
            if (active != null && active.TipTexts.TryGetValue(tipId, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            var fallback = _fallback;
            if (fallback != null && fallback.TipTexts.TryGetValue(tipId, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            text = null;
            return false;
        }

        /// <summary>按 (配置表名, 行主键 ID, 字段名) 查询当前语种的业务配置表文本（当前语种 → 默认语种兜底）。</summary>
        public bool TryGetTableText(string tableName, uint rowId, string fieldName, out string text)
        {
            if (string.IsNullOrEmpty(tableName) || string.IsNullOrEmpty(fieldName))
            {
                text = null;
                return false;
            }

            EnsureAutoProbed();

            var key = new TableTextKey(tableName, rowId, fieldName);
            var active = _active;
            if (active != null && active.TableTexts.TryGetValue(key, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            var fallback = _fallback;
            if (fallback != null && fallback.TableTexts.TryGetValue(key, out text) && !string.IsNullOrEmpty(text))
            {
                return true;
            }

            text = null;
            return false;
        }

        /// <summary>复位存储快照与事件订阅（供 PlayMode 重载与单元测试隔离清理）。</summary>
        public void Reset(bool disableAutoProbe = false)
        {
            _active = null;
            _fallback = null;
            _versionCounter = 0;
            _autoProbed = false;
            _autoProbeDisabled = disableAutoProbe;
            LanguageChanged = null;
        }

        private void EnsureAutoProbed()
        {
            if (_active != null || _autoProbed || _autoProbeDisabled)
                return;

            _autoProbed = true;

#if !(UNITY_WEBGL || UNITY_ANDROID) || UNITY_EDITOR
            string defaultFile = UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.DefaultLanguage);
            string resolved = TryFindDefaultPackOnDisk(defaultFile);
            if (string.IsNullOrEmpty(resolved))
                return;

            try
            {
                byte[] bytes = File.ReadAllBytes(resolved);
                if (bytes == null || bytes.Length == 0)
                    return;

                var pack = LocalePack.Parser.ParseFrom(bytes);
                string normalizedLang = UiLanguageCatalog.NormalizeOrDefault(pack.LanguageCode);
                var uiMap = new Dictionary<uint, string>(pack.UiTexts.Count);
                for (int i = 0; i < pack.UiTexts.Count; i++)
                {
                    var entry = pack.UiTexts[i];
                    if (entry != null && entry.Id != 0u)
                        uiMap[entry.Id] = entry.Text ?? string.Empty;
                }

                var tipMap = new Dictionary<uint, string>(pack.TipTexts.Count);
                for (int i = 0; i < pack.TipTexts.Count; i++)
                {
                    var entry = pack.TipTexts[i];
                    if (entry != null && entry.Id != 0u)
                        tipMap[entry.Id] = entry.Text ?? string.Empty;
                }

                var tableMap = new Dictionary<TableTextKey, string>(pack.TableTexts.Count);
                for (int i = 0; i < pack.TableTexts.Count; i++)
                {
                    var entry = pack.TableTexts[i];
                    if (entry != null && !string.IsNullOrEmpty(entry.TableName) && !string.IsNullOrEmpty(entry.FieldName))
                        tableMap[new TableTextKey(entry.TableName, entry.RowId, entry.FieldName)] = entry.Text ?? string.Empty;
                }

                int nextVersion = ++_versionCounter;
                var snapshot = new Snapshot(normalizedLang, uiMap, tipMap, tableMap, nextVersion);
                _fallback = snapshot;
                _active = snapshot;
            }
            catch
            {
                // 自动探测仅作 EditMode/纯 C# 单测便利兜底；失败时静默退回 #id，不中断业务调用。
            }
#endif
        }

#if !(UNITY_WEBGL || UNITY_ANDROID) || UNITY_EDITOR
        private static string TryFindDefaultPackOnDisk(string fileName)
        {
            string[] roots =
            {
                Environment.CurrentDirectory,
                AppDomain.CurrentDomain.BaseDirectory,
            };

            string[] relativeCandidates =
            {
                Path.Combine("Assets", "StreamingAssets", "Localization", fileName),
                Path.Combine("StreamingAssets", "Localization", fileName),
                Path.Combine("Localization", fileName),
                Path.Combine("mmorpg-client", "Assets", "StreamingAssets", "Localization", fileName),
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string current = roots[r];
                for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(current); depth++)
                {
                    for (int c = 0; c < relativeCandidates.Length; c++)
                    {
                        string candidate = Path.Combine(current, relativeCandidates[c]);
                        if (File.Exists(candidate))
                            return candidate;
                    }

                    var parent = Directory.GetParent(current);
                    current = parent?.FullName;
                }
            }

            return null;
        }
#endif
    }
}
