// v1.6.0 Tools menu UI dialogs for all 10 new utilities.
// Organized into two compact submenus inside "Tools ▾" so the menu never overflows 1366x768.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        internal void AddV160ToolsMenu(ContextMenu cm)
        {
            bool hasSd = ToolSdRootV1514().Length > 0;
            cm.Items.Add(new Separator());
            var smashSub = new MenuItem { Header = "Smash & Mod Tools", Tag = "ToolsSubSmashV166" };
            Action<MenuItem, string, Action, bool> addSub = (parent, label, act, enabled) =>
            {
                var mi = new MenuItem { Header = label, IsEnabled = enabled };
                mi.Click += (s, e) => act();
                parent.Items.Add(mi);
            };
            addSub(smashSub, "Fighter Slots (c00–c07+)…", () => ShowToolWindowV1514(BuildFighterSlotsDialogV1514()), hasSd);
            addSub(smashSub, "Smash Stage Mod Manager…", () => ShowToolWindowV1514(BuildStageManagerDialogV160()), hasSd);   // v1.7.1: grouped right below Fighter Slots
            addSub(smashSub, "Sounds Mod Manager (.nus3audio)…", () => ShowToolWindowV1514(BuildMusicDialogV1514()), hasSd);
            addSub(smashSub, "Wi-Fi Safe Mode…", () => ShowToolWindowV1514(BuildWifiSafeDialogV1514()), hasSd);
            addSub(smashSub, "Export / Import Loadout…", () => ShowToolWindowV1514(BuildLoadoutDialogV1514()), hasSd);
            smashSub.Items.Add(new Separator());
            addSub(smashSub, "Mod-Crash Bisect Wizard…", () => ShowToolWindowV1514(BuildBisectDialogV160()), hasSd);
            addSub(smashSub, "ARCropolis & Plugin Config Editor…", () => ShowToolWindowV1514(BuildArcConfigDialogV160()), hasSd);
            cm.Items.Add(smashSub);

            var sdSub = new MenuItem { Header = "Saves & Backup Tools", Tag = "ToolsSubSdV166" };
            addSub(sdSub, "JKSV & Checkpoint Save-Backup Sync…", () => ShowToolWindowV1514(BuildSaveSyncDialogV160()), hasSd);
            addSub(sdSub, "Hekate NAND Backup Archiver…", () => ShowToolWindowV1514(BuildNandArchiverDialogV160()), hasSd);
            addSub(sdSub, "Boot Logo Converter & Home Menu Theme Guard…", () => ShowToolWindowV1514(BuildBootLogoThemeDialogV160()), true);
            cm.Items.Add(sdSub);

            var sysSub = new MenuItem { Header = "Power-User & Diagnostics", Tag = "ToolsSubDiagV166" };
            addSub(sysSub, "Copy Privacy-Redacted Support Report…", () => ShowToolWindowV1514(BuildSupportReportDialogV160()), true);
            addSub(sysSub, "Multi-Switch Profiles & TO Loadout Sync…", () => ShowToolWindowV1514(BuildProfilesDialogV160()), true);
            addSub(sysSub, "emuMMC exosphere.ini & DNS MITM Auditor…", () => ShowToolWindowV1514(BuildEmummcAuditDialogV160()), hasSd);
            cm.Items.Add(sysSub);
        }

        // ---------- 1. Mod-Crash Bisect Wizard ----------
        public Window BuildBisectDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Mod-Crash Bisect Wizard", 760, 520, out body);
            var intro = ToolTextV1514("Binary-search enabled Smash mods to pinpoint a single crashing mod in ~7 steps. Session state is saved automatically so you can reboot your Switch between steps.", 12.5, Muted);
            DockPanel.SetDock(intro, Dock.Top); body.Children.Add(intro);

            var status = ToolTextV1514("", 13, new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)));
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);

            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);

            var list = ToolListV1514(); body.Children.Add(list);

            Action refresh = () =>
            {
                list.Items.Clear();
                var s = ModBisectV160.Load();
                if (s == null)
                {
                    status.Text = "No active bisect session. Connect your SD card and click 'Start Bisect'.";
                    return;
                }
                if (s.Active)
                {
                    status.Text = "Step " + s.Step + " — " + s.Suspects.Count + " suspect(s) remaining (~" + ModBisectV160.EstimatedRemainingSteps(s.Suspects.Count) + " steps left). Boot Smash, then click Yes or No.";
                    list.Items.Add("=== Currently ENABLED test half (" + s.ActiveTestHalf.Count + ") ===");
                    foreach (var m in s.ActiveTestHalf) list.Items.Add("  [ON]  " + m);
                    list.Items.Add("=== Temporarily DISABLED (" + s.DisabledHalf.Count + ") ===");
                    foreach (var m in s.DisabledHalf) list.Items.Add("  [OFF] " + m);
                }
                else
                {
                    status.Text = s.Culprit.Length > 0
                        ? "Finished! Broken mod isolated: " + s.Culprit + " (left disabled; healthy mods restored)."
                        : "Session finished.";
                    list.Items.Add("Culprit: " + (s.Culprit.Length > 0 ? s.Culprit : "(none)"));
                }
            };

            btns.Children.Add(ToolBtnV1514("Start Bisect", () =>
            {
                string root = ToolRootOrWarnV1514(status);
                if (root.Length == 0) return;
                string msg;
                string msg0 = "";
                SdWriteGuardV162("Mod-Crash Bisect", () => { ModBisectV160.Start(root, out msg0); });
                msg = msg0;
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Yes — Smash Still Crashed", () =>
            {
                var s = ModBisectV160.Load();
                SdWriteGuardV162("Mod-Crash Bisect", () => { status.Text = ModBisectV160.RecordResult(s, true); });
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("No — Smash Worked Fine", () =>
            {
                var s = ModBisectV160.Load();
                SdWriteGuardV162("Mod-Crash Bisect", () => { status.Text = ModBisectV160.RecordResult(s, false); });
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Cancel & Restore All Mods", () =>
            {
                var s = ModBisectV160.Load();
                SdWriteGuardV162("Mod-Crash Bisect restore", () => { status.Text = ModBisectV160.CancelAndRestoreAll(s); });
                refresh();
            }));
            LoadAfterRenderV162(win, status, "Loading…", () => { refresh(); win.Tag = "ToolLoadV162:ready"; });
            return win;
        }

        // ---------- 2. Guided SD-to-SD Card Migration Assistant ----------
        public Window BuildSdMigrationDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Guided SD-to-SD Card Migration Assistant", 780, 540, out body);
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var srcBox = new TextBox { Text = ToolSdRootV1514(), Margin = new Thickness(4) };
            var dstBox = new TextBox { Margin = new Thickness(4) };
            var srcLabel = ToolTextV1514("Source SD:"); Grid.SetRow(srcLabel, 0); Grid.SetColumn(srcLabel, 0);
            Grid.SetRow(srcBox, 0); Grid.SetColumn(srcBox, 1);
            var srcBrowse = ToolBtnV1514("Browse…", () =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { Description = "Select source Switch SD card" })
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) srcBox.Text = fbd.SelectedPath;
            });
            Grid.SetRow(srcBrowse, 0); Grid.SetColumn(srcBrowse, 2);

            var dstLabel = ToolTextV1514("Target SD:"); Grid.SetRow(dstLabel, 1); Grid.SetColumn(dstLabel, 0);
            Grid.SetRow(dstBox, 1); Grid.SetColumn(dstBox, 1);
            var dstBrowse = ToolBtnV1514("Browse…", () =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { Description = "Select new target microSD card" })
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) dstBox.Text = fbd.SelectedPath;
            });
            Grid.SetRow(dstBrowse, 1); Grid.SetColumn(dstBrowse, 2);

            grid.Children.Add(srcLabel); grid.Children.Add(srcBox); grid.Children.Add(srcBrowse);
            grid.Children.Add(dstLabel); grid.Children.Add(dstBox); grid.Children.Add(dstBrowse);
            DockPanel.SetDock(grid, Dock.Top); body.Children.Add(grid);

            var status = ToolTextV1514("Pick source and target SD cards, then run Preflight Check. Source card is NEVER modified.", 12.5, Muted);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);

            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);

            var list = ToolListV1514(); body.Children.Add(list);

            btns.Children.Add(ToolBtnV1514("Preflight Check", () =>
            {
                list.Items.Clear();
                var pf = SdMigrationV160.Preflight(srcBox.Text.Trim(), dstBox.Text.Trim());
                list.Items.Add("Target Filesystem: " + (pf.TargetFormat.Length > 0 ? pf.TargetFormat : "(unknown)") + (pf.IsFat32 ? " [OK]" : ""));
                if (pf.FormatWarning.Length > 0) list.Items.Add(pf.FormatWarning);
                list.Items.Add("Folders found: " + (pf.FoldersFound.Count > 0 ? string.Join(", ", pf.FoldersFound.ToArray()) : "(none)"));
                list.Items.Add("Root boot files: " + (pf.RootFilesFound.Count > 0 ? string.Join(", ", pf.RootFilesFound.ToArray()) : "(none)"));
                list.Items.Add("Files to copy: " + pf.FileCount + " (" + StorageReportV1514.Fmt(pf.RequiredBytes) + ")");
                list.Items.Add("Target free space: " + StorageReportV1514.Fmt(pf.TargetFreeBytes));
                foreach (var iss in pf.Issues) list.Items.Add("ISSUE: " + iss);
                status.Text = pf.CanProceed ? "Preflight passed. Ready to migrate." : "Resolve preflight issues before migrating.";
            }));

            btns.Children.Add(ToolBtnV1514("Start Migration", () =>
            {
                string s = srcBox.Text.Trim(), d = dstBox.Text.Trim();
                if (!ConfirmV1514(win, "Copy all Switch CFW, Nintendo, and Smash folders from\n" + s + "\nto\n" + d + "?\n\nSource card will NOT be modified.")) return;
                status.Text = "Migrating files…";
                BeginSdWriteOperationV162("SD-to-SD migration");
                Task.Factory.StartNew(() =>
                {
                  try {
                    var res = SdMigrationV160.Migrate(s, d, (done, total, rel) =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => { status.Text = "Copying " + done + " / " + total + ": " + rel; }));
                    }, null);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        status.Text = res.Summary;
                        list.Items.Add(res.Summary);
                    }));
                  } finally { Dispatcher.BeginInvoke(new Action(() => EndSdWriteOperationV162())); }
                });
            }));
            return win;
        }

        // ---------- 3. Smash Stage Mod Manager ----------
        public Window BuildStageManagerDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Smash Stage Mod Manager", 880, 560, out body);
            var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var filter = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 4), ToolTip = "Filter by stage name, internal folder, or mod" };
            var legalOnly = new CheckBox { Content = "Tournament Legal only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 4) };
            var confOnly = new CheckBox { Content = "Conflicts only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            var filterLabelV2110 = ToolTextV1514("Filter:"); filterLabelV2110.Margin = new Thickness(0, 2, 10, 2);   // v2.1.10 (Eric): clear gap between "Filter:" and the filter box
            top.Children.Add(filterLabelV2110); top.Children.Add(filter); top.Children.Add(legalOnly); top.Children.Add(confOnly);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            string root = ToolRootOrWarnV1514(status);
            var shown = new List<StageModEntryV160>();
            List<StageModEntryV160> preStageV162 = null;
            var stageUrlsV190 = StageSourceUrlsV190();
            int stageGenV190 = 0;
            win.Closed += (s, e) => stageGenV190++;
            Action<List<StageModEntryV160>> renderStages = all =>
            {
                int genV190 = ++stageGenV190;
                list.Items.Clear(); shown.Clear();
                if (root.Length == 0) return;
                string f = (filter.Text ?? "").Trim();
                foreach (var it in all)
                {
                    if (legalOnly.IsChecked == true && !it.TournamentLegal) continue;
                    if (confOnly.IsChecked == true && !it.InConflict) continue;
                    if (f.Length > 0 && it.Display().IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    shown.Add(it);
                    // v1.6.1: stage mod thumbnail (shared resolver, no SD file locks) next to the row text.
                    var rowPanel = new DockPanel { Tag = "StageModRowV161" };
                    // v1.9.0: this stage slot's own picture, decoded in the background.
                    string urlV190;
                    stageUrlsV190.TryGetValue(it.ModName ?? "", out urlV190);
                    var thumb = StageThumbnailsV190.MakeBox(it.ModPath, it.ModName, it.StageFolder, urlV190 ?? "", () => genV190 == stageGenV190);
                    StageFullViewV171.AttachStageFullView(thumb, win, it.Display(), it.ModPath, it.ModName, it.StageFolder);   // v1.7.1: expanded view loads highest-res local image + GameBanana fallback
                    if (!it.Enabled) thumb.Opacity = 0.55;
                    DockPanel.SetDock(thumb, Dock.Left); rowPanel.Children.Add(thumb);
                    var txt = ToolTextV1514(it.Display(), 12.5, it.Enabled ? Brushes.White : Brushes.Gray);
                    txt.VerticalAlignment = VerticalAlignment.Center;
                    rowPanel.Children.Add(txt);
                    list.Items.Add(new ListBoxItem { Content = rowPanel, Tag = it, Foreground = Brushes.White });
                }
                int confCount = all.Count(x => x.InConflict);
                status.Text = shown.Count + " stage mod(s) shown" + (confCount > 0 ? " (" + confCount + " colliding entries)" : " (no collisions)") + ".";
            };

            ToolRevampHostV216 revampStageV216 = null;
            Action refresh = () =>
            {
                if (root.Length == 0) return;
                var pre = preStageV162; preStageV162 = null;
                renderStages(pre ?? StageModManagerV160.Scan(root));
                if (revampStageV216 != null) revampStageV216.AfterRefresh();   // v2.1.6
            };
            ComboBox arcStageComboV166;
            top.Children.Insert(0, BuildArcWorkspaceBarV166(win, root, key => { preStageV162 = null; refresh(); }, out arcStageComboV166));
            filter.TextChanged += (s, e) => refresh();
            legalOnly.Click += (s, e) => refresh();
            confOnly.Click += (s, e) => refresh();

            btns.Children.Add(ToolBtnV1514("Toggle Enable / Disable", () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= shown.Count) return;
                var it = shown[list.SelectedIndex];
                SdWriteGuardV162("Toggling stage mod", () => { status.Text = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, it.ModPath, it.ModName, it.Enabled, null); });
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Swap Stage Folder…", () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= shown.Count) return;
                var it = shown[list.SelectedIndex];
                string target = PromptTextV1514(win, "Move '" + it.StageFolder + "' (" + it.StageDisplayName + ") to internal stage folder name (e.g. animal_village, battlefield_s, poke_stadium2, trail_castle):", it.StageFolder);
                if (string.IsNullOrEmpty(target)) return;
                SdWriteGuardV162("Swapping stage folder", () => { status.Text = StageModManagerV160.SwapStageFolder(it.ModPath, it.StageFolder, target.Trim()); });
                refresh();
            }));
            Action startStageLoadV162 = () =>
            {
                status.Text = "Loading…";
                RunToolWorkAsyncV162(win, () => StageModManagerV160.Scan(root), all => { preStageV162 = all; refresh(); win.Tag = "ToolLoadV162:ready"; },
                    ex => { status.Text = "Could not load stage mods: " + ex.Message; win.Tag = "ToolLoadV162:ready"; });
            };
            StageRefreshForTestV190 = refresh;
            btns.Children.Add(ToolBtnV1514("Refresh", () => { StageThumbnailsV190.ClearCache(); StageFullViewV171.ClearLocalCacheV190(); if (root.Length > 0) startStageLoadV162(); }));
            // v1.6.2: open instantly; load stage mods on a background thread after the window is rendered.
            // v2.1.6 (Eric): Stage Mod Manager revamp - Gallery / Details, state filter, cards with Enabled / Disabled pills, details pane, context menu.
            Func<ListBoxItem, StageModEntryV160> stageOfV216 = li => li == null ? null : li.Tag as StageModEntryV160;
            revampStageV216 = new ToolRevampHostV216(false, win, body, list, status, () => refresh(),
                () =>
                {
                    var it = stageOfV216(list.SelectedItem as ListBoxItem);
                    if (it == null) { status.Text = "Select a stage mod first."; return; }
                    SdWriteGuardV162("Toggling stage mod", () => { status.Text = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, it.ModPath, it.ModName, it.Enabled, null); });
                    refresh();
                },
                () =>
                {
                    var li = list.SelectedItem as ListBoxItem;
                    var it = stageOfV216(li);
                    if (it == null) { status.Text = "Select a stage mod first."; return; }
                    Border tb = null;
                    var row = li.Content as DockPanel;
                    if (row != null) tb = row.Children.OfType<Border>().FirstOrDefault(x => Convert.ToString(x.Tag).StartsWith("StageModThumbV161"));
                    if (tb == null) tb = new Border();
                    StageFullViewV171.OpenStageFullView(tb, win, it.Display(), it.ModPath, it.ModName, it.StageFolder, ModThumbnailsV161.ExtractImageSource(tb));
                },
                li =>
                {
                    var it = stageOfV216(li);
                    if (it == null) return "";
                    string sd = Path.Combine(it.ModPath, "stage", it.StageFolder);
                    return Directory.Exists(sd) ? sd : it.ModPath;
                },
                li =>
                {
                    var it = stageOfV216(li);
                    if (it == null) return null;
                    string url;
                    stageUrlsV190.TryGetValue(it.ModName ?? "", out url);
                    var b = StageThumbnailsV190.MakeBox(it.ModPath, it.ModName, it.StageFolder, url ?? "", null);
                    if (!it.Enabled) b.Opacity = 0.8;
                    return b;
                });
            revampStageV216.Bridge = MakeToolBridgeV217(root, win, false);   // v2.1.7
            revampStageV216.Build(top, btns);
            StageRevampForTestV216 = revampStageV216;
            if (root.Length > 0) LoadAfterRenderV162(win, status, "Loading…", startStageLoadV162);
            else win.Tag = "ToolLoadV162:ready";
            if (revampStageV216 != null && root.Length == 0) revampStageV216.AfterRefresh();
            return win;
        }

        // ---------- 4. JKSV & Checkpoint Save-Backup Auto-Sync ----------
        public Window BuildSaveSyncDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("JKSV & Checkpoint Save-Backup Auto-Sync", 780, 520, out body);
            var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var destBox = new TextBox { Text = SaveBackupSyncV160.DefaultDestRoot(), Width = 360, Margin = new Thickness(4, 0, 8, 0) };
            var keepBox = new TextBox { Text = "5", Width = 44, Margin = new Thickness(4, 0, 8, 0) };
            top.Children.Add(ToolTextV1514("PC Folder:")); top.Children.Add(destBox);
            top.Children.Add(ToolBtnV1514("Browse…", () =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose PC folder for Switch save backups" })
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) destBox.Text = fbd.SelectedPath;
            }));
            top.Children.Add(ToolTextV1514("Keep snapshots:")); top.Children.Add(keepBox);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            string root = ToolRootOrWarnV1514(status);
            List<SaveSourceV160> preV162 = null;
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                var srcs = preV162 ?? SaveBackupSyncV160.ScanSources(root); preV162 = null;
                foreach (var s in srcs)
                    list.Items.Add("[" + s.Tool + "] " + s.TitleName + " — " + s.FileCount + " file(s) (" + StorageReportV1514.Fmt(s.TotalBytes) + ")");
                status.Text = srcs.Count > 0 ? "Found " + srcs.Count + " save backup title(s) on SD." : "No JKSV or Checkpoint saves found on SD.";
            };

            btns.Children.Add(ToolBtnV1514("Sync Saves to PC Now", () =>
            {
                if (root.Length == 0) return;
                int keep = 5; int.TryParse(keepBox.Text.Trim(), out keep);
                SdWriteGuardV162("Syncing save backups", () => { var r = SaveBackupSyncV160.SyncToPc(root, destBox.Text.Trim(), keep); status.Text = r.Summary; });
            }));
            Button runScanV162 = null;
            Action asyncScanV162 = () =>
            {
                if (root.Length == 0) { refresh(); return; }
                runScanV162.IsEnabled = false;
                status.Text = "Scanning…";
                RunToolWorkAsyncV162(win, () => SaveBackupSyncV160.ScanSources(root), res =>
                {
                    preV162 = res;
                    refresh();
                    runScanV162.IsEnabled = true;
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { status.Text = "Scan failed: " + ex.Message; runScanV162.IsEnabled = true; });
            };
            runScanV162 = ProminentRunButtonV162(ToolBtnV1514("Run Scan", asyncScanV162), "SaveSyncRunScanV162");
            btns.Children.Add(runScanV162);
            btns.Children.Add(ToolBtnV1514("Refresh", asyncScanV162));
            // v1.6.2: open instantly; scan only when the user clicks Run Scan.
            if (root.Length > 0) status.Text = "Click 'Run Scan' to scan your SD card for JKSV / Checkpoint save backups.";
            win.Tag = "ToolLoadV162:idle";
            return win;
        }

        // ---------- 5. Hekate Boot Logo Converter & Home Menu Theme Guard ----------
        public Window BuildBootLogoThemeDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Hekate Boot Logo Converter & Home Menu Theme Guard", 820, 560, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);

            var stack = new StackPanel();
            body.Children.Add(new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

            // Section A: Boot Logo Converter
            stack.Children.Add(ToolTextV1514("1. Hekate Boot Logo Converter (720×1280 32-bit BMP, rotated 90° CCW)", 14, Brushes.White));
            var imgRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
            var imgPathBox = new TextBox { Width = 420, Margin = new Thickness(0, 0, 8, 0) };
            var previewImg = new Image { Width = 240, Height = 135, Stretch = Stretch.Uniform, Margin = new Thickness(0, 4, 0, 10) };
            imgRow.Children.Add(imgPathBox);
            imgRow.Children.Add(ToolBtnV1514("Choose Image…", () =>
            {
                var ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
                if (ofd.ShowDialog() == true)
                {
                    imgPathBox.Text = ofd.FileName;
                    try
                    {
                        var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(ofd.FileName); bi.EndInit();
                        previewImg.Source = bi;
                    }
                    catch { }
                }
            }));
            imgRow.Children.Add(ToolBtnV1514("Convert & Install to bootloader/bootlogo.bmp", () =>
            {
                string root = ToolRootOrWarnV1514(status);
                if (root.Length == 0) return;
                string dst = Path.Combine(root, "bootloader", "bootlogo.bmp");
                string info0 = "";
                SdWriteGuardV162("Installing boot logo", () => { BootLogoAndThemeV160.ConvertBootLogo(imgPathBox.Text.Trim(), dst, out info0); });
                status.Text = info0;
            }));
            stack.Children.Add(imgRow);
            stack.Children.Add(previewImg);

            // Section B: Home Menu Theme Guard (NXThemes)
            stack.Children.Add(ToolTextV1514("2. Home Menu Theme Guard (0100000000001000 / NXThemes)", 14, Brushes.White));
            var themeState = ToolTextV1514("", 12.5, new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)));
            stack.Children.Add(themeState);
            var themeList = ToolListV1514(); themeList.Height = 140; stack.Children.Add(themeList);

            Action refreshThemes = () =>
            {
                themeList.Items.Clear();
                string root = ToolSdRootV1514();
                if (root.Length == 0) { themeState.Text = "Connect SD card to inspect installed Home Menu themes."; return; }
                bool active = BootLogoAndThemeV160.HasCustomHomeMenuTheme(root);
                themeState.Text = active
                    ? "WARNING: Custom Home Menu theme detected (atmosphere/contents/0100000000001000). Clear it before updating firmware in Daybreak!"
                    : "Clean: No custom Home Menu theme installed in 0100000000001000.";
                themeState.Foreground = active ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)) : new SolidColorBrush(Color.FromRgb(0x7B, 0xE8, 0x9E));
                foreach (var p in BootLogoAndThemeV160.ListThemePacks(root)) themeList.Items.Add(p);
                if (themeList.Items.Count == 0) themeList.Items.Add("(No .nxtheme packs found in sd:/themes/)");
            };

            var themeBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) };
            themeBtns.Children.Add(ToolBtnV1514("Clear Custom Home Menu Theme (Safe for Firmware Update)", () =>
            {
                string root = ToolRootOrWarnV1514(status);
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Back up and clear atmosphere/contents/0100000000001000 so firmware updates won't crash at boot?")) return;
                string bak;
                string bak0 = "";
                SdWriteGuardV162("Clearing Home Menu theme", () => { status.Text = BootLogoAndThemeV160.ClearCustomHomeMenuTheme(root, out bak0); });
                bak = bak0;
                refreshThemes();
            }));
            themeBtns.Children.Add(ToolBtnV1514("Refresh", refreshThemes));
            stack.Children.Add(themeBtns);
            LoadAfterRenderV162(win, status, null, () => { refreshThemes(); win.Tag = "ToolLoadV162:ready"; });
            return win;
        }

        // ---------- 6. Visual ARCropolis & Plugin Config Editor ----------
        public Window BuildArcConfigDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Visual ARCropolis & Plugin Config Editor", 860, 580, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            string root = ToolRootOrWarnV1514(status);

            var tabs = new TabControl { Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Foreground = Brushes.White };
            body.Children.Add(tabs);
            TabThemeV167.Apply(tabs);   // v1.6.7

            // Tab 1: ARCropolis config.toml
            var arcPanel = new StackPanel { Margin = new Thickness(12) };
            var cbAuto = new CheckBox { Content = "auto_update (check ARCropolis updates on boot)", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var cbBeta = new CheckBox { Content = "beta_updates", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var cbDebug = new CheckBox { Content = "debug mode", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var cbLogFile = new CheckBox { Content = "log_to_file", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var cbLegacy = new CheckBox { Content = "legacy_discovery", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var cbSkipTitle = new CheckBox { Content = "skip_title_scene", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 4) };
            var logBox = new ComboBox { Width = 140, Margin = new Thickness(6, 4, 0, 4) };
            foreach (var lv in new[] { "Off", "Error", "Warn", "Info", "Debug", "Trace" }) logBox.Items.Add(lv);
            var regBox = new TextBox { Width = 120, Margin = new Thickness(6, 4, 0, 4) };

            var rowLog = new WrapPanel(); rowLog.Children.Add(ToolTextV1514("logging_level:")); rowLog.Children.Add(logBox);
            var rowReg = new WrapPanel(); rowReg.Children.Add(ToolTextV1514("region:")); rowReg.Children.Add(regBox);

            ArcConfigModelV160 model = new ArcConfigModelV160();
            Action loadArc = () =>
            {
                if (root.Length == 0) return;
                model = ArcConfigEditorV160.Load(root);
                cbAuto.IsChecked = model.AutoUpdate;
                cbBeta.IsChecked = model.BetaUpdates;
                cbDebug.IsChecked = model.Debug;
                cbLogFile.IsChecked = model.LogToFile;
                cbLegacy.IsChecked = model.LegacyDiscovery;
                cbSkipTitle.IsChecked = model.SkipTitleScene;
                logBox.SelectedItem = model.LoggingLevel;
                if (logBox.SelectedIndex < 0) logBox.SelectedItem = "Info";
                regBox.Text = model.Region;
            };

            var arcBtns = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            arcBtns.Children.Add(ToolBtnV1514("Save config.toml", () =>
            {
                if (root.Length == 0) return;
                model.AutoUpdate = cbAuto.IsChecked == true;
                model.BetaUpdates = cbBeta.IsChecked == true;
                model.Debug = cbDebug.IsChecked == true;
                model.LogToFile = cbLogFile.IsChecked == true;
                model.LegacyDiscovery = cbLegacy.IsChecked == true;
                model.SkipTitleScene = cbSkipTitle.IsChecked == true;
                model.LoggingLevel = Convert.ToString(logBox.SelectedItem ?? "Info");
                model.Region = (regBox.Text ?? "us_en").Trim();
                SdWriteGuardV162("Saving ARCropolis config", () => { status.Text = ArcConfigEditorV160.Save(root, model); });
            }));
            arcBtns.Children.Add(ToolBtnV1514("Reset to Defaults", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Reset ultimate/arcropolis/config.toml to defaults (a .bak backup will be saved)?")) return;
                SdWriteGuardV162("Resetting ARCropolis config", () => { status.Text = ArcConfigEditorV160.ResetToDefaults(root); });
                loadArc();
            }));

            arcPanel.Children.Add(cbAuto); arcPanel.Children.Add(cbBeta); arcPanel.Children.Add(cbDebug);
            arcPanel.Children.Add(cbLogFile); arcPanel.Children.Add(cbLegacy); arcPanel.Children.Add(cbSkipTitle);
            arcPanel.Children.Add(rowLog); arcPanel.Children.Add(rowReg); arcPanel.Children.Add(arcBtns);
            tabs.Items.Add(new TabItem { Header = "ARCropolis (config.toml)", Content = arcPanel });

            // Tab 2: Plugin Config Files
            var plugDock = new DockPanel { Margin = new Thickness(8) };
            var plugCombo = new ComboBox { Margin = new Thickness(0, 0, 0, 6) };
            var plugEditor = new TextBox { AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C)), Foreground = Brushes.White, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var plugBtns = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var plugFiles = new List<string>();   // v1.6.2: loaded after the window is rendered
            foreach (var f in plugFiles) plugCombo.Items.Add(f);
            plugCombo.SelectionChanged += (s, e) =>
            {
                string f = Convert.ToString(plugCombo.SelectedItem);
                if (!string.IsNullOrEmpty(f) && File.Exists(f)) plugEditor.Text = File.ReadAllText(f);
            };
            if (plugCombo.Items.Count > 0) plugCombo.SelectedIndex = 0;

            plugBtns.Children.Add(ToolBtnV1514("Validate & Save Plugin Config", () =>
            {
                string f = Convert.ToString(plugCombo.SelectedItem);
                if (string.IsNullOrEmpty(f)) return;
                SdWriteGuardV162("Saving plugin config", () => { status.Text = ArcConfigEditorV160.SavePluginConfig(f, plugEditor.Text); });
            }));
            DockPanel.SetDock(plugCombo, Dock.Top); plugDock.Children.Add(plugCombo);
            DockPanel.SetDock(plugBtns, Dock.Bottom); plugDock.Children.Add(plugBtns);
            plugDock.Children.Add(plugEditor);
            tabs.Items.Add(new TabItem { Header = "Plugin Configs (.toml/.ini/.json)", Content = plugDock });

            LoadAfterRenderV162(win, status, "Loading…", () =>
            {
                loadArc();
                if (root.Length > 0) foreach (var f in ArcConfigEditorV160.FindPluginConfigs(root)) plugCombo.Items.Add(f);
                if (plugCombo.Items.Count > 0) plugCombo.SelectedIndex = 0;
                if (status.Text == "Loading…") status.Text = "";
                win.Tag = "ToolLoadV162:ready";
            });
            return win;
        }

        // ---------- 7. Privacy-Redacted Support Report ----------
        public Window BuildSupportReportDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Privacy-Redacted Support Report", 820, 560, out body);
            var intro = ToolTextV1514("Automatically redacts Windows user paths, usernames, FTP passwords, local IPs, and Switch console serial numbers so you can safely paste into Discord or GitHub Issues.", 12, Muted);
            DockPanel.SetDock(intro, Dock.Top); body.Children.Add(intro);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);

            var box = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C)),
                Foreground = Brushes.White,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            body.Children.Add(box);

            Action regen = () =>
            {
                string root = ToolSdRootV1514();
                var settings = AppSettings.Load();
                box.Text = SupportReportV160.Generate(root, RemoteSources.AppVersion, "", "", settings, "");
                status.Text = "Report generated & redacted (" + box.Text.Length + " chars).";
            };

            btns.Children.Add(ToolBtnV1514("Copy to Clipboard", () =>
            {
                try { Clipboard.SetText(box.Text ?? ""); status.Text = "Copied privacy-redacted report to clipboard."; }
                catch (Exception ex) { status.Text = "Clipboard error: " + ex.Message; }
            }));
            btns.Children.Add(ToolBtnV1514("Save .txt…", () =>
            {
                var sfd = new Microsoft.Win32.SaveFileDialog { Filter = "Text file|*.txt", FileName = "switch_support_report.txt" };
                if (sfd.ShowDialog() == true)
                {
                    FsSafeV1514.AtomicWriteText(sfd.FileName, box.Text ?? "");
                    status.Text = "Saved support report to " + sfd.FileName;
                }
            }));
            btns.Children.Add(ToolBtnV1514("Regenerate", regen));
            LoadAfterRenderV162(win, status, "Loading…", () => { regen(); win.Tag = "ToolLoadV162:ready"; });
            return win;
        }

        // ---------- 8. Hekate NAND Backup Archiver ----------
        public Window BuildNandArchiverDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Hekate NAND Backup Archiver", 800, 520, out body);
            var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var destBox = new TextBox { Text = @"C:\SwitchModding\NANDBackups", Width = 380, Margin = new Thickness(4, 0, 8, 0) };
            var removeAfter = new CheckBox { Content = "Delete from SD ONLY after SHA-256 verification passes", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 0, 4) };
            top.Children.Add(ToolTextV1514("PC Archive Folder:")); top.Children.Add(destBox);
            top.Children.Add(ToolBtnV1514("Browse…", () =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { Description = "Select PC folder for archived Hekate NAND backups" })
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) destBox.Text = fbd.SelectedPath;
            }));
            top.Children.Add(removeAfter);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            string root = ToolRootOrWarnV1514(status);
            var backups = new List<NandBackupV160>();
            List<NandBackupV160> preV162 = null;
            Action refresh = () =>
            {
                list.Items.Clear(); backups.Clear();
                if (root.Length == 0) return;
                backups = preV162 ?? NandArchiverV160.Detect(root); preV162 = null;
                foreach (var b in backups)
                    list.Items.Add("eMMC " + b.EmmcId + " — " + (b.IsComplete ? "[COMPLETE]" : "[INCOMPLETE]") + "  " + b.Notes);
                status.Text = backups.Count > 0 ? "Detected " + backups.Count + " Hekate NAND backup(s) under SD:/backup/." : "No Hekate NAND backups detected under SD:/backup/.";
            };

            btns.Children.Add(ToolBtnV1514("Archive Selected Backup to PC", () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= backups.Count) return;
                var b = backups[list.SelectedIndex];
                string dst = destBox.Text.Trim();
                bool del = removeAfter.IsChecked == true;
                if (!ConfirmV1514(win, "Copy and SHA-256 verify NAND backup " + b.EmmcId + " to\n" + dst + (del ? "\n\nand DELETE the SD copy after verification succeeds?" : "?"))) return;
                status.Text = "Archiving & verifying SHA-256…";
                BeginSdWriteOperationV162("NAND backup archive");
                Task.Factory.StartNew(() =>
                {
                  try {
                    var r = NandArchiverV160.ArchiveToPc(b, dst, del, (idx, tot, msg) =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => { status.Text = "(" + idx + "/" + tot + ") " + msg; }));
                    });
                    Dispatcher.BeginInvoke(new Action(() => { status.Text = r.Summary; refresh(); }));
                  } finally { Dispatcher.BeginInvoke(new Action(() => EndSdWriteOperationV162())); }
                });
            }));
            Button runScanV162 = null;
            Action asyncScanV162 = () =>
            {
                if (root.Length == 0) { refresh(); return; }
                runScanV162.IsEnabled = false;
                status.Text = "Scanning…";
                RunToolWorkAsyncV162(win, () => NandArchiverV160.Detect(root), res =>
                {
                    preV162 = res;
                    refresh();
                    runScanV162.IsEnabled = true;
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { status.Text = "Scan failed: " + ex.Message; runScanV162.IsEnabled = true; });
            };
            runScanV162 = ProminentRunButtonV162(ToolBtnV1514("Run Scan", asyncScanV162), "NandRunScanV162");
            btns.Children.Add(runScanV162);
            btns.Children.Add(ToolBtnV1514("Refresh", asyncScanV162));
            // v1.6.2: open instantly; scan only when the user clicks Run Scan.
            if (root.Length > 0) status.Text = "Click 'Run Scan' to look for Hekate NAND backups under SD:/backup/.";
            win.Tag = "ToolLoadV162:idle";
            return win;
        }

        // ---------- 9. Multi-Switch Profiles ----------
        public Window BuildProfilesDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("Multi-Switch Profiles (TO & Multi-Console)", 820, 540, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var hintV161 = ToolTextV1514("Double-click a profile to make it active.", 12, Muted);   // v1.6.1
            DockPanel.SetDock(hintV161, Dock.Top); body.Children.Add(hintV161);
            var list = ToolListV1514(); body.Children.Add(list);

            var profiles = new List<SwitchProfileV160>();
            string activeId = "";
            Action refresh = () =>
            {
                list.Items.Clear();
                var st = MultiSwitchProfilesV160.LoadStore();
                profiles = st.Profiles;
                activeId = st.ActiveId ?? "";
                foreach (var p in profiles)
                {
                    string mark = p.Id == activeId ? "[ACTIVE] " : "         ";
                    list.Items.Add(mark + p.Name + "  |  FTP: " + (string.IsNullOrEmpty(p.FtpHost) ? "(auto)" : p.FtpHost + ":" + p.FtpPort) + "  |  SD: " + (string.IsNullOrEmpty(p.SdVolumeLabel) ? "(any)" : p.SdVolumeLabel));
                }
                if (profiles.Count == 0) list.Items.Add("(No Switch profiles yet — click 'Add Profile' to create one.)");
            };

            btns.Children.Add(ToolBtnV1514("Add Profile…", () =>
            {
                string name = PromptTextV1514(win, "Friendly profile name (e.g. Main Switch, Stream Setup, Travel V1):", "Main Switch");
                if (string.IsNullOrEmpty(name)) return;
                string ip = PromptTextV1514(win, "FTP IP address (leave blank for auto-discover):", "");
                var p = new SwitchProfileV160 { Name = name.Trim(), FtpHost = (ip ?? "").Trim(), FtpPort = 5000 };
                MultiSwitchProfilesV160.AddOrUpdate(p);
                status.Text = "Added profile '" + p.Name + "'.";
                refresh();
            }));
            // v1.6.1: shared by the "Switch Active Profile" button and double-clicking a profile row.
            Action activateSelectedV161 = () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= profiles.Count) return;
                var p = profiles[list.SelectedIndex];
                MultiSwitchProfilesV160.SetActive(p.Id, true);
                status.Text = "Switched active profile to '" + p.Name + "' and updated connection settings.";
                refresh();
            };
            btns.Children.Add(ToolBtnV1514("Switch Active Profile", () => activateSelectedV161()));
            list.ToolTip = "Double-click a profile to make it active";
            System.Windows.Input.MouseButtonEventHandler dblHandlerV161 = (s, e) =>
            {
                // Make sure the row under the mouse is the selected one before activating it.
                var src = e.OriginalSource as DependencyObject;
                while (src != null && !(src is ListBoxItem))
                    src = (src is System.Windows.Media.Visual || src is System.Windows.Media.Media3D.Visual3D) ? System.Windows.Media.VisualTreeHelper.GetParent(src) : LogicalTreeHelper.GetParent(src);
                var lbi = src as ListBoxItem;
                // Programmatic / keyboard-raised double-clicks carry the ListBox itself as the source: use the current selection.
                if (lbi == null && ReferenceEquals(src, list) && list.SelectedIndex >= 0)
                    lbi = list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
                if (lbi == null) return;   // double-click on empty list space does nothing
                int idx = list.ItemContainerGenerator.IndexFromContainer(lbi);
                if (idx >= 0) list.SelectedIndex = idx;
                activateSelectedV161();
                e.Handled = true;
            };
            var itemStyleV161 = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
            itemStyleV161.Setters.Add(new EventSetter(Control.MouseDoubleClickEvent, dblHandlerV161));
            itemStyleV161.Setters.Add(new EventSetter(UIElement.MouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((s, e) => { if (e.ClickCount == 2) dblHandlerV161(s, e); })));
            list.ItemContainerStyle = itemStyleV161;
            list.AddHandler(Control.MouseDoubleClickEvent, dblHandlerV161, true);   // handledEventsToo: ListBoxItem marks the double-click handled before it bubbles to the ListBox
            // Real mouse double-clicks arrive as MouseLeftButtonDown with ClickCount == 2; handle those too (some item templates swallow MouseDoubleClick).
            list.AddHandler(UIElement.MouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((s, e) =>
            {
                if (e.ClickCount == 2) dblHandlerV161(s, e);
            }), true);
            btns.Children.Add(ToolBtnV1514("Rename…", () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= profiles.Count) return;
                var p = profiles[list.SelectedIndex];
                string nn = PromptTextV1514(win, "New name:", p.Name);
                if (string.IsNullOrEmpty(nn)) return;
                MultiSwitchProfilesV160.Rename(p.Id, nn);
                status.Text = "Renamed profile to '" + nn.Trim() + "'.";
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Delete", () =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= profiles.Count) return;
                var p = profiles[list.SelectedIndex];
                if (!ConfirmV1514(win, "Delete Switch profile '" + p.Name + "'?")) return;
                MultiSwitchProfilesV160.Delete(p.Id);
                status.Text = "Deleted profile '" + p.Name + "'.";
                refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Sync Master Loadout to Profile…", () =>
            {
                string root = ToolRootOrWarnV1514(status);
                if (root.Length == 0) return;
                var ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Loadout JSON|*.json" };
                if (ofd.ShowDialog() == true) SdWriteGuardV162("Syncing master loadout", () => { status.Text = MultiSwitchProfilesV160.SyncMasterLoadoutToProfile(ofd.FileName, root); });
            }));
            LoadAfterRenderV162(win, status, null, () => { refresh(); win.Tag = "ToolLoadV162:ready"; });
            return win;
        }

        // ---------- 10. emuMMC exosphere.ini & DNS MITM Safety Auditor ----------
        public Window BuildEmummcAuditDialogV160()
        {
            DockPanel body;
            var win = ToolShellV1514("emuMMC exosphere.ini & DNS MITM Safety Auditor", 820, 520, out body);
            var intro = ToolTextV1514("Audits SD:/exosphere.ini and SD:/atmosphere/hosts/ (emummc.txt / default.txt) to verify emuMMC prodinfo blanking and Nintendo telemetry blocking before booting.", 12, Muted);
            DockPanel.SetDock(intro, Dock.Top); body.Children.Add(intro);

            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 4) }; DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            string root = ToolRootOrWarnV1514(status);
            List<EmummcAuditItemV160> preV162 = null;
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                var items = preV162 ?? EmummcAuditorV160.Audit(root); preV162 = null;
                foreach (var it in items) list.Items.Add(it.Display());
                int errs = items.Count(x => x.Level == "error");
                int warns = items.Count(x => x.Level == "warn");
                status.Text = errs == 0 && warns == 0
                    ? "All emuMMC privacy & DNS MITM checks passed."
                    : "Found " + errs + " error(s) and " + warns + " warning(s).";
            };

            btns.Children.Add(ToolBtnV1514("Repair / Apply Recommended emuMMC Blocking", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Write recommended exosphere.ini (blank_prodinfo_emummc=1, sysmmc=0) and atmosphere/hosts/emummc.txt? Existing files will be backed up to .bak.")) return;
                SdWriteGuardV162("Applying emuMMC blocking", () => { status.Text = EmummcAuditorV160.ApplyRecommendedBlocking(root, true); });
                refresh();
            }));
            Button runScanV162 = null;
            Action asyncScanV162 = () =>
            {
                if (root.Length == 0) { refresh(); return; }
                runScanV162.IsEnabled = false;
                status.Text = "Scanning…";
                RunToolWorkAsyncV162(win, () => EmummcAuditorV160.Audit(root), res =>
                {
                    preV162 = res;
                    refresh();
                    runScanV162.IsEnabled = true;
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { status.Text = "Scan failed: " + ex.Message; runScanV162.IsEnabled = true; });
            };
            runScanV162 = ProminentRunButtonV162(ToolBtnV1514("Run Scan", asyncScanV162), "EmummcRunScanV162");
            btns.Children.Add(runScanV162);
            btns.Children.Add(ToolBtnV1514("Re-Audit", asyncScanV162));
            // v1.6.2: open instantly; scan only when the user clicks Run Scan.
            if (root.Length > 0) status.Text = "Click 'Run Scan' to audit emuMMC exosphere.ini and DNS MITM settings.";
            win.Tag = "ToolLoadV162:idle";
            return win;
        }
    }
}
