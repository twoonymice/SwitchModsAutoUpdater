// v1.3.1: Automatic backups + restore/rollback, and the Pre-Flight Check used before writing to the Switch.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class BackupSession
    {
        public string Dir = "", Action = "", Target = "";
        public List<string> BackedUp = new List<string>();   // files that existed and were copied
        public List<string> Created = new List<string>();    // files that did not exist before (new files)
        public List<string> Failed = new List<string>();
        // v1.7.27: per-item batch metadata for Revert + retention.
        public List<string> Items = new List<string>();       // "name\tfromVersion\ttoVersion"
        public List<string> ItemFiles = new List<string>();   // "name\trel\tbackup|new"
        public string CurrentItem = "";
    }

    public class BackupInfo
    {
        public string Dir = "", Name = "", Action = "", Target = "", CreatedAt = "";
        public int BackedUp, NewFiles;
        public List<string> Items = new List<string>();       // v1.7.27 manifest item lines
        public List<string> ItemFiles = new List<string>();
        public string Label { get { return CreatedAt + "   " + Action + "   (" + BackedUp + " backed up, " + NewFiles + " new)"; } }
    }

    public static class BackupManager
    {
        [ThreadStatic] static BackupSession current;
        public static string RootOverride = null;   // tests only
        public static bool Disabled = false;        // tests only
        public static BackupSession Current { get { return current; } }

        public static string Root { get {
            if (RootOverride != null) return RootOverride;
            if (EmulatorModeV200.On) return Path.Combine(EmulatorModeV200.StateDir(EmulatorModeV200.Active), "backups");   // v2.0.0
            try { string d = AppSettings.Load().BackupDir; if ((d ?? "").Trim().Length > 0) return d.Trim(); } catch { }
            return Path.Combine(Program.BaseDir, "backups");   // v1.7.27: follows app install location unless overridden
        } }

        static string SafeName(string s)
        {
            s = Regex.Replace(s ?? "", "[^A-Za-z0-9._-]+", "_").Trim('_');
            return s.Length > 40 ? s.Substring(0, 40) : (s.Length == 0 ? "change" : s);
        }

        public static BackupSession Begin(string action)
        {
            if (Disabled) { current = null; return null; }
            try { if (!AppSettings.Load().BackupsEnabled) { current = null; return null; } } catch { }   // v1.7.27
            if (current != null) return current;   // nested call joins the outer session
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            string dir = Path.Combine(Root, stamp + "_" + SafeName(action));
            int n = 2;
            while (Directory.Exists(dir)) dir = Path.Combine(Root, stamp + "_" + SafeName(action) + "_" + (n++));
            Directory.CreateDirectory(dir);
            current = new BackupSession { Dir = dir, Action = action ?? "" };
            return current;
        }

        // Called right before an existing target file is overwritten or deleted.
        public static void BeforeChange(IPushTarget target, string rel)
        {
            var s = current;
            if (s == null || target == null || string.IsNullOrEmpty(rel)) return;
            rel = rel.Replace('\\', '/').TrimStart('/');
            if (s.BackedUp.Contains(rel, StringComparer.OrdinalIgnoreCase) || s.Created.Contains(rel, StringComparer.OrdinalIgnoreCase)) return;
            try
            {
                bool exists = target.Exists(rel) && !target.IsDir(rel);
                if (!exists) { s.Created.Add(rel); if (s.CurrentItem.Length > 0) s.ItemFiles.Add(s.CurrentItem + "\t" + rel + "\tnew"); return; }
                string dest = Path.Combine(s.Dir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (target.Get(rel, dest)) { s.BackedUp.Add(rel); if (s.CurrentItem.Length > 0) s.ItemFiles.Add(s.CurrentItem + "\t" + rel + "\tbackup"); }
                else s.Failed.Add(rel);
            }
            catch { s.Failed.Add(rel); }
        }

        // Writes manifest.txt and closes the session. Returns a short log line ("" if nothing was backed up).
        public static string End()
        {
            var s = current;
            current = null;
            if (s == null) return "";
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Switch Mods Auto-Updater backup");
                sb.AppendLine("created=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("action=" + s.Action);
                sb.AppendLine("target=" + s.Target);
                foreach (var f in s.BackedUp) sb.AppendLine("backup " + f);
                foreach (var f in s.Created) sb.AppendLine("new " + f);
                foreach (var f in s.Failed) sb.AppendLine("failed " + f);
                foreach (var it in s.Items) sb.AppendLine("item " + it);
                foreach (var f in s.ItemFiles) sb.AppendLine("itemfile " + f);
                File.WriteAllText(Path.Combine(s.Dir, "manifest.txt"), sb.ToString(), new UTF8Encoding(false));
                if (s.BackedUp.Count == 0 && s.Created.Count == 0 && s.Failed.Count == 0) { try { Directory.Delete(s.Dir, true); } catch { } return ""; }
            }
            catch { }
            // v1.4.16: auto-backup retention cap (never deletes the backup that was just created).
            string pruneNote = "";
            try
            {
                var st = AppSettings.Load();
                long freedBytes;
                int pruned = PruneByBatchRule(s.Dir, out freedBytes);   // v1.7.27: keep last 3 batches or 50 mods, whichever is longer
                long freed2; pruned += PruneOldBackups(0, st.MaxBackupSizeMb, s.Dir, out freed2); freedBytes += freed2;
                if (pruned > 0)
                    pruneNote = " Pruned " + pruned + " old backup(s) (" + FormatBytes(freedBytes) + " freed).";
            }
            catch { }
            if (s.BackedUp.Count == 0) return pruneNote.Trim();
            return "Backup: " + s.BackedUp.Count + " existing file(s) saved to " + s.Dir + " (restore from Backups…)." + (s.Failed.Count > 0 ? " " + s.Failed.Count + " could not be backed up." : "") + pruneNote;
        }

        // v1.4.16: backup usage & retention cap pruning.
        public static long GetDirectorySizeBytes(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            long total = 0;
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        public static void GetUsage(out int count, out long totalBytes)
        {
            count = 0; totalBytes = 0;
            if (!Directory.Exists(Root)) return;
            foreach (var d in Directory.GetDirectories(Root))
            {
                count++;
                totalBytes += GetDirectorySizeBytes(d);
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
            if (bytes >= 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.1") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0") + " KB";
            return bytes + " B";
        }

        // Prunes the oldest backup snapshot folders when exceeding maxCount (>0) or maxSizeMb (>0).
        // Never deletes keepDir (the backup that was just created).
        public static int PruneOldBackups(int maxCount, int maxSizeMb, string keepDir, out long freedBytes)
        {
            freedBytes = 0;
            if (maxCount <= 0 && maxSizeMb <= 0) return 0;
            if (!Directory.Exists(Root)) return 0;

            string keepFull = string.IsNullOrEmpty(keepDir) ? "" : Path.GetFullPath(keepDir).TrimEnd('\\', '/');
            var entries = new List<KeyValuePair<string, long>>();
            foreach (var d in Directory.GetDirectories(Root))
                entries.Add(new KeyValuePair<string, long>(d, GetDirectorySizeBytes(d)));

            // Sort oldest-first: CreationTimeUtc ascending, then folder name ascending (yyyy-MM-dd_HHmmss_...).
            entries.Sort((a, b) =>
            {
                int cmp = Directory.GetCreationTimeUtc(a.Key).CompareTo(Directory.GetCreationTimeUtc(b.Key));
                if (cmp != 0) return cmp;
                return string.Compare(Path.GetFileName(a.Key), Path.GetFileName(b.Key), StringComparison.OrdinalIgnoreCase);
            });

            long maxBytes = maxSizeMb > 0 ? (long)maxSizeMb * 1024L * 1024L : long.MaxValue;
            long totalBytes = entries.Sum(e => e.Value);
            int pruned = 0;

            while ((maxCount > 0 && entries.Count > maxCount) || (maxSizeMb > 0 && totalBytes > maxBytes))
            {
                int victimIdx = -1;
                for (int i = 0; i < entries.Count; i++)
                {
                    string full = Path.GetFullPath(entries[i].Key).TrimEnd('\\', '/');
                    if (keepFull.Length > 0 && string.Equals(full, keepFull, StringComparison.OrdinalIgnoreCase))
                        continue;
                    victimIdx = i;
                    break;
                }
                if (victimIdx < 0) break;

                var victim = entries[victimIdx];
                entries.RemoveAt(victimIdx);
                try
                {
                    Directory.Delete(victim.Key, true);
                    totalBytes -= victim.Value;
                    freedBytes += victim.Value;
                    pruned++;
                }
                catch { }
            }
            return pruned;
        }

        public static List<BackupInfo> List()
        {
            var res = new List<BackupInfo>();
            if (!Directory.Exists(Root)) return res;
            foreach (var d in Directory.GetDirectories(Root).OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var bi = new BackupInfo { Dir = d, Name = Path.GetFileName(d) };
                string mf = Path.Combine(d, "manifest.txt");
                if (File.Exists(mf))
                {
                    foreach (var line in File.ReadAllLines(mf))
                    {
                        if (line.StartsWith("created=")) bi.CreatedAt = line.Substring(8);
                        else if (line.StartsWith("action=")) bi.Action = line.Substring(7);
                        else if (line.StartsWith("target=")) bi.Target = line.Substring(7);
                        else if (line.StartsWith("backup ")) bi.BackedUp++;
                        else if (line.StartsWith("new ")) bi.NewFiles++;
                        else if (line.StartsWith("item ")) bi.Items.Add(line.Substring(5));
                        else if (line.StartsWith("itemfile ")) bi.ItemFiles.Add(line.Substring(9));
                    }
                }
                if (bi.CreatedAt.Length == 0) bi.CreatedAt = bi.Name;
                res.Add(bi);
            }
            return res;
        }

        public class RestoreResult
        {
            public bool Ok, Refused;
            public string Message = "";
            public int Restored, RemovedNew, Failed;
            public List<string> Log = new List<string>();
        }

        // v1.7.27 retention: keep batch backups covering at least the last 3 batch pushes
        // AND at least 50 updated mods, whichever reaches further back; stop at the end of
        // the batch that crosses 50 (never split a batch). Older batch backups are pruned.
        // Non-batch backups (uninstalls, toggles…) are left to the size cap.
        public static int PruneByBatchRule(string keepDir, out long freedBytes)
        {
            freedBytes = 0;
            var batches = List().Where(b => b.Items.Count > 0).ToList();   // newest first
            int keep = 0, mods = 0;
            while (keep < batches.Count && (keep < 3 || mods < 50)) { mods += batches[keep].Items.Count; keep++; }
            int pruned = 0;
            for (int i = keep; i < batches.Count; i++)
            {
                if (keepDir != null && string.Equals(Path.GetFullPath(batches[i].Dir).TrimEnd('\\','/'), Path.GetFullPath(keepDir).TrimEnd('\\','/'), StringComparison.OrdinalIgnoreCase)) continue;
                long sz = GetDirectorySizeBytes(batches[i].Dir);
                try { Directory.Delete(batches[i].Dir, true); freedBytes += sz; pruned++; } catch { }
            }
            return pruned;
        }

        // Pure retention math for tests: given batch sizes newest-first, how many batches to keep.
        public static int BatchesToKeep(List<int> sizesNewestFirst)
        {
            int keep = 0, mods = 0;
            while (keep < sizesNewestFirst.Count && (keep < 3 || mods < 50)) { mods += sizesNewestFirst[keep]; keep++; }
            return keep;
        }

        // v1.7.27: restore only one item's files from a batch backup.
        public static RestoreResult RestoreItem(string backupDir, string itemName, IPushTarget target, Action<string> progress)
        {
            var res = new RestoreResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "Could not connect to the Switch."; return res; }
            string mf = Path.Combine(backupDir, "manifest.txt");
            if (!File.Exists(mf)) { res.Message = "manifest.txt is missing."; return res; }
            if (PushEngine.HeartbeatState(target) == 1)
            { res.Refused = true; res.Message = "Revert refused: Smash is running. Close Smash and try again."; log(res.Message); return res; }
            var lines = File.ReadAllLines(mf).ToList();
            var mine = lines.Where(l => l.StartsWith("itemfile ")).Select(l => l.Substring(9).Split('\t'))
                .Where(p => p.Length == 3 && p[0].Equals(itemName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mine.Count == 0) { res.Message = "No backed-up files for " + itemName + " in this backup."; return res; }
            var pre = Begin("revert_before_" + itemName);
            if (pre != null) { pre.Target = target.Describe(); pre.CurrentItem = itemName; }
            foreach (var p in mine)
            {
                string rel = p[1]; bool isNew = p[2] == "new";
                if (rel.Contains("..") || OfflineBundle.IsProtected(rel)) continue;
                try
                {
                    BeforeChange(target, rel);
                    if (!isNew)
                    {
                        string src = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(src)) { res.Failed++; log("Missing in backup: " + rel); continue; }
                        int slash = rel.LastIndexOf('/');
                        if (slash > 0) target.MakeDir(rel.Substring(0, slash));
                        target.Put(rel, src);
                        if (target.Size(rel) == new FileInfo(src).Length) { res.Restored++; log("Restored " + rel); }
                        else { res.Failed++; log("Size mismatch: " + rel); }
                    }
                    else if (target.Exists(rel) && !target.IsDir(rel)) { target.DeleteFile(rel); res.RemovedNew++; log("Removed " + rel); }
                }
                catch (Exception ex) { res.Failed++; log("Failed " + rel + ": " + ex.Message); }
            }
            string bm = End(); if (bm.Length > 0) log(bm);
            res.Ok = res.Failed == 0;
            res.Message = "Reverted " + itemName + ": " + res.Restored + " file(s) restored, " + res.RemovedNew + " removed" + (res.Failed > 0 ? ", " + res.Failed + " failed" : "") + ".";
            log(res.Message);
            return res;
        }

        // Restores every backed-up file and removes files that the action had newly created.
        public static RestoreResult Restore(string backupDir, IPushTarget target, Action<string> progress)
        {
            var res = new RestoreResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };
            if (target == null) { res.Message = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card."; return res; }
            string mf = Path.Combine(backupDir, "manifest.txt");
            if (!File.Exists(mf)) { res.Message = "manifest.txt is missing in " + backupDir; return res; }

            log("Checking the Smash heartbeat guard (two reads, 3 s apart)…");
            if (PushEngine.HeartbeatState(target) == 1)
            {
                res.Refused = true;
                res.Message = "Restore refused: Smash is running on the Switch. Close Smash and try again. Nothing was changed.";
                log(res.Message);
                return res;
            }

            // Back up the current state first so a restore can itself be undone.
            var lines = File.ReadAllLines(mf).ToList();
            var pre = Begin("restore_before_" + Path.GetFileName(backupDir));
            if (pre != null) pre.Target = target.Describe();
            foreach (var line in lines)
            {
                string rel = null; bool isNew = false;
                if (line.StartsWith("backup ")) rel = line.Substring(7).Trim();
                else if (line.StartsWith("new ")) { rel = line.Substring(4).Trim(); isNew = true; }
                if (string.IsNullOrEmpty(rel) || rel.Contains("..")) continue;
                if (OfflineBundle.IsProtected(rel)) { log("Skipped protected config: " + rel); continue; }
                try
                {
                    BeforeChange(target, rel);
                    if (!isNew)
                    {
                        string src = Path.Combine(backupDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(src)) { res.Failed++; log("Missing in backup: " + rel); continue; }
                        int slash = rel.LastIndexOf('/');
                        if (slash > 0) target.MakeDir(rel.Substring(0, slash));
                        target.Put(rel, src);
                        if (target.Size(rel) == new FileInfo(src).Length) { res.Restored++; log("Restored " + rel); }
                        else { res.Failed++; log("Size mismatch after restoring " + rel); }
                    }
                    else
                    {
                        if (target.Exists(rel) && !target.IsDir(rel)) { target.DeleteFile(rel); res.RemovedNew++; log("Removed newly added file " + rel); }
                    }
                }
                catch (Exception ex) { res.Failed++; log("Failed " + rel + ": " + ex.Message); }
            }
            string bm = End();
            if (bm.Length > 0) log(bm);
            res.Ok = res.Failed == 0;
            res.Message = "Restore finished: " + res.Restored + " file(s) restored, " + res.RemovedNew + " newly added file(s) removed" + (res.Failed > 0 ? ", " + res.Failed + " failed" : "") + ".";
            log(res.Message);
            return res;
        }
    }

    public class PreflightItem
    {
        public string Name, Detail, Level;   // ok | warn | bad
    }

    public class PreflightReport
    {
        public List<PreflightItem> Items = new List<PreflightItem>();
        public bool Blocked { get { return Items.Any(i => i.Level == "bad"); } }
        public string Text()
        {
            return string.Join("\n", Items.Select(i => (i.Level == "ok" ? "● " : i.Level == "warn" ? "▲ " : "✖ ") + i.Name + ": " + i.Detail).ToArray());
        }
    }

    public static class Preflight
    {
        public const long LowSpaceBytes = 500L * 1024 * 1024;

        // checkHeartbeat=false skips the 3 s heartbeat wait (the engines still run it right before writing).
        public static PreflightReport Run(IPushTarget target, long estimatedBytes, string compatWarning, bool checkHeartbeat)
        {
            var r = new PreflightReport();
            if (target == null)
            {
                r.Items.Add(new PreflightItem { Name = "Target Reachable & Writable", Level = "bad", Detail = "No Switch reachable — connect over Wi-Fi FTP or plug in the SD card." });
            }
            else
            {
                bool ok = false; string detail = target.Describe();
                try
                {
                    var sd = target as SdPushTarget;
                    if (sd != null)
                    {
                        ok = Directory.Exists(sd.LocalRoot);
                        if (ok)
                        {
                            string probe = Path.Combine(sd.LocalRoot, ".sua_write_test_" + Guid.NewGuid().ToString("N"));
                            File.WriteAllText(probe, "x"); File.Delete(probe);
                        }
                    }
                    else { target.List(""); ok = true; }
                }
                catch (Exception ex) { ok = false; detail += " — " + ex.Message; }
                r.Items.Add(new PreflightItem { Name = "Target Reachable & Writable", Level = ok ? "ok" : "bad", Detail = ok ? detail : "Not reachable or not writable: " + detail });

                // Free space (local SD only)
                var sdt = target as SdPushTarget;
                if (sdt != null)
                {
                    try
                    {
                        var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(sdt.LocalRoot)));
                        long free = di.AvailableFreeSpace;
                        bool low = free < LowSpaceBytes || (estimatedBytes > 0 && free < estimatedBytes * 2);
                        r.Items.Add(new PreflightItem { Name = "SD Free Space", Level = low ? "warn" : "ok", Detail = (free / 1048576.0).ToString("N0") + " MB free" + (estimatedBytes > 0 ? ", about " + (estimatedBytes / 1048576.0).ToString("N1") + " MB needed" : "") + (low ? " — low space, free up room before continuing" : "") });
                    }
                    catch { r.Items.Add(new PreflightItem { Name = "SD Free Space", Level = "warn", Detail = "Could not read free space." }); }
                }
                else r.Items.Add(new PreflightItem { Name = "SD Free Space", Level = "ok", Detail = "Not available over " + (target is RemoteUsbPushTargetV210 ? target.Describe() : "Wi-Fi FTP") + " (check free space on the Switch if an upload fails)." });

                if (checkHeartbeat && ok)
                {
                    int hb = PushEngine.HeartbeatState(target);
                    r.Items.Add(new PreflightItem { Name = "Smash Heartbeat Guard", Level = hb == 1 ? "bad" : "ok", Detail = hb == 1 ? "Smash is running — close Smash (Home Menu) before writing." : "Safe — Smash not running." });
                }
                else r.Items.Add(new PreflightItem { Name = "Smash Heartbeat Guard", Level = "ok", Detail = "Checked automatically (3 s) right before anything is written." });
            }
            r.Items.Add(new PreflightItem { Name = "Compatibility / Firmware", Level = string.IsNullOrEmpty(compatWarning) ? "ok" : "warn", Detail = string.IsNullOrEmpty(compatWarning) ? "No known Atmosphère / Hekate / firmware / SSBU mismatch flagged." : compatWarning });
            r.Items.Add(new PreflightItem { Name = "Personal Config Protection", Level = "ok", Detail = "hekate_ipl.ini, ftpsrv config, exosphere.ini and hosts/ are never overwritten or deleted." });
            return r;
        }

        public static StackPanel Render(PreflightReport rep)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "Pre-Flight Check" + (rep.Blocked ? " — blocked" : ""), FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var i in rep.Items)
            {
                var row = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                var dot = new System.Windows.Documents.Run(i.Level == "ok" ? "● " : i.Level == "warn" ? "▲ " : "✖ ")
                { Foreground = i.Level == "ok" ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)) : i.Level == "warn" ? new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D)) : new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)) };
                row.Inlines.Add(dot);
                row.Inlines.Add(new System.Windows.Documents.Run(i.Name + ": ") { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold });
                row.Inlines.Add(new System.Windows.Documents.Run(i.Detail) { Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xE0)) });
                sp.Children.Add(row);
            }
            return sp;
        }
    }

    public class BackupsDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        readonly Func<ISwitchFs> openTarget;
        readonly Action<string> log;
        readonly Action onDone;
        ListBox list;
        TextBlock status;

        public BackupsDialog(Window owner, Func<ISwitchFs> openTarget, Action<string> log, Action onDone)
        {
            this.openTarget = openTarget; this.log = log; this.onDone = onDone;
            Title = "Backups"; Width = 720; Height = 520; Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = "Automatic Backups", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Fg });
            head.Children.Add(new TextBlock { Text = "Before updates, uninstalls, cosmetic mod replacements and Starter Essentials installs change files on the Switch, the existing files are saved here. Select a snapshot and restore it to roll back. Folder: " + BackupManager.Root, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var bottom = new StackPanel();
            status = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
            bottom.Children.Add(status);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(Btn("Open Backups Folder", false, (s, e) => { try { Directory.CreateDirectory(BackupManager.Root); Process.Start("explorer.exe", "\"" + BackupManager.Root + "\""); } catch { } }));
            row.Children.Add(Btn("Restore Selected Backup to Switch", true, (s, e) => RestoreSelected()));
            var close = Btn("Close", false, (s, e) => Close()); close.IsCancel = true; row.Children.Add(close);
            bottom.Children.Add(row);
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);

            list = new ListBox { Background = Panel, Foreground = Fg, BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas") };
            foreach (var bi in BackupManager.List()) list.Items.Add(new ListBoxItem { Content = bi.Label + (bi.Target.Length > 0 ? "   → " + bi.Target : ""), Tag = bi, Foreground = Fg });
            if (list.Items.Count == 0) status.Text = "No backups yet.";
            root.Children.Add(list);
            Content = root;
        }

        Button Btn(string t, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = t, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h; return b;
        }

        void RestoreSelected()
        {
            var li = list.SelectedItem as ListBoxItem;
            if (li == null) { status.Text = "Select a backup first."; return; }
            var bi = (BackupInfo)li.Tag;
            if (MessageBox.Show(this, "Restore backup \"" + bi.Name + "\" to the Switch?\n\n" + bi.BackedUp + " file(s) will be put back and " + bi.NewFiles + " file(s) that this action newly added will be removed. The current files are backed up first, and the Smash heartbeat guard runs before anything changes.", "Restore Backup", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!MainWriteNotifierV1435.TryBegin(Owner, "Restoring backup")) { status.Text = "⚠ Another SD write is already running. Wait for it to finish."; return; }   // v1.7.37 gate
            status.Text = "Restoring…";
            var t = new Thread(() =>
            {
                ISwitchFs fs = null; try { fs = openTarget(); } catch { }
                var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                BackupManager.RestoreResult res;
                try { res = BackupManager.Restore(bi.Dir, target, m => { if (log != null) log(m); }); }
                catch (Exception ex) { res = new BackupManager.RestoreResult { Ok = false, Message = "Restore failed: " + ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() => { MainWriteNotifierV1435.End(Owner); status.Text = res.Message; if (res.Ok && onDone != null) onDone(); }));
            });
            t.IsBackground = true; t.Start();
        }
    }
}
