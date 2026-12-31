// v2.2.18 (Eric): automatic storage retention so the app folder stays lean.
// One central janitor: backups, downloaded archives, temp/extract folders, scan + image caches,
// old self-update exe copies and logs. Only deletes inside app-owned folders; never touches the
// Switch SD card, mods folders, emuMMC, custom_sources.json, ui_prefs.json or user settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    public sealed class StorageLimitsV2218
    {
        public int BackupKeepPerMod = 2;
        public int BackupMaxAgeDays = 30;
        public int BackupTotalMb = 2048;
        public int DownloadCacheMb = 500;
        public int TempMaxAgeHours = 24;
        public int CacheTotalMb = 500;
        public int LogTotalMb = 10;
        public int LowDiskGb = 2;
    }

    public sealed class StorageCategoryUsageV2218
    {
        public string Name = "";
        public long Bytes;
        public int Count;
        public string Where = "";
    }

    public sealed class StorageCleanupResultV2218
    {
        public int Deleted;
        public long FreedBytes;
        public bool LowDisk;
        public long FreeBytes = -1;
        public string Summary()
        {
            return (LowDisk ? "Low disk space: aggressive cleanup. " : "") + "Removed " + Deleted + " item" + (Deleted == 1 ? "" : "s")
                + " (" + StorageJanitorV2218.FormatBytes(FreedBytes) + " freed)" + (FreeBytes >= 0 ? "; " + StorageJanitorV2218.FormatBytes(FreeBytes) + " free on the app drive" : "") + ".";
        }
    }

    public static class StorageJanitorV2218
    {
        // ---- test hooks ----
        public static string BaseDirOverrideForTest = null;
        public static string TempDirOverrideForTest = null;
        public static string LocalAppDataOverrideForTest = null;
        public static string BackupRootOverrideForTest = null;
        public static long FreeBytesOverrideForTest = -1;
        public static DateTime NowOverrideForTest = DateTime.MinValue;
        public static bool NoPrefsForTest = false;

        static readonly object runGate = new object();
        static int running;
        static DateTime lastBigOpUtc = DateTime.MinValue;
        public static volatile bool LowDiskActive = false;
        public static string LastWarning = "";
        public static event Action<string> Warning;

        static DateTime Now { get { return NowOverrideForTest != DateTime.MinValue ? NowOverrideForTest : DateTime.UtcNow; } }
        public static string BaseDir { get { try { return Path.GetFullPath(BaseDirOverrideForTest ?? Program.BaseDir ?? "."); } catch { return BaseDirOverrideForTest ?? "."; } } }
        static string TempDir { get { try { return Path.GetFullPath(TempDirOverrideForTest ?? Path.GetTempPath()); } catch { return Path.GetTempPath(); } } }
        static string LocalAppData
        {
            get
            {
                if (LocalAppDataOverrideForTest != null) return LocalAppDataOverrideForTest;
                try { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater"); } catch { return ""; }
            }
        }

        // ---------------- limits (stored as numbers in ui_prefs.json; that file is never deleted) ----------------
        static readonly Dictionary<string, double> memPrefs = new Dictionary<string, double>();
        static double ReadPref(string key, double def)
        {
            if (NoPrefsForTest) { double v; return memPrefs.TryGetValue(key, out v) ? v : def; }
            try { return UiPrefsV166.ReadNumberV2217(key, def); } catch { return def; }
        }
        static void WritePref(string key, double value)
        {
            if (NoPrefsForTest) { memPrefs[key] = value; return; }
            try { UiPrefsV166.WriteNumberV2217(key, value); } catch { }
        }
        static int Clamp(double v, int min, int max) { if (double.IsNaN(v)) return min; int i = (int)Math.Round(v); return Math.Max(min, Math.Min(max, i)); }

        public static StorageLimitsV2218 Limits()
        {
            var l = new StorageLimitsV2218();
            l.BackupKeepPerMod = Clamp(ReadPref("storage_backup_keep_per_mod", 2), 1, 50);
            l.BackupMaxAgeDays = Clamp(ReadPref("storage_backup_max_age_days", 30), 1, 3650);
            l.BackupTotalMb = Clamp(ReadPref("storage_backup_total_mb", 2048), 50, 1024 * 1024);
            l.DownloadCacheMb = Clamp(ReadPref("storage_download_cache_mb", 500), 0, 102400);
            l.TempMaxAgeHours = Clamp(ReadPref("storage_temp_max_age_hours", 24), 1, 24 * 365);
            l.CacheTotalMb = Clamp(ReadPref("storage_cache_total_mb", 500), 10, 102400);
            l.LogTotalMb = Clamp(ReadPref("storage_log_total_mb", 10), 1, 10240);
            l.LowDiskGb = Clamp(ReadPref("storage_low_disk_gb", 2), 0, 1024);
            return l;
        }

        public static void SaveLimits(StorageLimitsV2218 l)
        {
            if (l == null) return;
            WritePref("storage_backup_keep_per_mod", l.BackupKeepPerMod);
            WritePref("storage_backup_max_age_days", l.BackupMaxAgeDays);
            WritePref("storage_backup_total_mb", l.BackupTotalMb);
            WritePref("storage_download_cache_mb", l.DownloadCacheMb);
            WritePref("storage_temp_max_age_hours", l.TempMaxAgeHours);
            WritePref("storage_cache_total_mb", l.CacheTotalMb);
            WritePref("storage_log_total_mb", l.LogTotalMb);
            WritePref("storage_low_disk_gb", l.LowDiskGb);
        }

        // Optional disk caches are skipped while the app drive is low on space.
        public static bool SkipOptionalCaching
        {
            get
            {
                try
                {
                    long free = FreeBytes();
                    if (free < 0) return false;
                    bool low = free < (long)Limits().LowDiskGb * 1024L * 1024L * 1024L;
                    LowDiskActive = low;
                    return low;
                }
                catch { return false; }
            }
        }

        public static long FreeBytes()
        {
            if (FreeBytesOverrideForTest >= 0) return FreeBytesOverrideForTest;
            try { var di = new DriveInfo(Path.GetPathRoot(BaseDir)); return di.AvailableFreeSpace; } catch { return -1; }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
            if (bytes >= 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0") + " KB";
            return bytes + " B";
        }

        // ---------------- safety ----------------
        static readonly string[] ProtectedNames = {
            "custom_sources.json", "ui_prefs.json", "settings.json", "updater_config.json", "sources_catalog.json", "gamebanana_mods.json",
            "installed_versions.json", "ftpsrv_config.ini", "state.json", "switch_profiles.json", "profiles.json", "emulator_mode.json",
            "SwitchModsAutoUpdater.exe", "switch_updater.ps1", "uninstalled_mods"
        };

        static string Norm(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\', '/'); } catch { return (p ?? "").TrimEnd('\\', '/'); }
        }
        static bool IsUnder(string path, string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            string p = Norm(path), r = Norm(root);
            return p.Length > r.Length && p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        static bool LooksLikeSwitchStorage(string full)
        {
            string f = full.Replace('/', '\\');
            if (f.IndexOf("emuMMC", StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf("\\atmosphere", StringComparison.OrdinalIgnoreCase) >= 0
                || f.IndexOf("\\ultimate\\mods", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            try
            {
                string root = Path.GetPathRoot(full);
                if (!string.IsNullOrEmpty(root) && (Directory.Exists(Path.Combine(root, "atmosphere")) || Directory.Exists(Path.Combine(root, "emuMMC")) || Directory.Exists(Path.Combine(root, "Nintendo")))) return true;
            }
            catch { }
            return false;
        }

        static readonly Regex SnapshotName = new Regex(@"^\d{4}-\d{2}-\d{2}_\d{6}_", RegexOptions.CultureInvariant);
        static bool IsSnapshotDir(string d)
        {
            try { return SnapshotName.IsMatch(Path.GetFileName(d)) && File.Exists(Path.Combine(d, "manifest.txt")); } catch { return false; }
        }

        // Backup roots: default backups folder, emulator-state backups, and a user-chosen backup folder only when it is
        // clearly the app's own (only app snapshots inside) and not on a removable drive or Switch storage.
        public static List<string> BackupRoots()
        {
            var roots = new List<string>();
            if (BackupRootOverrideForTest != null) { roots.Add(BackupRootOverrideForTest); return roots; }
            roots.Add(Path.Combine(BaseDir, "backups"));
            try
            {
                string es = Path.Combine(BaseDir, "emulator_state");
                if (Directory.Exists(es)) foreach (var d in Directory.GetDirectories(es)) roots.Add(Path.Combine(d, "backups"));
            }
            catch { }
            try
            {
                string custom = "";
                try { custom = (AppSettings.Load().BackupDir ?? "").Trim(); } catch { }
                if (custom.Length > 0 && Directory.Exists(custom) && !roots.Any(r => string.Equals(Norm(r), Norm(custom), StringComparison.OrdinalIgnoreCase)) && IsSafeCustomBackupRoot(custom))
                    roots.Add(custom);
            }
            catch { }
            return roots;
        }

        public static bool IsSafeCustomBackupRoot(string dir)
        {
            try
            {
                string full = Norm(dir);
                if (LooksLikeSwitchStorage(full)) return false;
                string root = Path.GetPathRoot(full);
                if (string.Equals(full, Norm(root), StringComparison.OrdinalIgnoreCase)) return false;
                try { var di = new DriveInfo(root); if (di.DriveType == DriveType.Removable) return false; } catch { }
                bool any = false;
                foreach (var d in Directory.GetDirectories(full))
                {
                    string n = Path.GetFileName(d);
                    if (n.Equals("uninstalled_mods", StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsSnapshotDir(d)) { any = true; continue; }
                    return false;
                }
                if (Directory.GetFiles(full).Length > 0) return false;
                return any;
            }
            catch { return false; }
        }

        // Every deletion goes through here.
        public static bool CanDelete(string path, List<string> allowedRoots)
        {
            try
            {
                string full = Norm(path);
                if (full.IndexOf("emuMMC", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                string name = Path.GetFileName(full);
                foreach (var p in ProtectedNames) if (name.Equals(p, StringComparison.OrdinalIgnoreCase)) return false;
                if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return false;
                foreach (var r in allowedRoots) if (IsUnder(full, r)) return true;
                return false;
            }
            catch { return false; }
        }

        public static long SizeOf(string path)
        {
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                if (!Directory.Exists(path)) return 0;
                long t = 0;
                foreach (var f in Directory.GetFiles(path, "*", SearchOption.AllDirectories)) { try { t += new FileInfo(f).Length; } catch { } }
                return t;
            }
            catch { return 0; }
        }

        static bool DeleteItem(string path, List<string> allowedRoots, StorageCleanupResultV2218 res, string category)
        {
            if (!CanDelete(path, allowedRoots)) { Log("SKIP protected " + path); return false; }
            long size = SizeOf(path);
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
                else return false;
                res.Deleted++; res.FreedBytes += size;
                Log("deleted [" + category + "] " + path + " (" + size + " bytes)");
                return true;
            }
            catch (Exception ex) { Log("failed [" + category + "] " + path + ": " + ex.GetType().Name); return false; }
        }

        static void Log(string line)
        {
            try
            {
                string p = Path.Combine(BaseDir, "storage_janitor.log");
                File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + line + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        static DateTime StampOf(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return File.GetLastWriteTimeUtc(path);
                // Folder stamps change when entries are added or removed, so use the newest file inside when there is one.
                DateTime newest = DateTime.MinValue;
                foreach (var f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { DateTime ft = File.GetLastWriteTimeUtc(f); if (ft > newest) newest = ft; } catch { }
                }
                return newest != DateTime.MinValue ? newest : Directory.GetLastWriteTimeUtc(path);
            }
            catch { return DateTime.MinValue; }
        }

        static DateTime LruOf(FileInfo f) { return f.LastAccessTimeUtc > f.LastWriteTimeUtc ? f.LastAccessTimeUtc : f.LastWriteTimeUtc; }

        // ---------------- backups ----------------
        public sealed class BackupSnapV2218
        {
            public string Dir = "";
            public DateTime CreatedUtc;
            public long Size;
            public List<string> Mods = new List<string>();
        }

        static readonly string[] ActionPrefixes = {
            "update_mod_", "uninstall_", "install_link_", "install_", "update_", "revert_before_", "profile_", "arc_preset_"
        };

        public static List<string> ModsOfSnapshot(string dir)
        {
            var mods = new List<string>();
            Action<string> add = delegate(string m)
            {
                m = (m ?? "").Trim().ToLowerInvariant();
                if (m.Length > 0 && !mods.Contains(m)) mods.Add(m);
            };
            try
            {
                string mf = Path.Combine(dir, "manifest.txt");
                if (File.Exists(mf))
                {
                    foreach (var line in File.ReadAllLines(mf))
                    {
                        if (line.StartsWith("item ")) add(line.Substring(5).Split('\t')[0]);
                        else if (line.StartsWith("itemfile ")) { var p = line.Substring(9).Split('\t'); if (p.Length > 0) add(p[0]); }
                        else if (line.StartsWith("backup ") || line.StartsWith("new "))
                        {
                            string rel = line.Substring(line.IndexOf(' ') + 1).Replace('\\', '/');
                            var seg = rel.Split('/');
                            for (int i = 0; i + 1 < seg.Length; i++)
                            {
                                string s = seg[i].ToLowerInvariant();
                                if (s == "mods" || s == "plugins") { add(seg[i + 1]); break; }
                                if ((s == "contents" || s == "titles") && i + 1 < seg.Length) { add(seg[i + 1]); break; }
                            }
                        }
                    }
                }
            }
            catch { }
            if (mods.Count == 0)
            {
                string n = Path.GetFileName(dir.TrimEnd('\\', '/'));
                var m = SnapshotName.Match(n);
                string action = m.Success ? n.Substring(m.Length) : n;
                string mod = "";
                foreach (var pre in ActionPrefixes)
                    if (action.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) { mod = action.Substring(pre.Length); break; }
                if (mod.Length == 0) mod = "action:" + action;
                add(mod);
            }
            return mods;
        }

        static DateTime CreatedOfSnapshot(string dir)
        {
            var m = Regex.Match(Path.GetFileName(dir.TrimEnd('\\', '/')), @"^(\d{4}-\d{2}-\d{2})_(\d{6})");
            DateTime t;
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value + "_" + m.Groups[2].Value, "yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeLocal, out t)) return t.ToUniversalTime();
            try { return Directory.GetCreationTimeUtc(dir); } catch { return DateTime.MinValue; }
        }

        // Pure retention decision (tested): returns snapshot dirs to delete.
        // The newest snapshot of each mod is ALWAYS kept. Other snapshots are kept only while they are among the
        // keepPerMod newest for at least one of their mods and not older than maxAgeDays. Then the total cap removes
        // oldest first, never a newest-per-mod snapshot.
        public static List<string> PlanBackupRetention(List<BackupSnapV2218> snaps, int keepPerMod, int maxAgeDays, long totalCapBytes, DateTime nowUtc)
        {
            var del = new List<string>();
            if (snaps == null || snaps.Count == 0) return del;
            keepPerMod = Math.Max(1, keepPerMod);
            var ordered = snaps.OrderByDescending(s => s.CreatedUtc).ThenByDescending(s => Path.GetFileName(s.Dir), StringComparer.OrdinalIgnoreCase).ToList();
            var newest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var withinKeep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var byMod = new Dictionary<string, List<BackupSnapV2218>>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in ordered)
            {
                var ms = s.Mods != null && s.Mods.Count > 0 ? s.Mods : new List<string> { "dir:" + s.Dir };
                foreach (var m in ms)
                {
                    List<BackupSnapV2218> l;
                    if (!byMod.TryGetValue(m, out l)) { l = new List<BackupSnapV2218>(); byMod[m] = l; }
                    l.Add(s);
                }
            }
            foreach (var kv in byMod)
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    if (i == 0) newest.Add(kv.Value[i].Dir);
                    if (i < keepPerMod) withinKeep.Add(kv.Value[i].Dir);
                }
            var kept = new List<BackupSnapV2218>();
            foreach (var s in ordered)
            {
                bool tooOld = maxAgeDays > 0 && (nowUtc - s.CreatedUtc).TotalDays > maxAgeDays;
                if (!newest.Contains(s.Dir) && (!withinKeep.Contains(s.Dir) || tooOld)) del.Add(s.Dir);
                else kept.Add(s);
            }
            if (totalCapBytes > 0)
            {
                long total = kept.Sum(s => s.Size);
                for (int i = kept.Count - 1; i >= 0 && total > totalCapBytes; i--)
                {
                    if (newest.Contains(kept[i].Dir)) continue;
                    del.Add(kept[i].Dir);
                    total -= kept[i].Size;
                }
            }
            return del;
        }

        static void CleanBackups(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            foreach (var root in BackupRoots())
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    if (!IsUnder(root, BaseDir) && LooksLikeSwitchStorage(Norm(root))) { Log("SKIP backup root on Switch storage " + root); continue; }
                    var snaps = new List<BackupSnapV2218>();
                    foreach (var d in Directory.GetDirectories(root))
                    {
                        if (!IsSnapshotDir(d)) continue;   // uninstalled_mods and anything else is left alone
                        snaps.Add(new BackupSnapV2218 { Dir = d, CreatedUtc = CreatedOfSnapshot(d), Size = SizeOf(d), Mods = ModsOfSnapshot(d) });
                    }
                    int keep = aggressive ? 1 : lim.BackupKeepPerMod;
                    int age = aggressive ? Math.Min(7, lim.BackupMaxAgeDays) : lim.BackupMaxAgeDays;
                    long cap = (aggressive ? Math.Min(512, lim.BackupTotalMb) : lim.BackupTotalMb) * 1024L * 1024L;
                    var allowed = new List<string> { root };
                    foreach (var d in PlanBackupRetention(snaps, keep, age, cap, Now)) DeleteItem(d, allowed, res, "backups");
                }
                catch (Exception ex) { Log("backup cleanup error: " + ex.GetType().Name); }
            }
        }

        // ---------------- temp / downloads ----------------
        static readonly string[] TempPrefixes = {
            "sua_", "smau_fw_", "swau_sync_", "switch_updater_drop_", "switch_install_status_", "SwitchModsAutoUpdater_", "SwitchAutoUpdater_", "daybreak_only_"
        };
        static readonly string[] ArchiveExt = { ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".xz", ".bz2" };

        static bool IsAppTempName(string name)
        {
            if (name.Equals("SwitchModsAutoUpdater", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var p in TempPrefixes) if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static List<string> AppTempItems()
        {
            var list = new List<string>();
            try
            {
                string t = TempDir;
                if (!Directory.Exists(t)) return list;
                foreach (var d in Directory.GetDirectories(t))
                {
                    string n = Path.GetFileName(d);
                    if (!IsAppTempName(n)) continue;
                    if (n.Equals("SwitchModsAutoUpdater", StringComparison.OrdinalIgnoreCase))
                    {
                        // Only the link_install_* staging folders inside it.
                        foreach (var s in Directory.GetDirectories(d, "link_install_*")) list.Add(s);
                        continue;
                    }
                    if (n.Equals("SwitchModsAutoUpdater_Album", StringComparison.OrdinalIgnoreCase)) continue;   // album preview cache: handled as image cache
                    list.Add(d);
                }
                foreach (var f in Directory.GetFiles(t)) if (IsAppTempName(Path.GetFileName(f))) list.Add(f);
            }
            catch { }
            return list;
        }

        static List<string> StageDirs()
        {
            var list = new List<string>();
            try { if (Directory.Exists(BaseDir)) foreach (var d in Directory.GetDirectories(BaseDir, "overlay_install_stage_*")) list.Add(d); } catch { }
            return list;
        }

        static bool IsArchive(string f)
        {
            string e = Path.GetExtension(f).ToLowerInvariant();
            return ArchiveExt.Contains(e);
        }

        static void CleanTemp(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            double hours = aggressive ? 1 : lim.TempMaxAgeHours;
            var allowed = new List<string> { TempDir, BaseDir };
            foreach (var p in AppTempItems().Concat(StageDirs()).ToList())
            {
                try { if ((Now - StampOf(p)).TotalHours > hours) DeleteItem(p, allowed, res, "temp"); }
                catch { }
            }
        }

        // Downloaded archives: install/extract code deletes its own downloads on completion; leftovers are caught by temp cleanup.
        // Re-usable downloads in download_cache (if present) are capped with least-recently-used eviction.
        static string DownloadCacheDir { get { return Path.Combine(BaseDir, "download_cache"); } }
        static void CleanDownloads(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            try
            {
                string dc = DownloadCacheDir;
                if (!Directory.Exists(dc)) return;
                long cap = (aggressive ? 0 : lim.DownloadCacheMb) * 1024L * 1024L;
                var files = Directory.GetFiles(dc, "*", SearchOption.AllDirectories).Select(f => new FileInfo(f)).OrderBy(f => LruOf(f)).ToList();
                long total = files.Sum(f => f.Length);
                var allowed = new List<string> { dc };
                foreach (var f in files)
                {
                    if (total <= cap) break;
                    long len = f.Length;
                    if (DeleteItem(f.FullName, allowed, res, "downloads")) total -= len;
                }
            }
            catch { }
        }

        // ---------------- scan + image caches ----------------
        static List<string> CacheRoots()
        {
            var l = new List<string>();
            l.Add(Path.Combine(BaseDir, "scan_cache_v226"));
            l.Add(Path.Combine(BaseDir, "thumb_cache"));
            string la = LocalAppData;
            if (!string.IsNullOrEmpty(la))
            {
                l.Add(Path.Combine(la, "thumb_cache"));
                l.Add(Path.Combine(la, "fighter_renders"));
            }
            try { l.Add(Path.Combine(TempDir, "SwitchModsAutoUpdater_Album", "cache")); } catch { }
            return l;
        }
        static string SkinIndexDir { get { return Path.Combine(BaseDir, "scan_cache_v226", "skinindex_v228"); } }

        static void CleanCaches(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            var roots = CacheRoots();
            string scan = roots[0];
            try
            {
                if (Directory.Exists(scan))
                    foreach (var f in Directory.GetFiles(scan, "*", SearchOption.AllDirectories))
                    {
                        if (IsUnder(f, SkinIndexDir)) continue;
                        // v2.2.19: saved per-mod scan results (scan_cache_v226\*.json) no longer expire by age; only the size cap trims them.
                        try
                        {
                            bool perModResultV2219 = string.Equals(Path.GetDirectoryName(f), scan.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                                && f.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                            if (!perModResultV2219 && (Now - File.GetLastWriteTimeUtc(f)).TotalDays > ScanResultCacheV226.TtlDays) DeleteItem(f, roots, res, "scan cache (expired)");
                        } catch { }
                    }
            }
            catch { }
            try
            {
                long cap = (aggressive ? Math.Min(100, lim.CacheTotalMb) : lim.CacheTotalMb) * 1024L * 1024L;
                var files = new List<FileInfo>();
                long skin = Directory.Exists(SkinIndexDir) ? SizeOf(SkinIndexDir) : 0;
                foreach (var r in roots)
                {
                    if (!Directory.Exists(r)) continue;
                    foreach (var f in Directory.GetFiles(r, "*", SearchOption.AllDirectories))
                    {
                        if (IsUnder(f, SkinIndexDir)) continue;
                        try { files.Add(new FileInfo(f)); } catch { }
                    }
                }
                long total = skin + files.Sum(f => f.Length);
                foreach (var f in files.OrderBy(f => LruOf(f)).ToList())
                {
                    if (total <= cap) break;
                    long len = f.Length;
                    if (DeleteItem(f.FullName, roots, res, "cache")) total -= len;
                }
            }
            catch { }
        }

        // ---------------- old self-update exe copies ----------------
        // Old copies seen on disk: SwitchModsAutoUpdater.exe.old, SwitchModsAutoUpdater.old.v1312.exe,
        // SwitchModsAutoUpdater.pre-v135-running.exe, SwitchModsAutoUpdater_1.6.0.0_running.exe.
        static bool IsOldExeCopy(string n)
        {
            if (n.Equals("SwitchModsAutoUpdater.exe", StringComparison.OrdinalIgnoreCase)) return false;
            if (!n.StartsWith("SwitchModsAutoUpdater", StringComparison.OrdinalIgnoreCase)) return false;
            if (n.EndsWith(".exe.old", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".exe.bak", StringComparison.OrdinalIgnoreCase)) return true;
            if (!n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            if (Regex.IsMatch(n, @"[_-]running\.exe$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(n, @"\.old\.", RegexOptions.IgnoreCase)) return true;
            return false;
        }

        static List<string> OldExeCopies()
        {
            var olds = new List<string>();
            try { if (Directory.Exists(BaseDir)) foreach (var f in Directory.GetFiles(BaseDir)) if (IsOldExeCopy(Path.GetFileName(f))) olds.Add(f); } catch { }
            return olds;
        }

        static void CleanOldExe(StorageCleanupResultV2218 res)
        {
            try
            {
                var ordered = OldExeCopies().OrderByDescending(f => File.GetLastWriteTimeUtc(f)).ToList();
                var allowed = new List<string> { BaseDir };
                for (int i = 1; i < ordered.Count; i++) DeleteItem(ordered[i], allowed, res, "old exe");
            }
            catch { }
        }


        // ---------------- backup_before_* folders (config/app backups made before version or file changes) ----------------
        // Kind = the name without its trailing version/date, e.g. backup_before_v1410 -> "backup_before_v",
        // backup_before_fw_20261219 -> "backup_before_fw". Keeps the latest 2 per kind; older than 30 days age out,
        // but the newest of each kind is always kept.
        static string BeforeKind(string name)
        {
            string k = Regex.Replace(name, @"[_\-]?v?\d[\d\.\-]*$", "", RegexOptions.IgnoreCase);
            return k.Length == 0 ? name : k.ToLowerInvariant();
        }

        static List<string> BeforeDirs()
        {
            var l = new List<string>();
            try { if (Directory.Exists(BaseDir)) foreach (var d in Directory.GetDirectories(BaseDir, "backup_before_*")) l.Add(d); } catch { }
            return l;
        }

        static void CleanBackupBefore(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            try
            {
                int keep = aggressive ? 1 : lim.BackupKeepPerMod;
                int age = aggressive ? Math.Min(7, lim.BackupMaxAgeDays) : lim.BackupMaxAgeDays;
                var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in BeforeDirs())
                {
                    string k = BeforeKind(Path.GetFileName(d));
                    List<string> g;
                    if (!groups.TryGetValue(k, out g)) { g = new List<string>(); groups[k] = g; }
                    g.Add(d);
                }
                var allowed = new List<string> { BaseDir };
                foreach (var kv in groups)
                {
                    var ordered = kv.Value.OrderByDescending(d => Directory.GetLastWriteTimeUtc(d)).ThenByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();
                    for (int i = 1; i < ordered.Count; i++)   // i == 0: newest of this kind, always kept
                    {
                        bool tooOld = (Now - Directory.GetLastWriteTimeUtc(ordered[i])).TotalDays > age;
                        if (i >= keep || tooOld) DeleteItem(ordered[i], allowed, res, "backup_before");
                    }
                }
            }
            catch { }
        }

        // ---------------- staging folders next to the app (_staging_*) ----------------
        static List<string> StagingDirs()
        {
            var l = new List<string>();
            try { if (Directory.Exists(BaseDir)) foreach (var d in Directory.GetDirectories(BaseDir, "_staging_*")) l.Add(d); } catch { }
            return l;
        }

        static void CleanStaging(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            double hours = aggressive ? 1 : lim.TempMaxAgeHours;
            var allowed = new List<string> { BaseDir };
            foreach (var d in StagingDirs())
            {
                try { if ((Now - StampOf(d)).TotalHours > hours) DeleteItem(d, allowed, res, "staging"); } catch { }
            }
        }

        // ---------------- old share zips ----------------
        static List<string> OldShareZips()
        {
            var l = new List<string>();
            try { if (Directory.Exists(BaseDir)) foreach (var f in Directory.GetFiles(BaseDir, "SwitchModsAutoUpdater-share*.zip")) l.Add(f); } catch { }
            return l;
        }

        static void CleanShareZips(StorageCleanupResultV2218 res)
        {
            // Share zips are only needed while an update is being installed; leftovers older than a day are removed.
            var allowed = new List<string> { BaseDir };
            foreach (var f in OldShareZips())
            {
                try { if ((Now - File.GetLastWriteTimeUtc(f)).TotalHours > 24) DeleteItem(f, allowed, res, "old share zip"); } catch { }
            }
        }

        // ---------------- emulator_state sync_backups and shader_backups ----------------
        static List<string> EmulatorBackupRoots()
        {
            var l = new List<string>();
            try
            {
                string es = Path.Combine(BaseDir, "emulator_state");
                if (Directory.Exists(es))
                    foreach (var t in Directory.GetDirectories(es))
                        foreach (var sub in new[] { "sync_backups", "shader_backups" })
                        {
                            string d = Path.Combine(t, sub);
                            if (Directory.Exists(d)) l.Add(d);
                        }
            }
            catch { }
            return l;
        }

        static void CleanEmulatorBackups(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            int keep = aggressive ? 1 : lim.BackupKeepPerMod;
            int age = aggressive ? Math.Min(7, lim.BackupMaxAgeDays) : lim.BackupMaxAgeDays;
            foreach (var root in EmulatorBackupRoots())
            {
                try
                {
                    var ordered = Directory.GetDirectories(root).OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();
                    var allowed = new List<string> { root };
                    for (int i = 1; i < ordered.Count; i++)   // newest always kept
                    {
                        bool tooOld = (Now - Directory.GetLastWriteTimeUtc(ordered[i])).TotalDays > age;
                        if (i >= keep || tooOld) DeleteItem(ordered[i], allowed, res, "emulator backups");
                    }
                }
                catch { }
            }
        }

        // ---------------- logs ----------------
        static readonly string[] LogBases = { "desktop_app.log", "desktop_app_error.log", "storage_janitor.log" };

        static List<string> LogFiles()
        {
            var l = new List<string>();
            try
            {
                foreach (var n in LogBases)
                {
                    string p = Path.Combine(BaseDir, n);
                    if (File.Exists(p)) l.Add(p);
                    for (int i = 1; i <= 5; i++) if (File.Exists(p + "." + i)) l.Add(p + "." + i);
                }
                string ld = Path.Combine(BaseDir, "logs");
                if (Directory.Exists(ld)) foreach (var f in Directory.GetFiles(ld, "*.log*")) l.Add(f);
            }
            catch { }
            return l;
        }

        static void CleanLogs(StorageLimitsV2218 lim, bool aggressive, StorageCleanupResultV2218 res)
        {
            try
            {
                long cap = (aggressive ? Math.Min(2, lim.LogTotalMb) : lim.LogTotalMb) * 1024L * 1024L;
                var allowed = new List<string> { BaseDir };
                foreach (var n in LogBases)
                {
                    string p = Path.Combine(BaseDir, n);
                    try
                    {
                        if (!File.Exists(p) || new FileInfo(p).Length <= cap / 4) continue;
                        string r1 = p + ".1";
                        if (File.Exists(r1)) DeleteItem(r1, allowed, res, "logs");
                        File.Move(p, r1);
                        Log("rotated " + p);
                    }
                    catch { }
                }
                var files = LogFiles().Select(f => new FileInfo(f)).ToList();
                long total = files.Sum(f => f.Length);
                foreach (var f in files.Where(f => Regex.IsMatch(f.Name, @"\.\d+$")).OrderBy(f => f.LastWriteTimeUtc).ToList())
                {
                    if (total <= cap) break;
                    long len = f.Length;
                    if (DeleteItem(f.FullName, allowed, res, "logs")) total -= len;
                }
                foreach (var f in files.Where(f => !Regex.IsMatch(f.Name, @"\.\d+$") && File.Exists(f.FullName)).OrderByDescending(f => f.Length).ToList())
                {
                    if (total <= cap) break;
                    try
                    {
                        long len = new FileInfo(f.FullName).Length;
                        long keepTail = Math.Max(64 * 1024, cap / 4);
                        if (len <= keepTail) continue;
                        byte[] all = File.ReadAllBytes(f.FullName);
                        int k = (int)Math.Min(keepTail, all.Length);
                        byte[] tail = new byte[k];
                        Array.Copy(all, all.Length - k, tail, 0, k);
                        File.WriteAllBytes(f.FullName, tail);
                        total -= len - k; res.FreedBytes += len - k;
                        Log("trimmed [logs] " + f.FullName + " (" + (len - k) + " bytes)");
                    }
                    catch { }
                }
            }
            catch { }
        }

        // ---------------- entry points ----------------
        public static StorageCleanupResultV2218 Run(string reason, bool startup)
        {
            var res = new StorageCleanupResultV2218();
            lock (runGate)
            {
                var lim = Limits();
                long free = FreeBytes();
                res.FreeBytes = free;
                bool low = free >= 0 && free < (long)lim.LowDiskGb * 1024L * 1024L * 1024L;
                res.LowDisk = low;
                LowDiskActive = low;
                Log("run (" + (reason ?? "") + (startup ? ", startup" : "") + ") free=" + free + (low ? " LOW DISK" : ""));
                CleanBackups(lim, low, res);
                CleanTemp(lim, low, res);
                CleanDownloads(lim, low, res);
                CleanCaches(lim, low, res);
                CleanBackupBefore(lim, low, res);
                CleanStaging(lim, low, res);
                CleanShareZips(res);
                CleanEmulatorBackups(lim, low, res);
                CleanOldExe(res);
                CleanLogs(lim, low, res);
                if (low)
                {
                    long freeAfter = FreeBytes();
                    string w = "Low disk space: only " + FormatBytes(freeAfter >= 0 ? freeAfter : free) + " free on the app drive (under " + lim.LowDiskGb
                        + " GB). Old backups, temp files and caches were cleaned to minimum safe levels, and optional caching is paused. Free up more space if this continues.";
                    LastWarning = w;
                    try { var h = Warning; if (h != null) h(w); } catch { }
                }
                else LastWarning = "";
            }
            return res;
        }

        public static void RunInBackground(string reason, bool startup)
        {
            if (Interlocked.CompareExchange(ref running, 1, 0) != 0) return;
            try
            {
                LowPriorityWorkerV189.Start("SuaStorageJanitorV2218", delegate
                {
                    try { Run(reason, startup); } catch { }
                    finally { Interlocked.Exchange(ref running, 0); }
                });
            }
            catch { Interlocked.Exchange(ref running, 0); }
        }

        // After big operations (backups, installs, pushes, Deep Scans), at most once a minute.
        public static void AfterBigOperation(string reason)
        {
            try
            {
                if (Program.SelfTestRunV1422 && BaseDirOverrideForTest == null) return;
                if ((DateTime.UtcNow - lastBigOpUtc).TotalSeconds < 60) return;
                lastBigOpUtc = DateTime.UtcNow;
                RunInBackground(reason, false);
            }
            catch { }
        }

        public static void StartAtStartup()
        {
            try { if (Program.SelfTestRunV1422) return; RunInBackground("startup", true); } catch { }
        }

        // ---------------- usage ----------------
        static void AddUsage(List<StorageCategoryUsageV2218> list, string name, IEnumerable<string> paths, string where)
        {
            var c = new StorageCategoryUsageV2218 { Name = name, Where = where };
            foreach (var p in paths)
            {
                try
                {
                    if (Directory.Exists(p)) { c.Bytes += SizeOf(p); c.Count++; }
                    else if (File.Exists(p)) { c.Bytes += new FileInfo(p).Length; c.Count++; }
                }
                catch { }
            }
            list.Add(c);
        }

        public static List<StorageCategoryUsageV2218> Usage()
        {
            var list = new List<StorageCategoryUsageV2218>();
            var snaps = new List<string>();
            var roots = BackupRoots();
            foreach (var r in roots)
                try { if (Directory.Exists(r)) foreach (var d in Directory.GetDirectories(r)) if (IsSnapshotDir(d)) snaps.Add(d); } catch { }
            AddUsage(list, "Backups", snaps, string.Join("; ", roots.ToArray()));
            var dl = new List<string>();
            var tmp = AppTempItems();
            if (Directory.Exists(DownloadCacheDir)) dl.Add(DownloadCacheDir);
            var tempOnly = new List<string>();
            foreach (var t in tmp)
            {
                try
                {
                    if (File.Exists(t) && IsArchive(t)) { dl.Add(t); continue; }
                    if (Directory.Exists(t)) foreach (var f in Directory.GetFiles(t, "*", SearchOption.AllDirectories)) if (IsArchive(f)) dl.Add(f);
                }
                catch { }
                tempOnly.Add(t);
            }
            AddUsage(list, "Downloaded archives", dl, "download_cache and leftover archives in temp folders");
            AddUsage(list, "Temp / extract folders", tempOnly.Concat(StageDirs()), TempDir);
            AddUsage(list, "Scan and image caches", CacheRoots(), "scan_cache_v226, thumb_cache, fighter_renders, album preview cache");
            try
            {
                string sr = ScanResultCacheV226.StoreDirV2220;   // v2.2.20: durable, shown for information only
                AddUsage(list, "Saved scan results (kept, never cleaned)", Directory.Exists(sr) ? Directory.GetFiles(sr, "*.json").ToList() : new List<string>(), sr);
            }
            catch { }
            AddUsage(list, "Backups made before changes (backup_before_*)", BeforeDirs(), BaseDir);
            var emu = new List<string>();
            foreach (var r in EmulatorBackupRoots()) try { emu.AddRange(Directory.GetDirectories(r)); } catch { }
            AddUsage(list, "Emulator sync and shader backups", emu, Path.Combine(BaseDir, "emulator_state"));
            AddUsage(list, "Staging folders", StagingDirs(), BaseDir);
            AddUsage(list, "Old share zips", OldShareZips(), BaseDir);
            AddUsage(list, "Old app copies", OldExeCopies(), BaseDir);
            AddUsage(list, "Logs", LogFiles(), BaseDir);
            return list;
        }
    }
}
