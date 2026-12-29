// v1.5.14: Tools menu with six utilities:
//  1. Atmosphère Crash Log Decoder   2. Smash Fighter Slot Grid   3. Shareable Loadout Export / Import
//  4. SD Storage Breakdown & Safe Junk Cleaner   5. Pre-Eject SD Health Check   6. RCM Dongle Auto-Sync
// All engines operate on a root path (local SD card, or a temp mirror downloaded read-only over Wi-Fi FTP for crash logs)
// so self-tests use isolated temp mock folders only.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    // ---------------- 1. Crash log decoder ----------------
    public sealed class CrashReportV1514
    {
        public string FileName = "", Source = "", Timestamp = "", TitleId = "", ProcessName = "", ErrorCode = "", ErrorText = "", CulpritName = "";
        public string CulpritKind = "";      // sysmodule | plugin | game | system | unknown
        public string CulpritPath = "";      // SD-relative path that "Disable Culprit" acts on
        public string ResultText = "";
        public DateTime SortTime = DateTime.MinValue;
        public string Summary()
        {
            return "Crash report: " + FileName + "\nSource: " + Source + "\nTime: " + Timestamp + "\nProgram ID: " + TitleId + " (" + CulpritName + ")"
                + "\nError: " + ErrorCode + (ErrorText.Length > 0 ? " - " + ErrorText : "") + (ResultText.Length > 0 ? "\nResult: " + ResultText : "");
        }
    }

    public static class CrashLogDecoderV1514
    {
        public static readonly Dictionary<string, string> KnownPrograms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "01006A800016E000", "Super Smash Bros. Ultimate" },
            { "420000000007E51A", "nx-ovlloader" },
            { "420000000000000B", "sys-patch" },
            { "420000000000011B", "ftpsrv" },
            { "00FF0000A11CE0FF", "Horizon-OC" },
            { "420000000000000E", "sys-clk" },
            { "4200000000000010", "sys-con" },
            { "420000000000000F", "sys-ftpd" },
            { "4200000000000000", "sys-tune" },
            { "0100000000001000", "qlaunch (Home Menu)" },
            { "010000000000100D", "Photo Viewer" },
            { "0100000000000032", "am (Application Manager)" },
            { "010000000000002B", "font" },
            { "0100000000000034", "fatal (system error screen)" },
            { "0100000000000036", "creport (crash reporter)" },
            { "0100000000000008", "fs (file system)" },
            { "010000000000003C", "nifm" },
            { "0100000000000023", "hid" },
        };

        public static string DescribeError(string module, string desc, string full)
        {
            int m; int.TryParse(module, out m);
            string modName;
            switch (m)
            {
                case 2002: modName = "Kernel"; break;
                case 2001: modName = "FS (file system)"; break;
                case 2000: modName = "OS / general"; break;
                case 2011: modName = "Loader"; break;
                case 2022: modName = "Settings"; break;
                case 2023: modName = "NCM"; break;
                case 2053: modName = "OLSC"; break;
                case 2101: modName = "PM"; break;
                case 2110: modName = "NS"; break;
                case 2128: modName = "Sockets / nifm"; break;
                case 2144: modName = "Account"; break;
                case 2145: modName = "Friends"; break;
                case 2160: modName = "AM"; break;
                case 2162: modName = "Applets"; break;
                case 2164: modName = "HID"; break;
                case 2165: modName = "Audio"; break;
                case 2168: modName = "Userland program crash (CPU exception)"; break;
                case 2181: modName = "NV services"; break;
                case 2188: modName = "Bluetooth"; break;
                case 2195: modName = "PSC / PM"; break;
                case 2345: modName = "Web applet"; break;
                default: modName = "Module " + module; break;
            }
            string detail = "";
            if (m == 2168)
            {
                switch ((desc ?? "").TrimStart('0'))
                {
                    case "": detail = "instruction abort"; break;
                    case "1": detail = "instruction abort"; break;
                    case "2": detail = "data abort (invalid memory access)"; break;
                    case "3": detail = "misaligned data access"; break;
                    case "4": detail = "misaligned PC"; break;
                    case "5": detail = "bad SVC"; break;
                    case "6": detail = "trap (e.g. abort/assert or failed assertion)"; break;
                    case "8": detail = "stack overflow"; break;
                    default: detail = "exception type " + desc; break;
                }
            }
            else if (m == 2002)
            {
                string d = (desc ?? "").TrimStart('0');
                if (d == "251") detail = "invalid memory state";
                else if (d == "257") detail = "unhandled user exception";
                else if (d == "258") detail = "invalid system call";
                else if (d == "301") detail = "out of handles";
                else detail = "kernel error " + desc;
            }
            else if (m == 2144) detail = "account error " + desc;
            else detail = "description " + desc;
            return modName + ": " + detail;
        }

        static string ReadText(string path)
        {
            try { return File.ReadAllText(path); } catch { return ""; }
        }

        public static string ResolveTitleName(string root, string tid)
        {
            if (string.IsNullOrEmpty(tid)) return "Unknown";
            string known;
            if (KnownPrograms.TryGetValue(tid, out known)) return known;
            try
            {
                string dir = Path.Combine(root ?? "", "atmosphere", "contents", tid);
                if (Directory.Exists(dir))
                {
                    foreach (var n in new[] { "toolbox.json" })
                    {
                        string p = Path.Combine(dir, n);
                        if (File.Exists(p)) { var mm = Regex.Match(File.ReadAllText(p), "\"name\"\\s*:\\s*\"([^\"]+)\""); if (mm.Success) return mm.Groups[1].Value; }
                    }
                    return "sysmodule " + tid;
                }
            }
            catch { }
            if (tid.StartsWith("42", StringComparison.Ordinal)) return "sysmodule " + tid;
            if (tid.StartsWith("01", StringComparison.Ordinal)) return "game / application " + tid;
            return "program " + tid;
        }

        public static CrashReportV1514 ParseFile(string root, string path, string source)
        {
            var r = new CrashReportV1514 { FileName = Path.GetFileName(path), Source = source };
            string t = ReadText(path);
            try { r.SortTime = File.GetLastWriteTime(path); } catch { }
            r.Timestamp = r.SortTime == DateTime.MinValue ? "" : r.SortTime.ToString("yyyy-MM-dd HH:mm:ss");
            var fn = Regex.Match(r.FileName, @"(\d{4})[_-]?(\d{2})[_-]?(\d{2})[_-]?(\d{2})[_-]?(\d{2})[_-]?(\d{2})");
            // Atmosphère report file names are often <titleid>_<timestamp>.log; prefer explicit content fields.
            var mt = Regex.Match(t, @"(?im)^\s*(?:Timestamp|Date|Time)\s*[:=]\s*(.+)$");
            if (mt.Success) r.Timestamp = mt.Groups[1].Value.Trim();

            var mp = Regex.Match(t, @"(?im)(?:Program\s*ID|Title\s*ID|TitleID|ProgramID)\s*[:=]\s*(?:0x)?([0-9A-F]{16})");
            if (mp.Success) r.TitleId = mp.Groups[1].Value.ToUpperInvariant();
            if (r.TitleId.Length == 0)
            {
                var mf = Regex.Match(r.FileName, @"([0-9A-Fa-f]{16})");
                if (mf.Success) r.TitleId = mf.Groups[1].Value.ToUpperInvariant();
            }
            var mn = Regex.Match(t, @"(?im)^\s*Process\s*Name\s*[:=]\s*(.+)$");
            if (mn.Success) r.ProcessName = mn.Groups[1].Value.Trim();

            string module = "", desc = "";
            var me = Regex.Match(t, @"(?i)(?:Error\s*Code|Error\s*Description|Result)?\s*[:=]?\s*\b(2\d{3})-(\d{4})\b");
            if (me.Success) { module = me.Groups[1].Value; desc = me.Groups[2].Value; r.ErrorCode = module + "-" + desc; }
            else
            {
                var mh = Regex.Match(t, @"(?im)^\s*(?:Result|Error\s*Code)\s*[:=]\s*(?:0x)?([0-9A-F]{1,8})\b");
                if (mh.Success)
                {
                    uint v; uint.TryParse(mh.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out v);
                    int mod = (int)(v & 0x1FF) + 2000;
                    int d = (int)((v >> 9) & 0x1FFF);
                    module = mod.ToString(); desc = d.ToString("D4");
                    r.ErrorCode = module + "-" + desc;
                    r.ResultText = "0x" + mh.Groups[1].Value.ToUpperInvariant();
                }
            }
            var mres = Regex.Match(t, @"(?im)^\s*Result\s*[:=]\s*(?:0x)?([0-9A-F]+)");
            if (mres.Success && r.ResultText.Length == 0) r.ResultText = "0x" + mres.Groups[1].Value.ToUpperInvariant();
            r.ErrorText = module.Length > 0 ? DescribeError(module, desc, r.ErrorCode) : "Unknown error";
            r.CulpritName = ResolveTitleName(root, r.TitleId);
            if (r.ProcessName.Length > 0 && r.CulpritName.StartsWith("sysmodule ") ) r.CulpritName = r.ProcessName + " (" + r.TitleId + ")";
            LocateCulprit(root, r);
            return r;
        }

        static void LocateCulprit(string root, CrashReportV1514 r)
        {
            r.CulpritKind = "unknown";
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(r.TitleId)) return;
            try
            {
                string sys = Path.Combine(root, "atmosphere", "contents", r.TitleId);
                if (Directory.Exists(sys))
                {
                    r.CulpritKind = "sysmodule";
                    string f = Path.Combine(sys, "flags", "boot2.flag");
                    r.CulpritPath = "atmosphere/contents/" + r.TitleId + "/flags/" + (File.Exists(f) ? "boot2.flag" : "boot2.flag");
                    return;
                }
                if (string.Equals(r.TitleId, "01006A800016E000", StringComparison.OrdinalIgnoreCase)) { r.CulpritKind = "game"; return; }
                if (r.TitleId.StartsWith("42")) { r.CulpritKind = "sysmodule"; return; }
                if (r.TitleId.StartsWith("01")) r.CulpritKind = "game";
            }
            catch { }
        }

        public static List<CrashReportV1514> Scan(string root, int max = 25)
        {
            var list = new List<CrashReportV1514>();
            if (string.IsNullOrEmpty(root)) return list;
            foreach (var sub in new[] { "crash_reports", "fatal_reports" })
            {
                string dir = Path.Combine(root, "atmosphere", sub);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".log" && ext != ".txt" && ext != "") continue;
                    try { list.Add(ParseFile(root, f, "atmosphere/" + sub)); } catch { }
                }
            }
            return list.OrderByDescending(x => x.SortTime).Take(max).ToList();
        }

        // Disable culprit on a LOCAL root (SD card). Sysmodule: boot2.flag -> boot2.flag.disabled.
        public static string DisableCulpritLocal(string root, CrashReportV1514 r)
        {
            if (r == null || string.IsNullOrEmpty(root)) return "Nothing to disable.";
            if (r.CulpritKind != "sysmodule" || r.CulpritPath.Length == 0) return "The culprit is not a disableable sysmodule on the SD card.";
            string f = Path.Combine(root, r.CulpritPath.Replace('/', '\\'));
            string d = f + ".disabled";
            if (!File.Exists(f)) return File.Exists(d) ? r.CulpritName + " is already disabled." : "boot2.flag not found for " + r.CulpritName + ".";
            if (File.Exists(d)) File.Delete(d);
            File.Move(f, d);
            return "Disabled " + r.CulpritName + " (renamed boot2.flag to boot2.flag.disabled).";
        }
    }

    // ---------------- 2. Fighter slot grid ----------------
    public sealed class FighterSlotEntryV1514
    {
        public string Fighter = "", Slot = "", ModName = "", ModPath = "", ThumbPath = "";
        public bool Enabled = true;
        // v1.7.13: actual folder location. Enabled also requires the ARCropolis preset to
        // include the mod, so a mod in ultimate/mods can read Enabled=false; toggling must
        // key off the folder, not the preset, or Enable targets its own folder.
        public bool InDisabledFolder;
    }

    public static class FighterSlotsV1514
    {
        public static readonly Dictionary<string, string> FighterNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"mario","Mario"},{"donkey","Donkey Kong"},{"link","Link"},{"samus","Samus"},{"samusd","Dark Samus"},{"yoshi","Yoshi"},{"kirby","Kirby"},{"fox","Fox"},
            {"pikachu","Pikachu"},{"luigi","Luigi"},{"ness","Ness"},{"captain","Captain Falcon"},{"purin","Jigglypuff"},{"peach","Peach"},{"daisy","Daisy"},
            {"koopa","Bowser"},{"sheik","Sheik"},{"zelda","Zelda"},{"mariod","Dr. Mario"},{"pichu","Pichu"},{"falco","Falco"},{"marth","Marth"},{"lucina","Lucina"},
            {"younglink","Young Link"},{"ganon","Ganondorf"},{"mewtwo","Mewtwo"},{"roy","Roy"},{"chrom","Chrom"},{"gamewatch","Mr. Game & Watch"},{"metaknight","Meta Knight"},
            {"pit","Pit"},{"pitb","Dark Pit"},{"szerosuit","Zero Suit Samus"},{"wario","Wario"},{"snake","Snake"},{"ike","Ike"},{"pokemontrainer","Pokémon Trainer"},
            {"diddy","Diddy Kong"},{"lucas","Lucas"},{"sonic","Sonic"},{"dedede","King Dedede"},{"pikmin","Olimar"},{"lucario","Lucario"},{"robot","R.O.B."},
            {"toonlink","Toon Link"},{"wolf","Wolf"},{"murabito","Villager"},{"rockman","Mega Man"},{"wiifit","Wii Fit Trainer"},{"rosetta","Rosalina & Luma"},
            {"littlemac","Little Mac"},{"gekkouga","Greninja"},{"palutena","Palutena"},{"pacman","Pac-Man"},{"reflet","Robin"},{"shulk","Shulk"},{"koopajr","Bowser Jr."},
            {"duckhunt","Duck Hunt"},{"ryu","Ryu"},{"ken","Ken"},{"cloud","Cloud"},{"kamui","Corrin"},{"bayonetta","Bayonetta"},{"inkling","Inkling"},{"ridley","Ridley"},
            {"simon","Simon"},{"richter","Richter"},{"krool","King K. Rool"},{"shizue","Isabelle"},{"gaogaen","Incineroar"},{"miifighter","Mii Brawler"},
            {"miiswordsman","Mii Swordfighter"},{"miigunner","Mii Gunner"},{"packun","Piranha Plant"},{"jack","Joker"},{"brave","Hero"},{"buddy","Banjo & Kazooie"},
            {"dolly","Terry"},{"master","Byleth"},{"tantan","Min Min"},{"pickel","Steve"},{"edge","Sephiroth"},{"eflame","Pyra"},{"elight","Mythra"},{"demon","Kazuya"},
            {"trail","Sora"},{"ptrainer","Pokémon Trainer"},{"element","Pyra / Mythra"},{"popo","Ice Climbers (Popo)"},{"nana","Ice Climbers (Nana)"},{"pzenigame","Pokémon Trainer (Squirtle)"},{"pfushigisou","Pokémon Trainer (Ivysaur)"},{"plizardon","Pokémon Trainer (Charizard)"}
        };

        public static string DisplayName(string internalName)
        {
            string n;
            if (FighterNames.TryGetValue(internalName ?? "", out n)) return n;
            if (string.IsNullOrEmpty(internalName)) return "";
            return char.ToUpperInvariant(internalName[0]) + internalName.Substring(1);
        }

        static string ModsDir(string root) { return Path.Combine(root ?? "", "ultimate", "mods"); }
        static string DisabledDir(string root) { return Path.Combine(root ?? "", "ultimate", "disabled_mods"); }

        static string FindThumb(string modDir)
        {
            try
            {
                foreach (var n in new[] { "preview.png", "preview.jpg", "thumb.png", "thumbnail.png" })
                { string p = Path.Combine(modDir, n); if (File.Exists(p)) return p; }
                var imgs = Directory.GetFiles(modDir, "*.png", SearchOption.TopDirectoryOnly);
                if (imgs.Length > 0) return imgs[0];
            }
            catch { }
            return "";
        }

        public static List<FighterSlotEntryV1514> ScanAll(string root, string choiceKey = null)
        {
            var res = new List<FighterSlotEntryV1514>();
            List<ArcWorkspaceChoice> ch; ArcWorkspaceChoice act; bool hasPreset;
            var enabledNames = ArcToolWorkspaceSyncV166.EvaluateEnabledModNames(root, choiceKey, out ch, out act, out hasPreset);
            foreach (var pair in new[] { new[] { ModsDir(root), "1" }, new[] { DisabledDir(root), "0" } })
            {
                if (!Directory.Exists(pair[0])) continue;
                foreach (var mod in Directory.GetDirectories(pair[0]))
                {
                    string modName = Path.GetFileName(mod);
                    bool isEnabled = pair[1] == "1" && enabledNames.Contains(modName);
                    string fb = Path.Combine(mod, "fighter");
                    if (!Directory.Exists(fb)) continue;
                    foreach (var fd in Directory.GetDirectories(fb))
                    {
                        string fighter = Path.GetFileName(fd).ToLowerInvariant();
                        var slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        try
                        {
                            foreach (var d in Directory.GetDirectories(fd, "*", SearchOption.AllDirectories))
                            {
                                string n = Path.GetFileName(d);
                                if (Regex.IsMatch(n, @"^c\d{2,3}$")) slots.Add(n.ToLowerInvariant());
                            }
                        }
                        catch { }
                        foreach (var s in slots)
                            res.Add(new FighterSlotEntryV1514 { Fighter = fighter, Slot = s, ModName = modName, ModPath = mod, Enabled = isEnabled, InDisabledFolder = pair[1] == "0", ThumbPath = FindThumb(mod) });
                    }
                }
            }
            return res;
        }

        // v1.6.1: per fighter+slot summary. A slot is a CONFLICT only when 2+ ENABLED mods occupy it;
        // disabled mods (ultimate/disabled_mods) are listed but never count toward a conflict.
        public sealed class FighterSlotSummaryV161
        {
            public string Fighter = "", Slot = "";
            public List<FighterSlotEntryV1514> Entries = new List<FighterSlotEntryV1514>();   // enabled first, then disabled
            public int EnabledCount, DisabledCount;
            public bool IsConflict { get { return EnabledCount >= 2; } }
            public bool DisabledOnly { get { return EnabledCount == 0 && DisabledCount >= 1; } }
            public bool IsEmpty { get { return EnabledCount == 0 && DisabledCount == 0; } }
            public string StateLabel
            {
                get
                {
                    if (IsConflict) return "CONFLICT (" + EnabledCount + " enabled)";
                    if (DisabledOnly) return DisabledCount == 1 ? "DISABLED ONLY" : "DISABLED ONLY (" + DisabledCount + ")";
                    if (EnabledCount == 1) return DisabledCount > 0 ? "OK (1 enabled, " + DisabledCount + " disabled)" : "OK";
                    return "(empty)";
                }
            }
            public string Tooltip
            {
                get
                {
                    var sb = new StringBuilder();
                    sb.Append(DisplayName(Fighter)).Append(' ').Append(Slot).Append(": ").Append(StateLabel);
                    foreach (var e in Entries) sb.Append('\n').Append(e.Enabled ? "[ENABLED] " : "[DISABLED] ").Append(e.ModName);
                    if (IsConflict) sb.Append("\nTwo or more enabled mods use this slot; disable or move one of them.");
                    else if (DisabledOnly) sb.Append("\nOnly disabled mods use this slot, so nothing is active here.");
                    else if (EnabledCount == 1 && DisabledCount > 0) sb.Append("\nDisabled mods do not conflict with the enabled mod.");
                    return sb.ToString();
                }
            }
        }

        public static FighterSlotSummaryV161 SummarizeSlot(List<FighterSlotEntryV1514> all, string fighter, string slot)
        {
            var s = new FighterSlotSummaryV161 { Fighter = fighter ?? "", Slot = (slot ?? "").ToLowerInvariant() };
            var occ = (all ?? new List<FighterSlotEntryV1514>())
                .Where(e => string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Slot, slot, StringComparison.OrdinalIgnoreCase))
                .ToList();
            s.Entries = occ.Where(e => e.Enabled).OrderBy(e => e.ModName, StringComparer.OrdinalIgnoreCase)
                .Concat(occ.Where(e => !e.Enabled).OrderBy(e => e.ModName, StringComparer.OrdinalIgnoreCase)).ToList();
            s.EnabledCount = occ.Count(e => e.Enabled);
            s.DisabledCount = occ.Count(e => !e.Enabled);
            return s;
        }

        public static List<string> Fighters(string root)
        {
            return ScanAll(root).Select(e => e.Fighter).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(DisplayName).ToList();
        }

        public static List<string> SlotsFor(List<FighterSlotEntryV1514> entries, string fighter)
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < 8; i++) set.Add("c0" + i);
            foreach (var e in entries) if (string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase)) set.Add(e.Slot);
            return set.ToList();
        }

        // Swap / move: each mod that has (fighter, from) gets from->to, and each mod that has (fighter, to) gets to->from,
        // using the existing conflict-safe two-phase remapper inside each mod folder.
        public static string SwapSlots(string root, string fighter, string from, string to, Action<string> progress = null)
        {
            from = (from ?? "").ToLowerInvariant(); to = (to ?? "").ToLowerInvariant();
            if (!Regex.IsMatch(from, @"^c\d{2,3}$") || !Regex.IsMatch(to, @"^c\d{2,3}$")) return "Invalid slot.";
            if (from == to) return "Same slot; nothing to do.";
            var all = ScanAll(root);
            var mods = all.Where(e => string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && (e.Slot == from || e.Slot == to))
                          .Select(e => e.ModPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (mods.Count == 0) return "No mods occupy " + from + " or " + to + " for " + DisplayName(fighter) + ".";
            int ok = 0; var errs = new List<string>(); var warns = new List<string>();   // v1.7.2: per-mod raw-binary slot warnings
            foreach (var m in mods)
            {
                var mine = all.Where(e => string.Equals(e.ModPath, m, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase)).Select(e => e.Slot).ToList();
                var reqs = new List<SlotRemapRequest>();
                if (mine.Contains(from)) reqs.Add(new SlotRemapRequest { Fighter = fighter, FromSlot = from, ToSlot = to });
                if (mine.Contains(to)) reqs.Add(new SlotRemapRequest { Fighter = fighter, FromSlot = to, ToSlot = from });
                var r = ModLinkEngine.ApplySlotRemaps(m, reqs, progress);
                if (r != null && r.Ok)
                {
                    ok++; foreach (var w in r.Warnings) warns.Add(Path.GetFileName(m) + ": " + w);
                    if (mine.Contains(from)) SoundChangeManifestV221.Record(m, "slot", fighter + ":" + from + ">" + to);   // v2.2.1
                    else if (mine.Contains(to)) SoundChangeManifestV221.Record(m, "slot", fighter + ":" + to + ">" + from);
                }
                else errs.Add(Path.GetFileName(m) + ": " + (r != null ? r.Error : "failed"));
            }
            return "Swapped " + DisplayName(fighter) + " " + from + " <-> " + to + " in " + ok + " mod(s)."
                + (warns.Count > 0 ? " WARNING: " + string.Join("; ", warns.ToArray()) : "")
                + (errs.Count > 0 ? " Errors: " + string.Join("; ", errs.ToArray()) : "");
        }

        // v1.7.14 (Eric): the slots-manager toggle is ONLY the ARCropolis toggle for the
        // selected profile/workspace — it changes that preset's config, never moves the
        // mod folder. (Legacy exception: a mod sitting in ultimate/disabled_mods must come
        // back to ultimate/mods before the preset can enable it.)
        public static string SetEnabled(FighterSlotEntryV1514 e, bool enable, string root)
        {
            try
            {
                if (e.InDisabledFolder)
                {
                    string dst = Path.Combine(ModsDir(root), e.ModName);
                    if (Directory.Exists(dst)) return "Could not enable " + e.ModName + ": a copy already exists in ultimate/mods. Remove one copy first; nothing was changed.";
                    Directory.Move(e.ModPath, dst);
                    e.ModPath = dst;
                    e.InDisabledFolder = false;
                    e.Enabled = false;
                    enable = true;
                }
                var fs = new LocalSdFs(root);
                if (ArcPresetToggleV1422.ActiveState() == null)
                {
                    try
                    {
                        var mods = Directory.Exists(ModsDir(root))
                            ? Directory.GetDirectories(ModsDir(root)).Select(Path.GetFileName).ToList()
                            : new List<string>();
                        ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(fs, mods);
                    }
                    catch { }
                }
                if (ArcPresetToggleV1422.ActiveState() == null)
                    return "Could not change " + e.ModName + ": no ARCropolis preset is active for the selected profile/workspace. Nothing was changed.";
                var synth = new ComponentRow
                {
                    Component = e.ModName,
                    ModFolder = e.ModName,
                    Category = "Cosmetic Mod",
                    IsCosmeticMod = true,
                    IsDisabled = !e.Enabled,
                    OnSwitch = "yes",
                    SwitchPath = "ultimate/mods/" + e.ModName
                };
                var res = ArcPresetToggleV1422.Run(synth, fs, new SdPushTarget(root), null);
                if (res.Ok) e.Enabled = enable;
                return res.Message;
            }
            catch (Exception ex) { return "Could not change " + e.ModName + ": " + ex.Message; }
        }

        public static string Uninstall(FighterSlotEntryV1514 e, string root)
        {
            try
            {
                // Safe uninstall: move to a backup folder next to the app instead of deleting.
                string bk = Path.Combine(Program.BaseDir ?? ".", "backups", "uninstalled_mods", DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + e.ModName);
                Directory.CreateDirectory(Path.GetDirectoryName(bk));
                Directory.Move(e.ModPath, bk);
                if (!Program.SelfTestRunV1422 || MainWindow.ModSyncInSelfTestV2121) ModStateBusV2121.Publish(root, "uninstall", false, e.ModName);
                return "Uninstalled " + e.ModName + " (moved to backup " + bk + ").";
            }
            catch (Exception ex) { return "Could not uninstall " + e.ModName + ": " + ex.Message; }
        }
    }

    // ---------------- 3. Loadout export / import ----------------
    public sealed class LoadoutItemV1514
    {
        public string Name = "", Kind = "", SourceUrl = "", Slots = "";
        public bool Enabled = true;
    }

    public static class LoadoutV1514
    {
        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " "); }
        static string Unesc(string s) { return (s ?? "").Replace("\\\"", "\"").Replace("\\\\", "\\"); }

        static string SourceUrlOf(string modDir)
        {
            foreach (var n in new[] { "info.toml", "metadata.json", "gb.json" })
            {
                try
                {
                    string p = Path.Combine(modDir, n);
                    if (!File.Exists(p)) continue;
                    var m = Regex.Match(File.ReadAllText(p), @"https?://(?:www\.)?(?:gamebanana\.com|github\.com)/[^\s""']+");
                    if (m.Success) return m.Value;
                }
                catch { }
            }
            return "";
        }

        public static List<LoadoutItemV1514> Collect(string root)
        {
            var items = new List<LoadoutItemV1514>();
            var slots = FighterSlotsV1514.ScanAll(root);
            foreach (var pair in new[] { new[] { Path.Combine(root, "ultimate", "mods"), "1" }, new[] { Path.Combine(root, "ultimate", "disabled_mods"), "0" } })
            {
                if (!Directory.Exists(pair[0])) continue;
                foreach (var d in Directory.GetDirectories(pair[0]).OrderBy(x => x))
                {
                    string name = Path.GetFileName(d);
                    var sl = slots.Where(s => string.Equals(s.ModPath, d, StringComparison.OrdinalIgnoreCase)).Select(s => s.Fighter + ":" + s.Slot).Distinct().OrderBy(x => x);
                    items.Add(new LoadoutItemV1514 { Name = name, Kind = "smash_mod", Enabled = pair[1] == "1", SourceUrl = SourceUrlOf(d), Slots = string.Join(",", sl.ToArray()) });
                }
            }
            string plug = Path.Combine(root, "skyline", "plugins");
            if (Directory.Exists(plug))
            {
                foreach (var f in Directory.GetFiles(plug, "*.nro").OrderBy(x => x))
                    items.Add(new LoadoutItemV1514 { Name = Path.GetFileName(f), Kind = "plugin", Enabled = true, SourceUrl = SourceUrlOf(plug) });
                string dis = Path.Combine(plug, "temporarily disabled");
                if (Directory.Exists(dis)) foreach (var f in Directory.GetFiles(dis, "*.nro").OrderBy(x => x))
                    items.Add(new LoadoutItemV1514 { Name = Path.GetFileName(f), Kind = "plugin", Enabled = false });
            }
            string ovl = Path.Combine(root, "switch", ".overlays");
            if (Directory.Exists(ovl))
            {
                foreach (var f in Directory.GetFiles(ovl, "*.ovl").OrderBy(x => x))
                    items.Add(new LoadoutItemV1514 { Name = Path.GetFileName(f), Kind = "overlay", Enabled = true });
                string dis = Path.Combine(ovl, "disabled");
                if (Directory.Exists(dis)) foreach (var f in Directory.GetFiles(dis, "*.ovl").OrderBy(x => x))
                    items.Add(new LoadoutItemV1514 { Name = Path.GetFileName(f), Kind = "overlay", Enabled = false });
            }
            return items;
        }

        public static string ToJson(List<LoadoutItemV1514> items)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"format\": \"SwitchModsAutoUpdater-loadout\",\n  \"version\": 1,\n  \"app\": \"" + RemoteSources.AppVersion + "\",\n  \"items\": [\n");
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                sb.Append("    { \"name\": \"" + Esc(it.Name) + "\", \"kind\": \"" + Esc(it.Kind) + "\", \"enabled\": " + (it.Enabled ? "true" : "false")
                    + ", \"source\": \"" + Esc(it.SourceUrl) + "\", \"slots\": \"" + Esc(it.Slots) + "\" }" + (i < items.Count - 1 ? "," : "") + "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        public static List<LoadoutItemV1514> ParseJson(string json)
        {
            var list = new List<LoadoutItemV1514>();
            if (string.IsNullOrEmpty(json) || json.IndexOf("SwitchModsAutoUpdater-loadout", StringComparison.Ordinal) < 0) return list;
            foreach (Match m in Regex.Matches(json, @"\{([^{}]*""name""[^{}]*)\}"))
            {
                string b = m.Groups[1].Value;
                var it = new LoadoutItemV1514();
                var mm = Regex.Match(b, "\"name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (mm.Success) it.Name = Unesc(mm.Groups[1].Value);
                mm = Regex.Match(b, "\"kind\"\\s*:\\s*\"([^\"]*)\""); if (mm.Success) it.Kind = mm.Groups[1].Value;
                mm = Regex.Match(b, "\"source\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (mm.Success) it.SourceUrl = Unesc(mm.Groups[1].Value).Replace("\\/", "/");
                mm = Regex.Match(b, "\"slots\"\\s*:\\s*\"([^\"]*)\""); if (mm.Success) it.Slots = mm.Groups[1].Value;
                mm = Regex.Match(b, "\"enabled\"\\s*:\\s*(true|false)"); it.Enabled = !mm.Success || mm.Groups[1].Value == "true";
                if (it.Name.Length > 0) list.Add(it);
            }
            return list;
        }

        public static void ExportJson(string root, string path) { File.WriteAllText(path, ToJson(Collect(root)), new UTF8Encoding(false)); }

        public static void ExportZip(string root, string jsonPath, string zipPath)
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                z.CreateEntryFromFile(jsonPath, "loadout.json");
                foreach (var sub in new[] { "ultimate/mods", "ultimate/disabled_mods", "skyline/plugins", "switch/.overlays" })
                {
                    string d = Path.Combine(root, sub.Replace('/', '\\'));
                    if (!Directory.Exists(d)) continue;
                    foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                    {
                        string rel = sub + f.Substring(d.Length).Replace('\\', '/');
                        z.CreateEntryFromFile(f, "sd/" + rel);
                    }
                }
            }
        }

        public sealed class PreviewRow { public LoadoutItemV1514 Item; public bool Installed; public string Status = ""; }

        public static List<PreviewRow> Preview(string root, List<LoadoutItemV1514> items)
        {
            var rows = new List<PreviewRow>();
            var have = Collect(root);
            foreach (var it in items)
            {
                bool inst = have.Any(h => string.Equals(h.Name, it.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(h.Kind, it.Kind, StringComparison.OrdinalIgnoreCase));
                rows.Add(new PreviewRow { Item = it, Installed = inst, Status = inst ? "Already installed (skip)" : (it.SourceUrl.Length > 0 ? "Will download from " + it.SourceUrl : "Missing - no source URL recorded") });
            }
            return rows;
        }

        // One-click install of missing items. downloader(url, destFile) lets tests avoid the network.
        public static Func<string, string, bool> DownloaderForTest;
        public static string InstallMissing(string root, List<PreviewRow> rows)
        {
            int done = 0, skipped = 0, failed = 0;
            foreach (var r in rows)
            {
                if (r.Installed) { skipped++; continue; }
                if (r.Item.SourceUrl.Length == 0) { failed++; continue; }
                try
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "sua_loadout_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tmp);
                    string file = Path.Combine(tmp, "download.zip");
                    bool ok = DownloaderForTest != null ? DownloaderForTest(r.Item.SourceUrl, file) : DownloadUrl(r.Item.SourceUrl, file);
                    if (!ok || !File.Exists(file)) { failed++; continue; }
                    string dest;
                    if (r.Item.Kind == "smash_mod") dest = Path.Combine(root, "ultimate", r.Item.Enabled ? "mods" : "disabled_mods", r.Item.Name);
                    else if (r.Item.Kind == "plugin") dest = Path.Combine(root, "skyline", "plugins");
                    else dest = Path.Combine(root, "switch", ".overlays");
                    Directory.CreateDirectory(dest);
                    string loadoutErr;
                    if (!ArchiveExtractV1761.TryExtract(file, dest, out loadoutErr)) { failed++; continue; }
                    try { Directory.Delete(tmp, true); } catch { }
                    done++;
                }
                catch { failed++; }
            }
            return "Loadout install: " + done + " installed, " + skipped + " already installed (skipped), " + failed + " failed.";
        }

        static bool DownloadUrl(string url, string dest)
        {
            try
            {
                // GitHub repo URLs -> latest release zip asset is not resolved here; direct links only.
                using (var wc = new System.Net.WebClient()) { wc.Headers["User-Agent"] = "SwitchModsAutoUpdater"; wc.DownloadFile(url, dest); }
                return true;
            }
            catch { return false; }
        }
    }

    // ---------------- 4. SD storage breakdown & junk cleaner ----------------
    public sealed class StorageReportV1514
    {
        public long Total, Free, SmashMods, CfwHomebrew, Nintendo, Other;
        public List<KeyValuePair<string, long>> TopMods = new List<KeyValuePair<string, long>>();
        public static string Fmt(long b)
        {
            double v = b;
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 ? "0" : "0.0") + " " + u[i];
        }
        public static long DirSizeSafe(string dir) { return SdStorageV1514.DirSize(dir); }
    }

    public static class SdStorageV1514
    {

        // v1.6.1: one selectable row in SD Storage & Cleanup (a mod folder or a verified junk item).
        public sealed class StorageRowV161
        {
            public string Kind = "";      // "mod" | "disabled_mod" | "junk"
            public string Name = "";
            public string Path = "";
            public long Size;
        }

        // All Smash mod folders in ultimate/mods and ultimate/disabled_mods, largest first.
        public static List<StorageRowV161> AllMods(string root)
        {
            var res = new List<StorageRowV161>();
            foreach (var pair in new[] { new[] { "mods", "mod" }, new[] { "disabled_mods", "disabled_mod" } })
            {
                string dir = Path.Combine(root ?? "", "ultimate", pair[0]);
                if (!Directory.Exists(dir)) continue;
                foreach (var d in Directory.GetDirectories(dir))
                    res.Add(new StorageRowV161 { Kind = pair[1], Name = Path.GetFileName(d), Path = d, Size = StorageReportV1514.DirSizeSafe(d) });
            }
            return res.OrderByDescending(x => x.Size).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static long ItemSize(string p)
        {
            try
            {
                if (File.Exists(p)) return new FileInfo(p).Length;
                if (Directory.Exists(p)) return StorageReportV1514.DirSizeSafe(p);
            }
            catch { }
            return 0;
        }

        static bool IsUnder(string child, string parent)
        {
            string c = Path.GetFullPath(child).TrimEnd('\\', '/') + "\\";
            string p = Path.GetFullPath(parent).TrimEnd('\\', '/') + "\\";
            return c.StartsWith(p, StringComparison.OrdinalIgnoreCase) && c.Length > p.Length;
        }

        // Strict guard: only a direct child mod folder of ultimate/mods or ultimate/disabled_mods, or a verified junk item.
        public static bool CanDeleteV161(string root, StorageRowV161 row, out string reason)
        {
            reason = "";
            if (row == null || string.IsNullOrEmpty(root) || string.IsNullOrEmpty(row.Path)) { reason = "Nothing selected."; return false; }
            string full;
            try { full = Path.GetFullPath(row.Path); } catch { reason = "Invalid path."; return false; }
            string rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
            if (string.Equals(full.TrimEnd('\\', '/'), rootFull, StringComparison.OrdinalIgnoreCase)) { reason = "The SD card root can never be deleted."; return false; }
            if (!IsUnder(full, rootFull)) { reason = "Item is outside the SD card."; return false; }
            string rel = full.Substring(rootFull.Length).TrimStart('\\', '/').Replace('\\', '/');
            string top = rel.Split('/')[0].ToLowerInvariant();
            if (top == "nintendo" || top == "emummc" || top == "atmosphere" || top == "bootloader")
            { reason = "Protected folder (" + top + ") can never be deleted from here."; return false; }
            if (row.Kind == "mod" || row.Kind == "disabled_mod")
            {
                string parent = Path.GetDirectoryName(full.TrimEnd('\\', '/')) ?? "";
                string mods = Path.GetFullPath(Path.Combine(rootFull, "ultimate", "mods")).TrimEnd('\\', '/');
                string dis = Path.GetFullPath(Path.Combine(rootFull, "ultimate", "disabled_mods")).TrimEnd('\\', '/');
                bool direct = string.Equals(parent.TrimEnd('\\', '/'), mods, StringComparison.OrdinalIgnoreCase)
                           || string.Equals(parent.TrimEnd('\\', '/'), dis, StringComparison.OrdinalIgnoreCase);
                if (!direct || !Directory.Exists(full)) { reason = "Only individual mod folders inside ultimate/mods or ultimate/disabled_mods can be deleted."; return false; }
                return true;
            }
            if (row.Kind == "junk")
            {
                bool verified = SdStorageV1514.FindJunk(rootFull).Any(j => string.Equals(Path.GetFullPath(j).TrimEnd('\\', '/'), full.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
                if (!verified) { reason = "This item is not a verified junk file."; return false; }
                return true;
            }
            reason = "Only mod folders and junk items can be deleted.";
            return false;
        }

        public static string DeleteV161(string root, StorageRowV161 row)
        {
            string reason;
            if (!CanDeleteV161(root, row, out reason)) return "Not deleted: " + reason;
            try
            {
                long size = ItemSize(row.Path);
                if (File.Exists(row.Path)) File.Delete(row.Path);
                else if (Directory.Exists(row.Path)) Directory.Delete(row.Path, true);
                else return "Not deleted: item no longer exists.";
                return "Deleted " + row.Name + ", freed " + StorageReportV1514.Fmt(size) + ".";
            }
            catch (Exception ex) { return "Could not delete " + row.Name + ": " + ex.Message; }
        }

        public static long DirSize(string dir)
        {
            long s = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                { try { s += new FileInfo(f).Length; } catch { } }
            }
            catch { }
            return s;
        }

        public static StorageReportV1514 Scan(string root)
        {
            var r = new StorageReportV1514();
            try { var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))); if (di.IsReady) { r.Total = di.TotalSize; r.Free = di.AvailableFreeSpace; } } catch { }
            r.SmashMods = DirSize(Path.Combine(root, "ultimate"));
            foreach (var d in new[] { "atmosphere", "bootloader", "switch", "config", "sept", "payloads" }) r.CfwHomebrew += DirSize(Path.Combine(root, d));
            foreach (var d in new[] { "Nintendo", "emuMMC", "emummc" }) r.Nintendo += DirSize(Path.Combine(root, d));
            long all = DirSize(root);
            r.Other = Math.Max(0, all - r.SmashMods - r.CfwHomebrew - r.Nintendo);
            if (r.Total == 0) r.Total = all;
            string mods = Path.Combine(root, "ultimate", "mods");
            if (Directory.Exists(mods))
                r.TopMods = Directory.GetDirectories(mods).Select(d => new KeyValuePair<string, long>(Path.GetFileName(d), DirSize(d))).OrderByDescending(k => k.Value).Take(10).ToList();
            return r;
        }

        static bool IsJunkFile(string path, string root)
        {
            string rel = path.Substring(root.TrimEnd('\\').Length).TrimStart('\\').Replace('\\', '/').ToLowerInvariant();
            if (rel.StartsWith("nintendo/") || rel.StartsWith("emummc/") || rel.StartsWith("ultimate/mods/")) return false;
            string name = Path.GetFileName(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (rel.StartsWith("atmosphere/crash_reports/") && ext == ".log") return true;
            if (rel.StartsWith("atmosphere/fatal_reports/")) return true;
            if (ext == ".tmp" || ext == ".bak") return true;
            if (name.StartsWith("._")) return true;
            return false;
        }

        public static List<string> FindJunk(string root)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return res;
            foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(root.TrimEnd('\\').Length).TrimStart('\\').Replace('\\', '/');
                if (rel.IndexOf("__MACOSX/", StringComparison.OrdinalIgnoreCase) >= 0 && !rel.StartsWith("Nintendo/", StringComparison.OrdinalIgnoreCase)) { res.Add(f); continue; }
                if (IsJunkFile(f, root.TrimEnd('\\'))) res.Add(f);
            }
            foreach (var d in Directory.EnumerateDirectories(root, "__MACOSX", SearchOption.AllDirectories))
                if (d.IndexOf("\\Nintendo\\", StringComparison.OrdinalIgnoreCase) < 0) res.Add(d);
            return res.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string CleanJunk(string root, List<string> junk)
        {
            int n = 0; long bytes = 0;
            foreach (var p in junk ?? new List<string>())
            {
                try
                {
                    if (File.Exists(p))
                    {
                        string rel = p.Substring(root.TrimEnd('\\').Length).Replace('\\', '/');
                        bool mac = rel.IndexOf("__MACOSX", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!mac && !IsJunkFile(p, root.TrimEnd('\\'))) continue;   // safety: never delete non-junk
                        bytes += new FileInfo(p).Length; File.Delete(p); n++;
                    }
                    else if (Directory.Exists(p) && Path.GetFileName(p) == "__MACOSX") { Directory.Delete(p, true); n++; }
                }
                catch { }
            }
            return "Cleaned " + n + " junk item(s), freed " + StorageReportV1514.Fmt(bytes) + ".";
        }
    }

    // ---------------- 5. SD health check ----------------
    public sealed class HealthItemV1514 { public string Name = "", Level = "", Detail = ""; }   // ok | warn | bad

    public static class SdHealthV1514
    {
        public static string FormatOverrideForTest;

        public static string DriveFormat(string root)
        {
            if (FormatOverrideForTest != null) return FormatOverrideForTest;
            try { var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))); return di.IsReady ? (di.DriveFormat ?? "") : ""; } catch { return ""; }
        }

        public static int CountArchiveBits(string root)
        {
            int n = 0;
            foreach (var top in ArchiveBitFixerV159.Folders)
            {
                string d = Path.Combine(root, top);
                if (!Directory.Exists(d)) continue;
                try
                {
                    if ((File.GetAttributes(d) & FileAttributes.Archive) != 0) n++;
                    foreach (var e in Directory.EnumerateFileSystemEntries(d, "*", SearchOption.AllDirectories))
                    { try { if ((File.GetAttributes(e) & FileAttributes.Archive) != 0) n++; } catch { } }
                }
                catch { }
            }
            return n;
        }

        public static List<string> ValidateHekateIni(string root)
        {
            var issues = new List<string>();
            string p = Path.Combine(root, "bootloader", "hekate_ipl.ini");
            if (!File.Exists(p)) { issues.Add("bootloader/hekate_ipl.ini is missing."); return issues; }
            string[] lines;
            try { lines = File.ReadAllLines(p); } catch (Exception ex) { issues.Add("Could not read hekate_ipl.ini: " + ex.Message); return issues; }
            int entries = 0; string section = null; bool sectionHasBoot = false;
            Action closeSection = () => { if (section != null && !section.Equals("config", StringComparison.OrdinalIgnoreCase) && !sectionHasBoot) issues.Add("Boot entry [" + section + "] has no payload/fss0/pkg3/kip1 key."); };
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0 || l.StartsWith("#") || l.StartsWith(";")) continue;
                if (l.StartsWith("["))
                {
                    closeSection();
                    if (!l.EndsWith("]")) { issues.Add("Line " + (i + 1) + ": section header missing closing ']'."); section = l.Substring(1); }
                    else section = l.Substring(1, l.Length - 2).Trim();
                    sectionHasBoot = false;
                    if (!section.Equals("config", StringComparison.OrdinalIgnoreCase)) entries++;
                    continue;
                }
                int eq = l.IndexOf('=');
                if (eq <= 0) { issues.Add("Line " + (i + 1) + ": not a key=value pair: " + l); continue; }
                string key = l.Substring(0, eq).Trim().ToLowerInvariant();
                string val = l.Substring(eq + 1).Trim();
                if (val.Length == 0) issues.Add("Line " + (i + 1) + ": '" + key + "' has an empty value.");
                if (key == "payload" || key == "fss0" || key == "pkg3" || key == "kip1")
                {
                    sectionHasBoot = true;
                    string rel = val.Replace('/', '\\');
                    try { if (!File.Exists(Path.Combine(root, rel)) && !Directory.Exists(Path.Combine(root, rel))) issues.Add("Boot entry [" + section + "] points to missing " + val + "."); } catch { }
                }
            }
            closeSection();
            if (entries == 0) issues.Add("hekate_ipl.ini has no boot entries.");
            return issues;
        }

        public static List<HealthItemV1514> Check(string root)
        {
            var r = new List<HealthItemV1514>();
            string fmt = DriveFormat(root);
            if (fmt.Equals("FAT32", StringComparison.OrdinalIgnoreCase) || fmt.Equals("FAT", StringComparison.OrdinalIgnoreCase))
                r.Add(new HealthItemV1514 { Name = "Filesystem", Level = "ok", Detail = fmt + " - recommended for Switch SD cards." });
            else if (fmt.IndexOf("exFAT", StringComparison.OrdinalIgnoreCase) >= 0)
                r.Add(new HealthItemV1514 { Name = "Filesystem", Level = "warn", Detail = "exFAT - higher corruption risk on Switch (especially without safe eject). FAT32 is recommended." });
            else
                r.Add(new HealthItemV1514 { Name = "Filesystem", Level = "warn", Detail = (fmt.Length > 0 ? fmt : "Unknown format") + " - FAT32 is recommended." });
            int ab = CountArchiveBits(root);
            r.Add(new HealthItemV1514 { Name = "Archive bits", Level = ab == 0 ? "ok" : "warn", Detail = ab == 0 ? "No archive bits set on Atmosphère / bootloader / homebrew / mods folders." : ab + " file(s)/folder(s) have the Archive attribute set (can break homebrew/mods). Use Fix Archive Bits." });
            var ini = ValidateHekateIni(root);
            r.Add(new HealthItemV1514 { Name = "hekate_ipl.ini", Level = ini.Count == 0 ? "ok" : "warn", Detail = ini.Count == 0 ? "Syntax OK and boot entries valid." : string.Join(" ", ini.ToArray()) });
            bool nyx = File.Exists(Path.Combine(root, "bootloader", "sys", "nyx.bin"));
            r.Add(new HealthItemV1514 { Name = "nyx.bin", Level = nyx ? "ok" : "bad", Detail = nyx ? "bootloader/sys/nyx.bin present." : "bootloader/sys/nyx.bin missing - Hekate cannot show its GUI / USB Tools." });
            bool db = File.Exists(Path.Combine(root, "switch", "daybreak.nro"));
            r.Add(new HealthItemV1514 { Name = "Daybreak", Level = db ? "ok" : "warn", Detail = db ? "switch/daybreak.nro present." : "switch/daybreak.nro missing - needed to install firmware with Daybreak." });
            bool emuIni = File.Exists(Path.Combine(root, "emuMMC", "emummc.ini"));
            r.Add(new HealthItemV1514 { Name = "emuMMC", Level = emuIni ? "ok" : "warn", Detail = emuIni ? "emuMMC/emummc.ini present." : "emuMMC not detected (emuMMC/emummc.ini missing) - create an emuMMC in Hekate to keep CFW separate from sysNAND." });
            return r;
        }
    }

    // ---------------- 6. RCM dongle auto-sync ----------------
    public sealed class RcmDongleV1514
    {
        public string Root = "", Label = "";
        public List<string> Slots = new List<string>();   // payload paths relative to dongle root
    }

    public static class RcmDongleSyncV1514
    {
        public static List<string> RootsOverrideForTest;   // self-tests: mock dongle folders only

        public static RcmDongleV1514 Inspect(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return null;
                // v1.6.2: every known RCMLoader slot folder that exists counts, even when it has no payload.bin yet,
                // plus any other non-system top-level folder that contains payload.bin. Backups / system folders excluded.
                var slots = new List<string>();
                string[] standard = { "ATMOSPHERE_HEKATE", "REINX", "SXOS", "USER1", "USER2", "USER3" };
                bool standardFound = false;
                foreach (var std in standard)
                    if (Directory.Exists(Path.Combine(root, std))) { slots.Add(std + "/payload.bin"); standardFound = true; }
                foreach (var d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith("payload_backup_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) || n.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)) continue;
                    if (standard.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) continue;
                    if (File.Exists(Path.Combine(d, "payload.bin"))) slots.Add(n + "/payload.bin");
                }
                bool layout = standardFound || slots.Any(s => s.StartsWith("USER", StringComparison.OrdinalIgnoreCase) || s.StartsWith("ATMOSPHERE", StringComparison.OrdinalIgnoreCase))
                    || Directory.Exists(Path.Combine(root, "RCMLoader")) || File.Exists(Path.Combine(root, "RCMLoader.txt"));
                if (!layout || slots.Count == 0) return null;
                return new RcmDongleV1514 { Root = root, Label = "RCM dongle " + root, Slots = slots };
            }
            catch { return null; }
        }

        public static List<RcmDongleV1514> Detect()
        {
            var res = new List<RcmDongleV1514>();
            var roots = new List<string>();
            if (RootsOverrideForTest != null) roots.AddRange(RootsOverrideForTest);
            else if (Program.SelfTestRunV1422) return res;
            else
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady || d.DriveType != DriveType.Removable) continue;
                        if (d.TotalSize > 64L * 1024 * 1024) continue;   // dongles are tiny flash drives
                        if (LocalSdFs.LooksLikeSwitchSd(d.RootDirectory.FullName)) continue;
                        roots.Add(d.RootDirectory.FullName);
                    }
                    catch { }
                }
            }
            foreach (var r in roots) { var dg = Inspect(r); if (dg != null) res.Add(dg); }
            return res;
        }

        public static string UpdateToHekate(RcmDongleV1514 dongle, string hekateBin)
        {
            if (dongle == null) return "No RCM dongle detected.";
            if (string.IsNullOrEmpty(hekateBin) || !File.Exists(hekateBin)) return "No Hekate payload available. Use Inject Payload to download the latest Hekate first.";
            string bkDir = Path.Combine(dongle.Root, "payload_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            int n = 0;
            foreach (var slot in dongle.Slots)
            {
                string dst = Path.Combine(dongle.Root, slot.Replace('/', '\\'));
                if (File.Exists(dst))
                {
                    Directory.CreateDirectory(bkDir);
                    File.Copy(dst, Path.Combine(bkDir, slot.Replace('/', '_').Replace('\\', '_') + ".bak"), true);
                }
                File.Copy(hekateBin, dst, true);
                n++;
            }
            return "Updated " + n + " dongle payload slot(s) to " + Path.GetFileName(hekateBin) + (Directory.Exists(bkDir) ? " (previous payloads backed up in " + Path.GetFileName(bkDir) + ")" : "") + ".";
        }
    }
}
