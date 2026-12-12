using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using MmorpgClient.Localization;

namespace MmorpgClient.Net
{
    /// <summary>
    /// 单玩家一个待确认槽。独占锁、落盘刷新与同目录原子提交；未知记录不能被另一请求覆盖。
    /// <para>
    /// 槽位属于「角色 + 写入时的归属修订号」。构造时给了修订号来源(ownerRevision,取 GameClient.OwnerRevision)的存储,
    /// 把写入时的修订号记在文件首行。读到的记录与当前修订号都已知且不同,说明角色换过主人:过户前服务端要求这名角色的
    /// 在途操作全部了结,所以这条记录已经作废,一律按不存在处理,不恢复也不重发。任一方未知(0、旧格式文件)时照旧保留,
    /// 不会把本人的记录藏起来。
    /// </para>
    /// <para>
    /// 构造时给了保留期(maxAge)的存储,另把这笔请求第一次落盘的时刻记在首部,状态转换时沿用不改。距今超过保留期的记录同样
    /// 按不存在处理:服务端只把这类请求的收据留有限的时间,更老的原件重放过去会被当成新请求再办一次(见 MatchRequestMaxAge)。
    /// 本机时钟被拨回时记录看起来来自未来,距离不超过保留期的仍然有效,所以真实寿命的上限是保留期的两倍。
    /// 没给保留期的存储不记时刻、永不过期,文件格式与原来相同;时刻未知(没有这一行)的记录也不按时间作废。
    /// </para>
    /// </summary>
    public sealed class DurableRequestFileStore
    {
        private const string OwnerPrefix = "@owner-revision:";
        private const string FirstSavedPrefix = "@first-saved-utc-ms:";
        /// <summary>
        /// 匹配与组队请求(入队、组队动作、整队开战)的本机原件保留期。与服务端的约定:match 把这些请求的终态收据从第一次落库起留 30 天
        /// (服务端 go/match/internal/logic/request_receipt_purge.go 的 requestReceiptRetention),客户端只重放 7 天内的原件。
        /// 算上时钟拨回,原件最多活 14 天,仍远短于服务端那一头。要改长,先确认这一点还成立。
        /// </summary>
        public static readonly TimeSpan MatchRequestMaxAge = TimeSpan.FromDays(7);
        private readonly string _directory;
        private readonly Func<ulong> _ownerRevision;
        private readonly long _maxAgeMs; // 0 = 不限期
        private readonly Func<long> _utcNowMs;
        public DurableRequestFileStore(string directory, Func<ulong> ownerRevision = null, TimeSpan? maxAge = null, Func<long> utcNowMs = null)
        {
            _directory = directory ?? throw new ArgumentNullException(nameof(directory));
            _ownerRevision = ownerRevision;
            if (maxAge.HasValue && maxAge.Value <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(maxAge));
            _maxAgeMs = maxAge.HasValue ? (long)maxAge.Value.TotalMilliseconds : 0;
            _utcNowMs = utcNowMs ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }
        public static DurableRequestFileStore ForOrigin(string directory,string gatewayBaseUrl,Func<ulong> ownerRevision=null,TimeSpan? maxAge=null,Func<long> utcNowMs=null)
        {
            using var hash=SHA256.Create();
            string origin=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(gatewayBaseUrl.TrimEnd('/')))).Replace("-","");
            return new DurableRequestFileStore(Path.Combine(directory,origin),ownerRevision,maxAge,utcNowMs);
        }
        private string PathFor(ulong player) => Path.Combine(_directory, player.ToString(CultureInfo.InvariantCulture) + ".pending");

        private ulong CurrentRevision => _ownerRevision?.Invoke() ?? 0;

        /// <summary>
        /// 拆出首部记的修订号与首次落盘时刻(各占一行,先修订号后时刻,都可以没有),返回正文。
        /// 没有某一行(旧格式,或写入时未知)时对应的值为 0;两行都没有时正文就是全文。
        /// </summary>
        private static string Unwrap(string text, out ulong recorded, out long firstSavedMs)
        {
            recorded = 0; firstSavedMs = 0;
            string body = text;
            // 首部不合规:不猜,整份原样交给调用方,由它按损坏处理。
            if (!TakeHeaderLine(ref body, OwnerPrefix, out ulong revision) || !TakeHeaderLine(ref body, FirstSavedPrefix, out ulong saved)
                || saved > long.MaxValue) return text;
            recorded = revision; firstSavedMs = (long)saved;
            return body;
        }

        /// <summary>body 以 prefix 开头时取出这一行的数值、把 body 推到下一行;不以它开头时 value 为 0。这一行不合规返回 false。</summary>
        private static bool TakeHeaderLine(ref string body, string prefix, out ulong value)
        {
            value = 0;
            if (body == null || !body.StartsWith(prefix, StringComparison.Ordinal)) return true;
            int end = body.IndexOf('\n');
            if (end < 0 || !ulong.TryParse(body.Substring(prefix.Length, end - prefix.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out value) || value == 0)
            {
                value = 0;
                return false;
            }
            body = body.Substring(end + 1);
            return true;
        }

        /// <summary>这条记录是角色换主人之前留下的(两边修订号都已知且不同)。</summary>
        private static bool Superseded(ulong recorded, ulong current) => current != 0 && recorded != 0 && recorded != current;

        /// <summary>
        /// 这条记录已作废:角色换主人之前留下的,或第一次落盘的时刻与现在相差(往前往后都算)超过保留期。
        /// 存储不限期、或记录没记时刻时,不按时间作废。
        /// </summary>
        private bool Stale(ulong recorded, long firstSavedMs, ulong current) =>
            Superseded(recorded, current) || (_maxAgeMs > 0 && firstSavedMs != 0 && Math.Abs(_utcNowMs() - firstSavedMs) > _maxAgeMs);

        /// <summary>读出正文与首次落盘时刻,返回这条记录是否已作废(见 Stale)。</summary>
        private bool ReadStale(string path, ulong current, out string value, out long firstSavedMs)
        {
            value = Unwrap(File.ReadAllText(path, Encoding.UTF8), out ulong recorded, out firstSavedMs);
            return Stale(recorded, firstSavedMs, current);
        }

        /// <summary>同一存储实例、角色与原始字节的快照；Value 只供解析，不能作为删除凭证。</summary>
        public sealed class Snapshot
        {
            private readonly DurableRequestFileStore _owner;
            private readonly ulong _player;
            private readonly string _path;
            private readonly long _length;
            private readonly byte[] _digest;
            public string Value { get; }

            internal Snapshot(DurableRequestFileStore owner, ulong player, string path, long length, byte[] digest, string value)
            {
                _owner = owner; _player = player; _path = path; _length = length;
                _digest = (byte[])digest.Clone(); Value = value;
            }

            internal bool BelongsTo(DurableRequestFileStore owner, ulong player, string path) =>
                ReferenceEquals(_owner, owner) && _player == player && _path == path;

            public bool Matches(Snapshot other)
            {
                if (other == null || !other.BelongsTo(_owner, _player, _path)
                    || _length != other._length || _digest.Length != other._digest.Length) return false;
                for (int i = 0; i < _digest.Length; i++)
                    if (_digest[i] != other._digest[i]) return false;
                return true;
            }
        }

        /// <summary>
        /// 手动恢复时取得用于判坏与确认删除的同一份字节。超长文件仍流式扫描完整内容，内存有界，耗时随文件大小增长。
        /// 不存在返回 null；锁冲突、读取和权限故障抛出，不能把“无法读取”当成已获准删除的记录。
        /// </summary>
        public Snapshot ReadSnapshot(ulong player)
        {
            if (player == 0) throw new ArgumentOutOfRangeException(nameof(player));
            string target = Path.GetFullPath(PathFor(player));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using var guard = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return ReadSnapshotUnderLock(player, target);
        }

        /// <summary>只删除玩家已经确认的原始内容；快照跨角色、跨存储实例或内容被替换时均拒绝。</summary>
        public void ClearSnapshot(ulong player, Snapshot expected)
        {
            if (expected == null) throw new ArgumentNullException(nameof(expected));
            string target = Path.GetFullPath(PathFor(player));
            if (!expected.BelongsTo(this, player, target)) throw new ArgumentException("Snapshot does not belong to the current player or store.", nameof(expected));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using var guard = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Snapshot current = ReadSnapshotUnderLock(player, target);
            if (current == null) return;
            if (!expected.Matches(current)) throw new InvalidOperationException("Pending record has been replaced.");
            // 读取句柄已关闭，否则 Windows 的 FileShare.Read 会挡住自己的删除。
            // 比较至删除始终持 .lock，和 Save / Transition / Clear 共用同库写者协议；不承诺阻止绕锁的外部文件操作。
            File.Delete(target);
        }

        private Snapshot ReadSnapshotUnderLock(ulong player, string target)
        {
            FileStream input;
            try { input = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            long length;
            byte[] digest;
            string value = UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0001);
            ulong recorded = 0;
            long firstSavedMs = 0;
            using (input)
            using (var hash = SHA256.Create())
            {
                length = input.Length;
                digest = hash.ComputeHash(input);
                if (length > 0 && length <= 65536)
                {
                    input.Position = 0;
                    try
                    {
                        // 只接受 UTF8，兼容其 BOM；禁用其他编码探测，避免不同原始字节被容错解码成同一条记录。
                        using var reader = new StreamReader(input, new UTF8Encoding(true, true), false, 4096, true);
                        string text = Unwrap(reader.ReadToEnd(), out recorded, out firstSavedMs);
                        if (!string.IsNullOrEmpty(text)) value = text;
                    }
                    catch (DecoderFallbackException) { value = UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0001); }
                }
            }
            // 换主人之前留下的、或超过保留期的记录已作废:两个调用方都持着 .lock,就地删掉,按不存在回。读取句柄此时已关闭。
            if (Stale(recorded, firstSavedMs, CurrentRevision)) { File.Delete(target); return null; }
            return new Snapshot(this, player, target, length, digest, value);
        }

        public string Load(ulong player)
        {
            try
            {
                var path = PathFor(player);
                if (!File.Exists(path)) return "";
                if (new FileInfo(path).Length > 65536) return UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0001);
                // 不持锁,只读不删:作废记录留给下一次 Save / Clear / ReadSnapshot 在锁内处理。
                if (ReadStale(path, CurrentRevision, out string saved, out _)) return "";
                return string.IsNullOrEmpty(saved) ? UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0001) : saved;
            }
            catch (IOException) { return UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0002); }
            catch (UnauthorizedAccessException) { return UiText.Get(UiTextIds.NET_DURABLEREQUESTFILESTORE_0002); }
        }
        /// <summary>
        /// 调用方内存里还挂着的原件 value 是否已作废:磁盘上仍是这一份,而它超过了保留期、或是角色换主人之前留下的。
        /// 作废的原件不能再重放。文件不在、已换成别的内容、或读不出来时回 false,交给调用方原有的流程。
        /// </summary>
        public bool Retired(ulong player, string value)
        {
            try
            {
                var path = PathFor(player);
                return File.Exists(path) && new FileInfo(path).Length <= 65536
                    && ReadStale(path, CurrentRevision, out string saved, out _) && saved == value;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        public void Save(ulong player, string value) => Commit(player, value, null);
        public void Transition(ulong player, string expected, string value)
        {
            if (string.IsNullOrEmpty(expected)) throw new ArgumentException("Original pending record is required.");
            Commit(player, value, expected);
        }
        private void Commit(ulong player, string value, string expected)
        {
            ulong revision = CurrentRevision;
            // 正文不得以首部标记开头,否则读回时会被当成修订号或时刻。
            if (player == 0 || string.IsNullOrEmpty(value) || value.StartsWith(OwnerPrefix, StringComparison.Ordinal)
                || value.StartsWith(FirstSavedPrefix, StringComparison.Ordinal)) throw new InvalidDataException("Recovery record rejected: empty player or value, or the value starts with a reserved header prefix.");
            Directory.CreateDirectory(_directory);
            var target = PathFor(player); var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using var guard = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            bool onDisk = File.Exists(target);
            string current = null;
            long firstSavedMs = 0;
            // 换主人之前留下的、或超过保留期的记录已作废:当它不存在,新记录直接顶替。
            bool exists = onDisk && !ReadStale(target, revision, out current, out firstSavedMs);
            if (exists)
            {
                if (current == value) return;
                if (expected == null || current != expected) throw new InvalidOperationException("Another pending request already exists.");
            }
            else if (expected != null) throw new InvalidOperationException("Original pending record has changed.");
            // 状态转换沿用原记录的首次落盘时刻:保留期从这笔请求第一次出现算起。新记录、或原记录没记时刻的,记现在。
            if (!exists || firstSavedMs == 0) firstSavedMs = _utcNowMs();
            // 修订号已知时记一行;限期的存储再记一行首次落盘时刻。
            string content = (revision == 0 ? "" : OwnerPrefix + revision.ToString(CultureInfo.InvariantCulture) + "\n")
                + (_maxAgeMs > 0 ? FirstSavedPrefix + firstSavedMs.ToString(CultureInfo.InvariantCulture) + "\n" : "") + value;
            if (Encoding.UTF8.GetByteCount(content) > 65536) throw new InvalidDataException("Recovery record exceeds 65536 bytes.");
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    var data = Encoding.UTF8.GetBytes(content); output.Write(data, 0, data.Length); output.Flush(true);
                }
                if (onDisk) File.Replace(temporary, target, null); else File.Move(temporary, target);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        public void Clear(ulong player, string expected = null)
        {
            Directory.CreateDirectory(_directory); var target = PathFor(player);
            using var guard = new FileStream(target + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            // 换主人之前留下的、或超过保留期的记录已作废,不参与比对,直接删。
            if (expected != null && File.Exists(target)
                && !ReadStale(target, CurrentRevision, out string current, out _) && current != expected)
                throw new InvalidOperationException("Pending record has been replaced.");
            File.Delete(target);
        }
    }
}
