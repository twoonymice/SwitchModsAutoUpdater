// v1.3.0: Built-in "How to Connect / FTP Setup" guide dialog + Payloads result dialog with TegraRcmGUI download link.
using System;
using System.Diagnostics;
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
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));

        public ConnectGuideDialog(Window owner, Action openSettings, Action rescan, Action starter = null)
        {
            Title = "How to Connect / FTP Setup";
            Width = 650; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "How to Connect Your Switch", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "Choose whichever method is easiest for you — no manual SD card copying required once connected.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap });

            root.Children.Add(MakeCard("Option 1: Wi-Fi FTP (recommended — no removing SD card)", Green,
                "1. Install ftpsrv (ITotalJustice/ftpsrv) on your Switch SD card — either the sysmodule (atmosphere/contents/420000000000011B/) and reboot into Atmosphère, or launch /switch/ftpsrv/ftpsrv.nro from the Homebrew Menu.\n" +
                "2. Connect your PC and Switch to the same Wi-Fi network (or a Windows Mobile Hotspot).\n" +
                "3. By default ftpsrv uses port 5000 with anonymous login. If you configured a username/password in sd:/config/ftpsrv/config.ini, enter that same login in Settings… (or place a copy in ftpsrv_config.ini next to this app).\n" +
                "4. Click Check for Updates — the app auto-discovers your Switch IP on port 5000, or you can enter your Switch's IP manually in Settings… (Switch System Settings → Internet)."));

            root.Children.Add(BuildFtpsrvCardV1435());   // v1.4.35: fresh official ftpsrv sysmodule

            root.Children.Add(MakeCard("Option 2: Plug-in SD Card (no Wi-Fi needed)", Accent,
                "1. Insert your Switch microSD card into your PC (or mount it via Hekate → Tools → USB Tools → SD Card).\n" +
                "2. Leave Connection Mode on Auto (or pick SD card in Settings…) and click Check for Updates."));

            root.Children.Add(MakeCard("Option 3: Offline Manual Update Bundle", Muted,
                "Even without a Switch connected, click \"Offline Push\" at the top to download selected updates into a ready-to-copy SD card folder on your PC."));

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
            var settingsBtn = MakeBtn("Open Settings…", false);
            settingsBtn.Click += (s, e) => { Close(); if (openSettings != null) openSettings(); };
            var rescanBtn = MakeBtn("Re-scan Switch", true);
            rescanBtn.Click += (s, e) => { Close(); if (rescan != null) rescan(); };
            var closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            if (starter != null)
            {
                var stBtn = MakeBtn("Starter Essentials…", false);
                stBtn.Click += (s, e) => { Close(); starter(); };
                btnRow.Children.Add(stBtn);
            }
            btnRow.Children.Add(settingsBtn);
            btnRow.Children.Add(rescanBtn);
            btnRow.Children.Add(closeBtn);
            root.Children.Add(btnRow);

            Content = root;
        }

        // ---------------- v1.4.35: fresh ftpsrv sysmodule ----------------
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
            var b = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Top, Height = double.NaN };   // v1.4.37: hug content
            ftpsrvCardV1437 = b;
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            sp.Children.Add(new TextBlock { Text = "Fresh ftpsrv sysmodule (official ITotalJustice/ftpsrv release)", FontWeight = FontWeights.Bold, Foreground = Green, Margin = new Thickness(0, 0, 0, 5) });
            sp.Children.Add(new TextBlock { Text = "Puts the latest official ftpsrv sysmodule (atmosphere/contents/420000000000011B/) onto your Switch SD card. Uses the stock upstream files only and never changes an existing sd:/config/ftpsrv/config.ini.", Foreground = Fg, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };   // v1.4.37: no extra space under the buttons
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
            ftpsrvProgressV1435 = new ProgressBar { Height = 6, IsIndeterminate = true, Visibility = System.Windows.Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0), Foreground = Accent, Background = Panel2, BorderThickness = new Thickness(0) };
            sp.Children.Add(ftpsrvProgressV1435);
            ftpsrvStatusV1435 = new TextBlock { Text = "", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };   // v1.4.37: collapsed while empty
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
                    ftpsrvStatusV1435.Foreground = res.Ok ? Green : new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        public void StartFtpsrvInstallV1435()
        {
            if (FtpsrvBusyForTestV1435) return;
            string sd = FtpsrvFreshV1435.DetectLocalSdRoot();
            if (string.IsNullOrEmpty(sd))
            {
                ftpsrvStatusV1435.Text = "No Switch SD card detected in this PC — choose your SD card drive or folder.";
                sd = PickFolderV1435("Choose your Switch SD card drive or the root folder of the SD card");
                if (string.IsNullOrEmpty(sd)) { ftpsrvStatusV1435.Text = "ftpsrv install cancelled — no SD card folder selected."; return; }
            }
            string root = sd;
            RunFtpsrvJobV1435(p => FtpsrvFreshV1435.InstallToSd(root, p));
        }

        public void StartFtpsrvDownloadV1435()
        {
            if (FtpsrvBusyForTestV1435) return;
            string folder = PickFolderV1435("Choose where to save the ftpsrv sysmodule zip");
            if (string.IsNullOrEmpty(folder)) { ftpsrvStatusV1435.Text = "ftpsrv download cancelled — no folder selected."; return; }
            string f = folder;
            RunFtpsrvJobV1435(p => FtpsrvFreshV1435.DownloadToFolder(f, p));
        }

        Border MakeCard(string heading, Brush headingColor, string body)
        {
            var b = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 10) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeights.Bold, Foreground = headingColor, Margin = new Thickness(0, 0, 0, 5) });
            sp.Children.Add(new TextBlock { Text = body, Foreground = Fg, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19 });
            b.Child = sp;
            return b;
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(15, 6, 15, 6), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }
    }

    public class PayloadsResultDialog : Window
    {
        public const string TegraRcmGuiReleasesUrl = "https://github.com/eliboa/TegraRcmGUI/releases";
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        public PayloadsResultDialog(Window owner, Payloads.Result res)
        {
            Title = "Payloads / TegraRcmGUI";
            Width = 560; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock { Text = "Switch RCM Payloads Ready", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Fg });
            root.Children.Add(new TextBlock { Text = "Saved folder: " + res.Folder, Foreground = Muted, FontFamily = new FontFamily("Consolas"), FontSize = 12, Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap });

            var box = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
            var sp = new StackPanel();
            if (res.Saved.Count > 0)
            {
                sp.Children.Add(new TextBlock { Text = "Downloaded payload(s):", FontWeight = FontWeights.SemiBold, Foreground = Green });
                sp.Children.Add(new TextBlock { Text = string.Join("\n", res.Saved.Select(p => "• " + Path.GetFileName(p)).ToArray()), Foreground = Fg, Margin = new Thickness(0, 4, 0, 6), TextWrapping = TextWrapping.Wrap });
            }
            if (res.Problems.Count > 0)
            {
                sp.Children.Add(new TextBlock { Text = "Notes:", FontWeight = FontWeights.SemiBold, Foreground = Amber });
                sp.Children.Add(new TextBlock { Text = string.Join("\n", res.Problems.ToArray()), Foreground = Muted, Margin = new Thickness(0, 4, 0, 6), TextWrapping = TextWrapping.Wrap });
            }
            bool hasTegra = !string.IsNullOrEmpty(res.TegraRcmGui);
            sp.Children.Add(new TextBlock
            {
                Text = hasTegra
                    ? "TegraRcmGUI was found and launched. Pick one of the payloads above in TegraRcmGUI to inject it."
                    : "TegraRcmGUI was not found on this PC. Click the button below to download the official TegraRcmGUI release from GitHub.",
                Foreground = hasTegra ? Green : Amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });
            box.Child = sp;
            root.Children.Add(box);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var openFolderBtn = MakeBtn("Open Payloads Folder", false);
            openFolderBtn.Click += (s, e) => { try { Process.Start("explorer.exe", "\"" + res.Folder + "\""); } catch { } };
            row.Children.Add(openFolderBtn);

            if (!hasTegra)
            {
                var dlBtn = MakeBtn("Download TegraRcmGUI (GitHub)…", true);
                dlBtn.ToolTip = TegraRcmGuiReleasesUrl;
                dlBtn.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(TegraRcmGuiReleasesUrl) { UseShellExecute = true }); } catch { } };
                row.Children.Add(dlBtn);
            }

            var closeBtn = MakeBtn("Close", false);
            closeBtn.IsCancel = true;
            closeBtn.Click += (s, e) => Close();
            row.Children.Add(closeBtn);
            root.Children.Add(row);

            Content = root;
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }
    }
}
