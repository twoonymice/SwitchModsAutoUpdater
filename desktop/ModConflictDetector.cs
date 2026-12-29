// v1.4.16: ARCropolis-style Smash mod conflict detector with session caching,
// live progress reporting, cancellation support, and plain-text report export.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class ConflictProgress
    {
        public int ScannedMods;
        public int TotalMods;
        public string CurrentMod = "";
    }

    public class ModConflictEntry
    {
        public string ModFolder = "";
        public string DisplayName = "";
        public List<string> ConflictingMods = new List<string>();
        public Dictionary<string, List<string>> OverlappingFilesByMod = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public int TotalOverlappingFiles;
    }

    public class FileConflictPair
    {
        public string RelativePath = "";
        public List<string> Mods = new List<string>();
    }

    public class ConflictScanResult
    {
        public bool Cancelled;
        public int TotalEnabledMods;
        public Dictionary<string, HashSet<string>> ModFileIndex = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ModConflictEntry> ByMod = new Dictionary<string, ModConflictEntry>(StringComparer.OrdinalIgnoreCase);
        public List<FileConflictPair> OverlappingFiles = new List<FileConflictPair>();
        public ArcEnabledState ArcState = null;   // v1.4.18
        public List<string> ArcDisabledMods = new List<string>();   // v1.4.18: mods in /ultimate/mods/ disabled inside ARCropolis

        public bool HasConflicts { get { return ByMod.Count > 0; } }

        public string FormatTextReport(string sourceDescription)
        {
            var sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("Switch Mods Auto-Updater v" + RemoteSources.AppVersion + " — ARCropolis Mod Conflict Report");
            sb.AppendLine("======================================================================");
            sb.AppendLine("Generated:           " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (!string.IsNullOrEmpty(sourceDescription))
                sb.AppendLine("Source:              " + sourceDescription);
            sb.AppendLine("Enabled mods:        " + TotalEnabledMods);
            sb.AppendLine("Conflicting mods:    " + ByMod.Count);
            sb.AppendLine("Overlapping files:   " + OverlappingFiles.Count);
            sb.AppendLine();

            if (!HasConflicts)
            {
                sb.AppendLine("No file conflicts detected among enabled mods in /ultimate/mods/.");
                return sb.ToString();
            }

            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("1. CONFLICTS BY MOD");
            sb.AppendLine("----------------------------------------------------------------------");
            foreach (var entry in ByMod.Values.OrderBy(e => e.ModFolder, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine();
                sb.AppendLine("[MOD] " + entry.ModFolder + "  (" + entry.ConflictingMods.Count + " conflicting mod(s), " + entry.TotalOverlappingFiles + " overlapping file(s))");
                sb.AppendLine("  Conflicts with: " + string.Join(", ", entry.ConflictingMods.ToArray()));
                foreach (var kv in entry.OverlappingFilesByMod.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    sb.AppendLine("  vs. " + kv.Key + " (" + kv.Value.Count + " file(s)):");
                    foreach (var f in kv.Value)
                        sb.AppendLine("    - " + f);
                }
            }

            sb.AppendLine();
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("2. ALL OVERLAPPING FILE PATHS");
            sb.AppendLine("----------------------------------------------------------------------");
            foreach (var pair in OverlappingFiles)
            {
                sb.AppendLine(pair.RelativePath);
                sb.AppendLine("  Mods: " + string.Join(", ", pair.Mods.ToArray()));
            }
            return sb.ToString();
        }
    }

    public class IncomingConflictCheckResult
    {
        public bool Cancelled;
        public string IncomingModName = "";
        public Dictionary<string, List<string>> ConflictsByMod = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public List<string> AllOverlappingFiles = new List<string>();
        public bool HasConflicts { get { return ConflictsByMod.Count > 0; } }
    }

    public partial class ModConflictCache
    {
        readonly object sync = new object();
        string sourceKey = "";
        Dictionary<string, HashSet<string>> index = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        bool populated = false;
        ArcEnabledState arcState = null;   // v1.4.18

        public ArcEnabledState ArcState { get { lock (sync) { return arcState; } } set { lock (sync) { arcState = value; } } }

        public void Clear()
        {
            lock (sync)
            {
                sourceKey = "";
                index.Clear(); versionV2123++;
                arcState = null;
                populated = false;
            }
        }

        public bool HasData
        {
            get { lock (sync) { return populated || index.Count > 0; } }
        }

        public bool IsPopulatedFor(string key)
        {
            lock (sync)
            {
                return populated && string.Equals(sourceKey, key ?? "", StringComparison.OrdinalIgnoreCase);
            }
        }

        public Dictionary<string, HashSet<string>> Snapshot()
        {
            lock (sync)
            {
                var copy = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in index)
                    copy[kv.Key] = new HashSet<string>(kv.Value, StringComparer.OrdinalIgnoreCase);
                return copy;
            }
        }

        public void ReplaceAll(string key, Dictionary<string, HashSet<string>> newIndex)
        {
            lock (sync)
            {
                sourceKey = key ?? ""; versionV2123++;
                index = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                if (newIndex != null)
                {
                    foreach (var kv in newIndex)
                        index[kv.Key] = new HashSet<string>(kv.Value, StringComparer.OrdinalIgnoreCase);
                }
                populated = true;
            }
        }

        public void RemoveMod(string folderName)
        {
            if (string.IsNullOrEmpty(folderName)) return;
            lock (sync)
            {
                if (index.Remove(folderName)) versionV2123++;
            }
        }

        public void UpsertMod(string folderName, IEnumerable<string> relFiles)
        {
            if (string.IsNullOrEmpty(folderName)) return;
            lock (sync)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (relFiles != null)
                {
                    foreach (var f in relFiles)
                        if (!string.IsNullOrEmpty(f)) set.Add(f);
                }
                index[folderName] = set; versionV2123++;
                populated = true;
            }
        }

        public bool TryGetModFiles(string folderName, out HashSet<string> files)
        {
            files = null;
            if (string.IsNullOrEmpty(folderName)) return false;
            lock (sync)
            {
                HashSet<string> existing;
                if (index.TryGetValue(folderName, out existing))
                {
                    files = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                    return true;
                }
                return false;
            }
        }
    }


    // v1.4.18: ARCropolis-aware enabled/disabled state for /ultimate/mods/ folders.
    // ARCropolis (3.2+/4.x, crates/config + src/fs/discover.rs) stores, per user, under
    //   sd:/ultimate/arcropolis/config/<uid0>/<uid1>/
    //     workspace       -> active workspace name (plain text)
    //     workspace_list  -> JSON { "WorkspaceName": "presetFileName", ... }  (Default -> "presets")
    //     <presetFile>    -> JSON array of hash40 values = ALLOWLIST of enabled mod folders
    //     legacy_discovery-> flag file: when present, enabled = folder name does not start with '.'
    // A mod folder is active when presets.contains(hash40("<mods root>/<folder>")), and ARCropolis hashes the
    // path exactly as read_dir returns it (normally "sd:/ultimate/mods/<folder>"). Leading-dot folders and the
    // updater's ultimate/disabled_mods are always treated as disabled.
    public class ArcEnabledState
    {
        public bool HasPreset = false;          // an ARCropolis active preset was read
        public bool LegacyDiscovery = false;
        public string Source = "";              // description for tooltips/report (no personal data)
        public string SelectedKey = "", SelectedLabel = "";   // v1.4.20: profile/workspace used
        public string PresetRelV1422 = "";                  // v1.4.22: sd-relative preset file of the selected profile/workspace
        public HashSet<ulong> EnabledHashes = new HashSet<ulong>();
        public HashSet<string> DisabledFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> SeenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool IsDisabledInArc(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            if (DisabledFolders.Contains(folder)) return true;
            if (folder.StartsWith(".", StringComparison.Ordinal)) return true;
            // Folder not seen during the last scan (e.g. just re-enabled from ultimate/disabled_mods):
            // with a preset allowlist, it is enabled only if its hash is listed.
            if (HasPreset && !SeenFolders.Contains(folder))
                return !(EnabledHashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder))
                    || EnabledHashes.Contains(ArcPresetReader.Hash40("sd:/ultimate/mods/" + folder + "/"))
                    || EnabledHashes.Contains(ArcPresetReader.Hash40("ultimate/mods/" + folder)));
            return false;
        }
    }

    public static class ArcPresetReader
    {
        public const string ConfigRootRel = "ultimate/arcropolis/config";

        static readonly uint[] CrcTable = BuildTable();
        static uint[] BuildTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        // Smash hash40: CRC-32 (IEEE) in the low 32 bits, string length in the high 8 bits.
        public static ulong Hash40(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            uint crc = 0xFFFFFFFFu;
            foreach (byte x in b) crc = CrcTable[(crc ^ x) & 0xFF] ^ (crc >> 8);
            crc ^= 0xFFFFFFFFu;
            return ((ulong)(b.Length & 0xFF) << 32) | crc;
        }

        static string ReadText(ISwitchFs fs, string rel)
        {
            try
            {
                if (!fs.Exists(rel)) return null;
                var b = fs.ReadBytes(rel, 4 * 1024 * 1024);
                if (b == null) return null;
                return Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
            }
            catch { return null; }
        }

        static List<string> SubDirs(ISwitchFs fs, string rel)
        {
            try { return fs.List(rel).Where(e => e != null && e.IsDir && e.Name != "." && e.Name != "..").Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).ToList(); }
            catch { return new List<string>(); }
        }

        static HashSet<ulong> ParseHashList(string json)
        {
            var set = new HashSet<ulong>();
            if (json == null) return set;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(json, @"\d+"))
            {
                ulong v;
                if (ulong.TryParse(m.Value, out v)) set.Add(v & 0xFFFFFFFFFFul);
            }
            return set;
        }

        // Finds per-user config folders that contain ARCropolis preset/workspace files.
        static List<string> FindUserConfigDirs(ISwitchFs fs)
        {
            var res = new List<string>();
            foreach (var a in SubDirs(fs, ConfigRootRel))
                foreach (var b in SubDirs(fs, ConfigRootRel + "/" + a))
                {
                    string d = ConfigRootRel + "/" + a + "/" + b;
                    try { if (fs.Exists(d + "/presets") || fs.Exists(d + "/workspace_list") || fs.Exists(d + "/workspace")) res.Add(d); } catch { }
                }
            return res;
        }

        // Reads the active preset of one user config folder. Returns null when no preset can be read.
        public static HashSet<ulong> ReadActivePreset(ISwitchFs fs, string dir, out bool legacy)
        {
            legacy = false;
            try { legacy = fs.Exists(dir + "/legacy_discovery"); } catch { }
            string ws = (ReadText(fs, dir + "/workspace") ?? "").Trim().Trim('"');
            string list = ReadText(fs, dir + "/workspace_list");
            string presetName = "presets";
            if (!string.IsNullOrEmpty(list))
            {
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(list, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                    map[m.Groups[1].Value] = m.Groups[2].Value;
                string pn;
                if (ws.Length > 0 && map.TryGetValue(ws, out pn) && pn.Length > 0) presetName = pn;
                else if (map.TryGetValue("Default", out pn) && pn.Length > 0) presetName = pn;
            }
            string body = ReadText(fs, dir + "/" + presetName);
            if (body == null && presetName != "presets") body = ReadText(fs, dir + "/presets");
            if (body == null) return null;
            return ParseHashList(body);
        }

        // ---------------- v1.4.20: ARCropolis profiles + workspaces ----------------
        // ARCropolis keeps a separate config folder per Switch user profile (<uid0>/<uid1>), each with its own
        // workspaces. v1.4.18 unioned the active presets of ALL profiles, so a stale profile in which a mod was
        // still enabled made that mod look enabled even though the active (newest) profile had it disabled.
        // v1.4.20 never unions: it uses ONE profile + workspace, defaulting to the most recently modified profile's
        // active workspace, and lets the user pick another profile/workspace from the Smash Mods toolbar.
        public static string SelectedChoiceKey = null;    // null/"" = automatic (newest profile, its active workspace)
        public static List<ArcWorkspaceChoice> LastChoices = new List<ArcWorkspaceChoice>();
        public static string LastSelectedKey = "";
        public static ISwitchFs LastFs = null;

        // v1.4.22: early pre-scan read results, reused once by the next Read() on the same source.
        static List<ArcWorkspaceChoice> freshChoicesV1422 = null;
        static string freshFsKeyV1422 = null;
        static DateTime freshAtV1422 = DateTime.MinValue;
        public static int ListChoicesCallsV1422 = 0;

        public static void RememberChoicesV1422(ISwitchFs fs, List<ArcWorkspaceChoice> choices)
        {
            if (fs != null) LastFs = fs;
            LastChoices = choices ?? new List<ArcWorkspaceChoice>();
            ArcPresetCacheV1426.StoreChoices(LastChoices);   // v1.4.26
            var pick = PickChoice(LastChoices, SelectedChoiceKey);
            LastSelectedKey = pick != null ? pick.Key : "";
            freshChoicesV1422 = LastChoices;
            freshFsKeyV1422 = fs != null ? fs.Describe() : null;
            freshAtV1422 = DateTime.UtcNow;
        }

        static List<ArcWorkspaceChoice> TakeFreshChoicesV1422(ISwitchFs fs)
        {
            var f = freshChoicesV1422;
            freshChoicesV1422 = null;
            if (f == null || fs == null || freshFsKeyV1422 != fs.Describe()) return null;
            if ((DateTime.UtcNow - freshAtV1422).TotalSeconds > 120) return null;
            return f;
        }

        public static void InvalidateFreshChoicesV1422() { freshChoicesV1422 = null; }

        public static List<ArcWorkspaceChoice> ListChoices(ISwitchFs fs)
        {
            var res = new List<ArcWorkspaceChoice>();
            if (fs == null) return res;
            var profiles = new List<ArcWorkspaceChoice>();   // one marker per profile for ordering
            var dirs = FindUserConfigDirs(fs);
            int pi = 0;
            foreach (var d in dirs)
            {
                pi++;
                DateTime newest = DateTime.MinValue;
                var names = new List<string>();
                try
                {
                    foreach (var e in fs.List(d))
                    {
                        if (e == null || e.IsDir) continue;
                        names.Add(e.Name);
                        if (e.Modified > newest) newest = e.Modified;
                    }
                }
                catch { }
                string ws = (ReadText(fs, d + "/workspace") ?? "").Trim().Trim('"');
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                string list = ReadText(fs, d + "/workspace_list");
                if (!string.IsNullOrEmpty(list))
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(list, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                        map[m.Groups[1].Value] = m.Groups[2].Value;
                if (map.Count == 0) map["Default"] = "presets";
                if (ws.Length == 0) ws = map.ContainsKey("Default") ? "Default" : map.Keys.First();
                if (!map.ContainsKey(ws)) map[ws] = ws == "Default" ? "presets" : ws;
                bool legacy = false;
                try { legacy = fs.Exists(d + "/legacy_discovery"); } catch { }
                string uid = d.Substring(d.LastIndexOf('/') + 1);
                foreach (var kv in map.OrderBy(k => k.Key == ws ? 0 : 1).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    string presetFile = kv.Value.Length > 0 ? kv.Value : "presets";
                    string body = ReadText(fs, d + "/" + presetFile);
                    if (body == null && presetFile != "presets") body = ReadText(fs, d + "/presets");
                    res.Add(new ArcWorkspaceChoice
                    {
                        Dir = d, ProfileIndex = pi, UidTail = uid.Length > 4 ? uid.Substring(uid.Length - 4) : uid,
                        Workspace = kv.Key, PresetFile = presetFile, IsActiveWorkspace = kv.Key == ws,
                        Modified = newest, Legacy = legacy, HasPresetFile = body != null,
                        Hashes = body == null ? new HashSet<ulong>() : ParseHashList(body)
                    });
                }
            }
            // Profile numbering: newest profile first.
            var order = res.GroupBy(c => c.Dir).OrderByDescending(g => g.Max(c => c.Modified)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).ToList();
            foreach (var c in res) c.ProfileRank = order.IndexOf(c.Dir) + 1;
            UserNamesV202.LoadFromV202(fs);   // v2.0.2: optional ultimate/autoupdater/user_names.json
            UserNamesV202.ApplyV202(res);
            return res;
        }

        public static ArcWorkspaceChoice PickChoice(List<ArcWorkspaceChoice> choices, string selectedKey)
        {
            if (choices == null || choices.Count == 0) return null;
            if (!string.IsNullOrEmpty(selectedKey))
            {
                var hit = choices.FirstOrDefault(c => c.Key == selectedKey);
                if (hit != null) return hit;
            }
            var newestDir = choices.OrderByDescending(c => c.Modified).ThenBy(c => c.Dir, StringComparer.Ordinal).First().Dir;
            var inProfile = choices.Where(c => c.Dir == newestDir).ToList();
            return inProfile.FirstOrDefault(c => c.IsActiveWorkspace) ?? inProfile[0];
        }

        // Computes which /ultimate/mods/ folders are disabled by ARCropolis. Falls back to
        // "non-dot folders are enabled" when no preset exists (fresh setups).
        public static ArcEnabledState Read(ISwitchFs fs, IEnumerable<string> modFolders)
        {
            var st = new ArcEnabledState();
            var folders = (modFolders ?? new string[0]).Where(f => !string.IsNullOrEmpty(f)).ToList();
            if (fs != null) LastFs = fs;
            var choices = TakeFreshChoicesV1422(fs) ?? ListChoices(fs);   // v1.4.22: reuse the early pre-scan read
            LastChoices = choices;
            ArcPresetCacheV1426.StoreChoices(choices);   // v1.4.26
            if (choices.Count > 0) ArcProfileChoicesCacheV1422.Save(choices);   // v1.4.22: remember choices for instant startup display
            var pick = PickChoice(choices, SelectedChoiceKey);
            bool anyLegacy = choices.Any(c => c.Legacy), allLegacy = choices.Count > 0 && choices.All(c => c.Legacy);
            st.LegacyDiscovery = anyLegacy && allLegacy && !choices.Any(c => c.HasPresetFile && !c.Legacy);
            if (pick != null && pick.HasPresetFile && !pick.Legacy)
            {
                st.HasPreset = true;
                st.EnabledHashes = new HashSet<ulong>(pick.Hashes);
                LastSelectedKey = pick.Key;
                st.SelectedKey = pick.Key;
                st.SelectedLabel = pick.Label;
                st.PresetRelV1422 = pick.Dir + "/" + pick.PresetFile;   // v1.4.22
                st.Source = "ARCropolis " + pick.Label + (string.IsNullOrEmpty(SelectedChoiceKey) || !choices.Any(c => c.Key == SelectedChoiceKey) ? " (newest profile, active workspace)" : "");
            }
            else { LastSelectedKey = ""; st.Source = st.LegacyDiscovery ? "ARCropolis legacy discovery (leading-dot folders disabled)" : "no ARCropolis preset found"; }

            foreach (var f in folders)
            {
                st.SeenFolders.Add(f);
                bool disabled = f.StartsWith(".", StringComparison.Ordinal);
                if (!disabled && st.HasPreset)
                {
                    bool enabled = st.EnabledHashes.Contains(Hash40("sd:/ultimate/mods/" + f))
                        || st.EnabledHashes.Contains(Hash40("sd:/ultimate/mods/" + f + "/"))
                        || st.EnabledHashes.Contains(Hash40("ultimate/mods/" + f));
                    disabled = !enabled;
                }
                if (disabled) st.DisabledFolders.Add(f);
            }
            return st;
        }
    }

    // v1.4.20: one ARCropolis profile + workspace (preset) that conflicts can be evaluated against.
    public class ArcWorkspaceChoice
    {
        public string Dir = "", UidTail = "", Workspace = "", PresetFile = "";
        public int ProfileIndex, ProfileRank;
        public bool IsActiveWorkspace, Legacy, HasPresetFile;
        public DateTime Modified;
        public HashSet<ulong> Hashes = new HashSet<ulong>();
        public string Key { get { return Dir + "|" + Workspace; } }
        public string Label
        {
            get
            {
                // v2.0.2: real Switch nickname when user_names.json maps this UID, otherwise "User N" (UID folder order).
                string who = !string.IsNullOrEmpty(UserLabelV202) ? UserLabelV202 : "User " + (UserNumberV202 > 0 ? UserNumberV202 : 1);
                return who + " / " + Workspace + (IsActiveWorkspace ? " (active)" : "");
            }
        }
        public string CachedLabelV1422 = null;   // v1.4.22: label restored from the local cache
        public bool FromCacheV1422 = false;
        public int UserNumberV202 = 0;          // v2.0.2: deterministic number by UID folder order
        public string NicknameV202 = "";        // v2.0.2: real Switch nickname from user_names.json ("" if none)
        public string UserLabelV202 = "";       // v2.0.2: nickname, else "User N"
        public bool IsLatestDefaultV1424 = false;   // v1.4.24: newest profile's active workspace shown as the automatic default
        // v1.4.24: label shown in the ARCropolis dropdown (adds "(Latest)" on the automatic newest-profile default).
        public string DisplayLabelV1424
        {
            get
            {
                string b = FromCacheV1422 && !string.IsNullOrEmpty(CachedLabelV1422) ? CachedLabelV1422 : Label;
                return IsLatestDefaultV1424 && b.IndexOf("(Latest)", StringComparison.Ordinal) < 0 ? b + " (Latest)" : b;
            }
        }
        public override string ToString() { return DisplayLabelV1424; }
    }

    public static partial class ModConflictDetector
    {
        public const string ModsRootRel = "ultimate/mods";

        public static readonly ModConflictCache Cache = new ModConflictCache();

        static readonly HashSet<string> IgnoredFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "info.toml",
            "preview.webp",
            "preview.png",
            "preview.jpg",
            "preview.jpeg",
            "readme.txt",
            "readme.md",
            "license",
            "license.txt",
            "license.md",
            ".ds_store",
            "thumbs.db",
            "desktop.ini",
            "config.json",
            "config.ini",   // v2.1.14: PC reslotter leftover; ARCropolis never reads it
            "info.ini",     // v2.1.14: legacy [ModInfo] metadata (predecessor of info.toml)
            "changelog.txt",
            "changelog.md"
        };

        static readonly Brush ConflictBrushVal;
        static readonly Brush CleanBrushVal;
        static readonly Brush MutedBrushVal;

        static ModConflictDetector()
        {
            var b1 = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)); b1.Freeze(); ConflictBrushVal = b1;
            var b2 = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)); b2.Freeze(); CleanBrushVal = b2;
            var b3 = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)); b3.Freeze(); MutedBrushVal = b3;
        }

        public static Brush BrushForLevel(string level)
        {
            if (level == "conflict") return ConflictBrushVal;
            if (level == "none") return CleanBrushVal;
            return MutedBrushVal;
        }

        public static bool IsIgnoredMetadataPath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return true;
            string norm = relPath.Replace('\\', '/').TrimStart('/');
            if (norm.Length == 0) return true;
            if (norm.StartsWith("__macosx/", StringComparison.OrdinalIgnoreCase)) return true;
            int slash = norm.LastIndexOf('/');
            string fileName = slash >= 0 ? norm.Substring(slash + 1) : norm;
            if (fileName.Length == 0) return true;
            if (fileName.StartsWith("._", StringComparison.Ordinal)) return true;
            // v2.1.14: any .ini sitting directly in the mod root (config.ini, info.ini, reslot.ini, ...) is tool/metadata,
            // not a Smash data.arc asset, and ARCropolis ignores it at runtime. .ini files inside asset folders are kept.
            if (slash < 0 && fileName.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) return true;
            return IgnoredFileNames.Contains(fileName);
        }

        public static string NormalizeRelPath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return "";
            return relPath.Replace('\\', '/').Trim('/').ToLowerInvariant();
        }

        public static bool IsArcModRow(ComponentRow row)
        {
            if (row == null) return false;
            if (row.IsCosmeticMod) return true;
            string cat = row.Category ?? "";
            if (cat == "Cosmetic Mod" || cat == "Moveset Mod" || cat == "Stage / Audio Mod") return true;
            string p = (row.SwitchPath ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
            return p.StartsWith("ultimate/mods/") || p.StartsWith("ultimate/disabled_mods/");
        }

        public static string ExtractModFolderName(ComponentRow row)
        {
            if (row == null) return "";
            if (!string.IsNullOrEmpty(row.ModFolder)) return row.ModFolder.Trim().Trim('/', '\\');
            string p = (row.SwitchPath ?? "").Replace('\\', '/').Trim();
            int par = p.IndexOf(" (", StringComparison.Ordinal);
            if (par > 0) p = p.Substring(0, par);
            int comma = p.IndexOf(',');
            if (comma > 0) p = p.Substring(0, comma);
            p = p.Trim().Trim('/');
            string lower = p.ToLowerInvariant();
            if (lower.StartsWith("ultimate/mods/"))
            {
                string rest = p.Substring("ultimate/mods/".Length);
                int sl = rest.IndexOf('/');
                return sl >= 0 ? rest.Substring(0, sl) : rest;
            }
            if (lower.StartsWith("ultimate/disabled_mods/"))
            {
                string rest = p.Substring("ultimate/disabled_mods/".Length);
                int sl = rest.IndexOf('/');
                return sl >= 0 ? rest.Substring(0, sl) : rest;
            }
            return row.Component ?? "";
        }

        // Recursively collects all non-ignored relative file paths inside a mod directory on ISwitchFs.
        public static HashSet<string> ScanSingleMod(ISwitchFs fs, string relModDir, CancellationToken cancel)
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (fs == null || string.IsNullOrEmpty(relModDir)) return files;
            string root = relModDir.Replace('\\', '/').Trim('/');
            WalkFsRecursive(fs, root, "", files, cancel, 0);
            return files;
        }

        static void WalkFsRecursive(ISwitchFs fs, string currentFullRel, string currentSubRel, HashSet<string> output, CancellationToken cancel, int depth)
        {
            if (cancel.IsCancellationRequested || depth > 24) return;
            List<FsEntry> entries;
            try { entries = fs.List(currentFullRel); }
            catch { return; }
            if (entries == null) return;

            foreach (var e in entries)
            {
                if (cancel.IsCancellationRequested) return;
                if (e == null || string.IsNullOrEmpty(e.Name)) continue;
                if (e.Name == "." || e.Name == "..") continue;
                string sub = string.IsNullOrEmpty(currentSubRel) ? e.Name : (currentSubRel + "/" + e.Name);
                string full = currentFullRel + "/" + e.Name;
                if (e.IsDir)
                {
                    if (string.Equals(e.Name, "__MACOSX", StringComparison.OrdinalIgnoreCase)) continue;
                    WalkFsRecursive(fs, full, sub, output, cancel, depth + 1);
                }
                else
                {
                    if (!IsIgnoredMetadataPath(sub))
                        output.Add(NormalizeRelPath(sub));
                }
            }
        }

        // Scans a local staged directory (for Install Mod from Link pre-install conflict check).
        public static HashSet<string> ScanLocalDirectory(string localDir, CancellationToken cancel)
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(localDir) || !Directory.Exists(localDir)) return files;
            string rootFull = Path.GetFullPath(localDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (var file in Directory.GetFiles(localDir, "*", SearchOption.AllDirectories))
            {
                if (cancel.IsCancellationRequested) break;
                string full = Path.GetFullPath(file);
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(rootFull.Length).Replace('\\', '/');
                if (!IsIgnoredMetadataPath(rel))
                    files.Add(NormalizeRelPath(rel));
            }
            return files;
        }

        // Scans all enabled mods in sd:/ultimate/mods/ (using session cache unless forceRescan is true).
        public static ConflictScanResult ScanEnabledMods(
            ISwitchFs fs,
            bool forceRescan,
            Action<ConflictProgress> onProgress,
            CancellationToken cancel)
        {
            var res = new ConflictScanResult();
            if (fs == null) return res;

            string key = "";
            try { key = fs.Describe() ?? ""; } catch { }

            if (!forceRescan && Cache.IsPopulatedFor(key))
            {
                return Cache.ComputedV2123();   // v2.1.23
            }

            List<FsEntry> top;
            try { top = fs.List(ModsRootRel); }
            catch { top = new List<FsEntry>(); }

            var modDirs = top
                .Where(e => e != null && e.IsDir && !string.IsNullOrEmpty(e.Name) && e.Name != "." && e.Name != "..")
                .Select(e => e.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var newIndex = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            int total = modDirs.Count;

            for (int i = 0; i < total; i++)
            {
                if (cancel.IsCancellationRequested)
                {
                    res.Cancelled = true;
                    return res;
                }
                string modName = modDirs[i];
                if (onProgress != null)
                {
                    try { onProgress(new ConflictProgress { ScannedMods = i + 1, TotalMods = total, CurrentMod = modName }); }
                    catch { }
                }

                HashSet<string> cached;
                if (!forceRescan && Cache.IsPopulatedFor(key) && Cache.TryGetModFiles(modName, out cached))
                {
                    newIndex[modName] = cached;
                }
                else
                {
                    var files = ScanSingleMod(fs, ModsRootRel + "/" + modName, cancel);
                    if (cancel.IsCancellationRequested)
                    {
                        res.Cancelled = true;
                        return res;
                    }
                    newIndex[modName] = files;
                }
            }

            Cache.ReplaceAll(key, newIndex);
            Cache.ArcState = ArcPresetReader.Read(fs, newIndex.Keys);   // v1.4.18: ARCropolis enabled/disabled state
            ArcPresetStateV1426.Known = Cache.ArcState != null && (Cache.ArcState.HasPreset || Cache.ArcState.LegacyDiscovery); ArcPresetStateV1426.Pending = false; if (ArcPresetStateV1426.Known) { ArcPresetStateV1426.Unavailable = false; ArcPresetStateV1426.LastKnownKey = Cache.ArcState.SelectedKey ?? ""; }   // v1.4.26
            return ComputeFromIndex(newIndex);
        }

        // Pure in-memory conflict calculation from a mod->files index.
        public static ConflictScanResult ComputeFromIndex(Dictionary<string, HashSet<string>> modFileIndex)
        {
            return ComputeFromIndex(modFileIndex, Cache.ArcState);
        }

        // v1.4.18: active conflicts only compare mods that are enabled in ARCropolis (preset allowlist / leading dot).
        public static ConflictScanResult ComputeFromIndex(Dictionary<string, HashSet<string>> modFileIndex, ArcEnabledState arc)
        {
            var res = new ConflictScanResult();
            if (modFileIndex == null) return res;
            res.ArcState = arc;
            if (arc != null)
            {
                var filtered = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in modFileIndex)
                {
                    if (arc.IsDisabledInArc(kv.Key) || (kv.Key ?? "").StartsWith(".", StringComparison.Ordinal)) { res.ArcDisabledMods.Add(kv.Key); continue; }
                    filtered[kv.Key] = kv.Value;
                }
                modFileIndex = filtered;
            }
            else
            {
                var filtered = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in modFileIndex)
                {
                    if ((kv.Key ?? "").StartsWith(".", StringComparison.Ordinal)) { res.ArcDisabledMods.Add(kv.Key); continue; }
                    filtered[kv.Key] = kv.Value;
                }
                modFileIndex = filtered;
            }

            res.TotalEnabledMods = modFileIndex.Count;
            foreach (var kv in modFileIndex)
                res.ModFileIndex[kv.Key] = new HashSet<string>(kv.Value, StringComparer.OrdinalIgnoreCase);

            var pathToMods = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in modFileIndex.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                string mod = kv.Key;
                foreach (var path in kv.Value)
                {
                    List<string> list;
                    if (!pathToMods.TryGetValue(path, out list))
                    {
                        list = new List<string>();
                        pathToMods[path] = list;
                    }
                    list.Add(mod);
                }
            }

            foreach (var kv in pathToMods.Where(p => p.Value.Count >= 2).OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (kv.Value.Count < 2) continue;
                var mods = kv.Value.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
                res.OverlappingFiles.Add(new FileConflictPair { RelativePath = kv.Key, Mods = mods });

                for (int i = 0; i < mods.Count; i++)
                {
                    string modA = mods[i];
                    ModConflictEntry entry;
                    if (!res.ByMod.TryGetValue(modA, out entry))
                    {
                        entry = new ModConflictEntry { ModFolder = modA, DisplayName = modA };
                        res.ByMod[modA] = entry;
                    }
                    for (int j = 0; j < mods.Count; j++)
                    {
                        if (i == j) continue;
                        string modB = mods[j];
                        List<string> shared;
                        if (!entry.OverlappingFilesByMod.TryGetValue(modB, out shared))
                        {
                            shared = new List<string>();
                            entry.OverlappingFilesByMod[modB] = shared;
                            entry.ConflictingMods.Add(modB);
                        }
                        shared.Add(kv.Key);
                    }
                }
            }

            foreach (var entry in res.ByMod.Values)
            {
                entry.ConflictingMods.Sort(StringComparer.OrdinalIgnoreCase);
                var distinctFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in entry.OverlappingFilesByMod)
                {
                    kv.Value.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (var f in kv.Value) distinctFiles.Add(f);
                }
                entry.TotalOverlappingFiles = distinctFiles.Count;
            }

            return res;
        }

        // Checks an incoming (or about-to-be-enabled) mod's files against all currently enabled mods.
        public static IncomingConflictCheckResult CheckIncomingAgainstEnabled(
            string incomingModName,
            HashSet<string> incomingFiles,
            ISwitchFs fs,
            bool forceRescan,
            Action<ConflictProgress> onProgress,
            CancellationToken cancel)
        {
            var res = new IncomingConflictCheckResult { IncomingModName = incomingModName ?? "" };
            if (incomingFiles == null || incomingFiles.Count == 0 || fs == null) return res;

            var enabledScan = ScanEnabledMods(fs, forceRescan, onProgress, cancel);
            if (enabledScan.Cancelled || cancel.IsCancellationRequested)
            {
                res.Cancelled = true;
                return res;
            }

            var allOverlap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in enabledScan.ModFileIndex.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (string.Equals(kv.Key, incomingModName, StringComparison.OrdinalIgnoreCase)) continue;
                var shared = new List<string>();
                foreach (var f in incomingFiles)
                {
                    if (kv.Value.Contains(f))
                    {
                        shared.Add(f);
                        allOverlap.Add(f);
                    }
                }
                if (shared.Count > 0)
                {
                    shared.Sort(StringComparer.OrdinalIgnoreCase);
                    res.ConflictsByMod[kv.Key] = shared;
                }
            }

            res.AllOverlappingFiles = allOverlap.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            return res;
        }

        // Updates Conflicts column properties on Smash Mods rows in place.
        public static void ApplyToRows(IEnumerable<ComponentRow> rows, ConflictScanResult result)
        {
            ArcPresetToggleV1422.RestoreBeforeConflicts(rows);   // v1.4.22
            if (rows == null) return;
            foreach (var row in rows)
            {
                if (row == null) continue;
                if (!IsArcModRow(row) || DisableToggle.IsDisabledRow(row))
                {
                    row.ConflictCount = 0;
                    row.ConflictLevel = "none";
                    row.ConflictLabel = "None";   // v1.4.17: always show "None" when no conflicts (never "—")
                    row.ConflictTip = DisableToggle.IsDisabledRow(row)
                        ? "Mod is disabled (not active in /ultimate/mods/)."
                        : "Conflict scanning applies to ARCropolis /ultimate/mods/ mods.";
                    continue;
                }

                string folder = ExtractModFolderName(row);
                bool arcDisabled = (result != null && result.ArcState != null && result.ArcState.IsDisabledInArc(folder))
                    || (folder ?? "").StartsWith(".", StringComparison.Ordinal);
                if (arcDisabled)
                {
                    row.ConflictCount = 0;
                    row.ConflictLevel = "none";
                    row.ConflictLabel = "None";
                    row.ConflictTip = "Disabled in ARCropolis — not active in-game, so it is not counted as an active conflict. Re-enabling it still runs the pre-Enable conflict check.";
                    continue;
                }
                ModConflictEntry entry = null;
                if (result != null && result.ByMod != null && !string.IsNullOrEmpty(folder))
                    result.ByMod.TryGetValue(folder, out entry);

                if (entry != null && entry.ConflictingMods.Count > 0)
                {
                    row.ConflictCount = entry.ConflictingMods.Count;
                    row.ConflictLevel = "conflict";
                    row.ConflictLabel = entry.ConflictingMods.Count + (entry.ConflictingMods.Count == 1 ? " conflict" : " conflicts");
                    row.ConflictTip = "Conflicts with: " + string.Join(", ", entry.ConflictingMods.ToArray())
                        + " (" + entry.TotalOverlappingFiles + " overlapping file" + (entry.TotalOverlappingFiles == 1 ? "" : "s") + "). Click to inspect.";
                }
                else
                {
                    row.ConflictCount = 0;
                    row.ConflictLevel = "none";
                    row.ConflictLabel = "None";
                    row.ConflictTip = "No file conflicts with other enabled ARCropolis mods.";
                }
            }
            ArcPresetToggleV1422.ApplyToRows(rows);   // v1.4.22: toggle state follows the selected ARCropolis profile/workspace
        }

        public static void ExportReportToFile(ConflictScanResult result, string filePath, string sourceDescription)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string text = (result ?? new ConflictScanResult()).FormatTextReport(sourceDescription);
            File.WriteAllText(filePath, text, new UTF8Encoding(false));
        }
    }
}
