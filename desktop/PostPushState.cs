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
        public List<PushedFileRecord> Files = new List<PushedFileRecord>();
    }

    public static class PostPushState
    {
        public const string RebootStatus = "Updated — reboot Switch";
        public static string StorePathOverride = null;   // tests
        static readonly object Gate = new object();
        static readonly HashSet<string> PendingReboot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static Func<string, string> LatestTagHookForTest = null;

        public static string StorePath { get { return StorePathOverride ?? Path.Combine(Program.BaseDir ?? ".", "installed_versions.json"); } }

        public static string Key(string name) { return ReleaseChecker.Norm(name ?? ""); }

        public static string NormTag(string t)
        {
            t = (t ?? "").Trim();
            if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t.Substring(1);
            return t.ToLowerInvariant();
        }

        public static void MarkPendingReboot(string name) { lock (Gate) PendingReboot.Add(Key(name)); }
        public static bool IsPendingReboot(string name) { lock (Gate) return PendingReboot.Contains(Key(name)); }
        public static void ClearPendingRebootForTest() { lock (Gate) PendingReboot.Clear(); }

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
                sb.Append("\r\n        { \"name\": \"" + JsonLite.Esc(r.Name) + "\", \"tag\": \"" + JsonLite.Esc(r.Tag) + "\", \"pushed_at\": \"" + JsonLite.Esc(r.PushedAt) + "\", \"files\": [");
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
            try { return ReleaseChecker.Latest(row.Repo)[0] ?? ""; } catch { return ""; }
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
            if (pending)
            {
                var rec0 = Find(row.Component);
                if (rec0 != null && !string.IsNullOrEmpty(rec0.Tag)) row.Installed = rec0.Tag;
                row.Status = RebootStatus; row.StatusKind = "ok";
                row.Compat = "Just pushed to the Switch — reboot the Switch (restart Atmosphère / Hekate) so it takes effect.";
                return;
            }
            if (row.StatusKind != "update") return;
            var rec = Find(row.Component);
            if (rec == null || rec.Tag.Length == 0) return;
            string latest = row.Latest ?? "";
            if (latest.Length == 0 || latest == "—" || latest == "ERROR") { if (!queryGitHub || string.IsNullOrEmpty(row.Repo)) return; latest = LatestTagFor(row); }
            if (latest.Length == 0 || NormTag(latest) != NormTag(rec.Tag)) return;   // a newer release exists -> keep "Update available"
            if (!RecordedFilesMatch(rec, fs)) return;                                  // file on the Switch changed since the push
            row.Installed = rec.Tag;
            row.Status = "Up to date"; row.StatusKind = "ok";
            row.Compat = "The file on the Switch matches " + rec.Tag + " pushed by this app (SHA-256 recorded in installed_versions.json).";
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
                if (reboot)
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
                AppendLog("  " + row.Component + ": " + row.Status + " (row refreshed in place).");
            }
            UpdateSummary();
            UpdatePushButton();
            UpdateOverlayBanner(switchRows.Count > 0);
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
