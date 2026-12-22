// v1.3.0 -> v1.5.0: Guided "How to Connect Your Switch" 3-path interactive chooser
// (Wi-Fi FTP + Fresh ftpsrv sysmodule, USB Cable via Hekate with Boot Hekate via RCM / Start from Unmodded,
// and SD Card Reader) — compact, zero scrolling, preserves all v1.4.35/v1.4.37 ftpsrv test hooks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class ConnectGuideDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush ActiveTabBg = new SolidColorBrush(Color.FromRgb(0x23, 0x33, 0x52));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
        static readonly Brush TabBorderNormal = new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x42));

        readonly Action openSettingsAction;
        readonly Action rescanAction;
        readonly Action openStartFromUnmoddedAction;
        readonly Action bootHekateViaRcmAction;

        readonly List<Button> pathTabButtons = new List<Button>();
        readonly List<FrameworkElement> pathPanels = new List<FrameworkElement>();
        int selectedPath = 0;

        Button openStartFromUnmoddedWifiBtn, openStartFromUnmoddedUsbBtn, bootHekateViaRcmBtn;

        public int SelectedPathForTest { get { return selectedPath; } }
        public IList<Button> PathTabButtonsForTest { get { return pathTabButtons; } }
        public Button OpenStartFromUnmoddedButtonForTest { get { return openStartFromUnmoddedUsbBtn; } }
        public Button OpenStartFromUnmoddedWifiButtonForTest { get { return openStartFromUnmoddedWifiBtn; } }
        public Button BootHekateViaRcmButtonForTest { get { return bootHekateViaRcmBtn; } }
        public void SelectPathForTest(int index) { SelectPath(index); }

        public ConnectGuideDialog(Window owner, Action openSettings, Action rescan, Action starter = null, Action openStartFromUnmodded = null, Action bootHekateViaRcm = null)
        {
            openSettingsAction = openSettings;
            rescanAction = rescan;
            openStartFromUnmoddedAction = openStartFromUnmodded;
            bootHekateViaRcmAction = bootHekateViaRcm;

            Title = "How to Connect / FTP Setup";
            Width = 690; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
            root.Children.Add(new TextBlock { Text = "How to Connect Your Switch", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "How do you want to connect? Pick a method below:", Foreground = Muted, Margin = new Thickness(0, 3, 0, 10), TextWrapping = TextWrapping.Wrap });

            // 3 selectable path cards right at the top
            var tabGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var t0 = MakePathTab(0, "Wi-Fi (FTP)", "Wireless · Recommended", Green);
            var t1 = MakePathTab(1, "USB Cable (Hekate)", "No SD removal · USB-C", Accent);
            var t2 = MakePathTab(2, "SD Card Reader", "Direct microSD slot", Amber);
            Grid.SetColumn(t0, 0); Grid.SetColumn(t1, 2); Grid.SetColumn(t2, 4);
            tabGrid.Children.Add(t0); tabGrid.Children.Add(t1); tabGrid.Children.Add(t2);
            root.Children.Add(tabGrid);

            // Path panels (only active one is visible — keeps dialog compact with zero scrolling)
            var pWifi = BuildWifiPath();
            var pUsb = BuildUsbHekatePath();
            var pSd = BuildSdReaderPath();
            pathPanels.Add(pWifi); pathPanels.Add(pUsb); pathPanels.Add(pSd);
            root.Children.Add(pWifi);
            root.Children.Add(pUsb);
            root.Children.Add(pSd);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
            if (starter != null)
            {
                var stBtn = MakeBtn("Starter Essentials…", false);
                stBtn.Click += (s, e) => { Close(); starter(); };
                btnRow.Children.Add(stBtn);
            }
            var settingsBtn = MakeBtn("Open Settings…", false);
            settingsBtn.Click += (s, e) => { Close(); if (openSettingsAction != null) openSettingsAction(); };
            var rescanBtn = MakeBtn("Re-scan Switch", true);
            rescanBtn.Click += (s, e) => { Close(); if (rescanAction != null) rescanAction(); };
            var closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            btnRow.Children.Add(settingsBtn);
            btnRow.Children.Add(rescanBtn);
            btnRow.Children.Add(closeBtn);
            root.Children.Add(btnRow);

            Content = root;
            SelectPath(0);
        }

        Button MakePathTab(int idx, string title, string subtitle, Brush accent)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 13, Foreground = accent });
            sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 2, 0, 0) });
            var b = new Button
            {
                Content = sp,
                Padding = new Thickness(10, 8, 10, 8),
                Background = Panel,
                BorderBrush = TabBorderNormal,
                BorderThickness = new Thickness(1.5),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(8)));
            b.Resources.Add(typeof(Border), st);
            b.Click += (s, e) => SelectPath(idx);
            pathTabButtons.Add(b);
            return b;
        }

        void SelectPath(int index)
        {
            if (index < 0) index = 0;
            if (index >= pathPanels.Count) index = pathPanels.Count - 1;
            selectedPath = index;
            for (int i = 0; i < pathPanels.Count; i++)
            {
                pathPanels[i].Visibility = i == selectedPath ? Visibility.Visible : Visibility.Collapsed;
                if (i < pathTabButtons.Count)
                {
                    pathTabButtons[i].Background = i == selectedPath ? ActiveTabBg : Panel;
                    pathTabButtons[i].BorderBrush = i == selectedPath ? Accent : TabBorderNormal;
                }
            }
        }

        FrameworkElement BuildWifiPath()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeCard("Wi-Fi (FTP) — Connect Wirelessly via ftpsrv", Green,
                "1. Make sure ftpsrv (ITotalJustice/ftpsrv) is running on your Switch (either as the sysmodule after rebooting into Atmosphère, or /switch/ftpsrv/ftpsrv.nro from Homebrew Menu).\n" +
                "2. Connect your PC and Switch to the same Wi-Fi network (or Windows Mobile Hotspot). Default port is 5000 (anonymous login, or enter your config.ini login in Settings…).\n" +
                "3. Click Re-scan Switch (or Ping Switch Wi-Fi) — the app auto-discovers your Switch IP on port 5000."));

            sp.Children.Add(BuildFtpsrvCardV1435());   // v1.4.35/v1.4.37: compact Fresh ftpsrv sysmodule panel

            // Can't connect over Wi-Fi? callout
            var helpCard = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 8) };
            var hsp = new StackPanel();
            hsp.Children.Add(new TextBlock { Text = "Can't connect over Wi-Fi?", FontWeight = FontWeights.Bold, Foreground = Amber, Margin = new Thickness(0, 0, 0, 4) });
            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            row.Children.Add(new TextBlock { Text = "Already modded? ", FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center });
            var toUsb = MakeCompactBtn("Use USB Cable (Hekate)", false);
            toUsb.Margin = new Thickness(4, 2, 6, 2);
            toUsb.Click += (s, e) => SelectPath(1);
            var toSd = MakeCompactBtn("Use SD Card Reader", false);
            toSd.Margin = new Thickness(0, 2, 10, 2);
            toSd.Click += (s, e) => SelectPath(2);
            row.Children.Add(toUsb);
            row.Children.Add(toSd);
            // v1.5.5: keep "Not modded yet?" inline immediately to the left of the Open Start from Unmodded button (never wraps apart).
            var notModdedPairV155 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) };
            notModdedTextV155 = new TextBlock { Text = "Not modded yet?", FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            notModdedPairV155.Children.Add(notModdedTextV155);
            openStartFromUnmoddedWifiBtn = MakeCompactBtn("Open Start from Unmodded…", true);
            openStartFromUnmoddedWifiBtn.Margin = new Thickness(0);
            openStartFromUnmoddedWifiBtn.VerticalAlignment = VerticalAlignment.Center;
            openStartFromUnmoddedWifiBtn.Click += (s, e) => { Close(); if (openStartFromUnmoddedAction != null) openStartFromUnmoddedAction(); };
            notModdedPairV155.Children.Add(openStartFromUnmoddedWifiBtn);
            row.Children.Add(notModdedPairV155);
            hsp.Children.Add(row);
            helpCard.Child = hsp;
            sp.Children.Add(helpCard);
            return sp;
        }

        TextBlock notModdedTextV155;
        public TextBlock NotModdedTextForTestV155 { get { return notModdedTextV155; } }
        public Button OpenStartFromUnmoddedWifiButtonForTestV155 { get { return openStartFromUnmoddedWifiBtn; } }

        FrameworkElement BuildUsbHekatePath()
        {
            var sp = new StackPanel();
            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10) };
            var csp = new StackPanel();
            csp.Children.Add(new TextBlock { Text = "USB Cable via Hekate (no removing your microSD card)", FontWeight = FontWeights.Bold, Foreground = Accent, Margin = new Thickness(0, 0, 0, 6) });
            csp.Children.Add(new TextBlock
            {
                Text = "1. Plug your Switch into this PC with a USB-C data cable and boot into Hekate (if your Switch is already modded, click Boot Hekate via RCM… below to jump straight to payload injection).\n" +
                       "2. On your Switch in Hekate, tap Tools → USB Tools → SD Card — Windows mounts your Switch SD card as a normal drive without taking the card out.\n" +
                       "3. Click Re-scan Switch (or Scan Switch / SD) — the app detects the mounted SD card automatically!",
                Foreground = Fg, FontSize = 12.5, TextWrapping = TextWrapping.Wrap
            });
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            bootHekateViaRcmBtn = MakeBtn("Boot Hekate via RCM…", true);
            bootHekateViaRcmBtn.Margin = new Thickness(0, 0, 8, 0);
            bootHekateViaRcmBtn.ToolTip = "Opens Start from Unmodded straight to Step 3 (Inject Hekate) so you can boot Hekate and mount your SD card over USB-C.";
            bootHekateViaRcmBtn.Click += (s, e) => { Close(); if (bootHekateViaRcmAction != null) bootHekateViaRcmAction(); };
            openStartFromUnmoddedUsbBtn = MakeBtn("Open Start from Unmodded…", false);
            openStartFromUnmoddedUsbBtn.Margin = new Thickness(0, 0, 0, 0);
            openStartFromUnmoddedUsbBtn.ToolTip = "Full 4-step walkthrough for brand-new / unmodded Switches (RCM, APX driver, Hekate, Starter Essentials).";
            openStartFromUnmoddedUsbBtn.Click += (s, e) => { Close(); if (openStartFromUnmoddedAction != null) openStartFromUnmoddedAction(); };
            row.Children.Add(bootHekateViaRcmBtn);
            row.Children.Add(openStartFromUnmoddedUsbBtn);
            csp.Children.Add(row);
            card.Child = csp;
            sp.Children.Add(card);

            sp.Children.Add(MakeCard("Tip: Want wireless updates next time?", Muted,
                "Once your SD card is mounted through Hekate USB, switch back to the Wi-Fi (FTP) tab and click \"Install ftpsrv to SD Card\" so future updates work wirelessly over Wi-Fi."));
            return sp;
        }

        FrameworkElement BuildSdReaderPath()
        {
            var sp = new StackPanel();
            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10) };
            var csp = new StackPanel();
            csp.Children.Add(new TextBlock { Text = "SD Card Reader (direct microSD slot)", FontWeight = FontWeights.Bold, Foreground = Amber, Margin = new Thickness(0, 0, 0, 6) });
            csp.Children.Add(new TextBlock
            {
                Text = "1. Fully power off your Switch (hold Power → Power Options → Turn Off) before removing the microSD card.\n" +
                       "2. Insert the microSD card into your PC's card reader and leave Connection Mode on Auto (or pick SD card in Settings…).\n" +
                       "3. Click Re-scan Switch (or Scan Switch / SD), push your updates, then safely eject the drive before reinserting it into your Switch.",
                Foreground = Fg, FontSize = 12.5, TextWrapping = TextWrapping.Wrap
            });
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var instFtpBtn = MakeBtn("Install ftpsrv to SD Card (for Wi-Fi next time)", true);
            instFtpBtn.Margin = new Thickness(0, 0, 8, 0);
            instFtpBtn.Click += (s, e) => { SelectPath(0); StartFtpsrvInstallV1435(); };
            row.Children.Add(instFtpBtn);
            csp.Children.Add(row);
            card.Child = csp;
            sp.Children.Add(card);

            sp.Children.Add(MakeCard("No Switch connected right now? Use Offline Push", Muted,
                "Click \"Offline Push\" in the top header to download selected updates into a ready-to-copy SD card folder on this PC."));
            return sp;
        }

        // ---------------- v1.4.35/v1.4.37: fresh ftpsrv sysmodule ----------------
        Border ftpsrvCardV1437;
        public Border FtpsrvCardForTestV1437 { get { return ftpsrvCardV1437; } }
        public TextBlock FtpsrvStatusTextForTestV1437 { get { return ftpsrvStatusV1435; } }
        void SyncFtpsrvStatusVisibilityV1437()
        {
            if (ftpsrvStatusV1435 == null) return;
            ftpsrvStatusV1435.Visibility = string.IsNullOrEmpty(ftpsrvStatusV1435.Text) ? Visibility.Collapsed : Visibility.Visible;
        }

        Button ftpsrvInstallBtnV1435, ftpsrvDownloadBtnV1435;
        TextBlock ftpsrvLinkV1435, ftpsrvStatusV1435;
        ProgressBar ftpsrvProgressV1435;
        public Button FtpsrvInstallButtonForTestV1435 { get { return ftpsrvInstallBtnV1435; } }
        public Button FtpsrvDownloadButtonForTestV1435 { get { return ftpsrvDownloadBtnV1435; } }
        public TextBlock FtpsrvLinkForTestV1435 { get { return ftpsrvLinkV1435; } }
        public string FtpsrvStatusForTestV1435 { get { return ftpsrvStatusV1435 != null ? ftpsrvStatusV1435.Text : ""; } }
        public FtpsrvFreshV1435.Result LastFtpsrvResultForTestV1435;
        public bool FtpsrvBusyForTestV1435;

        Border BuildFtpsrvCardV1435()
        {
            var b = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Top, Height = double.NaN };
            ftpsrvCardV1437 = b;
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            sp.Children.Add(new TextBlock { Text = "Fresh ftpsrv sysmodule (official ITotalJustice/ftpsrv release)", FontWeight = FontWeights.Bold, Foreground = Green, Margin = new Thickness(0, 0, 0, 5) });
            sp.Children.Add(new TextBlock { Text = "Puts the latest official ftpsrv sysmodule (atmosphere/contents/420000000000011B/) onto your Switch SD card. Uses the stock upstream files only and never changes an existing sd:/config/ftpsrv/config.ini.", Foreground = Fg, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            ftpsrvInstallBtnV1435 = MakeBtn(FtpsrvFreshV1435.InstallButtonText, true);
            ftpsrvInstallBtnV1435.Margin = new Thickness(0, 0, 8, 0);
            ftpsrvInstallBtnV1435.ToolTip = "Download the latest official ftpsrv sysmodule and extract it onto the detected Switch SD card (asks for the SD card drive/folder if none is detected).";
            ftpsrvInstallBtnV1435.Click += (s, e) => StartFtpsrvInstallV1435();
            ftpsrvDownloadBtnV1435 = MakeBtn(FtpsrvFreshV1435.DownloadButtonText, false);
            ftpsrvDownloadBtnV1435.Margin = new Thickness(0, 0, 8, 0);
            ftpsrvDownloadBtnV1435.ToolTip = "Save the latest ftpsrv sysmodule zip and a ready-to-copy SD card folder to a folder you choose.";
            ftpsrvDownloadBtnV1435.Click += (s, e) => StartFtpsrvDownloadV1435();
            row.Children.Add(ftpsrvInstallBtnV1435);
            row.Children.Add(ftpsrvDownloadBtnV1435);
            ftpsrvLinkV1435 = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = FtpsrvFreshV1435.ReleasesPageUrl };
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("ftpsrv releases on GitHub")) { Foreground = Accent };
            link.Click += (s, e) => FtpsrvFreshV1435.OpenReleasesPage();
            ftpsrvLinkV1435.Inlines.Add(link);
            ftpsrvLinkV1435.MouseLeftButtonUp += (s, e) => FtpsrvFreshV1435.OpenReleasesPage();
            row.Children.Add(ftpsrvLinkV1435);
            sp.Children.Add(row);
            ftpsrvProgressV1435 = new ProgressBar { Height = 6, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            sp.Children.Add(ftpsrvProgressV1435);
            ftpsrvStatusV1435 = new TextBlock { Text = "", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(ftpsrvStatusV1435, (s, e) => SyncFtpsrvStatusVisibilityV1437());
            sp.Children.Add(ftpsrvStatusV1435);
            b.Child = sp;
            return b;
        }

        string PickFolderV1435(string description)
        {
            if (FtpsrvFreshV1435.FolderPickerHookForTest != null) return FtpsrvFreshV1435.FolderPickerHookForTest();
            using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
                return fb.ShowDialog() == System.Windows.Forms.DialogResult.OK ? fb.SelectedPath : null;
        }

        void SetFtpsrvBusyV1435(bool on, string status)
        {
            FtpsrvBusyForTestV1435 = on;
            ftpsrvInstallBtnV1435.IsEnabled = !on;
            ftpsrvDownloadBtnV1435.IsEnabled = !on;
            ftpsrvProgressV1435.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (status != null) { ftpsrvStatusV1435.Text = status; ftpsrvStatusV1435.Foreground = Muted; }
        }

        void RunFtpsrvJobV1435(Func<Action<string>, FtpsrvFreshV1435.Result> job)
        {
            SetFtpsrvBusyV1435(true, "Starting…");
            var t = new System.Threading.Thread(() =>
            {
                FtpsrvFreshV1435.Result res;
                try { res = job(msg => Dispatcher.BeginInvoke(new Action(() => { ftpsrvStatusV1435.Text = msg; }))); }
                catch (Exception ex) { res = new FtpsrvFreshV1435.Result { Ok = false, Message = "ftpsrv: " + ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    LastFtpsrvResultForTestV1435 = res;
                    SetFtpsrvBusyV1435(false, null);
                    ftpsrvStatusV1435.Text = res.Message;
                    ftpsrvStatusV1435.Foreground = res.Ok ? Green : Amber;
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        public void StartFtpsrvInstallV1435()
        {
            if (FtpsrvBusyForTestV1435) return;
            string sdRoot = FtpsrvFreshV1435.DetectLocalSdRoot();
            if (string.IsNullOrEmpty(sdRoot))
            {
                sdRoot = PickFolderV1435("Select your Switch SD card drive or root folder (where atmosphere/ lives):");
                if (string.IsNullOrEmpty(sdRoot)) return;
            }
            RunFtpsrvJobV1435(p => FtpsrvFreshV1435.InstallToSd(sdRoot, p));
        }

        public void StartFtpsrvDownloadV1435()
        {
            if (FtpsrvBusyForTestV1435) return;
            string folder = PickFolderV1435("Choose a folder to save the fresh ftpsrv sysmodule zip and ready-to-copy SD files:");
            if (string.IsNullOrEmpty(folder)) return;
            RunFtpsrvJobV1435(p => FtpsrvFreshV1435.DownloadToFolder(folder, p));
        }

        Border MakeCard(string heading, Brush accent, string body)
        {
            var b = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeights.Bold, Foreground = accent, Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(new TextBlock { Text = body, Foreground = Fg, FontSize = 12.2, TextWrapping = TextWrapping.Wrap });
            b.Child = sp;
            return b;
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(13, 5, 13, 5), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        Button MakeCompactBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(9, 3, 9, 3), FontSize = 11.5,
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(5)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }
    }
}
