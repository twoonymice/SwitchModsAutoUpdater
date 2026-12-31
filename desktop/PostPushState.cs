// v1.4.7: remembers what was pushed to the Switch (release tag + SHA-256 of each pushed file) in installed_versions.json
// ("pushed_releases" array), and which items are waiting for a Switch reboot in the current session.
// Fixes false "Update available" for SwitchUpdater.ovl / libswitch_updater_hud.nro, whose embedded binary version (1.4.0)
// differs from the app release tag (v1.4.7), and shows "Updated — reboot Switch" right after a push.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class PushedFileRecord
    {
        public string Rel = "", Sha256 = "";
        public long Size = -1;
    }

    public class PushedReleaseRecord
    {
        public string Name = "", Tag = "", PushedAt = "";
        public bool RebootPending = false;   // v1.4.9: persisted "reboot_pending" (survives app restarts)
        public List<PushedFileRecord> Files = new List<PushedFileRecord>();
    }

    public static class PostPushState
    {
        public const string RebootStatus = "Updated — reboot Switch";
        public static string StorePathOverride = null;   // tests
        static readonly object Gate = new object();
        static readonly HashSet<string> PendingReboot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, string> LatestTagHookForTest = null;
        // v1.4.9: tests supply the latest release JSON (GitHub releases/latest shape) instead of contacting GitHub.
        public static Func<string, string> ReleaseJsonHookForTest = null;
        static readonly Dictionary<string, Dictionary<string, string>> DigestCache = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public const string OvlRel = "switch/.overlays/SwitchUpdater.ovl";
        public const string HudRel = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libswitch_updater_hud.nro";

        // Returns "SwitchUpdater.ovl" / "libswitch_updater_hud.nro" for the app's own overlay / HUD rows, else "".
        public static string SwitchUpdaterAssetFor(ComponentRow row)
        {
            if (row == null) return "";
            string id = (row.CatalogId ?? "").ToLowerInvariant();
            string n = (row.Component ?? "").ToLowerInvariant();
            if (id == "switchupdater-hud" || n.Contains("hud")) return "libswitch_updater_hud.nro";
            if (id == "switchupdater-ovl" || n.Contains("switchupdater") || n.Contains("switch mods auto-updater overlay")) return "SwitchUpdater.ovl";
            return "";
        }

        static string FetchReleaseJson(string repo)
        {
            if (ReleaseJsonHookForTest != null) return ReleaseJsonHookForTest(repo) ?? "";
            try
            {
                return GitHubApiCacheV169.GetString("https://api.github.com/repos/" + repo + "/releases/latest", 20000);   // v1.6.9
            }
            catch { return ""; }
        }

        // v1.4.9: SHA-256 digests ("sha256:...") of the assets of the latest release, keyed by asset name (lowercase).
        // Empty when GitHub is unreachable or the API omits "digest" (caller then falls back to tag comparison).
        public static Dictionary<string, string> LatestAssetDigests(string repo)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(repo)) return map;
            lock (DigestCache) { Dictionary<string, string> c; if (DigestCache.TryGetValue(repo, out c)) return c; }
            string json = FetchReleaseJson(repo);
            if (json.Length == 0) return map;   // transient failure: don't cache
            foreach (var a in SplitAssetObjects(json))
            {
                string name = JsonLite.Str(a, "name");
                var m = Regex.Match(a, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
                if (name.Length > 0 && m.Success) map[name.ToLowerInvariant()] = m.Groups[1].Value.ToLowerInvariant();
            }
            lock (DigestCache) DigestCache[repo] = map;
            return map;
        }

        public static void ClearDigestCache() { lock (DigestCache) DigestCache.Clear(); }

        // Top-level objects of the "assets" array.
        static List<string> SplitAssetObjects(string json)
        {
            var res = new List<string>();
            var m = Regex.Match(json, "\"assets\"\\s*:\\s*\\[");
            if (!m.Success) return res;
            int depth = 0, start = -1; bool inStr = false;
            for (int i = m.Index + m.Length; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '{') { if (depth == 0) start = i; depth++; }
                else if (ch == '}') { depth--; if (depth == 0 && start >= 0) { res.Add(json.Substring(start, i - start + 1)); start = -1; } }
                else if (ch == ']' && depth == 0) break;
            }
            return res;
        }

        public static string LatestAssetDigest(string repo, string asset)
        {
            string d; return LatestAssetDigests(repo).TryGetValue(asset.ToLowerInvariant(), out d) ? d : "";
        }

        static string HashOnSwitch(ISwitchFs fs, string rel)
        {
            if (fs == null) return "";
            try
            {
                if (!fs.Exists(rel)) return "";
                byte[] b = fs.ReadBytes(rel, 64 * 1024 * 1024);
                return b == null ? "" : AssetStatus.Sha256Of(b);
            }
            catch { return ""; }
        }

        // v1.4.9: compare the actual binary on the Switch with the latest release asset digest.
        // Returns 1 = identical to latest asset, 0 = differs, -1 = cannot tell (no digest / unreadable) -> fall back.
        public static int CompareSwitchUpdaterAsset(ComponentRow row, ISwitchFs fs, bool queryGitHub)
        {
            string asset = SwitchUpdaterAssetFor(row);
            if (asset.Length == 0 || fs == null) return -1;
            string repo = string.IsNullOrEmpty(row.Repo) ? "twoonymice/SwitchModsAutoUpdater" : row.Repo;
            string digest = "";
            if (queryGitHub || ReleaseJsonHookForTest != null) digest = LatestAssetDigest(repo, asset);
            else lock (DigestCache) { Dictionary<string, string> c; string d; if (DigestCache.TryGetValue(repo, out c) && c.TryGetValue(asset, out d)) digest = d; }
            if (digest.Length == 0) return -1;
            string onSwitch = HashOnSwitch(fs, asset == "SwitchUpdater.ovl" ? OvlRel : HudRel);
            if (onSwitch.Length == 0)
            {
                // path differs (custom layout): use the recorded pushed file if it is this asset and still unchanged
                var rec = Find(row.Component);
                if (rec != null)
                    foreach (var f in rec.Files)
                        if (f.Rel.ToLowerInvariant().EndsWith(asset) && f.Sha256.Length > 0 && HashOnSwitch(fs, f.Rel) == f.Sha256) { onSwitch = f.Sha256; break; }
            }
            if (onSwitch.Length == 0) return -1;
            return onSwitch == digest ? 1 : 0;
        }

        public static string StorePath { get { return StorePathOverride ?? EmulatorModeV200.StatePath("installed_versions.json", Path.Combine(Program.BaseDir ?? ".", "installed_versions.json")); } }
        public static void ResetMemoryV200() { lock (Gate) PendingReboot.Clear(); }

        public static string Key(string name) { return ReleaseChecker.Norm(name ?? ""); }

        public static string NormTag(string t)
        {
            t = (t ?? "").Trim();
            if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t.Substring(1);
            return t.ToLowerInvariant();
        }

        // v1.4.9: pending reboot is kept in memory AND persisted as "reboot_pending": true in installed_versions.json (pushed_releases).
        public static void MarkPendingReboot(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            lock (Gate) PendingReboot.Add(Key(name));
            SetPersistedReboot(name, true);
        }
        public static bool IsPendingReboot(string name)
        {
            lock (Gate) if (PendingReboot.Contains(Key(name))) return true;
            try { var r = Find(name); return r != null && r.RebootPending; } catch { return false; }
        }
        // v1.4.9: "I've Rebooted / Dismiss" — clears memory + persisted flag.
        public static void ClearPendingReboot(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            lock (Gate) PendingReboot.Remove(Key(name));
            SetPersistedReboot(name, false);
        }
        public static List<string> PendingRebootNames()
        {
            var names = new List<string>();
            try { foreach (var r in Load()) if (r.RebootPending) names.Add(r.Name); } catch { }
            lock (Gate) foreach (var k in PendingReboot) if (!names.Any(n => Key(n) == k)) names.Add(k);
            return names;
        }

        static void SetPersistedReboot(string name, bool pending)
        {
            try
            {
                lock (Gate)
                {
                    var list = Load();
                    var rec = list.FirstOrDefault(r => Key(r.Name) == Key(name));
                    if (rec == null)
                    {
                        if (!pending) return;
                        rec = new PushedReleaseRecord { Name = name, PushedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
                        list.Add(rec);
                    }
                    if (rec.RebootPending == pending) return;
                    rec.RebootPending = pending;
                    Save(list);
                }
            }
            catch { }
        }
        public static void ClearPendingRebootForTest() { lock (Gate) PendingReboot.Clear(); }
        // v1.4.9: simulates an app restart — forgets the in-memory session flags only (persisted flags stay).
        public static void ForgetSessionPendingRebootForTest() { lock (Gate) PendingReboot.Clear(); }

        // ---------------- persistence in installed_versions.json ----------------
        static string ReadStore()
        {
            try { return File.Exists(StorePath) ? File.ReadAllText(StorePath) : ""; } catch { return ""; }
        }

        public static List<PushedReleaseRecord> Load()
        {
            var list = new List<PushedReleaseRecord>();
            string json = ReadStore();
            if (json.Length == 0) return list;
            foreach (var o in JsonLite.Objects(json, "pushed_releases"))
            {
                var r = new PushedReleaseRecord { Name = JsonLite.Str(o, "name"), Tag = JsonLite.Str(o, "tag"), PushedAt = JsonLite.Str(o, "pushed_at") };
                r.RebootPending = Regex.IsMatch(o, "\"reboot_pending\"\\s*:\\s*true");   // v1.4.9
                foreach (var f in JsonLite.Objects(o, "files"))
                    r.Files.Add(new PushedFileRecord { Rel = JsonLite.Str(f, "path"), Sha256 = JsonLite.Str(f, "sha256").ToLowerInvariant(), Size = ParseLong(NumStr(f, "size")) });
                if (r.Name.Length > 0) list.Add(r);
            }
            return list;
        }

        static string NumStr(string obj, string key)
        {
            var m = Regex.Match(obj, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?[0-9]+)");
            return m.Success ? m.Groups[1].Value : "";
        }
        static long ParseLong(string s) { long v; return long.TryParse(s, out v) ? v : -1; }

        public static PushedReleaseRecord Find(string name)
        {
            string k = Key(name);
            return Load().FirstOrDefault(r => Key(r.Name) == k);
        }

        static string Serialize(List<PushedReleaseRecord> list)
        {
            var sb = new StringBuilder();
            sb.Append("\"pushed_releases\": [");
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                if (i > 0) sb.Append(",");
                sb.Append("\r\n        { \"name\": \"" + JsonLite.Esc(r.Name) + "\", \"tag\": \"" + JsonLite.Esc(r.Tag) + "\", \"pushed_at\": \"" + JsonLite.Esc(r.PushedAt) + "\", \"reboot_pending\": " + (r.RebootPending ? "true" : "false") + ", \"files\": [");
                for (int j = 0; j < r.Files.Count; j++)
                {
                    var f = r.Files[j];
                    if (j > 0) sb.Append(",");
                    sb.Append("\r\n            { \"path\": \"" + JsonLite.Esc(f.Rel) + "\", \"sha256\": \"" + JsonLite.Esc(f.Sha256) + "\", \"size\": " + f.Size + " }");
                }
                sb.Append(r.Files.Count > 0 ? "\r\n        ] }" : "] }");
            }
            sb.Append(list.Count > 0 ? "\r\n    ]" : "]");
            return sb.ToString();
        }

        // Finds the extent of the top-level "pushed_releases" array, or -1.
        static bool FindArray(string json, out int keyStart, out int arrEnd)
        {
            keyStart = -1; arrEnd = -1;
            int depth = 0; bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inStr) { if (ch == '\\') i++; else if (ch == '"') inStr = false; continue; }
                if (ch == '"')
                {
                    if (depth == 1 && string.CompareOrdinal(json, i, "\"pushed_releases\"", 0, 17) == 0)
                    {
                        int a = json.IndexOf('[', i);
                        if (a < 0) return false;
                        int d = 0; bool s2 = false;
                        for (int j = a; j < json.Length; j++)
                        {
                            char c = json[j];
                            if (s2) { if (c == '\\') j++; else if (c == '"') s2 = false; continue; }
                            if (c == '"') { s2 = true; continue; }
                            if (c == '[') d++;
                            else if (c == ']') { d--; if (d == 0) { keyStart = i; arrEnd = j; return true; } }
                        }
                        return false;
                    }
                    inStr = true; continue;
                }
                if (ch == '{' || ch == '[') depth++;
                else if (ch == '}' || ch == ']') depth--;
            }
            return false;
        }

        static void Save(List<PushedReleaseRecord> list)
        {
            lock (Gate)
            {
                string json = ReadStore();
                string block = Serialize(list);
                string outp;
                int ks, ae;
                if (json.Trim().Length == 0) outp = "{\r\n    " + block + "\r\n}\r\n";
                else if (FindArray(json, out ks, out ae)) outp = json.Substring(0, ks) + block + json.Substring(ae + 1);
                else
                {
                    int close = json.LastIndexOf('}');
                    if (close < 0) return;
                    string head = json.Substring(0, close).TrimEnd();
                    bool empty = head.EndsWith("{");
                    outp = head + (empty ? "" : ",") + "\r\n    " + block + "\r\n" + json.Substring(close);
                }
                string tmp = StorePath + ".tmp";
                File.WriteAllText(tmp, outp, new UTF8Encoding(false));
                if (File.Exists(StorePath)) File.Replace(tmp, StorePath, null); else File.Move(tmp, StorePath);
            }
        }

        public static void Record(string name, string tag, List<PushedFileRecord> files)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                var list = Load();
                list.RemoveAll(r => Key(r.Name) == Key(name));
                list.Add(new PushedReleaseRecord { Name = name, Tag = tag ?? "", PushedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Files = files ?? new List<PushedFileRecord>() });
                Save(list);
            }
            catch { }
        }

        // Called by PushEngine after a push: records every successfully pushed item.
        public static void RecordPushResults(List<PushItem> items, PushResult res)
        {
            if (items == null || res == null) return;
            foreach (var ir in res.Items)
            {
                if (ir.State != "ok") continue;
                var it = items.FirstOrDefault(x => x.Name == ir.Name);
                string tag = !string.IsNullOrEmpty(ir.Version) ? ir.Version : (it != null ? it.Latest : "");
                Record(ir.Name, tag, ir.PushedFiles);
            }
        }

        // ---------------- row status ----------------
        static bool IsSwitchUpdaterFile(string rel)
        {
            string n = (rel ?? "").ToLowerInvariant();
            return n.EndsWith("switchupdater.ovl") || n.EndsWith("libswitch_updater_hud.nro");
        }

        static string LatestTagFor(ComponentRow row)
        {
            if (LatestTagHookForTest != null) return LatestTagHookForTest(row.Repo ?? "") ?? "";
            try
            {
                // v1.7.45: overlay/HUD latest comes from version.json, not a release tag.
                var ce = Catalog.Load().FirstOrDefault(c => c.Id.Equals(row.CatalogId ?? "", StringComparison.OrdinalIgnoreCase));
                if (ce != null && ce.VersionUrl.Length > 0) return ReleaseChecker.LatestFromVersionJson(ce.VersionUrl, ce.VersionJsonKey);
                return ReleaseChecker.Latest(row.Repo)[0] ?? "";
            } catch { return ""; }
        }

        // Returns true when every recorded file still exists on the Switch with the recorded SHA-256.
        static bool RecordedFilesMatch(PushedReleaseRecord rec, ISwitchFs fs)
        {
            if (rec == null || rec.Files.Count == 0 || fs == null) return false;
            foreach (var f in rec.Files)
            {
                if (f.Sha256.Length == 0) return false;
                byte[] b = null;
                try { b = fs.ReadBytes(f.Rel, 64 * 1024 * 1024); } catch { }
                if (b == null) return false;
                if (AssetStatus.Sha256Of(b) != f.Sha256) return false;
            }
            return true;
        }

        public static void ApplyToRow(ComponentRow row, ISwitchFs fs, bool queryGitHub)
        {
            if (row == null || row.IsCosmeticMod) return;
            if ((row.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) return;
            bool pending = IsPendingReboot(row.Component);
            int digestCmp = -1;
            try { digestCmp = CompareSwitchUpdaterAsset(row, fs, queryGitHub); } catch { digestCmp = -1; }
            if (digestCmp == 1)
            {
                // v1.4.9: the binary on the Switch IS the latest release asset (SHA-256 digest) — a desktop-only release bump
                // (v1.4.7 -> v1.4.8 -> v1.4.9 with the same SwitchUpdater.ovl) never means "Update available".
                if (pending) { SetRebootRow(row); return; }
                if (row.StatusKind == "update" || row.StatusKind == "ok" || row.StatusKind == "none")
                {
                    var recD = Find(row.Component);
                    if (recD != null && recD.Tag.Length > 0 && !string.IsNullOrEmpty(row.Latest) && row.Latest.StartsWith("v")) row.Installed = row.Latest;
                    row.Status = "Up to date"; row.StatusKind = "ok";
                    row.Compat = "The file on the Switch is identical to " + SwitchUpdaterAssetFor(row) + " in the latest release " + (row.Latest ?? "") + " (SHA-256 digest from the GitHub Releases API).";
                }
                return;
            }
            if (digestCmp == 0)
            {
                // Same release tag as the one pushed, and the pushed files are unchanged -> the recorded push wins (fallback path).
                var recS = Find(row.Component);
                string latestS = row.Latest ?? "";
                if (recS != null && recS.Tag.Length > 0 && latestS.StartsWith("v") && NormTag(latestS) == NormTag(recS.Tag) && RecordedFilesMatch(recS, fs))
                    digestCmp = -1;
            }
            if (digestCmp == 0)
            {
                // The binary on the Switch differs from the latest release asset -> genuinely out of date.
                if (row.StatusKind != "update") { row.Status = "Update available"; row.StatusKind = "update"; }
                row.Compat = "sd:/" + (SwitchUpdaterAssetFor(row) == "SwitchUpdater.ovl" ? OvlRel : HudRel) + " differs from " + SwitchUpdaterAssetFor(row) + " in the latest release " + (row.Latest ?? "") + " (SHA-256 digest).";
                return;
            }
            if (pending)
            {
                var rec0 = Find(row.Component);
                // Persisted pending reboot only counts while the pushed files are still on the Switch unchanged.
                bool inMem; lock (Gate) inMem = PendingReboot.Contains(Key(row.Component));
                if (!inMem && rec0 != null && rec0.Files.Count > 0 && fs != null && !RecordedFilesMatch(rec0, fs)) { /* fall through to normal checks */ }
                else
                {
                    if (rec0 != null && !string.IsNullOrEmpty(rec0.Tag))
                    {
                        // The HUD has its own version, independent of the desktop release that pushed it.
                        string hudVersion = "";
                        if (fs != null && row.CatalogId == "switchupdater-hud")
                        {
                            string hp = string.IsNullOrEmpty(row.SwitchPath) ? HudRel : row.SwitchPath;
                            var hb = fs.ReadBytes(hp, 12 * 1024 * 1024);
                            if (hb != null)
                            {
                                var hm = Regex.Match(Encoding.ASCII.GetString(hb), @"SwitchUpdaterHUD v(\d+\.\d+\.\d+)");
                                if (hm.Success) hudVersion = hm.Groups[1].Value;
                            }
                        }
                        row.Installed = hudVersion.Length > 0 ? hudVersion : rec0.Tag;
                    }
                    SetRebootRow(row);
                    return;
                }
            }
            if (row.StatusKind != "update") return;
            var rec = Find(row.Component);
            if (rec == null || rec.Tag.Length == 0) return;
            string latest = row.Latest ?? "";
            if (latest.Length == 0 || latest == "—" || latest == "ERROR") { if (!queryGitHub || string.IsNullOrEmpty(row.Repo)) return; latest = LatestTagFor(row); }
            if (latest.Length == 0 || NormTag(latest) != NormTag(rec.Tag)) return;   // a newer release exists -> keep "Update available"
            if (!RecordedFilesMatch(rec, fs)) return;                                  // file on the Switch changed since the push
            if (row.CatalogId != "switchupdater-hud" || string.IsNullOrEmpty(row.Installed) || !Regex.IsMatch(row.Installed, @"^v?\d+\.\d+\.\d+$"))
                row.Installed = rec.Tag;
            row.Status = "Up to date"; row.StatusKind = "ok";
            row.Compat = "The file on the Switch matches " + rec.Tag + " pushed by this app (SHA-256 recorded in installed_versions.json).";
        }

        static void SetRebootRow(ComponentRow row)
        {
            row.Status = RebootStatus; row.StatusKind = "ok";
            row.Compat = "Updated by this app — reboot the Switch (restart Atmosphère / Hekate) so it takes effect.";
        }

        public static void Apply(List<ComponentRow> rows, ScanResult scan, bool queryGitHub)
        {
            if (rows == null) return;
            ISwitchFs fs = scan != null ? scan.Fs : null;
            foreach (var r in rows) { try { ApplyToRow(r, fs, queryGitHub); } catch { } }
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public int SingleRowPushRefreshesForTest = 0;

        static bool PushNeedsReboot(PushItem it)
        {
            if (it == null) return false;
            if (it.NeedsReboot) return true;
            return (it.Category ?? "").IndexOf("Smash Plugin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        ComponentRow FindRowByName(string name)
        {
            string k = PostPushState.Key(name);
            return switchRows.Concat(smashRows).FirstOrDefault(x => PostPushState.Key(x.Component) == k)
                ?? allRows.FirstOrDefault(x => PostPushState.Key(x.Component) == k);
        }

        // v1.4.7: after a push, update only the pushed rows in place (no full page rescan).
        public void RefreshRowsAfterPush(PushResult res, List<PushItem> items)
        {
            if (res == null) return;
            SingleRowPushRefreshesForTest++;
            foreach (var ir in res.Items)
            {
                if (ir.State != "ok") continue;
                var it = items != null ? items.FirstOrDefault(x => x.Name == ir.Name) : null;
                var row = FindRowByName(ir.Name);
                bool reboot = PushNeedsReboot(it) || (row != null && PushEngine.NeedsReboot(row.Category, row.UpdateType, row.Component));
                if (reboot) PostPushState.MarkPendingReboot(ir.Name);
                if (row == null) continue;
                string tag = !string.IsNullOrEmpty(ir.Version) ? ir.Version : (it != null ? it.Latest : "");
                if (!string.IsNullOrEmpty(tag) && tag != "—") row.Installed = tag;
                row.OnSwitch = "yes";
                if (ir.InstalledDisabled)
                {
                    row.IsDisabled = true;
                    DisableToggle.MarkDisabled(row);
                    row.Compat = "Installed disabled (offline) — row refreshed in place.";
                }
                else if (reboot)
                {
                    row.Status = PostPushState.RebootStatus; row.StatusKind = "ok";
                    row.Compat = "Just pushed to the Switch — reboot the Switch (restart Atmosphère / Hekate) so it takes effect.";
                }
                else
                {
                    row.Status = "Up to date"; row.StatusKind = "ok";
                    row.Compat = "Just updated by this app.";
                }
                SourceLinks.ApplyBundleLabels(row);   // v1.4.8: "Bundle updated — reboot Switch" / "Bundle up to date"
                row.RaiseToggleChanged();
                AppendLog("  " + row.Component + ": " + row.Status + " (row refreshed in place).");
            }
            ApplyRowFilter();
            UpdateSummary();
            UpdatePushButton();
            UpdateOverlayBanner(switchRows.Count > 0);
            int okCount = res.Items.Count(x => x.State == "ok");
            if (okCount > 0) SetRowStatusMessage("Updated " + okCount + " item" + (okCount == 1 ? "" : "s") + " in place.");
        }

        // v1.4.7: cosmetic mod updated from PC — refresh just that row.
        public void RefreshRowAfterLocalChange(ComponentRow row)
        {
            if (row == null) return;
            SingleRowPushRefreshesForTest++;
            if (row.IsCosmeticMod)
            {
                row.Status = "Installed"; row.StatusKind = "ok";
                row.Compat = "Updated from this PC — row refreshed in place.";
                if (!string.IsNullOrEmpty(row.Latest) && row.Latest.StartsWith("v")) row.Installed = row.Latest;
            }
            else PostPushState.ApplyToRow(row, null, false);
            SourceLinks.ApplyBundleLabels(row);   // v1.4.8
            UpdateSummary();
            UpdatePushButton();
            ModStateBusV2121.PublishFiles(row, "update");   // v2.1.21
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        // v1.4.7: bulk push keeps its refresh, but pushed reboot-type items show "Updated — reboot Switch" afterwards.
        void MarkPushedForReboot(PushResult res, List<PushItem> items)
        {
            if (res == null) return;
            foreach (var ir in res.Items)
            {
                if (ir.State != "ok") continue;
                var it = items != null ? items.FirstOrDefault(x => x.Name == ir.Name) : null;
                var row = FindRowByName(ir.Name);
                if (PushNeedsReboot(it) || (row != null && PushEngine.NeedsReboot(row.Category, row.UpdateType, row.Component)))
                    PostPushState.MarkPendingReboot(ir.Name);
            }
        }
    }
}
