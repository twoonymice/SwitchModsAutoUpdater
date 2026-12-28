// v1.2.0: Switch firmware (HOS) + Super Smash Bros. Ultimate version detection, official-version list
// from sources_catalog.json, and real Compatibility-column evaluation.
// console_info.txt is written locally on the SD card by SwitchUpdater.ovl (no network on the Switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class ConsoleVersions
    {
        public string Hos = "";          // detected / overridden Switch firmware, e.g. 23.6.0
        public string HosSource = "";    // where it came from
        public string Ams = "";          // Atmosphère version reported by the overlay
        public string ConsoleInfoTime = "";
        public string Ssbu = "";
        public string SsbuSource = "";
        public string OfficialHos = "";  // latest official versions from sources_catalog.json
        public string OfficialSsbu = "";
        public List<string> Log = new List<string>();

        public bool HosNewerAvailable { get { var c = ReleaseChecker.Compare(Hos, OfficialHos); return Hos.Length > 0 && OfficialHos.Length > 0 && c != null && c < 0; } }
        public bool SsbuNewerAvailable { get { var c = ReleaseChecker.Compare(Ssbu, OfficialSsbu); return Ssbu.Length > 0 && OfficialSsbu.Length > 0 && c != null && c < 0; } }

        public string HosBadge()
        {
            if (Hos.Length == 0) return "Switch firmware: unknown";
            if (HosNewerAvailable) return "Switch firmware: " + Hos + " → " + OfficialHos + " available";
            return "Switch firmware: " + Hos;
        }
        public string SsbuBadge()
        {
            if (Ssbu.Length == 0) return "SSBU version: unknown";
            if (SsbuNewerAvailable) return "SSBU version: " + Ssbu + " → " + OfficialSsbu + " available";
            return "SSBU version: " + Ssbu;
        }
    }

    public static class ConsoleVersionDetector
    {
        public const string ConsoleInfoPath = "ultimate/autoupdater/console_info.txt";

        static string Clean(string v)
        {
            var m = Regex.Match(v ?? "", @"\d+(?:\.\d+)+");
            return m.Success ? m.Value : "";
        }

        static string Kv(string text, string key)
        {
            var m = Regex.Match(text ?? "", @"^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Top-level value from installed_versions.json ("firmware" / "ssbu"), ignoring the components array.
        static string InstalledTopLevel(string key)
        {
            try
            {
                string p = EmulatorModeV200.StatePath("installed_versions.json", Path.Combine(Program.BaseDir, "installed_versions.json"));
                if (!File.Exists(p)) return "";
                string j = File.ReadAllText(p);
                int ci = j.IndexOf("\"components\"", StringComparison.Ordinal);
                if (ci > 0) j = j.Substring(0, ci);
                return Clean(JsonLite.Str(j, key));
            }
            catch { return ""; }
        }

        public static void LoadOfficial(ConsoleVersions cv)
        {
            try
            {
                if (!File.Exists(Catalog.Path_)) return;
                string j = File.ReadAllText(Catalog.Path_);
                var m = Regex.Match(j, "\"official_versions\"\\s*:\\s*\\{([^}]*)\\}");
                if (!m.Success) return;
                cv.OfficialHos = Clean(JsonLite.Str(m.Groups[1].Value, "hos"));
                cv.OfficialSsbu = Clean(JsonLite.Str(m.Groups[1].Value, "ssbu"));
            }
            catch { }
        }

        // Priority: Settings override > console_info.txt written by the overlay > installed_versions.json.
        public static ConsoleVersions Detect(ISwitchFs fs)
        {
            var cv = new ConsoleVersions();
            LoadOfficial(cv);
            var st = AppSettings.Load();

            string infoHos = "", infoAms = "", infoTime = "";
            if (fs != null)
            {
                try
                {
                    byte[] b = fs.ReadBytes(ConsoleInfoPath, 4096);
                    if (b != null && b.Length > 0)
                    {
                        string t = Encoding.UTF8.GetString(b);
                        infoHos = Clean(Kv(t, "hos_version"));
                        infoAms = Clean(Kv(t, "ams_version"));
                        infoTime = Kv(t, "timestamp");
                    }
                }
                catch { }
            }
            cv.Ams = infoAms;
            cv.ConsoleInfoTime = infoTime;

            var usbV210 = fs as UsbBridgeFsV210;   // v2.1.0: live versions from the USB Bridge
            var liveV210 = usbV210 != null ? usbV210.Client.LastInfo : null;
            string liveHosV210 = liveV210 != null ? Clean(liveV210.Fw) : "";
            if (liveV210 != null && Clean(liveV210.Ams).Length > 0) cv.Ams = Clean(liveV210.Ams);
            string ovHos = Clean(st.SwitchFwOverride);
            if (ovHos.Length > 0) { cv.Hos = ovHos; cv.HosSource = "Settings override"; }
            else if (liveHosV210.Length > 0) { cv.Hos = liveHosV210; cv.HosSource = "USB Bridge"; }
            else if (infoHos.Length > 0) { cv.Hos = infoHos; cv.HosSource = "console_info.txt from SwitchUpdater.ovl" + (infoTime.Length > 0 ? " (" + infoTime + ")" : ""); }
            else
            {
                string iv = InstalledTopLevel("firmware");
                if (iv.Length > 0) { cv.Hos = iv; cv.HosSource = "installed_versions.json"; }
            }

            string ovSsbu = Clean(st.SsbuOverride);
            if (ovSsbu.Length > 0) { cv.Ssbu = ovSsbu; cv.SsbuSource = "Settings override"; }
            else
            {
                string iv = InstalledTopLevel("ssbu");
                if (iv.Length > 0) { cv.Ssbu = iv; cv.SsbuSource = "installed_versions.json"; }
            }

            cv.Log.Add("Switch firmware: " + (cv.Hos.Length > 0 ? cv.Hos + " (source: " + cv.HosSource + ")" : "unknown — open SwitchUpdater.ovl on the Switch once, or set it in Settings") +
                       (cv.Ams.Length > 0 ? "; Atmosphère " + cv.Ams + " reported by overlay" : "") +
                       (cv.OfficialHos.Length > 0 ? "; latest official HOS in sources_catalog.json: " + cv.OfficialHos : ""));
            cv.Log.Add("SSBU version: " + (cv.Ssbu.Length > 0 ? cv.Ssbu + " (source: " + cv.SsbuSource + ")" : "unknown — set it in Settings") +
                       (cv.OfficialSsbu.Length > 0 ? "; latest official SSBU in sources_catalog.json: " + cv.OfficialSsbu : ""));
            if (cv.HosNewerAvailable) cv.Log.Add("Nintendo has released a newer Switch firmware (" + cv.OfficialHos + "). Hold off on updating Switch firmware until Atmosphère, Hekate, sys-patch, and nx-ovlloader all officially support it.");
            if (cv.SsbuNewerAvailable) cv.Log.Add("A newer SSBU game update (" + cv.OfficialSsbu + ") is listed. Smash plugins may need updates for it.");
            return cv;
        }
    }

    // ---------------- Compatibility column ----------------
    public static class CompatEvaluator
    {
        class ReleaseInfo { public string Tag = "", Name = "", Body = ""; public bool Ok = false; }
        static readonly Dictionary<string, ReleaseInfo> RelCache = new Dictionary<string, ReleaseInfo>(StringComparer.OrdinalIgnoreCase);

        static ReleaseInfo Release(string repo)
        {
            lock (RelCache) { ReleaseInfo c; if (RelCache.TryGetValue(repo, out c)) return c; }
            var ri = new ReleaseInfo();
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var latest = ReleaseChecker.Latest(repo);   // handles API rate limits via the public releases/latest redirect
                string tag = latest[0];
                if (tag.Length > 0)
                {
                    ri.Tag = tag;
                    string url = "https://github.com/" + repo + "/releases/tag/" + Uri.EscapeDataString(tag);
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "SwitchModsAutoUpdater"; req.Timeout = 12000;
                    using (var r = req.GetResponse())
                    using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    {
                        string html = sr.ReadToEnd();
                        int i = html.IndexOf("markdown-body", StringComparison.Ordinal);
                        string part = i >= 0 ? html.Substring(i) : html;
                        int end = part.IndexOf("<details", StringComparison.Ordinal);
                        ri.Body = HtmlToText(part);
                        ri.Ok = true;
                    }
                }
            }
            catch { }
            lock (RelCache) { RelCache[repo] = ri; }
            return ri;
        }

        static string HtmlToText(string html)
        {
            string t = Regex.Replace(html ?? "", @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"<br\s*/?>|</p>|</li>|</h\d>|</pre>|</div>", "\n", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, "<[^>]+>", " ");
            return System.Net.WebUtility.HtmlDecode(t);
        }

        // Highest HOS firmware mentioned in release notes near a support keyword.
        public static string GetSupportedHosForRepo(string repo)
        {
            if (string.IsNullOrEmpty(repo)) return "";
            var ri = Release(repo);
            return ri.Ok ? SupportedHosFromNotes(ri.Name + "\n" + ri.Body) : "";
        }

        public static string SupportedHosFromNotes(string notes)
        {
            if (string.IsNullOrEmpty(notes)) return "";
            string best = "";
            foreach (Match m in Regex.Matches(notes, @"(?i)(?:support(?:s|ed)?(?:\s+booting)?|firmware|HOS)[^\d\n]{0,40}?(\d{1,2}\.\d\.\d)"))
            {
                string v = m.Groups[1].Value;
                int major; int.TryParse(v.Split('.')[0], out major);
                if (major < 1 || major > 40) continue;
                if (best.Length == 0 || (ReleaseChecker.Compare(v, best) ?? 0) > 0) best = v;
            }
            return best;
        }

        static string Fw(ConsoleVersions cv) { return cv.Hos.Length > 0 ? "FW " + cv.Hos : "FW unknown"; }

        // Returns the compatibility text for a row (never empty).
        public static string Evaluate(ComponentRow row, DetectedComponent c, ConsoleVersions cv, bool queryGitHub)
        {
            string id = c != null && c.Entry != null ? c.Entry.Id : "";
            string name = (row.Component ?? "").ToLowerInvariant();
            string cat = c != null ? (c.Category ?? "") : (row.Category ?? "");
            string installed = row.Installed ?? "";
            string latest = row.Latest ?? "";
            bool isSmashPlugin = cat == "Smash Plugin";
            bool isSmashData = cat == "Smash Data";
            bool isArcMod = row.IsCosmeticMod || cat == "Cosmetic Mod" || cat == "Moveset Mod" || cat == "Stage / Audio Mod";
            string ssbuVer = (cv != null && cv.Ssbu.Length > 0) ? cv.Ssbu : "13.0.5";

            // --- Shared Smash plugin ABI rules ---
            if (id == "param-hook" || name.Contains("param-hook") || name.Contains("param_hook"))
            {
                string tag = Regex.Match(installed + " " + latest, @"\d+\.\d+\.\d+").Value;
                if (cv.Ssbu.Length == 0) return "param-hook is versioned per SSBU patch — set the SSBU version in Settings";
                if (tag == cv.Ssbu) return "Matches SSBU " + cv.Ssbu + " (param-hook builds are tagged with the SSBU version)";
                if (tag.Length > 0) return "param-hook " + tag + " is built for SSBU " + tag + " — console has SSBU " + cv.Ssbu + "; use the " + cv.Ssbu + " build";
                return "param-hook must match SSBU " + cv.Ssbu;
            }
            if (id == "pia-manager" || name.Contains("pia manager") || name.Contains("pia-manager") || name.Contains("pia_manager"))
            {
                var mv = Regex.Match(installed, @"(\d+)\.");
                string api = mv.Success ? "API v" + mv.Groups[1].Value : "API version unknown";
                string extra = "";
                var lv = Regex.Match(latest, @"(\d+)\.");
                if (mv.Success && lv.Success && mv.Groups[1].Value != lv.Groups[1].Value)
                    extra = " — latest release is API v" + lv.Groups[1].Value + "; plugins built for API v" + mv.Groups[1].Value + " need a matching build";
                return "SSBU " + ssbuVer + " (libssbu_pia_manager " + api + " shared ABI" + extra + ")";
            }
            if (id == "imgui-smash" || name.Contains("imgui"))
            {
                return "SSBU " + ssbuVer + " (libimgui_smash shared ABI — keep imgui-smash and plugins in sync)";
            }

            // --- Release notes mentioning supported HOS ---
            string supported = "";
            if (queryGitHub && c != null && c.Repo.Length > 0 && row.StatusKind != "error" && cat == "CFW")   // release-note HOS support is meaningful for Atmosphère / Hekate
            {
                var ri = Release(c.Repo);
                if (ri.Ok) supported = SupportedHosFromNotes(ri.Name + "\n" + ri.Body);
            }
            bool fwKnown = cv.Hos.Length > 0;
            if (supported.Length > 0 && fwKnown)
            {
                var cmp = ReleaseChecker.Compare(supported, cv.Hos);
                if (cmp != null && cmp >= 0) return "Compatible (" + Fw(cv) + ") — latest release notes list HOS support up to " + supported;
                return "Latest release notes list HOS support up to " + supported + " — console is " + Fw(cv) + "; verify before updating";
            }

            if (cat == "CFW" || cat == "Patches")
            {
                if (cv.HosNewerAvailable)
                    return "Newer Switch FW " + cv.OfficialHos + " is out — update Atmosphère, Hekate and patches before installing it";
                if (row.StatusKind == "update") return "Verify " + Fw(cv) + " compatibility before updating" + (cv.Ams.Length > 0 && cat == "Patches" ? " (Atmosphère " + cv.Ams + ")" : "");
                return fwKnown ? "Compatible (" + Fw(cv) + ")" + (supported.Length == 0 ? "" : "") : "Switch FW unknown — open SwitchUpdater.ovl once or set it in Settings";
            }
            if (isArcMod)
            {
                if (cv.SsbuNewerAvailable) return "SSBU " + ssbuVer + " (newer SSBU " + cv.OfficialSsbu + " available — verify ARCropolis mod support)";
                if (cat == "Moveset Mod" || row.Section == SectionMap.Moveset)
                    return "SSBU " + ssbuVer + " — moveset/param check";
                return "SSBU " + ssbuVer + " (ARCropolis)";
            }
            if (isSmashData)
            {
                if (cv.SsbuNewerAvailable) return "SSBU " + ssbuVer + " (newer SSBU " + cv.OfficialSsbu + " available — verify Smash data)";
                return "SSBU " + ssbuVer;
            }
            if (isSmashPlugin)
            {
                if (cv.SsbuNewerAvailable) return "SSBU " + ssbuVer + " — newer SSBU " + cv.OfficialSsbu + " is out; check plugin ABI support before updating Smash";
                if (row.StatusKind == "update") return "SSBU " + ssbuVer + " (Skyline / PIA / imgui-smash ABI — verify before updating)";
                return "SSBU " + ssbuVer + " (Skyline / PIA / imgui-smash ABI)";
            }
            // Sysmodules, overlays, homebrew apps
            if (row.StatusKind == "update") return "Verify " + Fw(cv) + (cv.Ams.Length > 0 ? " / Atmosphère " + cv.Ams : "") + " compatibility before updating";
            if (row.StatusKind == "error") return row.Compat;
            return fwKnown ? "Compatible (" + Fw(cv) + ")" : "Switch FW unknown — open SwitchUpdater.ovl once or set it in Settings";
        }

        public static void Apply(List<ComponentRow> rows, ScanResult scan, ConsoleVersions cv, bool queryGitHub)
        {
            foreach (var row in rows)
            {
                try
                {
                    var c = scan.Components.FirstOrDefault(x => string.Equals(x.Name, row.Component, StringComparison.OrdinalIgnoreCase));
                    string t = Evaluate(row, c, cv, queryGitHub);
                    if (!string.IsNullOrEmpty(t)) row.Compat = t;
                }
                catch { }
                if (EmulatorModeV200.On) EmulatorModeV200.Decorate(row);   // v2.0.0
            }
        }
    }
}
