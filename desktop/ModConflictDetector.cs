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

    public class ModConflictCache
    {
        readonly object sync = new object();
        string sourceKey = "";
        Dictionary<string, HashSet<string>> index = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        bool populated = false;

        public void Clear()
        {
            lock (sync)
            {
                sourceKey = "";
                index.Clear();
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
                sourceKey = key ?? "";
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
                index.Remove(folderName);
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
                index[folderName] = set;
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

    public static class ModConflictDetector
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
                var snap = Cache.Snapshot();
                return ComputeFromIndex(snap);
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
            return ComputeFromIndex(newIndex);
        }

        // Pure in-memory conflict calculation from a mod->files index.
        public static ConflictScanResult ComputeFromIndex(Dictionary<string, HashSet<string>> modFileIndex)
        {
            var res = new ConflictScanResult();
            if (modFileIndex == null) return res;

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

            foreach (var kv in pathToMods.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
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
