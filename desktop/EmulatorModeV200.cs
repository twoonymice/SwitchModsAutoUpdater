// v2.0.0: Emulator Mode core. Detects Switch emulators on this PC, maps their virtual SD card and native
// Smash mod folder, and provides the emulator tools. Never reads or stores keys, firmware or game files.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SwitchAutoUpdater
{
    public class EmulatorTargetV200
    {
        public string Name = "";
        public string Family = "yuzu";      // ryujinx | yuzu
        public bool Nextendo;
        public string DataRoot = "";
        public string SdRoot = "";
        public string ModsRoot = "";
        public string ExePath = "";
        public bool Custom;

        public bool IsRyujinx { get { return Family == "ryujinx"; } }
        public string Display { get { return Name + (Custom ? " (custom)" : ""); } }
        public string Key
        {
            get
            {
                string k = (SdRoot ?? "").TrimEnd('\\', '/').ToLowerInvariant();
                uint h = 2166136261;
                foreach (char c in k) { h ^= c; h *= 16777619; }
                return h.ToString("x8");
            }
        }
        public EmulatorTargetV200 Clone() { return (EmulatorTargetV200)MemberwiseClone(); }
        public override string ToString() { return Display + "  —  " + SdRoot; }
    }

    public static class EmulatorModeV200
    {
        public const string TitleId = "01006A800016E000";
        public const string SdExefs = "atmosphere/contents/" + TitleId + "/exefs";
        public const string ModsAlias = "emulator-mods";
        public const string DisabledModsAlias = "emulator-mods-disabled";
        public const string PatchCategory = "Emulator exefs Patch";
        public const string NextendoUrl = "https://nextendo.network/";
        public const string NextendoDownloadUrl = "https://nextendo.network/download.html";
        public const string PreludeUrl = "https://git.nextendo.network/NextendoNetwork/Prelude-Nextendo/releases";
        public const string HdrUrl = "https://github.com/HDR-Development/HDR-Releases/releases";

        static volatile EmulatorTargetV200 active;
        public static EmulatorTargetV200 Active { get { return active; } }
        public static bool On { get { return active != null; } }

        public static string StoreOverrideForTest = null;
        public static string ConfigPath { get { return StoreOverrideForTest ?? Path.Combine(Program.BaseDir ?? ".", "emulator_mode.json"); } }

        public static void Enter(EmulatorTargetV200 t)
        {
            if (t == null) throw new ArgumentNullException("t");
            var c = t.Clone();
            c.SdRoot = Norm(c.SdRoot);
            c.ModsRoot = Norm(c.ModsRoot);
            c.DataRoot = string.IsNullOrEmpty(c.DataRoot) ? (Path.GetDirectoryName(c.SdRoot) ?? c.SdRoot) : Norm(c.DataRoot);
            skylineCache = null;
            active = c;
        }
        public static void Leave() { active = null; skylineCache = null; }

        public static string Norm(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "";
            string f = Path.GetFullPath(p.Trim());
            string root = Path.GetPathRoot(f) ?? "";
            return f.Length > root.Length ? f.TrimEnd('\\', '/') : f;
        }
        public static bool Same(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }
        public static string Join(string root, string rel)
        {
            return Path.Combine(root, (rel ?? "").Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar));
        }

        // Per-emulator local state, so emulator scans never mix with the hardware Switch's caches.
        public static string StateDir(EmulatorTargetV200 t)
        {
            string baseDir = StoreOverrideForTest != null ? Path.GetDirectoryName(StoreOverrideForTest) : (Program.BaseDir ?? ".");
            string d = Path.Combine(baseDir, "emulator_state", t.Key);
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }
        public static string StatePath(string file, string hardwarePath)
        {
            var t = active;
            return t == null ? hardwarePath : Path.Combine(StateDir(t), file);
        }

        public static bool IsEmulatorRoot(string root)
        {
            var t = active;
            return t != null && Same(root, t.SdRoot);
        }
        public static bool IsEmulatorFs(ISwitchFs fs)
        {
            var sd = fs as LocalSdFs;
            return sd != null && IsEmulatorRoot(sd.RootPath);
        }

        // ---------------- dual-folder mapping ----------------
        static string skylineCache;
        public static string SkylineExefs(EmulatorTargetV200 t)
        {
            string mods = t.ModsRoot;
            try
            {
                if (Directory.Exists(mods))
                {
                    string direct = Path.Combine(mods, "exefs");
                    if (File.Exists(Path.Combine(direct, "subsdk9"))) return direct;
                    foreach (var d in Directory.GetDirectories(mods).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        string ex = Path.Combine(d, "exefs");
                        if (File.Exists(Path.Combine(ex, "subsdk9"))) return ex;
                    }
                }
            }
            catch { }
            return Path.Combine(mods, "Skyline", "exefs");
        }
        public static string ActiveSkylineExefs
        {
            get
            {
                var t = active;
                if (t == null) return "";
                string c = skylineCache;
                if (c != null && Directory.Exists(c)) return c;
                c = SkylineExefs(t);
                skylineCache = c;
                return c;
            }
        }
        public static void ResetSkylineCache() { skylineCache = null; }

        // Returns the redirected local path for an SD-relative path, or null when no redirect applies.
        public static string Map(string root, string rel)
        {
            var t = active;
            if (t == null || rel == null) return null;
            string r = rel.Replace('\\', '/').Trim('/');
            bool ex = Under(r, SdExefs), al = Under(r, ModsAlias), off = Under(r, DisabledModsAlias);
            if (!ex && !al && !off) return null;
            if (!Same(root, t.SdRoot)) return null;
            string baseDir = ex ? ActiveSkylineExefs : off ? EmulatorToolsV200.DisabledPatchesDir(t) : t.ModsRoot;
            string rest = r.Substring(ex ? SdExefs.Length : off ? DisabledModsAlias.Length : ModsAlias.Length).Trim('/');
            return rest.Length == 0 ? baseDir : Join(baseDir, rest);
        }
        static bool Under(string r, string prefix)
        {
            return r.Equals(prefix, StringComparison.OrdinalIgnoreCase) || r.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
        }

        // ---------------- detection ----------------
        public static string AppDataOverrideForTest = null;
        public static List<string> PortableRootsOverrideForTest = null;

        class Def { public string Name, Dir, Family; public string[] Exes; public bool Nextendo; }
        static readonly Def[] Defs =
        {
            new Def { Name = "Ryujinx", Dir = "Ryujinx", Family = "ryujinx", Exes = new[] { "Ryujinx.exe", "Ryujinx.Ava.exe", "Ryujinx.Headless.SDL2.exe" } },
            new Def { Name = "Ryujinx-Nextendo", Dir = "Ryujinx-Nextendo", Family = "ryujinx", Exes = new[] { "Ryujinx-Nextendo.exe", "Ryujinx.exe" }, Nextendo = true },
            new Def { Name = "Citron", Dir = "citron", Family = "yuzu", Exes = new[] { "citron.exe", "citron-cmd.exe" } },
            new Def { Name = "Citron-Nextendo", Dir = "citron-nextendo", Family = "yuzu", Exes = new[] { "citron-nextendo.exe", "citron.exe" }, Nextendo = true },
            new Def { Name = "Eden", Dir = "eden", Family = "yuzu", Exes = new[] { "eden.exe", "eden-cli.exe" } },
            new Def { Name = "Yuzu", Dir = "yuzu", Family = "yuzu", Exes = new[] { "yuzu.exe", "yuzu-cmd.exe" } },
            new Def { Name = "Sudachi", Dir = "sudachi", Family = "yuzu", Exes = new[] { "sudachi.exe", "sudachi-cmd.exe" } },
        };

        public static string SdName(string family) { return family == "ryujinx" ? "sdcard" : "sdmc"; }
        public static string ModsFor(string dataRoot, string family)
        {
            return family == "ryujinx" ? Path.Combine(dataRoot, "mods", "contents", TitleId) : Path.Combine(dataRoot, "load", TitleId);
        }

        static string FindChildDir(string parent, string name)
        {
            try
            {
                string p = Path.Combine(parent, name);
                if (Directory.Exists(p)) return p;
                if (!Directory.Exists(parent)) return null;
                foreach (var d in Directory.GetDirectories(parent))
                    if (string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)) return d;
            }
            catch { }
            return null;
        }

        // Looks only at names and small emulator config files for a Nextendo marker.
        public static bool HasNextendoMarker(string dataRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(dataRoot) || !Directory.Exists(dataRoot)) return false;
                if (dataRoot.IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                foreach (var e in Directory.GetFileSystemEntries(dataRoot))
                    if (Path.GetFileName(e).IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                foreach (var cfg in new[] { "Config.json", "config/qt-config.ini" })
                {
                    string p = Join(dataRoot, cfg);
                    if (!File.Exists(p) || new FileInfo(p).Length > 4 * 1024 * 1024) continue;
                    if (File.ReadAllText(p).IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch { }
            return false;
        }

        static List<string> PortableRoots()
        {
            if (PortableRootsOverrideForTest != null) return PortableRootsOverrideForTest;
            var list = new List<string>();
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                list.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                list.Add(Path.Combine(home, "Downloads"));
                list.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                list.Add(Path.Combine(home, "Games"));
                list.Add(Path.Combine(home, "Emulators"));
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                list.Add(Path.Combine(local, "Programs"));
                list.Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            }
            catch { }
            return list.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static List<string> CandidateInstallDirs()
        {
            var res = new List<string>();
            foreach (var root in PortableRoots())
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var d in Directory.GetDirectories(root))
                    {
                        string n = Path.GetFileName(d).ToLowerInvariant();
                        if (!(n.Contains("ryu") || n.Contains("citron") || n.Contains("eden") || n.Contains("yuzu") || n.Contains("sudachi") || n.Contains("nextendo"))) continue;
                        res.Add(d);
                        try { foreach (var s in Directory.GetDirectories(d).Take(12)) res.Add(s); } catch { }
                    }
                }
                catch { }
            }
            return res;
        }

        static string FindExe(Def def, List<string> dirs)
        {
            foreach (var d in dirs)
                foreach (var exe in def.Exes)
                {
                    try { string p = Path.Combine(d, exe); if (File.Exists(p)) return p; } catch { }
                }
            return "";
        }

        static EmulatorTargetV200 Build(Def def, string dataRoot, string exe)
        {
            bool nx = def.Nextendo || HasNextendoMarker(dataRoot) || (!string.IsNullOrEmpty(exe) && exe.IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0);
            string name = def.Name;
            if (nx && !def.Nextendo && (def.Name == "Ryujinx" || def.Name == "Citron")) name = def.Name + "-Nextendo";
            return new EmulatorTargetV200
            {
                Name = name, Family = def.Family, Nextendo = nx, DataRoot = Norm(dataRoot),
                SdRoot = Norm(Path.Combine(dataRoot, SdName(def.Family))), ModsRoot = Norm(ModsFor(dataRoot, def.Family)), ExePath = exe ?? ""
            };
        }

        public static List<EmulatorTargetV200> Detect()
        {
            var res = new List<EmulatorTargetV200>();
            string appData = AppDataOverrideForTest ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var installs = CandidateInstallDirs();
            Action<EmulatorTargetV200> add = t => { if (!res.Any(x => Same(x.SdRoot, t.SdRoot))) res.Add(t); };
            foreach (var def in Defs)
            {
                string data = FindChildDir(appData, def.Dir);
                if (data == null) continue;
                if (!Directory.Exists(Path.Combine(data, SdName(def.Family)))) continue;
                var mine = installs.Where(d => (d.IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0) == def.Nextendo).ToList();
                add(Build(def, data, FindExe(def, mine)));
            }
            // Portable installs: <exe dir>\portable (Ryujinx) or <exe dir>\user (Yuzu family).
            foreach (var dir in installs)
            {
                foreach (var def in Defs)
                {
                    if (def.Nextendo) continue;
                    string exe = FindExe(def, new List<string> { dir });
                    if (exe.Length == 0)
                    {
                        var nxDef = Defs.FirstOrDefault(x => x.Nextendo && x.Name == def.Name + "-Nextendo");
                        if (nxDef != null) exe = FindExe(nxDef, new List<string> { dir });
                    }
                    if (exe.Length == 0) continue;
                    string data = Path.Combine(dir, def.Family == "ryujinx" ? "portable" : "user");
                    if (Directory.Exists(Path.Combine(data, SdName(def.Family)))) add(Build(def, data, exe));
                    else if (exe.IndexOf("nextendo", StringComparison.OrdinalIgnoreCase) >= 0 && (def.Name == "Ryujinx" || def.Name == "Citron"))
                    {
                        // A Nextendo build that shares the standard data folder.
                        var shared = res.FirstOrDefault(x => x.Name == def.Name || x.Name == def.Name + "-Nextendo");
                        if (shared != null && shared.Name == def.Name && !res.Any(x => x.Name == def.Name + "-Nextendo" && Same(x.SdRoot, shared.SdRoot)))
                        {
                            var nx = shared.Clone();
                            nx.Name = def.Name + "-Nextendo"; nx.Nextendo = true; nx.ExePath = exe;
                            res.Add(nx);
                        }
                    }
                    break;
                }
            }
            return res;
        }

        // Builds a target from a folder the user browsed to (an sdcard/sdmc folder, or the emulator data folder).
        public static EmulatorTargetV200 FromFolder(string folder)
        {
            string f = Norm(folder);
            string leaf = Path.GetFileName(f).ToLowerInvariant();
            string family, data, sd;
            if (leaf == "sdcard" || leaf == "sdmc")
            {
                family = leaf == "sdcard" ? "ryujinx" : "yuzu";
                data = Path.GetDirectoryName(f) ?? f; sd = f;
            }
            else if (Directory.Exists(Path.Combine(f, "sdcard"))) { family = "ryujinx"; data = f; sd = Path.Combine(f, "sdcard"); }
            else if (Directory.Exists(Path.Combine(f, "sdmc"))) { family = "yuzu"; data = f; sd = Path.Combine(f, "sdmc"); }
            else if (Directory.Exists(Path.Combine(f, "portable", "sdcard"))) return FromFolder(Path.Combine(f, "portable", "sdcard"));
            else if (Directory.Exists(Path.Combine(f, "user", "sdmc"))) return FromFolder(Path.Combine(f, "user", "sdmc"));
            else
            {
                family = Directory.Exists(Path.Combine(f, "mods", "contents")) || f.IndexOf("ryujinx", StringComparison.OrdinalIgnoreCase) >= 0 ? "ryujinx" : "yuzu";
                data = Path.GetDirectoryName(f) ?? f; sd = f;
            }
            string lower = f.ToLowerInvariant();
            Def def = Defs.FirstOrDefault(d => !d.Nextendo && d.Family == family && lower.Contains(d.Dir.ToLowerInvariant()));
            string name = def != null ? def.Name : (family == "ryujinx" ? "Ryujinx" : "Emulator");
            bool nx = HasNextendoMarker(data) || lower.Contains("nextendo");
            if (nx && (name == "Ryujinx" || name == "Citron")) name += "-Nextendo";
            string exe = "";
            if (def != null)
            {
                var dirs = new List<string> { data };
                string up = Path.GetDirectoryName(data);
                if (!string.IsNullOrEmpty(up)) dirs.Add(up);
                exe = FindExe(def, dirs);
            }
            return new EmulatorTargetV200 { Name = name, Family = family, Nextendo = nx, DataRoot = Norm(data), SdRoot = Norm(sd), ModsRoot = Norm(ModsFor(data, family)), ExePath = exe, Custom = true };
        }

        public static string Validate(EmulatorTargetV200 t)
        {
            if (t == null) return "Choose an emulator first.";
            try
            {
                if (string.IsNullOrWhiteSpace(t.SdRoot) || !Directory.Exists(t.SdRoot)) return "The sdcard / sdmc folder does not exist.";
                string sd = Norm(t.SdRoot);
                if (string.Equals(sd.TrimEnd('\\', '/'), (Path.GetPathRoot(sd) ?? "").TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    return "Pick the emulator's sdcard / sdmc folder, not a whole drive.";
                if (string.IsNullOrWhiteSpace(t.ModsRoot)) return "Set the emulator's Smash mod folder.";
                string mods = Norm(t.ModsRoot);
                if (Same(sd, mods)) return "The mod folder must be different from the sdcard / sdmc folder.";
                if (!string.IsNullOrWhiteSpace(t.ExePath) && !t.ExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "The emulator program must be an .exe file.";
            }
            catch (Exception ex) { return "That path can't be used: " + ex.Message; }
            return null;
        }

        // ---------------- persistence ----------------
        public static void SaveConfig(EmulatorTargetV200 t)
        {
            try
            {
                var d = new Dictionary<string, object>
                {
                    { "last_mode", ReadLastModeRawV201() },   // v2.0.1: keep the remembered mode when the emulator choice is saved
                    { "name", t.Name }, { "family", t.Family }, { "nextendo", t.Nextendo }, { "data_root", t.DataRoot },
                    { "sd_root", t.SdRoot }, { "mods_root", t.ModsRoot }, { "exe", t.ExePath ?? "" }, { "custom", t.Custom }
                };
                string dir = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ConfigPath, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
            }
            catch { }
        }
        public static EmulatorTargetV200 LoadConfig()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return null;
                var d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ConfigPath)) as Dictionary<string, object>;
                if (d == null) return null;
                Func<string, string> s = k => d.ContainsKey(k) && d[k] != null ? Convert.ToString(d[k]) : "";
                Func<string, bool> b = k => d.ContainsKey(k) && d[k] is bool && (bool)d[k];
                var t = new EmulatorTargetV200
                {
                    Name = s("name"), Family = s("family") == "ryujinx" ? "ryujinx" : "yuzu", Nextendo = b("nextendo"),
                    DataRoot = s("data_root"), SdRoot = s("sd_root"), ModsRoot = s("mods_root"), ExePath = s("exe"), Custom = b("custom")
                };
                if (t.Name.Length == 0) t.Name = "Emulator";
                return Validate(t) == null ? t : null;
            }
            catch { return null; }
        }

        // ---------------- v2.0.1: remember the last selected mode across restarts ----------------
        public const string ModeHardwareV201 = "hardware";
        public const string ModeEmulatorV201 = "emulator";

        static Dictionary<string, object> ReadConfigDictV201()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return null;
                return new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ConfigPath)) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        static string ReadLastModeRawV201()
        {
            var d = ReadConfigDictV201();
            if (d != null && d.ContainsKey("last_mode") && Convert.ToString(d["last_mode"]) == ModeEmulatorV201) return ModeEmulatorV201;
            return ModeHardwareV201;
        }

        // "emulator" only when the user last left the app in Emulator Mode; anything else (including older configs) is Hardware Mode.
        public static string LoadLastModeV201() { return ReadLastModeRawV201(); }

        public static void SaveLastModeV201(bool emulator)
        {
            try
            {
                var d = ReadConfigDictV201() ?? new Dictionary<string, object>();
                d["last_mode"] = emulator ? ModeEmulatorV201 : ModeHardwareV201;
                string dir = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ConfigPath, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false));
            }
            catch { }
        }

        // The saved emulator choice without the "folder exists" check, so startup can tell "missing folder" apart from "never chosen".
        public static EmulatorTargetV200 LoadSavedTargetRawV201()
        {
            var d = ReadConfigDictV201();
            if (d == null) return null;
            Func<string, string> s = k => d.ContainsKey(k) && d[k] != null ? Convert.ToString(d[k]) : "";
            Func<string, bool> b = k => d.ContainsKey(k) && d[k] is bool && (bool)d[k];
            if (s("sd_root").Length == 0) return null;
            var t = new EmulatorTargetV200
            {
                Name = s("name"), Family = s("family") == "ryujinx" ? "ryujinx" : "yuzu", Nextendo = b("nextendo"),
                DataRoot = s("data_root"), SdRoot = s("sd_root"), ModsRoot = s("mods_root"), ExePath = s("exe"), Custom = b("custom")
            };
            if (t.Name.Length == 0) t.Name = "Emulator";
            return t;
        }

        // ---------------- running emulator ----------------
        public static Func<IEnumerable<string>> ProcessesForTest = null;
        public static Func<string, bool> RunningConfirmForTest = null;
        static DateTime runningOkUntil = DateTime.MinValue;

        public static string RunningProcess(EmulatorTargetV200 t)
        {
            if (t == null) return "";
            var names = new List<string>();
            string n = (t.Name ?? "").ToLowerInvariant();
            if (t.IsRyujinx) names.Add("ryujinx");
            else
            {
                foreach (var k in new[] { "yuzu", "eden", "citron", "sudachi" }) if (n.Contains(k)) names.Add(k);
                if (names.Count == 0) names.AddRange(new[] { "yuzu", "eden", "citron", "sudachi" });
            }
            if (!string.IsNullOrEmpty(t.ExePath)) names.Add(Path.GetFileNameWithoutExtension(t.ExePath).ToLowerInvariant());
            IEnumerable<string> procs;
            try
            {
                if (ProcessesForTest != null) procs = ProcessesForTest();
                else if (Program.SelfTestRunV1422) return "";
                else procs = Process.GetProcesses().Select(p => { try { return p.ProcessName; } catch { return ""; } finally { p.Dispose(); } }).ToList();
            }
            catch { return ""; }
            foreach (var p in procs)
            {
                string lp = (p ?? "").ToLowerInvariant();
                if (lp.Length == 0) continue;
                foreach (var k in names)
                    if (lp == k || lp.StartsWith(k + ".") || lp.StartsWith(k + "-") || lp.StartsWith(k + "_")) return p;
            }
            return "";
        }

        // True when writing may continue.
        public static bool ConfirmWrite(System.Windows.Window owner, string action)
        {
            var t = active;
            if (t == null) return true;
            if (DateTime.UtcNow < runningOkUntil) return true;
            string proc = RunningProcess(t);
            if (proc.Length == 0) return true;
            string msg = t.Name + " looks like it is running (" + proc + ").\n\nChanging mod files while the emulator is open can fail or leave files half-written. Close the emulator first if you can.\n\nContinue with " + (action ?? "this change") + " anyway?";
            bool ok;
            if (RunningConfirmForTest != null) ok = RunningConfirmForTest(msg);
            else if (Program.SelfTestRunV1422) ok = true;
            else
            {
                try { ok = (owner != null ? System.Windows.MessageBox.Show(owner, msg, "Emulator Is Running", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No)
                    : System.Windows.MessageBox.Show(msg, "Emulator Is Running", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No)) == System.Windows.MessageBoxResult.Yes; }
                catch { ok = false; }
            }
            if (ok) runningOkUntil = DateTime.UtcNow.AddSeconds(30);
            return ok;
        }
        public static void ResetRunningConfirm() { runningOkUntil = DateTime.MinValue; }

        public static Action<string> LaunchForTest = null;
        public static bool CanLaunch(EmulatorTargetV200 t) { return t != null && !string.IsNullOrEmpty(t.ExePath) && File.Exists(t.ExePath); }
        public static string Launch(EmulatorTargetV200 t)
        {
            if (!CanLaunch(t)) return "Set the emulator's .exe in Choose Emulator first.";
            try
            {
                if (LaunchForTest != null) { LaunchForTest(t.ExePath); return ""; }
                Process.Start(new ProcessStartInfo(t.ExePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(t.ExePath) });
                return "";
            }
            catch (Exception ex) { return "Could not launch " + t.Name + ": " + ex.Message; }
        }

        // ---------------- wording ----------------
        public static string Words(string s)
        {
            if (!On || string.IsNullOrEmpty(s)) return s;
            return s.Replace("Push Smash Updates to Switch", "Apply Smash Updates to Emulator")
                .Replace("Push Updates to Switch", "Apply Updates to Emulator")
                .Replace("Push Profile to Switch", "Apply Profile to Emulator")
                .Replace("Push Selected Updates", "Apply Selected Updates")
                .Replace("will be pushed to your Switch", "will be applied to your emulator")
                .Replace("on your Switch", "in your emulator")
                .Replace("Your Switch", "Your emulator")
                .Replace("your Switch / SD card", "your emulator")
                .Replace("your Switch", "your emulator")
                .Replace("the Switch", "the emulator");
        }

        // ---------------- compatibility ----------------
        static readonly string[] HardwareOnlyIds = { "switchupdater-hud" };

        public static bool HiddenInEmulator(string id, string category, string name)
        {
            string c = category ?? "";
            if (c == "CFW" || c == "Patches" || c == "Sysmodule" || c == "Overlay" || c == "Homebrew App") return true;
            if (HardwareOnlyIds.Contains((id ?? "").ToLowerInvariant())) return true;
            string n = (name ?? "").ToLowerInvariant();
            return n.Contains("libswitch_updater_hud");
        }

        public static bool IsSmashPath(string rel)
        {
            string r = (rel ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            return r.StartsWith("ultimate/") || r.StartsWith("atmosphere/contents/" + TitleId.ToLowerInvariant() + "/");
        }

        // Warning text for a plugin that behaves differently on emulators, or "".
        public static string CompatWarning(string id, string name, string path)
        {
            string i = (id ?? "").ToLowerInvariant();
            string all = ((name ?? "") + " " + (path ?? "")).ToLowerInvariant();
            if (i == "pia-manager" || all.Contains("libssbu_pia_manager") || all.Contains("pia manager"))
                return "Switch online plugin: PIA Manager hooks the real Switch's online networking and may not work or may crash on emulators.";
            if (i == "online-deluxe" || all.Contains("online_deluxe") || all.Contains("onlinedeluxe") || all.Contains("online deluxe"))
                return "Switch online plugin: Online Deluxe is built for online play on a real Switch and may not work on emulators.";
            if (i == "nx-over" || all.Contains("libnx_over"))
                return "Switch online plugin: nx-over comes from the Switch online bundle and may not work on emulators.";
            if (i == "moonydetect" || all.Contains("moonydetect"))
                return "Switch online plugin: MoonyDetect reads real Switch online sessions and may not work on emulators.";
            if (all.Contains("latency") || all.Contains("libsmash_present") || i == "smash-present")
                return "Switch-specific plugin: this plugin targets real Switch hardware or online play and may not work on emulators.";
            return "";
        }

        // Skyline left in the virtual SD card's atmosphere/contents folder is not loaded by emulators.
        public static string MisplacedSkyline(EmulatorTargetV200 t)
        {
            if (t == null) return "";
            try
            {
                string p = Join(t.SdRoot, SdExefs + "/subsdk9");
                if (!File.Exists(p)) return "";
                bool native = File.Exists(Path.Combine(SkylineExefs(t), "subsdk9"));
                return "Skyline was found in " + SdExefs + " inside the emulator's SD folder. Emulators load Skyline from " + SkylineExefs(t)
                    + (native ? ". The copy in the SD folder is unused." : ". Install Skyline there with the Emulator Starter Kit.");
            }
            catch { return ""; }
        }

        public static string MoveMisplacedSkyline(EmulatorTargetV200 t)
        {
            string src = Join(t.SdRoot, SdExefs);
            string dst = SkylineExefs(t);
            if (!File.Exists(Path.Combine(src, "subsdk9"))) return "No Skyline copy was found in the SD folder.";
            Directory.CreateDirectory(dst);
            foreach (var f in new[] { "subsdk9", "main.npdm" })
            {
                string a = Path.Combine(src, f), b = Path.Combine(dst, f);
                if (File.Exists(a) && !File.Exists(b)) File.Copy(a, b);
            }
            ResetSkylineCache();
            return "";
        }

        public static List<string> Warnings(IEnumerable<ComponentRow> rows)
        {
            var list = new List<string>();
            var t = active;
            if (t == null) return list;
            string m = MisplacedSkyline(t);
            if (m.Length > 0) list.Add(m);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows ?? new ComponentRow[0])
            {
                if (r == null || r.IsCosmeticMod || r.IsDisabled) continue;
                string w = CompatWarning(r.CatalogId, r.Component, r.SwitchPath);
                if (w.Length > 0 && seen.Add(r.Component ?? "")) list.Add(r.Component + ": " + w);
            }
            return list;
        }

        public static SafetyAssessment Assess(ComponentRow r)
        {
            if (!On || r == null || r.IsCosmeticMod) return null;
            string w = CompatWarning(r.CatalogId, r.Component, r.SwitchPath);
            if (w.Length > 0) return new SafetyAssessment { Level = "unsafe", Label = "Emulator Warning", Reason = w, IsSmash = true };
            if (r.Category == PatchCategory) return new SafetyAssessment { Level = "caution", Label = "exefs Patch", Reason = "Emulator exefs patch in the emulator's Smash mod folder.", IsSmash = true };
            if (r.Category == "Smash Plugin" || r.Category == "Smash Data")
                return new SafetyAssessment { Level = "safe", Label = "Emulator OK", Reason = "No known emulator problems for this plugin.", IsSmash = true };
            return null;
        }

        public static void Decorate(ComponentRow r)
        {
            var t = active;
            if (!On || r == null) return;
            if (r.IsCosmeticMod) { r.UpdateType = "Emulator"; return; }
            if (r.Category == PatchCategory)
            {
                bool off = r.IsDisabled;
                r.Installed = off ? "Disabled" : "Installed";
                r.Latest = "—";
                r.Status = off ? "Disabled" : "Enabled";
                r.StatusKind = off ? "disabled" : "ok";
                r.UpdateType = "Emulator";
                r.Compat = "exefs patch in " + t.ModsRoot + " — toggle it in exefs Patches";
                return;
            }
            if (r.Category == "Smash Plugin" || r.Category == "Smash Data")
            {
                r.UpdateType = "Emulator";
                string w = CompatWarning(r.CatalogId, r.Component, r.SwitchPath);
                string c = r.Compat ?? "";
                if (w.Length > 0 && !c.StartsWith("⚠")) r.Compat = "⚠ " + w + (c.Length > 0 && c != "—" ? " " + c : "");
                else if ((r.CatalogId ?? "") == "ozone" && !c.StartsWith("exefs:"))
                    r.Compat = "exefs: " + ActiveSkylineExefs + (c.Length > 0 && c != "—" ? " · " + c : "");
            }
        }

        public static void AddScanRows(ScanResult res)
        {
            var t = active;
            if (t == null) return;
            res.Components.RemoveAll(c => c != null && HiddenInEmulator(c.Entry != null ? c.Entry.Id : "", c.Category, c.Name + " " + c.Path));
            string sky = SdExefs + "/subsdk9";
            if (File.Exists(Path.Combine(SkylineExefs(t), "subsdk9")) && !res.Components.Any(c => c != null && string.Equals(c.Path, sky, StringComparison.OrdinalIgnoreCase)))
                res.Components.Insert(0, new DetectedComponent { Name = "Skyline (plugin loader)", Category = "Smash Plugin", Path = sky, Installed = "installed", UpdateType = "Emulator", Custom = true });
            foreach (var p in EmulatorToolsV200.ListPatches(t))
            {
                if (p.IsSkyline) continue;
                res.Components.Add(new DetectedComponent
                {
                    Name = p.Name, Category = PatchCategory, Path = (p.Enabled ? ModsAlias : DisabledModsAlias) + "/" + p.Name, Installed = "installed",
                    UpdateType = "Emulator", Custom = true, DisabledByUser = !p.Enabled
                });
            }
        }
    }

    public class ExefsPatchV200
    {
        public string Name = "";
        public string Dir = "";
        public bool Enabled;
        public bool IsSkyline;
        public List<string> Files = new List<string>();
        public override string ToString() { return (Enabled ? "[On]  " : "[Off] ") + Name + (IsSkyline ? "  (Skyline loader)" : "") + "  —  " + string.Join(", ", Files.Take(4).ToArray()); }
    }

    public class SyncPlanV200
    {
        public string Source = "", Dest = "";
        public bool ToEmulator;
        public List<string> Added = new List<string>(), Changed = new List<string>();
        public int Unchanged;
        public List<KeyValuePair<string, string>> Copies = new List<KeyValuePair<string, string>>();
        public List<string> Notes = new List<string>();
        public List<ModProfileV190> Profiles = new List<ModProfileV190>();
        public int Count { get { return Added.Count + Changed.Count; } }
    }

    public static class EmulatorToolsV200
    {
        // ---------------- exefs patches ----------------
        public static string DisabledPatchesDir(EmulatorTargetV200 t) { return t.ModsRoot.TrimEnd('\\', '/') + "-disabled"; }

        public static List<ExefsPatchV200> ListPatches(EmulatorTargetV200 t)
        {
            var list = new List<ExefsPatchV200>();
            if (t == null) return list;
            Scan(t.ModsRoot, true, list);
            Scan(DisabledPatchesDir(t), false, list);
            return list.OrderBy(p => p.IsSkyline ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static void Scan(string root, bool enabled, List<ExefsPatchV200> list)
        {
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (var d in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(d);
                    if (name.Equals("exefs", StringComparison.OrdinalIgnoreCase) || name.Equals("romfs", StringComparison.OrdinalIgnoreCase)) continue;
                    string ex = Path.Combine(d, "exefs");
                    var files = new List<string>();
                    if (Directory.Exists(ex)) files.AddRange(Directory.GetFiles(ex).Select(Path.GetFileName));
                    files.AddRange(Directory.GetFiles(d).Select(Path.GetFileName).Where(f => f.EndsWith(".pchtxt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ips", StringComparison.OrdinalIgnoreCase)));
                    if (files.Count == 0) continue;
                    list.Add(new ExefsPatchV200 { Name = name, Dir = d, Enabled = enabled, Files = files, IsSkyline = files.Any(f => f.Equals("subsdk9", StringComparison.OrdinalIgnoreCase)) });
                }
            }
            catch { }
        }

        public static string SetPatchEnabled(EmulatorTargetV200 t, string name, bool enable)
        {
            var p = ListPatches(t).FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (p == null) return "That patch is no longer there.";
            if (p.Enabled == enable) return "";
            string destRoot = enable ? t.ModsRoot : DisabledPatchesDir(t);
            string dest = Path.Combine(destRoot, p.Name);
            if (Directory.Exists(dest)) return "A folder named " + p.Name + " already exists in " + destRoot + ".";
            Directory.CreateDirectory(destRoot);
            Directory.Move(p.Dir, dest);
            EmulatorModeV200.ResetSkylineCache();
            return "";
        }

        // ---------------- shader cache ----------------
        public static string ShaderCacheDir(EmulatorTargetV200 t)
        {
            string tid = EmulatorModeV200.TitleId.ToLowerInvariant();
            if (t.IsRyujinx)
            {
                string games = Path.Combine(t.DataRoot, "games");
                string g = FindCi(games, tid) ?? Path.Combine(games, tid);
                return Path.Combine(g, "cache", "shader");
            }
            string shader = Path.Combine(t.DataRoot, "shader");
            return FindCi(shader, tid) ?? Path.Combine(shader, tid);
        }
        static string FindCi(string parent, string name)
        {
            try
            {
                if (!Directory.Exists(parent)) return null;
                return Directory.GetDirectories(parent).FirstOrDefault(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase));
            }
            catch { return null; }
        }
        public static long DirSize(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0; }
            catch { return 0; }
        }
        public static string ShaderBackupRoot(EmulatorTargetV200 t) { return Path.Combine(EmulatorModeV200.StateDir(t), "shader_backups"); }

        // Returns the backup folder, or "" when there is nothing to back up.
        public static string BackupShaders(EmulatorTargetV200 t)
        {
            string src = ShaderCacheDir(t);
            if (!Directory.Exists(src) || Directory.GetFileSystemEntries(src).Length == 0) return "";
            string dst = Path.Combine(ShaderBackupRoot(t), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            CopyTree(src, dst);
            return dst;
        }
        public static int ClearShaders(EmulatorTargetV200 t)
        {
            string src = ShaderCacheDir(t);
            if (!Directory.Exists(src)) return 0;
            int n = Directory.GetFiles(src, "*", SearchOption.AllDirectories).Length;
            foreach (var f in Directory.GetFiles(src)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
            foreach (var d in Directory.GetDirectories(src)) Directory.Delete(d, true);
            return n;
        }
        public static List<string> ShaderBackups(EmulatorTargetV200 t)
        {
            string r = ShaderBackupRoot(t);
            return Directory.Exists(r) ? Directory.GetDirectories(r).OrderByDescending(x => x).ToList() : new List<string>();
        }
        public static void RestoreShaders(EmulatorTargetV200 t, string backup)
        {
            CopyTree(backup, ShaderCacheDir(t));
        }

        static void CopyTree(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(src))
            {
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                CopyTree(d, Path.Combine(dst, Path.GetFileName(d)));
            }
        }

        // ---------------- sync ----------------
        static IEnumerable<string> Files(string dir)
        {
            if (!Directory.Exists(dir)) yield break;
            foreach (var f in Directory.GetFiles(dir)) yield return f;
            foreach (var d in Directory.GetDirectories(dir))
            {
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                foreach (var f in Files(d)) yield return f;
            }
        }
        static string Rel(string root, string full) { return full.Substring(root.TrimEnd('\\', '/').Length).TrimStart('\\', '/').Replace('\\', '/'); }

        static bool SameFile(string a, string b)
        {
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            if (Math.Abs((fa.LastWriteTimeUtc - fb.LastWriteTimeUtc).TotalSeconds) < 2) return true;
            if (fa.Length > 8 * 1024 * 1024) return false;
            return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }

        static void PlanTree(SyncPlanV200 plan, string src, string dst, string label)
        {
            if (!Directory.Exists(src)) return;
            bool any = Directory.Exists(dst);
            int changes = 0;
            foreach (var f in Files(src))
            {
                string to = EmulatorModeV200.Join(dst, Rel(src, f));
                if (File.Exists(to) && SameFile(f, to)) continue;
                plan.Copies.Add(new KeyValuePair<string, string>(f, to));
                changes++;
            }
            if (changes == 0) plan.Unchanged++;
            else if (any) plan.Changed.Add(label);
            else plan.Added.Add(label);
        }

        static List<string> ArcUserDirs(string root)
        {
            var res = new List<string>();
            string cfg = EmulatorModeV200.Join(root, "ultimate/arcropolis/config");
            if (!Directory.Exists(cfg)) return res;
            foreach (var a in Directory.GetDirectories(cfg))
                foreach (var b in Directory.GetDirectories(a)) res.Add(b);
            return res;
        }

        public static SyncPlanV200 PlanSync(string sdRoot, string emuRoot, bool toEmulator, bool mods, bool workspaces, ProfileStoreV190 fromProfiles, ProfileStoreV190 toProfiles)
        {
            var plan = new SyncPlanV200 { ToEmulator = toEmulator, Source = toEmulator ? sdRoot : emuRoot, Dest = toEmulator ? emuRoot : sdRoot };
            string s = plan.Source, d = plan.Dest;
            if (mods)
            {
                foreach (var area in new[] { "ultimate/mods", "ultimate/disabled_mods" })
                {
                    string sa = EmulatorModeV200.Join(s, area), da = EmulatorModeV200.Join(d, area);
                    if (!Directory.Exists(sa)) continue;
                    foreach (var m in Directory.GetDirectories(sa).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileName(m);
                        PlanTree(plan, m, Path.Combine(da, name), (area.EndsWith("disabled_mods") ? "Disabled mod: " : "Mod: ") + name);
                    }
                }
            }
            if (workspaces)
            {
                var su = ArcUserDirs(s); var du = ArcUserDirs(d);
                if (su.Count == 0) plan.Notes.Add("No ARCropolis workspaces were found on the source.");
                else if (su.Count == 1 && du.Count == 1 && !string.Equals(Rel(s, su[0]), Rel(d, du[0]), StringComparison.OrdinalIgnoreCase))
                {
                    PlanTree(plan, su[0], du[0], "ARCropolis workspaces");
                    plan.Notes.Add("Workspaces are copied into the destination's own ARCropolis user folder.");
                }
                else
                {
                    foreach (var u in su) PlanTree(plan, u, EmulatorModeV200.Join(d, Rel(s, u)), "ARCropolis workspaces (" + Path.GetFileName(u) + ")");
                    if (du.Count == 0) plan.Notes.Add("The destination has no ARCropolis user folder yet. Start Smash with ARCropolis once, then sync again so the workspaces land in the right user folder.");
                }
            }
            if (fromProfiles != null && toProfiles != null)
            {
                var destUsers = ArcUserDirs(d);
                string destUser = destUsers.Count == 1 ? Rel(d, destUsers[0]) : "";
                foreach (var p in fromProfiles.Profiles)
                {
                    var c = p.Clone(p.Name);
                    c.Plugins = c.Plugins.Where(i => i.IsSmash).ToList();
                    if (destUser.Length > 0 && !string.IsNullOrEmpty(c.ArcWorkspace) && c.ArcWorkspace.Contains("|"))
                        c.ArcWorkspace = destUser + "|" + c.WorkspaceName;
                    var existing = toProfiles.Get(p.Name);
                    if (existing != null)
                    {
                        // Keep the destination's own hardware plugins.
                        c.Plugins = existing.Plugins.Where(i => !i.IsSmash).Select(i => i.Clone()).Concat(c.Plugins).ToList();
                        plan.Changed.Add("Profile: " + p.Name);
                    }
                    else plan.Added.Add("Profile: " + p.Name);
                    plan.Profiles.Add(c);
                }
                if (plan.Profiles.Count > 0) plan.Notes.Add("Profiles are saved on this PC. Pick a profile afterwards to apply it.");
            }
            return plan;
        }

        public static string ValidateSync(string sdRoot, string emuRoot)
        {
            if (string.IsNullOrWhiteSpace(sdRoot) || !Directory.Exists(sdRoot)) return "Choose a connected Switch SD card.";
            if (string.IsNullOrWhiteSpace(emuRoot) || !Directory.Exists(emuRoot)) return "The emulator folder is missing.";
            string a = EmulatorModeV200.Norm(sdRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string b = EmulatorModeV200.Norm(emuRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                return "The Switch SD card and the emulator folder must be separate folders.";
            if (!LocalSdFs.LooksLikeSwitchSd(sdRoot) && !Directory.Exists(Path.Combine(sdRoot, "ultimate")))
                return "That folder does not look like a Switch SD card.";
            return null;
        }

        public static int RunSync(SyncPlanV200 plan, ProfileStoreV190 toProfiles, string backupDir)
        {
            int n = 0;
            foreach (var kv in plan.Copies)
            {
                if (backupDir != null && File.Exists(kv.Value))
                {
                    string bk = EmulatorModeV200.Join(backupDir, Rel(plan.Dest, kv.Value));
                    Directory.CreateDirectory(Path.GetDirectoryName(bk));
                    File.Copy(kv.Value, bk, true);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(kv.Value));
                if (File.Exists(kv.Value)) File.SetAttributes(kv.Value, FileAttributes.Normal);
                File.Copy(kv.Key, kv.Value, true);
                n++;
            }
            if (toProfiles != null && plan.Profiles.Count > 0)
            {
                foreach (var p in plan.Profiles)
                {
                    var existing = toProfiles.Get(p.Name);
                    if (existing != null) toProfiles.Profiles[toProfiles.Profiles.IndexOf(existing)] = p;
                    else toProfiles.Profiles.Add(p);
                }
                toProfiles.Save();
            }
            return n;
        }
    }

    public static class EmulatorKitsV200
    {
        public const string StarterLabel = "Emulator Starter Kit";
        public const string SmasherLabel = "Emulator Smasher's Kit";

        static StarterEssential Pick(List<StarterEssential> all, string id, bool core)
        {
            var e = all.First(x => x.Id == id);
            e.Core = core;
            return e;
        }

        public static List<StarterEssential> Definitions(bool smasher)
        {
            var all = SmashStarterKit.Definitions();
            var list = new List<StarterEssential>();
            if (!smasher)
            {
                foreach (var id in new[] { "ozone", "arcropolis", "nro-hook", "param-hook", "imgui-smash" }) list.Add(Pick(all, id, true));
                return list;
            }
            foreach (var id in new[] { "ozone", "arcropolis", "nro-hook", "param-hook", "smashline" }) list.Add(Pick(all, id, true));
            list.Add(Pick(all, "training-modpack", false));
            list.Add(Pick(all, "imgui-smash", false));
            list.Add(new StarterEssential { Id = "hdr", Name = "HDR (HewDraw Remix)", CatalogId = "hdr", Category = "Smash Plugin", Repo = "", Smash = true, Core = false,
                DetectPaths = new string[0], DetectPatterns = new[] { "libhdr*.nro" }, PageUrlV200 = EmulatorModeV200.HdrUrl,
                ManualNote = "Get HDR from its official releases page and follow its install guide." });
            list.Add(new StarterEssential { Id = "nextendo", Name = "Nextendo Network", CatalogId = "", Category = "Smash Plugin", Repo = "", Smash = true, Core = false,
                DetectPaths = new string[0], PageUrlV200 = EmulatorModeV200.NextendoDownloadUrl,
                ManualNote = "On PC, Nextendo Network is built into the Ryujinx-Nextendo and Citron-Nextendo emulator builds." });
            list.Add(new StarterEssential { Id = "exefs-patches", Name = "High-FPS / ultrawide exefs patches", CatalogId = "", Category = "Smash Plugin", Repo = "", Smash = true, Core = false,
                DetectPaths = new string[0], PageUrlV200 = "https://gamebanana.com/games/6498",
                ManualNote = "Put an exefs patch in its own folder under the emulator's Smash mod folder, then toggle it in exefs Patches." });
            return list;
        }

        public static string Label(StarterEssential e)
        {
            switch (e.Id)
            {
                case "ozone": return "Skyline / Ozone (exefs)";
                case "arcropolis": return "ARCropolis (sdmc)";
                case "nro-hook": return "nro-hook";
                case "param-hook": return "param-hook";
                case "imgui-smash": return "imgui-smash";
                default: return e.Name;
            }
        }

        public static List<StarterEssential> Detect(IPushTarget t, bool smasher)
        {
            var list = Definitions(smasher);
            var files = new List<string>();
            if (t != null) { try { files = t.List(SmashStarterKit.PluginDir).Where(f => !f.IsDir).Select(f => f.Name).ToList(); } catch { } }
            foreach (var e in list)
            {
                e.Installed = false; e.DetectedAt = "";
                if (t == null) continue;
                foreach (var p in e.DetectPaths ?? new string[0])
                    if (t.Exists(p)) { e.Installed = true; e.DetectedAt = p; break; }
                if (!e.Installed && e.DetectPatterns != null)
                    foreach (var f in files)
                        if (e.DetectPatterns.Any(pat => Regex.IsMatch(f, "^" + Regex.Escape(pat).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase)))
                        { e.Installed = true; e.DetectedAt = SmashStarterKit.PluginDir + "/" + f; break; }
            }
            return list;
        }

        public static List<string> MissingCore(IPushTarget t, bool smasher)
        {
            return Detect(t, smasher).Where(e => e.Core && !e.Installed).Select(e => Label(e)).ToList();
        }

        public static StarterInstallResult Install(IPushTarget t, List<StarterEssential> selected, Action<string> progress, Dictionary<string, string> stageOverride)
        {
            var auto = selected.Where(e => !string.IsNullOrEmpty(e.Repo)).ToList();
            var res = StarterEssentials.Install(t, auto, false, false, progress, stageOverride);
            if (res.Message != null && res.Message.StartsWith("Starter Essentials:")) res.Message = "Emulator kit:" + res.Message.Substring("Starter Essentials:".Length);
            EmulatorModeV200.ResetSkylineCache();
            return res;
        }
    }

    public static class EmulatorBrowseV200
    {
        public const string Mode = "Emulator Favorites";
        public static readonly string[] Modes = new[] { Mode }.Concat(PopularModsV1421.SmashModes).ToArray();

        static PopularModEntry E(string name, string cat, string repo, string desc, string catalogId, string page)
        {
            string url = page ?? ("https://github.com/" + repo);
            return new PopularModEntry
            {
                Id = repo.Length > 0 ? repo : name, Name = name, Category = cat, Repo = repo, CatalogId = catalogId,
                Author = repo.Contains("/") ? repo.Split('/')[0] : "Nextendo Network",
                Description = desc, PageUrl = url, InstallUrl = url,
                SourceLabelV17113 = repo.Length > 0 ? "GitHub" : "nextendo.network",
                TargetPathV17113 = page != null ? "" : (catalogId == "ozone" ? "emulator exefs" : "emulator sdmc"),
                SafetyLevel = "safe", SafetyLabel = "Emulator", SafetyReason = "Emulator-friendly Smash mod.",
                OpenPageOnlyV200 = page != null
            };
        }

        public static List<PopularModEntry> Catalog()
        {
            return new List<PopularModEntry>
            {
                E("Nextendo Network", "Online", "", "Community Smash online for modded Switch and emulator players. On PC it is built into Ryujinx-Nextendo and Citron-Nextendo.", "", EmulatorModeV200.NextendoUrl),
                E("HDR (HewDraw Remix)", "Gameplay", "HDR-Development/HDR-Releases", "Gameplay overhaul for Smash Ultimate. Install from the official releases.", "hdr", EmulatorModeV200.HdrUrl),
                E("Training Modpack", "Training", "jugeeya/UltimateTrainingModpack", "Adds training tools such as frame data, DI and SDI practice.", "training-modpack", null),
                E("Smashline", "Framework", "HDR-Development/smashline", "Framework used by moveset and gameplay mods.", "smashline", null),
                E("ARCropolis", "Framework", "Raytwo/ARCropolis", "Loads cosmetic and gameplay mods from ultimate/mods.", "arcropolis", null),
                E("Skyline / Ozone", "Framework", "WuBoytH/ozone", "Plugin loader for Smash Ultimate. Installed into the emulator's exefs mod folder.", "ozone", null),
                E("imgui-smash", "Framework", "Coolsonickirby/imgui-smash", "UI library used by many Smash plugins.", "imgui-smash", null),
                E("nro-hook", "Framework", "ultimate-research/nro-hook-plugin", "Shared library used by other Smash plugins.", "nro-hook", null),
                E("param-hook", "Framework", "ultimate-research/params-hook-plugin", "Lets plugins read and change game parameters.", "param-hook", null),
            };
        }

        public static PopularResult Result(string query)
        {
            var items = Catalog();
            if (!string.IsNullOrEmpty(query))
            {
                string q = query.Trim().ToLowerInvariant();
                items = items.Where(e => (e.Name + " " + e.Category + " " + e.Description + " " + e.Repo).ToLowerInvariant().Contains(q)).ToList();
            }
            for (int i = 0; i < items.Count; i++) items[i].Rank = i + 1;
            return new PopularResult { Items = items, Source = "curated", FetchedAt = DateTime.Now, Note = "emulator-friendly Smash mods" };
        }
    }
}
