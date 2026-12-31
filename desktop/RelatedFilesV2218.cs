// v2.2.18 (Eric): related installed folders detected from cached archive file lists.
// Nothing here downloads an archive or reads a remote device while the UI is rendering.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SwitchAutoUpdater
{
    public static class RelatedFilesV2218
    {
        public sealed class Upload
        {
            public string Name = "", Url = "";
            public long Size;
            public Dictionary<string, long> Files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, uint> Crcs = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public static Func<string, List<Upload>> PageHookForTest;
        public static Func<string, string, List<KeyValuePair<string, long>>> LocalHookForTest;   // folder, unused

        static readonly object gate = new object();
        static readonly Dictionary<string, Dictionary<string, long>> local = new Dictionary<string, Dictionary<string, long>>(StringComparer.OrdinalIgnoreCase);

        public static bool Meta(string p)
        {
            string f = (p ?? "").Replace('\\', '/');
            f = f.Substring(f.LastIndexOf('/') + 1).ToLowerInvariant();
            return f == "config.json" || f == "config.ini" || f == "info.toml" || f == "desktop.ini" || f == ".ds_store" || f == "thumbs.db" || f.StartsWith("._");
        }

        public static Dictionary<string, long> Set(IEnumerable<KeyValuePair<string, long>> files)
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (files == null) return d;
            foreach (var kv in files)
            {
                string n = SkinFileMatchV226.Normalize(kv.Key);
                if (n != null && !Meta(n) && !d.ContainsKey(n)) d[n] = kv.Value;
            }
            return d;
        }

        static string CachePath(string folder)
        {
            using (var sha = SHA1.Create())
            {
                byte[] b = sha.ComputeHash(Encoding.UTF8.GetBytes((folder ?? "").ToLowerInvariant()));
                var sb = new StringBuilder();
                foreach (var x in b) sb.Append(x.ToString("x2"));
                return Path.Combine(Program.BaseDir ?? ".", "scan_cache_v226", "localfiles_v2218", sb.ToString() + ".txt");
            }
        }

        public static void Remember(string folder, Dictionary<string, long> files, bool persist)
        {
            if (string.IsNullOrEmpty(folder) || files == null || files.Count == 0) return;
            lock (gate)
            {
                Dictionary<string, long> old;
                bool same = local.TryGetValue(folder, out old) && old.Count == files.Count && files.All(kv => { long v; return old.TryGetValue(kv.Key, out v) && v == kv.Value; });
                local[folder] = files;
                if (same) return;
            }
            if (!persist || Program.SelfTestRunV1422) return;
            try
            {
                string p = CachePath(folder);
                if (StorageJanitorV2218.SkipOptionalCaching) return;   // v2.2.18: low disk, skip optional caching
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllLines(p, files.Select(kv => kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + kv.Key).ToArray());
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
        }

        public static void RememberScan(ScanHintsV2200 h)
        {
            try
            {
                if (h == null || h.TreeV226 == null || string.IsNullOrEmpty(h.Folder)) return;
                Remember(h.Folder, Set(h.TreeV226.AllFiles()), true);
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
        }

        public static Dictionary<string, long> FolderFiles(string folder, string siblingDir)
        {
            var empty = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(folder)) return empty;
            if (LocalHookForTest != null)
            {
                var t = LocalHookForTest(folder, siblingDir ?? "");
                if (t != null) return Set(t);
            }
            lock (gate)
            {
                Dictionary<string, long> hit;
                if (local.TryGetValue(folder, out hit)) return hit;
            }
            try
            {
                if (!string.IsNullOrEmpty(siblingDir) && !siblingDir.StartsWith("remote:/", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(siblingDir.TrimEnd('/', '\\'));
                    if (!string.IsNullOrEmpty(parent))
                    {
                        string d = Path.Combine(parent, folder);
                        if (Directory.Exists(d))
                        {
                            var s = Set(new LocalModTreeV221(d).AllFiles());
                            Remember(folder, s, false);
                            if (s.Count > 0) return s;
                        }
                    }
                }
                var row = new ComponentRow { Component = folder, ModFolder = folder, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + folder };
                string dir = SourceRankerV2200.ResolveDir(row);
                if (!string.IsNullOrEmpty(dir))
                {
                    var s = Set(new LocalModTreeV221(dir).AllFiles());
                    Remember(folder, s, false);
                    if (s.Count > 0) return s;
                }
                string p = CachePath(folder);
                if (!Program.SelfTestRunV1422 && File.Exists(p))
                {
                    var s = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    foreach (var l in File.ReadAllLines(p))
                    {
                        int i = l.IndexOf('\t');
                        long v;
                        if (i > 0 && long.TryParse(l.Substring(0, i), out v)) s[l.Substring(i + 1)] = v;
                    }
                    lock (gate) local[folder] = s;
                    return s;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return empty;
        }

        public static Upload FromList(string name, IEnumerable<string> paths)
        {
            var u = new Upload { Name = name ?? "" };
            if (paths != null)
                foreach (var p in paths) Add(u, p, -1, false, 0);
            return u;
        }

        public static void Add(Upload u, string path, long size, bool hasCrc, uint crc)
        {
            if (u == null || string.IsNullOrEmpty(path)) return;
            string n = SkinFileMatchV226.Normalize(path);
            if (n == null || Meta(n)) return;
            long old;
            if (!u.Files.TryGetValue(n, out old) || old < 0) u.Files[n] = size;
            if (hasCrc) u.Crcs[n] = crc;
            string p = path.Replace('\\', '/').TrimStart('/');
            int slash = p.IndexOf('/');
            if (slash > 0 && p.Length > n.Length) u.Roots.Add(p.Substring(0, slash));
        }

        public static List<Upload> FromDeep(List<DeepFileMatchV2211.UploadIndex> ups)
        {
            var res = new List<Upload>();
            if (ups == null) return res;
            foreach (var d in ups)
            {
                if (d == null) continue;
                var u = new Upload { Name = d.FileName ?? "", Url = d.Url ?? "", Size = d.FileSize };
                if (d.Entries != null)
                    foreach (var e in d.Entries)
                        if (e != null) Add(u, e.Path, e.Size, e.HasCrc, e.Crc32);
                res.Add(u);
            }
            return res;
        }

        static List<Upload> Build(SkinIndexV228.ModEntry me, List<DeepFileMatchV2211.UploadIndex> deep)
        {
            var res = new List<Upload>();
            if (me != null && me.Uploads != null)
                foreach (var s in me.Uploads)
                {
                    if (s == null) continue;
                    var u = new Upload { Name = s.Name ?? "", Url = s.Url ?? "", Size = s.Size };
                    if (u.Url.Length == 0 && !string.IsNullOrEmpty(s.Id)) u.Url = "https://gamebanana.com/dl/" + s.Id;
                    if (s.Raw != null) foreach (var p in s.Raw) Add(u, p, -1, false, 0);
                    if (s.Sized != null) foreach (var kv in s.Sized) Add(u, kv.Key, kv.Value, false, 0);
                    res.Add(u);
                }
            foreach (var d in FromDeep(deep))
            {
                var hit = res.FirstOrDefault(x => (x.Url.Length > 0 && x.Url == d.Url) || (x.Name.Length > 0 && string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase)));
                if (hit == null) { res.Add(d); continue; }
                foreach (var kv in d.Files) { long old; if (!hit.Files.TryGetValue(kv.Key, out old) || old < 0) hit.Files[kv.Key] = kv.Value; }
                foreach (var kv in d.Crcs) hit.Crcs[kv.Key] = kv.Value;
                foreach (var r in d.Roots) hit.Roots.Add(r);
            }
            for (int i = 0; i < res.Count; i++) res[i] = WithHeaders(res[i], false);
            return res;
        }

        // Cached lists only.
        sealed class PageCache
        {
            public DateTime At;
            public List<Upload> Uploads;
        }
        static readonly Dictionary<string, PageCache> pageCache = new Dictionary<string, PageCache>();

        public static List<Upload> CachedPage(string id)
        {
            if (string.IsNullOrEmpty(id)) return new List<Upload>();
            try
            {
                if (PageHookForTest != null) return PageHookForTest(id) ?? new List<Upload>();
                lock (gate)
                {
                    PageCache hit;
                    if (!Program.SelfTestRunV1422 && pageCache.TryGetValue(id, out hit) && (DateTime.UtcNow - hit.At).TotalSeconds < 3)
                        return hit.Uploads;
                }
                var list = Build(SkinIndexV228.GetMod(id), DeepFileMatchV2211.CachedUploadsV2218(id));
                if (!Program.SelfTestRunV1422)
                    lock (gate)
                    {
                        if (pageCache.Count > 500) pageCache.Clear();
                        pageCache[id] = new PageCache { At = DateTime.UtcNow, Uploads = list };
                    }
                return list;
            }
            catch { return new List<Upload>(); }
        }

        // Cheap GameBanana file-list API only; never downloads the archive itself.
        public static List<Upload> PageForScan(string id)
        {
            if (string.IsNullOrEmpty(id)) return new List<Upload>();
            var cached = CachedPage(id);
            if (PageHookForTest != null || (cached.Count > 0 && cached.Any(u => u.Files.Count > 0))) return cached;
            if (Program.SelfTestRunV1422 && SourceRankerV2200.HttpHookForTest == null) return cached;
            if (DeepFileMatchV2211.BudgetExpired) return cached;
            try { return Build(SkinIndexV228.EnsureRaw(id), DeepFileMatchV2211.CachedUploadsV2218(id)); }
            catch { return cached; }
        }

        public static double Coverage(Dictionary<string, long> files, Dictionary<string, long> against)
        {
            if (files == null || against == null || files.Count == 0 || against.Count == 0) return 0;
            int n = 0;
            foreach (var kv in files)
            {
                long s;
                if (!against.TryGetValue(kv.Key, out s)) continue;
                if (kv.Value >= 0 && s >= 0 && kv.Value != s) continue;
                n++;
            }
            return (double)n / files.Count;
        }

        public static Upload BestUpload(Dictionary<string, long> files, List<Upload> page)
        {
            Upload best = null;
            double bestCov = 0;
            if (files == null || page == null) return null;
            foreach (var u in page)
            {
                double c = Coverage(files, u.Files);
                if (c <= 0) continue;
                double ratio = (double)files.Count / Math.Max(1, u.Files.Count);
                double bestRatio = best == null ? 0 : Math.Min(1.0, (double)files.Count / Math.Max(1, best.Files.Count));
                if (best == null || c > bestCov + 0.0001 || (Math.Abs(c - bestCov) < 0.0001 && Math.Min(1.0, ratio) > bestRatio))
                { best = u; bestCov = c; }
            }
            return best;
        }

        static bool IsCompanion(Dictionary<string, long> f)
        {
            return f.Count > 0 && f.Keys.All(k => k.StartsWith("effect/") || k.StartsWith("ui/") || k.StartsWith("sound/") || k.StartsWith("stream;/sound/"));
        }

        // Returns "" when unrelated, otherwise "subset" or "complement".
        // part = the smaller / add-on folder; main = another installed folder whose GameBanana page is given.
        public static string Relation(Dictionary<string, long> part, Dictionary<string, long> main, List<Upload> page)
        {
            if (part == null || main == null || page == null || part.Count == 0 || main.Count == 0 || page.Count == 0) return "";
            var union = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in page)
                foreach (var kv in u.Files)
                {
                    long old;
                    if (!union.TryGetValue(kv.Key, out old) || old < 0) union[kv.Key] = kv.Value;
                }
            if (Coverage(part, union) < 0.9 || Coverage(main, union) < 0.9) return "";

            int shared = part.Keys.Count(k => main.ContainsKey(k));
            if (shared == part.Count && shared == main.Count) return "";   // identical folders are duplicates, not parts

            if (part.Count < main.Count && Coverage(part, main) >= 0.9) return "subset";

            var pu = BestUpload(part, page);
            var mu = BestUpload(main, page);
            if (pu == null || mu == null) return "";
            double overlap = (double)shared / Math.Min(part.Count, main.Count);
            if (overlap > 0.25) return "";

            bool partCompanion = IsCompanion(part), mainCompanion = IsCompanion(main);
            if (!partCompanion && mainCompanion) return "";

            // Complementary parts: separate uploads, separate folders inside one archive, or an effects/UI/sound companion.
            if (Coverage(part, pu.Files) >= 0.9)
            {
                if (pu != mu) return "complement";
                if (IsCompanion(part) || IsCompanion(main)) return "complement";
                if (pu.Roots.Count > 1) return "complement";
            }
            return "";
        }

        public static Dictionary<string, GbModMapping> Linked()
        {
            try
            {
                var res = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
                if (AddonPartV2218.MappingsHookForTest != null)
                {
                    foreach (var kv in AddonPartV2218.MappingsHookForTest())
                        res[kv.Key] = new GbModMapping { Folder = kv.Key, ModId = kv.Value, Url = "https://gamebanana.com/mods/" + kv.Value };
                    return res;
                }
                return SourceLinkSnapshotV189.Mappings() ?? res;
            }
            catch { return new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase); }
        }

        static string PageOf(BulkLinkItemV2125 it)
        {
            if (it == null) return "";
            string k = SourceConflictsV2210.KeyOf(it);
            return k.StartsWith("gb:") ? k.Substring(3) : "";
        }

        public static string Folder(BulkLinkItemV2125 it)
        {
            if (it == null) return "";
            string f = it.Row != null ? GbLinkHelper.FolderOf(it.Row) : "";
            return !string.IsNullOrEmpty(f) ? f : (it.ModName ?? "");
        }

        public static Dictionary<string, long> ItemFiles(BulkLinkItemV2125 it)
        {
            if (it == null) return new Dictionary<string, long>();
            string f = Folder(it);
            try
            {
                if (LocalHookForTest == null && it.Row != null)
                {
                    lock (gate)
                    {
                        Dictionary<string, long> hit;
                        if (local.TryGetValue(f, out hit)) return hit;
                    }
                    string d = SourceRankerV2200.ResolveDir(it.Row);
                    if (!string.IsNullOrEmpty(d))
                    {
                        var s = Set(new LocalModTreeV221(d).AllFiles());
                        Remember(f, s, false);
                        if (s.Count > 0) return s;
                    }
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return FolderFiles(f, null);
        }

        // The page is the other (main) folder's assigned or already linked GameBanana source.
        public static string FileRelation(BulkLinkItemV2125 part, BulkLinkItemV2125 main)
        {
            try
            {
                if (part == null || main == null || part == main) return "";
                var ids = new List<string>();
                string a = PageOf(main);
                if (a.StartsWith("http")) a = "";
                if (a.Length > 0) ids.Add(a);
                GbModMapping m;
                if (Linked().TryGetValue(Folder(main), out m) && m != null && !string.IsNullOrEmpty(m.ModId) && !ids.Contains(m.ModId)) ids.Add(m.ModId);
                if (ids.Count == 0) return "";
                var pf = ItemFiles(part);
                var mf = ItemFiles(main);
                foreach (var id in ids)
                {
                    string r = Relation(pf, mf, CachedPage(id));
                    if (r.Length > 0) return r;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return "";
        }

        public static bool Related(BulkLinkItemV2125 a, BulkLinkItemV2125 b)
        {
            if (a == null || b == null || a == b) return false;
            if (AddonPartV2218.RelatedNames(a.ModName, b.ModName)) return true;
            return FileRelation(a, b).Length > 0 || FileRelation(b, a).Length > 0;
        }

        // Find the main folder whose source should be offered for this part.
        public static BulkLinkItemV2125 FindMain(BulkLinkItemV2125 it, IEnumerable<BulkLinkItemV2125> items)
        {
            if (it == null || it.Row == null) return null;
            string mine = SourceConflictsV2210.KeyOf(it);
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (items != null)
                foreach (var o in items)
                {
                    if (o == null) continue;
                    listed.Add(Folder(o));
                    if (o == it || o.Row == null || !o.HasMatch) continue;
                    bool byName = AddonPartV2218.RelatedNames(it.ModName, o.ModName)
                        && AddonPartV2218.PartOf(it.ModName).Length > 0 && AddonPartV2218.PartOf(o.ModName).Length == 0;
                    bool byFile = !byName && FileRelation(it, o).Length > 0;
                    if (!byName && !byFile) continue;
                    string b = SourceConflictsV2210.KeyOf(o);
                    if (b.Length > 0 && b != mine) return o;
                }

            // The main mod may already be linked, so it is not listed among the folders being scanned.
            try
            {
                string folder = Folder(it);
                Dictionary<string, long> pf = null;
                foreach (var kv in Linked())
                {
                    var m = kv.Value;
                    if (m == null || string.IsNullOrEmpty(m.ModId)) continue;
                    if (string.Equals(kv.Key, folder, StringComparison.OrdinalIgnoreCase) || listed.Contains(kv.Key)) continue;
                    if (mine == "gb:" + m.ModId.Trim()) continue;
                    bool named = AddonPartV2218.PartOf(folder).Length > 0 && AddonPartV2218.PartOf(kv.Key).Length == 0
                        && AddonPartV2218.RelatedNames(folder, kv.Key);
                    bool files = false;
                    if (!named)
                    {
                        var page = CachedPage(m.ModId);
                        if (page.Count == 0) continue;
                        if (pf == null) pf = ItemFiles(it);
                        files = Relation(pf, FolderFiles(kv.Key, null), page).Length > 0;
                    }
                    if (!named && !files) continue;
                    string url = string.IsNullOrEmpty(m.Url) ? "https://gamebanana.com/mods/" + m.ModId : m.Url;
                    var row = new ComponentRow { Component = kv.Key, ModFolder = kv.Key, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + kv.Key };
                    var gb = new GbSearchCandidate { ModId = m.ModId, Name = string.IsNullOrEmpty(m.Name) ? kv.Key : m.Name, ProfileUrl = url };
                    var main = new BulkLinkItemV2125 { Row = row, ModName = kv.Key, IsGameBanana = true };
                    var c = BulkLinkEngineV2125.FromGb(row, gb, 100, BulkLinkEngineV2125.Deep, "");
                    main.Candidates.Add(c);
                    BulkLinkEngineV2125.Choose(main, c);
                    return main;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return null;
        }

        public static Func<Upload, Upload> HeaderHookForTest;
        public static Func<string, uint?> LocalCrcHookForTest;
        static readonly Dictionary<string, Upload> headerCache = new Dictionary<string, Upload>(StringComparer.OrdinalIgnoreCase);

        static string Compact(string s) { return AddonPartV2218.Norm(s).Replace(" ", ""); }

        public static bool NameMatchesUpload(Upload u, string folder)
        {
            if (u == null || string.IsNullOrEmpty(folder)) return false;
            string want = Compact(folder);
            if (want.Length < 4) return false;
            string un = Compact(Path.GetFileNameWithoutExtension(u.Name ?? ""));
            if (un == want) return true;
            foreach (var r in u.Roots) if (Compact(r) == want) return true;
            string part = AddonPartV2218.PartOf(folder);
            if (part.Length == 0) return false;
            string b = Compact(AddonPartV2218.BaseOf(folder));
            if (b.Length < 3) return false;
            return (un.Contains(b) && un.Contains(Compact(part))) || u.Roots.Any(r => { string t = Compact(r); return t.Contains(b) && t.Contains(Compact(part)); });
        }

        // Prefer the upload named after this folder when several uploads contain the same paths.
        public static Upload MatchingUpload(Dictionary<string, long> files, List<Upload> page, string folder)
        {
            if (page == null) return null;
            Upload best = BestUpload(files, page);
            foreach (var u in page)
            {
                if (!NameMatchesUpload(u, folder)) continue;
                if (best == null) return u;
                if (files != null && files.Count > 0 && Coverage(files, u.Files) >= Math.Max(0.9, Coverage(files, best.Files) - 0.0001)) return u;
                if ((files == null || files.Count == 0) && u.Files.Count == 0) return u;
            }
            if (best == null) return page.FirstOrDefault(u => NameMatchesUpload(u, folder));
            return best;
        }

        public sealed class LinkedPart
        {
            public string Id = "", Folder = "", Name = "";
            public int Priority;
        }

        // Pages linked to other installed mods: the main mod by name, a matching upload name, or matching cached files.
        public static List<LinkedPart> Discover(ScanHintsV2200 h, string folder, Dictionary<string, long> files)
        {
            var res = new List<LinkedPart>();
            var maps = Linked();
            string baseName = AddonPartV2218.BaseOf(folder);
            bool addon = AddonPartV2218.PartOf(folder).Length > 0;
            foreach (var kv in maps)
            {
                var m = kv.Value;
                if (m == null || string.IsNullOrEmpty(m.ModId)) continue;
                if (string.Equals(kv.Key, folder, StringComparison.OrdinalIgnoreCase)) continue;
                int pri = 0;
                if (addon && AddonPartV2218.BaseOf(kv.Key) == baseName)
                    pri = AddonPartV2218.PartOf(kv.Key).Length == 0 ? 100 : 80;
                else if (addon && AddonPartV2218.PartOf(kv.Key).Length == 0 && AddonPartV2218.RelatedNames(folder, kv.Key))
                    pri = 40;
                var page = CachedPage(m.ModId);
                if (page.Any(u => NameMatchesUpload(u, folder))) pri = Math.Max(pri, addon ? 90 : 70);
                if (pri < 80 && files != null && files.Count > 0 && page.Count > 0)
                {
                    var u = BestUpload(files, page);
                    if (u != null && Coverage(files, u.Files) >= 0.9)
                    {
                        var mf = FolderFiles(kv.Key, h != null ? h.Dir : null);
                        if (Relation(files, mf, page).Length > 0) pri = 75;
                    }
                }
                if (pri == 0) continue;
                var lp = new LinkedPart { Id = m.ModId.Trim(), Folder = kv.Key, Name = m.Name ?? "", Priority = pri };
                var existing = res.FirstOrDefault(x => x.Id == lp.Id);
                if (existing == null) res.Add(lp);
                else if (lp.Priority > existing.Priority) { res.Remove(existing); res.Add(lp); }
            }
            return res.OrderByDescending(x => x.Priority).ToList();
        }

        // Read only the archive directory / headers of the matching upload. Never download the whole archive here.
        public static Upload WithHeaders(Upload u, bool network)
        {
            if (u == null || u.Url.Length == 0) return u;
            Upload cached = null;
            lock (gate) headerCache.TryGetValue(u.Url, out cached);
            if (cached == null && network)
            {
                try
                {
                    if (HeaderHookForTest != null) cached = HeaderHookForTest(u);
                    else if (!DeepFileMatchV2211.BudgetExpired && !Program.SelfTestRunV1422)
                    {
                        string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                        var h = new Upload { Name = u.Name, Url = u.Url, Size = u.Size };
                        if (ext == ".zip")
                        {
                            var z = DeepFileMatchV2211.ReadZipEntries(u.Url, u.Size);
                            if (z != null) foreach (var e in z) Add(h, e.Path, e.Size, e.HasCrc, e.Crc32);
                        }
                        else if (ext == ".rar" || ext == ".7z")
                        {
                            var l = ext == ".rar" ? RarHeadersV229.ListWithCrc(u.Url, u.Size) : SkinFileMatchV226.SevenZipListWithCrcV2211(u.Url, u.Size);
                            if (l != null) foreach (var e in l) Add(h, e.Name, e.Size, e.HasCrc, e.Crc32);
                        }
                        cached = h;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                if (cached != null) lock (gate) headerCache[u.Url] = cached;
            }
            if (cached == null) return u;
            var merged = new Upload { Name = u.Name, Url = u.Url, Size = u.Size };
            foreach (var kv in u.Files) merged.Files[kv.Key] = kv.Value;
            foreach (var kv in cached.Files) merged.Files[kv.Key] = kv.Value;
            foreach (var kv in u.Crcs) merged.Crcs[kv.Key] = kv.Value;
            foreach (var kv in cached.Crcs) merged.Crcs[kv.Key] = kv.Value;
            foreach (var r in u.Roots) merged.Roots.Add(r);
            foreach (var r in cached.Roots) merged.Roots.Add(r);
            return merged;
        }

        // 1 = at least one checksum matches and none differs; -1 = mismatch; 2 = every local file matches; 0 = unknown.
        public static int VerifyCrc(ScanHintsV2200 h, Dictionary<string, long> files, Upload u, System.Threading.CancellationToken ct)
        {
            if (h == null || files == null || u == null || files.Count == 0) return 0;
            try
            {
                DeepFileMatchV2211.LocalCrcReaderV2217 reader = null;
                Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (LocalCrcHookForTest == null)
                {
                    if (h.TreeV226 == null) return 0;
                    reader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, ct);
                    if (reader == null || reader.Files == null) return 0;
                    foreach (var k in reader.Files.Keys)
                    {
                        string n = SkinFileMatchV226.Normalize(k);
                        if (n != null && !paths.ContainsKey(n)) paths[n] = k;
                    }
                }
                int match = 0, checkedCount = 0;
                foreach (var f in files.OrderBy(x => x.Value))
                {
                    ct.ThrowIfCancellationRequested();
                    if (DeepFileMatchV2211.BudgetExpired || checkedCount >= 6) break;
                    uint remote;
                    if (!u.Crcs.TryGetValue(f.Key, out remote)) continue;
                    uint localCrc = 0;
                    if (LocalCrcHookForTest != null)
                    {
                        uint? t = LocalCrcHookForTest(f.Key);
                        if (!t.HasValue) continue;
                        localCrc = t.Value;
                    }
                    else
                    {
                        string rel;
                        if (!paths.TryGetValue(f.Key, out rel) || !reader.TryGetCrc(rel, out localCrc)) continue;
                    }
                    checkedCount++;
                    if (localCrc != remote) return -1;
                    match++;
                }
                if (match == 0) return 0;
                return match == files.Count ? 2 : 1;
            }
            catch (OperationCanceledException) { throw; }
            catch { return 0; }
        }

        public static string FolderRelation(BulkLinkItemV2125 it, string other, string id)
        {
            try
            {
                if (it == null || string.IsNullOrEmpty(id)) return "";
                var page = CachedPage(id);
                string dir = null;
                if (it.Row != null && !string.IsNullOrEmpty(SourceRankerV2200.ResolveDir(it.Row))) dir = SourceRankerV2200.ResolveDir(it.Row);
                var a = ItemFiles(it);
                var b = FolderFiles(other, dir);
                string r = Relation(a, b, page);
                if (r.Length == 0) r = Relation(b, a, page);
                return r;
            }
            catch { return ""; }
        }

        public static void ForgetForTest()
        {
            lock (gate) { local.Clear(); pageCache.Clear(); headerCache.Clear(); }
        }
    }
}
