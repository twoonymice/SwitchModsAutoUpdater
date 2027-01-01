
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;

namespace SwitchAutoUpdater
{
    // v2.2.6: Deep Scan content evidence -- compare the mod's files with the candidate archive's file list.
    public static class ArchiveMatchV226
    {
        public const long MaxArchiveBytes = 150L * 1024 * 1024;
        // Test hook: candidate mod id -> archive entries (relative path -> size).
        public static Func<string, List<KeyValuePair<string, long>>> ListHookForTest;
        static readonly Dictionary<string, List<KeyValuePair<string, long>>> cache = new Dictionary<string, List<KeyValuePair<string, long>>>();

        public static List<KeyValuePair<string, long>> LocalFiles(ScanHintsV2200 h)
        {
            try
            {
                if (h == null || string.IsNullOrEmpty(h.Dir)) return null;
                IModTreeV221 tree = h.TreeV226;
                return tree == null ? null : tree.AllFiles();
            }
            catch { return null; }
        }

        static List<KeyValuePair<string, long>> ArchiveList(GbModProfile p, string id)
        {
            if (ListHookForTest != null) return ListHookForTest(id);
            if (p == null || p.Files == null) return null;
            var f = p.Files.FirstOrDefault(x => (x.FileName ?? "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? p.Files.FirstOrDefault(x => ArchiveExtractV1761.IsSupportedArchive(x.FileName ?? ""));
            if (f == null || string.IsNullOrEmpty(f.DownloadUrl)) return null;
            if (f.FileSize > MaxArchiveBytes) return null;
            lock (cache) { List<KeyValuePair<string, long>> hit; if (cache.TryGetValue(id, out hit)) return hit; }
            string ext2211 = Path.GetExtension(f.FileName ?? ".zip").ToLowerInvariant(); if (ext2211.Length == 0) ext2211 = ".zip"; string tmp = Path.Combine(Path.GetTempPath(), "sua_arc226_" + Guid.NewGuid().ToString("N") + ext2211);
            List<KeyValuePair<string, long>> res = null;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(f.DownloadUrl);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 30000, 30000);
                using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                using (var r = req.GetResponse())
                using (var s = new DeepFileMatchV2211.DlBudgetStream(r.GetResponseStream()))
                using (var o = File.Create(tmp)) s.CopyTo(o);
                res = new List<KeyValuePair<string, long>>();
                var rawEnts = new List<KeyValuePair<string, long>>();
                if (ext2211 == ".zip")
                {
                    using (var z = ZipFile.OpenRead(tmp))
                        foreach (var e in z.Entries) if (!string.IsNullOrEmpty(e.Name)) rawEnts.Add(new KeyValuePair<string, long>(e.FullName.Replace('\\', '/'), e.Length));
                }
                else
                {
                    var sc = EmbeddedSharpCompressV1771.ListEntriesV226(tmp);
                    if (sc != null) foreach (var e in sc) rawEnts.Add(new KeyValuePair<string, long>(e.Key.Replace('\\', '/'), e.Value));
                }
                var names = rawEnts.Select(e => e.Key).ToList();
                string prefix = "";
                var first = names.Select(n => n.Contains("/") ? n.Split('/')[0] : "").Distinct().ToList();
                if (first.Count == 1 && first[0].Length > 0 && !new[] { "fighter", "stage", "ui", "sound", "effect", "camera", "stream;", "prebuilt;" }.Contains(first[0].ToLowerInvariant()))
                    prefix = first[0] + "/";
                for (int i = 0; i < rawEnts.Count; i++)
                {
                    string n = names[i];
                    if (prefix.Length > 0 && n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) n = n.Substring(prefix.Length);
                    res.Add(new KeyValuePair<string, long>(n.ToLowerInvariant(), rawEnts[i].Value));
                }
            }
            catch { res = null; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
            if (res != null) lock (cache) cache[id] = res;
            return res;
        }

        static string StripRoot(string p)
        {
            p = (p ?? "").Replace('\\', '/').ToLowerInvariant().TrimStart('/');
            foreach (var r in new[] { "ultimate/mods/", "ultimate/" })
                if (p.StartsWith(r)) { p = p.Substring(r.Length); int i = p.IndexOf('/'); return i < 0 ? p : p.Substring(i + 1); }
            return p;
        }

        // Returns matched/total archive files, or -1 when no comparison is possible. total = archive file count.
        public static int Compare(ScanHintsV2200 h, RankedCandidateV2200 c, out int matched, out int total)
        {
            matched = 0; total = 0;
            var local = LocalFiles(h);
            if (local == null || local.Count == 0) return -1;
            var arc = ArchiveList(c.Profile, c.Gb.ModId);
            if (arc == null || arc.Count == 0) return -1;
            var lm = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in local) lm[StripRoot(kv.Key)] = kv.Value;
            var arcSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in arc)
            {
                string n = StripRoot(kv.Key);
                if (n == "info.toml" || n.EndsWith("/info.toml")) { }
                arcSet.Add(n);
                total++;
                long ls;
                if (lm.TryGetValue(n, out ls) && (ls == kv.Value || kv.Value <= 0)) matched++;
            }
            return matched;
        }
    }
}
