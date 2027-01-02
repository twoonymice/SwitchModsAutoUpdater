using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.11: Escalating deep file matching for every mod type:
    //   Step 1: Archive file lists, sizes and CRC32 via HTTP Range reads (.zip, .7z, .rar) across all uploads,
    //           with multi-variant subfolder splitting, persistent version-independent cache, and pool widening.
    //   Step 2: Individual small files (info.toml, config.json, .xmsbt, .prc, readme) via ZIP range reads.
    //   Step 3: Last-resort UI layout (SARC layout.arc, BFLYT panes) & texture (.bntx/.nutexb) content comparison.
    public static class DeepFileMatchV2211
    {
        public const int MaxStep1Candidates = 8;
        public const int MaxWidenedCandidates = 15;
        public const int MaxStep2Candidates = 6;
        public const int MaxUploadsPerMod = 6;
        public const int MaxFtpCrcFiles = 4;
        public const long MaxFtpCrcBytes = 4L * 1024 * 1024;
        public const long MaxLocalCrcFileBytes = 128L * 1024 * 1024;
        public const int MaxSmallFileBytes = 256 * 1024;
        public const long MaxSmallBudgetPerMod = 1024 * 1024;
        public const long MaxSmallCheapArchiveBytes = 25L * 1024 * 1024;   // fallback; v2.2.18 uses AutoLimitsV2218.DownloadCapBytes()   // 7z / solid RAR capped download (step 2), reused by step 3
        public const int MaxCheapArchiveCandidates = 2;
        public const long MaxRarEntryPackedBytes = 8L * 1024 * 1024;

        public static void ClampScanTimeoutV2218(HttpWebRequest req, int timeout, int rw)
        {
            if (req == null) return;
            if (BudgetDeadlineUtc != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow)
            {
                int remain = (int)(BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                if (remain < timeout) timeout = Math.Max(1, remain);
                if (remain < rw) rw = Math.Max(1, remain);
            }
            req.Timeout = timeout;
            req.ReadWriteTimeout = rw;
        }

        public const int MaxScanSeconds = 120;   // v2.2.22: 120 s worst-case ceiling per mod (raised from 60 s)
        public const long MaxFtpStep3Bytes = 4L * 1024 * 1024;   // v2.2.13: superseded by the per-connection limits
        public const long StreamCrcAboveV2213 = 8L * 1024 * 1024;
        public static int CapIntV2213(long v) { return v > int.MaxValue - 2 ? int.MaxValue - 2 : (int)Math.Max(0, v); }
        static string SafeExtV2224(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
            int dot = s.LastIndexOf('.');
            if (dot <= slash || dot == s.Length - 1) return "";
            return s.Substring(dot).ToLowerInvariant();
        }
        static string SafeFileNameV2224(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
            return slash >= 0 ? s.Substring(slash + 1) : s;
        }

        // Scan time budget shared with downloads and header walks (checked inside read loops).
        public static DateTime BudgetDeadlineUtc = DateTime.MaxValue;
        public static DateTime ScanStartedUtcV2218 = DateTime.MinValue;   // v2.2.18: start of the current Deep Scan, used to keep later steps inside 60 s
        public static bool BudgetExpired { get { return DateTime.UtcNow > BudgetDeadlineUtc || RateLimitRetryV2221.WallCapReached(); } }
        // v2.2.23: abort an in-flight download or header read when the scan budget ends, so one slow request
        // cannot carry a mod past the 120 s ceiling. Rate-limit retry pauses move the deadline, and the timer rechecks it.
        public static int ClampBudgetMsV2223(int ms)
        {
            if (BudgetDeadlineUtc == DateTime.MaxValue || ExtraCheckConsentV2218.AllowExtraNow) return ms;
            int remain = (int)(BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
            if (remain < 1) remain = 1;
            return remain < ms ? remain : ms;
        }
        public static IDisposable AbortAtBudgetV2223(HttpWebRequest req)
        {
            if (req == null || BudgetDeadlineUtc == DateTime.MaxValue || ExtraCheckConsentV2218.AllowExtraNow) return null;
            return new BudgetAbortV2223(req);
        }
        sealed class BudgetAbortV2223 : IDisposable
        {
            readonly HttpWebRequest req;
            readonly System.Threading.Timer timer;
            public BudgetAbortV2223(HttpWebRequest r)
            {
                req = r;
                int due = ClampBudgetMsV2223(int.MaxValue);
                timer = new System.Threading.Timer(Tick, null, due, System.Threading.Timeout.Infinite);
            }
            void Tick(object state)
            {
                try
                {
                    if (BudgetDeadlineUtc == DateTime.MaxValue || ExtraCheckConsentV2218.AllowExtraNow) return;
                    int remain = (int)(BudgetDeadlineUtc - DateTime.UtcNow).TotalMilliseconds;
                    if (remain > 20) { timer.Change(remain, System.Threading.Timeout.Infinite); return; }
                    req.Abort();
                }
                catch { }
            }
            public void Dispose() { try { timer.Dispose(); } catch { } }
        }
        public static Dictionary<string, long> ScanLocalFiles;
        public static int RarHeaderWalksForTest, RarHeaderSkipsForTest, RarEntryFetchesForTest, CheapDownloadsForTest;

        public static string LastDecidingStep = "";
        public static int FtpCrcReadsForTest;
        public static long FtpCrcBytesForTest;
        public static Func<string, List<UploadIndex>> UploadsHookForTest;
        public static Func<string, ArcEntry, byte[]> EntryBytesHookForTest;

        static readonly string[] KnownRoots = { "ui", "fighter", "stage", "sound", "effect", "camera", "stream;", "prebuilt;", "assist", "item", "spirits", "param", "skyline" };
        static readonly uint[] CrcTable = MakeCrcTable();
        static readonly object cacheLock = new object();
        static readonly object fileLock = new object();
        static readonly Dictionary<string, ModFileIndex> memCache = new Dictionary<string, ModFileIndex>();

        public sealed class ArcEntry
        {
            public string Path = "";
            public long Size = -1;
            public uint Crc32;
            public bool HasCrc;
            public long CompSize = -1;
            public int Method = -1;
            public long LocalHeaderOffset = -1;
            // v2.2.11 RAR single-entry reads
            public long HeaderEnd = -1;
            public bool Solid;
            public long PrefixEnd = -1;
        }

        public sealed class DlBudgetStream : Stream
        {
            readonly Stream inner;
            public DlBudgetStream(Stream s) { inner = s; }
            public override int Read(byte[] b, int o, int c) { if (BudgetExpired) throw new IOException("scan budget exceeded"); return inner.Read(b, o, c); }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin r) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
            protected override void Dispose(bool d) { if (d) inner.Dispose(); base.Dispose(d); }
        }

        // Full download honouring the scan budget; returns false on failure / cap / budget.
        public static bool DownloadCapped(string url, string dest, long cap)
        {
            try
            {
                if (BudgetExpired) return false;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; ClampScanTimeoutV2218(req, 20000, 20000);
                using (AbortAtBudgetV2223(req))
                using (var r = req.GetResponse())
                using (var st = new DlBudgetStream(r.GetResponseStream()))
                {
                var dlSwV2218 = System.Diagnostics.Stopwatch.StartNew();   // v2.2.18 download speed sample
                long got = 0;
                using (var fo = File.Create(dest))
                {
                    var buf = new byte[81920]; int n;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0)
                    {
                        got += n;
                        if (got > cap || BudgetExpired) return false;
                        fo.Write(buf, 0, n);
                    }
                }
                AutoLimitsV2218.RecordDownload(got, dlSwV2218);
                return true;
                }
            }
            catch { return false; }
        }

        public sealed class UploadIndex
        {
            public string UploadId = "";
            public string FileName = "";
            public string Url = "";
            public long FileSize;
            public bool IsArchived;   // v2.2.24: older/archived upload from _aArchivedFiles
            public List<ArcEntry> Entries = new List<ArcEntry>();
        }

        public sealed class ModFileIndex
        {
            public string ModId = "";
            public DateTime Fetched;
            public List<UploadIndex> Uploads = new List<UploadIndex>();
        }

        // ---------------- CRC32 ----------------
        static uint[] MakeCrcTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public static uint Crc32Bytes(byte[] d, int off, int len)
        {
            uint c = 0xFFFFFFFFu;
            int end = off + len;
            for (int i = off; i < end; i++) c = CrcTable[(c ^ d[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        public static uint CrcUpdateV2212(uint c, byte[] d, int off, int len)
        {
            for (int i = off; i < off + len; i++) c = CrcTable[(c ^ d[i]) & 0xFF] ^ (c >> 8);
            return c;
        }

        public static bool TryCrc32File(string path, out uint crc)
        {
            crc = 0;
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length > FileReadLimitV2213.LocalLimitBytes) return false;   // v2.2.13 SD card / USB limit
                uint c = 0xFFFFFFFFu;
                var buf = new byte[65536];
                using (var s = File.OpenRead(path))
                {
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        for (int i = 0; i < n; i++) c = CrcTable[(c ^ buf[i]) & 0xFF] ^ (c >> 8);
                }
                crc = c ^ 0xFFFFFFFFu;
                return true;
            }
            catch { return false; }
        }

        // ---------------- persistent cache (independent of SCORING_VERSION) ----------------
        static string CacheDir { get { return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "fileindex_v2211"); } }
        static string CacheFile(string modId) { return Path.Combine(CacheDir, "mod_" + modId + ".txt"); }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", " "); }
        static string Unesc(string s)
        {
            if (string.IsNullOrEmpty(s) || !s.Contains("\\")) return s ?? "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length) { char c = s[++i]; sb.Append(c == 't' ? '\t' : c); }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static ModFileIndex ReadCache(string modId)
        {
            try
            {
                string f = CacheFile(modId);
                if (!File.Exists(f)) return null;
                var lines = File.ReadAllLines(f);
                if (lines.Length < 2 || lines[0] != "FIDX2211") return null;
                var mi = new ModFileIndex { ModId = modId, Fetched = new DateTime(long.Parse(lines[1]), DateTimeKind.Utc) };
                if ((DateTime.UtcNow - mi.Fetched).TotalDays > ScanResultCacheV226.TtlDays) return null;
                UploadIndex cur = null;
                for (int i = 2; i < lines.Length; i++)
                {
                    string l = lines[i];
                    if (l.StartsWith("U\t"))
                    {
                        var p = l.Split('\t');
                        if (p.Length < 5) continue;
                        cur = new UploadIndex { UploadId = p[1], FileName = Unesc(p[2]), FileSize = long.Parse(p[3]), Url = Unesc(p[4]), IsArchived = p.Length > 5 && p[5] == "1" };
                        mi.Uploads.Add(cur);
                    }
                    else if (cur != null && l.StartsWith("E\t"))
                    {
                        var p = l.Split('\t');
                        if (p.Length < 8) continue;
                        string ep = Unesc(p[1]);
                        if (IsCorruptArchivePath(ep)) return null;   // v2.2.27: auto-heal corrupt binary 7z header cache entries
                        cur.Entries.Add(new ArcEntry
                        {
                            Path = Unesc(p[1]),
                            Size = long.Parse(p[2]),
                            Crc32 = uint.Parse(p[3]),
                            HasCrc = p[4] == "1",
                            CompSize = long.Parse(p[5]),
                            Method = int.Parse(p[6]),
                            LocalHeaderOffset = long.Parse(p[7]),
                            HeaderEnd = p.Length > 8 ? long.Parse(p[8]) : -1,
                            Solid = p.Length > 9 && p[9] == "1",
                            PrefixEnd = p.Length > 10 ? long.Parse(p[10]) : -1
                        });
                    }
                }
                return mi;
            }
            catch { return null; }
        }

        public static void WriteCache(ModFileIndex mi)
        {
            if (StorageJanitorV2218.SkipOptionalCaching) return;   // v2.2.18: low disk, skip optional caching
            try
            {
                lock (fileLock)
                {
                    Directory.CreateDirectory(CacheDir);
                    var sb = new StringBuilder();
                    sb.Append("FIDX2211\n").Append(mi.Fetched.Ticks).Append('\n');
                    foreach (var u in mi.Uploads)
                    {
                        sb.Append("U\t").Append(u.UploadId).Append('\t').Append(Esc(u.FileName)).Append('\t').Append(u.FileSize).Append('\t').Append(Esc(u.Url)).Append('\t').Append(u.IsArchived ? "1" : "0").Append('\n');
                        foreach (var e in u.Entries)
                            sb.Append("E\t").Append(Esc(e.Path)).Append('\t').Append(e.Size).Append('\t').Append(e.Crc32).Append('\t').Append(e.HasCrc ? "1" : "0")
                              .Append('\t').Append(e.CompSize).Append('\t').Append(e.Method).Append('\t').Append(e.LocalHeaderOffset)
                              .Append('\t').Append(e.HeaderEnd).Append('\t').Append(e.Solid ? "1" : "0").Append('\t').Append(e.PrefixEnd).Append('\n');
                    }
                    string f = CacheFile(mi.ModId), tmp = f + ".tmp";
                    File.WriteAllText(tmp, sb.ToString());
                    if (File.Exists(f)) File.Delete(f);
                    File.Move(tmp, f);
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
        }

        public static void ClearMemoryForTest() { lock (cacheLock) memCache.Clear(); }

        // ---------------- ZIP Central Directory & single-entry range reads ----------------
        public static List<ArcEntry> ReadZipEntries(string url, long knownSize)
        {
            try
            {
                long total;
                byte[] tail = SkinIndexV228.GetRange(url, -131072, 131072, out total);
                if (tail == null || tail.Length < 22) return null;
                long fsize = total > 0 ? total : knownSize;
                int eocd = -1;
                for (int i = tail.Length - 22; i >= 0; i--)
                    if (tail[i] == 0x50 && tail[i + 1] == 0x4B && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) { eocd = i; break; }
                if (eocd < 0) return null;

                long cdSize = BitConverter.ToUInt32(tail, eocd + 12);
                long cdOff = BitConverter.ToUInt32(tail, eocd + 16);

                // ZIP64 EOCD locator sits 20 bytes before EOCD
                if ((cdSize == 0xFFFFFFFFL || cdOff == 0xFFFFFFFFL) && eocd >= 20
                    && tail[eocd - 20] == 0x50 && tail[eocd - 19] == 0x4B && tail[eocd - 18] == 0x06 && tail[eocd - 17] == 0x07)
                {
                    long z64Off = BitConverter.ToInt64(tail, eocd - 12);
                    long t2;
                    byte[] z64 = SkinIndexV228.GetRange(url, z64Off, 56, out t2);
                    if (z64 != null && z64.Length >= 56 && z64[0] == 0x50 && z64[1] == 0x4B && z64[2] == 0x06 && z64[3] == 0x06)
                    {
                        cdSize = BitConverter.ToInt64(z64, 40);
                        cdOff = BitConverter.ToInt64(z64, 48);
                    }
                }
                if (cdSize <= 0 || cdSize > 4 * 1024 * 1024 || cdOff < 0) return null;

                byte[] cd;
                long tailStart = fsize > 0 ? Math.Max(0, fsize - tail.Length) : -1;
                if (tailStart >= 0 && cdOff >= tailStart && (cdOff - tailStart) + cdSize <= tail.Length)
                {
                    cd = new byte[cdSize];
                    Buffer.BlockCopy(tail, (int)(cdOff - tailStart), cd, 0, (int)cdSize);
                }
                else
                {
                    long t3;
                    cd = SkinIndexV228.GetRange(url, cdOff, cdSize, out t3);
                    if (cd == null || cd.Length < cdSize) return null;
                }

                var res = new List<ArcEntry>();
                int p = 0;
                while (p + 46 <= cd.Length && cd[p] == 0x50 && cd[p + 1] == 0x4B && cd[p + 2] == 0x01 && cd[p + 3] == 0x02)
                {
                    int method = BitConverter.ToUInt16(cd, p + 10);
                    uint crc = BitConverter.ToUInt32(cd, p + 16);
                    long csize = BitConverter.ToUInt32(cd, p + 20);
                    long usize = BitConverter.ToUInt32(cd, p + 24);
                    int nl = BitConverter.ToUInt16(cd, p + 28);
                    int xl = BitConverter.ToUInt16(cd, p + 30);
                    int cl = BitConverter.ToUInt16(cd, p + 32);
                    long loff = BitConverter.ToUInt32(cd, p + 42);
                    if (p + 46 + nl > cd.Length) break;
                    string name = Encoding.UTF8.GetString(cd, p + 46, nl).Replace('\\', '/');

                    if (usize == 0xFFFFFFFFL || csize == 0xFFFFFFFFL || loff == 0xFFFFFFFFL)
                    {
                        int x = p + 46 + nl, xend = Math.Min(cd.Length, x + xl);
                        while (x + 4 <= xend)
                        {
                            int id = BitConverter.ToUInt16(cd, x);
                            int sz = BitConverter.ToUInt16(cd, x + 2);
                            if (id == 0x0001)
                            {
                                int q = x + 4;
                                if (usize == 0xFFFFFFFFL && q + 8 <= xend) { usize = BitConverter.ToInt64(cd, q); q += 8; }
                                if (csize == 0xFFFFFFFFL && q + 8 <= xend) { csize = BitConverter.ToInt64(cd, q); q += 8; }
                                if (loff == 0xFFFFFFFFL && q + 8 <= xend) { loff = BitConverter.ToInt64(cd, q); }
                                break;
                            }
                            x += 4 + sz;
                        }
                    }

                    if (!name.EndsWith("/"))
                        res.Add(new ArcEntry { Path = name, Size = usize, Crc32 = crc, HasCrc = true, CompSize = csize, Method = method, LocalHeaderOffset = loff });
                    p += 46 + nl + xl + cl;
                }
                return res.Count > 0 ? res : null;
            }
            catch { return null; }
        }

        // Pulls a single entry from a remote .zip using HTTP Range read on LocalHeaderOffset.
        public static byte[] FetchZipEntry(string url, ArcEntry e, long maxBytes)
        {
            if (EntryBytesHookForTest != null) return EntryBytesHookForTest(url, e);
            if (string.IsNullOrEmpty(url) || e == null || e.LocalHeaderOffset < 0 || e.CompSize < 0) return null;
            if (e.Size > maxBytes || e.CompSize > maxBytes + 1024) return null;
            if (e.Method != 0 && e.Method != 8) return null;
            try
            {
                long total;
                // Read local header + filename + extra + compressed payload in one range request (512 byte slack for extra field)
                long want = 30 + Encoding.UTF8.GetByteCount(e.Path ?? "") + 512 + e.CompSize;
                byte[] buf = SkinIndexV228.GetRange(url, e.LocalHeaderOffset, want, out total);
                if (buf == null || buf.Length < 30) return null;
                if (buf[0] != 0x50 || buf[1] != 0x4B || buf[2] != 0x03 || buf[3] != 0x04) return null;
                int nl = BitConverter.ToUInt16(buf, 26);
                int xl = BitConverter.ToUInt16(buf, 28);
                int dataOff = 30 + nl + xl;
                if (dataOff + e.CompSize > buf.Length)
                {
                    // Extra field was larger than 512 bytes; fetch exact payload range
                    buf = SkinIndexV228.GetRange(url, e.LocalHeaderOffset + dataOff, e.CompSize, out total);
                    if (buf == null || buf.Length < e.CompSize) return null;
                    dataOff = 0;
                }
                if (e.Method == 0)
                {
                    var outb = new byte[e.CompSize];
                    Buffer.BlockCopy(buf, dataOff, outb, 0, (int)e.CompSize);
                    return outb;
                }
                using (var ms = new MemoryStream(buf, dataOff, (int)e.CompSize))
                using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (var o = new MemoryStream())
                {
                    var tmp = new byte[32768]; int n;
                    while ((n = ds.Read(tmp, 0, tmp.Length)) > 0)
                    {
                        if (o.Length + n > maxBytes) return null;
                        o.Write(tmp, 0, n);
                    }
                    return o.ToArray();
                }
            }
            catch { return null; }
        }

        public const long RarDownloadFirstBytesV2218 = 8L * 1024 * 1024;
        public const long RarDownloadMaxBytesV2218 = 120L * 1024 * 1024;

        static bool EmptyUploadCacheV2218(ModFileIndex mi)
        {
            if (mi == null || mi.Uploads == null || mi.Uploads.Count == 0) return true;   // v2.2.26: 0-upload cache is empty (429/timeout/budget), never persist or trust it
            foreach (var u in mi.Uploads)
                if (u != null && u.Entries != null && u.Entries.Count > 0) return false;
            return true;
        }

        static bool IncompleteRarCacheV2218(ModFileIndex mi)
        {
            if (mi == null || mi.Uploads == null) return false;
            foreach (var u in mi.Uploads)
            {
                if (u == null || u.Entries == null || u.Entries.Count == 0) continue;
                string ext = SafeExtV2224(u.FileName ?? "");
                if (ext != ".rar") continue;
                if (!u.Entries.Any(e => e != null && e.HasCrc)) return true;
            }
            return false;
        }

        static List<RarHeadersV229.EntryV2211> DownloadRarAndListV2218(string url, long size)
        {
            bool extraOkV2218 = ExtraCheckConsentV2218.PreApproved(size);
            if (string.IsNullOrEmpty(url) || size <= 0) return null;
            if ((size > RarDownloadMaxBytesV2218 || BudgetExpired) && !extraOkV2218)
            {
                ExtraCheckConsentV2218.Note("rar", size);
                return null;
            }
            string tmp = Path.Combine(Path.GetTempPath(), "sua_rarhdr2218_" + Guid.NewGuid().ToString("N") + ".rar");
            var prevDeadlineV2218 = BudgetDeadlineUtc;
            if (extraOkV2218) BudgetDeadlineUtc = DateTime.MaxValue;   // user allowed the extra download time
            try
            {
                if (!DownloadCapped(url, tmp, Math.Max(RarDownloadMaxBytesV2218, size))) return null;
                return RarHeadersV229.ListWithCrcFile(tmp);
            }
            catch { return null; }
            finally { BudgetDeadlineUtc = prevDeadlineV2218; try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        // ---------------- load candidate uploads with persistent cache ----------------
        // v2.2.18: cached archive listings only (no network). Keep a short negative cache so the UI does not re-read missing files.
        static readonly Dictionary<string, DateTime> missingV2218 = new Dictionary<string, DateTime>();
        public static List<UploadIndex> CachedUploadsV2218(string modId)
        {
            if (string.IsNullOrEmpty(modId)) return null;
            lock (cacheLock)
            {
                ModFileIndex hit;
                if (memCache.TryGetValue(modId, out hit)) return hit.Uploads;
                DateTime seen;
                if (missingV2218.TryGetValue(modId, out seen) && (DateTime.UtcNow - seen).TotalSeconds < 5) return null;
            }
            var disk = ReadCache(modId);
            lock (cacheLock)
            {
                ModFileIndex hit;
                if (memCache.TryGetValue(modId, out hit)) return hit.Uploads;
                if (disk != null) { memCache[modId] = disk; return disk.Uploads; }
                if (missingV2218.Count > 2000) missingV2218.Clear();
                missingV2218[modId] = DateTime.UtcNow;
            }
            return null;
        }

        public static List<UploadIndex> GetModUploads(string modId, GbModProfile profile)
        {
            if (UploadsHookForTest != null) return UploadsHookForTest(modId);
            if (string.IsNullOrEmpty(modId)) return null;
            lock (cacheLock)
            {
                ModFileIndex hit;
                if (memCache.TryGetValue(modId, out hit))
                {
                    if (!EmptyUploadCacheV2218(hit) && !IncompleteRarCacheV2218(hit)) return hit.Uploads;
                    memCache.Remove(modId);   // v2.2.18: retry a listing that read no files
                }
            }
            var disk = ReadCache(modId);
            if (disk != null && (IncompleteRarCacheV2218(disk) || EmptyUploadCacheV2218(disk))) disk = null;   // v2.2.18: a RAR listing saved without CRC32, or a listing with no files, is retried
            if (disk != null) { lock (cacheLock) memCache[modId] = disk; return disk.Uploads; }

            var mi = new ModFileIndex { ModId = modId, Fetched = DateTime.UtcNow };
            var files = new List<GbFileInfo>();
            const int MaxArchivedUploadsV2224 = 3;
            if (profile != null && ((profile.Files != null && profile.Files.Count > 0) || (profile.ArchivedFiles != null && profile.ArchivedFiles.Count > 0)))
            {
                if (profile.Files != null) files.AddRange(profile.Files.Take(MaxUploadsPerMod));
                if (profile.ArchivedFiles != null) files.AddRange(profile.ArchivedFiles.Take(MaxArchivedUploadsV2224));
            }
            else
            {
                // v2.2.26: reuse fresh SkinIndexV228 cached uploads to halve ProfilePage traffic during bulk Deep Scan
                var siCached = SkinIndexV228.GetMod(modId);
                if (siCached != null && siCached.Uploads != null && siCached.Uploads.Count > 0 && (DateTime.UtcNow - siCached.Fetched).TotalDays < SkinIndexV228.TtlDays)
                {
                    foreach (var su in siCached.Uploads.Take(MaxUploadsPerMod))
                    {
                        string durl = su.Url ?? "";
                        if (durl.Length == 0 && !string.IsNullOrEmpty(su.Id)) durl = "https://gamebanana.com/dl/" + su.Id;
                        files.Add(new GbFileInfo { FileName = su.Name ?? "", DownloadUrl = durl, FileSize = su.Size });
                    }
                }
                // Fetch lightweight profile JSON if not already cached in SkinIndexV228
                string profJson = files.Count > 0 ? "" : SkinIndexV228.GetText("https://gamebanana.com/apiv11/Mod/" + modId + "/ProfilePage");
                if (!string.IsNullOrEmpty(profJson))
                {
                    foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(profJson, "_aFiles") ?? ""))
                    {
                        if (files.Count >= MaxUploadsPerMod) break;
                        long fid = GameBananaClient.JsonLong(o, "_idRow");
                        if (fid <= 0) continue;
                        string durl = GameBananaClient.JsonStr(o, "_sDownloadUrl") ?? "";
                        if (durl.Length == 0) durl = "https://gamebanana.com/dl/" + fid;
                        files.Add(new GbFileInfo
                        {
                            FileName = GameBananaClient.JsonStr(o, "_sFile") ?? "",
                            DownloadUrl = durl,
                            FileSize = GameBananaClient.JsonLong(o, "_nFilesize")
                        });
                    }
                    int archAdded = 0;
                    foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(profJson, "_aArchivedFiles") ?? ""))
                    {
                        if (archAdded >= MaxArchivedUploadsV2224) break;
                        long fid = GameBananaClient.JsonLong(o, "_idRow");
                        if (fid <= 0) continue;
                        string durl = GameBananaClient.JsonStr(o, "_sDownloadUrl") ?? "";
                        if (durl.Length == 0) durl = "https://gamebanana.com/dl/" + fid;
                        files.Add(new GbFileInfo
                        {
                            FileName = GameBananaClient.JsonStr(o, "_sFile") ?? "",
                            DownloadUrl = durl,
                            FileSize = GameBananaClient.JsonLong(o, "_nFilesize"),
                            IsArchived = true
                        });
                        archAdded++;
                    }
                }
            }

            foreach (var f in files)
            {
                string fn = f.FileName ?? "";
                string ext = SafeExtV2224(fn);
                string url = f.DownloadUrl ?? "";
                string fidStr = "";
                var fm = Regex.Match(url, @"/dl/(\d+)");
                if (fm.Success) fidStr = fm.Groups[1].Value;
                var ui = new UploadIndex { UploadId = fidStr, FileName = fn, Url = url, FileSize = f.FileSize, IsArchived = f.IsArchived };
                List<ArcEntry> ents = null;
                if (ext == ".zip" && url.Length > 0) ents = ReadZipEntries(url, f.FileSize);
                else if ((ext == ".rar" || ext == ".7z") && url.Length > 0)
                {
                    // Cheap GameBanana RawFileList first: skip expensive RAR/7z header walks when paths don't overlap the installed mod.
                    List<ArcEntry> rawEnts = fidStr.Length > 0 ? ReadRawFileList(fidStr) : null;
                    bool skipWalk = rawEnts != null && rawEnts.Count > 0 && ScanLocalFiles != null && !PathsOverlap(ScanLocalFiles, rawEnts);
                    if (skipWalk) { ents = rawEnts; Interlocked.Increment(ref RarHeaderSkipsForTest); }
                    else if (!BudgetExpired)
                    {
                        Interlocked.Increment(ref RarHeaderWalksForTest);
                        if (ext == ".rar")
                        {
                            List<RarHeadersV229.EntryV2211> rl = null;
                            // v2.2.18: a large RAR is quicker to download once than to walk with many small range reads.
                            if (f.FileSize >= RarDownloadFirstBytesV2218) rl = DownloadRarAndListV2218(url, f.FileSize);
                            if (rl == null) rl = RarHeadersV229.ListWithCrc(url, f.FileSize);
                            if ((rl == null || !rl.Any(x => x.HasCrc)) && f.FileSize < RarDownloadFirstBytesV2218)
                            {
                                var dl = DownloadRarAndListV2218(url, f.FileSize);
                                if (dl != null) rl = dl;
                            }
                            if (rl != null) ents = rl.Select(x => new ArcEntry { Path = x.Name, Size = x.Size, Crc32 = x.Crc32, HasCrc = x.HasCrc,
                                CompSize = x.PackedSize, Method = x.Method, LocalHeaderOffset = x.HeaderOffset, HeaderEnd = x.HeaderEnd, Solid = x.Solid, PrefixEnd = x.PrefixEnd }).ToList();
                        }
                        else
                        {
                            var zl = SkinFileMatchV226.SevenZipListWithCrcV2211(url, f.FileSize);
                            if (zl != null)
                            {
                                var clean7z = zl.Where(x => x != null && !IsCorruptArchivePath(x.Name))
                                    .Select(x => new ArcEntry { Path = x.Name, Size = x.Size, Crc32 = x.Crc32, HasCrc = x.HasCrc }).ToList();
                                if (clean7z.Count > 0) ents = clean7z;
                            }
                        }
                    }
                    if (ents == null && rawEnts != null) ents = rawEnts;
                }
                if (ents == null && fidStr.Length > 0 && ext != ".rar" && ext != ".7z") ents = ReadRawFileList(fidStr);
                if (ents != null) ui.Entries = ents;
                mi.Uploads.Add(ui);
            }

            if (!EmptyUploadCacheV2218(mi)) lock (cacheLock) memCache[modId] = mi;
            if (!EmptyUploadCacheV2218(mi)) WriteCache(mi);   // v2.2.18: do not remember a listing that failed to read any files
            return mi.Uploads;
        }

        static List<ArcEntry> ReadRawFileList(string fidStr)
        {
            try
            {
                if (BudgetExpired) return null;
                string raw = SkinIndexV228.GetText("https://gamebanana.com/apiv11/File/" + fidStr + "/RawFileList");
                if (string.IsNullOrEmpty(raw) || raw.StartsWith("{") || raw.StartsWith("<")) return null;
                var ents = new List<ArcEntry>();
                foreach (var line in raw.Replace("\r", "").Split('\n'))
                {
                    string t = line.Trim().Replace('\\', '/');
                    if (t.Length > 0 && !t.EndsWith("/")) ents.Add(new ArcEntry { Path = t, Size = -1 });
                }
                return ents;
            }
            catch { return null; }
        }

        // True when any installed path appears (as a path suffix) in the archive listing.
        public static bool PathsOverlap(Dictionary<string, long> local, List<ArcEntry> ents)
        {
            if (local == null || ents == null) return true;
            foreach (var e in ents)
            {
                string p = CleanRel(e.Path);
                if (p.Length == 0) continue;
                foreach (var k in local.Keys)
                {
                    if (p == k || p.EndsWith("/" + k, StringComparison.Ordinal)) return true;
                }
            }
            return false;
        }

        // ---------------- multi-variant subfolder splitting ----------------
        public static bool IsJunk(string rel)
        {
            string f = SafeFileNameV2224((rel ?? "").Replace('\\', '/')).ToLowerInvariant();
            return f.Length == 0 || f == ".ds_store" || f == "desktop.ini" || f == "thumbs.db" || f.StartsWith("._");
        }

        // Generic files are often byte-identical across unrelated mods (shared msg/config/metadata), so they never prove a 100% match alone.
        static bool IsGenericFile(string rel)
        {
            string f = SafeFileNameV2224(rel).ToLowerInvariant();
            return IsMetaFile(rel) || f.EndsWith(".xmsbt") || f.EndsWith(".msbt") || f.EndsWith(".txt") || f.EndsWith(".md");
        }

        static bool CrcCacheEquals(LocalContext loc, string rel, uint crc)
        {
            uint c;
            return loc.CrcCache.TryGetValue(rel, out c) && c == crc;
        }

        static bool IsMetaFile(string rel)
        {
            string f = SafeFileNameV2224((rel ?? "").Replace('\\', '/')).ToLowerInvariant();
            return f == "info.toml" || f == "config.json" || f.StartsWith("preview.") || f.StartsWith("readme");
        }

        static string CleanRel(string p)
        {
            return (p ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        }

        // Groups archive entries into candidate mod root prefixes (e.g. "dark transparent menu (omega)/blue wifi glow/").
        public static Dictionary<string, Dictionary<string, ArcEntry>> SplitVariantFolders(List<ArcEntry> entries)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            roots.Add("");
            var clean = new List<KeyValuePair<string, ArcEntry>>();
            foreach (var e in entries)
            {
                string p = CleanRel(e.Path);
                if (p.Length == 0 || IsJunk(p)) continue;
                clean.Add(new KeyValuePair<string, ArcEntry>(p, e));
                var segs = p.Split('/');
                for (int i = 0; i < segs.Length - 1; i++)
                {
                    if (KnownRoots.Contains(segs[i]))
                    {
                        string pre = i == 0 ? "" : string.Join("/", segs.Take(i).ToArray()) + "/";
                        roots.Add(pre);
                        break;
                    }
                }
                string fn = segs[segs.Length - 1];
                if (fn == "info.toml" || fn == "config.json" || fn.StartsWith("preview."))
                {
                    string pre = segs.Length <= 1 ? "" : string.Join("/", segs.Take(segs.Length - 1).ToArray()) + "/";
                    roots.Add(pre);
                }
            }
            // If all files share a single top wrapper directory, add it too
            if (clean.Count > 0)
            {
                var first = clean.Select(kv => kv.Key.Contains("/") ? kv.Key.Split('/')[0] : "").Distinct().ToList();
                if (first.Count == 1 && first[0].Length > 0 && !KnownRoots.Contains(first[0]))
                    roots.Add(first[0] + "/");
            }

            var res = new Dictionary<string, Dictionary<string, ArcEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var pre in roots)
            {
                var map = new Dictionary<string, ArcEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in clean)
                {
                    string p = kv.Key;
                    if (pre.Length > 0)
                    {
                        if (!p.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) continue;
                        p = p.Substring(pre.Length);
                    }
                    if (p.Length > 0 && !map.ContainsKey(p)) map[p] = kv.Value;
                }
                if (map.Count > 0) res[pre] = map;
            }
            return res;
        }

        // ---------------- local file reader with Wi-Fi FTP budget ----------------
        internal sealed class LocalContext
        {
            public ScanHintsV2200 Hints;
            public Dictionary<string, long> Files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, uint> CrcCache = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, byte[]> BytesCache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public bool IsRemote;
            // v2.2.13: per-connection limits (Wi-Fi FTP vs USB Bridge / MTP vs local SD card / emulator folder).
            public long LimitBytesV2213 = FileReadLimitV2213.LocalLimitBytes;
            public int MaxCrcFilesV2213 = int.MaxValue;
            public long FullCapBytesV2213 = MaxLocalCrcFileBytes;
            public int FtpCrcFilesUsed;
            public long FtpCrcBytesUsed;
            // v2.2.12: files left unread because of the Wi-Fi / USB limits.
            public Dictionary<string, long> SkippedV2212 = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> FailedV2212 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> LayoutTargetsV2212 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool ContentSettledV2212;
            public CancellationToken CtV2212;

            public bool FullReadV2212(string rel, out uint crc)
            {
                crc = 0;
                var rt = Hints.TreeV226 as RemoteModTreeV221;
                if (rt == null) return false;
                long sz; if (!Files.TryGetValue(rel, out sz)) return false;
                CtV2212.ThrowIfCancellationRequested();
                if (sz > FullCapBytesV2213 || sz < 0) { SkippedV2212[rel] = sz; return false; }
                if (WifiLimitV2212.TryCached(rt, rel, out crc))
                {
                    CrcCache[rel] = crc; SkippedV2212.Remove(rel); return true;
                }
                if (!WifiLimitV2212.IsFull) return false;
                if (FailedV2212.Contains(rel)) { SkippedV2212[rel] = sz; return false; }
                var started = DateTime.UtcNow;
                bool ok = WifiLimitV2212.Check(rt, rel, LayoutTargetsV2212.Contains(rel), CtV2212, out crc);
                // User-requested downloads do not consume the 55-second matching budget.
                if (BudgetDeadlineUtc != DateTime.MaxValue) BudgetDeadlineUtc += DateTime.UtcNow - started;
                if (ok) { CrcCache[rel] = crc; SkippedV2212.Remove(rel); return true; }
                FailedV2212.Add(rel); SkippedV2212[rel] = sz;
                return false;
            }

            public void LimitV2212(string rel, long sz)
            {
                uint ignored;
                if (!FullReadV2212(rel, out ignored)) SkippedV2212[rel] = sz;
            }

            public bool TryGetCrc(string rel, out uint crc)
            {
                if (CrcCache.TryGetValue(rel, out crc)) return true;
                long sz; if (!Files.TryGetValue(rel, out sz) || sz < 0) return false;
                if (!IsRemote && !string.IsNullOrEmpty(Hints.Dir))
                {
                    string full = Path.Combine(Hints.Dir, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (sz > LimitBytesV2213) return false;   // v2.2.13 SD card limit
                    var rdSwV2218 = AutoLimitsV2218.StartTimer();   // v2.2.18 connection read speed sample
                    if (TryCrc32File(full, out crc)) { AutoLimitsV2218.RecordRead(sz, rdSwV2218); CrcCache[rel] = crc; return true; }
                    return false;
                }
                if (IsRemote)
                {
                    if (FtpCrcFilesUsed >= MaxCrcFilesV2213 || sz > LimitBytesV2213 || FtpCrcBytesUsed + sz > LimitBytesV2213)
                    {
                        if (RemoteModScanV221.IsAudio(rel)) return false;   // audio was never read remotely by the normal scan
                        return FullOrSkipV2212(rel, sz, out crc);
                    }
                    var rt = Hints.TreeV226 as RemoteModTreeV221;
                    if (rt == null) return false;
                    byte[] b;
                    if (sz > StreamCrcAboveV2213)
                    {
                        // v2.2.13: large files allowed by a higher USB / Wi-Fi limit are checksummed in 64 KB chunks.
                        uint sc;
                        if (!WifiLimitV2212.Check(rt, rel, false, CtV2212, out sc)) return false;
                        FtpCrcFilesUsed++; FtpCrcBytesUsed += sz;
                        FtpCrcReadsForTest++; FtpCrcBytesForTest += sz;
                        crc = sc; CrcCache[rel] = crc;
                        return true;
                    }
                    b = rt.ReadImage(rel, CapIntV2213(Math.Min(LimitBytesV2213, sz + 16)));
                    if (b == null) return false;
                    FtpCrcFilesUsed++; FtpCrcBytesUsed += b.Length;
                    FtpCrcReadsForTest++; FtpCrcBytesForTest += b.Length;
                    crc = Crc32Bytes(b, 0, b.Length);
                    CrcCache[rel] = crc;
                    if (b.Length <= MaxSmallFileBytes) BytesCache[rel] = b;
                    return true;
                }
                return false;
            }

            bool FullOrSkipV2212(string rel, long sz, out uint crc)
            {
                if (FullReadV2212(rel, out crc)) return true;
                SkippedV2212[rel] = sz;
                return false;
            }

            public byte[] ReadBytes(string rel, long maxBytes)
            {
                byte[] hit;
                if (BytesCache.TryGetValue(rel, out hit)) return hit;
                long sz; if (!Files.TryGetValue(rel, out sz) || sz <= 0 || sz > maxBytes) return null;
                if (!IsRemote && !string.IsNullOrEmpty(Hints.Dir))
                {
                    try
                    {
                        string full = Path.Combine(Hints.Dir, rel.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(full)) return null;
                        if (sz > LimitBytesV2213) return null;   // v2.2.13 SD card limit
                        byte[] b = File.ReadAllBytes(full);
                        if (b.Length <= MaxSmallFileBytes) BytesCache[rel] = b;
                        return b;
                    }
                    catch { return null; }
                }
                if (IsRemote)
                {
                    var rt = Hints.TreeV226 as RemoteModTreeV221;
                    if (rt == null) return null;
                    if (sz > LimitBytesV2213 || FtpCrcBytesUsed + sz > LimitBytesV2213)
                    {
                        if (RemoteModScanV221.IsAudio(rel)) return null;
                        byte[] cachedSmall = WifiLimitV2212.CachedSmall(rt, rel);
                        if (cachedSmall != null && cachedSmall.Length <= maxBytes) return cachedSmall;
                        LimitV2212(rel, sz);
                        if (WifiLimitV2212.IsFull)
                        {
                            cachedSmall = WifiLimitV2212.CachedSmall(rt, rel);
                            if (cachedSmall != null && cachedSmall.Length <= maxBytes) return cachedSmall;
                        }
                        return null;
                    }
                    byte[] b;
                    if (sz > StreamCrcAboveV2213 && WifiLimitV2212.IsFull)
                    {
                        b = rt.ReadImage(rel, CapIntV2213(Math.Min(maxBytes, sz + 16)), true);
                    }
                    else b = rt.ReadImage(rel, CapIntV2213(Math.Min((long)maxBytes, LimitBytesV2213)));
                    if (b != null) { FtpCrcBytesUsed += b.Length; FtpCrcBytesForTest += b.Length; if (b.Length <= MaxSmallFileBytes) BytesCache[rel] = b; }
                    return b;
                }
                return null;
            }
        }

        static LocalContext BuildLocal(ScanHintsV2200 h)
        {
            var raw = ArchiveMatchV226.LocalFiles(h);
            if (raw == null || raw.Count == 0) return null;
            var ctx = new LocalContext { Hints = h, IsRemote = h.TreeV226 is RemoteModTreeV221 };
            var rtLim = h.TreeV226 as RemoteModTreeV221;
            if (rtLim != null)
            {
                ctx.LimitBytesV2213 = FileReadLimitV2213.RemoteLimitBytes(rtLim.Fs);
                ctx.MaxCrcFilesV2213 = FileReadLimitV2213.RemoteMaxCrcFiles(rtLim.Fs);
                ctx.FullCapBytesV2213 = FileReadLimitV2213.StreamCapBytes(rtLim.Fs);
            }
            foreach (var kv in raw)
            {
                string p = CleanRel(kv.Key);
                if (p.Length == 0 || IsJunk(p)) continue;
                ctx.Files[p] = kv.Value;
            }
            return ctx.Files.Count > 0 ? ctx : null;
        }

        // v2.2.17: shared local CRC32 reader for skin Deep Scan verification (reuses per-connection 2.2.13 limits & cache).
        public sealed class LocalCrcReaderV2217
        {
            readonly LocalContext ctx;
            internal LocalCrcReaderV2217(LocalContext c) { ctx = c; }
            public Dictionary<string, long> Files { get { return ctx == null ? null : ctx.Files; } }
            public bool TryGetCrc(string rel, out uint crc)
            {
                crc = 0;
                if (ctx == null || string.IsNullOrEmpty(rel)) return false;
                return ctx.TryGetCrc(CleanRel(rel), out crc);
            }
        }

        public static LocalCrcReaderV2217 CreateLocalCrcReaderV2217(ScanHintsV2200 h, CancellationToken ct)
        {
            var ctx = BuildLocal(h);
            if (ctx == null) return null;
            ctx.CtV2212 = ct;
            return new LocalCrcReaderV2217(ctx);
        }

        // ---------------- Step 1: Sizes + Checksums ----------------
        public sealed class Step1Result
        {
            public int InstalledTotal;
            public int PathMatched;
            public int SizeMatched;
            public int CrcMatched;
            public int CrcChecked;
            public bool CrcExact;
            public bool PackCrcVerifiedV2224;       // v2.2.24: >= 80% of modpack files CRC32-matched
            public bool MatchedArchivedUploadV2224; // v2.2.24: CRC32 match came from an older/archived upload
            public bool ClearMismatch;
            public UploadIndex BestUpload;
            public Dictionary<string, ArcEntry> BestMap;
        }

        static Step1Result EvalStep1(LocalContext loc, List<UploadIndex> uploads)
        {
            var best = new Step1Result { InstalledTotal = loc.Files.Count };
            if (uploads == null || uploads.Count == 0) return best;

            long minLocalNonMeta = long.MaxValue;
            int localNonMetaCount = 0;
            foreach (var kv in loc.Files)
            {
                if (!IsMetaFile(kv.Key) && kv.Value > 0) { localNonMetaCount++; if (kv.Value < minLocalNonMeta) minLocalNonMeta = kv.Value; }
            }
            bool anyEntries = false, anyUnread = false;
            long maxUploadBytes = 0;

            foreach (var u in uploads)
            {
                if (u.FileSize > maxUploadBytes) maxUploadBytes = u.FileSize;
                if (u.Entries == null || u.Entries.Count == 0)
                {
                    string ext = SafeExtV2224(u.FileName ?? "");
                    if (ext == ".zip" || ext == ".rar" || ext == ".7z") anyUnread = true;
                    continue;
                }
                anyEntries = true;
                var variants = SplitVariantFolders(u.Entries);
                foreach (var vmap in variants.Values)
                {
                    int pm = 0, sm = 0;
                    var sizeHits = new List<KeyValuePair<string, ArcEntry>>();
                    foreach (var kv in loc.Files)
                    {
                        ArcEntry ae;
                        if (!vmap.TryGetValue(kv.Key, out ae))
                        {
                            string rk = StripToKnownRootV2227(kv.Key);
                            if (rk == null || !vmap.TryGetValue(rk, out ae)) continue;
                        }
                        pm++;
                        if (ae.Size == kv.Value && ae.Size >= 0) { sm++; sizeHits.Add(new KeyValuePair<string, ArcEntry>(kv.Key, ae)); }
                    }
                    if (sm > best.SizeMatched || (sm == best.SizeMatched && pm > best.PathMatched))
                    {
                        best.PathMatched = pm; best.SizeMatched = sm; best.BestUpload = u; best.BestMap = vmap;
                    }
                }
            }

            // Compute CRC32 on size-matched files of the best variant folder
            if (best.BestMap != null && best.SizeMatched > 0)
            {
                // Order smallest non-meta first for FTP budget efficiency, then meta files
                var checkOrder = loc.Files.Where(kv => best.BestMap.ContainsKey(kv.Key) && best.BestMap[kv.Key].Size == kv.Value && best.BestMap[kv.Key].HasCrc)
                    .OrderBy(kv => IsMetaFile(kv.Key) ? 1 : 0).ThenBy(kv => kv.Value).ToList();
                int cm = 0, cc = 0;
                foreach (var kv in checkOrder)
                {
                    uint lcrc;
                    if (!loc.TryGetCrc(kv.Key, out lcrc)) continue;
                    cc++;
                    if (lcrc == best.BestMap[kv.Key].Crc32) cm++;
                }
                best.CrcMatched = cm; best.CrcChecked = cc;
                double crcFrac = (double)cm / loc.Files.Count;
                int distinctive = checkOrder.Count(kv => !IsGenericFile(kv.Key) && CrcCacheEquals(loc, kv.Key, best.BestMap[kv.Key].Crc32));
                if (distinctive >= 1 && ((cm >= 2 && crcFrac >= 0.85) || (loc.Files.Count == 1 && cm == 1 && loc.Files.First().Value >= 1024)))
                    best.CrcExact = true;
                else if (loc.Files.Count >= 5 && cm >= 4 && distinctive >= 2 && crcFrac >= 0.80)
                    best.PackCrcVerifiedV2224 = true;
                best.MatchedArchivedUploadV2224 = best.BestUpload != null && best.BestUpload.IsArchived;
            }
            // v2.2.24: if the winning current upload did not CRC-match, check archived uploads for an exact CRC32 match.
            if (!best.CrcExact && !best.PackCrcVerifiedV2224)
            {
                foreach (var u in uploads)
                {
                    if (!u.IsArchived || u.Entries == null || u.Entries.Count == 0) continue;
                    var variants = SplitVariantFolders(u.Entries);
                    foreach (var vmap in variants.Values)
                    {
                        var checkOrder = loc.Files.Where(kv => vmap.ContainsKey(kv.Key) && vmap[kv.Key].Size == kv.Value && vmap[kv.Key].HasCrc)
                            .OrderBy(kv => IsMetaFile(kv.Key) ? 1 : 0).ThenBy(kv => kv.Value).ToList();
                        if (checkOrder.Count == 0) continue;
                        int cm = 0, cc = 0;
                        foreach (var kv in checkOrder)
                        {
                            uint lcrc;
                            if (!loc.TryGetCrc(kv.Key, out lcrc)) continue;
                            cc++;
                            if (lcrc == vmap[kv.Key].Crc32) cm++;
                        }
                        double crcFrac = (double)cm / loc.Files.Count;
                        int distinctive = checkOrder.Count(kv => !IsGenericFile(kv.Key) && CrcCacheEquals(loc, kv.Key, vmap[kv.Key].Crc32));
                        bool exact = distinctive >= 1 && ((cm >= 2 && crcFrac >= 0.85) || (loc.Files.Count == 1 && cm == 1 && loc.Files.First().Value >= 1024));
                        bool pack = !exact && loc.Files.Count >= 5 && cm >= 4 && distinctive >= 2 && crcFrac >= 0.80;
                        if (exact || pack)
                        {
                            best.BestUpload = u; best.BestMap = vmap;
                            best.CrcMatched = cm; best.CrcChecked = cc;
                            best.SizeMatched = Math.Max(best.SizeMatched, checkOrder.Count);
                            best.PathMatched = Math.Max(best.PathMatched, checkOrder.Count);
                            best.CrcExact = exact; best.PackCrcVerifiedV2224 = pack;
                            best.MatchedArchivedUploadV2224 = true;
                            best.ClearMismatch = false;
                            break;
                        }
                    }
                    if (best.CrcExact || best.PackCrcVerifiedV2224) break;
                }
            }

            // Clear mismatch: we saw ALL archive uploads with known sizes, nothing matched by size, and either no path matched or every file disagreed
            bool anySizesKnown = uploads.Any(u => u.Entries != null && u.Entries.Any(e => e.Size >= 0));
            if (anyEntries && !anyUnread && best.SizeMatched == 0 && best.CrcMatched == 0)
            {
                double pathFrac = (double)best.PathMatched / loc.Files.Count;
                if (anySizesKnown)
                {
                    if (pathFrac < 0.25 || (localNonMetaCount > 0 && maxUploadBytes > 0 && maxUploadBytes < minLocalNonMeta / 4))
                        best.ClearMismatch = true;
                }
                else if (best.PathMatched == 0)
                {
                    // RawFileList-only (sizes unknown): zero overlapping paths across all uploads is still a clear mismatch.
                    best.ClearMismatch = true;
                }
            }
            return best;
        }

        static bool ApplyStep1(RankedCandidateV2200 c, Step1Result r)
        {
            if (r == null || r.InstalledTotal == 0) return false;
            if (r.CrcExact)
            {
                c.Confidence = 100;
                c.Order = 100.5;
                c.Hints.RemoveAll(x => x.Contains("variant differs") || x.Contains("variant missing"));
                string crcHint = (r.MatchedArchivedUploadV2224 && r.BestUpload != null && !string.IsNullOrEmpty(r.BestUpload.FileName))
                    ? "matches older upload " + r.BestUpload.FileName + " (CRC32 verified) ✓"
                    : r.CrcMatched + "/" + r.InstalledTotal + " files match (CRC32 verified) ✓";
                c.Hints.Insert(0, crcHint);
                c.Gb.HintsV2200 = c.HintText;
                LastDecidingStep = r.MatchedArchivedUploadV2224 ? "step1-crc-archived" : "step1-crc";
                return true;
            }
            if (r.PackCrcVerifiedV2224)
            {
                double packFrac = (double)r.CrcMatched / r.InstalledTotal;
                int packScore = Math.Min(96, Math.Max(90, (int)Math.Round(90.0 + 6.0 * Math.Min(1.0, (packFrac - 0.80) / 0.20))));
                c.Confidence = Math.Max(c.Confidence, packScore);
                c.Order = Math.Max(c.Order, packScore);
                c.Hints.RemoveAll(x => x.Contains("variant differs") || x.Contains("variant missing"));
                string packHint = r.CrcMatched + "/" + r.InstalledTotal + " files match pack (CRC32 verified) ✓";
                if (r.MatchedArchivedUploadV2224 && r.BestUpload != null && !string.IsNullOrEmpty(r.BestUpload.FileName))
                    packHint = "matches older upload " + r.BestUpload.FileName + " (" + r.CrcMatched + "/" + r.InstalledTotal + " files match pack, CRC32 verified) ✓";
                c.Hints.Insert(0, packHint);
                c.Gb.HintsV2200 = c.HintText;
                LastDecidingStep = "step1-pack-crc";
                return true;
            }
            double sizeFrac = (double)r.SizeMatched / r.InstalledTotal;
            if (r.SizeMatched >= 2 && sizeFrac >= 0.85)
            {
                int sc = r.CrcChecked > 0 && r.CrcMatched == 0 ? Math.Min(c.Confidence, 55) : (sizeFrac >= 0.99 ? 99 : 96);
                if (r.CrcChecked > 0 && r.CrcMatched == 0)
                {
                    c.Confidence = Math.Min(c.Confidence, 55);
                    c.Order = Math.Min(c.Order, 55);
                    c.Hints.Add("same sizes, CRC32 differs ✗");
                }
                else
                {
                    c.Confidence = Math.Max(c.Confidence, sc);
                    c.Order = Math.Max(c.Order, sc);
                    c.Hints.Insert(0, r.SizeMatched + "/" + r.InstalledTotal + " file sizes match ✓");
                    LastDecidingStep = "step1-size";
                }
                c.Gb.HintsV2200 = c.HintText;
                return c.Confidence >= 96;
            }
            if (r.ClearMismatch)
            {
                bool strongNameAndFile = c.HintText.Contains("upload filename matches folder ✓")
                    || (c.HintText.Contains("file name ✓") && (c.HintText.Contains("title ✓") || c.HintText.Contains("exact title ✓") || c.HintText.Contains("stage id ✓")));
                if (!c.HintText.Contains("GameBanana ID") && !strongNameAndFile)
                {
                    c.Confidence = Math.Min(c.Confidence, 25);
                    c.Order = Math.Min(c.Order, 25);
                    c.Hints.Add("files differ ✗");
                    c.Gb.HintsV2200 = c.HintText;
                }
            }
            return false;
        }

        // ---------------- Step 2: Individual small files ----------------
        // Useful small files carry mod-specific info; shared msg files alone don't justify a capped archive download.
        // v2.2.27: strip leading install-option wrapper folder(s) to KnownRoots so multi-option local folders match archive entries.
        internal static string StripToKnownRootV2227(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            var segs = relPath.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < segs.Length - 1; i++)
            {
                if (KnownRoots.Contains(segs[i].ToLowerInvariant()))
                    return string.Join("/", segs, i, segs.Length - i).ToLowerInvariant();
            }
            return null;
        }

        // v2.2.27: reject raw binary 7z headers ("7z\xBC\xAF...") or control chars mistakenly parsed as archive paths.
        internal static bool IsCorruptArchivePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            if (path.StartsWith("7z\u00bc\u00af", StringComparison.Ordinal)) return true;
            for (int i = 0; i < path.Length; i++)
                if (path[i] < 0x20) return true;
            return false;
        }

        static bool IsUsefulSmall(string rel)
        {
            string f = SafeFileNameV2224(rel).ToLowerInvariant();
            return f == "info.toml" || f == "config.json" || f == "readme.txt" || f == "readme.md";
        }

        static bool IsSmallTarget(string rel)
        {
            string f = SafeFileNameV2224(rel).ToLowerInvariant();
            return f == "info.toml" || f == "config.json" || f.EndsWith(".xmsbt") || f.EndsWith(".prc") || f == "readme.txt" || f == "readme.md";
        }

        static HashSet<string> Tokens(string s)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches((s ?? "").ToLowerInvariant(), @"[a-z0-9_]{3,}")) set.Add(m.Value);
            return set;
        }

        static double TokenJaccard(string a, string b)
        {
            var sa = Tokens(a); var sb = Tokens(b);
            if (sa.Count == 0 || sb.Count == 0) return 0;
            int inter = 0; foreach (var x in sa) if (sb.Contains(x)) inter++;
            return (double)inter / (sa.Count + sb.Count - inter);
        }

        // Downloaded archives kept for reuse by step 3 (deleted at the end of the scan).
        static readonly Dictionary<string, string> downloadedArchives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<string> downloadedDirs = new List<string>();
        static int cheapDownloadsUsed;

        static void CleanupDownloads()
        {
            lock (downloadedArchives)
            {
                foreach (var f in downloadedArchives.Values) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
                foreach (var d in downloadedDirs) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
                downloadedArchives.Clear(); downloadedDirs.Clear();
            }
            cheapDownloadsUsed = 0;
        }

        static string GetDownloadedArchive(UploadIndex u, long cap, bool countCheap)
        {
            lock (downloadedArchives)
            {
                string hit;
                if (downloadedArchives.TryGetValue(u.Url, out hit) && File.Exists(hit)) return hit;
            }
            if (string.IsNullOrEmpty(u.Url) || u.FileSize <= 0 || u.FileSize > cap || BudgetExpired) return null;
            if (countCheap && cheapDownloadsUsed >= MaxCheapArchiveCandidates) return null;
            string ext = SafeExtV2224(u.FileName ?? "");
            string tmp = Path.Combine(Path.GetTempPath(), "sua_dl2211_" + Guid.NewGuid().ToString("N") + ext);
            if (countCheap) cheapDownloadsUsed++;
            CheapDownloadsForTest++;
            if (!DownloadCapped(u.Url, tmp, cap)) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } return null; }
            lock (downloadedArchives) downloadedArchives[u.Url] = tmp;
            return tmp;
        }

        static byte[] ExtractEntryFromLocalArchive(string archive, string entryPath, long maxBytes)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sua_xd2211_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string err;
                if (!ArchiveExtractV1761.TryExtract(archive, dir, out err)) return null;
                string want = CleanRel(entryPath);
                string best = null;
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = CleanRel(f.Substring(dir.Length).TrimStart('/', '\\'));
                    if (rel == want || rel.EndsWith("/" + want, StringComparison.Ordinal)) { best = f; break; }
                }
                if (best == null)
                {
                    string fn = SafeFileNameV2224(want);
                    best = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).FirstOrDefault(f => SafeFileNameV2224(f).ToLowerInvariant() == fn);
                }
                if (best != null && new FileInfo(best).Length <= maxBytes) return File.ReadAllBytes(best);
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
            return null;
        }

        // RAR non-solid: range-read the entry header + packed data, splice it behind the archive signature/main header,
        // and extract that single entry with the embedded extractor.
        public static byte[] FetchRarEntry(string url, ArcEntry ae, long maxBytes)
        {
            if (ae == null || ae.Solid || ae.LocalHeaderOffset < 0 || ae.HeaderEnd <= ae.LocalHeaderOffset || ae.CompSize < 0 || ae.PrefixEnd <= 0) return null;
            if (ae.Size > maxBytes || ae.CompSize > MaxRarEntryPackedBytes || BudgetExpired) return null;
            string mini = Path.Combine(Path.GetTempPath(), "sua_rarent_" + Guid.NewGuid().ToString("N") + ".rar");
            try
            {
                long total;
                byte[] prefix = SkinIndexV228.GetRange(url, 0, ae.PrefixEnd, out total);
                if (prefix == null || prefix.Length < ae.PrefixEnd) return null;
                long len = ae.HeaderEnd - ae.LocalHeaderOffset + ae.CompSize;
                byte[] body = SkinIndexV228.GetRange(url, ae.LocalHeaderOffset, len, out total);
                if (body == null || body.Length < len) return null;
                using (var fo = File.Create(mini)) { fo.Write(prefix, 0, prefix.Length); fo.Write(body, 0, body.Length); }
                RarEntryFetchesForTest++;
                byte[] outb = ExtractEntryFromLocalArchive(mini, ae.Path, maxBytes);
                if (outb != null && ae.HasCrc && Crc32Bytes(outb, 0, outb.Length) != ae.Crc32) return null;
                return outb;
            }
            catch { return null; }
            finally { try { if (File.Exists(mini)) File.Delete(mini); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        // Step 2 fallback for non-zip uploads.
        static byte[] FetchSmallFromArchiveFallback(UploadIndex u, ArcEntry ae, bool localHasUsefulSmall)
        {
            if (EntryBytesHookForTest != null) return EntryBytesHookForTest(u.Url, ae);
            if (u == null || string.IsNullOrEmpty(u.Url)) return null;
            string ext = SafeExtV2224(u.FileName ?? "");
            if (ext == ".rar" && !ae.Solid && ae.LocalHeaderOffset >= 0)
            {
                byte[] b = FetchRarEntry(u.Url, ae, MaxSmallFileBytes);
                if (b != null) return b;
            }
            // 7z / solid RAR (or RAR without offsets): capped download, at most 2 candidates, only if local has useful small files.
            if (!localHasUsefulSmall) return null;
            if (!BigDownloadGateV2218.Allow("7z_solid_rar", null, u.FileSize)) return null;   // v2.2.18 value gate
            string arc = GetDownloadedArchive(u, AutoLimitsV2218.DownloadCapBytes(), true);
            if (arc == null) return null;
            return ExtractEntryFromLocalArchive(arc, ae.Path, MaxSmallFileBytes);
        }

        static bool EvalStep2(LocalContext loc, RankedCandidateV2200 c, Step1Result s1, ref long budgetUsed)
        {
            BigDownloadGateV2218.Candidate = c;   // v2.2.18
            if (s1 == null || s1.BestUpload == null || s1.BestMap == null) return false;
            string ext = SafeExtV2224(s1.BestUpload.FileName ?? "");
            bool isZip = ext == ".zip";
            var targets = loc.Files.Where(kv => IsSmallTarget(kv.Key) && kv.Value > 0 && kv.Value <= MaxSmallFileBytes && s1.BestMap.ContainsKey(kv.Key))
                .Take(4).ToList();
            if (targets.Count == 0) return false;
            bool useful = targets.Any(kv => IsUsefulSmall(kv.Key));

            int infoScore = 0;
            double bestSim = 0;
            var notes = new List<string>();
            foreach (var kv in targets)
            {
                if (budgetUsed >= MaxSmallBudgetPerMod) break;
                var ae = s1.BestMap[kv.Key];
                if (ae.Size > MaxSmallFileBytes) continue;
                byte[] rb = isZip ? FetchZipEntry(s1.BestUpload.Url, ae, MaxSmallFileBytes) : FetchSmallFromArchiveFallback(s1.BestUpload, ae, useful);
                if (rb == null) continue;
                budgetUsed += rb.Length;
                byte[] lb = loc.ReadBytes(kv.Key, MaxSmallFileBytes);
                if (lb == null) continue;

                string fn = SafeFileNameV2224(kv.Key).ToLowerInvariant();
                if (fn == "info.toml")
                {
                    var li = GameBananaClient.ParseInfoToml(Encoding.UTF8.GetString(lb));
                    var ri = GameBananaClient.ParseInfoToml(Encoding.UTF8.GetString(rb));
                    if (li != null && ri != null)
                    {
                        bool dSame = li.DisplayName.Length > 0 && string.Equals(li.DisplayName, ri.DisplayName, StringComparison.OrdinalIgnoreCase);
                        bool aSame = li.Authors.Length > 0 && string.Equals(li.Authors, ri.Authors, StringComparison.OrdinalIgnoreCase);
                        if (dSame && aSame) { infoScore = 95; notes.Add("info.toml matches ✓"); }
                        else if (dSame) { infoScore = Math.Max(infoScore, 88); notes.Add("info.toml title ✓"); }
                        else if (aSame) { infoScore = Math.Max(infoScore, 76); notes.Add("info.toml author ✓"); }
                    }
                }
                else if (fn == "config.json" || fn.StartsWith("readme"))
                {
                    double sim = TokenJaccard(Encoding.UTF8.GetString(lb), Encoding.UTF8.GetString(rb));
                    if (sim > bestSim) bestSim = sim;
                    if (sim >= 0.6) notes.Add(fn + " " + (int)Math.Round(sim * 100) + "%");
                }
                else
                {
                    // .xmsbt / .prc: compare printable text tokens (shared files like msg_menu.xmsbt give a modest signal only)
                    double sim = TokenJaccard(Encoding.UTF8.GetString(lb), Encoding.UTF8.GetString(rb));
                    if (sim >= 0.7 && notes.Count == 0) { bestSim = Math.Max(bestSim, sim * 0.65); notes.Add(fn + " text matches"); }
                }
            }

            int boost = infoScore;
            if (bestSim >= 0.6) boost = Math.Max(boost, (int)Math.Round(70 + 22 * bestSim));
            boost = Math.Min(95, boost);   // Step 2 never produces 100% on its own
            if (boost > c.Confidence && notes.Count > 0)
            {
                c.Confidence = boost;
                c.Order = Math.Max(c.Order, boost);
                c.Hints.Insert(0, string.Join(", ", notes.ToArray()));
                c.Gb.HintsV2200 = c.HintText;
                LastDecidingStep = "step2-small";
                return boost >= 90;
            }
            return false;
        }

        // ---------------- Step 3: Last-resort layout/texture content comparison ----------------
        static bool IsLayoutOrTexture(string rel)
        {
            string l = rel.ToLowerInvariant();
            return l.EndsWith(".arc") || l.EndsWith(".bntx") || l.EndsWith(".nutexb");
        }

        static byte[] FetchCandidateEntryForStep3(UploadIndex u, ArcEntry ae)
        {
            if (EntryBytesHookForTest != null) return EntryBytesHookForTest(u.Url, ae);
            string ext = SafeExtV2224(u.FileName ?? "");
            if (ext == ".zip")
            {
                byte[] b = FetchZipEntry(u.Url, ae, LayoutContentMatchV2211.MaxEntryBytes);
                if (b != null) return b;
            }
            if (ext == ".rar" && !ae.Solid && ae.LocalHeaderOffset >= 0)
            {
                byte[] b = FetchRarEntry(u.Url, ae, LayoutContentMatchV2211.MaxEntryBytes);
                if (b != null) return b;
            }
            // Reuse an archive already downloaded in step 2
            lock (downloadedArchives)
            {
                string have;
                if (downloadedArchives.TryGetValue(u.Url ?? "", out have) && File.Exists(have))
                    return ExtractEntryFromLocalArchive(have, ae.Path, LayoutContentMatchV2211.MaxEntryBytes);
            }
            // Fallback full archive download (<= 100 MB), temp file kept until scan end for reuse, then deleted
            if (ext != ".zip" && ext != ".7z" && ext != ".rar") return null;
            if (!BigDownloadGateV2218.Allow("step3", null, u.FileSize)) return null;   // v2.2.18 value gate
            string arc = GetDownloadedArchive(u, AutoLimitsV2218.DownloadCapBytes(), false);
            if (arc == null) return null;
            return ExtractEntryFromLocalArchive(arc, ae.Path, LayoutContentMatchV2211.MaxEntryBytes);
        }

        // Step 3 signature cache (candidate entries), keyed by upload URL + entry path + size + CRC.
        static string SigCachePath(UploadIndex u, ArcEntry ae)
        {
            string key = (u.Url ?? "") + "|" + (ae.Path ?? "") + "|" + ae.Size + "|" + ae.Crc32;
            uint h = Crc32Bytes(Encoding.UTF8.GetBytes(key), 0, Encoding.UTF8.GetByteCount(key));
            return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "layoutsig_v2211", h.ToString("x8") + "_" + Math.Abs((long)key.GetHashCode()).ToString("x") + ".txt");
        }

        static void RunStep3(LocalContext loc, List<RankedCandidateV2200> cands, Dictionary<string, Step1Result> s1Map, Stopwatch sw, CancellationToken ct)
        {
            var localTargets = loc.Files.Where(kv => IsLayoutOrTexture(kv.Key) && kv.Value > 0 && kv.Value <= LayoutContentMatchV2211.MaxEntryBytes)
                .OrderByDescending(kv => kv.Key.EndsWith(".arc") ? 1 : 0).ThenByDescending(kv => kv.Value).Take(2).ToList();
            if (localTargets.Count == 0) return;

            var localSigs = new Dictionary<string, LayoutContentMatchV2211.LayoutSig>(StringComparer.OrdinalIgnoreCase);
            long ftpUsed = 0;
            foreach (var kv in localTargets)
            {
                long step3Lim = loc.IsRemote ? loc.LimitBytesV2213 : Math.Min(loc.LimitBytesV2213, LayoutContentMatchV2211.MaxEntryBytes);
                if (kv.Value > step3Lim || (loc.IsRemote && ftpUsed + kv.Value > step3Lim))   // v2.2.13 per-connection limit for step 3
                {
                    var rt2212 = loc.Hints.TreeV226 as RemoteModTreeV221;
                    uint fullCrc2212;
                    bool read2212 = loc.FullReadV2212(kv.Key, out fullCrc2212);
                    if (!read2212) { loc.SkippedV2212[kv.Key] = kv.Value; continue; }
                    var cachedSig2212 = WifiLimitV2212.CachedSig(rt2212, kv.Key);
                    if (cachedSig2212 != null && cachedSig2212.HasData) localSigs[kv.Key] = cachedSig2212;
                    continue;
                }
                byte[] b = loc.ReadBytes(kv.Key, LayoutContentMatchV2211.MaxEntryBytes);
                if (b == null) continue;
                if (loc.IsRemote) ftpUsed += b.Length;
                var sig = LayoutContentMatchV2211.Extract(kv.Key, b);
                if (sig.HasData) localSigs[kv.Key] = sig;
            }
            if (localSigs.Count == 0) return;

            var pool = cands.Where(c => s1Map.ContainsKey(c.Gb.ModId) && s1Map[c.Gb.ModId].BestUpload != null && s1Map[c.Gb.ModId].BestMap != null)
                .Where(c => localSigs.Keys.Any(k => s1Map[c.Gb.ModId].BestMap.ContainsKey(k)))
                .Take(LayoutContentMatchV2211.MaxCandidates).ToList();

            // Gather candidate signatures first so evidence shared across candidates can be discounted.
            var candSigs = new Dictionary<string, Dictionary<string, LayoutContentMatchV2211.LayoutSig>>();
            int done = 0;
            foreach (var c in pool)
            {
                ct.ThrowIfCancellationRequested();
                if (RateLimitRetryV2221.ElapsedSeconds(sw) > MaxScanSeconds || BudgetExpired) break;
                ScanProgressV2210.Report(done, pool.Count, "Inspecting layout/textures " + (done + 1) + " of " + pool.Count);
                done++;
                BigDownloadGateV2218.Candidate = c;   // v2.2.18
                var s1 = s1Map[c.Gb.ModId];
                var m = new Dictionary<string, LayoutContentMatchV2211.LayoutSig>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in localSigs)
                {
                    ArcEntry ae;
                    if (!s1.BestMap.TryGetValue(kv.Key, out ae)) continue;
                    string cp = SigCachePath(s1.BestUpload, ae);
                    var cached = LayoutContentMatchV2211.LoadSig(cp);
                    if (cached != null) { m[kv.Key] = cached; continue; }
                    byte[] rb = FetchCandidateEntryForStep3(s1.BestUpload, ae);
                    if (rb == null) continue;
                    var csig = LayoutContentMatchV2211.Extract(kv.Key, rb);
                    if (csig.HasData) { m[kv.Key] = csig; LayoutContentMatchV2211.SaveSig(cp, csig); }
                }
                if (m.Count > 0) candSigs[c.Gb.ModId] = m;
            }

            int bestNamedConf = 0;
            foreach (var nc in cands)
                if (SkinCrcVerifyV2217.HasStrongNameEvidence(nc) && nc.Confidence > bestNamedConf)
                    bestNamedConf = nc.Confidence;

            foreach (var c in pool)
            {
                Dictionary<string, LayoutContentMatchV2211.LayoutSig> mine;
                if (!candSigs.TryGetValue(c.Gb.ModId, out mine)) continue;
                LayoutContentMatchV2211.CompareResult best = null;
                foreach (var kv in mine)
                {
                    var peers = new List<LayoutContentMatchV2211.LayoutSig>();
                    foreach (var other in candSigs)
                    {
                        LayoutContentMatchV2211.LayoutSig os;
                        if (other.Key != c.Gb.ModId && other.Value.TryGetValue(kv.Key, out os)) peers.Add(os);
                    }
                    var cmp = LayoutContentMatchV2211.Compare(localSigs[kv.Key], kv.Value, peers);
                    if (best == null || cmp.Score > best.Score) best = cmp;
                }
                if (best == null) continue;
                if (best.VisualMismatchV2224 && !SkinCrcVerifyV2217.HasStrongContentProof(c))
                {
                    c.Confidence = Math.Min(c.Confidence, 35);
                    c.Order = Math.Min(c.Order, 35);
                    if (!c.Hints.Contains("textures differ visually ✗")) c.Hints.Insert(0, "textures differ visually ✗");
                    c.Gb.HintsV2200 = c.HintText;
                    LastDecidingStep = "step3-visual-mismatch";
                    continue;
                }
                if (best.Score <= c.Confidence) continue;
                bool variantConflict = c.HintText.Contains("variant differs") || c.HintText.Contains("variant missing");
                if (variantConflict && !best.Distinctive) continue;   // weak layout evidence never overrides a variant conflict
                int capped = Math.Min(LayoutContentMatchV2211.MaxScore, best.Score);
                // v2.2.17: non-CRC layout/texture evidence without title support cannot outrank a competing strong title match.
                if (bestNamedConf > 0 && !SkinCrcVerifyV2217.HasStrongNameEvidence(c))
                    capped = Math.Min(capped, Math.Max(c.Confidence, bestNamedConf - 2));
                if (capped <= c.Confidence) continue;
                c.Confidence = capped;
                c.Order = Math.Max(c.Order, c.Confidence);
                if (best.Hint.Length > 0) c.Hints.Insert(0, best.Hint);
                c.Gb.HintsV2200 = c.HintText;
                LastDecidingStep = "step3-layout";
            }
        }

        // ---------------- Cheap pool widening for renamed / low-score mods ----------------
        static List<string> PathKeywords(LocalContext loc, ScanHintsV2200 h)
        {
            var kw = new List<string>();
            Action<string> add = w => { if (w.Length >= 3 && !kw.Contains(w)) kw.Add(w); };
            foreach (var p in loc.Files.Keys)
            {
                if (p.Contains("/main_menu/")) add("menu");
                if (p.Contains("/chara_select/")) add("css");
                if (p.Contains("/stage_select/")) add("sss");
                if (p.Contains("/title/")) add("title");
                if (p.Contains("/online_room/")) add("arena");
                if (p.Contains("/result/")) add("result");
            }
            if (!string.IsNullOrEmpty(h.Authors))
            {
                var a = h.Authors.Split(',')[0].Trim();
                if (a.Length >= 3) add(a);
            }
            return kw.Take(2).ToList();
        }

        // ---------------- Main entry point called from SourceRankerV2200.Scan ----------------
        public static List<RankedCandidateV2200> RunForNonSkin(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, string cid, CancellationToken ct,
            Func<string, List<RankedCandidateV2200>> fetchIndexUrl)
        {
            LastDecidingStep = "none";
            if (h != null) h.WifiLimitV2212 = null;
            var loc = BuildLocal(h);
            if (loc == null) return ranked;
            loc.CtV2212 = ct;
            var prevRunDeadlineV2222 = BudgetDeadlineUtc;
            try
            {
                if (loc.IsRemote)
                {
                    foreach (var t in loc.Files.Where(kv => IsLayoutOrTexture(kv.Key) && kv.Value > 0 && kv.Value <= LayoutContentMatchV2211.MaxEntryBytes)
                        .OrderByDescending(kv => kv.Key.EndsWith(".arc") ? 1 : 0).ThenByDescending(kv => kv.Value).Take(2))
                        loc.LayoutTargetsV2212.Add(t.Key);
                    var full = WifiLimitV2212.Full;
                    if (full != null && full.Info != null && full.Info.Files != null)
                    {
                        foreach (var f in full.Info.Files)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (f == null) continue;
                            uint ignored;
                            string rel = CleanRel(f.Path);
                            if (loc.Files.ContainsKey(rel)) loc.FullReadV2212(rel, out ignored);
                        }
                    }
                }
                if (BudgetDeadlineUtc == DateTime.MaxValue) BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(MaxScanSeconds);   // v2.2.18: keep the scan-start ceiling
                ScanLocalFiles = loc.Files;
                BigDownloadGateV2218.Begin(ranked);
                var result = RunForNonSkinCore(h, ranked, cid, ct, fetchIndexUrl, loc);
                if (loc.IsRemote && loc.SkippedV2212.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    var rt = h.TreeV226 as RemoteModTreeV221;
                    // A content-verified match settles the mod. A size-only match still needs the warning,
                    // because reading the skipped files is what confirms or rejects it.
                    bool verified = loc.ContentSettledV2212 && result.Any(c => c.Confidence >= 85);
                    if (!verified && result.Count > 0 && result[0].Confidence >= 99 && result[0].HintText.Contains("GameBanana ID in ")) verified = true;
                    if (!verified)
                    {
                        var info = new WifiLimitInfoV2212 { Connection = WifiLimitV2212.Connection(rt.Fs), Base = rt.Base };
                        if (info.Connection.Length == 0) info.Connection = "Wi-Fi";
                        foreach (var kv in loc.SkippedV2212.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                        {
                            if (loc.CrcCache.ContainsKey(kv.Key)) continue;
                            info.Files.Add(new WifiLimitFileV2212 { Path = kv.Key, Size = kv.Value });
                        }
                        if (info.Files.Count > 0 && !EmulatorModeV200.On) h.WifiLimitV2212 = info;
                    }
                }
                return result;
            }
            finally { BudgetDeadlineUtc = prevRunDeadlineV2222; ScanLocalFiles = null; CleanupDownloads(); try { StorageJanitorV2218.AfterBigOperation("deep scan"); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        static List<RankedCandidateV2200> RunForNonSkinCore(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, string cid, CancellationToken ct,
            Func<string, List<RankedCandidateV2200>> fetchIndexUrl, LocalContext loc)
        {
            var sw = Stopwatch.StartNew();
            var s1Map = new Dictionary<string, Step1Result>();
            var checkedIds = new HashSet<string>();

            // Step 1 on top candidates (even below 60%!) — prefetch archive headers in parallel for speed.
            var top1 = ranked.Take(MaxStep1Candidates).ToList();
            bool settled = false;
            // Fast path: check #1 candidate first; if it already settles via CRC32, skip all other network calls!
            if (top1.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var c0 = top1[0];
                checkedIds.Add(c0.Gb.ModId);
                ScanProgressV2210.Report(0, top1.Count, "Checking archive files & CRC32 1 of " + top1.Count);
                var r0 = EvalStep1(loc, GetModUploads(c0.Gb.ModId, c0.Profile));
                s1Map[c0.Gb.ModId] = r0;
                if (ApplyStep1(c0, r0)) { settled = true; loc.ContentSettledV2212 = r0.CrcExact; if (r0.CrcExact) BigDownloadGateV2218.NoteVerified(); }
            }
            if (!settled && top1.Count > 1)
            {
                var rest1 = top1.Skip(1).ToList();
                var upsMap = new Dictionary<string, List<UploadIndex>>();
                int pDone = 1;
                SkinIndexV228.ForEachParallel(rest1, c =>
                {
                    if (RateLimitRetryV2221.ElapsedSeconds(sw) > MaxScanSeconds) return;
                    var u = GetModUploads(c.Gb.ModId, c.Profile);
                    lock (upsMap) upsMap[c.Gb.ModId] = u;
                    int d = Interlocked.Increment(ref pDone);
                    ScanProgressV2210.Report(d, top1.Count, "Checking archive files & CRC32 " + d + " of " + top1.Count);
                }, ct);
                foreach (var c in rest1)
                {
                    ct.ThrowIfCancellationRequested();
                    checkedIds.Add(c.Gb.ModId);
                    List<UploadIndex> ups;
                    if (!upsMap.TryGetValue(c.Gb.ModId, out ups)) continue;
                    var r1 = EvalStep1(loc, ups);
                    s1Map[c.Gb.ModId] = r1;
                    if (ApplyStep1(c, r1)) { settled = true; loc.ContentSettledV2212 = r1.CrcExact; if (r1.CrcExact) BigDownloadGateV2218.NoteVerified(); break; }
                }
            }

            // Cheap pool widening if nothing settled yet
            if (!settled && fetchIndexUrl != null && !string.IsNullOrEmpty(cid) && RateLimitRetryV2221.ElapsedSeconds(sw) < MaxScanSeconds)
            {
                var extra = new List<RankedCandidateV2200>();
                var existing = new HashSet<string>(ranked.Select(x => x.Gb.ModId));
                foreach (var kw in PathKeywords(loc, h))
                {
                    ct.ThrowIfCancellationRequested();
                    string url = "https://gamebanana.com/apiv11/Mod/Index?_nPage=1&_nPerpage=15&_aFilters[Generic_Category]=" + cid + "&_aFilters[Generic_Name]=contains," + Uri.EscapeDataString(kw);
                    try
                    {
                        foreach (var nc in fetchIndexUrl(url))
                            if (existing.Add(nc.Gb.ModId)) { SourceRankerV2200.Score(h, nc); extra.Add(nc); ranked.Add(nc); }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                }
                var checkExtra = extra.Where(x => !checkedIds.Contains(x.Gb.ModId)).OrderByDescending(x => x.Order).Take(MaxWidenedCandidates).ToList();
                var extraUps = new Dictionary<string, List<UploadIndex>>();
                int eDone = 0;
                SkinIndexV228.ForEachParallel(checkExtra, c =>
                {
                    if (RateLimitRetryV2221.ElapsedSeconds(sw) > MaxScanSeconds) return;
                    var u = GetModUploads(c.Gb.ModId, c.Profile);
                    lock (extraUps) extraUps[c.Gb.ModId] = u;
                    int d = Interlocked.Increment(ref eDone);
                    ScanProgressV2210.Report(d, checkExtra.Count, "Checking widened candidates " + d + " of " + checkExtra.Count);
                }, ct);
                foreach (var c in checkExtra)
                {
                    ct.ThrowIfCancellationRequested();
                    checkedIds.Add(c.Gb.ModId);
                    List<UploadIndex> ups;
                    if (!extraUps.TryGetValue(c.Gb.ModId, out ups)) continue;
                    var r1 = EvalStep1(loc, ups);
                    s1Map[c.Gb.ModId] = r1;
                    if (ApplyStep1(c, r1)) { settled = true; loc.ContentSettledV2212 = r1.CrcExact; if (r1.CrcExact) BigDownloadGateV2218.NoteVerified(); break; }
                }
            }

            ranked = ranked.OrderByDescending(c => c.Order).ToList();
            if (settled) return ranked;

            // Step 2: Small files on top candidates that had path overlap
            long smallBudget = 0;
            var top2 = ranked.Where(c => s1Map.ContainsKey(c.Gb.ModId) && s1Map[c.Gb.ModId].PathMatched > 0).Take(MaxStep2Candidates).ToList();
            for (int i = 0; i < top2.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (RateLimitRetryV2221.ElapsedSeconds(sw) > MaxScanSeconds || smallBudget >= MaxSmallBudgetPerMod) break;
                ScanProgressV2210.Report(i, top2.Count, "Comparing small files " + (i + 1) + " of " + top2.Count);
                if (EvalStep2(loc, top2[i], s1Map[top2[i].Gb.ModId], ref smallBudget)) { settled = true; loc.ContentSettledV2212 = true; BigDownloadGateV2218.NoteVerified(); break; }
            }

            ranked = ranked.OrderByDescending(c => c.Order).ToList();
            if (settled || (ranked.Count > 0 && ranked[0].Confidence >= 85 && s1Map.ContainsKey(ranked[0].Gb.ModId) && s1Map[ranked[0].Gb.ModId].SizeMatched > 0))
                return ranked;

            // Step 3: Last-resort layout/texture inspection
            RunStep3(loc, ranked, s1Map, sw, ct);
            return ranked.OrderByDescending(c => c.Order).ToList();
        }
    }
}
