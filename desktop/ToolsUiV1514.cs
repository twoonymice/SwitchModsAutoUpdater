// v1.5.14: Tools menu UI for the six utility dialogs. One toolbar "Tools ▾" button keeps the header compact.
using System;
using System.Threading.Tasks;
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
        Button helpBtnV171;
        public Button HelpButtonForTestV171 { get { return helpBtnV171; } }
        public ContextMenu LastToolsMenuForTestV171, LastHelpMenuForTestV171;
        TextBlock sdFreeTextV1514;
        public Button ToolsButtonForTestV1514 { get { return toolsBtnV1514; } }
        public TextBlock SdFreeTextForTestV1514 { get { return sdFreeTextV1514; } }
        public Window LastToolDialogForTestV1514;
        public static Func<bool> ConfirmHookForTestV1514;   // tests: auto answer confirmation dialogs

        internal void AddToolsMenuV1514(Panel bar)
        {
            try
            {
                // v1.7.1: separate "Tools ▾" and "Help ▾" toolbar buttons, side by side (Eric: keep them separate).
                toolsBtnV1514 = MakeButton("Tools ▾", false, (s, e) => ShowToolsMenuV1514());
                toolsBtnV1514.Tag = "ToolsMenuButtonV171";
                toolsBtnV1514.ToolTip = "Tools: Sysmodule RAM Budget, Hekate Boot Menu Editor, Album importer, Smash & Mod Tools, Saves & Backup Tools. SD options live under SD Card Options in the header; RCM Dongle is a utility button.";
                helpBtnV171 = MakeButton("Help ▾", false, (s, e) => ShowHelpMenuV171());
                helpBtnV171.Tag = "HelpMenuButtonV170";
                helpBtnV171.ToolTip = "Help: Crash Logs, Power user diagnostics, Troubleshoot, Feedback.";
                sdFreeTextV1514 = MakeText("", 12, Muted);
                sdFreeTextV1514.VerticalAlignment = VerticalAlignment.Center;
                var sdPanel189 = BuildSdFreePanelV189();   // v1.8.9: dark/gray backing panel
                int idx = -1;
                for (int i = 0; i < bar.Children.Count; i++)
                {
                    var b = bar.Children[i] as Button;
                    if (b != null && Convert.ToString(b.Content) == "Backups…") { idx = i; break; }
                }
                if (idx >= 0) { bar.Children.Insert(idx + 1, toolsBtnV1514); bar.Children.Insert(idx + 2, helpBtnV171); bar.Children.Insert(idx + 3, sdPanel189); }
                else { bar.Children.Add(toolsBtnV1514); bar.Children.Add(helpBtnV171); bar.Children.Add(sdPanel189); }
                toolsBtnV1514.Margin = new Thickness(toolsBtnV1514.Margin.Left, toolsBtnV1514.Margin.Top, toolsBtnV1514.Margin.Right, ToolbarRowGapV1424);
                helpBtnV171.Margin = toolsBtnV1514.Margin;
                UpdateSdFreeIndicatorV1514();
            }
            catch { }
        }

        internal void UpdateSdFreeIndicatorV1514()
        {
            UpdateSdFreeTextV189();
            SyncSdFreePanelV189();
        }
        void UpdateSdFreeTextV189()
        {
            try
            {
                if (sdFreeTextV1514 == null) return;
                if (EmulatorModeV200.On) { sdFreeTextV1514.Text = ""; sdFreeTextV1514.ToolTip = null; lastSdFreeRootV161 = ActiveSdRootV154(); return; }   // v2.0.0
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
                    if (EmulatorModeV200.On) return;   // v2.0.0
                    if (key != lastSdFreeRootV161 || (sd && shown.Length == 0 && Directory.Exists(root)) || (!sd && shown.Length > 0))
                        UpdateSdFreeIndicatorV1514();
                }
                catch { }
            };
            sdFreeTimerV161.Start();
            Closed += (s, e) => { try { sdFreeTimerV161.Stop(); } catch { } };
        }

        public ContextMenu BuildToolsContextMenuForTestV166()
        {
            var cm = new ContextMenu();
            bool hasSd = ToolSdRootV1514().Length > 0;
            bool hasFtp = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Ftp;
            Action<string, Action, bool> add = (label, act, enabled) => { var mi = new MenuItem { Header = label, IsEnabled = enabled }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add("Crash Logs (Atmosphère crash decoder)…", () => ShowToolWindowV1514(BuildCrashLogsDialogV1514()), hasSd || hasFtp);
            add("Troubleshoot…", () => ShowToolWindowV1514(BuildTroubleshootHubDialogV166()), true);
            AddRound2ToolsV1514(cm);   // v1.5.14 round two tools + tray toggle
            AddV160ToolsMenu(cm);      // v1.6.6 grouped submenus
            return cm;
        }

        void ShowToolsMenuV1514()
        {
            var cm = BuildToolsOnlyContextMenuV171();   // v1.7.1: separate Tools dropdown
            LastToolsMenuForTestV171 = cm;
            cm.PlacementTarget = toolsBtnV1514;
            cm.IsOpen = true;
        }

        void ShowHelpMenuV171()
        {
            var cm = BuildHelpContextMenuV170();   // v1.7.1: separate Help dropdown
            LastHelpMenuForTestV171 = cm;
            cm.PlacementTarget = helpBtnV171;
            cm.IsOpen = true;
        }

        internal void ShowToolFromSettingsV166(Window w) { ShowToolWindowV1514(w); }
        internal void StartQuickInjectFromSettingsV166() { StartQuickInjectV158(); }
        internal void StartStandardHekateFromSettingsV166() { StartStandardHekateInjectV164(); }
        internal void OpenInjectPayloadDialogFromSettingsV166() { OpenInjectPayloadDialog(); }
        internal void TriggerSafeEjectFromSettingsV166() { if (EjectSdButtonForTestV154 != null && EjectSdButtonForTestV154.IsEnabled) EjectSdButtonForTestV154.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        internal void ApplyAppearancePrefsV166()
        {
            try
            {
                if (pageBgImage != null) pageBgImage.Opacity = UiPrefsV166.BgArtworkOpacity;
            }
            catch { }
        }

        void ShowToolWindowV1514(Window w)
        {
            if (w == null) return;
            LastToolDialogForTestV1514 = w;
            w.Owner = this;
            if (Program.SelfTestRunV1422) { w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.Opacity = 0; w.Show(); }
            else
            {
                // v1.7.36: modeless — main window stays usable; reopening focuses the existing window.
                foreach (Window open in Application.Current.Windows)
                    if (open != w && open.Title == w.Title && open.IsVisible) { open.Activate(); return; }
                w.WindowStartupLocation = WindowStartupLocation.CenterOwner; w.Show();
            }
        }

        // Local SD root if an SD card is connected, else "".
        internal string ToolSdRootV1514()
        {
            try
            {
                if (ToolRootOverrideForTestV1514 != null) return ToolRootOverrideForTestV1514;
                if (EmulatorModeV200.On) return Directory.Exists(EmulatorModeV200.Active.SdRoot) ? EmulatorModeV200.Active.SdRoot : "";   // v2.0.0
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
                ISwitchFs fs = OpenSwitchFunc()();
                if (!(fs is FtpFs) && !(fs is RemoteUsbFsV210)) { how = "No Switch SD card or Wi-Fi FTP connection."; return ""; }   // v2.1.0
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
                how = fs.Describe() + " (read-only copy)";
                return tmp;
            }
            catch (Exception ex) { how = "Could not read crash reports: " + ex.Message; return ""; }
        }

        internal Window BuildCrashLogsDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Crash Logs - Atmosphère Crash Decoder", 900, 560, out body);
            string how = "";
            string root = "";
            bool local = false;
            var head = ToolTextV1514("Click 'Run Scan' to look for crash and fatal reports.", 12.5, Brushes.LightGray);
            DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
            var reports = new List<CrashReportV1514>();
            LastCrashReportsForTestV1514 = reports;
            var status = ToolTextV1514("Click 'Run Scan' to scan your SD card for crash logs.", 12, Brushes.LightGray);
            status.Tag = "CrashScanStateV162";
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514();
            Action fillCrash = () =>
            {
                list.Items.Clear();
                foreach (var r in reports)
                {
                    var sp = new StackPanel();
                    sp.Children.Add(ToolTextV1514(r.Timestamp + "   " + r.CulpritName + "   [" + r.ErrorCode + "]", 13, Brushes.White));
                    sp.Children.Add(ToolTextV1514(r.ErrorText + "   (" + r.Source + "/" + r.FileName + ", Program ID " + r.TitleId + ")", 11.5, Brushes.LightGray));
                    list.Items.Add(new ListBoxItem { Content = sp, Tag = r, Foreground = Brushes.White });
                }
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            };
            Func<CrashReportV1514> sel = () => { var it = list.SelectedItem as ListBoxItem; return it != null ? it.Tag as CrashReportV1514 : null; };
            btns.Children.Add(ToolBtnV1514("Copy Crash Summary", () => { var r = sel(); if (r != null) { Clipboard.SetText(r.Summary()); status.Text = "Copied crash summary."; } }));
            var dis = ToolBtnV1514("Disable Culprit…", () =>
            {
                var r = sel(); if (r == null) return;
                if (!local) { status.Text = "Disable Culprit needs the SD card connected to this PC (Wi-Fi FTP view is read-only here)."; return; }
                if (r.CulpritKind != "sysmodule") { status.Text = r.CulpritName + " is not a disableable sysmodule."; return; }
                if (!ConfirmV1514(win, "Disable " + r.CulpritName + "?\n\nThis renames atmosphere/contents/" + r.TitleId + "/flags/boot2.flag to boot2.flag.disabled. You can re-enable it later.")) return;
                string croot = root;
                SdWriteGuardV162("Disabling crash culprit", () => { status.Text = CrashLogDecoderV1514.DisableCulpritLocal(croot, r); });
            });
            // v1.6.2: nothing is scanned until the user clicks Run Scan; the scan runs on a background thread.
            Button runCrash = null;
            runCrash = ProminentRunButtonV162(ToolBtnV1514("Run Scan", () =>
            {
                runCrash.IsEnabled = false;
                status.Text = "Scanning…";
                RunToolWorkAsyncV162(win, () =>
                {
                    string h;
                    string rt = CrashRootV1514(out h);
                    var reps = rt.Length > 0 ? CrashLogDecoderV1514.Scan(rt) : new List<CrashReportV1514>();
                    bool loc = ToolSdRootV1514().Length > 0;
                    return new object[] { h, rt, reps, loc };
                }, res =>
                {
                    how = (string)res[0]; root = (string)res[1]; reports = (List<CrashReportV1514>)res[2]; local = (bool)res[3];
                    LastCrashReportsForTestV1514 = reports;
                    head.Text = "Source: " + how;
                    fillCrash();
                    status.Text = reports.Count == 0 ? "No crash or fatal reports found." : reports.Count + " report(s), newest first.";
                    runCrash.IsEnabled = true;
                }, ex => { status.Text = "Scan failed: " + ex.Message; runCrash.IsEnabled = true; });
            }), "CrashRunScanV162");
            btns.Children.Insert(0, runCrash);
            btns.Children.Add(dis);
            body.Children.Add(list);
            win.Tag = "ToolLoadV162:idle";
            return win;
        }

        // ---------- 2. Fighter slots ----------
        // v1.6.9: index of the saved last-selected fighter in the dropdown, or 0 (first fighter) if none saved / not in this scan.
        bool fighterRestoringV169;   // v1.6.9: true while the saved fighter is being restored (don't rewrite the saved value)
        internal static int SavedFighterIndexV169(ComboBox combo)
        {
            try
            {
                string saved = (UiPrefsV166.LastFighterSlotsFighterV169 ?? "").Trim();
                if (saved.Length == 0 || combo == null) return 0;
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    var fc = combo.Items[i] as FighterChoiceV167;
                    if (fc != null && string.Equals(fc.Codename, saved, StringComparison.OrdinalIgnoreCase)) return i;
                }
            }
            catch { }
            return 0;
        }

        internal static string PendingFighterSlotsFighterV171 = "";   // v1.7.1: fighter to pre-select when Fighter Slots opens from Details

        // v1.7.1: select the requested fighter once the async fighter list is loaded (adds it if the scan did not list it).
        void SelectPendingFighterV171(ComboBox combo)
        {
            try
            {
                string want = (PendingFighterSlotsFighterV171 ?? "").Trim();
                if (want.Length == 0 || combo == null) return;
                PendingFighterSlotsFighterV171 = "";
                int idx = -1;
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    var fc = combo.Items[i] as FighterChoiceV167;
                    if (fc != null && string.Equals(fc.Codename, want, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                }
                if (idx < 0)
                {
                    var add = new FighterChoiceV167 { Codename = want, Name = FighterSlotsV1514.DisplayName(want) + " (" + want + ")" };
                    combo.Items.Add(add);
                    idx = combo.Items.Count - 1;
                }
                fighterRestoringV169 = true;
                try { combo.SelectedIndex = idx; } finally { fighterRestoringV169 = false; }
            }
            catch { }
        }

        internal Window BuildFighterSlotsDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Fighter Slots (c00–c07+)", 1100, 560, out body);
            string root = ToolSdRootV1514();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            top.Children.Add(ToolTextV1514("Fighter:", 13));
            var combo = new ComboBox { Width = 250, Margin = new Thickness(8, 0, 8, 4), Tag = "FighterSlotsFighterComboV171" };
            ApplyFighterStockIconsV167(combo, root);   // v1.6.7: stock icon left of each fighter name
            top.Children.Add(combo);
            var status = ToolTextV1514(root.Length == 0 ? "Connect the Switch SD card to this PC to view and change fighter slots." : "", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            status.TextWrapping = TextWrapping.Wrap;
            // v1.7.10: slot errors/warnings in prominent red bold.
            Action<string> setSlotStatusV1710 = msg =>
            {
                status.Text = msg ?? "";
                string m = msg ?? "";
                bool err = m.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0
                    || m.IndexOf("Could not", StringComparison.OrdinalIgnoreCase) >= 0
                    || m.IndexOf("WARNING", StringComparison.Ordinal) >= 0
                    || m.IndexOf("Errors:", StringComparison.Ordinal) >= 0;
                status.Foreground = err ? new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D)) : Brushes.LightGray;
                status.FontWeight = err ? FontWeights.Bold : FontWeights.Normal;
                status.FontSize = err ? 14 : 12;
            };
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var grid = new StackPanel { Orientation = Orientation.Horizontal };
            scroll.Content = grid;
            // v1.6.8: inline progress bar for slot moves / swaps
            var progPanelV168 = new StackPanel { Tag = "FighterSlotProgressPanelV168", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 4) };
            var progLabelV168 = ToolTextV1514("", 12, new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)));
            progLabelV168.Tag = "FighterSlotProgressLabelV168";
            var progBarV168 = new ProgressBar { Tag = "FighterSlotProgressBarV168", Height = 8, IsIndeterminate = true, Minimum = 0, Maximum = 100, Foreground = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)), Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x30)), BorderThickness = new Thickness(0), Margin = new Thickness(0, 3, 0, 0) };
            progPanelV168.Children.Add(progLabelV168);
            progPanelV168.Children.Add(progBarV168);
            DockPanel.SetDock(progPanelV168, Dock.Top); body.Children.Add(progPanelV168);
            fighterProgressPanelsV168.Remove(win); fighterProgressPanelsV168.Add(win, progPanelV168);
            win.Closed += (s2, e2) => { fighterProgressPanelsV168.Remove(win); };
            body.Children.Add(scroll);
            // v1.6.7: extra slots (c08+) support - add button + Wi-Fi Unsafe banner
            var addedExtraV167 = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
            var removedExtraV168 = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);   // v1.6.8: extra slots removed with the Remove button
            var addExtraBtnV167 = ToolBtnV1514("+ Add Extra Slot", () => { });
            addExtraBtnV167.Tag = "FighterAddExtraSlotV167";
            addExtraBtnV167.ToolTip = "Add the next extra costume slot (c08, c09, ...) for this fighter so mods can be dragged into it. Extra slots beyond c00-c07 are Wi-Fi Unsafe.";
            top.Children.Add(addExtraBtnV167);
            // v1.7.1: subtle muted hint right beside "+ Add Extra Slot" on the same row.
            var dragHintV171 = ToolTextV1514("Drag and drop mods to any slot", 12, Muted);
            dragHintV171.Tag = "FighterSlotsDragHintV171";
            dragHintV171.FontStyle = FontStyles.Italic;
            dragHintV171.VerticalAlignment = VerticalAlignment.Center;
            dragHintV171.Margin = new Thickness(4, 0, 8, 4);
            dragHintV171.TextWrapping = TextWrapping.NoWrap;
            top.Children.Add(dragHintV171);
            var extraBannerV167 = new Border { Tag = "FighterExtraSlotBannerV167", Background = new SolidColorBrush(Color.FromArgb(0x50, 0x7C, 0x3A, 0xED)), BorderBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0x84, 0xFC)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 2, 0, 6), Visibility = Visibility.Collapsed };
            var extraBannerTextV167 = ToolTextV1514("", 12, new SolidColorBrush(Color.FromRgb(0xF5, 0xD0, 0xFE)));
            extraBannerTextV167.TextWrapping = TextWrapping.Wrap;
            extraBannerV167.Child = extraBannerTextV167;
            DockPanel.SetDock(extraBannerV167, Dock.Top); body.Children.Add(extraBannerV167);
            var extraPluginsV167 = ExtraSlotsV167.DetectExtraSlotPlugins(root);
            var fighters = new List<string>();   // v1.6.2: loaded asynchronously after the window is shown
            foreach (var f in fighters) { var fcV167 = new FighterChoiceV167 { Codename = f, Name = FighterSlotsV1514.DisplayName(f) + " (" + f + ")" }; combo.Items.Add(fcV167); LoadFighterStockIconV167(fcV167, root); }   // v1.6.7 stock icon
            Action rebuild = null;
            rebuild = () =>
            {
                grid.Children.Clear();
                var ci = combo.SelectedItem as FighterChoiceV167; if (ci == null) return;
                string fighter = ci.Codename;
                var all = FighterSlotsV1514.ScanAll(root);
                // v1.6.7: base slots c00-c07, then detected extra slots (folders + config.json) and user-added extra slots.
                var slotListV167 = FighterSlotsV1514.SlotsFor(all, fighter).Where(x => !ExtraSlotsV167.IsExtra(x)).ToList();
                var extrasV167 = new SortedSet<string>(ExtraSlotsV167.ExtraSlotsFor(root, all, fighter), StringComparer.OrdinalIgnoreCase);
                SortedSet<string> addedForFighterV167;
                if (addedExtraV167.TryGetValue(fighter, out addedForFighterV167)) extrasV167.UnionWith(addedForFighterV167);
                HashSet<string> removedForFighterV168;
                if (removedExtraV168.TryGetValue(fighter, out removedForFighterV168))
                    extrasV167.RemoveWhere(x => removedForFighterV168.Contains(x) && FighterSlotsV1514.SummarizeSlot(all, fighter, x).Entries.Count == 0);
                slotListV167.AddRange(extrasV167);
                bool anyExtraV167 = extrasV167.Count > 0 || (extraPluginsV167.Count > 0 && removedForFighterV168 == null);
                extraBannerV167.Visibility = anyExtraV167 ? Visibility.Visible : Visibility.Collapsed;
                extraBannerTextV167.Text = "⚠ Wi-Fi Unsafe: extra costume slots beyond c00–c07" + (extraPluginsV167.Count > 0 ? " (extra-slot plugin detected: " + string.Join(", ", extraPluginsV167.ToArray()) + ")" : "") + " can cause online desyncs or matchmaking issues. Stick to c00–c07 for Wi-Fi-safe play.";
                foreach (var slot in slotListV167)
                {
                    bool extraV167 = ExtraSlotsV167.IsExtra(slot);
                    var col = new Border { Width = extraV167 ? 136 : 124, Margin = new Thickness(3), Padding = new Thickness(6), Background = extraV167 ? new SolidColorBrush(Color.FromArgb(0x90, 0x3B, 0x1D, 0x5E)) : new SolidColorBrush(Color.FromArgb(0x90, 0x1E, 0x22, 0x2C)), CornerRadius = new CornerRadius(6) };
                    if (extraV167) { col.BorderBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0x84, 0xFC)); col.BorderThickness = new Thickness(2); }
                    var sp = new StackPanel();
                    var slotHeaderV168 = new DockPanel { LastChildFill = true };
                    if (extraV167)
                    {
                        string rmFighterV168 = fighter, rmSlotV168 = slot;
                        // v1.6.8: ask for confirmation first; occupied slots are never removed (mods are never deleted).
                        Action<string> removeSlotV168 = why =>
                        {
                            HashSet<string> rs;
                            if (!removedExtraV168.TryGetValue(rmFighterV168, out rs)) { rs = new HashSet<string>(StringComparer.OrdinalIgnoreCase); removedExtraV168[rmFighterV168] = rs; }
                            rs.Add(rmSlotV168);
                            SortedSet<string> aset;
                            if (addedExtraV167.TryGetValue(rmFighterV168, out aset)) aset.Remove(rmSlotV168);
                            setSlotStatusV1710(why);
                            rebuild();
                        };
                        var rmBtnV168 = ToolBtnV1514("\u2715", () =>
                        {
                            var nowAll = FighterSlotsV1514.ScanAll(root);
                            var occNow = FighterSlotsV1514.SummarizeSlot(nowAll, rmFighterV168, rmSlotV168).Entries;
                            if (occNow.Count > 0)
                            {
                                // v1.6.8: occupied extra slot -> dialog offering move-out, delete, or cancel.
                                var targets = new List<string>();
                                for (int i = 0; i < 8; i++) targets.Add("c0" + i);
                                foreach (var x in FighterSlotsV1514.SlotsFor(nowAll, rmFighterV168).Concat(ExtraSlotsV167.ExtraSlotsFor(root, nowAll, rmFighterV168)))
                                    if (!targets.Contains(x.ToLowerInvariant()) && !string.Equals(x, rmSlotV168, StringComparison.OrdinalIgnoreCase)) targets.Add(x.ToLowerInvariant());
                                SortedSet<string> addSetX;
                                if (addedExtraV167.TryGetValue(rmFighterV168, out addSetX)) foreach (var x in addSetX) if (!targets.Contains(x) && !string.Equals(x, rmSlotV168, StringComparison.OrdinalIgnoreCase)) targets.Add(x);
                                string choice, target;
                                ShowOccupiedExtraSlotDialogV168(win, rmFighterV168, rmSlotV168, occNow, targets, out choice, out target);
                                if (choice == "move")
                                {
                                    string tgt = target;
                                    var mods = occNow.ToList();
                                    RunFighterSlotWorkV168(win, "Moving " + mods.Count + " mod(s) from " + rmSlotV168 + " \u2192 " + tgt + "\u2026",
                                        () => { var msgs = new List<string>(); foreach (var m in mods) msgs.Add(FighterSlotsV167.MoveModToSlot(root, m, tgt)); return msgs; },
                                        msgs =>
                                        {
                                            bool allMoved = mods.Count > 0 && FighterSlotsV1514.SummarizeSlot(FighterSlotsV1514.ScanAll(root), rmFighterV168, rmSlotV168).Entries.Count == 0;
                                            if (!allMoved) { setSlotStatusV1710( "Could not move every mod out of " + rmSlotV168 + ": " + string.Join(" ", msgs.ToArray())); rebuild(); return; }
                                            removeSlotV168("Moved " + string.Join(", ", mods.Select(x => x.ModName).ToArray()) + " from " + rmSlotV168 + " to " + tgt + " and removed extra slot " + rmSlotV168 + ".");
                                            var enabled = FighterSlotsV167.EnabledInSlot(root, rmFighterV168, tgt);
                                            if (enabled.Count >= 2)
                                            {
                                                var movedEntry = mods.FirstOrDefault(x => x.Enabled) ?? mods[0];
                                                var dd = new FighterSlotDragDataV167 { Root = root, Fighter = rmFighterV168, Slot = rmSlotV168, ModName = movedEntry.ModName, ModPath = movedEntry.ModPath, Enabled = movedEntry.Enabled };
                                                ShowSlotConflictDialogV167(win, root, dd, tgt, enabled, setSlotStatusV1710, () => rebuild());
                                            }
                                        },
                                        ex => { setSlotStatusV1710("Move failed: " + ex.Message); });
                                }
                                else if (choice == "delete")
                                {
                                    var mods = occNow.ToList();
                                    RunFighterSlotWorkV168(win, "Removing " + mods.Count + " mod(s) from " + rmSlotV168 + "\u2026",
                                        () => { var msgs = new List<string>(); var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var m in mods) if (done.Add(m.ModPath)) msgs.Add(FighterSlotsV1514.Uninstall(m, root)); return msgs; },
                                        msgs =>
                                        {
                                            bool gone = FighterSlotsV1514.SummarizeSlot(FighterSlotsV1514.ScanAll(root), rmFighterV168, rmSlotV168).Entries.Count == 0;
                                            if (!gone) { setSlotStatusV1710( "Could not remove every mod from " + rmSlotV168 + ": " + string.Join(" ", msgs.ToArray())); rebuild(); return; }
                                            removeSlotV168("Removed " + string.Join(", ", mods.Select(x => x.ModName).Distinct().ToArray()) + " from the SD card (moved to the app's backups folder) and removed extra slot " + rmSlotV168 + ".");
                                        },
                                        ex => { setSlotStatusV1710("Delete failed: " + ex.Message); });
                                }
                                else
                                {
                                    ExtraSlotRemoveRefusalsV168++;
                                    status.Text = "Extra slot " + rmSlotV168 + " was not removed. It still contains " + occNow.Count + " mod(s) (" + string.Join(", ", occNow.Select(x => x.ModName).ToArray()) + ").";
                                }
                                return;
                            }
                            if (!ConfirmRemoveExtraSlotV168(win, rmSlotV168)) { status.Text = "Extra slot " + rmSlotV168 + " was not removed."; return; }
                            removeSlotV168("Removed empty extra slot " + rmSlotV168 + " for " + FighterSlotsV1514.DisplayName(rmFighterV168) + ".");
                        });
                        rmBtnV168.Tag = "FighterExtraSlotRemoveV168:" + slot;
                        rmBtnV168.FontSize = 12; rmBtnV168.FontWeight = FontWeights.Bold; rmBtnV168.MinWidth = 22;
                        rmBtnV168.Padding = new Thickness(4, 0, 4, 0);
                        rmBtnV168.Margin = new Thickness(4, 0, 0, 0);
                        rmBtnV168.ToolTip = "Remove this empty extra slot from the list. Slots that still contain mods must be emptied first; no SD card files are deleted.";
                        DockPanel.SetDock(rmBtnV168, Dock.Right);
                        slotHeaderV168.Children.Add(rmBtnV168);
                    }
                    slotHeaderV168.Children.Add(ToolTextV1514(slot, 14, extraV167 ? new SolidColorBrush(Color.FromRgb(0xE9, 0xD5, 0xFF)) : Brushes.White));
                    sp.Children.Add(slotHeaderV168);
                    if (extraV167)
                    {
                        var exBadge = new Border { Tag = "FighterExtraSlotBadgeV167", Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x3A, 0xED)), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = ToolTextV1514("EXTRA SLOT", 10, Brushes.White) };
                        sp.Children.Add(exBadge);
                        var wifiBadge = new Border { Tag = "FighterExtraSlotWifiUnsafeV167", Background = new SolidColorBrush(Color.FromArgb(0x60, 0xF5, 0x9E, 0x0B)), BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = ToolTextV1514("⚠ Wi-Fi Unsafe", 10, new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A))) };
                        wifiBadge.ToolTip = "Extra slots beyond c00-c07 are Wi-Fi unsafe and can cause online desyncs or matchmaking issues.";
                        sp.Children.Add(wifiBadge);
                    }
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
                        var thumb = ModThumbnailsV161.MakeBox(e.ModPath, e.ModName, 44, 44, "★", "FighterSlotThumbV161", false, fighter, slot, true);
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
                        var row = new WrapPanel();
                        var ee = e; string ss = slot;
                        var swap = ToolBtnV1514("Swap…", () =>
                        {
                            string target = PromptSlotV1514(win, ss);
                            if (target == null) return;
                            if (!ConfirmV1514(win, "Swap " + FighterSlotsV1514.DisplayName(fighter) + " " + ss + " <-> " + target + "?")) return;
                            string swapTargetV168 = target;
                            RunFighterSlotWorkV168(win, "Swapping " + FighterSlotsV1514.DisplayName(fighter) + " " + ss + " \u2194 " + swapTargetV168 + "\u2026",
                                () => FighterSlotsV1514.SwapSlots(root, fighter, ss, swapTargetV168,
                                    phase => { try { win.Dispatcher.BeginInvoke(new Action(() => SetFighterSlotProgressV168(win, true, "Swapping " + FighterSlotsV1514.DisplayName(fighter) + " " + ss + " \u2194 " + swapTargetV168 + " \u2014 " + phase))); } catch { } }),
                                msg => { setSlotStatusV1710(msg); rebuild(); },
                                ex => { setSlotStatusV1710("Swap failed: " + ex.Message); });
                        });
                        swap.FontSize = 10.5;   // v1.7.80: added after the toggle (positions swapped)
                        var tog = ToolBtnV1514(e.Enabled && !e.InDisabledFolder ? "Disable" : "Enable", () => { SdWriteGuardV162("Toggling fighter slot mod", () => { setSlotStatusV1710(FighterSlotsV1514.SetEnabled(ee, !ee.Enabled, root)); PublishExternalV2121(root, "toggle", ee.ModName); }); rebuild(); });
                        tog.FontSize = 10.5;
                        StyleFighterSlotToggleV170(tog, e.Enabled);   // v1.7.0: colored enabled/disabled slot toggle
                        row.Children.Add(tog);
                        row.Children.Add(swap);   // v1.7.80: Enable/Disable now before Swap…
                        var loc = ToolBtnV1514("Open", () =>
                        {
                            try
                            {
                                if (Directory.Exists(ee.ModPath))
                                    System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + ee.ModPath + "\"");
                                else
                                    setSlotStatusV1710("Could not locate " + ee.ModName + ": folder not found at " + ee.ModPath);
                            }
                            catch (Exception ex) { setSlotStatusV1710("Could not locate " + ee.ModName + ": " + ex.Message); }
                        });
                        loc.FontSize = 10.5;
                        loc.ToolTip = "Open this mod's folder in File Explorer";
                        row.Children.Add(loc);
                        var un = ToolBtnV1514("Uninstall", () => { if (ConfirmV1514(win, "Uninstall " + ee.ModName + "? It is moved to a backup folder, not deleted.")) { SdWriteGuardV162("Uninstalling fighter slot mod", () => { status.Text = FighterSlotsV1514.Uninstall(ee, root); }); rebuild(); } });
                        un.FontSize = 10.5; row.Children.Add(un);
                        // v1.6.7: whole mod card is draggable (except buttons / thumbnail), grip handle on the right, thumbnail click = lightbox.
                        var menuBtn = ToolBtnV1514("\u2630", () => OpenModMenuV1780(win, RowForSlotModV1780(ee), ee, () => rebuild(), false));
                        menuBtn.ToolTip = "More options: details, gallery and all mod actions";
                        menuBtn.Tag = "FighterSlotMenuV1780";
                        sp.Children.Add(BuildFighterSlotCardV167(win, root, fighter, ss, ee, thumb, labels, row, setSlotStatusV1710, () => rebuild(), menuBtn));
                    }
                    col.Child = sp;
                    AttachFighterSlotDropTargetV167(win, col, root, fighter, slot, stateText, setSlotStatusV1710, () => rebuild());   // v1.6.7
                    grid.Children.Add(col);
                }
            };
            addExtraBtnV167.Click += (s, e) =>
            {
                var ci = combo.SelectedItem as FighterChoiceV167; if (ci == null) return;
                if (!ConfirmAddExtraSlotV168(win)) { status.Text = "Extra slot not added."; return; }   // v1.6.8: Wi-Fi Unsafe warning first
                string fighter = ci.Codename;
                var all = FighterSlotsV1514.ScanAll(root);
                int max = 7;
                foreach (var x in FighterSlotsV1514.SlotsFor(all, fighter)) max = Math.Max(max, ExtraSlotsV167.SlotIndex(x));
                foreach (var x in ExtraSlotsV167.ExtraSlotsFor(root, all, fighter)) max = Math.Max(max, ExtraSlotsV167.SlotIndex(x));
                SortedSet<string> set;
                if (!addedExtraV167.TryGetValue(fighter, out set)) { set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase); addedExtraV167[fighter] = set; }
                foreach (var x in set) max = Math.Max(max, ExtraSlotsV167.SlotIndex(x));
                string next = ExtraSlotsV167.SlotName(max + 1);
                set.Add(next);
                HashSet<string> rsetV168;
                if (removedExtraV168.TryGetValue(fighter, out rsetV168)) rsetV168.Remove(next);
                status.Text = "Added extra slot " + next + " for " + FighterSlotsV1514.DisplayName(fighter) + ". Drag a mod into it to use it. Extra slots are Wi-Fi Unsafe.";
                rebuild();
            };
            ComboBox arcFighterComboV166;
            top.Children.Insert(0, BuildArcWorkspaceBarV166(win, root, key => rebuild(), out arcFighterComboV166));
            combo.SelectionChanged += (s, e) =>
            {
                // v1.6.9: remember the fighter the user picked (persisted in ui_prefs.json).
                try { var selV169 = combo.SelectedItem as FighterChoiceV167; if (!fighterRestoringV169 && selV169 != null && !string.IsNullOrEmpty(selV169.Codename)) UiPrefsV166.LastFighterSlotsFighterV169 = selV169.Codename; } catch { }
                rebuild();
            };
            // v1.6.2: open instantly; scan the fighter list on a background thread after the window is rendered.
            if (root.Length > 0)
            {
                LoadAfterRenderV162(win, status, "Loading…", () =>
                {
                    status.Text = "Loading…";
                    RunToolWorkAsyncV162(win, () => FighterSlotsV1514.Fighters(root), fs =>
                    {
                        fighters = fs;
                        foreach (var f in fighters) { var fcV167 = new FighterChoiceV167 { Codename = f, Name = FighterSlotsV1514.DisplayName(f) + " (" + f + ")" }; combo.Items.Add(fcV167); LoadFighterStockIconV167(fcV167, root); }   // v1.6.7 stock icon
                        status.Text = fighters.Count + " fighter(s) with slot mods.";
                        if (combo.Items.Count > 0) { fighterRestoringV169 = true; try { combo.SelectedIndex = SavedFighterIndexV169(combo); } finally { fighterRestoringV169 = false; } }   // v1.6.9: restore last-selected fighter, else first
                        SelectPendingFighterV171(combo);   // v1.7.1: "Open in Slot Manager" from the Details modal
                        win.Tag = "ToolLoadV162:ready";
                    }, ex => { status.Text = "Could not load fighter slots: " + ex.Message; win.Tag = "ToolLoadV162:ready"; });
                });
            }
            else { SelectPendingFighterV171(combo); win.Tag = "ToolLoadV162:ready"; }   // v1.7.1: still honour "Open in Slot Manager" pre-selection without an SD card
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
                SdWriteGuardV162("Installing loadout", () => { status.Text = LoadoutV1514.InstallMissing(root, preview); });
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

            bool scannedStorageV162 = false;
            object[] preScannedV162 = null;
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) { status.Text = "Connect the Switch SD card to this PC to see storage usage."; drawBar(new StorageReportV1514()); return; }
                var pre = preScannedV162; preScannedV162 = null;
                var rep = pre != null ? (StorageReportV1514)pre[0] : SdStorageV1514.Scan(root);
                drawBar(rep);
                list.Items.Add(new ListBoxItem { Content = "Total: " + StorageReportV1514.Fmt(rep.Total) + "    Used: " + StorageReportV1514.Fmt(Math.Max(0, rep.Total - rep.Free)) + "    Free: " + StorageReportV1514.Fmt(rep.Free), Foreground = Brushes.White, IsEnabled = false });
                var mods = pre != null ? (List<SdStorageV1514.StorageRowV161>)pre[1] : SdStorageV1514.AllMods(root);
                list.Items.Add(new ListBoxItem { Content = "— All Smash mods, largest first (" + mods.Count + ") —", Foreground = Brushes.LightGray, IsEnabled = false });
                long max = mods.Count > 0 ? mods.Max(m => m.Size) : 0;
                foreach (var m in mods) list.Items.Add(new ListBoxItem { Content = modRow(m, max), Tag = m, Foreground = Brushes.White });
                junk = pre != null ? (List<string>)pre[2] : SdStorageV1514.FindJunk(root);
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
            // v1.6.2: storage is scanned only when the user clicks Run Scan (background thread, window stays responsive).
            Button runStorage = null;
            Action startStorageScan = () =>
            {
                runStorage.IsEnabled = false;
                status.Text = "Scanning…";
                RunToolWorkAsyncV162(win, () =>
                {
                    if (root.Length == 0 || !Directory.Exists(root)) return null;
                    return new object[] { SdStorageV1514.Scan(root), SdStorageV1514.AllMods(root), SdStorageV1514.FindJunk(root) };
                }, res =>
                {
                    preScannedV162 = res;
                    refresh();
                    runStorage.IsEnabled = true;
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { status.Text = "Scan failed: " + ex.Message; runStorage.IsEnabled = true; win.Tag = "ToolLoadV162:ready"; });
            };
            runStorage = ProminentRunButtonV162(ToolBtnV1514("Run Scan", () => { scannedStorageV162 = true; startStorageScan(); }), "StorageRunScanV162");
            btns.Children.Add(runStorage);
            btns.Children.Add(ToolBtnV1514("Refresh", () => { if (!scannedStorageV162) { scannedStorageV162 = true; } startStorageScan(); }));
            btns.Children.Add(ToolBtnV1514("Clean Junk Files…", () =>
            {
                if (root.Length == 0 || junk.Count == 0) { status.Text = "No junk files to clean."; return; }
                if (!ConfirmV1514(win, "Delete " + junk.Count + " junk item(s)? Only old crash/fatal reports, .tmp/.bak leftovers and __MACOSX / ._* AppleDouble files. Saves, Nintendo/, emuMMC and mods are never touched.")) return;
                SdWriteGuardV162("Cleaning junk files", () => { status.Text = SdStorageV1514.CleanJunk(root, junk); });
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
                SdWriteGuardV162("Deleting SD item", () => { status.Text = SdStorageV1514.DeleteV161(root, row); });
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
            // v1.6.2: open instantly in a ready state; the user chooses when to scan.
            drawBar(new StorageReportV1514());
            status.Text = root.Length == 0 ? "Connect the Switch SD card to this PC to see storage usage." : "Click 'Run Scan' to scan your SD card storage.";
            win.Tag = "ToolLoadV162:idle";
            return win;
        }
        public static Action<string> StorageExplorerHookForTestV161;   // tests: capture Explorer launches instead of opening windows

        // ---------- 5. Health ----------
        public Button HealthRunButtonForTestV162, HealthRepairButtonForTestV162, HealthFixArchiveButtonForTestV162;
        public ListBox HealthListForTestV162;
        public string LastRepairSummaryForTestV162 = "";
        public static Func<string, bool> RepairConfirmHookForTestV162;   // tests: auto-answer the Scan & Repair confirmation

        internal Window BuildHealthDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("SD Health Check", 860, 520, out body);
            string root = ToolSdRootV1514();
            var list = ToolListV1514();
            HealthListForTestV162 = list;
            var status = ToolTextV1514("", 12, Brushes.LightGray);
            status.Tag = "HealthStatusV162";
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);

            Action<List<HealthItemV1514>> show = items =>
            {
                list.Items.Clear();
                foreach (var h in items)
                {
                    var tb = ToolTextV1514((h.Level == "ok" ? "✓ " : h.Level == "warn" ? "⚠ " : "✗ ") + h.Name + ": " + h.Detail, 12.5,
                        h.Level == "ok" ? Brushes.LightGreen : h.Level == "warn" ? Brushes.Orange : Brushes.Tomato);
                    list.Items.Add(tb);
                }
            };

            Button runBtn = null, fixBtn = null, repairBtn = null, emuGuideBtn = null;
            Action<string> setBusyUi = t =>
            {
                status.Text = t;
                bool busyNow = t.Length > 0 && (t.StartsWith("Checking") || t.StartsWith("Fixing") || t.StartsWith("Repairing"));
                if (runBtn != null) runBtn.IsEnabled = !busyNow;
                if (fixBtn != null) fixBtn.IsEnabled = !busyNow;
                if (repairBtn != null) repairBtn.IsEnabled = !busyNow;
            };
            // v1.6.2: the check runs on a background thread only when the user asks for it.
            Action refresh = () =>
            {
                if (root.Length == 0 || !Directory.Exists(root))
                {
                    list.Items.Clear();
                    list.Items.Add("Connect the Switch SD card to this PC to run the health check.");
                    return;
                }
                setBusyUi("Checking…");
                string r0 = root;
                RunToolWorkAsyncV162(win, () =>
                {
                    var items = SdHealthV1514.Check(r0);
                    items.Add(SdVolumeHealthV162.CheckDirtyBit(r0));   // v1.6.2: read-only Windows dirty-bit check
                    return items;
                }, items =>
                {
                    show(items);
                    bool emuIssue = items.Any(h => h.Level != "ok" && (((h.Name ?? "").IndexOf("emuMMC", StringComparison.OrdinalIgnoreCase) >= 0) || ((h.Detail ?? "").IndexOf("emuMMC", StringComparison.OrdinalIgnoreCase) >= 0)));
                    if (emuGuideBtn != null) emuGuideBtn.Visibility = emuIssue ? Visibility.Visible : Visibility.Collapsed;
                    int warn = items.Count(h => h.Level != "ok");
                    setBusyUi("");
                    status.Text = "Health check finished: " + items.Count + " check(s), " + warn + " warning(s)/issue(s).";
                    win.Tag = "ToolLoadV162:ready";
                }, ex => { setBusyUi(""); status.Text = "Health check failed: " + ex.Message; win.Tag = "ToolLoadV162:ready"; });
            };

            var btns = new WrapPanel();
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            runBtn = ProminentRunButtonV162(ToolBtnV1514("Run Health Check", refresh), "HealthRunCheckV162");
            btns.Children.Add(runBtn);
            fixBtn = ToolBtnV1514("Fix Archive Bits", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Clear the Archive attribute on atmosphere, bootloader, switch, ultimate, config and sept? The Nintendo folder is never touched.")) return;
                setBusyUi("Fixing…");
                RunFixArchiveBitsAsyncV162(win, root, "SD Health Check", res =>
                {
                    if (!win.IsLoaded) return;
                    setBusyUi("");
                    status.Text = res.Message + (res.Errors.Count > 0 ? " (" + res.Errors.Count + " error(s))" : "") + ". Re-running health check…";
                    refresh();   // v1.6.2: re-run the health check asynchronously when done
                });
            });
            fixBtn.Tag = "HealthFixArchiveV162";
            btns.Children.Add(fixBtn);
            repairBtn = ToolBtnV1514("Scan & Repair SD", () =>
            {
                string reason;
                if (root.Length == 0) { status.Text = "Connect the Switch SD card to this PC to scan and repair it."; return; }
                if (!SdVolumeHealthV162.IsSafeRemovableDriveForRepair(root, out reason))
                {
                    status.Text = "Scan & Repair SD is not available: " + reason;
                    LastRepairSummaryForTestV162 = status.Text;
                    return;
                }
                string letter = SdVolumeHealthV162.DriveLetterRoot(root).Substring(0, 2);
                string msg = "Run Windows Check Disk (chkdsk " + letter + " /f) on the Switch SD drive " + letter + "?\n\nThis scans the SD card file system and repairs errors it finds. The drive may be briefly locked while it runs. Do not unplug the SD card until it finishes.";
                bool yes = RepairConfirmHookForTestV162 != null ? RepairConfirmHookForTestV162(msg) : ConfirmV1514(win, msg);
                if (!yes) return;
                setBusyUi("Repairing…");
                RunScanAndRepairAsyncV162(win, root, summary =>
                {
                    if (!win.IsLoaded) return;
                    LastRepairSummaryForTestV162 = summary;
                    setBusyUi("");
                    status.Text = summary.Replace("\n", "  ") + "  Re-running health check…";
                    refresh();
                });
            });
            repairBtn.Tag = "HealthScanRepairV162";
            repairBtn.ToolTip = "Run Windows Check Disk (chkdsk /f) on the Switch SD card to clear the dirty bit / 'Full Repair Needed' warning.";
            btns.Children.Add(repairBtn);
            body.Children.Add(list);
            // v1.6.2: open immediately in a clean ready state; nothing is scanned until the user clicks Run Health Check.
            list.Items.Add(root.Length == 0 ? "Connect the Switch SD card to this PC, then click 'Run Health Check'." : "Click 'Run Health Check' to scan your SD card.");
            status.Text = root.Length == 0 ? "" : "Ready. The health check has not run yet.";
            win.Tag = "ToolLoadV162:idle";
            emuGuideBtn = ToolBtnV1514("Create emuMMC Guide…", () => ShowToolWindowV1514(BuildCreateEmuMmcWalkthroughV166()));
            emuGuideBtn.Tag = "HealthCreateEmuMmcBtnV166";
            emuGuideBtn.Visibility = Visibility.Collapsed;
            emuGuideBtn.Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x5E, 0xA8));
            emuGuideBtn.Foreground = Brushes.White;
            emuGuideBtn.FontWeight = FontWeights.SemiBold;
            btns.Children.Add(emuGuideBtn);
            HealthCreateEmuMmcButtonForTestV166 = emuGuideBtn;
            HealthRunButtonForTestV162 = runBtn; HealthRepairButtonForTestV162 = repairBtn; HealthFixArchiveButtonForTestV162 = fixBtn;
            return win;
        }

        // ---------- 6. Dongle ----------
        public Button HealthCreateEmuMmcButtonForTestV166;
        public CheckBox DongleAutoSyncCheckForTestV162;
        public List<CheckBox> DongleSlotChecksForTestV162;
        public Action DongleScanActionForTestV162;
        public static Action<string> DongleExplorerHookForTestV162;
        public static Func<string> DongleCustomPayloadPickerHookForTestV166;
        internal Window BuildDongleDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("RCM Dongle Manager", 900, 580, out body);
            var list = ToolListV1514();
            list.Tag = "DongleSlotListV162";

            // Inline scanning progress bar (top)
            var scanBarPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 6), Tag = "DongleScanPanelV166" };
            var scanBarLabel = ToolTextV1514("Scanning for RCM dongle…", 12, Brushes.LightSkyBlue);
            scanBarLabel.Tag = "DongleScanLabelV166";
            var scanProgress = new ProgressBar { IsIndeterminate = true, Height = 5, Margin = new Thickness(0, 3, 0, 0), Tag = "DongleScanProgressV166" };
            scanBarPanel.Children.Add(scanBarLabel);
            scanBarPanel.Children.Add(scanProgress);
            DockPanel.SetDock(scanBarPanel, Dock.Top);
            body.Children.Add(scanBarPanel);

            var status = ToolTextV1514("Scanning for RCM dongle…", 12, Brushes.LightGray);
            DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);

            List<RcmDongleV1514> found = new List<RcmDongleV1514>();
            var slotChecks = new List<CheckBox>();
            var slotRows = new List<DongleSlotV162>();
            Action saveSlotSelection = () => DongleAutoSyncSettingV162.SaveSlots(slotChecks.Where(c => c.IsChecked == true).Select(c => Convert.ToString(c.Tag)).ToList());

            Action renderDongles = null;
            Action runScanAsync = null;

            renderDongles = () =>
            {
                list.Items.Clear(); slotChecks.Clear(); slotRows.Clear();
                dongleRowStatusV167.Clear();   // v1.6.7
                foreach (var d in found)
                {
                    list.Items.Add(new ListBoxItem { Content = d.Label, IsEnabled = false, Foreground = Brushes.LightGray });
                    string dRoot = d.Root;
                    foreach (var slot in DongleSlotsV162.ListSlots(dRoot))
                    {
                        var sl = slot;
                        string payloadPath = Path.Combine(sl.Path, "payload.bin");
                        var detected = sl.HasPayload ? PayloadFingerprintV166.InspectFile(payloadPath) : new PayloadInfoV166();
                        string assigned = DongleSlotTargetsV166.GetTarget(sl.Name);
                        string effTarget = DongleSlotTargetsV166.ResolveEffectiveTarget(sl.Name, detected);
                        bool updatable = DongleSlotTargetsV166.IsUpdatableTarget(effTarget);

                        var rowDock = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 2, 4, 2), Tag = "DongleSlotRowV166:" + sl.Name };
                        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                        var changeBtn = ToolBtnV1514("Change Payload…", () =>
                        {
                            var cm = new ContextMenu();
                            Action<string, string> addChoice = (hdr, targ) =>
                            {
                                var mi = new MenuItem { Header = hdr, IsCheckable = true, IsChecked = string.Equals(assigned, targ, StringComparison.OrdinalIgnoreCase) };
                                mi.Click += (s2, e2) => { DongleSlotTargetsV166.SetTarget(sl.Name, targ); renderDongles(); status.Text = sl.Name + " target set to " + DongleSlotTargetsV166.DescribeTarget(targ) + "."; };
                                cm.Items.Add(mi);
                            };
                            addChoice("Hekate (Latest)", DongleSlotTargetsV166.TargetHekate);
                            addChoice("Fusee (Atmosphère Latest)", DongleSlotTargetsV166.TargetFusee);
                            var customMi = new MenuItem { Header = "Custom .bin…" };
                            customMi.Click += (s2, e2) =>
                            {
                                string picked = "";
                                if (DongleCustomPayloadPickerHookForTestV166 != null) picked = DongleCustomPayloadPickerHookForTestV166() ?? "";
                                else
                                {
                                    var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select custom payload .bin for " + sl.Name, Filter = "Payload files (*.bin)|*.bin|All files (*.*)|*.*", CheckFileExists = true };
                                    if (dlg.ShowDialog() == true) picked = dlg.FileName;
                                }
                                if (picked.Length > 0) { DongleSlotTargetsV166.SetTarget(sl.Name, DongleSlotTargetsV166.TargetCustomPrefix + picked); renderDongles(); status.Text = sl.Name + " target set to " + Path.GetFileName(picked) + "."; }
                            };
                            cm.Items.Add(customMi);
                            addChoice("None / Skip", DongleSlotTargetsV166.TargetNone);
                            cm.IsOpen = true;
                        });
                        changeBtn.FontSize = 11.5;
                        changeBtn.Tag = "DongleChangePayloadBtnV166:" + sl.Name;
                        rightBtns.Children.Add(changeBtn);

                        if (updatable)
                        {
                            string effCopy = effTarget;
                            var updRowBtn = ToolBtnV1514("Update", () =>
                            {
                                status.Text = "Updating " + sl.Name + "…";
                                BeginSdWriteOperationV162("RCM dongle slot update");
                                RunToolWorkAsyncV162(win, () =>
                                {
                                    try { return DongleSlotTargetsV166.UpdateSingleSlot(dRoot, sl.Name, effCopy); }
                                    finally { Dispatcher.BeginInvoke(new Action(() => EndSdWriteOperationV162())); }
                                }, msg => { status.Text = msg; renderDongles(); }, ex => { status.Text = "Slot update failed: " + ex.Message; });
                            });
                            updRowBtn.FontSize = 11.5;
                            updRowBtn.Tag = "DongleRowUpdateBtnV166:" + sl.Name;
                            var updStatusV167 = new TextBlock
                            {
                                Tag = "DongleRowUpdateStatusV167:" + sl.Name,
                                FontSize = 11.5,
                                FontWeight = FontWeights.SemiBold,
                                VerticalAlignment = VerticalAlignment.Center,
                                Margin = new Thickness(2, 0, 8, 0),
                                Visibility = Visibility.Collapsed
                            };
                            rightBtns.Children.Add(updStatusV167);   // v1.6.7: status text right next to the Update button
                            rightBtns.Children.Add(updRowBtn);
                            StyleDongleRowV167(updRowBtn, updStatusV167, DongleSlotStatusV167.Evaluate(effCopy, detected));
                        }
                        else
                        {
                            // v1.6.7: non-updatable slots get a clear label in the same status position.
                            string lblV167 = null; bool legacyV167 = false;
                            if (!sl.HasPayload || detected.Kind == PayloadKindV166.Empty) lblV167 = "Empty";
                            else if (detected.Kind == PayloadKindV166.ReiNx || detected.Kind == PayloadKindV166.SxOs) { lblV167 = "Discontinued (legacy)"; legacyV167 = true; }
                            else if (detected.Kind == PayloadKindV166.Custom) lblV167 = "Custom payload";
                            else if (string.Equals(assigned, DongleSlotTargetsV166.TargetNone, StringComparison.OrdinalIgnoreCase)) lblV167 = "Skipped";
                            if (lblV167 != null)
                            {
                                rightBtns.Children.Add(new TextBlock
                                {
                                    Tag = "DongleRowUpdateStatusV167:" + sl.Name,
                                    Text = lblV167,
                                    FontSize = 11.5,
                                    FontWeight = FontWeights.SemiBold,
                                    VerticalAlignment = VerticalAlignment.Center,
                                    Margin = new Thickness(2, 0, 8, 0),
                                    Foreground = legacyV167 ? new SolidColorBrush(Color.FromRgb(0xB8, 0x9A, 0x62)) : new SolidColorBrush(Color.FromRgb(0x8A, 0x90, 0x9C))
                                });
                            }
                        }

                        DockPanel.SetDock(rightBtns, Dock.Right);
                        rowDock.Children.Add(rightBtns);

                        string badge = detected.ShortBadge();
                        string targetNote = string.IsNullOrEmpty(assigned) ? "" : ("  [Target: " + DongleSlotTargetsV166.DescribeTarget(assigned) + "]");
                        var cb = new CheckBox
                        {
                            Content = sl.Name + "  —  " + badge + targetNote,
                            IsChecked = sl.Selected,
                            Foreground = sl.HasPayload ? Brushes.White : Brushes.Gray,
                            Tag = sl.Name,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        cb.Checked += (s, e) => saveSlotSelection();
                        cb.Unchecked += (s, e) => saveSlotSelection();
                        slotChecks.Add(cb); slotRows.Add(sl);
                        rowDock.Children.Add(cb);

                        list.Items.Add(new ListBoxItem { Content = rowDock, Tag = sl, Foreground = Brushes.White, HorizontalContentAlignment = HorizontalAlignment.Stretch });
                    }
                }
                DongleSlotChecksForTestV162 = slotChecks;
                ApplyDongleStatusStylesV167();   // v1.6.7
                scanBarPanel.Visibility = Visibility.Collapsed;
                status.Text = found.Count == 0
                    ? "No RCM dongle detected. Plug in your RCM dongle and click Rescan."
                    : found.Count + " RCM dongle(s) detected, " + slotRows.Count + " slot folder(s).";
                win.Tag = "ToolLoadV162:ready";
            };

            Action scanSync = () =>
            {
                found = RcmDongleSyncV1514.Detect();
                renderDongles();
            };

            runScanAsync = () =>
            {
                scanBarPanel.Visibility = Visibility.Visible;
                scanBarLabel.Text = "Scanning for RCM dongle…";
                status.Text = "Scanning for RCM dongle…";
                RunToolWorkAsyncV162(win, () => RcmDongleSyncV1514.Detect(), ds => { found = ds ?? new List<RcmDongleV1514>(); renderDongles(); }, ex =>
                {
                    scanBarPanel.Visibility = Visibility.Collapsed;
                    status.Text = "Scan failed: " + ex.Message;
                    win.Tag = "ToolLoadV162:ready";
                });
            };

            var btns = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            btns.Children.Add(ToolBtnV1514("Rescan RCM Dongle", () => runScanAsync()));

            var masterUpdateBtn = ToolBtnV1514("Update All Dongle Payloads", () =>
            {
                if (found.Count == 0) { status.Text = "No RCM dongle detected."; return; }
                string droot = found[0].Root;
                if (!ConfirmV1514(win, "Update every detected/assigned updatable payload slot on " + droot + " to its latest payload? Unassigned/skipped slots will be left untouched.")) return;
                status.Text = "Updating all dongle payloads…";
                BeginSdWriteOperationV162("RCM dongle master update");
                RunToolWorkAsyncV162(win, () =>
                {
                    try { return DongleSlotTargetsV166.UpdateAllAssignedSlots(droot); }
                    finally { Dispatcher.BeginInvoke(new Action(() => EndSdWriteOperationV162())); }
                }, msg => { status.Text = msg; renderDongles(); }, ex => { status.Text = "Master update failed: " + ex.Message; });
            });
            masterUpdateBtn.Tag = "DongleUpdateAllBtnV166";
            masterUpdateBtn.FontWeight = FontWeights.Bold;
            btns.Children.Add(masterUpdateBtn);
            var masterStatusV167 = new TextBlock
            {
                Tag = "DongleUpdateAllStatusV167",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 4),
                Visibility = Visibility.Collapsed
            };
            btns.Children.Add(masterStatusV167);   // v1.6.7: status text right next to Update All Dongle Payloads
            var rescanRefV167 = btns.Children[0] as Button;
            if (rescanRefV167 != null) { dongleNeutralBgV167 = rescanRefV167.Background; dongleNeutralFgV167 = rescanRefV167.Foreground; }
            ResetDongleStatusTrackingV167(masterUpdateBtn, masterStatusV167);

            var openDongle = ToolBtnV1514("Open in Explorer", () =>
            {
                if (found.Count == 0) { status.Text = "No RCM dongle detected."; return; }
                string target = found[0].Root;
                var li = list.SelectedItem as ListBoxItem;
                var sl = li != null ? li.Tag as DongleSlotV162 : null;
                if (sl != null && Directory.Exists(sl.Path)) target = sl.Path;
                if (DongleExplorerHookForTestV162 != null) { DongleExplorerHookForTestV162(target); status.Text = "Opened " + target + " in Explorer."; return; }
                try { Process.Start("explorer.exe", "\"" + target + "\""); status.Text = "Opened " + target + " in Explorer."; }
                catch (Exception ex) { status.Text = "Could not open Explorer: " + ex.Message; }
            });
            openDongle.Tag = "DongleOpenExplorerV162";
            openDongle.ToolTip = "Open the RCM dongle root, or the selected slot folder, in Windows Explorer.";
            btns.Children.Add(openDongle);

            DongleScanActionForTestV162 = scanSync;

            // v1.6.6: generalized opt-in for automatic dongle sync after Push Updates (synced with Settings -> RCM & Payloads)
            var autoSyncPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            bool syncingChk = false;
            var autoSync = new CheckBox
            {
                Content = "Auto-push assigned payloads to RCM dongle during Push Updates",
                IsChecked = DongleAutoSyncSettingV162.Load(),
                Foreground = Brushes.White,
                Tag = "DongleAutoSyncCheckV162"
            };
            autoSync.Checked += (s, e) => { if (!syncingChk) { DongleAutoSyncSettingV162.Save(true); DongleAutoSyncSyncV166.Raise(); } };
            autoSync.Unchecked += (s, e) => { if (!syncingChk) { DongleAutoSyncSettingV162.Save(false); DongleAutoSyncSyncV166.Raise(); } };
            Action onExtSync = () =>
            {
                if (!win.IsLoaded) return;
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    syncingChk = true;
                    try { bool on = DongleAutoSyncSettingV162.Load(); if ((autoSync.IsChecked == true) != on) autoSync.IsChecked = on; }
                    finally { syncingChk = false; }
                }));
            };
            DongleAutoSyncSyncV166.Changed += onExtSync;
            win.Closed += (s, e) => { try { DongleAutoSyncSyncV166.Changed -= onExtSync; } catch { } };

            autoSyncPanel.Children.Add(autoSync);
            autoSyncPanel.Children.Add(ToolTextV1514("When Push Updates installs new payload updates and an RCM dongle is plugged in, automatically back up and update its payload.bin slots.", 11.5, Brushes.LightGray));
            DockPanel.SetDock(autoSyncPanel, Dock.Bottom); body.Children.Add(autoSyncPanel);
            DongleAutoSyncCheckForTestV162 = autoSync;
            body.Children.Add(list);

            // v1.6.6: instant open, non-blocking background auto-scan immediately after render
            win.ContentRendered += (s, e) => { runScanAsync(); };
            return win;
        }
    }
}
