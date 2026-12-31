// v2.2.1 (Eric): Quick Scan and Deep Scan read the same mod hints over Wi-Fi FTP (and other remote
// connections) as over SD/USB. The hint extractor in SourceRankerV2200 works on an IModTreeV221, which is either
// the local mod folder or a read-only remote view built from the FTP listing. Read-only: nothing is written,
// renamed or deleted on the Switch. Credentials are never logged or shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;

namespace SwitchAutoUpdater
{
    public interface IModTreeV221
    {
        string[] Dirs(string rel);
        string[] Files(string rel);
        bool Has(string rel);
        string ReadSmall(string rel);
        List<KeyValuePair<string, long>> AllFiles();   // relative path (lowercase, '/') -> size
    }

    public sealed class LocalModTreeV221 : IModTreeV221
    {
        readonly string root;
        public LocalModTreeV221(string root) { this.root = root; }
        string P(string rel) { return string.IsNullOrEmpty(rel) ? root : Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)); }
        public string[] Dirs(string rel) { string d = P(rel); try { return Directory.Exists(d) ? Directory.GetDirectories(d) : new string[0]; } catch { return new string[0]; } }
        public string[] Files(string rel) { string d = P(rel); try { return Directory.Exists(d) ? Directory.GetFiles(d) : new string[0]; } catch { return new string[0]; } }
        public bool Has(string rel) { return Directory.Exists(P(rel)); }
        public string ReadSmall(string rel)
        {
            try { string f = P(rel); var fi = new FileInfo(f); if (!fi.Exists || fi.Length > 65536) return ""; return File.ReadAllText(f); } catch { return ""; }
        }
        public List<KeyValuePair<string, long>> AllFiles()
        {
            var res = new List<KeyValuePair<string, long>>();
            Walk("", 0, res);
            return res;
        }
        void Walk(string rel, int depth, List<KeyValuePair<string, long>> res)
        {
            if (depth > 10 || res.Count > 20000) return;
            foreach (var f in Files(rel)) { try { res.Add(new KeyValuePair<string, long>((rel.Length > 0 ? rel + "/" : "") + Path.GetFileName(f).ToLowerInvariant(), new FileInfo(f).Length)); } catch { } }
            foreach (var d in Dirs(rel)) { string n = Path.GetFileName(d); Walk((rel.Length > 0 ? rel + "/" : "") + n.ToLowerInvariant(), depth + 1, res); }
        }
    }

    // Session cache of one remote mod folder: directory listings and small text files.
    public sealed class RemoteModTreeV221 : IModTreeV221
    {
        public readonly ISwitchFs Fs;
        public readonly string Base;
        readonly Dictionary<string, List<FsEntry>> lists = new Dictionary<string, List<FsEntry>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Error = "";
        public int ListCalls, ReadCalls;
        public readonly Dictionary<string, byte[]> Images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        public RemoteModTreeV221(ISwitchFs fs, string basePath) { Fs = fs; Base = (basePath ?? "").Replace('\\', '/').Trim('/'); }

        string Full(string rel) { rel = (rel ?? "").Trim('/'); return rel.Length == 0 ? Base : Base + "/" + rel; }

        public List<FsEntry> ListRel(string rel)
        {
            rel = (rel ?? "").Trim('/');
            List<FsEntry> hit;
            lock (lists) { if (lists.TryGetValue(rel, out hit)) return hit; }
            string err = "";
            List<FsEntry> res;
            var ftp = Fs as FtpFs;
            ListCalls++;
            if (ftp != null) res = ftp.ListCheckedV221(Full(rel), out err);
            else { try { res = Fs.List(Full(rel)) ?? new List<FsEntry>(); } catch (Exception ex) { res = new List<FsEntry>(); err = RemoteModScanV221.DescribeError(ex); } }
            res = res.Where(e => e != null && e.Name != "." && e.Name != "..").ToList();
            if (err.Length > 0 && RemoteModScanV221.IsConnectionError(err)) Error = err;
            lock (lists) lists[rel] = res;
            return res;
        }

        static string Parent(string rel, out string name)
        {
            rel = (rel ?? "").Trim('/');
            int i = rel.LastIndexOf('/');
            name = i < 0 ? rel : rel.Substring(i + 1);
            return i < 0 ? "" : rel.Substring(0, i);
        }

        FsEntry Find(string rel)
        {
            string name;
            string parent = Parent(rel, out name);
            if (name.Length == 0) return new FsEntry { Name = "", IsDir = true };
            return ListRel(parent).FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public string[] Dirs(string rel) { return ListRel(rel).Where(e => e.IsDir).Select(e => e.Name).ToArray(); }
        public string[] Files(string rel) { return ListRel(rel).Where(e => !e.IsDir).Select(e => e.Name).ToArray(); }
        public bool Has(string rel) { var e = Find(rel); return e != null && e.IsDir; }

        public string ReadSmall(string rel)
        {
            rel = (rel ?? "").Trim('/');
            string hit;
            lock (texts) { if (texts.TryGetValue(rel, out hit)) return hit; }
            string result = "";
            try
            {
                var e = Find(rel);
                if (e != null && !e.IsDir && e.Size <= 65536 && !RemoteModScanV221.IsBigMedia(rel))
                {
                    ReadCalls++;
                    byte[] b = Fs.ReadBytes(Full(rel), 65537);
                    if (b != null && b.Length <= 65536) result = RemoteModScanV221.DecodeText(b);
                }
            }
            catch { result = ""; }
            lock (texts) texts[rel] = result;
            return result;
        }

        public FsEntry FindV2212(string rel) { return Find((rel ?? "").Trim('/')); }

        // v2.2.12: user-requested full check. Read-only, streamed, up to the 128 MB per-file cap.
        // Does not use or replace the small in-memory image cache (which may hold a cached null).
        public bool StreamFullV2212(string rel, Action<byte[], int, int> sink, System.Threading.CancellationToken ct)
        {
            rel = (rel ?? "").Trim('/');
            ct.ThrowIfCancellationRequested();
            var e = Find(rel);
            if (e == null || e.IsDir || e.Size < 0 || e.Size > FileReadLimitV2213.StreamCapBytes(Fs)) return false;   // v2.2.13
            if (EmulatorModeV200.On) return false;
            ReadCalls++;
            var ftp = Fs as FtpFs;
            if (ftp != null) return ftp.StreamReadV2212(Full(rel), sink, ct);
            var usb = Fs as RemoteUsbFsV210;
            if (usb != null) return usb.StreamReadV2212(Full(rel), e.Size, sink, ct);
            long off = 0;
            while (off < e.Size)
            {
                ct.ThrowIfCancellationRequested();
                int want = (int)Math.Min(1024 * 1024, e.Size - off);
                byte[] b = Fs.ReadRange(Full(rel), off, want);
                if (b == null || b.Length == 0) return false;
                sink(b, 0, b.Length);
                off += b.Length;
            }
            return true;
        }

        // Downloads one in-mod image (never textures other than .bntx UI images, never audio), capped.
        public byte[] ReadImage(string rel, int cap)
        {
            rel = (rel ?? "").Trim('/');
            if (WifiLimitV2212.IsFull && !RemoteModScanV221.IsAudio(rel)) return ReadImage(rel, cap, true);
            byte[] hit;
            bool cached;
            lock (Images) { cached = Images.TryGetValue(rel, out hit); }
            // v2.2.13: a cached miss from a smaller limit is retried when the file fits the current read cap.
            if (cached && hit != null) return hit;
            if (cached)
            {
                var ce = Find(rel);
                if (ce == null || ce.IsDir || ce.Size > cap) return null;
            }
            byte[] b = null;
            try
            {
                var e = Find(rel);
                if (e != null && !e.IsDir && e.Size <= cap && !RemoteModScanV221.IsAudio(rel)) { ReadCalls++; b = Fs.ReadBytes(Full(rel), cap + 1); if (b != null && b.Length > cap) b = null; }
            }
            catch { b = null; }
            lock (Images) Images[rel] = b;
            return b;
        }

        // v2.2.12: full-check overload. Allows files above the normal Wi-Fi limit, up to 128 MB, and ignores
        // cached misses from the limited scan. CRC checks use StreamFullV2212 instead of holding the file in memory.
        public byte[] ReadImage(string rel, int cap, bool fullV2212)
        {
            rel = (rel ?? "").Trim('/');
            if (!fullV2212) return ReadImage(rel, cap);
            lock (Images)
            {
                byte[] hit;
                if (Images.TryGetValue(rel, out hit) && hit != null && hit.Length <= cap) return hit;
            }
            var e = Find(rel);
            if (e == null || e.IsDir || e.Size < 0 || e.Size > cap || e.Size > FileReadLimitV2213.StreamCapBytes(Fs)) return null;
            using (var ms = new MemoryStream())
            {
                var ct = WifiLimitV2212.Full != null ? WifiLimitV2212.Full.Ct : System.Threading.CancellationToken.None;
                try
                {
                    bool ok = StreamFullV2212(rel, (b, o, n) =>
                    {
                        if (ms.Length + n > cap) throw new IOException("File is larger than the read limit.");
                        ms.Write(b, o, n);
                    }, ct);
                    return ok && ms.Length == e.Size ? ms.ToArray() : null;
                }
                catch (OperationCanceledException) { throw; }
                catch { ct.ThrowIfCancellationRequested(); return null; }
            }
        }

        public List<KeyValuePair<string, long>> AllFiles()
        {
            var res = new List<KeyValuePair<string, long>>();
            WalkAll("", 0, res, new int[1]);
            return res;
        }
        void WalkAll(string rel, int depth, List<KeyValuePair<string, long>> res, int[] dirs)
        {
            if (depth > 10 || dirs[0] > 1500) return;
            dirs[0]++;
            foreach (var e in ListRel(rel))
            {
                string p = (rel.Length > 0 ? rel + "/" : "") + (e.Name ?? "").ToLowerInvariant();
                if (e.IsDir) WalkAll(p, depth + 1, res, dirs);
                else res.Add(new KeyValuePair<string, long>(p, e.Size));
            }
        }
    }

    public static class RemoteModScanV221
    {
        public static ISwitchFs FsOverrideForTest = null;
        public static string LastError = "";
        static readonly ConditionalWeakTable<ISwitchFs, Dictionary<string, RemoteModTreeV221>> cache = new ConditionalWeakTable<ISwitchFs, Dictionary<string, RemoteModTreeV221>>();

        public static void ClearCache()
        {
            LastError = "";
        }

        public static string DescribeError(Exception ex)
        {
            var w = ex as WebException;
            if (w != null)
            {
                if (w.Status == WebExceptionStatus.Timeout) return "The Wi-Fi FTP connection timed out.";
                if (w.Status == WebExceptionStatus.ConnectFailure || w.Status == WebExceptionStatus.NameResolutionFailure) return "The Switch could not be reached over Wi-Fi FTP.";
                var fr = w.Response as FtpWebResponse;
                if (fr != null)
                {
                    if (fr.StatusCode == FtpStatusCode.NotLoggedIn) return "The Wi-Fi FTP login was refused.";
                    if (fr.StatusCode == FtpStatusCode.ActionNotTakenFileUnavailable) return "missing";
                }
            }
            return "Wi-Fi FTP read failed (" + ex.GetType().Name + ").";
        }

        public static bool IsConnectionError(string err) { return err != null && err.Length > 0 && err != "missing"; }

        static readonly string[] AudioExt = { ".nus3audio", ".nus3bank", ".bfstm", ".bwav", ".lopus", ".idsp", ".wav", ".mp3", ".ogg", ".bnk" };
        public static bool IsAudio(string rel)
        {
            string l = (rel ?? "").ToLowerInvariant();
            return AudioExt.Any(x => l.EndsWith(x, StringComparison.Ordinal));
        }
        public static bool IsBigMedia(string rel)
        {
            string l = (rel ?? "").ToLowerInvariant();
            return IsAudio(l) || l.EndsWith(".nutexb", StringComparison.Ordinal) || l.EndsWith(".bntx", StringComparison.Ordinal);
        }

        public static string DecodeText(byte[] b)
        {
            if (b == null || b.Length == 0) return "";
            using (var ms = new MemoryStream(b))
            using (var sr = new StreamReader(ms, Encoding.UTF8, true)) return sr.ReadToEnd();
        }

        // The remote source to read mods from, or null when mods are on a local SD/USB drive or emulator folder.
        public static ISwitchFs RemoteSource(ISwitchFs preferred)
        {
            if (FsOverrideForTest != null) return FsOverrideForTest is LocalSdFs ? null : FsOverrideForTest;
            if (preferred != null) return preferred is LocalSdFs ? null : preferred;
            try
            {
                var c = SwitchScanner.CachedSourceV221;
                if (c != null && !(c is LocalSdFs)) return c;
            }
            catch { }
            return null;
        }

        public static List<string> CandidatePaths(ComponentRow row)
        {
            var tries = new List<string>();
            string rel = (row.SwitchPath ?? "").Split(',')[0].Trim().Trim('/', '\\').Replace('\\', '/');
            if (rel.Length > 0) tries.Add(rel);
            string folder = row.ModFolder ?? "";
            if (folder.Length > 0) foreach (var sub in new[] { "ultimate/mods/", "ultimate/disabled_mods/" }) if (!tries.Contains(sub + folder)) tries.Add(sub + folder);
            return tries;
        }

        static bool DirExists(ISwitchFs fs, string rel, out string error)
        {
            error = "";
            rel = rel.Trim('/');
            int slash = rel.LastIndexOf('/');
            string parent = slash < 0 ? "" : rel.Substring(0, slash);
            string name = slash < 0 ? rel : rel.Substring(slash + 1);
            List<FsEntry> l;
            var ftp = fs as FtpFs;
            if (ftp != null) l = ftp.ListCheckedV221(parent, out error);
            else { try { l = fs.List(parent) ?? new List<FsEntry>(); } catch (Exception ex) { l = new List<FsEntry>(); error = DescribeError(ex); } }
            return l.Any(e => e != null && e.IsDir && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // Opens (or reuses) the cached remote view of the row's mod folder. Null when not found or not remote.
        public static RemoteModTreeV221 OpenFor(ComponentRow row, ISwitchFs preferred)
        {
            try
            {
                if (row == null || EmulatorModeV200.On) return null;
                LastError = "";
                var fs = RemoteSource(preferred);
                if (fs == null) return null;
                Dictionary<string, RemoteModTreeV221> perFs;
                lock (cache)
                {
                    if (!cache.TryGetValue(fs, out perFs)) { perFs = new Dictionary<string, RemoteModTreeV221>(StringComparer.OrdinalIgnoreCase); cache.Add(fs, perFs); }
                }
                string rowKey = "row|" + (row.SwitchPath ?? "") + "|" + (row.ModFolder ?? "");
                lock (perFs) { RemoteModTreeV221 known; if (perFs.TryGetValue(rowKey, out known)) return known; }
                foreach (var t in CandidatePaths(row))
                {
                    string err;
                    bool exists = DirExists(fs, t, out err);
                    if (IsConnectionError(err)) { LastError = err; return null; }
                    if (!exists) continue;
                    RemoteModTreeV221 tree;
                    lock (perFs)
                    {
                        if (!perFs.TryGetValue(t, out tree)) { tree = new RemoteModTreeV221(fs, t); perFs[t] = tree; }
                        perFs[rowKey] = tree;
                    }
                    tree.ListRel("");
                    tree.AllFiles();   // full recursive listing once per mod, cached for the session
                    if (tree.Error.Length > 0) LastError = tree.Error;
                    return tree;
                }
                return null;
            }
            catch (Exception ex) { LastError = DescribeError(ex); return null; }
        }
    }
}
