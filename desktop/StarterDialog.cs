// v1.3.1: Starter Essentials wizard dialog (target picker -> smart missing-only checklist + pre-flight -> install).
// v1.6.10: target picker simplified to 2 options — "Install over current connection (Wi-Fi FTP — … / USB / SD — …)" and
// "Local output folder". The target is detected + scanned automatically (in the background, so the dialog opens instantly)
// on open and whenever the target or folder changes; the old standalone "Scan Target" button became a small "Rescan" link.
// Step 2 is now a full checklist grouped into Recommended (core) and Optional items; Install honours the checked items.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class StarterDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        public const string CurrentConnectionPrefix = "Install over current connection";
        public const string NoSwitchConnectedLabel = CurrentConnectionPrefix + " (No Switch connected)";
        public const string LocalFolderLabel = "Local output folder (build a ready-to-copy Starter Essentials folder on this PC)";

        readonly Func<ISwitchFs> openSwitch;
        readonly Action<string> log;
        RadioButton rbCurrent, rbFolder;
        TextBox folderBox;
        StackPanel listPanel, preflightPanel, drivePickPanel;
        ComboBox driveBox;
        TextBlock status, targetInfo, scanIndicator, driveHint;
        ProgressBar scanSpinner;
        CheckBox hekateIniBox;
        Hyperlink rescanLink;
        Button installBtn;
        readonly List<KeyValuePair<CheckBox, StarterEssential>> checks = new List<KeyValuePair<CheckBox, StarterEssential>>();
        readonly List<string> sectionHeaders = new List<string>();
        readonly List<string> rowBadges = new List<string>();
        StarterTarget chosen;

        // v1.6.10 connection state
        StarterTarget currentConn;          // resolved active connection (null = none)
        bool connectionResolved;            // detection finished
        bool userPickedTarget;              // user clicked a radio -> don't override their choice
        List<string> mountedCandidates = new List<string>();
        string mountedPick = "";
        int scanSeq;                        // ignores stale background results
        bool scanning, installing;
        System.Windows.Threading.DispatcherTimer folderDebounce;
        bool closed;

        readonly bool smash;

        public const string UsbToolsTip = "No SD card reader? Plug in via USB-C and open Hekate → Tools → USB Tools → SD Card to mount it as a drive.";
        TextBlock usbTipText;
        public string UsbTipTextForTest { get { return usbTipText == null ? null : usbTipText.Text; } }

        // v1.6.10 test hooks (never set by the app itself).
        public static Func<List<string>> CandidateDrivesOverrideForTest;
        public static int ConnectionDetectDelayMsForTest;   // simulates a slow connection probe
        public static int ScanDelayMsForTest;               // simulates a slow target scan
        public static bool SkipTargetScanForTest;           // label-only tests (never touch a network target)

        public StarterDialog(Window owner, Func<ISwitchFs> openSwitch, Action<string> log) : this(owner, openSwitch, log, false) { }

        // v1.3.6: smash=true opens the page-scoped Smash Starter Essentials kit.
        public StarterDialog(Window owner, Func<ISwitchFs> openSwitch, Action<string> log, bool smash)
        {
            this.smash = smash;
            this.openSwitch = openSwitch; this.log = log;
            Title = smash ? "Smasher Essentials Kit" : "Starter Essentials"; Width = 760; Height = 760; Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var wa = SystemParameters.WorkArea; if (Height > wa.Height) Height = wa.Height;

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new StackPanel { Margin = new Thickness(18) };
            scroll.Content = root;
            root.Children.Add(new TextBlock { Text = smash ? "Smasher Essentials Kit" : "Starter Essentials Kit", FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "For a brand-new, stock, or partially modded Switch SD card. The target is scanned automatically and all Recommended essentials are checked by default; Optional items start unchecked. Existing personal configs are never overwritten, and existing files are backed up automatically before being replaced.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });

            // ---- 1. Target: exactly two options ----
            var tp = new StackPanel();
            tp.Children.Add(new TextBlock { Text = smash ? "1. Where should the Smasher Essentials Kit be installed?" : "1. Where should Starter Essentials be installed?", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            rbCurrent = new RadioButton { Content = CurrentConnectionPrefix + " (detecting…)", Foreground = Fg, GroupName = "startertarget", IsEnabled = false, Margin = new Thickness(0, 2, 0, 2), Tag = "StarterTargetCurrentV1610" };
            tp.Children.Add(rbCurrent);
            // v1.3.8: Eric's Hekate USB Tools tip.
            usbTipText = new TextBlock { Text = UsbToolsTip, Foreground = Muted, FontSize = 12, Margin = new Thickness(20, 0, 0, 3), TextWrapping = TextWrapping.Wrap };
            tp.Children.Add(usbTipText);
            drivePickPanel = new StackPanel { Margin = new Thickness(20, 0, 0, 4), Visibility = Visibility.Collapsed };
            driveHint = new TextBlock { Foreground = Amber, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            driveBox = new ComboBox { Width = 520, Background = Panel2, HorizontalAlignment = HorizontalAlignment.Left, Tag = "StarterDrivePickV1610" };
            drivePickPanel.Children.Add(driveHint); drivePickPanel.Children.Add(driveBox);
            tp.Children.Add(drivePickPanel);

            rbFolder = new RadioButton { Content = LocalFolderLabel, Foreground = Fg, GroupName = "startertarget", IsChecked = true, Margin = new Thickness(0, 4, 0, 2), Tag = "StarterTargetFolderV1610" };
            var fRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 4) };
            folderBox = new TextBox { Width = 440, Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), (smash ? "SwitchSD_SmashStarterEssentials_" : "SwitchSD_StarterEssentials_") + DateTime.Now.ToString("yyyy-MM-dd")), Background = Panel2, Foreground = Fg };
            var browse = Btn("Browse…", false, (s, e) => { using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose an output folder" }) if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) { folderBox.Text = fb.SelectedPath; userPickedTarget = true; rbFolder.IsChecked = true; ScheduleScan(0); } });
            fRow.Children.Add(folderBox); fRow.Children.Add(browse);
            tp.Children.Add(rbFolder); tp.Children.Add(fRow);

            var infoRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var scanState = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(scanState, Dock.Right);
            scanSpinner = new ProgressBar { IsIndeterminate = true, Width = 60, Height = 4, Margin = new Thickness(8, 0, 6, 0), Visibility = Visibility.Collapsed, Foreground = Accent };
            scanIndicator = new TextBlock { Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var rescanText = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            rescanLink = new Hyperlink(new Run("Rescan")) { Foreground = Accent, ToolTip = "Scan the selected target again (e.g. after swapping the SD card or editing the local folder)." };
            rescanLink.Click += (s, e) => { DetectConnectionAsync(true); };
            rescanText.Inlines.Add(rescanLink);
            scanState.Children.Add(scanSpinner); scanState.Children.Add(scanIndicator); scanState.Children.Add(rescanText);
            infoRow.Children.Add(scanState);
            targetInfo = new TextBlock { Foreground = Accent, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            infoRow.Children.Add(targetInfo);
            tp.Children.Add(infoRow);
            root.Children.Add(Card(tp));

            // ---- 2. Checklist ----
            var lp = new StackPanel();
            lp.Children.Add(new TextBlock { Text = "2. Essentials on this target", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            listPanel = new StackPanel();
            listPanel.Children.Add(new TextBlock { Text = "Scanning the target…", Foreground = Muted });
            lp.Children.Add(listPanel);
            hekateIniBox = new CheckBox { Visibility = smash ? Visibility.Collapsed : Visibility.Visible, Content = "If bootloader/hekate_ipl.ini does not exist, write a clean starter hekate_ipl.ini", Foreground = Fg, IsChecked = true, Margin = new Thickness(0, 8, 0, 0) };
            lp.Children.Add(hekateIniBox);
            root.Children.Add(Card(lp));

            preflightPanel = new StackPanel();
            root.Children.Add(Card(preflightPanel));
            preflightPanel.Children.Add(new TextBlock { Text = "Pre-Flight Check runs after the scan.", Foreground = Muted });

            status = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
            root.Children.Add(status);
            var br = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            installBtn = Btn("Install Checked Essentials", true, (s, e) => Install());
            installBtn.IsEnabled = false;
            var close = Btn("Close", false, (s, e) => Close()); close.IsCancel = true;
            br.Children.Add(installBtn); br.Children.Add(close);
            root.Children.Add(br);
            Content = scroll;

            // Target / folder changes re-scan automatically.
            rbCurrent.Checked += (s, e) => { if (rbCurrent.IsMouseOver || rbCurrent.IsKeyboardFocusWithin) userPickedTarget = true; UpdateDrivePickVisibility(); ScheduleScan(0); };
            rbFolder.Checked += (s, e) => { if (rbFolder.IsMouseOver || rbFolder.IsKeyboardFocusWithin) userPickedTarget = true; UpdateDrivePickVisibility(); ScheduleScan(0); };
            driveBox.SelectionChanged += (s, e) =>
            {
                if (driveBox.SelectedItem == null) return;
                mountedPick = driveBox.SelectedItem.ToString().Split(' ')[0];
                ApplyMountedPick();
                if (rbCurrent.IsChecked == true) ScheduleScan(0);
            };
            folderDebounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            folderDebounce.Tick += (s, e) => { folderDebounce.Stop(); if (rbFolder.IsChecked == true) ScheduleScan(0); };
            folderBox.TextChanged += (s, e) => { if (!IsLoaded) return; folderDebounce.Stop(); folderDebounce.Start(); ScheduleFolderFallbackV1610(); };
            Closed += (s, e) => { closed = true; scanSeq++; try { folderDebounce.Stop(); } catch { } };

            Loaded += (s, e) => DetectConnectionAsync(false);   // background: never blocks opening
        }

        Border Card(UIElement child) { return new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = child }; }

        Button Btn(string t, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = t, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h; return b;
        }

        static List<string> CandidateDrives()
        {
            if (CandidateDrivesOverrideForTest != null) return CandidateDrivesOverrideForTest();
            return StarterEssentials.CandidateDrives();
        }

        static string TrimRoot(string r) { r = (r ?? "").TrimEnd(Convert.ToChar(92), Convert.ToChar(47)); return r.EndsWith(":") ? r + Convert.ToChar(92) : r; }

        static bool IsSystemDrive(string root)
        {
            try
            {
                string sys = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";
                string full = Path.GetFullPath(root).TrimEnd('\\', '/');
                return string.Equals(full + "\\", sys, StringComparison.OrdinalIgnoreCase) || string.Equals(full, sys.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // v1.6.10: finds the connection the app is currently using (same resolution as the main window scan), in the background.
        void DetectConnectionAsync(bool rescan)
        {
            if (closed) return;
            SetScanning(true, "Detecting current connection…");
            int seq = ++scanSeq;
            installBtn.IsEnabled = false;
            var opener = openSwitch;
            var th = new Thread(() =>
            {
                StarterTarget conn = null;
                var mounted = new List<string>();
                try
                {
                    if (ConnectionDetectDelayMsForTest > 0) Thread.Sleep(ConnectionDetectDelayMsForTest);
                    ISwitchFs fs = null;
                    try { if (opener != null) fs = opener(); } catch { }
                    var ftp = fs as FtpFs;
                    var sd = fs as LocalSdFs;
                    if (ftp != null) conn = new StarterTarget { Kind = "ftp", Target = PushEngine.Wrap(ftp, null), Describe = "Wi-Fi FTP — " + ftp.Ip, Root = "" };
                    else if (sd != null) conn = new StarterTarget { Kind = "sd", Root = sd.RootPath, Target = new SdPushTarget(sd.RootPath), Describe = "USB / SD — " + TrimRoot(sd.RootPath) };
                    if (conn == null)
                    {
                        // No active app connection: a Switch SD card mounted over USB / in a reader (incl. blank or stock cards) still counts.
                        try { mounted = CandidateDrives().Where(d => !IsSystemDrive(d)).ToList(); } catch { mounted = new List<string>(); }
                    }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (closed || seq != scanSeq) return;
                    currentConn = conn;
                    mountedConn = null;
                    mountedCandidates = mounted;
                    connectionResolved = true;
                    if (conn == null && mounted.Count > 0)
                    {
                        if (mountedPick.Length == 0 || !mounted.Contains(mountedPick))
                        {
                            mountedPick = mounted.FirstOrDefault(d => { try { return LocalSdFs.LooksLikeSwitchSd(d); } catch { return false; } }) ?? mounted[0];
                        }
                                                driveBox.Items.Clear();
                        foreach (var d in mounted) driveBox.Items.Add(StarterEssentials.DescribeDrive(d));
                        for (int i = 0; i < mounted.Count; i++) if (mounted[i] == mountedPick) driveBox.SelectedIndex = i;
                        ApplyMountedPick();
                    }
                    UpdateConnectionOption();
                    if (!userPickedTarget)
                    {
                        if (ActiveConnection != null) rbCurrent.IsChecked = true; else rbFolder.IsChecked = true;
                    }
                    if (rbCurrent.IsChecked == true && ActiveConnection == null) rbFolder.IsChecked = true;
                    UpdateDrivePickVisibility();
                    scanSeq--;   // ScheduleScan bumps it again
                    ScheduleScan(0);
                }));
            });
            th.IsBackground = true; th.Start();
        }

        void ApplyMountedPick()
        {
            if (currentConn != null || mountedPick.Length == 0) return;
            mountedConn = new StarterTarget { Kind = "sd", Root = mountedPick, Target = new SdPushTarget(mountedPick), Describe = "USB / SD — " + TrimRoot(mountedPick) };
        }
        StarterTarget mountedConn;

        StarterTarget ActiveConnection { get { return currentConn ?? mountedConn; } }

        void UpdateConnectionOption()
        {
            var c = ActiveConnection;
            if (c != null)
            {
                rbCurrent.Content = CurrentConnectionPrefix + " (" + c.Describe + ")";
                rbCurrent.IsEnabled = true;
                rbCurrent.ToolTip = "Installs straight onto the Switch over the connection the app is currently using.";
            }
            else
            {
                rbCurrent.Content = NoSwitchConnectedLabel;
                rbCurrent.IsEnabled = false;
                rbCurrent.ToolTip = "No Switch is connected over Wi-Fi FTP and no Switch SD card is mounted over USB. Connect the Switch, or build a ready-to-copy folder with Local output folder.";
                if (rbCurrent.IsChecked == true) rbFolder.IsChecked = true;
            }
        }

        void UpdateDrivePickVisibility()
        {
            bool show = currentConn == null && mountedCandidates.Count > 1 && rbCurrent.IsChecked == true;
            drivePickPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            driveHint.Text = show ? "⚠ More than one removable / FAT drive is mounted. Pick the Switch SD card — never your PC's system drive." : "";
        }

        StarterTarget ResolveTarget(out string error)
        {
            error = "";
            if (rbCurrent.IsChecked == true)
            {
                var c = ActiveConnection;
                if (c == null) { error = "No Switch connected."; return null; }
                if (c.Kind == "sd" && IsSystemDrive(c.Root)) { error = "Refusing to use the Windows system drive."; return null; }
                return c;
            }
            string f = folderBox.Text.Trim();
            if (f.Length == 0) { error = "Choose an output folder."; return null; }
            try { Directory.CreateDirectory(f); } catch (Exception ex) { error = "Cannot use that output folder: " + ex.Message; return null; }
            return new StarterTarget { Kind = "folder", Root = f, Target = new SdPushTarget(f), Describe = "Local output folder " + f };
        }

        // v1.6.10: fallback for the folder debounce timer (DispatcherTimer ticks can be delayed while the UI thread is busy):
        // a background delay re-checks on the dispatcher and scans if the timer has not already done so.
        int folderEditSeq;
        void ScheduleFolderFallbackV1610()
        {
            int g = ++folderEditSeq;
            var th = new Thread(() =>
            {
                Thread.Sleep(1100);
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (closed || g != folderEditSeq || rbFolder.IsChecked != true) return;
                        string f = folderBox.Text.Trim();
                        if (scanning && chosen == null) return;   // a scan of the new path is already running
                        if (chosen != null && chosen.Kind == "folder" && string.Equals(chosen.Root.TrimEnd('\\', '/'), f.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return;
                        folderDebounce.Stop();
                        ScheduleScan(0);
                    }));
                }
                catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void SetScanning(bool on, string text)
        {
            scanning = on;
            scanSpinner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            scanIndicator.Text = text ?? "";
        }

        void ScheduleScan(int delayMs)
        {
            if (closed || installing) return;
            if (!connectionResolved && rbCurrent.IsChecked == true) return;
            if (SkipTargetScanForTest) { SetScanning(false, ""); return; }
            ScanTarget();
        }

        // Kept under its old name: scans the selected target in the background and rebuilds the Step 2 checklist + Pre-Flight Check.
        void ScanTarget()
        {
            if (closed || installing) return;
            string err;
            var t = ResolveTarget(out err);
            int seq = ++scanSeq;
            if (t == null)
            {
                chosen = null; checks.Clear(); listPanel.Children.Clear();
                listPanel.Children.Add(new TextBlock { Text = err, Foreground = Muted });
                status.Text = err; installBtn.IsEnabled = false; SetScanning(false, "");
                return;
            }
            chosen = null;
            installBtn.IsEnabled = false;
            SetScanning(true, "Scanning…");
            status.Text = "Scanning " + t.Describe + "…";
            var th = new Thread(() =>
            {
                List<StarterEssential> items = null; PreflightReport pf = null; string fail = "";
                try
                {
                    if (ScanDelayMsForTest > 0) Thread.Sleep(ScanDelayMsForTest);
                    items = smash ? SmashStarterKit.Detect(t.Target) : StarterEssentials.Detect(t.Target);
                    pf = Preflight.Run(t.Target, 0, "", false);
                }
                catch (Exception ex) { fail = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (closed || seq != scanSeq) return;
                    SetScanning(false, fail.Length > 0 ? "Scan failed" : "Scanned");
                    if (fail.Length > 0 || items == null) { status.Text = "Scan failed: " + fail; return; }
                    chosen = t;
                    targetInfo.Text = "Target: " + t.Describe;
                    RenderChecklist(items);
                    preflightPanel.Children.Clear();
                    preflightPanel.Children.Add(Preflight.Render(pf));
                    int missing = items.Count(x => !x.Installed && x.Core);
                    status.Text = missing == 0 ? "All Recommended Starter Essentials are already installed on this target and checked (installing will reinstall them). Untick anything you don't want." : missing + " Recommended essential(s) missing. All Recommended items are checked by default. Untick anything you don't want, or tick Optional items to add them.";
                    installBtn.IsEnabled = !pf.Blocked;
                }));
            });
            th.IsBackground = true; th.Start();
        }

        Border Badge(bool core)
        {
            return new Border
            {
                Background = core ? new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x2C)) : new SolidColorBrush(Color.FromRgb(0x33, 0x2E, 0x1E)),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = core ? "Recommended" : "Optional", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = core ? Green : Amber },
                Tag = core ? "BadgeRecommendedV1610" : "BadgeOptionalV1610"
            };
        }

        void RenderChecklist(List<StarterEssential> items)
        {
            listPanel.Children.Clear(); checks.Clear(); sectionHeaders.Clear(); rowBadges.Clear();
            checkAllRecommendedV171 = null; checkAllOptionalV171 = null;
            string prefix = smash ? "Smash " : "";
            bool coreHeader = false, optHeader = false;
            foreach (var e in items.OrderByDescending(x => x.Core))
            {
                if (e.Core && !coreHeader)
                {
                    coreHeader = true;
                    string h = "Recommended — Core " + prefix + "Essentials (checked by default)";
                    sectionHeaders.Add(h);
                    listPanel.Children.Add(SectionHeaderRow(h, true, new Thickness(0, 2, 0, 2)));
                }
                if (!e.Core && !optHeader)
                {
                    optHeader = true;
                    string h = "Optional — " + prefix + "Add-ons (unchecked — tick any you want)";
                    sectionHeaders.Add(h);
                    listPanel.Children.Add(SectionHeaderRow(h, false, new Thickness(0, 8, 0, 2)));
                }
                var cb = new CheckBox { IsChecked = DefaultCheckedV171(e), Foreground = Fg, Margin = new Thickness(0, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center, Tag = "StarterItemV1610:" + e.Id };
                var row = new DockPanel();
                DockPanel.SetDock(cb, Dock.Left); row.Children.Add(cb);
                var badge = Badge(e.Core);
                DockPanel.SetDock(badge, Dock.Right); row.Children.Add(badge);
                rowBadges.Add(e.Id + "=" + (e.Core ? "Recommended" : "Optional"));
                // v1.7.1: mod name, then the installed-list open-in-browser icon, then a compact Details button (neither toggles the checkbox).
                var st = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
                st.Inlines.Add(new Run(e.Name) { Foreground = Fg, FontWeight = FontWeights.SemiBold });
                string srcUrlV171 = EssentialsSourceV171.UrlFor(e);
                if (srcUrlV171.Length > 0)
                {
                    st.Inlines.Add(new InlineUIContainer(EssentialsSourceV171.MakeBrowserIcon(srcUrlV171, e.Id)) { BaselineAlignment = BaselineAlignment.Center });
                    var detV171 = EssentialsSourceV171.MakeDetailsButton(e.Id);
                    var itemV171 = e;
                    detV171.Click += (sd, ed) => { ed.Handled = true; new EssentialsDetailsDialogV171(this, itemV171).ShowDialog(); };
                    st.Inlines.Add(new InlineUIContainer(detV171) { BaselineAlignment = BaselineAlignment.Center });
                }
                st.Inlines.Add(new Run("   "));
                st.Inlines.Add(new Run(e.Installed ? "Already installed" + (e.Version.Length > 0 ? " (" + e.Version + ")" : "") + "  — /" + e.DetectedAt : (e.Core ? "Missing — will install" : "Not installed")) { Foreground = e.Installed ? Green : (e.Core ? Amber : Muted) });
                row.Children.Add(st);
                listPanel.Children.Add(row);
                if (!e.Core && !string.IsNullOrEmpty(e.ManualNote) && string.IsNullOrEmpty(e.Repo))
                    listPanel.Children.Add(new TextBlock { Text = e.ManualNote, Foreground = Muted, FontSize = 11, Margin = new Thickness(22, 0, 0, 2), TextWrapping = TextWrapping.Wrap });
                cb.Checked += (s2, e2) => { if (!syncingSectionV171) RefreshSectionButtonsV171(); };
                cb.Unchecked += (s2, e2) => { if (!syncingSectionV171) RefreshSectionButtonsV171(); };
                checks.Add(new KeyValuePair<CheckBox, StarterEssential>(cb, e));
            }
            RefreshSectionButtonsV171();
        }

        // v1.7.1: all Recommended (core) items are checked by default — including already-installed ones (reinstall) — while
        // Optional items stay unchecked by default. The SwitchUpdater.ovl opt-out from the overlay install option is kept.
        static bool DefaultCheckedV171(StarterEssential e) { return e.Core && (e.Id != "switchupdater-ovl" || OverlayInstallOptionV1511.Include); }

        Button checkAllRecommendedV171, checkAllOptionalV171;
        bool syncingSectionV171;

        // v1.7.1: section header with a "Check all" toggle button on the right (flips to "Uncheck all" when every item in the section is checked).
        DockPanel SectionHeaderRow(string h, bool core, Thickness margin)
        {
            var row = new DockPanel { Margin = margin, LastChildFill = true };
            var b = new Button { Content = "Check all", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(10, 0, 0, 0), FontSize = 12, Foreground = Fg, Background = Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                Tag = core ? "StarterCheckAllRecommendedV171" : "StarterCheckAllOptionalV171", ToolTip = (core ? "Check or uncheck every Recommended item" : "Check or uncheck every Optional item") };
            b.Click += (s, e) => ToggleSectionV171(core);
            if (core) checkAllRecommendedV171 = b; else checkAllOptionalV171 = b;
            DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
            row.Children.Add(new TextBlock { Text = h, FontWeight = FontWeights.Bold, Foreground = Accent, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Tag = core ? "StarterSectionRecommendedV1610" : "StarterSectionOptionalV1610" });
            return row;
        }

        List<CheckBox> SectionChecksV171(bool core) { return checks.Where(c => c.Value.Core == core).Select(c => c.Key).ToList(); }

        void ToggleSectionV171(bool core)
        {
            var list = SectionChecksV171(core);
            if (list.Count == 0) return;
            bool all = list.All(c => c.IsChecked == true);
            syncingSectionV171 = true;
            try { foreach (var c in list) c.IsChecked = !all; } finally { syncingSectionV171 = false; }
            RefreshSectionButtonsV171();
        }

        void RefreshSectionButtonsV171()
        {
            foreach (bool core in new[] { true, false })
            {
                var b = core ? checkAllRecommendedV171 : checkAllOptionalV171;
                if (b == null) continue;
                var list = SectionChecksV171(core);
                b.IsEnabled = list.Count > 0;
                b.Content = list.Count > 0 && list.All(c => c.IsChecked == true) ? "Uncheck all" : "Check all";
            }
        }

        // v1.6.10: the install plan is exactly the set of checked items.
        List<StarterEssential> SelectedEssentials() { return checks.Where(c => c.Key.IsChecked == true).Select(c => c.Value).ToList(); }

        // ---- test accessors ----
        public List<RadioButton> TargetOptionsForTestV1610 { get { var l = new List<RadioButton>(); CollectRadios(root0(), l); return l; } }
        DependencyObject root0() { return Content as DependencyObject; }
        static void CollectRadios(DependencyObject d, List<RadioButton> l)
        {
            if (d == null) return;
            var r0 = d as RadioButton; if (r0 != null && !l.Contains(r0)) l.Add(r0);
            foreach (object c in LogicalTreeHelper.GetChildren(d)) CollectRadios(c as DependencyObject, l);
        }
        public RadioButton CurrentOptionForTestV1610 { get { return rbCurrent; } }
        public RadioButton FolderOptionForTestV1610 { get { return rbFolder; } }
        public TextBox FolderBoxForTestV1610 { get { return folderBox; } }
        public bool ScanBusyForTestV1610 { get { return scanning || !connectionResolved; } }
        public bool HasScanTargetButtonForTestV1610 { get { return FindButton(this, "Scan Target") != null; } }
        public StarterTarget ChosenForTestV1610 { get { return chosen; } }
        public List<string> SectionHeadersForTestV1610 { get { return new List<string>(sectionHeaders); } }
        public List<string> RowBadgesForTestV1610 { get { return new List<string>(rowBadges); } }
        public List<string> SelectedIdsForTestV1610 { get { return SelectedEssentials().Select(x => x.Id).ToList(); } }
        public List<KeyValuePair<CheckBox, StarterEssential>> ChecksForTestV1610 { get { return new List<KeyValuePair<CheckBox, StarterEssential>>(checks); } }
        public bool InstallEnabledForTestV1610 { get { return installBtn.IsEnabled; } }
        public string StatusForTestV1610 { get { return status.Text; } }
        public string StepTwoTitleForTestV1610 { get { return "2. Essentials on this target"; } }
        public Button CheckAllRecommendedForTestV171 { get { return checkAllRecommendedV171; } }
        public Button CheckAllOptionalForTestV171 { get { return checkAllOptionalV171; } }
        public bool IsSmashForTestV1610 { get { return smash; } }
        public void RescanForTestV1610() { DetectConnectionAsync(true); }
        static Button FindButton(DependencyObject d, string text)
        {
            if (d == null) return null;
            var b = d as Button; if (b != null && Convert.ToString(b.Content) == text) return b;
            foreach (object c in LogicalTreeHelper.GetChildren(d)) { var dep = c as DependencyObject; var f = FindButton(dep, text); if (f != null) return f; }
            return null;
        }

        void Install()
        {
            if (chosen == null) return;
            var sel = SelectedEssentials();
            if (sel.Count == 0) { status.Text = "Nothing is checked."; return; }
            if (chosen.Kind == "ftp")   // v1.5.11: Live-FTP core system push guard
            {
                var blocked = sel.Where(x => LiveFtpGuardV1511.Classify(true, x.Category, x.CatalogId, x.Name) == LiveFtpGuardKindV1511.BlockFtpsrv).ToList();
                sel = sel.Where(x => !blocked.Contains(x)).ToList();
                var core = sel.Where(x => LiveFtpGuardV1511.Classify(true, x.Category, x.CatalogId, x.Name) == LiveFtpGuardKindV1511.WarnCore).ToList();
                if (blocked.Count > 0 && core.Count == 0) MessageBox.Show(this, LiveFtpGuardV1511.BlockMessage(blocked.Select(x => x.Name)) + (sel.Count > 0 ? "\n\nThe other checked item(s) will still be installed." : ""), "ftpsrv blocked over Wi-Fi FTP", MessageBoxButton.OK, MessageBoxImage.Warning);
                if (sel.Count == 0) { status.Text = "ftpsrv cannot be installed over Wi-Fi FTP — use " + LiveFtpGuardV1511.SdRoute + "."; return; }
                if (core.Count > 0 && !LiveFtpGuardV1511.ConfirmCoreOverWifi(this, core.Select(x => x.Name + "  (" + x.Category + ")"), blocked.Count > 0)) { status.Text = "Cancelled — use " + LiveFtpGuardV1511.SdRoute + ". Nothing written."; return; }
            }
            if (MessageBox.Show(this, "Install these Starter Essentials to " + chosen.Describe + "?\n\n• " + string.Join("\n• ", sel.Select(x => x.Name + (x.Installed ? " (reinstall)" : "")).ToArray()) + "\n\nExisting files being replaced are backed up automatically. Personal configs are never overwritten.", "Starter Essentials", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            installing = true; scanSeq++;
            installBtn.IsEnabled = false;
            status.Text = "Downloading and installing…";
            var t = chosen; bool ini = !smash && hekateIniBox.IsChecked == true;
            var th = new Thread(() =>
            {
                StarterInstallResult res;
                try { res = StarterEssentials.Install(t.Target, sel, t.Kind == "ftp", ini, m => { if (log != null) log(m); Dispatcher.BeginInvoke(new Action(() => status.Text = m)); }, null); }
                catch (Exception ex) { res = new StarterInstallResult { Message = "Failed: " + ex.Message }; }
                if (t.Kind == "folder") { try { StarterEssentials.WriteReadme(t.Root, sel); } catch { } }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    installing = false;
                    installBtn.IsEnabled = true;
                    status.Text = res.Message + (t.Kind == "folder" ? " Copy the contents of " + t.Root + " to the root of your SD card." : " Reboot the Switch into the new setup afterwards.");
                    status.Foreground = res.Ok ? Green : Amber;
                    if (log != null) log(res.Message);
                }));
            });
            th.IsBackground = true; th.Start();
        }
    }
}
