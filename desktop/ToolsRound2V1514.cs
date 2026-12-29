// v1.5.14 round two: 7. Smash Music Track Manager  8. Sysmodule RAM Budget & boot2.flag Manager
// 9. Visual Hekate Boot Menu Editor  10. Wi-Fi Safe Mode  11. Screenshot & Clip Album Importer  12. Tray mode helpers.
// Engines work on a root folder path so self-tests run against isolated temp mock folders only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // ---------------- shared helpers ----------------
    public static class FsSafeV1514
    {
        public static void AtomicWriteText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp_autoupdater";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) { try { File.Replace(tmp, path, null); } catch { File.Delete(path); File.Move(tmp, path); } }
            else File.Move(tmp, path);
            if (File.Exists(tmp)) File.Delete(tmp);
        }

        public static void AtomicWriteBytes(string path, byte[] data)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp_autoupdater";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) { try { File.Replace(tmp, path, null); } catch { File.Delete(path); File.Move(tmp, path); } }
            else File.Move(tmp, path);
            if (File.Exists(tmp)) File.Delete(tmp);
        }

        // Conflict-safe two-phase swap of two files (either may be missing => behaves like a move).
        public static void SwapFiles(string a, string b)
        {
            bool ea = File.Exists(a), eb = File.Exists(b);
            if (!ea && !eb) return;
            if (ea && eb)
            {
                string t = a + ".tmp_swap";
                if (File.Exists(t)) File.Delete(t);
                File.Move(a, t);
                File.Move(b, a);
                File.Move(t, b);
            }
            else if (ea) { Directory.CreateDirectory(Path.GetDirectoryName(b)); File.Move(a, b); }
            else { Directory.CreateDirectory(Path.GetDirectoryName(a)); File.Move(b, a); }
        }

        public static string XmlEscape(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
        public static string XmlUnescape(string s)
        {
            return (s ?? "").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");
        }
    }

    // ---------------- 7. Smash Music Track Manager ----------------
    public sealed class BgmCatalogEntryV1514 { public string Id = "", Name = "", Series = "", Stage = ""; }

    public static class BgmCatalogV1514
    {
        static Dictionary<string, BgmCatalogEntryV1514> cache;
        public static string CustomOverridePathForTest;

        public static string EmbeddedJson()
        {
            try
            {
                using (var s = typeof(BgmCatalogV1514).Assembly.GetManifestResourceStream("ssbu_bgm_catalog.json"))
                {
                    if (s == null) return "";
                    using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
                }
            }
            catch { return ""; }
        }

        public static Dictionary<string, BgmCatalogEntryV1514> Parse(string json)
        {
            var d = new Dictionary<string, BgmCatalogEntryV1514>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) return d;
            foreach (Match m in Regex.Matches(json, "\\{[^{}]*\\}"))
            {
                string o = m.Value;
                string id = Field(o, "id");
                if (id.Length == 0) continue;
                id = Normalize(id);
                d[id] = new BgmCatalogEntryV1514 { Id = id, Name = Field(o, "name"), Series = Field(o, "series"), Stage = Field(o, "stage") };
            }
            return d;
        }

        static string Field(string obj, string key)
        {
            var m = Regex.Match(obj, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        public static string Normalize(string id)
        {
            id = (id ?? "").Trim().ToLowerInvariant();
            if (id.EndsWith(".nus3audio")) id = id.Substring(0, id.Length - 10);
            if (id.StartsWith("bgm_")) id = id.Substring(4);
            return id;
        }

        public static string CustomPath()
        {
            if (CustomOverridePathForTest != null) return CustomOverridePathForTest;
            try { return Path.Combine(Program.BaseDir ?? ".", "bgm_catalog_custom.json"); } catch { return "bgm_catalog_custom.json"; }
        }

        public static Dictionary<string, BgmCatalogEntryV1514> All()
        {
            if (cache != null) return cache;
            var d = Parse(EmbeddedJson());
            try { string c = CustomPath(); if (File.Exists(c)) foreach (var kv in Parse(File.ReadAllText(c))) d[kv.Key] = kv.Value; } catch { }
            cache = d;
            return d;
        }
        public static void ResetCache() { cache = null; }

        public static BgmCatalogEntryV1514 Lookup(string id)
        {
            BgmCatalogEntryV1514 e;
            return All().TryGetValue(Normalize(id), out e) ? e : null;
        }
    }

    public sealed class Nus3InfoV1514
    {
        public bool Valid;
        public long FileSize;
        public string Version = "", InternalName = "";
        public int AudioStreams;
        public string Summary()
        {
            if (!Valid) return "Not a NUS3 audio container";
            return "NUS3AUDIO v" + Version + (InternalName.Length > 0 ? ", internal name " + InternalName : "") + (AudioStreams > 0 ? ", " + AudioStreams + " audio stream(s)" : "") + ", " + StorageReportV1514.Fmt(FileSize);
        }
    }

    public static class Nus3ParserV1514
    {
        static string Four(byte[] b, int o) { return o + 4 <= b.Length ? Encoding.ASCII.GetString(b, o, 4) : ""; }
        static uint U32(byte[] b, int o) { return o + 4 <= b.Length ? BitConverter.ToUInt32(b, o) : 0; }

        public static Nus3InfoV1514 Parse(byte[] b)
        {
            var info = new Nus3InfoV1514();
            if (b == null || b.Length < 0x20 || Four(b, 0) != "NUS3") return info;
            info.Valid = true;
            info.FileSize = b.Length;
            int n = Math.Min(4, b.Length - 0x0C);
            info.Version = Encoding.ASCII.GetString(b, 0x0C, Math.Max(0, n)).TrimEnd('\0');
            // walk chunks: chunk id (4) + size (4) + payload; TONE/TNNM hold stream names
            int p = 0x14, guard = 0;
            while (p + 8 <= b.Length && guard++ < 64)
            {
                string id = Four(b, p);
                uint size = U32(b, p + 4);
                if (id == "AUDI") { info.AudioStreams = Math.Max(info.AudioStreams, 1); break; }
                if (id == "TNNM")
                {
                    int end = (int)Math.Min(b.Length, p + 8 + size);
                    var sb = new StringBuilder();
                    for (int i = p + 8; i < end; i++) { if (b[i] == 0) { if (sb.Length > 1) break; sb.Length = 0; continue; } if (b[i] >= 32 && b[i] < 127) sb.Append((char)b[i]); }
                    info.InternalName = sb.ToString();
                }
                if (size == 0) break;
                p += 8 + (int)size;
            }
            return info;
        }

        public static Nus3InfoV1514 ParseFile(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    var buf = new byte[(int)Math.Min(fs.Length, 256 * 1024)];
                    int read = fs.Read(buf, 0, buf.Length);
                    if (read < buf.Length) Array.Resize(ref buf, read);
                    var info = Parse(buf);
                    info.FileSize = fs.Length;
                    return info;
                }
            }
            catch { return new Nus3InfoV1514(); }
        }
    }

    public sealed class BgmTrackV1514
    {
        public string ModName = "", ModPath = "", TrackId = "", FilePath = "", RelInMod = "";
        public bool HasBank, Winner, InConflict;
        public bool Enabled = true;   // v1.9.0: false when the mod is off in the current ARCropolis workspace
        public string SongName = "", Series = "", Stage = "", TitleOverride = "";
        internal BgmTrackV1514 CopyV2123() { return (BgmTrackV1514)MemberwiseClone(); }
        public string Display() { return (TitleOverride.Length > 0 ? TitleOverride : (SongName.Length > 0 ? SongName : TrackId)) + "  [" + TrackId + "]  — " + ModName + (Winner ? "  (wins load order)" : "") + (InConflict && !Winner ? "  (overridden)" : ""); }
    }

    public static class MusicManagerV1514
    {
        public static readonly string[] BgmDirs = { "stream;/sound/bgm", "sound/bgm" };

        // Enabled mods under the active ARCropolis preset (strictly synced to ARCropolis workspace presets; 0 hashes = 0 enabled mods).
        public static List<string> EnabledModDirs(string root, string choiceKey = null)
        {
            var scopeV2123 = SoundsScanCacheV2123.Scope;
            if (scopeV2123 != null && scopeV2123.EnabledDirs != null && string.IsNullOrEmpty(choiceKey)) return scopeV2123.EnabledDirs;
            return ArcToolWorkspaceSyncV166.EvaluateEnabledModDirs(root, choiceKey);
        }

        static HashSet<string> ReadActivePresetHashes(string root)
        {
            try
            {
                string cfg = Path.Combine(root, "ultimate", "arcropolis", "config");
                if (!Directory.Exists(cfg)) return null;
                var files = Directory.GetFiles(cfg, "presets", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
                if (files.Count == 0) return null;
                string body = File.ReadAllText(files[0]);
                var set = new HashSet<string>();
                foreach (Match m in Regex.Matches(body, "\\d+")) set.Add(m.Value);
                return set;
            }
            catch { return null; }
        }

        static bool IsActiveHash(HashSet<string> active, string name)
        {
            ulong h1 = ArcPresetReader.Hash40("mods:/" + name), h2 = ArcPresetReader.Hash40("sd:/ultimate/mods/" + name);
            return active.Contains(h1.ToString()) || active.Contains(h2.ToString()) || active.Contains(h1.ToString("x")) || active.Contains(h2.ToString("x"))
                || active.Contains("0x" + h1.ToString("x")) || active.Contains("0x" + h2.ToString("x"));
        }

        public static string TrackIdFromFile(string file)
        {
            return BgmCatalogV1514.Normalize(SoundFileActionsV2121.BaseName(file));
        }

        // v1.9.0: every installed music mod, with tracks of mods that are off in the workspace marked disabled.
        public static List<BgmTrackV1514> ScanAllV190(string root, string choiceKey = null)
        {
            var list = Scan(root, choiceKey);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            var enabled = new HashSet<string>(EnabledModDirs(root, choiceKey), StringComparer.OrdinalIgnoreCase);
            var off = new List<string>();
            foreach (string sub in new[] { "mods", "disabled_mods" })
            {
                string dir = Path.Combine(root, "ultimate", sub);
                if (!Directory.Exists(dir)) continue;
                foreach (string d in Directory.GetDirectories(dir))
                {
                    string n = Path.GetFileName(d);
                    if (string.IsNullOrEmpty(n) || n.StartsWith(".", StringComparison.Ordinal)) continue;
                    if (!enabled.Contains(d)) off.Add(d);
                }
            }
            foreach (var t in ScanDirsV190(off)) { t.Enabled = false; list.Add(t); }
            // v2.1.7: effective enabled state = main Smash Mods list logic (disabled_mods + selected ARCropolis workspace preset).
            var wsV217 = WorkspaceStateV217.Read(root, choiceKey);
            foreach (var t in list) { t.Enabled = wsV217.IsEnabled(t.ModPath); if (!t.Enabled) { t.InConflict = false; t.Winner = false; } }
            foreach (var t in list.Where(t => SoundFileActionsV2121.IsDisabled(t.FilePath))) { t.InConflict = false; t.Winner = false; t.TitleOverride = (t.TitleOverride.Length > 0 ? t.TitleOverride : t.SongName) + " (file disabled)"; }
            foreach (var g in list.Where(t => t.Enabled && !SoundFileActionsV2121.IsDisabled(t.FilePath)).GroupBy(t => t.TrackId, StringComparer.OrdinalIgnoreCase))
            {
                var ordered = g.OrderBy(t => t.ModName, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var t in ordered) { t.InConflict = false; t.Winner = false; }
                if (ordered.Select(t => t.ModName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                    foreach (var t in ordered) t.InConflict = true;
                ordered[ordered.Count - 1].Winner = true;
            }
            return list.OrderBy(t => t.Enabled ? 0 : 1).ThenBy(t => t.TrackId, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.ModName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static List<BgmTrackV1514> Scan(string root, string choiceKey = null)
        {
            var list = ScanDirsV190(EnabledModDirs(root, choiceKey));
            // load order: ARCropolis loads mods alphabetically by folder name; later mods override earlier ones.
            foreach (var g in list.Where(t => !SoundFileActionsV2121.IsDisabled(t.FilePath)).GroupBy(t => t.TrackId, StringComparer.OrdinalIgnoreCase))
            {
                var ordered = g.OrderBy(t => t.ModName, StringComparer.OrdinalIgnoreCase).ToList();
                if (ordered.Select(t => t.ModName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                    foreach (var t in ordered) t.InConflict = true;
                ordered[ordered.Count - 1].Winner = true;
            }
            return list.OrderBy(t => t.TrackId, StringComparer.OrdinalIgnoreCase).ThenBy(t => t.ModName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static List<BgmTrackV1514> ScanOneV2123(string mod) { return ScanDirsV190(new List<string> { mod }); }

        static List<BgmTrackV1514> ScanDirsV190(List<string> mods)
        {
            var list = new List<BgmTrackV1514>();
            var scopeV2123 = SoundsScanCacheV2123.Scope;
            foreach (var mod in mods)
            {
                if (scopeV2123 != null) { foreach (var ct in scopeV2123.Mod(mod).Tracks) list.Add(ct.CopyV2123()); continue; }   // v2.1.23
                foreach (var rel in BgmDirs)
                {
                    string d = Path.Combine(mod, rel.Replace('/', '\\'));
                    if (!Directory.Exists(d)) continue;
                    foreach (var f in Directory.GetFiles(d, "*.nus3audio"))
                    {
                        string id = TrackIdFromFile(f);
                        var t = new BgmTrackV1514 { ModName = Path.GetFileName(mod), ModPath = mod, TrackId = id, FilePath = f, RelInMod = rel };
                        t.HasBank = File.Exists(Path.ChangeExtension(f, ".nus3bank"));
                        var c = BgmCatalogV1514.Lookup(id);
                        if (c != null) { t.SongName = c.Name; t.Series = c.Series; t.Stage = c.Stage; }
                        else { t.SongName = id; t.Series = "Unknown / custom"; }
                        string title = ReadTitle(mod, id);
                        if (title != null) t.TitleOverride = title;
                        list.Add(t);
                    }
                }
            }
            return list;
        }

        public static List<string> Conflicts(List<BgmTrackV1514> tracks)
        {
            var res = new List<string>();
            foreach (var g in tracks.Where(t => t.InConflict).GroupBy(t => t.TrackId, StringComparer.OrdinalIgnoreCase))
            {
                var mods = g.OrderBy(t => t.ModName, StringComparer.OrdinalIgnoreCase).Select(t => t.ModName).Distinct().ToList();
                res.Add("Track " + g.Key + " is replaced by " + mods.Count + " mods: " + string.Join(", ", mods) + " — winner: " + mods[mods.Count - 1]);
            }
            return res;
        }

        // Binary ui/message/msg_bgm+us_en.msbt or ui/param/database/ui_bgm_db.prc provided by 2+ enabled mods.
        public static List<string> BinaryCollisions(string root)
        {
            var res = new List<string>();
            var owners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in EnabledModDirs(root))
                foreach (var rel in new[] { "ui/message/msg_bgm+us_en.msbt", "ui/param/database/ui_bgm_db.prc" })
                {
                    string p = Path.Combine(mod, rel.Replace('/', '\\'));
                    if (!File.Exists(p)) continue;
                    if (!owners.ContainsKey(rel)) owners[rel] = new List<string>();
                    owners[rel].Add(Path.GetFileName(mod));
                }
            foreach (var kv in owners) if (kv.Value.Count > 1) res.Add(kv.Key + " is shipped by " + kv.Value.Count + " mods (" + string.Join(", ", kv.Value) + "); only the last one loaded applies.");
            return res;
        }

        static string BgmDirOf(string mod, string rel) { return Path.Combine(mod, rel.Replace('/', '\\')); }

        // Swap (or move) a track between two IDs inside ONE mod: .nus3audio, matching .nus3bank, and bgm_title_* xmsbt entries.
        public static string SwapSlot(string modPath, string relInMod, string fromId, string toId)
        {
            fromId = BgmCatalogV1514.Normalize(fromId); toId = BgmCatalogV1514.Normalize(toId);
            if (fromId.Length == 0 || toId.Length == 0 || fromId == toId) return "Pick two different track IDs.";
            string d = BgmDirOf(modPath, string.IsNullOrEmpty(relInMod) ? "stream;/sound/bgm" : relInMod);
            string a = Path.Combine(d, "bgm_" + fromId + ".nus3audio"), b = Path.Combine(d, "bgm_" + toId + ".nus3audio");
            if (!File.Exists(a) && !File.Exists(b)) return "Neither track exists in this mod.";
            FsSafeV1514.SwapFiles(a, b);
            FsSafeV1514.SwapFiles(Path.ChangeExtension(a, ".nus3bank"), Path.ChangeExtension(b, ".nus3bank"));
            string ta = ReadTitle(modPath, fromId), tb = ReadTitle(modPath, toId);
            if (ta != null || tb != null)
            {
                if (tb != null) WriteTitle(modPath, fromId, tb); else RemoveTitle(modPath, fromId);
                if (ta != null) WriteTitle(modPath, toId, ta); else RemoveTitle(modPath, toId);
            }
            return "Swapped " + fromId + " <-> " + toId + " in " + Path.GetFileName(modPath) + ".";
        }

        public static string XmsbtPath(string modPath) { return Path.Combine(modPath, "ui", "message", "msg_bgm+us_en.xmsbt"); }

        static string TitleLabel(string id) { return "bgm_title_" + BgmCatalogV1514.Normalize(id); }

        static Regex EntryRx(string label)
        {
            return new Regex("<entry\\s+label=\"" + Regex.Escape(label) + "\"\\s*>\\s*<text>(.*?)</text>\\s*</entry>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        }

        public static string ReadTitle(string modPath, string id)
        {
            try
            {
                string p = XmsbtPath(modPath);
                if (!File.Exists(p)) return null;
                var m = EntryRx(TitleLabel(id)).Match(File.ReadAllText(p));
                return m.Success ? FsSafeV1514.XmlUnescape(m.Groups[1].Value) : null;
            }
            catch { return null; }
        }

        // Writes only this one entry into the mod's own xmsbt patch (creates a minimal patch file if missing). Atomic + XML-escaped.
        public static string WriteTitle(string modPath, string id, string title)
        {
            string p = XmsbtPath(modPath);
            string label = TitleLabel(id);
            string body = File.Exists(p) ? File.ReadAllText(p) : "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<xmsbt>\n</xmsbt>\n";
            string entry = "<entry label=\"" + label + "\">\n\t\t<text>" + FsSafeV1514.XmlEscape(title) + "</text>\n\t</entry>";
            var rx = EntryRx(label);
            if (rx.IsMatch(body)) body = rx.Replace(body, entry.Replace("$", "$$"), 1);
            else
            {
                int close = body.LastIndexOf("</xmsbt>", StringComparison.OrdinalIgnoreCase);
                if (close < 0) { body = body.TrimEnd() + "\n<xmsbt>\n</xmsbt>\n"; close = body.LastIndexOf("</xmsbt>", StringComparison.OrdinalIgnoreCase); }
                body = body.Substring(0, close) + "\t" + entry + "\n" + body.Substring(close);
            }
            FsSafeV1514.AtomicWriteText(p, body);
            return "Saved title for " + label + " in " + Path.GetFileName(modPath) + ".";
        }

        public static void RemoveTitle(string modPath, string id)
        {
            string p = XmsbtPath(modPath);
            if (!File.Exists(p)) return;
            string body = File.ReadAllText(p);
            var rx = new Regex("\\s*<entry\\s+label=\"" + Regex.Escape(TitleLabel(id)) + "\"\\s*>\\s*<text>.*?</text>\\s*</entry>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (rx.IsMatch(body)) FsSafeV1514.AtomicWriteText(p, rx.Replace(body, "", 1));
        }
    }

    // On-demand vgmstream-cli (never bundled in the exe).
    public static class VgmstreamV1514
    {
        public const string ReleaseApi = "https://api.github.com/repos/vgmstream/vgmstream/releases/latest";
        public static string ToolsDirOverrideForTest;
        public static string ToolsDir()
        {
            if (ToolsDirOverrideForTest != null) return ToolsDirOverrideForTest;
            return Path.Combine(Program.BaseDir ?? ".", "tools", "vgmstream");
        }
        public static string ExePath()
        {
            string d = ToolsDir();
            if (!Directory.Exists(d)) return "";
            return Directory.GetFiles(d, "vgmstream-cli.exe", SearchOption.AllDirectories).FirstOrDefault() ?? "";
        }
        public static bool Installed { get { return ExePath().Length > 0; } }

        public static string FindWin64Asset(string releaseJson)
        {
            var m = Regex.Match(releaseJson ?? "", "\"browser_download_url\"\\s*:\\s*\"([^\"]*vgmstream-win64\\.zip)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        public static string DecodeArgs(string input, string wav) { return "-l 1 -f 3 -o \"" + wav + "\" \"" + input + "\""; }

        public static string DecodeToWav(string input, string wav, out string error)
        {
            error = "";
            string exe = ExePath();
            if (exe.Length == 0) { error = "vgmstream-cli is not installed yet."; return ""; }
            try
            {
                var psi = new ProcessStartInfo(exe, DecodeArgs(input, wav)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(exe) };
                using (var p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd(); string err = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch { } error = "vgmstream-cli timed out."; return ""; }
                    if (!File.Exists(wav)) { error = "Decode failed: " + err.Trim(); return ""; }
                }
                return wav;
            }
            catch (Exception ex) { error = ex.Message; return ""; }
        }
    }

    // ---------------- 8. Sysmodule RAM budget & boot2.flag manager ----------------
    public sealed class SysmoduleV1514
    {
        public string Tid = "", Name = "", Detail = "";
        public bool Enabled, IsSystem;
        public long SizeBytes;
        public double EstRamMb;
    }

    public static class SysmoduleManagerV1514
    {
        public const double SafeCeilingMb = 18.0;   // ~15-20 MB safe budget for background sysmodules
        public static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "420000000000000B", "sys-patch" }, { "420000000000000E", "ldn_mitm" }, { "4200000000000010", "sys-ftpd (legacy)" },
            { "420000000007E51A", "nx-ovlloader" }, { "4200000000000000", "sys-clk" }, { "690000000000000D", "sys-clk" },
            { "00FF0000A11CE0FF", "Horizon-OC" }, { "420000000000000F", "sys-con" }, { "6900000000000002", "MissionControl" },
            { "00FF000000000204", "MissionControl" }, { "420000000000000A", "MissionControl (legacy)" }, { "420000000000000C", "sys-botbase" },
            { "4200000000006482", "emuiibo" }, { "4200000000000011", "ftpd" }, { "420000000000011B", "ftpsrv" },
            { "4200000000000008", "sys-ftpd" }, { "4200000000074412", "TriPlayer" }, { "4200000000000666", "sys-tune" },
            { "420000000007E51B", "Status Monitor overlay loader" }, { "0100000000000352", "emuiibo" }, { "4200000000000009", "sys-audioplayer" },
        };
        // Rough per-module RAM estimates (MB) from published sysmodule heap usage.
        static readonly Dictionary<string, double> RamByName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            { "sys-patch", 0.3 }, { "nx-ovlloader", 3.0 }, { "ftpsrv", 3.5 }, { "sys-clk", 1.0 }, { "Horizon-OC", 0.5 }, { "MissionControl", 4.5 },
            { "ldn_mitm", 1.5 }, { "sys-con", 1.0 }, { "sys-botbase", 3.0 }, { "emuiibo", 3.0 }, { "TriPlayer", 8.0 }, { "sys-ftpd", 3.5 },
        };

        public static List<SysmoduleV1514> List(string root)
        {
            var res = new List<SysmoduleV1514>();
            string dir = Path.Combine(root, "atmosphere", "contents");
            if (!Directory.Exists(dir)) return res;
            foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string tid = Path.GetFileName(d);
                if (!Regex.IsMatch(tid, "^[0-9A-Fa-f]{16}$")) continue;
                bool hasNpdm = File.Exists(Path.Combine(d, "exefs.nsp")) || Directory.Exists(Path.Combine(d, "exefs")) || File.Exists(Path.Combine(d, "flags", "boot2.flag")) || File.Exists(Path.Combine(d, "flags", "boot2.flag.disabled"));
                bool isSys = tid.StartsWith("42", StringComparison.OrdinalIgnoreCase) || tid.StartsWith("00FF", StringComparison.OrdinalIgnoreCase) || tid.StartsWith("69", StringComparison.OrdinalIgnoreCase);
                if (!hasNpdm || !isSys) continue;
                var s = new SysmoduleV1514 { Tid = tid.ToUpperInvariant(), IsSystem = isSys };
                string name;
                if (!Known.TryGetValue(tid, out name)) name = "";
                string tb = Path.Combine(d, "toolbox.json");
                if (File.Exists(tb))
                {
                    try
                    {
                        string j = File.ReadAllText(tb);
                        var m = Regex.Match(j, "\"name\"\\s*:\\s*\"([^\"]+)\"");
                        if (m.Success) name = m.Groups[1].Value;
                        var v = Regex.Match(j, "\"version\"\\s*:\\s*\"([^\"]+)\"");
                        if (v.Success) s.Detail = "v" + v.Groups[1].Value;
                    }
                    catch { }
                }
                s.Name = name.Length > 0 ? name : "Unknown sysmodule " + s.Tid;
                s.Enabled = File.Exists(Path.Combine(d, "flags", "boot2.flag"));
                try { s.SizeBytes = Directory.GetFiles(d, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { }
                double ram;
                s.EstRamMb = RamByName.TryGetValue(s.Name, out ram) ? ram : Math.Max(0.5, Math.Min(8.0, s.SizeBytes / (1024.0 * 1024.0) + 0.5));
                res.Add(s);
            }
            return res;
        }

        public static double UsedMb(IEnumerable<SysmoduleV1514> list) { return Math.Round(list.Where(s => s.Enabled).Sum(s => s.EstRamMb), 2); }

        public static string BudgetWarning(IEnumerable<SysmoduleV1514> list, SysmoduleV1514 enabling)
        {
            double used = UsedMb(list) + (enabling != null && !enabling.Enabled ? enabling.EstRamMb : 0);
            if (used > SafeCeilingMb) return "Enabling this would use about " + used.ToString("0.0") + " MB of the ~" + SafeCeilingMb.ToString("0") + " MB safe sysmodule RAM budget. Too many background modules can cause boot failures or Smash crashes. Continue anyway?";
            return "";
        }

        public static string SetEnabled(string root, string tid, bool enable)
        {
            string flags = Path.Combine(root, "atmosphere", "contents", tid, "flags");
            Directory.CreateDirectory(flags);
            string on = Path.Combine(flags, "boot2.flag"), off = Path.Combine(flags, "boot2.flag.disabled");
            if (enable)
            {
                if (File.Exists(on)) return tid + " is already enabled.";
                if (File.Exists(off)) File.Move(off, on); else File.WriteAllBytes(on, new byte[0]);
                return "Enabled " + tid + " (boot2.flag).";
            }
            if (!File.Exists(on)) return tid + " is already disabled.";
            if (File.Exists(off)) File.Delete(off);
            File.Move(on, off);
            return "Disabled " + tid + " (boot2.flag renamed to boot2.flag.disabled).";
        }
    }

    // ---------------- 9. Hekate boot menu editor ----------------
    public sealed class HekateSectionV1514
    {
        public string Header = "";            // text inside [ ]
        public List<string> Lines = new List<string>();   // raw lines belonging to the section (keys, comments, blanks)
        public bool IsConfig { get { return Header.Equals("config", StringComparison.OrdinalIgnoreCase); } }
        public string Label
        {
            get
            {
                foreach (var l in Lines) { var m = Regex.Match(l, @"^\s*\{.*\}\s*(.+?)\s*$"); if (m.Success) return m.Groups[1].Value; }
                return Header;
            }
        }
    }

    public sealed class HekateIniV1514
    {
        public List<string> Preamble = new List<string>();
        public List<HekateSectionV1514> Sections = new List<HekateSectionV1514>();
        public string NewLine = "\n";
        public List<HekateSectionV1514> BootEntries { get { return Sections.Where(s => !s.IsConfig).ToList(); } }
        HekateSectionV1514 Config { get { return Sections.FirstOrDefault(s => s.IsConfig); } }

        public static HekateIniV1514 Parse(string text)
        {
            var ini = new HekateIniV1514();
            text = text ?? "";
            if (text.Contains("\r\n")) ini.NewLine = "\r\n";
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            HekateSectionV1514 cur = null;
            foreach (var l in lines)
            {
                var m = Regex.Match(l, @"^\s*\[([^\]]+)\]\s*$");
                if (m.Success) { cur = new HekateSectionV1514 { Header = m.Groups[1].Value.Trim() }; ini.Sections.Add(cur); continue; }
                if (cur == null) ini.Preamble.Add(l); else cur.Lines.Add(l);
            }
            return ini;
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            foreach (var l in Preamble) sb.Append(l).Append(NewLine);
            foreach (var s in Sections)
            {
                sb.Append('[').Append(s.Header).Append(']').Append(NewLine);
                foreach (var l in s.Lines) sb.Append(l).Append(NewLine);
            }
            return sb.ToString();
        }

        public string GetConfig(string key)
        {
            var c = Config; if (c == null) return "";
            foreach (var l in c.Lines) { var m = Regex.Match(l, @"^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$", RegexOptions.IgnoreCase); if (m.Success) return m.Groups[1].Value; }
            return "";
        }

        public void SetConfig(string key, string value)
        {
            var c = Config;
            if (c == null) { c = new HekateSectionV1514 { Header = "config" }; Sections.Insert(0, c); }
            for (int i = 0; i < c.Lines.Count; i++)
                if (Regex.IsMatch(c.Lines[i], @"^\s*" + Regex.Escape(key) + @"\s*=", RegexOptions.IgnoreCase)) { c.Lines[i] = key + "=" + value; return; }
            int at = c.Lines.Count; while (at > 0 && c.Lines[at - 1].Trim().Length == 0) at--;
            c.Lines.Insert(at, key + "=" + value);
        }

        public int Autoboot { get { int v; return int.TryParse(GetConfig("autoboot"), out v) ? v : 0; } set { SetConfig("autoboot", value.ToString()); } }
        public int Bootwait { get { int v; return int.TryParse(GetConfig("bootwait"), out v) ? v : 0; } set { SetConfig("bootwait", Math.Max(0, value).ToString()); } }

        public void MoveEntry(int index, int delta)
        {
            var boots = BootEntries;
            int j = index + delta;
            if (index < 0 || index >= boots.Count || j < 0 || j >= boots.Count) return;
            int a = Sections.IndexOf(boots[index]), b = Sections.IndexOf(boots[j]);
            var tmp = Sections[a]; Sections[a] = Sections[b]; Sections[b] = tmp;
        }

        public void RenameEntry(int index, string label)
        {
            var boots = BootEntries;
            if (index < 0 || index >= boots.Count) return;
            var s = boots[index];
            label = (label ?? "").Replace("[", "").Replace("]", "").Trim();
            for (int i = 0; i < s.Lines.Count; i++)
            {
                var m = Regex.Match(s.Lines[i], @"^(\s*\{.*\}\s*).+$");
                if (m.Success) { s.Lines[i] = m.Groups[1].Value + label; return; }
            }
            s.Header = label;
        }
    }

    public static class HekateEditorV1514
    {
        public static string IniPath(string root) { return Path.Combine(root, "bootloader", "hekate_ipl.ini"); }
        public static HekateIniV1514 Load(string root) { string p = IniPath(root); return HekateIniV1514.Parse(File.Exists(p) ? File.ReadAllText(p) : ""); }
        public static string Save(string root, HekateIniV1514 ini)
        {
            string p = IniPath(root);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (File.Exists(p)) File.Copy(p, p + ".bak", true);
            FsSafeV1514.AtomicWriteText(p, ini.Serialize());
            return "Saved hekate_ipl.ini (previous version backed up as hekate_ipl.ini.bak).";
        }
    }

    // ---------------- 10. Wi-Fi Safe Mode ----------------
    public sealed class WifiSafeItemV1514 { public string Kind = "", Name = "", Path = "", Reason = ""; }

    public static class WifiSafeModeV1514
    {
        public static string SnapshotPath(string root) { return Path.Combine(root, "ultimate", "arcropolis", "wifi_safe_mode_snapshot.json"); }
        public static bool IsActive(string root) { return File.Exists(SnapshotPath(root)); }

        static bool LooksGameplay(string modDir, string name)
        {
            if (SafetyClassifier.IsTrainingModpack(name)) return true;
            if (Regex.IsMatch(name, @"\b(moveset|gameplay|overhaul|rebalance|hdr|param|training)\b", RegexOptions.IgnoreCase)) return true;
            try
            {
                var rels = Directory.GetFiles(modDir, "*", SearchOption.AllDirectories).Select(f => f.Substring(modDir.Length).TrimStart('\\').Replace('\\', '/')).ToList();
                if (rels.Any(r => Regex.IsMatch(r, @"(^|/)(fighter/[^/]+/(param|motion)/|param/|camera/|sound/.*\.nus3bank$)", RegexOptions.IgnoreCase) && r.IndexOf("/param/", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    if (!SafetyClassifier.HasCosmeticOnlyFiles(rels)) return true;
                }
                var risky = SafetyClassifier.FindRiskyArcFiles(rels);
                if (risky != null && risky.Count > 0 && !SafetyClassifier.HasCosmeticOnlyFiles(rels)) return true;
            }
            catch { }
            return false;
        }

        static readonly string[] UnsafePluginHints = { "training", "modpack", "hitbox", "debug", "stage_swap", "smashline", "hdr", "param" };

        public static List<WifiSafeItemV1514> FindUnsafe(string root)
        {
            var res = new List<WifiSafeItemV1514>();
            foreach (var mod in MusicManagerV1514.EnabledModDirs(root))
            {
                string name = Path.GetFileName(mod);
                if (LooksGameplay(mod, name)) res.Add(new WifiSafeItemV1514 { Kind = "mod", Name = name, Path = mod, Reason = "gameplay-altering mod" });
            }
            string plugins = Path.Combine(root, "ultimate", "mods", "..", "..", "atmosphere", "contents");
            foreach (var dir in new[] { Path.Combine(root, "skyline", "plugins"), Path.Combine(root, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins") })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir, "*.nro"))
                {
                    string n = Path.GetFileNameWithoutExtension(f);
                    if (UnsafePluginHints.Any(h => n.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0) || SafetyClassifier.IsTrainingModpack(n))
                        res.Add(new WifiSafeItemV1514 { Kind = "plugin", Name = Path.GetFileName(f), Path = f, Reason = "non-Wi-Fi-safe plugin" });
                }
            }
            return res;
        }

        // Disable: mods move to ultimate/disabled_mods, plugins get .nro.disabled. Snapshot saved for exact restore.
        public static string Enable(string root)
        {
            if (IsActive(root)) return "Wi-Fi Safe Mode is already on.";
            var items = FindUnsafe(root);
            var sb = new StringBuilder("{\n  \"created\": \"" + DateTime.Now.ToString("s") + "\",\n  \"items\": [\n");
            var moved = new List<string>();
            int i = 0;
            foreach (var it in items)
            {
                string dest;
                if (it.Kind == "mod")
                {
                    string dd = Path.Combine(root, "ultimate", "disabled_mods");
                    Directory.CreateDirectory(dd);
                    dest = Path.Combine(dd, it.Name);
                    if (Directory.Exists(dest)) continue;
                    Directory.Move(it.Path, dest);
                }
                else
                {
                    dest = it.Path + ".disabled";
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(it.Path, dest);
                }
                if (i++ > 0) sb.Append(",\n");
                sb.Append("    { \"kind\": \"" + it.Kind + "\", \"name\": \"" + it.Name.Replace("\"", "") + "\", \"from\": \"" + it.Path.Replace("\\", "/") + "\", \"to\": \"" + dest.Replace("\\", "/") + "\" }");
                moved.Add(it.Name);
            }
            sb.Append("\n  ]\n}\n");
            FsSafeV1514.AtomicWriteText(SnapshotPath(root), sb.ToString());
            return "Wi-Fi Safe Mode ON: disabled " + moved.Count + " item(s)" + (moved.Count > 0 ? " (" + string.Join(", ", moved) + ")" : "") + ". Wi-Fi-safe cosmetics and music stay enabled.";
        }

        public static string Restore(string root)
        {
            string sp = SnapshotPath(root);
            if (!File.Exists(sp)) return "Wi-Fi Safe Mode is not on (no snapshot).";
            string body = File.ReadAllText(sp);
            int n = 0;
            foreach (Match m in Regex.Matches(body, "\\{[^\\{\\}]*\"kind\"[^\\{\\}]*\\}"))
            {
                string o = m.Value;
                string kind = J(o, "kind"), from = J(o, "from").Replace('/', '\\'), to = J(o, "to").Replace('/', '\\');
                try
                {
                    if (kind == "mod" && Directory.Exists(to) && !Directory.Exists(from)) { Directory.Move(to, from); n++; }
                    else if (kind == "plugin" && File.Exists(to) && !File.Exists(from)) { File.Move(to, from); n++; }
                }
                catch { }
            }
            File.Delete(sp);
            return "Restored previous loadout: re-enabled " + n + " item(s). Wi-Fi Safe Mode OFF.";
        }

        static string J(string o, string k) { var m = Regex.Match(o, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; }
    }

    // ---------------- 11. Screenshot & clip album importer ----------------
    public sealed class AlbumItemV1514
    {
        public string Source = "", FileName = "", GameId = "", GameName = "", Date = "", Kind = "";
        public long Size;
        public bool AlreadyImported;
    }

    public static class AlbumImporterV1514
    {
        public static readonly Dictionary<string, string> Games = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "E1F771E4C7CE52C71C46A13AB61716EC", "Super Smash Bros. Ultimate" },
        };
        public static Dictionary<string, string> ExtraGamesForTest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string GameName(string id, string root)
        {
            string n;
            if (ExtraGamesForTest.TryGetValue(id ?? "", out n)) return n;
            if (Games.TryGetValue(id ?? "", out n)) return n;
            // names learned from installed content title folders are not derivable from album hash; fall back to id
            return "Game " + (id ?? "").ToUpperInvariant();
        }

        static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Trim(); }

        // Switch album filenames: YYYYMMDDhhmmsscc-<32 hex game id>.jpg / .mp4
        public static List<AlbumItemV1514> Scan(string root, string destRoot)
        {
            var res = new List<AlbumItemV1514>();
            string album = Path.Combine(root, "Nintendo", "Album");
            if (!Directory.Exists(album)) return res;
            foreach (var f in Directory.GetFiles(album, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string fn = Path.GetFileName(f);
                string ext = Path.GetExtension(fn).ToLowerInvariant();
                if (ext != ".jpg" && ext != ".jpeg" && ext != ".mp4") continue;
                var m = Regex.Match(fn, @"^(\d{4})(\d{2})(\d{2})\d+[-_]([0-9A-Fa-f]{32})\.");
                var it = new AlbumItemV1514 { Source = f, FileName = fn, Size = new FileInfo(f).Length, Kind = ext == ".mp4" ? "clip" : "screenshot" };
                if (m.Success) { it.Date = m.Groups[1].Value + "-" + m.Groups[2].Value + "-" + m.Groups[3].Value; it.GameId = m.Groups[4].Value.ToUpperInvariant(); }
                else
                {
                    var d = File.GetLastWriteTime(f);
                    it.Date = d.ToString("yyyy-MM-dd");
                    var rel = f.Substring(album.Length).TrimStart('\\').Split('\\');
                    it.GameId = rel.Length > 1 ? rel[0] : "";
                }
                it.GameName = GameName(it.GameId, root);
                if (!string.IsNullOrEmpty(destRoot)) it.AlreadyImported = File.Exists(DestPath(destRoot, it));
                res.Add(it);
            }
            return res;
        }

        public static string DestPath(string destRoot, AlbumItemV1514 it) { return Path.Combine(destRoot, Safe(it.GameName), it.Date, it.FileName); }

        public static string Import(string destRoot, List<AlbumItemV1514> items)
        {
            int copied = 0, skipped = 0;
            foreach (var it in items)
            {
                string dst = DestPath(destRoot, it);
                if (File.Exists(dst)) { skipped++; continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(it.Source, dst, false);
                copied++;
            }
            return "Imported " + copied + " file(s), skipped " + skipped + " already imported.";
        }
    }
}
