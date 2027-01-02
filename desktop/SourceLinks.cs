// v1.4.8: source linking for bundled / custom mods.
//  - Catalog bundle metadata (bundle_id / bundle_name / bundle_member / bundle_asset / bundle_companions) in sources_catalog.json.
//  - User links / overrides in custom_sources.json next to updater_config.json (never written into sources_catalog.json,
//    so catalog updates and the share zip never carry or wipe user links).
//  - Bundle-aware staging: "Update this mod only" extracts just the member file; "Update whole bundle" extracts every
//    installed member of the same bundle from the same release.
// Never reads or writes the Switch by itself; staging only writes into a local staging folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // Catalog-level bundle metadata for one component.
    public class BundleMeta
    {
        public string Id = "", BundleId = "", BundleName = "", Member = "", Asset = "";
        public List<string> Companions = new List<string>();   // extra archive files that belong to this member (e.g. ozone exefs/main.npdm)
        public List<string> Suggested = new List<string>();    // "owner/repo|Label|note"
        public string Note = "";
    }

    // One user link from custom_sources.json.
    public class CustomSource
    {
        public string Id = "", Repo = "", Mode = "single", BundleId = "", MemberFile = "", Note = "", Tag = "";
        public UploadLinkV2218 Upload = null;   // v2.2.18 optional GameBanana upload
    }

    // Effective source of a row after applying precedence: custom_sources.json > sources_catalog.json.
    public class EffectiveSource
    {
        public string Id = "", Repo = "", Mode = "single", BundleId = "", BundleName = "", Member = "", Asset = "", Tag = "", DirectUrl = "";
        public List<string> Companions = new List<string>();
        public bool FromCustom = false, Unlinked = false, Managed = false;
        public bool IsBundle { get { return BundleId.Length > 0; } }
        public bool IsDirect { get { return DirectUrl.Length > 0; } }
    }

    public class SourceSuggestion
    {
        public string Repo = "", Label = "", Note = "", Mode = "single", BundleId = "", MemberFile = "";
        public override string ToString() { return Label; }
    }

    public class NormalizedLink
    {
        public bool Ok = false;
        public string Repo = "", Tag = "", DirectUrl = "", Error = "", Display = "";
    }

    public static class SourceLinks
    {
        public static string CustomPathOverride = null;   // tests
        public static Func<string, string[]> LatestHookForTest = null;          // repo -> [tag]
        public static Func<string, string, List<string>> AssetUrlsHookForTest = null;   // repo, tag -> asset urls
        public static Func<string, string, bool> DownloadHookForTest = null;           // url, dest -> ok
        static readonly object Gate = new object();
        static Dictionary<string, BundleMeta> metaCache;
        static string metaCacheKey = "";

        public static string CustomPath { get { return CustomPathOverride ?? Path.Combine(Program.BaseDir ?? ".", "custom_sources.json"); } }

        // ---------------- catalog bundle metadata ----------------
        public static Dictionary<string, BundleMeta> CatalogMeta()
        {
            string path = Catalog.Path_;
            string stamp = "";
            try { if (File.Exists(path)) stamp = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + new FileInfo(path).Length; } catch { }
            lock (Gate)
            {
                if (metaCache != null && stamp == metaCacheKey) return metaCache;
                var d = new Dictionary<string, BundleMeta>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(path))
                        foreach (var o in JsonLite.Objects(File.ReadAllText(path), "components"))
                        {
                            var m = new BundleMeta { Id = JsonLite.Str(o, "id") };
                            m.BundleId = JsonLite.Str(o, "bundle_id");
                            m.BundleName = JsonLite.Str(o, "bundle_name");
                            m.Member = JsonLite.Str(o, "bundle_member");
                            m.Asset = JsonLite.Str(o, "bundle_asset");
                            m.Companions = JsonLite.Arr(o, "bundle_companions");
                            m.Suggested = JsonLite.Arr(o, "suggested_sources");
                            m.Note = JsonLite.Str(o, "source_note");
                            if (m.Id.Length > 0) d[m.Id] = m;
                        }
                }
                catch { }
                metaCache = d; metaCacheKey = stamp;
                return d;
            }
        }

        // ---------------- custom_sources.json ----------------
        public static Dictionary<string, CustomSource> LoadCustom()
        {
            var d = new Dictionary<string, CustomSource>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(CustomPath)) return d;
                string json = File.ReadAllText(CustomPath);
                // Top-level object members: "id": { ... }
                int i = json.IndexOf('{');
                if (i < 0) return d;
                string body = json.Substring(i);
                foreach (var kv in JsonLite.Members(body))
                {
                    if (!kv.Value.TrimStart().StartsWith("{")) continue;
                    var c = new CustomSource { Id = kv.Key };
                    c.Repo = JsonLite.Str(kv.Value, "repo");
                    c.Mode = JsonLite.Str(kv.Value, "mode"); if (c.Mode != "bundle") c.Mode = "single";
                    c.BundleId = JsonLite.Str(kv.Value, "bundle_id");
                    c.MemberFile = JsonLite.Str(kv.Value, "member_file");
                    c.Note = JsonLite.Str(kv.Value, "note");
                    c.Tag = JsonLite.Str(kv.Value, "tag");
                    c.Upload = UploadLinkV2218.ReadJson(kv.Value);
                    if (c.Repo.Length > 0) d[c.Id] = c;
                }
            }
            catch { }
            return d;
        }

        static void SaveCustom(Dictionary<string, CustomSource> d)
        {
            var sb = new StringBuilder();
            sb.Append("{\r\n  \"_comment\": \"Switch Mods Auto-Updater user source links (v1.4.8). Keyed by catalog id. repo = owner/repo or a direct https URL; mode = single | bundle.\",\r\n");
            var keys = d.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                var c = d[keys[i]];
                sb.Append("  \"" + JsonLite.Esc(keys[i]) + "\": { \"repo\": \"" + JsonLite.Esc(c.Repo) + "\", \"mode\": \"" + JsonLite.Esc(c.Mode) + "\", \"bundle_id\": \"" + JsonLite.Esc(c.BundleId) +
                          "\", \"member_file\": \"" + JsonLite.Esc(c.MemberFile) + "\", \"note\": \"" + JsonLite.Esc(c.Note) + "\"");
                if (c.Tag.Length > 0) sb.Append(", \"tag\": \"" + JsonLite.Esc(c.Tag) + "\"");
                sb.Append(UploadLinkV2218.Json("", c.Upload));
                sb.Append(" }" + (i < keys.Count - 1 ? "," : "") + "\r\n");
            }
            sb.Append("}\r\n");
            lock (Gate)
            {
                string tmp = CustomPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(CustomPath)) File.Replace(tmp, CustomPath, null); else File.Move(tmp, CustomPath);
            }
            SourceLinkSnapshotV189.Invalidate();
        }

        public static void SetCustom(string id, CustomSource c)
        {
            if (string.IsNullOrEmpty(id) || c == null) return;
            var d = LoadCustom();
            c.Id = id;
            d[id] = c;
            SaveCustom(d);
        }

        public static bool ResetCustom(string id)
        {
            var d = LoadCustom();
            if (!d.Remove(id ?? "")) return false;
            SaveCustom(d);
            return true;
        }

        public static bool HasCustom(string id) { return !string.IsNullOrEmpty(id) && SourceLinkSnapshotV189.Custom().ContainsKey(id); }

        // ---------------- link normalization ----------------
        // Accepts owner/repo, https://github.com/owner/repo(.git), a releases / tag / download URL, or a direct https archive/file URL.

        // v2.2.31
        public static string MapListingPageV2231(Uri u)
        {
            if (u == null) return null;
            string host = (u.Host ?? "").ToLowerInvariant();
            string path = (u.AbsolutePath ?? "").TrimEnd('/').ToLowerInvariant();
            if ((host == "www.ppsspp.org" || host == "ppsspp.org") && path == "/legacybuilds")
                return "https://www.ppsspp.org/files/Switch/Release_PPSSPP_Standalone_11.09.2024.7z";
            return null;
        }

        public static bool LooksLikeWebPageV2231(Uri u)
        {
            if (u == null) return false;
            string path = u.AbsolutePath ?? "";
            string low = path.ToLowerInvariant();
            // v2.2.32: some hosts use explicit download endpoints (download.php?id=..., /download/).
            // The downloaded content is still checked, so an HTML response is never treated as an update.
            string leaf = low.TrimEnd('/');
            leaf = leaf.Substring(leaf.LastIndexOf('/') + 1);
            bool endpoint = leaf == "download" || leaf == "dl";
            if (low.EndsWith("/") && path.Length > 1 && endpoint) return false;
            if ((leaf == "download.php" || leaf == "dl.php" || leaf == "getfile.php" || leaf == "file.php" || leaf == "get.php") && !string.IsNullOrEmpty(u.Query) && u.Query.Length > 1) return false;
            if (path.EndsWith("/") || path.Length == 0) return true;
            return low.EndsWith(".html") || low.EndsWith(".htm") || low.EndsWith(".php");
        }

        public static bool IsHtmlBytesV2232(byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            int n = Math.Min(data.Length, 1024);
            string s = Encoding.UTF8.GetString(data, 0, n).TrimStart((char)0xFEFF, ' ', (char)9, (char)13, (char)10).ToLowerInvariant();
            return s.StartsWith("<!doctype html") || s.StartsWith("<html") || s.StartsWith("<head") || s.StartsWith("<body");
        }

        static bool IsHtmlFileV2232(string path)
        {
            try
            {
                using (var f = File.OpenRead(path))
                {
                    var b = new byte[1024];
                    int n = f.Read(b, 0, b.Length);
                    if (n < b.Length) Array.Resize(ref b, n);
                    return IsHtmlBytesV2232(b);
                }
            }
            catch { return false; }
        }

        public static NormalizedLink Normalize(string input)
        {
            var n = new NormalizedLink();
            string raw = (input ?? "").Trim().Trim('<', '>', '"', '\'');
            if (raw.Length == 0) { n.Error = "Enter a GitHub repo (owner/repo) or a link."; return n; }
            if (raw.IndexOf("sn0w", StringComparison.OrdinalIgnoreCase) >= 0 && raw.IndexOf("deluxe", StringComparison.OrdinalIgnoreCase) >= 0)
            { n.Error = "This looks like the SN0W fork of SSBU Online Deluxe. Use the official upstream saad-script/ssbu-online-deluxe instead."; return n; }
            var bare = Regex.Match(raw, @"^([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(?:\.git)?/?$");
            if (bare.Success && !raw.Contains(":"))
            {
                n.Ok = true; n.Repo = bare.Groups[1].Value + "/" + bare.Groups[2].Value; n.Display = n.Repo; return n;
            }
            string url = Regex.IsMatch(raw, @"^https?://", RegexOptions.IgnoreCase) ? raw : "https://" + raw;
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) { n.Error = "Not a valid repo name or link: " + raw; return n; }
            string host = u.Host.ToLowerInvariant();
            if (host == "github.com" || host == "www.github.com")
            {
                var g = GitHubLinkEngine.ParseGitHubUrl(u.AbsoluteUri);
                if (g.Owner.Length == 0 || g.Repo.Length == 0) { n.Error = "That GitHub link does not point to a repository or release."; return n; }
                n.Ok = true; n.Repo = g.Owner + "/" + g.Repo; n.Display = n.Repo;
                if (g.Kind == GitHubLinkKind.TaggedRelease || g.Kind == GitHubLinkKind.DirectAsset) { n.Tag = g.Tag ?? ""; if (n.Tag.Length > 0) n.Display += " @ " + n.Tag; }
                return n;
            }
            if (host == "api.github.com")
            {
                var m = Regex.Match(u.AbsolutePath, @"^/repos/([^/]+)/([^/]+)");
                if (m.Success) { n.Ok = true; n.Repo = m.Groups[1].Value + "/" + m.Groups[2].Value; n.Display = n.Repo; return n; }
            }
            if (u.Scheme != "https") { n.Error = "Direct links must use https."; return n; }
            // v2.2.31: a web page is not a downloadable release. Map the official PPSSPP legacy builds page
            // to the newest Switch standalone archive; refuse other HTML pages so Apply cannot save a page as a download.
            string mapped = MapListingPageV2231(u);
            if (mapped != null) u = new Uri(mapped);
            else if (LooksLikeWebPageV2231(u))
            {
                n.Error = "That link is a web page, not a downloadable release file. Use a direct archive link or a GitHub repo.";
                return n;
            }
            n.Ok = true; n.DirectUrl = u.AbsoluteUri; n.Repo = u.AbsoluteUri; n.Display = u.AbsoluteUri;
            return n;
        }

        // ---------------- effective source ----------------
        public static string RowKey(ComponentRow r)
        {
            if (r == null) return "";
            if (!string.IsNullOrEmpty(r.CatalogId)) return r.CatalogId;
            return "name:" + ReleaseChecker.Norm(r.Component ?? "");
        }

        public static EffectiveSource Resolve(string id, string catalogRepo)
        {
            var e = new EffectiveSource { Id = id ?? "", Repo = catalogRepo ?? "" };
            BundleMeta m;
            if (SourceLinkSnapshotV189.Meta().TryGetValue(id ?? "", out m))
            {
                e.BundleId = m.BundleId; e.BundleName = m.BundleName; e.Member = m.Member; e.Asset = m.Asset; e.Companions = new List<string>(m.Companions);
                e.Managed = m.BundleId.Length > 0 || m.Member.Length > 0;
            }
            CustomSource c;
            if (!string.IsNullOrEmpty(id) && SourceLinkSnapshotV189.Custom().TryGetValue(id, out c))
            {
                e.FromCustom = true; e.Managed = true;
                e.Repo = c.Repo; e.Mode = c.Mode; e.Tag = c.Tag;
                e.Member = c.MemberFile;
                e.BundleId = c.Mode == "bundle" ? (c.BundleId.Length > 0 ? c.BundleId : "custom:" + c.Repo.ToLowerInvariant()) : "";
                e.BundleName = c.Mode == "bundle" ? (c.BundleId.Length > 0 ? c.BundleId : c.Repo) : "";
                e.Asset = ""; e.Companions = new List<string>();
                if (Regex.IsMatch(c.Repo, @"^https?://", RegexOptions.IgnoreCase)) e.DirectUrl = c.Repo;
            }
            e.Unlinked = e.Repo.Length == 0;
            return e;
        }

        public static EffectiveSource ResolveRow(ComponentRow r)
        {
            if (r == null) return new EffectiveSource { Unlinked = true };
            string id = r.CatalogId ?? "";
            string catRepo = r.Repo ?? "";
            if (id.Length > 0)
            {
                try { string cr189 = SourceLinkSnapshotV189.CatalogRepo(id); if (cr189 != null) catRepo = cr189; } catch { }   // v1.8.9: cached snapshot
            }
            var e = Resolve(id.Length > 0 ? id : RowKey(r), catRepo);
            if (!e.FromCustom && id.Length == 0) { e.Repo = r.Repo ?? ""; e.Unlinked = e.Repo.Length == 0; }
            return e;
        }

        // v1.4.8: before rows are built, apply user links to detected components so the normal GitHub comparison uses them.
        public static void ApplyOverridesToScan(ScanResult scan)
        {
            if (scan == null) return;
            Dictionary<string, CustomSource> custom = null;
            foreach (var c in scan.Components)
            {
                if (c == null || c.Entry == null || c.IsCosmeticMod) continue;
                if (custom == null) custom = LoadCustom();
                CustomSource cs;
                if (custom.TryGetValue(c.Entry.Id, out cs))
                {
                    c.Repo = Regex.IsMatch(cs.Repo, @"^https?://", RegexOptions.IgnoreCase) ? "direct" : cs.Repo;
                }
            }
        }

        // ---------------- suggestions ----------------
        public static List<SourceSuggestion> Suggestions(string id, string name)
        {
            var list = new List<SourceSuggestion>();
            BundleMeta m;
            if (SourceLinkSnapshotV189.Meta().TryGetValue(id ?? "", out m))
            {
                foreach (var s in m.Suggested)
                {
                    var p = s.Split('|');
                    if (p.Length == 0 || p[0].Trim().Length == 0) continue;
                    var sug = new SourceSuggestion { Repo = p[0].Trim(), Label = p.Length > 1 ? p[1].Trim() : p[0].Trim(), Note = p.Length > 2 ? p[2].Trim() : "" };
                    sug.Mode = p.Length > 3 && p[3].Trim() == "bundle" ? "bundle" : "single";
                    sug.BundleId = p.Length > 4 ? p[4].Trim() : "";
                    sug.MemberFile = p.Length > 5 ? p[5].Trim() : "";
                    list.Add(sug);
                }
            }
            return list;
        }

        public static string SourceNote(string id)
        {
            BundleMeta m;
            return CatalogMeta().TryGetValue(id ?? "", out m) ? m.Note : "";
        }

        // ---------------- detected filenames ----------------
        public static List<string> DetectedFiles(ComponentRow r)
        {
            var files = new List<string>();
            if (r == null) return files;
            foreach (var part in (r.SwitchPath ?? "").Split(','))
            {
                string p = part.Trim();
                int par = p.IndexOf(" (", StringComparison.Ordinal);
                if (par > 0) p = p.Substring(0, par);
                if (p.Length == 0) continue;
                string f = p.Substring(p.LastIndexOf('/') + 1);
                if (f.Contains(".") && !files.Contains(f, StringComparer.OrdinalIgnoreCase)) files.Add(f);
            }
            if (files.Count == 0 && !string.IsNullOrEmpty(r.CatalogId))
            {
                try
                {
                    var ce = Catalog.Load().FirstOrDefault(x => x.Id.Equals(r.CatalogId, StringComparison.OrdinalIgnoreCase));
                    if (ce != null)
                    {
                        foreach (var f in ce.Files) files.Add(f);
                        if (files.Count == 0) foreach (var p in ce.Paths) files.Add(p.Substring(p.LastIndexOf('/') + 1));
                    }
                }
                catch { }
            }
            return files;
        }

        public static string DefaultMember(ComponentRow r)
        {
            var e = ResolveRow(r);
            if (e.Member.Length > 0) return e.Member;
            var f = DetectedFiles(r);
            return f.Count > 0 ? f[0] : "";
        }

        // ---------------- release access ----------------
        public static string LatestTag(EffectiveSource e)
        {
            if (e == null || e.Repo.Length == 0) return "";
            if (e.Tag.Length > 0) return e.Tag;   // pinned tag from a release link
            if (e.IsDirect)
            {
                var m = Regex.Match(e.DirectUrl, @"/releases/download/([^/]+)/");
                return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : "linked file";
            }
            if (LatestHookForTest != null) { var h = LatestHookForTest(e.Repo); return h != null && h.Length > 0 ? h[0] : ""; }
            string t = OfflineBundle.LatestTag(e.Repo);
            if (t.Length == 0) t = ReleaseChecker.Latest(e.Repo)[0];
            return t ?? "";
        }

        static List<string> AssetUrls(string repo, string tag)
        {
            if (AssetUrlsHookForTest != null) return AssetUrlsHookForTest(repo, tag) ?? new List<string>();
            return OfflineBundle.AssetUrls(repo, tag);
        }

        static bool Download(string url, string dest)
        {
            if (DownloadHookForTest != null) return DownloadHookForTest(url, dest);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.AllowAutoRedirect = true; req.Timeout = 30000; req.ReadWriteTimeout = 180000;
                using (var r = req.GetResponse())
                using (var s = r.GetResponseStream())
                using (var f = File.Create(dest)) s.CopyTo(f);
                return true;
            }
            catch { return false; }
        }

        static string AssetName(string url) { return OfflineBundle.AssetName(url); }

        // Picks the release asset that carries this component: preferred bundle_asset, else a bare binary named like the member,
        // else sdout.zip, else the best zip.
        public static string ChooseAsset(EffectiveSource e, List<string> assets, string category)
        {
            if (assets == null || assets.Count == 0) return null;
            if (e.Asset.Length > 0)
            {
                var pa = assets.FirstOrDefault(a => AssetName(a).Equals(e.Asset, StringComparison.OrdinalIgnoreCase));
                if (pa != null) return pa;
            }
            if (e.Member.Length > 0)
            {
                var bare = assets.FirstOrDefault(a => AssetName(a).Equals(e.Member, StringComparison.OrdinalIgnoreCase));
                if (bare != null) return bare;
            }
            var zips = assets.Where(a => { string n = AssetName(a).ToLowerInvariant(); return n.EndsWith(".zip") && !n.Contains("source") && n != "lang.zip"; }).ToList();
            var sd = zips.FirstOrDefault(a => AssetName(a).Equals("sdout.zip", StringComparison.OrdinalIgnoreCase));
            if (sd != null) return sd;
            if (zips.Count > 0) return zips[0];
            var arcs = assets.Where(a => { string n = AssetName(a).ToLowerInvariant(); return (n.EndsWith(".7z") || n.EndsWith(".rar")) && !n.Contains("source"); }).ToList();
            if (arcs.Count > 0) return arcs[0];
            var bins = assets.Where(a => { string n = AssetName(a).ToLowerInvariant(); return n.EndsWith(".nro") || n.EndsWith(".ovl") || n.EndsWith(".nsp"); }).ToList();
            return bins.Count > 0 ? bins[0] : null;
        }

        // Downloads the release asset for the source into workDir. Returns local path ("" on failure).
        // v1.4.8: per-push cache so a bundle archive is downloaded once and reused for every member of that bundle.
        public static Dictionary<string, string> ReleaseCache = null;   // key -> local file (set by PushEngine for one push run)
        public static int ReleaseDownloads = 0;

        static string CacheKey(EffectiveSource e) { return (e.IsDirect ? e.DirectUrl : e.Repo.ToLowerInvariant()) + "|" + e.Tag + "|" + e.Asset; }

        public static string DownloadRelease(EffectiveSource e, string category, string workDir, out string tag, out string detail)
        {
            tag = ""; detail = "";
            Directory.CreateDirectory(workDir);
            string ck = CacheKey(e);
            if (ReleaseCache != null && ReleaseCache.ContainsKey(ck) && File.Exists(ReleaseCache[ck]))
            {
                tag = LatestTag(e);
                return ReleaseCache[ck];
            }
            string got = DownloadReleaseUncached(e, category, workDir, out tag, out detail);
            if (got.Length > 0 && ReleaseCache != null) ReleaseCache[ck] = got;
            return got;
        }

        static string DownloadReleaseUncached(EffectiveSource e, string category, string workDir, out string tag, out string detail)
        {
            tag = ""; detail = "";
            ReleaseDownloads++;
            if (e.IsDirect)
            {
                tag = LatestTag(e);
                string directV2232 = e.DirectUrl;
                Uri parsedV2232;
                if (Uri.TryCreate(e.DirectUrl, UriKind.Absolute, out parsedV2232))
                {
                    string mappedV2232 = MapListingPageV2231(parsedV2232);
                    if (mappedV2232 != null) directV2232 = mappedV2232;
                }
                string fn = directV2232.Substring(directV2232.LastIndexOf('/') + 1);
                int q = fn.IndexOf('?'); if (q >= 0) fn = fn.Substring(0, q);
                if (fn.Length == 0) fn = "download.bin";
                string local = Path.Combine(workDir, "direct_" + Regex.Replace(fn, "[^A-Za-z0-9._-]", "_"));
                if (!Download(directV2232, local)) { detail = "Download failed: " + e.DirectUrl; return ""; }
                if (IsHtmlFileV2232(local))
                {
                    try { File.Delete(local); } catch { }
                    detail = "The linked source returned a web page instead of a downloadable file: " + e.DirectUrl;
                    return "";
                }
                return local;
            }
            tag = LatestTag(e);
            if (tag.Length == 0) { detail = "Could not find the latest release of " + e.Repo + "."; return ""; }
            var assets = AssetUrls(e.Repo, tag);
            string chosen = ChooseAsset(e, assets, category);
            if (chosen == null) { detail = "No downloadable release file on " + e.Repo + " " + tag + "."; return ""; }
            string dst = Path.Combine(workDir, Guid.NewGuid().ToString("N") + "_" + Regex.Replace(AssetName(chosen), "[^A-Za-z0-9._-]", "_"));
            if (!Download(chosen, dst)) { detail = "Download failed: " + chosen; return ""; }
            return dst;
        }

        // ---------------- archive inspection / extraction ----------------
        static readonly string[] SdRoots = { "atmosphere", "bootloader", "switch", "config", "sept", "warmboot_mariko", "emuMMC", "ultimate" };

        class ArcEntry { public string Rel; public string Full; public ZipArchiveEntry Entry; }

        static List<ArcEntry> Entries(ZipArchive z)
        {
            var list = z.Entries.Where(x => !string.IsNullOrEmpty(x.Name)).Select(x => new ArcEntry { Full = x.FullName.Replace('\\', '/'), Entry = x }).ToList();
            var names = list.Select(x => x.Full).ToList();
            string prefix = "";
            var first = names.Select(n => n.Contains("/") ? n.Split('/')[0] : "").Distinct().ToList();
            if (first.Count == 1 && first[0].Length > 0 && !SdRoots.Contains(first[0], StringComparer.OrdinalIgnoreCase) && !first[0].Equals("exefs", StringComparison.OrdinalIgnoreCase) && names.All(n => n.Contains("/")))
                prefix = first[0] + "/";
            foreach (var a in list) a.Rel = prefix.Length > 0 && a.Full.StartsWith(prefix) ? a.Full.Substring(prefix.Length) : a.Full;
            return list;
        }

        static bool IsZip(string path)
        {
            try { using (var f = File.OpenRead(path)) return f.Length > 4 && f.ReadByte() == 'P' && f.ReadByte() == 'K'; } catch { return false; }
        }

        // Lists file names inside a downloaded release file (bare binary -> its own name).
        public static List<string> ListReleaseFiles(string local, string downloadName)
        {
            var res = new List<string>();
            if (!IsZip(local) && ArchiveExtractV1761.IsSupportedArchive(local))
            {
                // v1.7.70: .rar/.7z release files list via the shared extractor.
                string tmp = Path.Combine(Path.GetTempPath(), "sua_srclist_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string err;
                    if (ArchiveExtractV1761.TryExtract(local, tmp, out err))
                        foreach (string f in Directory.GetFiles(tmp, "*", SearchOption.AllDirectories)) res.Add(Path.GetFileName(f));
                    else if (ArchiveExtractV1761.DetectFormat(local) == "7z")
                    {
                        List<string> listed; string listErr;
                        string listDir = Path.Combine(Path.GetTempPath(), "sua_srclist7_" + Guid.NewGuid().ToString("N"));
                        try
                        {
                            if (EmbeddedSharpCompressV1771.TryExtract7zSelectedV2232(local, listDir, null, out listed, out listErr))
                                foreach (string f in listed) res.Add(f.Substring(f.LastIndexOf('/') + 1));
                        }
                        finally { try { Directory.Delete(listDir, true); } catch { } }
                    }
                }
                catch { }
                finally { try { Directory.Delete(tmp, true); } catch { } }
                if (res.Count > 0) return res;
            }
            if (!IsZip(local)) { res.Add(downloadName ?? Path.GetFileName(local)); return res; }
            using (var z = ZipFile.OpenRead(local)) foreach (var a in Entries(z)) res.Add(a.Entry.Name);
            return res;
        }

        static string FallbackDest(string category, string file, string switchPath)
        {
            string sp = (switchPath ?? "").Split(',')[0].Trim();
            int par = sp.IndexOf(" (", StringComparison.Ordinal); if (par > 0) sp = sp.Substring(0, par);
            if (sp.Contains("/"))
            {
                string dir = sp.Substring(0, sp.LastIndexOf('/'));
                string cur = sp.Substring(sp.LastIndexOf('/') + 1);
                // Keep the installed file name when the release binary has a different name (e.g. a renamed plugin).
                return dir + "/" + (cur.Length > 0 && cur.Contains(".") ? cur : file);
            }
            string lf = file.ToLowerInvariant();
            if (category == "Smash Plugin" || lf.StartsWith("lib")) return OfflineBundle.PluginDir + "/" + file;
            if (category == "Overlay" || lf.EndsWith(".ovl")) return "switch/.overlays/" + file;
            if (lf == "hbmenu.nro") return "hbmenu.nro";
            return "switch/" + file;
        }

        static bool SafeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Contains(":") || rel.StartsWith("/")) return false;
            return !rel.Split('/').Any(s => s == "..");
        }

        // Extracts one member (plus its companions) from a downloaded release file into stageDir (SD-root layout).
        public static List<string> ExtractMember(string local, string downloadName, EffectiveSource e, string member, string category, string switchPath, string stageDir, List<string> log)
        {
            var placed = new List<string>();
            var wanted = new List<string>();
            if (!string.IsNullOrEmpty(member)) wanted.Add(member);
            foreach (var c in e.Companions) wanted.Add(c);
            Directory.CreateDirectory(stageDir);
            if (!IsZip(local) && ArchiveExtractV1761.IsSupportedArchive(local))
            {
                // v1.7.70: .rar/.7z member archives extract via the shared extractor,
                // then place the wanted member(s) with the same layout rules as zip.
                string tmp = Path.Combine(Path.GetTempPath(), "sua_srcmember_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string err;
                    List<string> files = null;
                    if (!ArchiveExtractV1761.TryExtract(local, tmp, out err))
                    {
                        // v2.2.32: unrelated assets may use unsupported compression (PPSSPP .7z).
                        // Read just the requested member and companions, keeping all paths for layout detection.
                        bool selected = false;
                        if (wanted.Count > 0 && ArchiveExtractV1761.DetectFormat(local) == "7z")
                        {
                            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
                            string selectedErr;
                            selected = EmbeddedSharpCompressV1771.TryExtract7zSelectedV2232(local, tmp, all =>
                            {
                                string pre = "";
                                var tops = all.Select(n => n.Contains("/") ? n.Split('/')[0] : "").Distinct().ToList();
                                if (tops.Count == 1 && tops[0].Length > 0 && !SdRoots.Contains(tops[0], StringComparer.OrdinalIgnoreCase)
                                    && !tops[0].Equals("exefs", StringComparison.OrdinalIgnoreCase) && all.All(n => n.Contains("/")))
                                    pre = tops[0] + "/";
                                return n =>
                                {
                                    string r = pre.Length > 0 && n.StartsWith(pre, StringComparison.Ordinal) ? n.Substring(pre.Length) : n;
                                    string leafName = r.Substring(r.LastIndexOf('/') + 1);
                                    return wanted.Any(w => w.Equals(leafName, StringComparison.OrdinalIgnoreCase) || w.Replace('\\', '/').Equals(r, StringComparison.OrdinalIgnoreCase));
                                };
                            }, out files, out selectedErr);
                        }
                        if (!selected)
                        { if (log != null) log.Add("Could not extract " + Path.GetFileName(local) + ": " + err); return placed; }
                    }
                    else files = Directory.GetFiles(tmp, "*", SearchOption.AllDirectories)
                        .Select(f => f.Substring(tmp.Length).Replace('\\', '/').TrimStart('/')).ToList();
                    string prefix = "";
                    var first = files.Select(n => n.Contains("/") ? n.Split('/')[0] : "").Distinct().ToList();
                    if (first.Count == 1 && first[0].Length > 0 && !SdRoots.Contains(first[0], StringComparer.OrdinalIgnoreCase)
                        && !first[0].Equals("exefs", StringComparison.OrdinalIgnoreCase) && files.All(n => n.Contains("/")))
                        prefix = first[0] + "/";
                    bool sdLayout = files.Any(n => { string r = prefix.Length > 0 && n.StartsWith(prefix) ? n.Substring(prefix.Length) : n;
                        return SdRoots.Any(sr => r.StartsWith(sr + "/", StringComparison.OrdinalIgnoreCase)); });
                    foreach (string full in files)
                    {
                        string rel0 = prefix.Length > 0 && full.StartsWith(prefix) ? full.Substring(prefix.Length) : full;
                        string file = rel0.Substring(rel0.LastIndexOf('/') + 1);
                        bool match = wanted.Count == 0 ? false : wanted.Any(w => w.Equals(file, StringComparison.OrdinalIgnoreCase) || w.Replace('\\', '/').Equals(rel0, StringComparison.OrdinalIgnoreCase));
                        if (!match) continue;
                        bool companion = !file.Equals(member ?? "", StringComparison.OrdinalIgnoreCase);
                        string rel;
                        if (sdLayout && rel0.Contains("/")) rel = rel0;
                        else if (!sdLayout && rel0.StartsWith("exefs/", StringComparison.OrdinalIgnoreCase) && category == "Smash Plugin")
                            rel = "atmosphere/contents/01006A800016E000/" + rel0;
                        else rel = companion ? FallbackDest(category, file, "") : FallbackDest(category, file, switchPath);
                        if (!SafeRel(rel) || OfflineBundle.IsProtected(rel)) { if (log != null) log.Add("Skipped " + rel); continue; }
                        string dest = Path.Combine(stageDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.Copy(Path.Combine(tmp, full.Replace('/', Path.DirectorySeparatorChar)), dest, true);
                        placed.Add(rel);
                    }
                    if (placed.Count == 0 && log != null) log.Add("The release archive does not contain " + member + ".");
                    return placed;
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
            if (!IsZip(local))
            {
                string fn = downloadName ?? Path.GetFileName(local);
                if (wanted.Count > 0 && member.Length > 0 && !fn.Equals(member, StringComparison.OrdinalIgnoreCase))
                {
                    // A bare binary whose name differs from the installed member: only allowed when the user linked it
                    // explicitly (custom) — place it at the installed path.
                    if (!e.FromCustom) { if (log != null) log.Add("Release file " + fn + " is not " + member + "."); return placed; }
                }
                string rel = FallbackDest(category, fn, switchPath);
                if (!SafeRel(rel) || OfflineBundle.IsProtected(rel)) return placed;
                string dest = Path.Combine(stageDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(local, dest, true);
                placed.Add(rel);
                return placed;
            }
            using (var z = ZipFile.OpenRead(local))
            {
                var entries = Entries(z);
                bool sdLayout = entries.Any(a => SdRoots.Any(s => a.Rel.StartsWith(s + "/", StringComparison.OrdinalIgnoreCase)));
                foreach (var a in entries)
                {
                    string file = a.Entry.Name;
                    bool match = wanted.Count == 0 ? false : wanted.Any(w => w.Equals(file, StringComparison.OrdinalIgnoreCase) || w.Replace('\\', '/').Equals(a.Rel, StringComparison.OrdinalIgnoreCase));
                    if (!match) continue;
                    string rel;
                    bool companion = !file.Equals(member ?? "", StringComparison.OrdinalIgnoreCase);
                    if (sdLayout && a.Rel.Contains("/")) rel = a.Rel;
                    else if (!sdLayout && a.Rel.StartsWith("exefs/", StringComparison.OrdinalIgnoreCase) && category == "Smash Plugin")
                        rel = "atmosphere/contents/01006A800016E000/" + a.Rel;   // ozone.zip: exefs/subsdk9 + exefs/main.npdm
                    else rel = companion ? FallbackDest(category, file, "") : FallbackDest(category, file, switchPath);
                    if (!SafeRel(rel) || OfflineBundle.IsProtected(rel)) { if (log != null) log.Add("Skipped " + rel); continue; }
                    string dest = Path.Combine(stageDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    a.Entry.ExtractToFile(dest, true);
                    placed.Add(rel);
                }
            }
            if (placed.Count == 0 && log != null) log.Add("The release archive does not contain " + member + ".");
            return placed;
        }

        // Stages one member of a linked/bundled source. Used by PushEngine for bundle members and custom links.
        public static BundleOutcome StageMember(EffectiveSource e, string member, string name, string category, string switchPath, string stageDir, string workDir)
        {
            var o = new BundleOutcome { Name = name };
            string tag, detail;
            string local = DownloadRelease(e, category, workDir, out tag, out detail);
            o.Version = tag;
            if (local.Length == 0) { o.Detail = detail; return o; }
            string dn = e.IsDirect ? e.DirectUrl.Substring(e.DirectUrl.LastIndexOf('/') + 1) : Path.GetFileName(local).Substring(33);
            var logs = new List<string>();
            var files = ExtractMember(local, dn, e, member, category, switchPath, stageDir, logs);
            o.Files.AddRange(files);
            o.Ok = files.Count > 0;
            o.Detail = o.Ok ? files.Count + " file(s): " + string.Join(", ", files.ToArray()) : string.Join(" ", logs.ToArray());
            return o;
        }

        // Validates a link: resolves the latest release and lists its files. members = installed file names to look for.
        public static bool Validate(NormalizedLink n, string member, out string tag, out List<string> files, out string message)
        {
            tag = ""; files = new List<string>(); message = "";
            var e = new EffectiveSource { Repo = n.Repo, Tag = n.Tag, DirectUrl = n.DirectUrl, FromCustom = true };
            string work = Path.Combine(Path.GetTempPath(), "sua_link_" + Guid.NewGuid().ToString("N"));
            try
            {
                string detail;
                string local = DownloadRelease(e, "", work, out tag, out detail);
                if (local.Length == 0) { message = detail; return false; }
                string dn = e.IsDirect ? e.DirectUrl.Substring(e.DirectUrl.LastIndexOf('/') + 1) : Path.GetFileName(local).Substring(33);
                files = ListReleaseFiles(local, dn);
                bool has = string.IsNullOrEmpty(member) || files.Any(f => f.Equals(member, StringComparison.OrdinalIgnoreCase));
                message = "Latest release " + tag + " has " + files.Count + " file(s)" + (has ? "" : "; it does not contain " + member + " (you can still save if the file is installed under another name)") + ".";
                return true;
            }
            finally { try { Directory.Delete(work, true); } catch { } }
        }

        // ---------------- row status ----------------
        static string FileNameOf(string rel) { rel = (rel ?? "").Replace('\\', '/'); return rel.Substring(rel.LastIndexOf('/') + 1); }

        static bool RecordMatchesLatest(ComponentRow row, string latest, ISwitchFs fs)
        {
            var rec = PostPushState.Find(row.Component);
            if (rec == null || rec.Tag.Length == 0 || latest.Length == 0) return false;
            if (PostPushState.NormTag(latest) != PostPushState.NormTag(rec.Tag)) return false;
            if (rec.Files.Count == 0) return false;
            if (fs == null) return true;
            foreach (var f in rec.Files)
            {
                byte[] b = null;
                try { b = fs.ReadBytes(f.Rel, 64 * 1024 * 1024); } catch { }
                if (b == null || f.Sha256.Length == 0 || AssetStatus.Sha256Of(b) != f.Sha256) return false;
            }
            return true;
        }

        static bool HasDigits(string s) { return !string.IsNullOrEmpty(s) && Regex.IsMatch(s, @"\d"); }
        static bool Unversioned(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            string t = s.Trim().ToLowerInvariant();
            return t == "installed" || t.StartsWith("unknown") || t.StartsWith("bundled") || t.StartsWith("custom") || t == "n/a" || t == "installed (no version tag)";
        }

        public const string BundleUpToDate = "Bundle up to date";
        public const string BundleUpdate = "Bundle update available";
        public const string BundleReboot = "Bundle updated — reboot Switch";

        // v1.4.8: rows that belong to a bundle show bundle-aware statuses (same StatusKind, so filters keep working).
        public static void ApplyBundleLabels(ComponentRow row)
        {
            if (row == null || row.IsCosmeticMod) return;
            var e = ResolveRow(row);
            if (!e.Managed || e.Unlinked || !e.IsBundle) return;
            string bn = e.BundleName.Length > 0 ? e.BundleName : e.BundleId;
            string st = row.Status ?? "";
            if (st == PostPushState.RebootStatus) { row.Status = BundleReboot; row.StatusKind = "ok"; }
            else if (row.StatusKind == "update" && st.StartsWith("Update available", StringComparison.OrdinalIgnoreCase)) row.Status = BundleUpdate;
            else if (st == "Up to date") { row.Status = BundleUpToDate; row.StatusKind = "ok"; }
            if ((row.Status ?? "").StartsWith("Bundle ", StringComparison.Ordinal) && (row.Compat ?? "").IndexOf("Part of bundle", StringComparison.Ordinal) < 0)
                row.Compat = "Part of bundle " + bn + ". " + (row.Compat ?? "");
        }

        // Applies linked / bundled sources to rows. Runs inside ReleaseChecker.BuildRows after PostPushState.
        public static void ApplyToRows(List<ComponentRow> rows, ScanResult scan, bool queryGitHub)
        {
            if (rows == null) return;
            ISwitchFs fs = scan != null ? scan.Fs : null;
            foreach (var row in rows)
            {
                try { ApplyToRow(row, fs, queryGitHub); } catch { }
                try { ApplyBundleLabels(row); } catch { }
            }
        }

        public static void ApplyToRow(ComponentRow row, ISwitchFs fs, bool queryGitHub)
        {
            if (row == null || row.IsCosmeticMod) return;
            if (row.IsDisabled && !DisabledModsV2223.IncludeInLinking) return;   // v2.2.23
            if ((row.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) return;
            var e = ResolveRow(row);
            row.SourceLinked = !e.Unlinked;
            row.SourceOverridden = e.FromCustom;
            row.ActionLabel = e.Unlinked ? "Link Source…" : "Update";
            if (!e.Managed) return;                       // ordinary GitHub-backed rows keep their existing behaviour
            if (e.Unlinked)
            {
                if (e.FromCustom) return;
                string note = SourceNote(row.CatalogId);
                if (note.Length > 0 && (row.StatusKind == "bundled")) row.Compat = note + " Click Link Source… to link a GitHub repo or bundle.";
                return;
            }
            row.Repo = e.IsDirect ? e.DirectUrl : e.Repo;
            if (row.Status == PostPushState.RebootStatus) return;
            if (!queryGitHub) return;
            string label = e.IsBundle ? (e.BundleName.Length > 0 ? e.BundleName : e.BundleId) : e.Repo;
            string latest = LatestTag(e);
            if (latest.Length == 0) { row.Latest = "ERROR"; row.Status = "GitHub error"; row.StatusKind = "error"; row.Compat = "Could not read the latest release of " + e.Repo + " — re-run Check for Updates"; return; }
            row.Latest = latest;
            string src = "Source: " + (e.IsDirect ? e.DirectUrl : e.Repo) + (e.IsBundle ? " (" + label + " bundle" + (e.Member.Length > 0 ? ", file " + e.Member : "") + ")" : "") + (e.FromCustom ? " — linked by you" : "");
            if (RecordMatchesLatest(row, latest, fs))
            {
                row.Installed = latest; row.Status = "Up to date"; row.StatusKind = "ok";
                row.Compat = "The file on the Switch matches " + latest + " pushed by this app (SHA-256 recorded). " + src;
                return;
            }
            string inst = row.Installed ?? "";
            if (!Unversioned(inst) && HasDigits(inst) && !e.IsBundle)
            {
                var cmp = ReleaseChecker.Compare(inst, latest);
                if (cmp != null)
                {
                    if (cmp < 0) { row.Status = "Update available"; row.StatusKind = "update"; }
                    else { row.Status = cmp == 0 ? "Up to date" : "Installed newer than latest release"; row.StatusKind = "ok"; }
                    row.Compat = (cmp < 0 ? "Check firmware / Atmosphère + cross-plugin ABI compatibility before updating. " : "") + src;
                    return;
                }
            }
            // Bundle members / unversioned builds: compare the installed file with the same file in the latest release.
            string member = e.Member.Length > 0 ? e.Member : DefaultMember(row);
            string path = (row.SwitchPath ?? "").Split(',')[0].Trim();
            int par = path.IndexOf(" (", StringComparison.Ordinal); if (par > 0) path = path.Substring(0, par);
            byte[] installedBytes = null;
            if (fs != null && path.Length > 0 && !path.EndsWith("/")) { try { installedBytes = fs.ReadBytes(path, 64 * 1024 * 1024); } catch { } }
            if (installedBytes != null && member.Length > 0)
            {
                string work = Path.Combine(Path.GetTempPath(), "sua_cmp_" + Guid.NewGuid().ToString("N"));
                try
                {
                    string tag, detail;
                    string local = DownloadRelease(e, row.Category ?? "", work, out tag, out detail);
                    if (local.Length > 0)
                    {
                        string stage = Path.Combine(work, "stage");
                        var cmpSrc = new EffectiveSource { Member = member, Companions = new List<string>(), FromCustom = true };
                        var files = ExtractMember(local, e.IsDirect ? e.DirectUrl.Substring(e.DirectUrl.LastIndexOf('/') + 1) : Path.GetFileName(local).Substring(33), cmpSrc, member, row.Category ?? "", path, stage, null);
                        var mf = files.FirstOrDefault(f => FileNameOf(f).Equals(FileNameOf(path), StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault(f => FileNameOf(f).Equals(member, StringComparison.OrdinalIgnoreCase));
                        if (mf != null)
                        {
                            byte[] rel = File.ReadAllBytes(Path.Combine(stage, mf.Replace('/', Path.DirectorySeparatorChar)));
                            if (AssetStatus.Sha256Of(rel) == AssetStatus.Sha256Of(installedBytes))
                            {
                                row.Installed = latest; row.Status = "Up to date"; row.StatusKind = "ok";
                                row.Compat = "Installed file is identical to " + member + " in " + latest + ". " + src;
                                return;
                            }
                            row.Status = "Update available"; row.StatusKind = "update";
                            row.Compat = "Installed file differs from " + member + " in " + latest + ". Check cross-plugin ABI compatibility before updating. " + src;
                            return;
                        }
                        row.Status = "Bundled / Custom"; row.StatusKind = "bundled";
                        row.Compat = member + " is not in " + (e.IsDirect ? "the linked file" : e.Repo + " " + latest) + " — use Link / Change Source… to pick another source. " + src;
                        return;
                    }
                }
                finally { try { Directory.Delete(work, true); } catch { } }
            }
            row.Status = "Update available"; row.StatusKind = "update";
            row.Compat = "Installed version cannot be read; click Update to install " + latest + " from the linked source. " + src;
        }

        // ---------------- bundle grouping ----------------
        // Installed rows that belong to the same bundle as row (including row itself).
        public static List<ComponentRow> BundleMembersInstalled(ComponentRow row, IEnumerable<ComponentRow> all)
        {
            var res = new List<ComponentRow>();
            var e = ResolveRow(row);
            if (!e.IsBundle || all == null) { if (row != null) res.Add(row); return res; }
            foreach (var r in all)
            {
                if (r == null || r.IsCosmeticMod) continue;
                if ((r.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) continue;
                var x = ResolveRow(r);
                bool same = x.IsBundle && x.BundleId.Equals(e.BundleId, StringComparison.OrdinalIgnoreCase) && x.Repo.Equals(e.Repo, StringComparison.OrdinalIgnoreCase);
                // The bundle parent itself (e.g. Ultrahand Overlay) shares the repo but is not a member row unless it declares the bundle.
                if (same && !res.Contains(r)) res.Add(r);
            }
            if (row != null && !res.Contains(row)) res.Add(row);
            return res;
        }

        public static PushItem MakePushItem(ComponentRow r, List<CatalogEntry> cat)
        {
            var e = ResolveRow(r);
            var ce = cat != null ? cat.FirstOrDefault(c => c.Id.Equals(r.CatalogId ?? "", StringComparison.OrdinalIgnoreCase)) : null;
            var it = new PushItem
            {
                Name = r.Component ?? "", Category = r.Category ?? "", Installed = r.Installed ?? "", Latest = r.Latest ?? "",
                Repo = e.IsDirect ? "direct" : e.Repo, UpdateType = r.UpdateType ?? "",
                Asset = !string.IsNullOrEmpty(r.Asset) ? r.Asset : (ce != null ? ce.Asset : ""),
                TargetPath = !string.IsNullOrEmpty(r.TargetPath) ? r.TargetPath : (ce != null ? ce.TargetPath : "")
            };
            it.SourceManaged = e.Managed;
            it.Source = e;
            it.MemberFile = e.Member.Length > 0 ? e.Member : DefaultMember(r);
            it.SwitchPath = r.SwitchPath ?? "";
            return it;
        }
    }
}
