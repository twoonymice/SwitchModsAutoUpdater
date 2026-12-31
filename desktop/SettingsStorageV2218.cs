// v2.2.18 (Eric): Settings > Updates & Backups > Storage section: usage per category, limits with a one-line
// explainer and the 2.2.13 "?" details style, and a "Clean up now" button.
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class SettingsWindow
    {
        TextBlock storageUsageV2218, storageResultV2218;
        TextBox bkKeepBoxV2218, bkAgeBoxV2218, bkTotalBoxV2218, dlCacheBoxV2218, tempAgeBoxV2218, cacheBoxV2218, logBoxV2218, lowDiskBoxV2218;
        Button cleanNowV2218;

        public Button CleanNowButtonForTestV2218 { get { return cleanNowV2218; } }
        public TextBlock StorageUsageForTestV2218 { get { return storageUsageV2218; } }

        void AddStorageSectionV2218(StackPanel sp)
        {
            var lim = StorageJanitorV2218.Limits();
            sp.Children.Add(H("Storage", 14));
            sp.Children.Add(L("The app automatically cleans its own old files at startup, in the background, and after big operations such as updates, installs and Deep Scans. It only deletes inside its own folders, never your Switch SD card, mods folders, emuMMC or settings."));
            storageUsageV2218 = new TextBlock { Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4), Tag = "SettingsStorageUsageV2218", Text = "Calculating storage usage…" };
            sp.Children.Add(storageUsageV2218);
            RefreshStorageUsageV2218();

            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            cleanNowV2218 = ActionBtn("Clean up now", () => CleanUpNowV2218(), "SettingsCleanUpNowV2218");
            row.Children.Add(cleanNowV2218);
            // v2.2.20: saved scan results live in scan_results and are only removed here, on uninstall, or when a changed mod is rescanned.
            var clearSavedV2220 = ActionBtn("Clear saved scan results", () =>
            {
                try
                {
                    int n = ScanResultCacheV226.StoreCountV2220();
                    ScanResultCacheV226.ClearAll();
                    if (storageResultV2218 != null) storageResultV2218.Text = "Cleared " + n + " saved scan result file" + (n == 1 ? "" : "s") + ". Mods are scanned again the next time you run Quick Scan or Deep Scan.";
                    RefreshStorageUsageV2218();
                }
                catch { }
            }, "SettingsClearSavedResultsV2220");
            clearSavedV2220.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(clearSavedV2220);
            sp.Children.Add(row);
            storageResultV2218 = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), Tag = "SettingsStorageResultV2218" };
            if (StorageJanitorV2218.LastWarning.Length > 0) { storageResultV2218.Text = StorageJanitorV2218.LastWarning; storageResultV2218.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0x92, 0x3C)); }
            sp.Children.Add(storageResultV2218);

            bkKeepBoxV2218 = StorageLimitRowV2218(sp, "Backups kept per mod", lim.BackupKeepPerMod.ToString(),
                "Keeps this many of the newest backups for each mod (default 2). The newest backup of each mod is always kept.",
                "Backups are the copies saved before an update, install or uninstall. Older backups beyond this count are removed, so the backups folder no longer grows with every update.", "KeepPerMod");
            bkAgeBoxV2218 = StorageLimitRowV2218(sp, "Backup max age (days)", lim.BackupMaxAgeDays.ToString(),
                "Backups older than this are removed (default 30 days), except the newest backup of each mod.",
                "Age is counted from when the backup was made. Keeping the newest backup of every mod means you can always roll back the last change to that mod.", "Age");
            bkTotalBoxV2218 = StorageLimitRowV2218(sp, "Backups total size (MB)", lim.BackupTotalMb.ToString(),
                "When all backups together exceed this size, the oldest are removed first (default 2048 MB).",
                "The newest backup of each mod is never removed by this cap, even if those alone are larger than the cap.", "Total");
            dlCacheBoxV2218 = StorageLimitRowV2218(sp, "Re-usable downloads (MB)", lim.DownloadCacheMb.ToString(),
                "Downloaded archives are deleted after a successful install or extract; re-usable downloads are capped at this size (default 500 MB).",
                "When the cap is exceeded, the downloads that were used least recently are removed first.", "Downloads");
            tempAgeBoxV2218 = StorageLimitRowV2218(sp, "Temp folder max age (hours)", lim.TempMaxAgeHours.ToString(),
                "Leftover download and extract folders older than this are removed (default 24 hours).",
                "Only the app's own temporary folders are checked, such as sua_* folders in the Windows temp folder and overlay_install_stage_* folders next to the app.", "Temp");
            cacheBoxV2218 = StorageLimitRowV2218(sp, "Scan and image caches (MB)", lim.CacheTotalMb.ToString(),
                "Scan caches and thumbnail caches together are capped at this size (default 500 MB), least recently used removed first.",
                "Saved scan results are stored separately in the scan_results folder and are never removed by cleanup, the size cap or low-disk mode. The skin index is always kept.", "Caches");
            logBoxV2218 = StorageLimitRowV2218(sp, "Logs total size (MB)", lim.LogTotalMb.ToString(),
                "Logs are rotated and kept to about this total size (default 10 MB).",
                "Old app copies left by self-updates are not limited here: only the previous version is kept.", "Logs");
            lowDiskBoxV2218 = StorageLimitRowV2218(sp, "Low disk warning (GB free)", lim.LowDiskGb.ToString(),
                "If the app's drive has less than this much free space (default 2 GB), cleanup drops to minimum safe levels and optional caching pauses.",
                "Minimum safe levels keep the newest backup of each mod and the skin index. A warning is written to the log and shown here; it never blocks you.", "LowDisk");
        }

        TextBox StorageLimitRowV2218(StackPanel sp, string label, string value, string explainer, string details, string key)
        {
            var box = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };
            var r = new StackPanel { Orientation = Orientation.Horizontal };
            var tb = T(value); tb.Width = 80; tb.Tag = "SettingsStorage" + key + "V2218";
            r.Children.Add(new TextBlock { Text = label, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), MinWidth = 190 });
            r.Children.Add(tb);
            var help = new Button { Content = "?", Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "SettingsStorage" + key + "HelpV2218", ToolTip = "More about this limit" };
            r.Children.Add(help);
            box.Children.Add(r);
            box.Children.Add(new TextBlock { Text = explainer, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var detail = new TextBlock { Text = details, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2), Visibility = Visibility.Collapsed, Tag = "SettingsStorage" + key + "DetailsV2218" };
            help.Click += delegate { detail.Visibility = detail.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; };
            box.Children.Add(detail);
            sp.Children.Add(box);
            return tb;
        }

        void RefreshStorageUsageV2218()
        {
            var target = storageUsageV2218;
            if (target == null) return;
            var t = new Thread(delegate()
            {
                string text;
                try
                {
                    var sb = new System.Text.StringBuilder();
                    long free = StorageJanitorV2218.FreeBytes();
                    foreach (var c in StorageJanitorV2218.Usage())
                        sb.Append(c.Name).Append(": ").Append(StorageJanitorV2218.FormatBytes(c.Bytes)).Append(" (").Append(c.Count).Append(" item").Append(c.Count == 1 ? "" : "s").Append(")\r\n");
                    if (free >= 0) sb.Append("Free on the app drive: ").Append(StorageJanitorV2218.FormatBytes(free));
                    text = sb.ToString().TrimEnd();
                }
                catch (Exception ex) { text = "Storage usage unavailable: " + ex.Message; }
                try { target.Dispatcher.BeginInvoke(new Action(delegate { target.Text = text; })); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void CleanUpNowV2218()
        {
            SaveStorageLimitsV2218();
            if (cleanNowV2218 != null) cleanNowV2218.IsEnabled = false;
            if (storageResultV2218 != null) storageResultV2218.Text = "Cleaning up…";
            var t = new Thread(delegate()
            {
                string msg; bool low = false;
                try { var res = StorageJanitorV2218.Run("clean up now", false); low = res.LowDisk; msg = res.Summary() + (low && StorageJanitorV2218.LastWarning.Length > 0 ? "\r\n" + StorageJanitorV2218.LastWarning : ""); }
                catch (Exception ex) { msg = "Clean up failed: " + ex.Message; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (storageResultV2218 != null)
                        {
                            storageResultV2218.Text = msg;
                            storageResultV2218.Foreground = low ? new SolidColorBrush(Color.FromRgb(0xFB, 0x92, 0x3C)) : Muted;
                        }
                        if (cleanNowV2218 != null) cleanNowV2218.IsEnabled = true;
                        RefreshStorageUsageV2218();
                    }));
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void SaveStorageLimitsV2218()
        {
            if (bkKeepBoxV2218 == null) return;
            var l = StorageJanitorV2218.Limits();
            int v;
            if (int.TryParse(bkKeepBoxV2218.Text.Trim(), out v) && v >= 1) l.BackupKeepPerMod = v;
            if (int.TryParse(bkAgeBoxV2218.Text.Trim(), out v) && v >= 1) l.BackupMaxAgeDays = v;
            if (int.TryParse(bkTotalBoxV2218.Text.Trim(), out v) && v >= 50) l.BackupTotalMb = v;
            if (int.TryParse(dlCacheBoxV2218.Text.Trim(), out v) && v >= 0) l.DownloadCacheMb = v;
            if (int.TryParse(tempAgeBoxV2218.Text.Trim(), out v) && v >= 1) l.TempMaxAgeHours = v;
            if (int.TryParse(cacheBoxV2218.Text.Trim(), out v) && v >= 10) l.CacheTotalMb = v;
            if (int.TryParse(logBoxV2218.Text.Trim(), out v) && v >= 1) l.LogTotalMb = v;
            if (int.TryParse(lowDiskBoxV2218.Text.Trim(), out v) && v >= 0) l.LowDiskGb = v;
            StorageJanitorV2218.SaveLimits(l);
        }
    }
}
