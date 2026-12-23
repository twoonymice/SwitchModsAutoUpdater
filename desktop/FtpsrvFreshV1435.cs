// v1.4.35: fresh official ftpsrv sysmodule helper for the "How to Connect?" dialog.
//  - Resolves the latest ITotalJustice/ftpsrv GitHub release and picks the Switch sysmodule asset (switch_sysmod.zip;
//    falls back to any asset whose name contains "sysmod").
//  - "Install ftpsrv to SD Card": extracts atmosphere/contents/420000000000011B/... onto a local Switch SD card root
//    (detected, or chosen by the user). Stock upstream files only; an existing sd:/config/ftpsrv/config.ini is never touched.
//  - "Download ftpsrv Zip": saves the zip plus a ready-to-copy extracted folder into a user-chosen folder.
//  - Runs on a background thread; progress is reported back to the dialog. No credentials are read or written.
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
    public static class FtpsrvFreshV1435
    {
        public const string LatestReleaseApi = "https://api.github.com/repos/ITotalJustice/ftpsrv/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/ITotalJustice/ftpsrv/releases/latest";
        public const string SysmoduleTitleId = "420000000000011B";
        public const string InstallButtonText = "Install ftpsrv to SD Card";
        public const string DownloadButtonText = "Download ftpsrv Zip";

        // Test hooks (null in normal use)
        public static Func<string, byte[]> HttpBytesHookForTest = null;          // url -> bytes (JSON or zip)
        public static Func<string> SdRootHookForTest = null;                      // detected local SD root ("" = none)
        public static Func<string> FolderPickerHookForTest = null;                // folder chosen by the user
        public static Action<string> OpenUrlHookForTest = null;                   // captures link clicks

        public class ReleaseInfo
        {
            public string Tag = "";
            public string AssetName = "";
            public string AssetUrl = "";
        }

        public class Result
        {
            public bool Ok;
            public string Message = "";
            public string Tag = "";
            public List<string> Files = new List<string>();
        }

        static byte[] HttpBytes(string url)
        {
            if (HttpBytesHookForTest != null) return HttpBytesHookForTest(url);
            if (GitHubApiCacheV169.IsGitHubApi(url)) return GitHubApiCacheV169.GetBytes(url, 30000);   // v1.6.9
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 30000; req.ReadWriteTimeout = 60000;
            req.Accept = url.Contains("api.github.com") ? "application/vnd.github+json" : "*/*";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        public static ReleaseInfo ParseLatest(string json)
        {
            var ri = new ReleaseInfo();
            if (string.IsNullOrEmpty(json)) return ri;
            var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            if (tag.Success) ri.Tag = tag.Groups[1].Value;
            // Walk asset objects: pair "name" with "browser_download_url".
            var assets = new List<KeyValuePair<string, string>>();
            foreach (Match m in Regex.Matches(json, "\\{[^{}]*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"[^{}]*?\\}", RegexOptions.Singleline))
            {
                var nm = Regex.Match(m.Value, "\"name\"\\s*:\\s*\"([^\"]+)\"");
                if (nm.Success) assets.Add(new KeyValuePair<string, string>(nm.Groups[1].Value, m.Groups[1].Value.Replace("\\/", "/")));
            }
            if (assets.Count == 0)
            {
                foreach (Match m in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
                {
                    string u = m.Groups[1].Value.Replace("\\/", "/");
                    assets.Add(new KeyValuePair<string, string>(u.Substring(u.LastIndexOf('/') + 1), u));
                }
            }
            var pick = assets.FirstOrDefault(a => a.Key.Equals("switch_sysmod.zip", StringComparison.OrdinalIgnoreCase));
            if (pick.Key == null) pick = assets.FirstOrDefault(a => a.Key.IndexOf("sysmod", StringComparison.OrdinalIgnoreCase) >= 0 && a.Key.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
            if (pick.Key == null) pick = assets.FirstOrDefault(a => a.Key.IndexOf("sysmodule", StringComparison.OrdinalIgnoreCase) >= 0);
            if (pick.Key != null) { ri.AssetName = pick.Key; ri.AssetUrl = pick.Value; }
            return ri;
        }

        public static ReleaseInfo ResolveLatest()
        {
            string json = Encoding.UTF8.GetString(HttpBytes(LatestReleaseApi));
            var ri = ParseLatest(json);
            if (string.IsNullOrEmpty(ri.AssetUrl)) throw new InvalidOperationException("The latest ftpsrv release has no Switch sysmodule zip.");
            return ri;
        }

        public static byte[] DownloadLatestZip(out ReleaseInfo info)
        {
            info = ResolveLatest();
            byte[] zip = HttpBytes(info.AssetUrl);
            if (zip == null || zip.Length < 4 || zip[0] != 'P' || zip[1] != 'K') throw new InvalidOperationException("The downloaded ftpsrv file is not a zip.");
            return zip;
        }

        static string SafeJoin(string root, string rel)
        {
            string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', '\\')));
            string rootFull = Path.GetFullPath(root);
            if (!rootFull.EndsWith("\\")) rootFull += "\\";
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unsafe path in zip: " + rel);
            return full;
        }

        // Extracts the sysmodule zip into root (SD root or a folder). Returns written relative file paths.
        public static List<string> ExtractZip(byte[] zip, string root)
        {
            var written = new List<string>();
            Directory.CreateDirectory(root);
            using (var ms = new MemoryStream(zip))
            using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                bool hasSys = za.Entries.Any(e => e.FullName.Replace('\\', '/').StartsWith("atmosphere/contents/" + SysmoduleTitleId + "/", StringComparison.OrdinalIgnoreCase) && e.Name.Length > 0);
                if (!hasSys) throw new InvalidOperationException("The ftpsrv zip does not contain atmosphere/contents/" + SysmoduleTitleId + "/.");
                foreach (var e in za.Entries)
                {
                    string rel = e.FullName.Replace('\\', '/');
                    if (rel.Length == 0) continue;
                    string dest = SafeJoin(root, rel);
                    if (rel.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                    // Never overwrite a user's own ftpsrv login config.
                    if (rel.Equals("config/ftpsrv/config.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(dest)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var src = e.Open())
                    using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write)) src.CopyTo(fs);
                    written.Add(rel);
                }
            }
            return written;
        }

        public static string DetectLocalSdRoot()
        {
            if (SdRootHookForTest != null) return SdRootHookForTest() ?? "";
            try { return OpenSdCard.FindLocalSdRoot(AppSettings.Load(), null) ?? ""; } catch { return ""; }
        }

        public static Result InstallToSd(string sdRoot, Action<string> progress)
        {
            var res = new Result();
            try
            {
                if (string.IsNullOrWhiteSpace(sdRoot) || !Directory.Exists(sdRoot)) { res.Message = "No SD card folder selected."; return res; }
                if (progress != null) progress("Finding the latest ftpsrv release…");
                ReleaseInfo info;
                if (progress != null) progress("Downloading the latest ftpsrv sysmodule…");
                byte[] zip = DownloadLatestZip(out info);
                res.Tag = info.Tag;
                if (progress != null) progress("Extracting ftpsrv " + info.Tag + " to " + sdRoot + "…");
                res.Files = ExtractZip(zip, sdRoot);
                string exe = Path.Combine(sdRoot, "atmosphere", "contents", SysmoduleTitleId, "exefs.nsp");
                res.Ok = File.Exists(exe);
                res.Message = res.Ok
                    ? "Installed ftpsrv " + info.Tag + " sysmodule to " + sdRoot + " (" + res.Files.Count + " files). Reboot the Switch into Atmosphère, then click Check for Updates."
                    : "ftpsrv exefs.nsp was not written to " + sdRoot + ".";
            }
            catch (Exception ex) { res.Ok = false; res.Message = "ftpsrv install failed: " + ex.Message; }
            return res;
        }

        public static Result DownloadToFolder(string folder, Action<string> progress)
        {
            var res = new Result();
            try
            {
                if (string.IsNullOrWhiteSpace(folder)) { res.Message = "No folder selected."; return res; }
                Directory.CreateDirectory(folder);
                if (progress != null) progress("Downloading the latest ftpsrv sysmodule zip…");
                ReleaseInfo info;
                byte[] zip = DownloadLatestZip(out info);
                res.Tag = info.Tag;
                string zipPath = Path.Combine(folder, "ftpsrv-" + (string.IsNullOrEmpty(info.Tag) ? "latest" : info.Tag) + "-switch_sysmod.zip");
                File.WriteAllBytes(zipPath, zip);
                string copyDir = Path.Combine(folder, "ftpsrv-" + (string.IsNullOrEmpty(info.Tag) ? "latest" : info.Tag) + "-sd-card");
                if (progress != null) progress("Extracting a ready-to-copy SD card folder…");
                res.Files = ExtractZip(zip, copyDir);
                res.Ok = File.Exists(zipPath);
                res.Message = "Saved " + Path.GetFileName(zipPath) + " and a ready-to-copy folder (" + Path.GetFileName(copyDir) + "\\atmosphere\\...) to " + folder + ". Copy the atmosphere folder onto your Switch SD card root.";
            }
            catch (Exception ex) { res.Ok = false; res.Message = "ftpsrv download failed: " + ex.Message; }
            return res;
        }

        public static void OpenReleasesPage()
        {
            if (OpenUrlHookForTest != null) { OpenUrlHookForTest(ReleasesPageUrl); return; }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ReleasesPageUrl) { UseShellExecute = true }); } catch { }
        }
    }
}
