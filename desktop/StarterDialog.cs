// v1.3.1: Starter Essentials wizard dialog (target picker -> smart missing-only checklist + pre-flight -> install).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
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

        readonly Func<ISwitchFs> openSwitch;
        readonly Action<string> log;
        RadioButton rbSd, rbFtp, rbFolder;
        ComboBox driveBox;
        TextBox folderBox;
        StackPanel listPanel, preflightPanel;
        TextBlock status, targetInfo;
        CheckBox hekateIniBox;
        Button scanBtn, installBtn;
        readonly List<KeyValuePair<CheckBox, StarterEssential>> checks = new List<KeyValuePair<CheckBox, StarterEssential>>();
        StarterTarget chosen;

        readonly bool smash;

        public const string UsbToolsTip = "No SD card reader? Plug in via USB-C and open Hekate → Tools → USB Tools → SD Card to mount it as a drive.";
        TextBlock usbTipText;
        public string UsbTipTextForTest { get { return usbTipText == null ? null : usbTipText.Text; } }

        public StarterDialog(Window owner, Func<ISwitchFs> openSwitch, Action<string> log) : this(owner, openSwitch, log, false) { }

        // v1.3.6: smash=true opens the page-scoped Smash Starter Essentials kit.
        public StarterDialog(Window owner, Func<ISwitchFs> openSwitch, Action<string> log, bool smash)
        {
            this.smash = smash;
            this.openSwitch = openSwitch; this.log = log;
            Title = smash ? "Smash Starter Essentials" : "Starter Essentials"; Width = 760; Height = 760; Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var wa = SystemParameters.WorkArea; if (Height > wa.Height) Height = wa.Height;

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new StackPanel { Margin = new Thickness(18) };
            scroll.Content = root;
            root.Children.Add(new TextBlock { Text = smash ? "Smash Starter Essentials Kit" : "Starter Essentials Kit", FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "For a brand-new, stock, or partially modded Switch SD card. The target is scanned first and only the missing essentials are pre-checked. Existing personal configs are never overwritten, and existing files are backed up automatically before being replaced.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });

            var tp = new StackPanel();
            tp.Children.Add(new TextBlock { Text = smash ? "1. Where should Smash Starter Essentials be installed?" : "1. Where should Starter Essentials be installed?", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            rbSd = new RadioButton { Content = "Plugged-in SD card drive (works with blank or stock SD cards)", Foreground = Fg, IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
            var driveRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 4) };
            driveBox = new ComboBox { Width = 520, Background = Panel2 };
            foreach (var d in StarterEssentials.CandidateDrives()) driveBox.Items.Add(StarterEssentials.DescribeDrive(d));
            if (driveBox.Items.Count > 0) driveBox.SelectedIndex = 0;
            driveRow.Children.Add(driveBox);
            tp.Children.Add(rbSd); tp.Children.Add(driveRow);
            // v1.3.8: Eric's Hekate USB Tools tip.
            usbTipText = new TextBlock { Text = UsbToolsTip, Foreground = Muted, FontSize = 12, Margin = new Thickness(20, 0, 0, 3), TextWrapping = TextWrapping.Wrap };
            tp.Children.Add(usbTipText);
            tp.Children.Add(new TextBlock { Text = "⚠ Pick the Switch SD card drive carefully — never your PC's system drive. Only removable / FAT32 / exFAT drives are listed.", Foreground = Amber, FontSize = 12, Margin = new Thickness(20, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
            rbFtp = new RadioButton { Content = "Connected Switch over Wi-Fi FTP (if currently reachable)", Foreground = Fg, Margin = new Thickness(0, 2, 0, 4) };
            tp.Children.Add(rbFtp);
            rbFolder = new RadioButton { Content = "Local output folder (build a ready-to-copy Starter Essentials folder on this PC)", Foreground = Fg, Margin = new Thickness(0, 2, 0, 2) };
            var fRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 4) };
            folderBox = new TextBox { Width = 440, Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SwitchSD_StarterEssentials_" + DateTime.Now.ToString("yyyy-MM-dd")), Background = Panel2, Foreground = Fg };
            var browse = Btn("Browse…", false, (s, e) => { using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose an output folder" }) if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) { folderBox.Text = fb.SelectedPath; rbFolder.IsChecked = true; } });
            fRow.Children.Add(folderBox); fRow.Children.Add(browse);
            tp.Children.Add(rbFolder); tp.Children.Add(fRow);
            scanBtn = Btn("Scan Target", true, (s, e) => ScanTarget());
            scanBtn.HorizontalAlignment = HorizontalAlignment.Left; scanBtn.Margin = new Thickness(0, 6, 0, 0);
            tp.Children.Add(scanBtn);
            targetInfo = new TextBlock { Foreground = Accent, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            tp.Children.Add(targetInfo);
            root.Children.Add(Card(tp));

            var lp = new StackPanel();
            lp.Children.Add(new TextBlock { Text = "2. Essentials on this target", FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            listPanel = new StackPanel();
            listPanel.Children.Add(new TextBlock { Text = "Scan a target to see what is already installed.", Foreground = Muted });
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
        }

        Border Card(UIElement child) { return new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = child }; }

        Button Btn(string t, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = t, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h; return b;
        }

        StarterTarget ResolveTarget(out string error)
        {
            error = "";
            if (rbSd.IsChecked == true)
            {
                if (driveBox.SelectedItem == null) { error = "No SD card drive found. Plug in the SD card and reopen this window, or use a local output folder."; return null; }
                string root = driveBox.SelectedItem.ToString().Split(' ')[0];
                if (root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), root, StringComparison.OrdinalIgnoreCase)) { error = "Refusing to use the Windows system drive."; return null; }
                return new StarterTarget { Kind = "sd", Root = root, Target = new SdPushTarget(root), Describe = "SD card drive " + root };
            }
            if (rbFtp.IsChecked == true)
            {
                ISwitchFs fs = null; try { fs = openSwitch(); } catch { }
                var ftp = fs as FtpFs;
                if (ftp == null) { error = "The Switch is not reachable over Wi-Fi FTP right now."; return null; }
                return new StarterTarget { Kind = "ftp", Target = PushEngine.Wrap(ftp, null), Describe = "Wi-Fi FTP " + ftp.Ip + ":" + ftp.Port };
            }
            string f = folderBox.Text.Trim();
            if (f.Length == 0) { error = "Choose an output folder."; return null; }
            Directory.CreateDirectory(f);
            return new StarterTarget { Kind = "folder", Root = f, Target = new SdPushTarget(f), Describe = "Local output folder " + f };
        }

        void ScanTarget()
        {
            string err;
            var t = ResolveTarget(out err);
            if (t == null) { status.Text = err; return; }
            chosen = t;
            status.Text = "Scanning " + t.Describe + "…";
            scanBtn.IsEnabled = false;
            var th = new Thread(() =>
            {
                var items = smash ? SmashStarterKit.Detect(t.Target) : StarterEssentials.Detect(t.Target);
                var pf = Preflight.Run(t.Target, 0, "", false);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    scanBtn.IsEnabled = true;
                    targetInfo.Text = "Target: " + t.Describe;
                    listPanel.Children.Clear(); checks.Clear();
                    bool coreHeader = false, optHeader = false;
                    foreach (var e in items)
                    {
                        if (smash && e.Core && !coreHeader) { coreHeader = true; listPanel.Children.Add(new TextBlock { Text = "Core Smash Essentials", FontWeight = FontWeights.Bold, Foreground = Accent, Margin = new Thickness(0, 2, 0, 2) }); }
                        if (smash && !e.Core && !optHeader) { optHeader = true; listPanel.Children.Add(new TextBlock { Text = "Optional Smash Add-ons (unchecked — opt in if you want them)", FontWeight = FontWeights.Bold, Foreground = Accent, Margin = new Thickness(0, 8, 0, 2) }); }
                        var cb = new CheckBox { IsChecked = e.PreChecked && (e.Id != "switchupdater-ovl" || OverlayInstallOptionV1511.Include), Foreground = Fg, Margin = new Thickness(0, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center };
                        var row = new DockPanel();
                        DockPanel.SetDock(cb, Dock.Left); row.Children.Add(cb);
                        var st = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                        st.Inlines.Add(new System.Windows.Documents.Run(e.Name + "   ") { Foreground = Fg, FontWeight = FontWeights.SemiBold });
                        st.Inlines.Add(new System.Windows.Documents.Run(e.Installed ? "Already installed" + (e.Version.Length > 0 ? " (" + e.Version + ")" : "") + "  — /" + e.DetectedAt : "Missing — will install") { Foreground = e.Installed ? Green : Amber });
                        row.Children.Add(st);
                        listPanel.Children.Add(row);
                        checks.Add(new KeyValuePair<CheckBox, StarterEssential>(cb, e));
                    }
                    preflightPanel.Children.Clear();
                    preflightPanel.Children.Add(Preflight.Render(pf));
                    int missing = items.Count(x => !x.Installed && (!smash || x.Core));
                    status.Text = missing == 0 ? "All Starter Essentials are already installed on this target. Tick any item to reinstall it." : missing + " of " + items.Count + " essentials are missing and pre-checked.";
                    installBtn.IsEnabled = !pf.Blocked;
                }));
            });
            th.IsBackground = true; th.Start();
        }

        void Install()
        {
            if (chosen == null) return;
            var sel = checks.Where(c => c.Key.IsChecked == true).Select(c => c.Value).ToList();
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
            installBtn.IsEnabled = false; scanBtn.IsEnabled = false;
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
                    scanBtn.IsEnabled = true; installBtn.IsEnabled = true;
                    status.Text = res.Message + (t.Kind == "folder" ? " Copy the contents of " + t.Root + " to the root of your SD card." : " Reboot the Switch into the new setup afterwards.");
                    status.Foreground = res.Ok ? Green : Amber;
                    if (log != null) log(res.Message);
                }));
            });
            th.IsBackground = true; th.Start();
        }
    }
}
