// v1.8.0: Unified SwitchUpdater.ovl / HUD companion version checker (twoonymice/SwitchUpdaterOverlay)
// and one-click sanitized Export Diagnostics Bundle (.zip) with strict credential/PII scrubbing.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    public sealed class CompanionVersionsV180
    {
        public string OvlVersion = "";
        public string HudVersion = "";
        public string Source = "";
        public DateTime FetchedUtc = DateTime.MinValue;
        public bool Ok { get { return !string.IsNullOrEmpty(OvlVersion) || !string.IsNullOrEmpty(HudVersion); } }
    }

    public static class CompanionVersionCheckerV180
    {
        public const string Repo = "twoonymice/SwitchUpdaterOverlay";
        public const string VersionJsonUrl = "https://raw.githubusercontent.com/twoonymice/SwitchUpdaterOverlay/main/version.json";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/twoonymice/SwitchUpdaterOverlay/releases/latest";

        static readonly object gate = new object();
        static CompanionVersionsV180 cached = null;
        public static Func<string, string> FetchHookForTest = null;

        public static void ClearCacheForTest() { lock (gate) cached = null; }

        public static CompanionVersionsV180 ParseVersionJson(string json, string source)
        {
            var res = new CompanionVersionsV180 { Source = source ?? "version.json", FetchedUtc = DateTime.UtcNow };
            if (string.IsNullOrWhiteSpace(json)) return res;
            try
            {
                var ser = new JavaScriptSerializer();
                var d = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (d == null) return res;
                object v;
                if (d.TryGetValue("ovl", out v) && v != null) res.OvlVersion = NormalizeVer(v.ToString());
                if (d.TryGetValue("hud", out v) && v != null) res.HudVersion = NormalizeVer(v.ToString());
                if (string.IsNullOrEmpty(res.OvlVersion) && d.TryGetValue("tag_name", out v) && v != null)
                    res.OvlVersion = NormalizeVer(v.ToString());
            }
            catch { }
            return res;
        }

        public static string NormalizeVer(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            var m = Regex.Match(s, @"(\d+\.\d+\.\d+)");
            return m.Success ? m.Groups[1].Value : s;
        }

        // Returns <0 if installed < latest, 0 if equal, >0 if installed > latest.
        public static int CompareVersions(string installed, string latest)
        {
            string a = NormalizeVer(installed);
            string b = NormalizeVer(latest);
            if (a.Length == 0 && b.Length == 0) return 0;
            if (a.Length == 0) return -1;
            if (b.Length == 0) return 1;
            Version va, vb;
            if (Version.TryParse(a, out va) && Version.TryParse(b, out vb))
                return va.CompareTo(vb);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static CompanionVersionsV180 GetLatest(bool forceRefresh)
        {
            lock (gate)
            {
                if (!forceRefresh && cached != null && (DateTime.UtcNow - cached.FetchedUtc).TotalMinutes < 30)
                    return cached;
            }
            string raw = FetchString(VersionJsonUrl);
            var parsed = ParseVersionJson(raw, "version.json");
            if (!parsed.Ok)
            {
                string relRaw = FetchString(LatestReleaseApiUrl);
                parsed = ParseVersionJson(relRaw, "github-release");
            }
            if (parsed.Ok) lock (gate) cached = parsed;
            return parsed;
        }

        static string FetchString(string url)
        {
            try
            {
                if (FetchHookForTest != null) return FetchHookForTest(url) ?? "";
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 10000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return ""; }
        }
    }

    public static class DiagnosticsExporterV180
    {
        static readonly Regex RxKeyValueSecret = new Regex(
            @"(?i)(\b(?:password|passwd|pass|pwd|token|secret|api[_-]?key|github[_-]?token|auth(?:orization)?)\s*[:=]\s*)([^\r\n,;""'}]+)",
            RegexOptions.Compiled);
        static readonly Regex RxJsonSecret = new Regex(
            @"(?i)(""(?:password|passwd|pass|pwd|token|secret|api[_-]?key|github[_-]?token|ftpPassword|ftpPass)""\s*:\s*"")([^""]*)("")",
            RegexOptions.Compiled);
        static readonly Regex RxGhToken = new Regex(
            @"\b(?:ghp|gho|ghu|ghs|ghr|github_pat)_[A-Za-z0-9_]{12,}\b",
            RegexOptions.Compiled);
        static readonly Regex RxBearer = new Regex(
            @"(?i)\b(Bearer|Basic)\s+[A-Za-z0-9\-._~+/]+=*",
            RegexOptions.Compiled);
        static readonly Regex RxPrivateIp = new Regex(
            @"\b(?:192\.168\.\d{1,3}\.\d{1,3}|10\.\d{1,3}\.\d{1,3}\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3})\b",
            RegexOptions.Compiled);
        static readonly Regex RxUserPath = new Regex(
            @"(?i)([A-Z]:\\Users\\)([^\\/\r\n""']+)",
            RegexOptions.Compiled);
        static readonly Regex RxFtpUser = new Regex(
            @"(?im)^(\s*user\s*=\s*)(.+)$",
            RegexOptions.Compiled);

        // Strictly scrubs passwords, tokens, FTP credentials, private LAN IPs, and Windows usernames.
        public static string ScrubSensitiveText(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string s = input;
            s = RxJsonSecret.Replace(s, "$1[REDACTED]$3");
            s = RxKeyValueSecret.Replace(s, "$1[REDACTED]");
            s = RxFtpUser.Replace(s, "$1[REDACTED]");
            s = RxGhToken.Replace(s, "[REDACTED_TOKEN]");
            s = RxBearer.Replace(s, "$1 [REDACTED]");
            s = RxPrivateIp.Replace(s, "[REDACTED_IP]");
            s = RxUserPath.Replace(s, "$1[USER]");
            try
            {
                string u = Environment.UserName;
                if (!string.IsNullOrEmpty(u) && u.Length >= 3)
                    s = Regex.Replace(s, Regex.Escape(u), "[USER]", RegexOptions.IgnoreCase);
            }
            catch { }
            return s;
        }

        public static string DefaultZipFileName()
        {
            return "SwitchModsAutoUpdater_Diagnostics_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
        }

        // Writes a sanitized diagnostics .zip to zipPath (staging in a separate temp directory outside zipPath).
        public static bool ExportToPath(string zipPath, string extraLogText, string settingsJsonOverride, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(zipPath)) { error = "Empty output path."; return false; }
            string stageDir = Path.Combine(Path.GetTempPath(), "sua_diag_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(stageDir);

                // 1. diagnostics_summary.txt
                var sum = new StringBuilder();
                sum.AppendLine("Switch Mods Auto-Updater Diagnostics Bundle");
                sum.AppendLine("GeneratedUtc: " + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"));
                sum.AppendLine("AppVersion: " + RemoteSources.AppVersion);
                sum.AppendLine("OS: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (x64)" : " (x86)"));
                sum.AppendLine("CLR: " + Environment.Version);
                sum.AppendLine("ThumbCacheHits: " + ModThumbnailsV161.ThumbCacheHitsForTestV17129);
                sum.AppendLine("ThumbCacheStores: " + ModThumbnailsV161.ThumbCacheStoresForTestV17129);
                sum.AppendLine("BgTexDecodeCompleted: " + BackgroundTexDecodeQueueV180.CompletedCountForTest);
                sum.AppendLine("CompanionRepo: " + CompanionVersionCheckerV180.Repo);
                File.WriteAllText(Path.Combine(stageDir, "diagnostics_summary.txt"), ScrubSensitiveText(sum.ToString()), Encoding.UTF8);

                // 2. sanitized_settings.json (strictly scrubbed)
                string rawSettings = settingsJsonOverride;
                if (rawSettings == null)
                {
                    try
                    {
                        string cfg = Path.Combine(Program.BaseDir ?? ".", "settings.json");
                        if (File.Exists(cfg)) rawSettings = File.ReadAllText(cfg, Encoding.UTF8);
                    }
                    catch { rawSettings = ""; }
                }
                File.WriteAllText(Path.Combine(stageDir, "sanitized_settings.json"), ScrubSensitiveText(rawSettings ?? "{}"), Encoding.UTF8);

                // 3. sanitized_logs.txt (strictly scrubbed)
                string rawLogs = extraLogText ?? "";
                if (rawLogs.Length == 0)
                {
                    try
                    {
                        string logDir = Path.Combine(Program.BaseDir ?? ".", "logs");
                        if (Directory.Exists(logDir))
                        {
                            var sbLog = new StringBuilder();
                            foreach (string lf in Directory.GetFiles(logDir, "*.log"))
                            {
                                sbLog.AppendLine("=== " + Path.GetFileName(lf) + " ===");
                                string txt = File.ReadAllText(lf, Encoding.UTF8);
                                if (txt.Length > 32768) txt = txt.Substring(txt.Length - 32768);
                                sbLog.AppendLine(txt);
                            }
                            rawLogs = sbLog.ToString();
                        }
                    }
                    catch { }
                }
                File.WriteAllText(Path.Combine(stageDir, "sanitized_logs.txt"), ScrubSensitiveText(rawLogs), Encoding.UTF8);

                string outDir = Path.GetDirectoryName(Path.GetFullPath(zipPath));
                if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
                if (File.Exists(zipPath)) File.Delete(zipPath);
                ZipFile.CreateFromDirectory(stageDir, zipPath, CompressionLevel.Optimal, false);
                return File.Exists(zipPath);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            }
        }
    }
}
