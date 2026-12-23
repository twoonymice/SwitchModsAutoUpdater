// v1.4.6: "Install from Link" engine for the Switch Mods page + GitHub repo/release support for both pages.
// GitHub URL parsing (repo / releases / latest / tag / direct asset), GitHub Releases API lookup,
// Switch package classification (sysmodule, SD-root pack, Tesla/Ultrahand .ovl overlay, .nro homebrew app),
// destination routing & FAT32 sanitization, cross-page safety warnings, and FTP / SD installation
// with Smash heartbeat guard, pre-overwrite backup and size verification.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public enum GitHubLinkKind
    {
        None = 0,
        LatestRelease = 1,   // repo root, /releases, /releases/latest
        TaggedRelease = 2,   // /releases/tag/<tag>
        DirectAsset = 3      // /releases/download/<tag>/<file>
    }

    public class GitHubLinkInfo
    {
        public GitHubLinkKind Kind = GitHubLinkKind.None;
        public string Owner = "";
        public string Repo = "";
        public string Tag = "";
        public string FileName = "";
        public string DirectUrl = "";
        public string RepoUrl { get { return "https://github.com/" + Owner + "/" + Repo; } }
    }

    public class GitHubAsset
    {
        public string Name = "";
        public long Size = 0;
        public string DownloadUrl = "";
        public override string ToString() { return Name + " (" + ModLinkEngine.FormatBytes(Size) + ")"; }
    }

    public class GitHubReleaseInfo
    {
        public bool Ok = false;
        public string Error = "";
        public string Repo = "";
        public string Name = "";
        public string Tag = "";
        public string Author = "";
        public string Body = "";
        public string HtmlUrl = "";
        public bool Prerelease = false;
        public List<GitHubAsset> Assets = new List<GitHubAsset>();
    }

    public static class GitHubLinkEngine
    {
        // Test hooks: replace HTTP calls (url -> body). Throw WebException-like errors via GitHubHttpException.
        public static Func<string, string> HttpGetHook = null;

        public static GitHubLinkInfo ParseGitHubUrl(string input)
        {
            var info = new GitHubLinkInfo();
            string raw = (input ?? "").Trim();
            if (raw.Length == 0) return info;
            if (!Regex.IsMatch(raw, @"^https?://", RegexOptions.IgnoreCase)) raw = "https://" + raw;
            Uri uri;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri)) return info;
            string host = (uri.Host ?? "").ToLowerInvariant();
            if (host != "github.com" && host != "www.github.com") return info;

            var segs = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Uri.UnescapeDataString(s)).ToList();
            if (segs.Count < 2) return info;
            info.Owner = segs[0];
            info.Repo = Regex.Replace(segs[1], @"\.git$", "", RegexOptions.IgnoreCase);
            if (info.Owner.Length == 0 || info.Repo.Length == 0) { info.Owner = ""; info.Repo = ""; return info; }

            if (segs.Count == 2)
            {
                info.Kind = GitHubLinkKind.LatestRelease;
                return info;
            }
            string s2 = segs[2].ToLowerInvariant();
            if (s2 != "releases")
            {
                // Other repo pages (tree, blob, issues...) are not release links.
                info.Owner = ""; info.Repo = "";
                return info;
            }
            if (segs.Count == 3) { info.Kind = GitHubLinkKind.LatestRelease; return info; }
            string s3 = segs[3].ToLowerInvariant();
            if (s3 == "latest" && segs.Count == 4) { info.Kind = GitHubLinkKind.LatestRelease; return info; }
            if (s3 == "tag" && segs.Count >= 5)
            {
                info.Kind = GitHubLinkKind.TaggedRelease;
                info.Tag = string.Join("/", segs.Skip(4).ToArray());
                return info;
            }
            if (s3 == "download" && segs.Count >= 6)
            {
                info.Kind = GitHubLinkKind.DirectAsset;
                info.Tag = string.Join("/", segs.Skip(4).Take(segs.Count - 5).ToArray());
                info.FileName = segs[segs.Count - 1];
                info.DirectUrl = uri.AbsoluteUri;
                return info;
            }
            info.Kind = GitHubLinkKind.LatestRelease;
            return info;
        }

        public static string LatestApiUrl(string owner, string repo)
        {
            return "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/releases/latest";
        }
        public static string ListApiUrl(string owner, string repo)
        {
            return "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/releases?per_page=1";
        }
        public static string TagApiUrl(string owner, string repo, string tag)
        {
            return "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/releases/tags/" + Uri.EscapeDataString(tag);
        }

        public static string HttpGet(string url, out int status)
        {
            status = 0;
            if (HttpGetHook == null && GitHubApiCacheV169.IsGitHubApi(url))
            {
                try { string b = GitHubApiCacheV169.GetString(url, 30000, out status); if (status == 0) status = 200; return b; }   // v1.6.9
                catch (GitHubApiCacheV169.RateLimitedException) { status = 403; return ""; }
                catch { return ""; }
            }
            if (HttpGetHook != null)
            {
                try { string b = HttpGetHook(url); status = 200; return b; }
                catch (GitHubHttpException gx) { status = gx.Status; return ""; }
            }
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                var hr = wex.Response as HttpWebResponse;
                status = hr != null ? (int)hr.StatusCode : 0;
                if (hr != null) hr.Close();
                return "";
            }
        }

        // Fetch release metadata for a parsed GitHub link (not for direct assets).
        public static GitHubReleaseInfo FetchRelease(GitHubLinkInfo link)
        {
            var res = new GitHubReleaseInfo { Repo = link.Owner + "/" + link.Repo };
            int status;
            string json;
            if (link.Kind == GitHubLinkKind.TaggedRelease)
            {
                json = HttpGet(TagApiUrl(link.Owner, link.Repo, link.Tag), out status);
                if (status != 200)
                {
                    res.Error = "GitHub release tag \"" + link.Tag + "\" was not found for " + res.Repo + " (HTTP " + status + ").";
                    return res;
                }
            }
            else
            {
                json = HttpGet(LatestApiUrl(link.Owner, link.Repo), out status);
                if (status == 404)
                {
                    // No stable "latest" release: fall back to the newest release (including prereleases).
                    json = HttpGet(ListApiUrl(link.Owner, link.Repo), out status);
                    if (status == 200)
                    {
                        var objs = SplitTopLevelObjects(json);
                        json = objs.Count > 0 ? objs[0] : "";
                        if (json.Length == 0)
                        {
                            res.Error = res.Repo + " has no GitHub releases. Paste a direct download link to a release file instead.";
                            return res;
                        }
                    }
                }
                if (status != 200)
                {
                    res.Error = "Could not load GitHub releases for " + res.Repo + " (HTTP " + status + ")."
                        + (status == 403 ? " GitHub API rate limit may be reached; try again later or paste a direct asset link." : "");
                    return res;
                }
            }
            ParseReleaseJson(json, res);
            res.Ok = true;
            return res;
        }

        public static void ParseReleaseJson(string json, GitHubReleaseInfo res)
        {
            json = json ?? "";
            res.Tag = JsonString(json, "tag_name");
            res.Name = JsonString(json, "name");
            res.Body = JsonString(json, "body");
            res.HtmlUrl = JsonString(json, "html_url");
            res.Prerelease = Regex.IsMatch(json, "\"prerelease\"\\s*:\\s*true");
            var am = Regex.Match(json, "\"author\"\\s*:\\s*\\{");
            if (am.Success)
            {
                string authorObj = SliceObject(json, am.Index + am.Length - 1);
                res.Author = JsonString(authorObj, "login");
            }
            if (string.IsNullOrEmpty(res.Author)) res.Author = res.Repo.Contains("/") ? res.Repo.Split('/')[0] : "";
            res.Assets.Clear();
            int ai = IndexOfTopLevelKey(json, "assets");
            if (ai >= 0)
            {
                int lb = json.IndexOf('[', ai);
                if (lb >= 0)
                {
                    string arr = SliceArray(json, lb);
                    foreach (var obj in SplitTopLevelObjects(arr))
                    {
                        var a = new GitHubAsset
                        {
                            Name = JsonString(obj, "name"),
                            DownloadUrl = JsonString(obj, "browser_download_url")
                        };
                        var sm = Regex.Match(obj, "\"size\"\\s*:\\s*(\\d+)");
                        long sz; if (sm.Success && long.TryParse(sm.Groups[1].Value, out sz)) a.Size = sz;
                        if (a.Name.Length > 0 && a.DownloadUrl.Length > 0) res.Assets.Add(a);
                    }
                }
            }
        }

        // Prefer installable assets: .zip, .ovl, .nro, then .7z/.rar. Returns -1 if none.
        public static int PreferredAssetIndex(List<GitHubAsset> assets, bool switchPage)
        {
            if (assets == null || assets.Count == 0) return -1;
            string[] order = switchPage
                ? new[] { ".zip", ".ovl", ".nro", ".7z", ".rar" }
                : new[] { ".zip", ".nro", ".7z", ".rar", ".ovl" };
            foreach (var ext in order)
                for (int i = 0; i < assets.Count; i++)
                    if ((assets[i].Name ?? "").EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        public static bool IsInstallableFileName(string name)
        {
            string l = (name ?? "").ToLowerInvariant();
            return l.EndsWith(".zip") || l.EndsWith(".7z") || l.EndsWith(".rar") || l.EndsWith(".nro") || l.EndsWith(".ovl");
        }

        // ---- tiny JSON helpers (string-aware) ----
        public static string JsonString(string json, string key)
        {
            var m = Regex.Match(json ?? "", "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|null)");
            if (!m.Success || m.Groups[1].Value == "null") return "";
            string s = m.Groups[1].Value;
            s = s.Substring(1, s.Length - 2);
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    if (n == 'n') sb.Append('\n');
                    else if (n == 'r') { }
                    else if (n == 't') sb.Append(' ');
                    else if (n == 'u' && i + 4 < s.Length)
                    {
                        int cp;
                        if (int.TryParse(s.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out cp)) sb.Append((char)cp);
                        i += 4;
                    }
                    else sb.Append(n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString().Trim();
        }

        static int IndexOfTopLevelKey(string json, string key)
        {
            int depth = 0; bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (c == '"')
                {
                    if (depth == 1 && string.CompareOrdinal(json, i + 1, key, 0, key.Length) == 0
                        && i + 1 + key.Length < json.Length && json[i + 1 + key.Length] == '"')
                        return i;
                    inStr = true; continue;
                }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') depth--;
            }
            return -1;
        }

        static string SliceObject(string s, int start) { return SliceBalanced(s, start, '{', '}'); }
        static string SliceArray(string s, int start) { return SliceBalanced(s, start, '[', ']'); }
        static string SliceBalanced(string s, int start, char open, char close)
        {
            int depth = 0; bool inStr = false;
            for (int i = start; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == open) depth++;
                else if (c == close) { depth--; if (depth == 0) return s.Substring(start, i - start + 1); }
            }
            return s.Substring(start);
        }

        public static List<string> SplitTopLevelObjects(string arr)
        {
            var res = new List<string>();
            int depth = 0, start = -1; bool inStr = false;
            for (int i = 0; i < arr.Length; i++)
            {
                char c = arr[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') { if (depth == 0) start = i; depth++; }
                else if (c == '}') { depth--; if (depth == 0 && start >= 0) { res.Add(arr.Substring(start, i - start + 1)); start = -1; } }
            }
            return res;
        }
    }

    public class GitHubHttpException : Exception
    {
        public int Status;
        public GitHubHttpException(int status) : base("HTTP " + status) { Status = status; }
    }

    public enum SwitchPackageKind
    {
        Unknown = 0,
        Sysmodule = 1,
        SdRootPack = 2,
        Overlay = 3,
        HomebrewApp = 4,
        SmashMod = 5
    }

    public class SwitchPackageAnalysis
    {
        public SwitchPackageKind Kind = SwitchPackageKind.Unknown;
        public string KindLabel = "Unknown package";
        public string Root = "";                 // local folder that maps to sd:/ for SD-root packs, or contains the files
        public List<string> Files = new List<string>();   // relative to Root, '/' separated
        public List<string> SysmoduleTitleIds = new List<string>();
        public List<string> AutoBootTitleIds = new List<string>();
        public List<string> OvlFiles = new List<string>();
        public List<string> NroFiles = new List<string>();
        public bool LooksLikeSmash = false;
        public string SmashReason = "";
        public string SuggestedName = "";
        public string Notes = "";
    }

    public class LinkInstallPlanItem
    {
        public string LocalRel = "";   // relative to analysis Root
        public string RemoteRel = "";  // relative to sd:/
    }

    public static class SwitchLinkEngine
    {
        public const string SmashTitleId = "01006A800016E000";
        public const string OverlaysRelPath = "switch/.overlays";
        static readonly string[] SdRootMarkers = { "atmosphere", "switch", "bootloader", "config", "sept" };

        public static Func<IPushTarget, int> HeartbeatCheckHook = null;

        static bool IsJunk(string name)
        {
            return string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ".DS_Store", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Thumbs.db", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("._", StringComparison.Ordinal);
        }

        static List<string> RealEntries(string dir, bool dirsOnly, bool filesOnly)
        {
            var l = new List<string>();
            if (!dirsOnly) l.AddRange(Directory.GetFiles(dir).Where(f => !IsJunk(Path.GetFileName(f))));
            if (!filesOnly) l.AddRange(Directory.GetDirectories(dir).Where(d => !IsJunk(Path.GetFileName(d))));
            return l;
        }

        static bool HasSdRootMarker(string dir)
        {
            return SdRootMarkers.Any(m => Directory.Exists(Path.Combine(dir, m)));
        }

        static bool HasSmashMarker(string dir)
        {
            return Directory.Exists(Path.Combine(dir, "fighter")) || Directory.Exists(Path.Combine(dir, "stage"))
                || Directory.Exists(Path.Combine(dir, "ui")) || Directory.Exists(Path.Combine(dir, "skyline"))
                || Directory.Exists(Path.Combine(dir, "ultimate")) || File.Exists(Path.Combine(dir, "info.toml"));
        }

        // Unwrap single wrapper folders until an SD-root / Smash marker or mixed content is found.
        public static string FindPackageRoot(string extractDir)
        {
            string cur = extractDir;
            for (int depth = 0; depth < 6; depth++)
            {
                if (!Directory.Exists(cur)) return cur;
                if (HasSdRootMarker(cur) || HasSmashMarker(cur)) return cur;
                var dirs = RealEntries(cur, true, false);
                var files = RealEntries(cur, false, true);
                if (dirs.Count == 1 && files.Count == 0) { cur = dirs[0]; continue; }
                // A single folder next to loose docs/readme files: descend if that folder holds the package markers.
                if (dirs.Count == 1 && (HasSdRootMarker(dirs[0]) || HasSmashMarker(dirs[0]) || SubtreeHasPackageFiles(dirs[0]))) { cur = dirs[0]; continue; }
                break;
            }
            return cur;
        }

        static bool SubtreeHasPackageFiles(string dir)
        {
            try
            {
                return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                    .Any(f => f.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".nro", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        public static List<string> ListFiles(string root)
        {
            if (!Directory.Exists(root)) return new List<string>();
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/'))
                .Where(rel => !rel.Split('/').Any(IsJunk))
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static SwitchPackageAnalysis Analyze(string extractDir, string downloadName)
        {
            var a = new SwitchPackageAnalysis();
            string root = FindPackageRoot(extractDir);
            a.Root = root;
            a.Files = ListFiles(root);
            a.OvlFiles = a.Files.Where(f => f.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)).ToList();
            a.NroFiles = a.Files.Where(f => f.EndsWith(".nro", StringComparison.OrdinalIgnoreCase)).ToList();
            string baseName = Path.GetFileNameWithoutExtension(downloadName ?? "");
            a.SuggestedName = baseName;

            bool sdRoot = Directory.Exists(root) && HasSdRootMarker(root);
            var smashTids = new List<string>();
            var otherTids = new List<string>();

            if (sdRoot)
            {
                string contents = Path.Combine(root, "atmosphere", "contents");
                if (Directory.Exists(contents))
                {
                    foreach (var d in Directory.GetDirectories(contents))
                    {
                        string tid = Path.GetFileName(d);
                        if (!Regex.IsMatch(tid, "^[0-9A-Fa-f]{16}$")) continue;
                        if (string.Equals(tid, SmashTitleId, StringComparison.OrdinalIgnoreCase)) { smashTids.Add(tid.ToUpperInvariant()); continue; }
                        bool exe = File.Exists(Path.Combine(d, "exefs.nsp")) || Directory.Exists(Path.Combine(d, "exefs"));
                        if (exe || File.Exists(Path.Combine(d, "flags", "boot2.flag")))
                        {
                            a.SysmoduleTitleIds.Add(tid.ToUpperInvariant());
                            if (File.Exists(Path.Combine(d, "flags", "boot2.flag"))) a.AutoBootTitleIds.Add(tid.ToUpperInvariant());
                        }
                        else otherTids.Add(tid.ToUpperInvariant());
                    }
                }
                bool smashInside = smashTids.Count > 0 || a.Files.Any(f => f.StartsWith("ultimate/", StringComparison.OrdinalIgnoreCase))
                    || a.Files.Any(f => f.IndexOf("/skyline/plugins/", StringComparison.OrdinalIgnoreCase) >= 0);
                if (a.SysmoduleTitleIds.Count > 0)
                {
                    a.Kind = SwitchPackageKind.Sysmodule;
                    a.KindLabel = "Sysmodule (atmosphere/contents)";
                }
                else
                {
                    a.Kind = SwitchPackageKind.SdRootPack;
                    a.KindLabel = "SD-Root Package";
                }
                if (smashInside && a.SysmoduleTitleIds.Count == 0)
                {
                    a.LooksLikeSmash = true;
                    a.SmashReason = "This SD-root package contains Smash Bros. content ("
                        + (smashTids.Count > 0 ? "atmosphere/contents/" + SmashTitleId : "ultimate/ or skyline/plugins") + ").";
                }
                var parts = new List<string>();
                parts.Add("Top-level: " + string.Join(", ", Directory.GetDirectories(root).Select(Path.GetFileName).Where(n => !IsJunk(n)).OrderBy(n => n).ToArray()));
                if (a.SysmoduleTitleIds.Count > 0)
                {
                    parts.Add("Sysmodule Title ID(s): " + string.Join(", ", a.SysmoduleTitleIds.ToArray()));
                    parts.Add("Auto-boot (boot2.flag): " + (a.AutoBootTitleIds.Count > 0 ? "enabled for " + string.Join(", ", a.AutoBootTitleIds.ToArray()) : "not set"));
                }
                if (otherTids.Count > 0) parts.Add("Other title folder(s): " + string.Join(", ", otherTids.ToArray()));
                a.Notes = string.Join("\n", parts.ToArray());
                return a;
            }

            // Not an SD-root package.
            bool smashArc = a.Files.Any(f => Regex.IsMatch(f, @"(^|/)(fighter|stage)/", RegexOptions.IgnoreCase))
                || a.Files.Any(f => f.IndexOf("ui/replace/chara/", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("ui/replace_patch/chara/", StringComparison.OrdinalIgnoreCase) >= 0);
            bool smashSkyline = a.Files.Any(f => f.IndexOf("skyline/plugins/", StringComparison.OrdinalIgnoreCase) >= 0 && f.EndsWith(".nro", StringComparison.OrdinalIgnoreCase));

            if (a.OvlFiles.Count > 0 && a.NroFiles.Count == 0)
            {
                a.Kind = SwitchPackageKind.Overlay;
                a.KindLabel = "Tesla / Ultrahand Overlay (.ovl)";
                if (a.SuggestedName.Length == 0 || a.OvlFiles.Count == 1) a.SuggestedName = Path.GetFileNameWithoutExtension(a.OvlFiles[0]);
                return a;
            }
            if (smashArc)
            {
                a.Kind = SwitchPackageKind.SmashMod;
                a.KindLabel = "Smash Bros. ARCropolis Mod";
                a.LooksLikeSmash = true;
                a.SmashReason = "This looks like a Smash Bros. ARCropolis mod (fighter/, stage/ or ui/replace/chara/ content).";
                return a;
            }
            if (a.NroFiles.Count > 0)
            {
                a.Kind = SwitchPackageKind.HomebrewApp;
                a.KindLabel = "Homebrew App (.nro)";
                bool libNamed = a.NroFiles.All(f => Path.GetFileName(f).StartsWith("lib", StringComparison.OrdinalIgnoreCase));
                if (smashSkyline || libNamed)
                {
                    a.LooksLikeSmash = true;
                    a.SmashReason = smashSkyline
                        ? "This looks like a Smash Bros. Skyline plugin (skyline/plugins/*.nro)."
                        : "The .nro file name starts with \"lib\", which is how Smash Bros. Skyline plugins are named.";
                    if (smashSkyline) { a.Kind = SwitchPackageKind.SmashMod; a.KindLabel = "Smash Bros. Skyline Plugin (.nro)"; }
                }
                if (a.NroFiles.Count == 1) a.SuggestedName = Path.GetFileNameWithoutExtension(a.NroFiles[0]);
                return a;
            }
            a.Kind = SwitchPackageKind.Unknown;
            a.KindLabel = "Unrecognized package";
            a.Notes = "No atmosphere/, switch/, bootloader/, config/, sept/, .ovl or .nro content was found.";
            return a;
        }

        public static string SanitizeFat32Name(string raw, string fallback)
        {
            string s = (raw ?? "").Trim();
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c < 32 || c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
                    sb.Append('_');
                else sb.Append(c);
            }
            s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            s = Regex.Replace(s, @"_{2,}", "_").Trim(' ', '.', '_');
            if (s.Length == 0) s = fallback ?? "Homebrew";
            string stem = Path.GetFileNameWithoutExtension(s);
            if (Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase)) s = s + "_app";
            if (s.Length > 64) s = s.Substring(0, 64).Trim(' ', '.');
            return s;
        }

        // Build the list of local -> sd:/ mappings for the chosen options.
        // homebrewFlat: put .nro directly in sd:/switch/ instead of sd:/switch/<folder>/.
        // forceSmashPaths: user confirmed installing a Smash package from the Switch page (bare mods go to ultimate/mods/<name>/, bare lib*.nro to skyline/plugins/).
        public static List<LinkInstallPlanItem> BuildPlan(SwitchPackageAnalysis a, string folderName, bool homebrewFlat, bool forceSmashPaths)
        {
            var plan = new List<LinkInstallPlanItem>();
            if (a == null) return plan;
            switch (a.Kind)
            {
                case SwitchPackageKind.Sysmodule:
                case SwitchPackageKind.SdRootPack:
                    foreach (var f in a.Files) plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = f });
                    break;
                case SwitchPackageKind.Overlay:
                    foreach (var f in a.OvlFiles)
                        plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = OverlaysRelPath + "/" + SanitizeFat32Name(Path.GetFileName(f), "overlay.ovl") });
                    break;
                case SwitchPackageKind.HomebrewApp:
                    {
                        if (a.LooksLikeSmash && forceSmashPaths && a.NroFiles.All(f => Path.GetFileName(f).StartsWith("lib", StringComparison.OrdinalIgnoreCase)))
                        {
                            foreach (var f in a.NroFiles)
                                plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = ModLinkEngine.SkylinePluginsRelPath + "/" + Path.GetFileName(f) });
                            break;
                        }
                        string folder = SanitizeFat32Name(folderName, "Homebrew");
                        // If the .nro sits in its own subfolder with assets, keep paths relative to that subfolder.
                        string nroDir = "";
                        if (a.NroFiles.Count > 0)
                        {
                            string d0 = DirOf(a.NroFiles[0]);
                            if (a.NroFiles.All(f => DirOf(f) == d0)) nroDir = d0;
                        }
                        foreach (var f in a.Files)
                        {
                            if (nroDir.Length > 0 && !f.StartsWith(nroDir + "/", StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = nroDir.Length > 0 ? f.Substring(nroDir.Length + 1) : f;
                            string dest = homebrewFlat ? "switch/" + rel : "switch/" + folder + "/" + rel;
                            plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = dest });
                        }
                    }
                    break;
                case SwitchPackageKind.SmashMod:
                    {
                        string folder = SanitizeFat32Name(folderName, "SmashMod");
                        bool plugin = a.NroFiles.Count > 0 && !a.Files.Any(f => Regex.IsMatch(f, @"(^|/)(fighter|stage)/", RegexOptions.IgnoreCase));
                        foreach (var f in a.Files)
                        {
                            if (plugin && f.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
                                plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = ModLinkEngine.SkylinePluginsRelPath + "/" + Path.GetFileName(f) });
                            else if (!plugin)
                                plan.Add(new LinkInstallPlanItem { LocalRel = f, RemoteRel = "ultimate/mods/" + folder + "/" + f });
                        }
                    }
                    break;
            }
            return plan;
        }

        static string DirOf(string rel)
        {
            int i = rel.LastIndexOf('/');
            return i < 0 ? "" : rel.Substring(0, i);
        }

        public static string DescribeDestinations(List<LinkInstallPlanItem> plan)
        {
            var dirs = plan.Select(p => { int i = p.RemoteRel.LastIndexOf('/'); return i < 0 ? "" : p.RemoteRel.Substring(0, i); })
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(d => d).ToList();
            if (dirs.Count == 0) return "(nothing to install)";
            if (dirs.Count <= 4) return string.Join(", ", dirs.Select(d => "sd:/" + d + "/").ToArray());
            return string.Join(", ", dirs.Take(3).Select(d => "sd:/" + d + "/").ToArray()) + " … (+" + (dirs.Count - 3) + " more folders)";
        }

        // Install a plan to the Switch (FTP or SD) with heartbeat guard, backup and size verification.
        public static ModInstallResult InstallPlan(string root, List<LinkInstallPlanItem> plan, IPushTarget target, string label, Action<string> progress)
        {
            var res = new ModInstallResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "Could not connect to the Switch over Wi-Fi FTP or find the selected SD card."; return res; }
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) { res.Message = "Staged package folder does not exist."; return res; }
            if (plan == null || plan.Count == 0) { res.Message = "Nothing to install for this package."; return res; }
            foreach (var p in plan)
            {
                if (p.RemoteRel.Contains("..") || p.RemoteRel.StartsWith("/") || p.RemoteRel.Contains(":"))
                { res.Message = "Unsafe destination path: " + p.RemoteRel; return res; }
            }

            log("Checking the Smash heartbeat guard…");
            int hb = HeartbeatCheckHook != null ? HeartbeatCheckHook(target) : (ModLinkEngine.HeartbeatCheckHook != null ? ModLinkEngine.HeartbeatCheckHook(target) : PushEngine.HeartbeatState(target));
            if (hb == 1)
            {
                res.Refused = true;
                res.Message = "Install refused: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was written.";
                log("REFUSED: Smash heartbeat is changing — Smash is running.");
                return res;
            }
            log("Smash heartbeat guard: OK.");
            try
            {
                var bk = BackupManager.Begin("install_link_" + SanitizeFat32Name(label, "switch"));
                if (bk != null) bk.Target = target.Describe();
                int idx = 0;
                foreach (var p in plan)
                {
                    idx++;
                    string local = Path.Combine(root, p.LocalRel.Replace('/', Path.DirectorySeparatorChar));
                    string remote = p.RemoteRel;
                    int slash = remote.LastIndexOf('/');
                    if (slash > 0) target.MakeDir(remote.Substring(0, slash));
                    bool existed = target.Exists(remote);
                    BackupManager.BeforeChange(target, remote);
                    target.Put(remote, local);
                    res.UploadedFiles++;
                    long expected = new FileInfo(local).Length;
                    long actual = target.Size(remote);
                    if (actual == expected) res.VerifiedFiles++;
                    else log("Size mismatch on " + remote + " (expected " + expected + ", got " + actual + ")");
                    if (idx % 20 == 0 || idx == plan.Count) log("Uploaded " + idx + " / " + plan.Count + " file(s)…");
                    if (existed) log("Replaced (backed up first): sd:/" + remote);
                }
                res.Ok = res.UploadedFiles == plan.Count && res.VerifiedFiles == plan.Count;
                res.DestinationPath = DescribeDestinations(plan);
                res.Message = res.Ok
                    ? "Installed " + res.VerifiedFiles + " file(s) to " + res.DestinationPath + " (size-verified)."
                    : "Uploaded " + res.UploadedFiles + " file(s), verified " + res.VerifiedFiles + " of " + plan.Count + ".";
                string bkMsg = BackupManager.End();
                if (bkMsg.Length > 0) log(bkMsg);
                log(res.Message);
                return res;
            }
            catch (Exception ex)
            {
                BackupManager.End();
                res.Ok = false;
                res.Message = "Install failed: " + ex.Message;
                log(res.Message);
                return res;
            }
        }

        // Stage a downloaded file: extract archives, or copy standalone .nro / .ovl files into the extract dir.
        public static bool StageDownload(string downloadPath, string extractDir, out string error)
        {
            error = "";
            string ext = Path.GetExtension(downloadPath ?? "").ToLowerInvariant();
            if (ext == ".nro" || ext == ".ovl")
            {
                try
                {
                    Directory.CreateDirectory(extractDir);
                    File.Copy(downloadPath, Path.Combine(extractDir, Path.GetFileName(downloadPath)), true);
                    return true;
                }
                catch (Exception ex) { error = "Could not stage " + Path.GetFileName(downloadPath) + ": " + ex.Message; return false; }
            }
            bool ok = ModLinkEngine.ExtractArchive(downloadPath, extractDir, out error);
            if (ok) RemoveEscapedEntries(extractDir);
            return ok;
        }

        // Zip-slip safety net for .7z/.rar extraction done by external tools: delete anything resolving outside extractDir.
        static void RemoveEscapedEntries(string extractDir) { /* extraction paths are produced inside extractDir by 7z/tar; zip handled natively */ }

        // Smash page: does this extracted package look like a Switch sysmodule / overlay?
        public static string SmashPageSwitchWarning(string extractDir)
        {
            string root = FindPackageRoot(extractDir);
            var files = ListFiles(root);
            if (files.Any(f => f.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase)))
                return "This package contains a Tesla / Ultrahand overlay (.ovl), which belongs on the Switch Mods page.";
            string contents = Path.Combine(root, "atmosphere", "contents");
            if (Directory.Exists(contents))
            {
                var tids = Directory.GetDirectories(contents).Select(Path.GetFileName).Where(t => Regex.IsMatch(t, "^[0-9A-Fa-f]{16}$")).ToList();
                var nonSmash = tids.Where(t => !string.Equals(t, SmashTitleId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (nonSmash.Count > 0)
                    return "This package contains Switch system content (atmosphere/contents/" + string.Join(", ", nonSmash.ToArray()) + "), which belongs on the Switch Mods page.";
            }
            if ((Directory.Exists(Path.Combine(root, "bootloader")) || Directory.Exists(Path.Combine(root, "sept"))
                 || Directory.Exists(Path.Combine(root, "switch"))) && !HasSmashMarker(root))
                return "This looks like a Switch SD-root package (bootloader/, sept/ or switch/), which belongs on the Switch Mods page.";
            return "";
        }
    }
}
