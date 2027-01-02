using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // v2.2.6: fighter skin mods -- Deep Scan content evidence from GameBanana's archive file lists (RawFileList works for .zip and .7z).
    // The installed skin is usually a subset of the upload (one slot, no preview/readme), so the score is the share of INSTALLED files
    // found in the candidate archive. Paths are normalized from the first known root (fighter/, ui/, ...), so wrapper folders do not matter.
    public static class SkinFileMatchV226
    {
        // Test hook: candidate mod id -> archive file lists (one list per uploaded file).
        public static Func<string, List<List<KeyValuePair<string, long>>>> ListsHookForTest;   // paths (normalized or raw) -> size, -1 if unknown
        static readonly Dictionary<string, List<List<string>>> mem = new Dictionary<string, List<List<string>>>();
        static readonly Dictionary<string, List<List<KeyValuePair<string, long>>>> sized = new Dictionary<string, List<List<KeyValuePair<string, long>>>>();
        public const long MaxArchiveBytes = 150L * 1024 * 1024;
        public static long DownloadedBytesForTest;
        static readonly string[] Roots = { "fighter", "ui", "sound", "stage", "effect", "camera", "stream;", "prebuilt;", "assist", "item", "spirits" };

        public static string Http(string url)
        {
            if (SourceRankerV2200.HttpHookForTest != null) return SourceRankerV2200.HttpHookForTest(url) ?? "";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                DeepFileMatchV2211.ClampScanTimeoutV2218(req, 20000, 30000);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = req.GetResponse())
                using (var s = new StreamReader(new DeepFileMatchV2211.DlBudgetStream(r.GetResponseStream()))) return s.ReadToEnd();
            }
            catch { return ""; }
        }

        static string CacheDir { get { return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "filelists"); } }

        public static List<List<string>> ArchiveLists(string modId)
        {
            if (ListsHookForTest == null) return RawFromIndexV228(modId);
            if (ListsHookForTest != null) { var t = ListsHookForTest(modId); return t == null ? null : t.Select(l => l.Select(kv => kv.Key).ToList()).ToList(); }
            lock (mem) { List<List<string>> hit; if (mem.TryGetValue(modId, out hit)) return hit; }
            string cf = null;
            try
            {
                cf = Path.Combine(CacheDir, modId + ".txt");
                if (File.Exists(cf) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cf)).TotalDays < ScanResultCacheV226.TtlDays)
                {
                    var cached = new List<List<string>>(); var cur = new List<string>();
                    foreach (var line in File.ReadAllLines(cf))
                    {
                        if (line.StartsWith("##FILE ")) { cur = new List<string>(); cached.Add(cur); }
                        else if (line.Trim().Length > 0) cur.Add(line.Trim());
                    }
                    lock (mem) mem[modId] = cached;
                    return cached;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            var res = new List<List<string>>();
            string prof = Http("https://gamebanana.com/apiv11/Mod/" + modId + "/ProfilePage");
            if (string.IsNullOrEmpty(prof)) return null;
            string arr = GameBananaClient.ExtractJsonArray(prof, "_aFiles") ?? "";
            var ids = new List<string>();
            foreach (var o in GameBananaClient.SplitTopLevelObjects(arr))
            {
                long fid = GameBananaClient.JsonLong(o, "_idRow");
                if (fid > 0 && ids.Count < 6) ids.Add(fid.ToString());
            }
            foreach (var fid in ids)
            {
                string body = Http("https://gamebanana.com/apiv11/File/" + fid + "/RawFileList");
                var list = (body ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("{") && !x.StartsWith("<")).ToList();
                res.Add(list);
            }
            lock (mem) mem[modId] = res;
            try
            {
                bool saveCacheV2218 = !StorageJanitorV2218.SkipOptionalCaching;   // v2.2.18: low disk, skip optional caching
                if (saveCacheV2218) {
                Directory.CreateDirectory(CacheDir);
                var sb = new System.Text.StringBuilder();
                foreach (var l in res) { sb.Append("##FILE \n"); foreach (var p in l) sb.Append(p).Append('\n'); }
                File.WriteAllText(cf, sb.ToString());
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return res;
        }

        public static string Normalize(string p)
        {
            p = (p ?? "").Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
            if (p.Length == 0 || p.EndsWith("/")) return null;
            var parts = p.Split('/');
            for (int i = 0; i < parts.Length; i++)
                if (Roots.Contains(parts[i])) return string.Join("/", parts.Skip(i).ToArray());
            return null;   // readme, preview images, info at archive root
        }

        public static string Slotless(string p)
        {
            p = Regex.Replace(p, @"(^|/)c\d\d(?=/|$)", "$1cXX");
            p = Regex.Replace(p, @"_\d\d(\.bntx)$", "_XX$1");
            return p;
        }

        static bool Ignored(string p)
        {
            string f = p.Substring(p.LastIndexOf('/') + 1);
            return f == "config.json" || f == "info.toml" || f == ".ds_store" || f == "desktop.ini" || f == "thumbs.db" || f.StartsWith("._");   // v2.2.9: desktop.ini / thumbs.db are not mod files
        }

        public static List<KeyValuePair<string, long>> LocalFiles(ScanHintsV2200 h)
        {
            try
            {
                if (h == null || h.TreeV226 == null) return null;
                var res = new List<KeyValuePair<string, long>>(); var seen = new HashSet<string>();
                foreach (var kv in h.TreeV226.AllFiles())
                {
                    string n = Normalize(kv.Key);
                    if (n == null || Ignored(n) || !seen.Add(n)) continue;
                    res.Add(new KeyValuePair<string, long>(n, kv.Value));
                }
                return res;
            }
            catch { return null; }
        }

        // v2.2.7: candidate archive file lists (paths, plus sizes when they can be read without a full download).
        // v2.2.7: Deep Scan does not download whole archives by default.
        //  1. GameBanana RawFileList gives the archive paths (no sizes).
        //  2. For .zip uploads, the zip central directory (names + uncompressed sizes) is read with small HTTP Range requests.
        //  3. Only when GameBanana has no file list for an upload, and it is at most 25 MB, the archive is downloaded
        //     (at most 3 such downloads per mod scan) and deleted right after listing.
        public const long MaxFallbackBytesV227 = 25L * 1024 * 1024;
        public const int MaxFallbackDownloadsV227 = 3;
        [ThreadStatic] static int fallbackLeftV227;
        [ThreadStatic] static bool fallbackInitV227;
        public static int FallbackDownloadsForTest;
        public static long RangeBytesForTest;

        public static void BeginModV227()
        {
            fallbackLeftV227 = MaxFallbackDownloadsV227;
            fallbackInitV227 = true;
        }

        class UpFileV227 { public string Id, Name, Url; public long Size; }

        static List<UpFileV227> UploadsV227(string modId)
        {
            string prof = Http("https://gamebanana.com/apiv11/Mod/" + modId + "/ProfilePage");
            if (string.IsNullOrEmpty(prof)) return null;
            var res = new List<UpFileV227>();
            foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(prof, "_aFiles") ?? ""))
            {
                if (res.Count >= 6) break;
                long fid = GameBananaClient.JsonLong(o, "_idRow");
                if (fid <= 0) continue;
                res.Add(new UpFileV227 { Id = fid.ToString(), Name = GameBananaClient.JsonStr(o, "_sFile") ?? "", Url = GameBananaClient.JsonStr(o, "_sDownloadUrl") ?? "", Size = GameBananaClient.JsonLong(o, "_nFilesize") });
            }
            return res;
        }

        static List<string> RawListV227(string fid)
        {
            string body = Http("https://gamebanana.com/apiv11/File/" + fid + "/RawFileList");
            return (body ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("{") && !x.StartsWith("<")).ToList();
        }

        static List<KeyValuePair<string, long>> NormListV227(IEnumerable<KeyValuePair<string, long>> src)
        {
            var list = new List<KeyValuePair<string, long>>();
            foreach (var e in src)
            {
                string nn = Normalize(e.Key);
                if (nn != null && !Ignored(nn)) list.Add(new KeyValuePair<string, long>(nn, e.Value));
            }
            return list;
        }

        // HTTP Range GET. from < 0 means the last -from bytes. Returns null on failure.
        static byte[] RangeV227(string url, long from, long len, out long total)
        {
            total = -1;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 20000, 30000);
                if (from < 0)
                {
                    // suffix range: learn the size first (mono treats AddRange(-n) as a range from 0)
                    long size = RemoteSizeV227(url);
                    if (size <= 0) return null;
                    req.AddRange(Math.Max(0, size + from), size - 1);
                }
                else req.AddRange(from, from + len - 1);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = (HttpWebResponse)req.GetResponse())
                {
                    string cr = r.Headers["Content-Range"];
                    if (r.StatusCode != HttpStatusCode.PartialContent || string.IsNullOrEmpty(cr)) return null;
                    int slash = cr.LastIndexOf('/');
                    if (slash > 0) long.TryParse(cr.Substring(slash + 1).Trim(), out total);
                    using (var st = new DeepFileMatchV2211.DlBudgetStream(r.GetResponseStream()))
                    using (var ms = new MemoryStream())
                    {
                        st.CopyTo(ms);
                        RangeBytesForTest += ms.Length;
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        static long RemoteSizeV227(string url)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 20000, 20000);
                req.Method = "HEAD";
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = (HttpWebResponse)req.GetResponse()) if (r.ContentLength > 0) return r.ContentLength;
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 20000, 20000);
                req.AddRange(0, 0);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = (HttpWebResponse)req.GetResponse())
                {
                    string cr = r.Headers["Content-Range"];
                    int slash = (cr ?? "").LastIndexOf('/');
                    long t;
                    if (slash > 0 && long.TryParse(cr.Substring(slash + 1).Trim(), out t)) return t;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return -1;
        }

        static uint U32(byte[] b, int o) { return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)); }
        static ushort U16(byte[] b, int o) { return (ushort)(b[o] | (b[o + 1] << 8)); }
        static ulong U64(byte[] b, int o) { return (ulong)U32(b, o) | ((ulong)U32(b, o + 4) << 32); }

        // Reads a remote .zip's central directory with 1-3 Range requests. Null when not possible.
        public static List<KeyValuePair<string, long>> ZipCentralDirectoryV227(string url)
        {
            long total;
            byte[] tail = RangeV227(url, -65557, 0, out total);
            if (tail == null || tail.Length < 22) return null;
            int e = -1;
            for (int i = tail.Length - 22; i >= 0; i--)
                if (tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) { e = i; break; }
            if (e < 0) return null;
            long cdSize = U32(tail, e + 12), cdOff = U32(tail, e + 16);
            long tailStart = total > 0 ? total - tail.Length : -1;
            if (cdOff == 0xFFFFFFFFL || cdSize == 0xFFFFFFFFL)
            {
                // zip64: locator sits right before the end record
                int loc = e - 20;
                if (loc < 0 || !(tail[loc] == 0x50 && tail[loc + 1] == 0x4b && tail[loc + 2] == 0x06 && tail[loc + 3] == 0x07)) return null;
                long z64 = (long)U64(tail, loc + 8);
                byte[] rec = RangeV227(url, z64, 56, out total);
                if (rec == null || rec.Length < 56) return null;
                cdSize = (long)U64(rec, 40); cdOff = (long)U64(rec, 48);
            }
            if (cdSize <= 0 || cdSize > 64L * 1024 * 1024 || cdOff < 0) return null;
            byte[] cd;
            if (tailStart >= 0 && cdOff >= tailStart && cdOff + cdSize <= tailStart + tail.Length)
            {
                cd = new byte[cdSize];
                Array.Copy(tail, cdOff - tailStart, cd, 0, cdSize);
            }
            else cd = RangeV227(url, cdOff, cdSize, out total);
            if (cd == null || cd.Length < cdSize) return null;
            var res = new List<KeyValuePair<string, long>>();
            int p = 0;
            while (p + 46 <= cd.Length)
            {
                if (!(cd[p] == 0x50 && cd[p + 1] == 0x4b && cd[p + 2] == 0x01 && cd[p + 3] == 0x02)) break;
                long usize = U32(cd, p + 24);
                int nl = U16(cd, p + 28), xl = U16(cd, p + 30), cl = U16(cd, p + 32);
                if (p + 46 + nl > cd.Length) break;
                string name = System.Text.Encoding.UTF8.GetString(cd, p + 46, nl);
                if (usize == 0xFFFFFFFFL)
                {
                    int x = p + 46 + nl, end = Math.Min(cd.Length, x + xl);
                    while (x + 4 <= end)
                    {
                        int id = U16(cd, x), sz = U16(cd, x + 2);
                        if (id == 1 && x + 12 <= end) { usize = (long)U64(cd, x + 4); break; }
                        x += 4 + sz;
                    }
                }
                if (!name.EndsWith("/") && !name.EndsWith("\\")) res.Add(new KeyValuePair<string, long>(name, usize));
                p += 46 + nl + xl + cl;
            }
            return res.Count > 0 ? res : null;
        }

        static List<KeyValuePair<string, long>> FallbackDownloadV227(UpFileV227 f, string ext)
        {
            if (!fallbackInitV227) BeginModV227();
            if (fallbackLeftV227 <= 0 || f.Url.Length == 0 || f.Size <= 0 || f.Size > MaxFallbackBytesV227) return null;
            if (ext != ".zip" && ext != ".7z" && ext != ".rar") return null;
            fallbackLeftV227--;
            FallbackDownloadsForTest++;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_skin227_" + Guid.NewGuid().ToString("N") + ext);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(f.Url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 30000, 60000);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = req.GetResponse())
                using (var st = new DeepFileMatchV2211.DlBudgetStream(r.GetResponseStream()))
                using (var fo = File.Create(tmp))
                {
                    var buf = new byte[81920]; int n; long got = 0;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0)
                    {
                        got += n;
                        if (got > MaxFallbackBytesV227 || DeepFileMatchV2211.BudgetExpired) return null;
                        fo.Write(buf, 0, n);
                    }
                }
                DownloadedBytesForTest += new FileInfo(tmp).Length;
                var list = new List<KeyValuePair<string, long>>();
                if (ext == ".zip")
                {
                    using (var z = ZipFile.OpenRead(tmp))
                        foreach (var e in z.Entries)
                            if (!string.IsNullOrEmpty(e.Name)) list.Add(new KeyValuePair<string, long>(e.FullName, e.Length));
                }
                else
                {
                    var ents = EmbeddedSharpCompressV1771.ListEntriesV226(tmp);
                    if (ents == null) return null;
                    list.AddRange(ents);
                }
                return NormListV227(list);
            }
            catch { return null; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        // Archive file lists of a candidate: path -> uncompressed size (-1 when only the path is known).
        public static List<List<KeyValuePair<string, long>>> SizedLists(string modId)
        {
            if (ListsHookForTest != null)
            {
                var t = ListsHookForTest(modId);
                if (t == null) return null;
                return t.Select(l => l.Select(kv => new KeyValuePair<string, long>(Normalize(kv.Key) ?? "", kv.Value)).Where(kv => kv.Key.Length > 0 && !Ignored(kv.Key)).ToList()).ToList();
            }
            return SizedFromIndexV228(modId);
            lock (sized) { List<List<KeyValuePair<string, long>>> hit; if (sized.TryGetValue(modId, out hit)) return hit; }
            string cf = Path.Combine(CacheDir, modId + ".sizes");
            try
            {
                if (File.Exists(cf) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cf)).TotalDays < ScanResultCacheV226.TtlDays)
                {
                    var cached = ReadSized(cf);
                    lock (sized) sized[modId] = cached;
                    return cached;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            var ups = UploadsV227(modId);
            if (ups == null) return null;
            var raw = ArchiveLists(modId);   // cached RawFileList paths, one list per upload
            var res = new List<List<KeyValuePair<string, long>>>();
            for (int i = 0; i < ups.Count; i++)
            {
                var f = ups[i];
                string ext = Path.GetExtension(f.Name).ToLowerInvariant();
                List<KeyValuePair<string, long>> list = null;
                if (ext == ".zip" && f.Url.Length > 0 && f.Size <= MaxArchiveBytes)
                {
                    var cd = ZipCentralDirectoryV227(f.Url);
                    if (cd != null) list = NormListV227(cd);
                }
                if (list == null && raw != null && i < raw.Count && raw[i].Count > 0)
                    list = NormListV227(raw[i].Select(p => new KeyValuePair<string, long>(p, -1)));
                if (list == null || list.Count == 0)
                {
                    var fb = FallbackDownloadV227(f, ext);
                    if (fb != null) list = fb;
                }
                if (list != null) res.Add(list);
            }
            lock (sized) sized[modId] = res;
            try
            {
                bool saveCacheV2218 = !StorageJanitorV2218.SkipOptionalCaching;   // v2.2.18: low disk, skip optional caching
                if (saveCacheV2218) {
                Directory.CreateDirectory(CacheDir);
                var sb = new System.Text.StringBuilder();
                foreach (var l in res) { sb.Append("##FILE\n"); foreach (var kv in l) sb.Append(kv.Value).Append('\t').Append(kv.Key).Append('\n'); }
                File.WriteAllText(cf, sb.ToString());
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return res;
        }

        // v2.2.8: list a remote .7z without downloading it. The 32-byte start header points to the next header at the tail;
        // when that is an encoded header (0x17), its PackInfo gives where the compressed header starts. Fetch the start header
        // plus everything from there to the end, rebuild a sparse temp file and let the embedded SharpCompress (MIT) decode
        // the header (LZMA and the other standard coders). Null when not possible (-> path-only).
        public static List<KeyValuePair<string, long>> SevenZipListV228(string url, long knownSize)
        {
            string tmp = null;
            try
            {
                long total;
                byte[] head = SkinIndexV228.GetRange(url, 0, 32, out total);
                if (head == null || head.Length < 32) return null;
                if (!(head[0] == 0x37 && head[1] == 0x7A && head[2] == 0xBC && head[3] == 0xAF && head[4] == 0x27 && head[5] == 0x1C)) return null;
                long nhOff = BitConverter.ToInt64(head, 12), nhSize = BitConverter.ToInt64(head, 20);
                long size = total > 0 ? total : knownSize;
                if (size <= 0 || nhOff < 0 || nhSize <= 0 || 32 + nhOff + nhSize > size || nhSize > 16L * 1024 * 1024) return null;
                long tailStart = 32 + nhOff;
                byte[] tail = SkinIndexV228.GetRange(url, tailStart, size - tailStart, out total);
                if (tail == null || tail.Length < nhSize) return null;
                if (tail[0] == 0x17)
                {
                    long packPos = EncodedHeaderPackPosV228(tail, (int)nhSize);
                    if (packPos < 0) return null;
                    long packedStart = 32 + packPos;
                    if (packedStart < tailStart)
                    {
                        if (tailStart - packedStart > 32L * 1024 * 1024) return null;
                        byte[] more = SkinIndexV228.GetRange(url, packedStart, tailStart - packedStart, out total);
                        if (more == null) return null;
                        var all = new byte[more.Length + tail.Length];
                        Array.Copy(more, all, more.Length); Array.Copy(tail, 0, all, more.Length, tail.Length);
                        tail = all; tailStart = packedStart;
                    }
                }
                else if (tail[0] != 0x01) return null;
                tmp = Path.Combine(Path.GetTempPath(), "sua_skin228_" + Guid.NewGuid().ToString("N") + ".7z");
                using (var o = File.Create(tmp))
                {
                    o.SetLength(size);
                    o.Write(head, 0, 32);
                    o.Position = tailStart;
                    o.Write(tail, 0, (int)Math.Min(tail.Length, size - tailStart));
                }
                return EmbeddedSharpCompressV1771.ListEntriesV226(tmp);
            }
            catch { return null; }
            finally { try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        public static List<RarHeadersV229.EntryV2211> SevenZipListWithCrcV2211(string url, long knownSize)
        {
            string tmp = null;
            try
            {
                long total;
                byte[] head = SkinIndexV228.GetRange(url, 0, 32, out total);
                if (head == null || head.Length < 32) return null;
                if (head[0] != 0x37 || head[1] != 0x7A || head[2] != 0xBC || head[3] != 0xAF || head[4] != 0x27 || head[5] != 0x1C) return null;
                long nhOff = BitConverter.ToInt64(head, 12);
                long nhSize = BitConverter.ToInt64(head, 20);
                long size = total > 0 ? total : knownSize;
                if (nhOff < 0 || nhSize <= 0 || nhSize > 2 * 1024 * 1024) return null;
                long tailStart = 32 + nhOff;
                if (size <= 0) size = tailStart + nhSize;
                if (tailStart + nhSize > size) return null;
                byte[] tail = SkinIndexV228.GetRange(url, tailStart, nhSize, out total);
                if (tail == null || tail.Length < nhSize) return null;
                long packPos = EncodedHeaderPackPosV228(tail, (int)nhSize);
                if (packPos >= 0 && 32 + packPos < tailStart)
                {
                    long want = tailStart - (32 + packPos) + nhSize;
                    if (want > 0 && want <= 2 * 1024 * 1024)
                    {
                        tailStart = 32 + packPos;
                        tail = SkinIndexV228.GetRange(url, tailStart, want, out total);
                        if (tail == null || tail.Length < want) return null;
                    }
                }
                tmp = Path.Combine(Path.GetTempPath(), "sua_7z2211_" + Guid.NewGuid().ToString("N") + ".7z");
                using (var o = File.Create(tmp))
                {
                    o.SetLength(size);
                    o.Write(head, 0, 32);
                    o.Position = tailStart;
                    o.Write(tail, 0, (int)Math.Min(tail.Length, size - tailStart));
                }
                return EmbeddedSharpCompressV1771.ListEntriesWithCrcV2211(tmp);
            }
            catch { return null; }
            finally { try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
        }

        static long SevenZNumV228(byte[] b, ref int i, int end)
        {
            if (i >= end) return -1;
            int first = b[i++];
            int mask = 0x80;
            long v = 0;
            for (int k = 0; k < 8; k++)
            {
                if ((first & mask) == 0) return v | ((long)(first & (mask - 1)) << (8 * k));
                if (i >= end) return -1;
                v |= (long)b[i++] << (8 * k);
                mask >>= 1;
            }
            return v;
        }

        // Encoded header: 0x17 0x06 (PackInfo) PackPos NumPackStreams ... -> PackPos (relative to end of start header).
        public static long EncodedHeaderPackPosV228(byte[] tail, int nhSize)
        {
            int i = 0, end = Math.Min(tail.Length, nhSize);
            if (end < 3 || tail[i++] != 0x17) return -1;
            if (tail[i++] != 0x06) return -1;
            return SevenZNumV228(tail, ref i, end);
        }

        static List<List<string>> RawFromIndexV228(string modId)
        {
            var me = SkinIndexV228.EnsureRaw(modId);
            if (me == null) return null;
            return me.Uploads.Select(u => u.Raw ?? new List<string>()).ToList();
        }

        // v2.2.8: size-confirming read for one candidate, cached in the shared index.
        static List<List<KeyValuePair<string, long>>> SizedFromIndexV228(string modId)
        {
            var me = SkinIndexV228.EnsureRaw(modId);
            if (me == null) return null;
            bool changed = false;
            var res = new List<List<KeyValuePair<string, long>>>();
            foreach (var u in me.Uploads)
            {
                string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                if (u.Sized == null && !u.SizedTried)
                {
                    List<KeyValuePair<string, long>> got = null;
                    if (u.Url.Length > 0 && u.Size <= MaxArchiveBytes)
                    {
                        if (ext == ".zip") { var cd = ZipCentralDirectoryV227(u.Url); if (cd != null) got = NormListV227(cd); }
                        else if (ext == ".7z") { var z = SevenZipListV228(u.Url, u.Size); if (z != null) got = NormListV227(z); }
                    }
                    // v2.2.18: a size read cut off by the scan budget is not "no sizes"; retry it on the next scan.
                    if (got == null && DeepFileMatchV2211.BudgetExpired && !ExtraCheckConsentV2218.AllowExtraNow) { }
                    else u.SizedTried = true;
                    if (got != null && got.Count > 0) u.Sized = got;
                    changed = true;
                }
                if (u.Sized != null) res.Add(u.Sized);
                else if (u.Raw != null && u.Raw.Count > 0) res.Add(NormListV227(u.Raw.Select(pth => new KeyValuePair<string, long>(pth, -1))));
            }
            if (changed) SkinIndexV228.SaveMod(me);
            return res;
        }

        // Cheap path lists (RawFileList) from the shared index, normalized.
        public static List<List<string>> CheapListsV228(string modId)
        {
            if (ListsHookForTest != null) { var t = ListsHookForTest(modId); return t == null ? null : t.Select(l => l.Select(kv => Normalize(kv.Key)).Where(x => x != null).ToList()).ToList(); }
            var me = SkinIndexV228.EnsureRaw(modId);
            if (me == null) return null;
            return me.Uploads.Select(u => (u.Raw ?? new List<string>()).Select(Normalize).Where(x => x != null && !Ignored(x)).ToList()).ToList();
        }

        public static double CheapPathFracV228(List<KeyValuePair<string, long>> local, string modId)
        {
            var arcs = CheapListsV228(modId);
            if (arcs == null || arcs.Count == 0) return -1;
            var lp = local.Select(kv => Slotless(kv.Key)).Distinct().ToList();
            bool anyComparable = false;
            double best = 0;
            foreach (var a in arcs)
            {
                var set = new HashSet<string>(a.Select(Slotless));
                if (set.Count == 0) continue;
                anyComparable = true;
                best = Math.Max(best, (double)lp.Count(x => set.Contains(x)) / Math.Max(1, lp.Count));
            }
            return anyComparable ? best : -1;
        }

        // Path-only comparison (no size reads), for candidates outside the top ~8.
        public static Result ComparePathsV228(List<KeyValuePair<string, long>> local, string modId)
        {
            if (local == null || local.Count == 0) return null;
            var arcs = CheapListsV228(modId);
            if (arcs == null || arcs.Count == 0) return null;
            Result best = null;
            foreach (var a in arcs)
            {
                if (a.Count == 0) continue;
                var exact = new HashSet<string>(a);
                var slot = new HashSet<string>(a.Select(Slotless));
                var r = new Result { Local = local.Count, SizesKnown = false };
                foreach (var kv in local)
                {
                    if (exact.Contains(kv.Key)) r.Matched++;
                    if (slot.Contains(Slotless(kv.Key))) { r.SlotlessMatched++; r.PathMatched++; }
                }
                if (best == null || r.SlotlessMatched > best.SlotlessMatched || (r.SlotlessMatched == best.SlotlessMatched && r.Matched > best.Matched)) best = r;
            }
            return best;
        }

        static List<List<KeyValuePair<string, long>>> ReadSized(string cf)
        {
            var cached = new List<List<KeyValuePair<string, long>>>(); List<KeyValuePair<string, long>> cur = null;
            foreach (var line in File.ReadAllLines(cf))
            {
                if (line.StartsWith("##FILE")) { cur = new List<KeyValuePair<string, long>>(); cached.Add(cur); continue; }
                int t = line.IndexOf('\t');
                if (cur == null || t <= 0) continue;
                long sz; long.TryParse(line.Substring(0, t), out sz);
                cur.Add(new KeyValuePair<string, long>(line.Substring(t + 1), sz));
            }
            return cached;
        }

        // Path pre-filter: share of installed paths present in any archive of the candidate (slot-agnostic). Cheap (RawFileList).
        public static double PathFrac(List<KeyValuePair<string, long>> local, string modId)
        {
            var arcs = ArchiveLists(modId);
            if (arcs == null || arcs.Count == 0) return -1;
            var lp = local.Select(kv => Slotless(kv.Key)).Distinct().ToList();
            bool anyComparable = false;
            double best = 0;
            foreach (var a in arcs)
            {
                var set = new HashSet<string>(a.Select(Normalize).Where(x => x != null).Select(Slotless));
                if (set.Count == 0) continue;
                anyComparable = true;
                best = Math.Max(best, (double)lp.Count(x => set.Contains(x)) / Math.Max(1, lp.Count));
            }
            return anyComparable ? best : -1;
        }

        public class Result
        {
            public int Matched, SlotlessMatched, Local, PathMatched, DistinctiveMatched;
            public bool SizesKnown;
            public double Frac { get { return Local == 0 ? 0 : (double)Matched / Local; } }
            public double SlotlessFrac { get { return Local == 0 ? 0 : (double)SlotlessMatched / Local; } }
        }

        // Best archive of the candidate, comparing relative path AND size. Null when no comparison is possible.
        public static Result Compare(List<KeyValuePair<string, long>> local, string modId)
        {
            if (local == null || local.Count == 0) return null;
            var arcs = SizedLists(modId);
            if (arcs == null || arcs.Count == 0) return null;
            Result best = null;
            foreach (var a in arcs)
            {
                if (a.Count == 0) continue;
                var exact = new Dictionary<string, long>();
                var slot = new Dictionary<string, HashSet<long>>();
                var paths = new HashSet<string>();
                foreach (var kv in a)
                {
                    exact[kv.Key] = kv.Value;
                    string sp = Slotless(kv.Key); paths.Add(sp);
                    HashSet<long> hs; if (!slot.TryGetValue(sp, out hs)) { hs = new HashSet<long>(); slot[sp] = hs; }
                    hs.Add(kv.Value);
                }
                var r = new Result { Local = local.Count, SizesKnown = a.All(kv => kv.Value >= 0) };
                foreach (var kv in local)
                {
                    long s;
                    bool sizeKnown = kv.Value > 0 && r.SizesKnown;   // v2.2.7: API file lists have no sizes -> path-only match
                    if (exact.TryGetValue(kv.Key, out s) && (!sizeKnown || s == kv.Value || s < 0)) r.Matched++;
                    HashSet<long> hs;
                    if (slot.TryGetValue(Slotless(kv.Key), out hs) && (!sizeKnown || hs.Contains(kv.Value) || hs.Contains(-1)))
                    {
                        r.SlotlessMatched++;
                        if (sizeKnown && hs.Contains(kv.Value) && !SkinCrcVerifyV2217.IsStandardTextureFile(kv.Key))
                            r.DistinctiveMatched++;
                    }
                    if (paths.Contains(Slotless(kv.Key))) r.PathMatched++;
                }
                if (best == null || r.SlotlessMatched > best.SlotlessMatched || (r.SlotlessMatched == best.SlotlessMatched && r.Matched > best.Matched)) best = r;
            }
            return best;
        }
    }
}
