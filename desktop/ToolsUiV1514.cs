// v1.5.14: Tools menu UI for the six utility dialogs. One toolbar "Tools ▾" button keeps the header compact.
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Button toolsBtnV1514;
        TextBlock sdFreeTextV1514;
        public Button ToolsButtonForTestV1514 { get { return toolsBtnV1514; } }
        public TextBlock SdFreeTextForTestV1514 { get { return sdFreeTextV1514; } }
        public Window LastToolDialogForTestV1514;
        public static Func<bool> ConfirmHookForTestV1514;   // tests: auto answer confirmation dialogs

        internal void AddToolsMenuV1514(Panel bar)
        {
            try
            {
                toolsBtnV1514 = MakeButton("Tools ▾", false, (s, e) => ShowToolsMenuV1514());
                toolsBtnV1514.ToolTip = "Crash Logs, Fighter Slots, Export / Import Loadout, SD Storage & Cleanup, SD Health Check, RCM Dongle sync.";
                sdFreeTextV1514 = MakeText("", 12, Muted);
                sdFreeTextV1514.VerticalAlignment = VerticalAlignment.Center;
                sdFreeTextV1514.Margin = new Thickness(4, 0, 6, ToolbarRowGapV1424);
                int idx = -1;
                for (int i = 0; i < bar.Children.Count; i++)
                {
                    var b = bar.Children[i] as Button;
                    if (b != null && Convert.ToString(b.Content) == "Backups…") { idx = i; break; }
                }
                if (idx >= 0) { bar.Children.Insert(idx + 1, toolsBtnV1514); bar.Children.Insert(idx + 2, sdFreeTextV1514); }
                else { bar.Children.Add(toolsBtnV1514); bar.Children.Add(sdFreeTextV1514); }
                toolsBtnV1514.Margin = new Thickness(toolsBtnV1514.Margin.Left, toolsBtnV1514.Margin.Top, toolsBtnV1514.Margin.Right, ToolbarRowGapV1424);
                UpdateSdFreeIndicatorV1514();
            }
            catch { }
        }

        internal void UpdateSdFreeIndicatorV1514()
        {
            try
            {
                if (sdFreeTextV1514 == null) return;
                string root = ActiveSdRootV154();
                bool sd = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd && !string.IsNullOrEmpty(root);
                if (!sd) { sdFreeTextV1514.Text = ""; sdFreeTextV1514.ToolTip = null; lastSdFreeRootV161 = ""; return; }
                if (!Directory.Exists(root)) { sdFreeTextV1514.Text = ""; sdFreeTextV1514.ToolTip = null; return; }   // v1.6.1: card was removed
                var di = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root)));
                sdFreeTextV1514.Text = di.IsReady ? "SD free: " + StorageReportV1514.Fmt(di.AvailableFreeSpace) + " / " + StorageReportV1514.Fmt(di.TotalSize) : "";
                sdFreeTextV1514.ToolTip = sdFreeTextV1514.Text.Length > 0 ? "Free space on the connected Switch SD card (" + root + ")" : null;
                lastSdFreeRootV161 = root;
            }
            catch { if (sdFreeTextV1514 != null) sdFreeTextV1514.Text = ""; }
        }
        string lastSdFreeRootV161 = "";
        DispatcherTimer sdFreeTimerV161;

        // v1.6.1: refresh the SD free-space readout whenever the connection state is re-applied (hot-plug, scan, eject, offline).
        internal void RefreshSdFreeIndicatorV161()
        {
            try
            {
                if (sdFreeTextV1514 == null) return;
                EnsureSdFreeTimerV161();
                UpdateSdFreeIndicatorV1514();
            }
            catch { }
        }

        // v1.6.1: a light 2-second poll catches hot-plug / removal paths that do not re-apply the connection UI
        // (e.g. the same SD state re-detected with a new root, or a card pulled while the monitor is busy).
        void EnsureSdFreeTimerV161()
        {
            if (sdFreeTimerV161 != null) return;
            if (isTestMode || Program.SelfTestRunV1422) return;   // self-tests drive the indicator explicitly
            sdFreeTimerV161 = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            sdFreeTimerV161.Tick += (s, e) =>
            {
                try
                {
                    string root = ActiveSdRootV154() ?? "";
                    bool sd = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd;
                    string key = sd ? root : "";
                    string shown = sdFreeTextV1514 != null ? sdFreeTextV1514.Text : "";
                    if (key != lastSdFreeRootV161 || (sd && shown.Length == 0 && Directory.Exists(root)) || (!sd && shown.Length > 0))
                        UpdateSdFreeIndicatorV1514();
                }
                catch { }
            };
            sdFreeTimerV161.Start();
            Closed += (s, e) => { try { sdFreeTimerV161.Stop(); } catch { } };
        }

        void ShowToolsMenuV1514()
        {
            var cm = new ContextMenu();
            Action<string, Action> add = (label, act) => { var mi = new MenuItem { Header = label }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add("Crash Logs (Atmosphère crash decoder)…", () => ShowToolWindowV1514(BuildCrashLogsDialogV1514()));
            add("Fighter Slots (c00–c07 grid)…", () => ShowToolWindowV1514(BuildFighterSlotsDialogV1514()));
            add("Export / Import Loadout…", () => ShowToolWindowV1514(BuildLoadoutDialogV1514()));
            add("SD Storage & Cleanup…", () => ShowToolWindowV1514(BuildStorageDialogV1514()));
            add("SD Health Check…", () => ShowToolWindowV1514(BuildHealthDialogV1514()));
            add("RCM Dongle (update to latest Hekate)…", () => ShowToolWindowV1514(BuildDongleDialogV1514()));
            AddRound2ToolsV1514(cm);   // v1.5.14 round two tools + tray toggle
            AddV160ToolsMenu(cm);      // v1.6.0 tools (3 compact submenus)
            cm.PlacementTarget = toolsBtnV1514;
            cm.IsOpen = true;
        }

        void ShowToolWindowV1514(Window w)
        {
            if (w == null) return;
            LastToolDialogForTestV1514 = w;
            w.Owner = this;
            if (Program.SelfTestRunV1422) { w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.Opacity = 0; w.Show(); }
            else { w.WindowStartupLocation = WindowStartupLocation.CenterOwner; w.ShowDialog(); }
        }

        // Local SD root if an SD card is connected, else "".
        internal string ToolSdRootV1514()
        {
            try
            {
                if (ToolRootOverrideForTestV1514 != null) return ToolRootOverrideForTestV1514;
                string root = ActiveSdRootV154();
                if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd && !string.IsNullOrEmpty(root) && Directory.Exists(root)) return root;
            }
            catch { }
            return "";
        }
        public static string ToolRootOverrideForTestV1514;

        Window ToolShellV1514(string title, double w, double h, out DockPanel body)
        {
            var win = new Window { Title = title, Width = w, Height = h, Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Foreground = Brushes.White };
            try { Icon = Icon; win.Icon = this.Icon; } catch { }
            body = new DockPanel { Margin = new Thickness(14) };
            win.Content = body;
            return win;
        }

        static TextBlock ToolTextV1514(string t, double size = 12.5, Brush fg = null)
        {
            return new TextBlock { Text = t, FontSize = size, Foreground = fg ?? Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
        }

        Button ToolBtnV1514(string label, Action act)
        {
            var b = MakeButton(label, false, (s, e) => { try { act(); } catch (Exception ex) { MessageBox.Show(ex.Message); } });
            b.Margin = new Thickness(0, 0, 8, 4);
            return b;
        }

        bool ConfirmV1514(Window owner, string msg)
        {
            if (ConfirmHookForTestV1514 != null) return ConfirmHookForTestV1514();
            return MessageBox.Show(owner, msg, "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        static ListBox ToolListV1514()
        {
            return new ListBox { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C)), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
        }

        // ---------- 1. Crash logs ----------
        public List<CrashReportV1514> LastCrashReportsForTestV1514;

        // Returns a local root to read crash reports from: SD card directly, or a temp mirror pulled read-only over Wi-Fi FTP.
        internal string CrashRootV1514(out string how)
        {
            how = "";
            string sd = ToolSdRootV1514();
            if (sd.Length > 0) { how = "SD card " + sd; return sd; }
            try
            {
                var fs = OpenSwitchFunc()() as FtpFs;
                if (fs == null) { how = "No Switch SD card or Wi-Fi FTP connection."; return ""; }
                string tmp = Path.Combine(Path.GetTempPath(), "sua_crash_mirror_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(tmp, "atmosphere"));
                foreach (var sub in new[] { "crash_reports", "fatal_reports" })
                {
                    string rel = "atmosphere/" + sub;
                    if (!fs.Exists(rel)) continue;
                    string d = Path.Combine(tmp, "atmosphere", sub);
                    Directory.CreateDirectory(d);
                    foreach (var e in fs.List(rel))
                    {
                        if (e == null || e.IsDir) continue;
                        var bytes = fs.ReadBytes(rel + "/" + e.Name, 2 * 1024 * 1024);
                        if (bytes != null) File.WriteAllBytes(Path.Combine(d, e.Name), bytes);
                    }
                }
                string contents = "atmosphere/contents";
                if (fs.Exists(contents))
                {
                    foreach (var e in fs.List(contents))
                        if (e != null && e.IsDir) Directory.CreateDirectory(Path.Combine(tmp, "atmosphere", "contents", e.Name));
                }
                how = "Wi-Fi FTP " + fs.Ip + ":" + fs.Port + " (read-only copy)";
                return tmp;
            }
            catch (Exception ex) { how = "Could not read crash reports: " + ex.Message; return ""; }
        }

        internal Window BuildCrashLogsDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Crash Logs - Atmosphère Crash Decoder", 900, 560, out body);
            string how;
            string root = CrashRootV1514(out how);
            bool local = ToolSdRootV1514().Length > 0;
            var head = ToolTextV1514("Source: " + how, 12.5, Brushes.LightGray);
            DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
            var reports = root.Length > 0 ? CrashLogDecoderV1514.Scan(root) : new List<CrashReportV1514>();
            LastCrashReportsForTestV1514 = reports;
            var status = ToolTextV1514(reports.Count == 0 ? "No crash or fatal reports found." : reports.Count + " report(s), newest first.", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514();
            foreach (var r in reports)
            {
                var sp = new StackPanel();
                sp.Children.Add(ToolTextV1514(r.Timestamp + "   " + r.CulpritName + "   [" + r.ErrorCode + "]", 13, Brushes.White));
                sp.Children.Add(ToolTextV1514(r.ErrorText + "   (" + r.Source + "/" + r.FileName + ", Program ID " + r.TitleId + ")", 11.5, Brushes.LightGray));
                list.Items.Add(new ListBoxItem { Content = sp, Tag = r, Foreground = Brushes.White });
            }
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            Func<CrashReportV1514> sel = () => { var it = list.SelectedItem as ListBoxItem; return it != null ? it.Tag as CrashReportV1514 : null; };
            btns.Children.Add(ToolBtnV1514("Copy Crash Summary", () => { var r = sel(); if (r != null) { Clipboard.SetText(r.Summary()); status.Text = "Copied crash summary."; } }));
            var dis = ToolBtnV1514("Disable Culprit…", () =>
            {
                var r = sel(); if (r == null) return;
                if (!local) { status.Text = "Disable Culprit needs the SD card connected to this PC (Wi-Fi FTP view is read-only here)."; return; }
                if (r.CulpritKind != "sysmodule") { status.Text = r.CulpritName + " is not a disableable sysmodule."; return; }
                if (!ConfirmV1514(win, "Disable " + r.CulpritName + "?\n\nThis renames atmosphere/contents/" + r.TitleId + "/flags/boot2.flag to boot2.flag.disabled. You can re-enable it later.")) return;
                status.Text = CrashLogDecoderV1514.DisableCulpritLocal(root, r);
            });
            btns.Children.Add(dis);
            body.Children.Add(list);
            return win;
        }

        // ---------- 2. Fighter slots ----------
        internal Window BuildFighterSlotsDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Fighter Slots (c00–c07)", 1100, 560, out body);
            string root = ToolSdRootV1514();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            top.Children.Add(ToolTextV1514("Fighter:", 13));
            var combo = new ComboBox { Width = 220, Margin = new Thickness(8, 0, 8, 4) };
            top.Children.Add(combo);
            var status = ToolTextV1514(root.Length == 0 ? "Connect the Switch SD card to this PC to view and change fighter slots." : "", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var grid = new StackPanel { Orientation = Orientation.Horizontal };
            scroll.Content = grid;
            body.Children.Add(scroll);
            var fighters = root.Length > 0 ? FighterSlotsV1514.Fighters(root) : new List<string>();
            foreach (var f in fighters) combo.Items.Add(new ComboBoxItem { Content = FighterSlotsV1514.DisplayName(f) + " (" + f + ")", Tag = f });
            Action rebuild = null;
            rebuild = () =>
            {
                grid.Children.Clear();
                var ci = combo.SelectedItem as ComboBoxItem; if (ci == null) return;
                string fighter = (string)ci.Tag;
                var all = FighterSlotsV1514.ScanAll(root);
                foreach (var slot in FighterSlotsV1514.SlotsFor(all, fighter))
                {
                    var col = new Border { Width = 124, Margin = new Thickness(3), Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromArgb(0x90, 0x1E, 0x22, 0x2C)), CornerRadius = new CornerRadius(6) };
                    var sp = new StackPanel();
                    sp.Children.Add(ToolTextV1514(slot, 14, Brushes.White));
                    // v1.6.1: enabled/disabled badges + conflict only when 2+ ENABLED mods share the slot.
                    var sum = FighterSlotsV1514.SummarizeSlot(all, fighter, slot);
                    var occ = sum.Entries;
                    col.Tag = "FighterSlotCellV161:" + fighter + ":" + slot + ":" + (sum.IsConflict ? "conflict" : sum.DisabledOnly ? "disabled_only" : sum.IsEmpty ? "empty" : "ok");
                    var stateBrush = sum.IsConflict ? new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B))
                        : sum.DisabledOnly ? Brushes.Gray
                        : sum.IsEmpty ? Brushes.Gray
                        : new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                    if (sum.IsConflict) { col.BorderBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)); col.BorderThickness = new Thickness(2); }
                    var stateText = ToolTextV1514(sum.IsConflict ? "⚠ " + sum.StateLabel : sum.StateLabel, 11, stateBrush);
                    stateText.FontWeight = sum.IsConflict ? FontWeights.Bold : FontWeights.SemiBold;
                    stateText.Tag = "FighterSlotStateV161";
                    sp.Children.Add(stateText);
                    col.ToolTip = sum.Tooltip;
                    foreach (var e in occ)
                    {
                        // v1.6.1: shared mod thumbnail (no SD file locks) with fallback badge, beside the mod label.
                        var entryRow = new DockPanel { Margin = new Thickness(0, 3, 0, 0), Tag = "FighterSlotEntryV161" };
                        var thumb = ModThumbnailsV161.MakeBox(e.ModPath, e.ModName, 44, 44, "★", "FighterSlotThumbV161");
                        if (!e.Enabled) thumb.Opacity = 0.55;
                        DockPanel.SetDock(thumb, Dock.Left); entryRow.Children.Add(thumb);
                        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        var badge = ToolTextV1514(e.Enabled ? "[ENABLED]" : "[DISABLED]", 10.5, e.Enabled ? new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)) : Brushes.Gray);
                        badge.FontWeight = FontWeights.Bold; badge.Tag = e.Enabled ? "FighterSlotBadgeEnabledV161" : "FighterSlotBadgeDisabledV161";
                        labels.Children.Add(badge);
                        var nameText = ToolTextV1514(e.ModName, 11.5, e.Enabled ? Brushes.White : Brushes.Gray);
                        nameText.ToolTip = (e.Enabled ? "[ENABLED] " : "[DISABLED] ") + e.ModName + (e.Enabled ? " (ultimate/mods)" : " (ultimate/disabled_mods)");
                        labels.Children.Add(nameText);
                        entryRow.Children.Add(labels);
                        sp.Children.Add(entryRow);
                        var row = new WrapPanel();
                        var ee = e; string ss = slot;
                        var swap = ToolBtnV1514("Swap…", () =>
                        {
                            string target = PromptSlotV1514(win, ss);
                            if (target == null) return;
                            if (!ConfirmV1514(win, "Swap " + FighterSlotsV1514.DisplayName(fighter) + " " + ss + " <-> " + target + "?")) return;
                            status.Text = FighterSlotsV1514.SwapSlots(root, fighter, ss, target);
                            rebuild();
                        });
                        swap.FontSize = 10.5; row.Children.Add(swap);
                        var tog = ToolBtnV1514(e.Enabled ? "Disable" : "Enable", () => { status.Text = FighterSlotsV1514.SetEnabled(ee, !ee.Enabled, root); rebuild(); });
                        tog.FontSize = 10.5; row.Children.Add(tog);
                        var un = ToolBtnV1514("Uninstall", () => { if (ConfirmV1514(win, "Uninstall " + ee.ModName + "? It is moved to a backup folder, not deleted.")) { status.Text = FighterSlotsV1514.Uninstall(ee, root); rebuild(); } });
                        un.FontSize = 10.5; row.Children.Add(un);
                        sp.Children.Add(row);
                    }
                    col.Child = sp;
                    grid.Children.Add(col);
                }
            };
            combo.SelectionChanged += (s, e) => rebuild();
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            return win;
        }

        public static string SlotPromptOverrideForTestV1514;
        string PromptSlotV1514(Window owner, string current)
        {
            if (SlotPromptOverrideForTestV1514 != null) return SlotPromptOverrideForTestV1514;
            var w = new Window { Title = "Swap / Move Slot", Width = 320, Height = 150, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)) };
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(ToolTextV1514("Move / swap " + current + " with slot:"));
            var cb = new ComboBox { Margin = new Thickness(0, 6, 0, 8) };
            for (int i = 0; i < 12; i++) { string s = "c" + i.ToString("D2"); if (s != current) cb.Items.Add(s); }
            cb.SelectedIndex = 0;
            sp.Children.Add(cb);
            string result = null;
            var ok = MakeButton("Swap", true, (s, e) => { result = Convert.ToString(cb.SelectedItem); w.DialogResult = true; });
            sp.Children.Add(ok);
            w.Content = sp;
            w.ShowDialog();
            return result;
        }

        // ---------- 3. Loadout ----------
        internal Window BuildLoadoutDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Export / Import Loadout", 860, 540, out body);
            string root = ToolSdRootV1514();
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Top); body.Children.Add(btns);
            var status = ToolTextV1514(root.Length == 0 ? "Connect the Switch SD card to this PC to export or import a loadout." : "Export saves enabled Smash mods, slot mappings, plugins and overlays as a shareable .json (optionally a .zip backup).", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var list = ToolListV1514();
            body.Children.Add(list);
            List<LoadoutV1514.PreviewRow> preview = null;
            btns.Children.Add(ToolBtnV1514("Export Loadout (.json)…", () =>
            {
                if (root.Length == 0) return;
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Loadout manifest (*.json)|*.json", FileName = "smash_loadout.json" };
                if (dlg.ShowDialog(win) != true) return;
                LoadoutV1514.ExportJson(root, dlg.FileName);
                status.Text = "Exported " + LoadoutV1514.Collect(root).Count + " item(s) to " + dlg.FileName;
                if (ConfirmV1514(win, "Also save a portable .zip backup archive of the loadout files?"))
                {
                    string zip = Path.ChangeExtension(dlg.FileName, ".zip");
                    LoadoutV1514.ExportZip(root, dlg.FileName, zip);
                    status.Text += " + " + zip;
                }
            }));
            btns.Children.Add(ToolBtnV1514("Import Loadout (.json)…", () =>
            {
                if (root.Length == 0) return;
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Loadout manifest (*.json)|*.json" };
                if (dlg.ShowDialog(win) != true) return;
                preview = LoadoutV1514.Preview(root, LoadoutV1514.ParseJson(File.ReadAllText(dlg.FileName)));
                list.Items.Clear();
                foreach (var p in preview) list.Items.Add(p.Item.Name + "  [" + p.Item.Kind + "]  " + (p.Item.Enabled ? "enabled" : "disabled") + "  - " + p.Status);
                status.Text = preview.Count + " item(s) in loadout, " + preview.Count(p => !p.Installed) + " to install.";
            }));
            btns.Children.Add(ToolBtnV1514("Install Loadout", () =>
            {
                if (root.Length == 0 || preview == null) { status.Text = "Import a loadout first."; return; }
                if (!ConfirmV1514(win, "Download and install the missing loadout items?")) return;
                status.Text = LoadoutV1514.InstallMissing(root, preview);
            }));
            return win;
        }

        // ---------- 4. Storage ----------
        internal Window BuildStorageDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("SD Storage & Cleanup", 900, 640, out body);
            string root = ToolSdRootV1514();
            var list = ToolListV1514();
            var status = ToolTextV1514("", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            List<string> junk = new List<string>();

            // v1.6.1: color-coded segmented storage bar + legend
            var segColors = new Dictionary<string, Brush>
            {
                { "Smash Mods", new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE)) },
                { "CFW & Homebrew", new SolidColorBrush(Color.FromRgb(0xA7, 0x8B, 0xFA)) },
                { "Nintendo", new SolidColorBrush(Color.FromRgb(0xFB, 0x92, 0x3C)) },
                { "Other", new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)) },
                { "Free Space", new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38)) },
            };
            var segBar = new Grid { Height = 22, Tag = "StorageSegBarV161" };
            var segBorder = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Background = segColors["Free Space"], Child = segBar, Margin = new Thickness(0, 0, 0, 6) };
            var legend = new WrapPanel { Tag = "StorageLegendV161", Margin = new Thickness(0, 0, 0, 8) };
            var topPanel = new StackPanel();
            topPanel.Children.Add(segBorder);
            topPanel.Children.Add(legend);
            DockPanel.SetDock(topPanel, Dock.Top); body.Children.Add(topPanel);

            Action<StorageReportV1514> drawBar = rep =>
            {
                segBar.Children.Clear(); segBar.ColumnDefinitions.Clear(); legend.Children.Clear();
                long total = rep.Total > 0 ? rep.Total : Math.Max(1, rep.SmashMods + rep.CfwHomebrew + rep.Nintendo + rep.Other + rep.Free);
                var parts = new List<KeyValuePair<string, long>>
                {
                    new KeyValuePair<string, long>("Smash Mods", rep.SmashMods),
                    new KeyValuePair<string, long>("CFW & Homebrew", rep.CfwHomebrew),
                    new KeyValuePair<string, long>("Nintendo", rep.Nintendo),
                    new KeyValuePair<string, long>("Other", rep.Other),
                    new KeyValuePair<string, long>("Free Space", rep.Free),
                };
                foreach (var p in parts)
                {
                    double frac = Math.Max(0, Math.Min(1, (double)p.Value / total));
                    segBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
                    var seg = new Border { Background = segColors[p.Key], ToolTip = p.Key + ": " + StorageReportV1514.Fmt(p.Value) + " (" + (frac * 100).ToString("0.0") + "%)" };
                    Grid.SetColumn(seg, segBar.ColumnDefinitions.Count - 1);
                    segBar.Children.Add(seg);
                    var li = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 2) };
                    li.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = segColors[p.Key], Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(p.Key == "Free Space" ? 1 : 0) });
                    li.Children.Add(ToolTextV1514(p.Key + ": " + StorageReportV1514.Fmt(p.Value) + " (" + (frac * 100).ToString("0.0") + "%)", 11.5, Brushes.White));
                    legend.Children.Add(li);
                }
            };

            Func<SdStorageV1514.StorageRowV161, long, UIElement> modRow = (m, max) =>
            {
                var g = new Grid { Tag = m };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
                string label = m.Name + (m.Kind == "disabled_mod" ? "  [DISABLED]" : "");
                var name = ToolTextV1514(label, 12, m.Kind == "disabled_mod" ? Brushes.Gray : Brushes.White);
                name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
                g.Children.Add(name);
                double frac = max > 0 ? Math.Max(0.01, (double)m.Size / max) : 0.01;
                var barGrid = new Grid { Margin = new Thickness(6, 2, 6, 2), Height = 12 };
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1 - frac), GridUnitType.Star) });
                var fill = new Border { Background = m.Kind == "disabled_mod" ? new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)) : new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE)), CornerRadius = new CornerRadius(3) };
                barGrid.Children.Add(fill);
                Grid.SetColumn(barGrid, 1); g.Children.Add(barGrid);
                var size = ToolTextV1514(StorageReportV1514.Fmt(m.Size), 12, Brushes.LightGray);
                size.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(size, 2); g.Children.Add(size);
                return g;
            };

            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) { status.Text = "Connect the Switch SD card to this PC to see storage usage."; drawBar(new StorageReportV1514()); return; }
                var rep = SdStorageV1514.Scan(root);
                drawBar(rep);
                list.Items.Add(new ListBoxItem { Content = "Total: " + StorageReportV1514.Fmt(rep.Total) + "    Used: " + StorageReportV1514.Fmt(Math.Max(0, rep.Total - rep.Free)) + "    Free: " + StorageReportV1514.Fmt(rep.Free), Foreground = Brushes.White, IsEnabled = false });
                var mods = SdStorageV1514.AllMods(root);
                list.Items.Add(new ListBoxItem { Content = "— All Smash mods, largest first (" + mods.Count + ") —", Foreground = Brushes.LightGray, IsEnabled = false });
                long max = mods.Count > 0 ? mods.Max(m => m.Size) : 0;
                foreach (var m in mods) list.Items.Add(new ListBoxItem { Content = modRow(m, max), Tag = m, Foreground = Brushes.White });
                junk = SdStorageV1514.FindJunk(root);
                list.Items.Add(new ListBoxItem { Content = "— Junk files found: " + junk.Count + " —", Foreground = Brushes.LightGray, IsEnabled = false });
                foreach (var j in junk)
                {
                    var row = new SdStorageV1514.StorageRowV161 { Kind = "junk", Name = j.Substring(root.TrimEnd('\\').Length).TrimStart('\\'), Path = j, Size = SdStorageV1514.ItemSize(j) };
                    list.Items.Add(new ListBoxItem { Content = "   " + row.Name + "   (" + StorageReportV1514.Fmt(row.Size) + ")", Tag = row, Foreground = Brushes.Khaki });
                }
            };
            Func<SdStorageV1514.StorageRowV161> selRow = () => { var li = list.SelectedItem as ListBoxItem; return li != null ? li.Tag as SdStorageV1514.StorageRowV161 : null; };

            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            btns.Children.Add(ToolBtnV1514("Refresh", refresh));
            btns.Children.Add(ToolBtnV1514("Clean Junk Files…", () =>
            {
                if (root.Length == 0 || junk.Count == 0) { status.Text = "No junk files to clean."; return; }
                if (!ConfirmV1514(win, "Delete " + junk.Count + " junk item(s)? Only old crash/fatal reports, .tmp/.bak leftovers and __MACOSX / ._* AppleDouble files. Saves, Nintendo/, emuMMC and mods are never touched.")) return;
                status.Text = SdStorageV1514.CleanJunk(root, junk);
                refresh();
                UpdateSdFreeIndicatorV1514();
            }));
            var delBtn = ToolBtnV1514("Delete Selected", () =>
            {
                var row = selRow();
                if (root.Length == 0 || row == null) { status.Text = "Select a mod or junk item in the list first."; return; }
                string reason;
                if (!SdStorageV1514.CanDeleteV161(root, row, out reason)) { status.Text = "Not deleted: " + reason; return; }
                string what = row.Kind == "junk" ? "junk item" : (row.Kind == "disabled_mod" ? "disabled mod folder" : "mod folder");
                if (!ConfirmV1514(win, "Delete the " + what + " '" + row.Name + "'?\n\nThis frees about " + StorageReportV1514.Fmt(row.Size) + ". This cannot be undone.")) return;
                status.Text = SdStorageV1514.DeleteV161(root, row);
                refresh();
                UpdateSdFreeIndicatorV1514();   // v1.6.1: toolbar SD free readout reflects the freed space
            });
            delBtn.Tag = "StorageDeleteSelectedV161";
            btns.Children.Add(delBtn);
            var openBtn = ToolBtnV1514("Open in Explorer", () =>
            {
                var row = selRow();
                if (row == null || string.IsNullOrEmpty(row.Path)) { status.Text = "Select a mod or junk item in the list first."; return; }
                if (StorageExplorerHookForTestV161 != null) { StorageExplorerHookForTestV161(row.Path); status.Text = "Opened " + row.Name + " in Explorer."; return; }
                try
                {
                    if (!File.Exists(row.Path) && !Directory.Exists(row.Path)) { status.Text = "Item no longer exists."; return; }
                    Process.Start("explorer.exe", "/select,\"" + row.Path + "\"");
                    status.Text = "Opened " + row.Name + " in Explorer.";
                }
                catch (Exception ex) { status.Text = "Could not open Explorer: " + ex.Message; }
            });
            openBtn.Tag = "StorageOpenExplorerV161";
            btns.Children.Add(openBtn);
            body.Children.Add(list);
            refresh();
            return win;
        }
        public static Action<string> StorageExplorerHookForTestV161;   // tests: capture Explorer launches instead of opening windows

        // ---------- 5. Health ----------
        internal Window BuildHealthDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("SD Health Check", 820, 480, out body);
            string root = ToolSdRootV1514();
            var list = ToolListV1514();
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) { list.Items.Add("Connect the Switch SD card to this PC to run the health check."); return; }
                foreach (var h in SdHealthV1514.Check(root))
                {
                    var tb = ToolTextV1514((h.Level == "ok" ? "✓ " : h.Level == "warn" ? "⚠ " : "✗ ") + h.Name + ": " + h.Detail, 12.5,
                        h.Level == "ok" ? Brushes.LightGreen : h.Level == "warn" ? Brushes.Orange : Brushes.Tomato);
                    list.Items.Add(tb);
                }
            };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            btns.Children.Add(ToolBtnV1514("Re-check", refresh));
            btns.Children.Add(ToolBtnV1514("Fix Archive Bits", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Clear the Archive attribute on atmosphere, bootloader, switch, ultimate, config and sept? The Nintendo folder is never touched.")) return;
                var res = ArchiveBitFixerV159.Fix(root);
                refresh();
            }));
            body.Children.Add(list);
            refresh();
            return win;
        }

        // ---------- 6. Dongle ----------
        internal Window BuildDongleDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("RCM Dongle Auto-Sync", 760, 420, out body);
            var list = ToolListV1514();
            var status = ToolTextV1514("Plug in your RCM dongle (RCMLoader One etc.) and click Scan for RCM Dongle.", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            List<RcmDongleV1514> found = new List<RcmDongleV1514>();
            Action scan = () =>
            {
                found = RcmDongleSyncV1514.Detect();
                list.Items.Clear();
                foreach (var d in found) list.Items.Add(d.Label + "   slots: " + string.Join(", ", d.Slots.ToArray()));
                status.Text = found.Count == 0 ? "No RCM dongle detected." : found.Count + " RCM dongle(s) detected.";
            };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            btns.Children.Add(ToolBtnV1514("Scan for RCM Dongle", scan));
            btns.Children.Add(ToolBtnV1514("Update RCM Dongle to Latest Hekate", () =>
            {
                if (found.Count == 0) scan();
                if (found.Count == 0) return;
                if (!ConfirmV1514(win, "Back up and replace the payload.bin in " + found[0].Root + " with the latest Hekate?")) return;
                string hekate = "";
                try { hekate = HekateFreshnessV158.EnsureLatestOrCached(null); } catch { }
                status.Text = RcmDongleSyncV1514.UpdateToHekate(found[0], hekate);
                scan();
            }));
            body.Children.Add(list);
            scan();
            return win;
        }
    }
}
