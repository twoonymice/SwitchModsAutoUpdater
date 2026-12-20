// v1.4.5: WPF modal dialog for "Install Mod from Link" on the Smash Mods page.
// Supports GameBanana API v11 inspection, direct .zip/.7z/.rar links, mod type & fixed-slot guardrails,
// ARCropolis character slot remapping (c00-c07+), Live FTP or Offline SD Card installation, and auto-linking.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public class InstallModFromLinkDialog : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x26, 0x2A, 0x34));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8B, 0xF5));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x38, 0xC1, 0x72));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23));
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xEF, 0x53, 0x50));
        static readonly Brush BorderCol = new SolidColorBrush(Color.FromRgb(0x35, 0x3B, 0x4B));

        readonly Func<ISwitchFs> openSwitch;
        readonly Action<string> parentLog;

        // Result properties read by MainWindow on success
        public bool InstallSucceeded { get; private set; }
        public string InstalledFolder { get; private set; }
        public GbModProfile InstalledProfile { get; private set; }
        public GbFileInfo InstalledFile { get; private set; }
        public ModAnalysis InstalledAnalysis { get; private set; }

        // Internal staging state
        string stagingDir;
        string extractedModRoot;
        LinkParseResult parsedLink;
        GbModProfile currentProfile;
        GbFileInfo selectedFile;
        ModAnalysis currentAnalysis;
        bool folderManuallyEdited = false;
        bool busy = false;

        // UI controls
        TextBox urlBox, folderBox, logBox;
        Button fetchBtn, downloadAnalyzeBtn, installBtn, closeBtn, refreshDrivesBtn;
        Border profileCard, analysisCard, guardrailBanner;
        Image thumbImg;
        TextBlock modNameText, modMetaText, modUrlText, fileCountText, modTypeBadge, guardrailText, validationText, destPreviewText, statusText;
        ComboBox filePicker, targetModeBox, sdDriveBox;
        StackPanel filePickerRow, slotRowsPanel, sdDriveRow;
        CheckBox overrideCheck;

        class SlotRowControl
        {
            public FighterSlotInfo Info;
            public ComboBox TargetBox;
        }
        readonly List<SlotRowControl> slotControls = new List<SlotRowControl>();

        public InstallModFromLinkDialog(Window owner, Func<ISwitchFs> openSwitchFs, Action<string> logCallback)
        {
            Owner = owner;
            openSwitch = openSwitchFs;
            parentLog = logCallback;
            Title = "Install Smash Mod from Link";
            Width = 760; Height = 700; MinWidth = 660; MinHeight = 560;
            Background = Bg; Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Closed += (s, e) => CleanupStaging();
            BuildUi();
        }

        Button MakeBtn(string text, bool primary, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = primary ? Accent : Panel2,
                Foreground = Fg,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (onClick != null) b.Click += onClick;
            return b;
        }

        void BuildUi()
        {
            var root = new DockPanel { Margin = new Thickness(16) };

            // Bottom action bar
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = true };
            var bottomBtns = new StackPanel { Orientation = Orientation.Horizontal };
            installBtn = MakeBtn("Install Mod", true, (s, e) => StartInstall());
            installBtn.FontWeight = FontWeights.Bold;
            installBtn.IsEnabled = false;
            closeBtn = MakeBtn("Close", false, (s, e) => Close());
            closeBtn.Margin = new Thickness(0);
            bottomBtns.Children.Add(installBtn);
            bottomBtns.Children.Add(closeBtn);
            DockPanel.SetDock(bottomBtns, Dock.Right);
            bottom.Children.Add(bottomBtns);
            statusText = new TextBlock { Text = "Paste a GameBanana mod URL or direct .zip / .7z / .rar link to begin.", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
            bottom.Children.Add(statusText);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            // Scrollable body
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel();

            // ---- Step 1: Link Input ----
            body.Children.Add(new TextBlock { Text = "1. Mod Link (GameBanana URL or Direct Archive)", FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            var linkRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
            fetchBtn = MakeBtn("Fetch / Inspect", true, (s, e) => StartFetch());
            fetchBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(fetchBtn, Dock.Right);
            linkRow.Children.Add(fetchBtn);
            urlBox = new TextBox
            {
                Background = Panel, Foreground = Fg, BorderBrush = BorderCol,
                Padding = new Thickness(8, 6, 8, 6), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Example: https://gamebanana.com/mods/123456 or https://example.com/my_skin.zip"
            };
            urlBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter && !busy) StartFetch(); };
            linkRow.Children.Add(urlBox);
            body.Children.Add(linkRow);

            // ---- Profile / File Picker Card ----
            profileCard = new Border
            {
                Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            var profStack = new StackPanel();
            var profTop = new DockPanel { LastChildFill = true };
            var thumbWrap = new Border
            {
                Width = 112, Height = 68, Background = Panel2, CornerRadius = new CornerRadius(5),
                Margin = new Thickness(0, 0, 12, 0), ClipToBounds = true
            };
            thumbImg = new Image { Stretch = Stretch.UniformToFill };
            thumbWrap.Child = thumbImg;
            DockPanel.SetDock(thumbWrap, Dock.Left);
            profTop.Children.Add(thumbWrap);

            var profInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            modNameText = new TextBlock { FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Fg, TextWrapping = TextWrapping.Wrap };
            modMetaText = new TextBlock { FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 3, 0, 2), TextWrapping = TextWrapping.Wrap };
            modUrlText = new TextBlock { FontSize = 11, Foreground = Accent, Cursor = System.Windows.Input.Cursors.Hand, TextDecorations = TextDecorations.Underline };
            modUrlText.MouseLeftButtonUp += (s, e) =>
            {
                if (currentProfile != null && !string.IsNullOrEmpty(currentProfile.ProfileUrl))
                {
                    try { Process.Start(currentProfile.ProfileUrl); } catch { }
                }
            };
            profInfo.Children.Add(modNameText);
            profInfo.Children.Add(modMetaText);
            profInfo.Children.Add(modUrlText);
            profTop.Children.Add(profInfo);
            profStack.Children.Add(profTop);

            filePickerRow = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            filePickerRow.Children.Add(new TextBlock { Text = "Downloadable file:", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
            var fpDock = new DockPanel { LastChildFill = true };
            downloadAnalyzeBtn = MakeBtn("Download & Analyze", true, (s, e) => StartDownloadAndAnalyze());
            downloadAnalyzeBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(downloadAnalyzeBtn, Dock.Right);
            fpDock.Children.Add(downloadAnalyzeBtn);
            filePicker = new ComboBox { Background = Panel2, Foreground = Brushes.Black, Padding = new Thickness(6, 5, 6, 5) };
            fpDock.Children.Add(filePicker);
            filePickerRow.Children.Add(fpDock);
            profStack.Children.Add(filePickerRow);
            profileCard.Child = profStack;
            body.Children.Add(profileCard);

            // ---- Step 2: Mod Analysis & Slot Remapping ----
            analysisCard = new Border
            {
                Background = Panel, BorderBrush = BorderCol, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            var anStack = new StackPanel();
            var anHeader = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
            anHeader.Children.Add(new TextBlock { Text = "2. Mod Inspection & Character Slot Remapping", FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center });
            var badgeBorder = new Border { Background = Panel2, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            modTypeBadge = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Accent };
            badgeBorder.Child = modTypeBadge;
            anHeader.Children.Add(badgeBorder);
            fileCountText = new TextBlock { FontSize = 12, Foreground = Muted, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            anHeader.Children.Add(fileCountText);
            anStack.Children.Add(anHeader);

            guardrailBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x26, 0x1A)),
                BorderBrush = Amber, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed
            };
            var grStack = new StackPanel();
            guardrailText = new TextBlock { Foreground = Fg, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            grStack.Children.Add(guardrailText);
            overrideCheck = new CheckBox
            {
                Content = "Override anyway (advanced) — I understand remapping may break fixed-slot references",
                Foreground = Amber, FontSize = 12, Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            overrideCheck.Checked += (s, e) => RefreshSlotDropdownEnabled();
            overrideCheck.Unchecked += (s, e) => RefreshSlotDropdownEnabled();
            grStack.Children.Add(overrideCheck);
            guardrailBanner.Child = grStack;
            anStack.Children.Add(guardrailBanner);

            slotRowsPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
            anStack.Children.Add(slotRowsPanel);

            validationText = new TextBlock { Foreground = Red, FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 4) };
            anStack.Children.Add(validationText);

            // ---- Step 3: Destination & Target ----
            anStack.Children.Add(new Border { Height = 1, Background = Panel2, Margin = new Thickness(0, 8, 0, 10) });
            anStack.Children.Add(new TextBlock { Text = "3. Destination & Install Target", FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });

            anStack.Children.Add(new TextBlock { Text = "Mod folder name (FAT32-safe):", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 3) });
            folderBox = new TextBox { Background = Panel2, Foreground = Fg, BorderBrush = BorderCol, Padding = new Thickness(8, 5, 8, 5) };
            folderBox.TextChanged += (s, e) => { if (folderBox.IsFocused) folderManuallyEdited = true; UpdateDestPreview(); };
            anStack.Children.Add(folderBox);

            destPreviewText = new TextBlock { Foreground = Green, FontSize = 12, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
            anStack.Children.Add(destPreviewText);

            var targetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            targetRow.Children.Add(new TextBlock { Text = "Install via:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            targetModeBox = new ComboBox { Width = 280, Padding = new Thickness(6, 4, 6, 4) };
            targetModeBox.Items.Add("Auto (Live Wi-Fi FTP / Connected Switch SD)");
            targetModeBox.Items.Add("Offline SD Card (Choose Drive Letter)");
            targetModeBox.SelectedIndex = 0;
            targetModeBox.SelectionChanged += (s, e) =>
            {
                bool offline = targetModeBox.SelectedIndex == 1;
                sdDriveRow.Visibility = offline ? Visibility.Visible : Visibility.Collapsed;
                if (offline) PopulateSdDrives();
                UpdateDestPreview();
            };
            targetRow.Children.Add(targetModeBox);
            anStack.Children.Add(targetRow);

            sdDriveRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4), Visibility = Visibility.Collapsed };
            sdDriveRow.Children.Add(new TextBlock { Text = "SD Drive:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            sdDriveBox = new ComboBox { Width = 240, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 8, 0) };
            sdDriveBox.SelectionChanged += (s, e) => UpdateDestPreview();
            refreshDrivesBtn = MakeBtn("Refresh Drives", false, (s, e) => PopulateSdDrives());
            refreshDrivesBtn.Padding = new Thickness(10, 4, 10, 4);
            sdDriveRow.Children.Add(sdDriveBox);
            sdDriveRow.Children.Add(refreshDrivesBtn);
            anStack.Children.Add(sdDriveRow);

            analysisCard.Child = anStack;
            body.Children.Add(analysisCard);

            // Compact progress log
            body.Children.Add(new TextBlock { Text = "Activity Log:", Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 0, 0, 3) });
            logBox = new TextBox
            {
                IsReadOnly = true, Background = Panel, Foreground = Muted, BorderBrush = BorderCol,
                FontFamily = new FontFamily("Consolas"), FontSize = 11, Height = 96,
                TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            body.Children.Add(logBox);

            scroll.Content = body;
            root.Children.Add(scroll);
            Content = root;
        }

        void Log(string msg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine);
                logBox.ScrollToEnd();
                statusText.Text = msg;
                if (parentLog != null) parentLog("[LinkInstall] " + msg);
            }));
        }

        void SetBusy(bool isBusy, string status)
        {
            busy = isBusy;
            fetchBtn.IsEnabled = !isBusy;
            downloadAnalyzeBtn.IsEnabled = !isBusy;
            urlBox.IsEnabled = !isBusy;
            closeBtn.IsEnabled = !isBusy;
            if (status != null) statusText.Text = status;
            UpdateInstallButtonState();
        }

        void PopulateSdDrives()
        {
            sdDriveBox.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    if (d.DriveType == DriveType.Removable || d.DriveType == DriveType.Fixed)
                    {
                        bool looksSwitch = Directory.Exists(Path.Combine(d.RootDirectory.FullName, "atmosphere"))
                            || Directory.Exists(Path.Combine(d.RootDirectory.FullName, "ultimate"));
                        string label = d.RootDirectory.FullName + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : " (" + d.VolumeLabel + ")") + (looksSwitch ? " [Switch SD]" : "");
                        sdDriveBox.Items.Add(new ComboBoxItem { Content = label, Tag = d.RootDirectory.FullName });
                    }
                }
                catch { }
            }
            // Prefer a detected Switch SD drive
            int pick = -1;
            for (int i = 0; i < sdDriveBox.Items.Count; i++)
            {
                var item = sdDriveBox.Items[i] as ComboBoxItem;
                if (item != null && item.Content.ToString().Contains("[Switch SD]")) { pick = i; break; }
            }
            if (pick < 0 && sdDriveBox.Items.Count > 0) pick = 0;
            if (pick >= 0) sdDriveBox.SelectedIndex = pick;
        }

        void StartFetch()
        {
            if (busy) return;
            var parsed = ModLinkEngine.ParseInputUrl(urlBox.Text);
            if (parsed.Kind == ModLinkKind.Invalid)
            {
                MessageBox.Show(this, parsed.Error, "Invalid Mod Link", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            parsedLink = parsed;
            currentProfile = null;
            selectedFile = null;
            currentAnalysis = null;
            folderManuallyEdited = false;
            analysisCard.Visibility = Visibility.Collapsed;
            profileCard.Visibility = Visibility.Collapsed;
            installBtn.IsEnabled = false;

            if (parsed.Kind == ModLinkKind.DirectArchive)
            {
                profileCard.Visibility = Visibility.Visible;
                thumbImg.Source = null;
                modNameText.Text = Path.GetFileNameWithoutExtension(parsed.SuggestedFileName);
                modMetaText.Text = "Direct archive link (" + Path.GetExtension(parsed.SuggestedFileName) + ")";
                modUrlText.Text = parsed.NormalizedUrl;
                filePicker.Items.Clear();
                selectedFile = new GbFileInfo { FileName = parsed.SuggestedFileName, DownloadUrl = parsed.NormalizedUrl };
                filePicker.Items.Add(new ComboBoxItem { Content = parsed.SuggestedFileName, Tag = selectedFile });
                filePicker.SelectedIndex = 0;
                Log("Direct archive detected: " + parsed.SuggestedFileName);
                StartDownloadAndAnalyze();
                return;
            }

            SetBusy(true, "Fetching GameBanana mod #" + parsed.GameBananaModId + "…");
            Log("Querying GameBanana API v11 for mod #" + parsed.GameBananaModId + "…");
            var t = new Thread(() =>
            {
                GbModProfile prof = null;
                try { prof = GameBananaClient.FetchProfile(parsed.GameBananaModId, false); }
                catch { prof = null; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusy(false, null);
                    if (prof == null)
                    {
                        Log("Could not load GameBanana mod #" + parsed.GameBananaModId + ".");
                        MessageBox.Show(this, "Could not fetch mod details from GameBanana (mod #" + parsed.GameBananaModId + "). Check the URL and your internet connection.", "GameBanana Fetch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    ShowProfile(prof);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void ShowProfile(GbModProfile prof)
        {
            currentProfile = prof;
            profileCard.Visibility = Visibility.Visible;
            modNameText.Text = !string.IsNullOrEmpty(prof.Name) ? prof.Name : ("GameBanana Mod #" + prof.ModId);
            var metaParts = new List<string>();
            if (!string.IsNullOrEmpty(prof.Author)) metaParts.Add("By " + prof.Author);
            if (!string.IsNullOrEmpty(prof.Category)) metaParts.Add(prof.Category);
            if (!string.IsNullOrEmpty(prof.LatestDisplay)) metaParts.Add("Latest: " + prof.LatestDisplay);
            modMetaText.Text = string.Join("  •  ", metaParts.ToArray());
            modUrlText.Text = prof.ProfileUrl;

            thumbImg.Source = null;
            if (!string.IsNullOrEmpty(prof.ThumbnailUrl))
                LoadThumbnailAsync(prof.ThumbnailUrl);

            filePicker.Items.Clear();
            foreach (var f in prof.Files)
            {
                string label = f.FileName + " (" + ModLinkEngine.FormatBytes(f.FileSize) + ")";
                if (!string.IsNullOrEmpty(f.Description)) label += " — " + f.Description;
                filePicker.Items.Add(new ComboBoxItem { Content = label, Tag = f });
            }
            if (filePicker.Items.Count == 0)
            {
                Log("No downloadable files listed on this GameBanana mod page.");
                MessageBox.Show(this, "This GameBanana mod page has no downloadable archive files.", "No Files Found", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // Prefer primary .zip file
            int pickIdx = 0;
            for (int i = 0; i < prof.Files.Count; i++)
            {
                if (prof.Files[i].FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { pickIdx = i; break; }
            }
            filePicker.SelectedIndex = pickIdx;
            Log("Loaded \"" + prof.Name + "\" (" + prof.Files.Count + " file(s) available).");

            if (prof.Files.Count == 1)
            {
                StartDownloadAndAnalyze();
            }
            else
            {
                statusText.Text = "Select a file from the dropdown and click \"Download & Analyze\".";
            }
        }

        void LoadThumbnailAsync(string url)
        {
            var t = new Thread(() =>
            {
                try
                {
                    using (var wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "SwitchModsAutoUpdater/" + RemoteSources.AppVersion);
                        byte[] bytes = wc.DownloadData(url);
                        var bmp = new BitmapImage();
                        using (var ms = new MemoryStream(bytes))
                        {
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                        }
                        Dispatcher.BeginInvoke(new Action(() => { thumbImg.Source = bmp; }));
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        void StartDownloadAndAnalyze()
        {
            if (busy) return;
            var selItem = filePicker.SelectedItem as ComboBoxItem;
            var fileInfo = selItem != null ? selItem.Tag as GbFileInfo : null;
            if (fileInfo == null || string.IsNullOrEmpty(fileInfo.DownloadUrl))
            {
                MessageBox.Show(this, "Select a file to download first.", "No File Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            selectedFile = fileInfo;
            analysisCard.Visibility = Visibility.Collapsed;
            SetBusy(true, "Downloading & inspecting " + fileInfo.FileName + "…");

            var t = new Thread(() =>
            {
                CleanupStaging();
                stagingDir = Path.Combine(Path.GetTempPath(), "SwitchModsAutoUpdater", "link_install_" + Guid.NewGuid().ToString("N"));
                string archivePath = Path.Combine(stagingDir, "download", string.IsNullOrEmpty(fileInfo.FileName) ? "mod.zip" : fileInfo.FileName);
                string extractDir = Path.Combine(stagingDir, "extracted");

                try
                {
                    ModLinkEngine.DownloadFile(fileInfo.DownloadUrl, archivePath, m => Log(m));
                    Log("Extracting " + Path.GetFileName(archivePath) + "…");
                    string err;
                    if (!ModLinkEngine.ExtractArchive(archivePath, extractDir, out err))
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            SetBusy(false, "Extraction failed.");
                            Log("ERROR: " + err);
                            MessageBox.Show(this, err, "Archive Extraction Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }));
                        return;
                    }

                    extractedModRoot = ModLinkEngine.FindModRoot(extractDir);
                    Log("Detected mod root: " + extractedModRoot.Substring(extractDir.Length).TrimStart('\\', '/'));
                    var analysis = ModLinkEngine.AnalyzeMod(extractedModRoot);
                    Log("Classified as " + analysis.ModTypeLabel + " (" + analysis.FileCount + " file(s), " + analysis.Slots.Count + " slot(s)).");

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, "Ready to configure and install.");
                        ShowAnalysis(analysis);
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, "Download or inspection failed.");
                        Log("ERROR: " + ex.Message);
                        MessageBox.Show(this, "Could not download or inspect the mod archive:\n\n" + ex.Message, "Download Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void ShowAnalysis(ModAnalysis analysis)
        {
            currentAnalysis = analysis;
            analysisCard.Visibility = Visibility.Visible;
            modTypeBadge.Text = analysis.ModTypeLabel;
            fileCountText.Text = analysis.FileCount + " file(s) detected";

            overrideCheck.IsChecked = false;
            if (!string.IsNullOrEmpty(analysis.GuardrailReason))
            {
                guardrailBanner.Visibility = Visibility.Visible;
                guardrailBanner.BorderBrush = analysis.HasFixedSlotWarning ? Amber : BorderCol;
                guardrailText.Text = analysis.GuardrailReason;
                overrideCheck.Visibility = analysis.AllowAdvancedOverride ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                guardrailBanner.Visibility = Visibility.Collapsed;
                overrideCheck.Visibility = Visibility.Collapsed;
            }

            slotRowsPanel.Children.Clear();
            slotControls.Clear();
            if (analysis.Slots.Count > 0)
            {
                slotRowsPanel.Children.Add(new TextBlock
                {
                    Text = "Detected Character Slots (choose target slot per fighter):",
                    Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 6)
                });
                foreach (var sl in analysis.Slots)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5), LastChildFill = false };
                    string srcHint = sl.Sources.Count > 0 ? "  (" + string.Join(", ", sl.Sources.ToArray()) + ")" : "";
                    var lbl = new TextBlock
                    {
                        Text = sl.Fighter + " — " + sl.Slot + srcHint,
                        Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Width = 300
                    };
                    var arrow = new TextBlock { Text = "→", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
                    var box = new ComboBox { Width = 170, Padding = new Thickness(6, 3, 6, 3) };
                    box.Items.Add(new ComboBoxItem { Content = "Keep " + sl.Slot, Tag = sl.Slot });
                    for (int i = 0; i <= 7; i++)
                    {
                        string s = "c0" + i;
                        box.Items.Add(new ComboBoxItem { Content = s + (s == sl.Slot ? " (original)" : ""), Tag = s });
                    }
                    if (sl.SlotIndex > 7)
                        box.Items.Add(new ComboBoxItem { Content = sl.Slot + " (extra)", Tag = sl.Slot });
                    box.SelectedIndex = 0;
                    box.SelectionChanged += (s, e) => OnSlotSelectionChanged();

                    row.Children.Add(lbl);
                    row.Children.Add(arrow);
                    row.Children.Add(box);
                    slotRowsPanel.Children.Add(row);
                    slotControls.Add(new SlotRowControl { Info = sl, TargetBox = box });
                }
            }

            RefreshSlotDropdownEnabled();
            folderBox.IsEnabled = !analysis.IsPureSkylinePlugin;
            UpdateSuggestedFolderName();
            UpdateDestPreview();
            UpdateInstallButtonState();
        }

        void RefreshSlotDropdownEnabled()
        {
            bool enabled = currentAnalysis != null && (currentAnalysis.IsRemappable || (currentAnalysis.AllowAdvancedOverride && overrideCheck.IsChecked == true));
            foreach (var sc in slotControls)
            {
                sc.TargetBox.IsEnabled = enabled;
                if (!enabled) sc.TargetBox.SelectedIndex = 0;
            }
            OnSlotSelectionChanged();
        }

        List<SlotRemapRequest> CollectRemapRequests()
        {
            var list = new List<SlotRemapRequest>();
            foreach (var sc in slotControls)
            {
                var item = sc.TargetBox.SelectedItem as ComboBoxItem;
                string toSlot = item != null ? (item.Tag as string ?? sc.Info.Slot) : sc.Info.Slot;
                list.Add(new SlotRemapRequest
                {
                    Fighter = sc.Info.Fighter,
                    FromSlot = sc.Info.Slot,
                    ToSlot = toSlot
                });
            }
            return list;
        }

        void OnSlotSelectionChanged()
        {
            if (currentAnalysis == null) return;
            string err;
            var reqs = CollectRemapRequests();
            bool valid = ModLinkEngine.ValidateRemaps(currentAnalysis.Slots, reqs, out err);
            validationText.Text = valid ? "" : err;
            validationText.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            if (!folderManuallyEdited) UpdateSuggestedFolderName();
            UpdateInstallButtonState();
        }

        void UpdateSuggestedFolderName()
        {
            if (currentAnalysis == null) return;
            string baseName = currentProfile != null && !string.IsNullOrEmpty(currentProfile.Name)
                ? currentProfile.Name
                : (currentAnalysis.InfoToml != null && !string.IsNullOrEmpty(currentAnalysis.InfoToml.DisplayName)
                    ? currentAnalysis.InfoToml.DisplayName
                    : (selectedFile != null ? Path.GetFileNameWithoutExtension(selectedFile.FileName) : "SmashMod"));
            string sanitized = ModLinkEngine.SanitizeFat32FolderName(baseName, CollectRemapRequests());
            folderBox.Text = sanitized;
        }

        void UpdateDestPreview()
        {
            if (currentAnalysis == null) return;
            bool offline = targetModeBox.SelectedIndex == 1;
            string prefix = "sd:/";
            if (offline)
            {
                var sel = sdDriveBox.SelectedItem as ComboBoxItem;
                string drv = sel != null ? (sel.Tag as string ?? "") : "";
                prefix = string.IsNullOrEmpty(drv) ? "<Select SD Drive>:\\" : drv;
            }
            if (currentAnalysis.IsPureSkylinePlugin)
            {
                destPreviewText.Text = "Destination: " + prefix + ModLinkEngine.SkylinePluginsRelPath + "/ (" + currentAnalysis.NroFiles.Count + " .nro file(s))";
            }
            else
            {
                string folder = ModLinkEngine.SanitizeFat32FolderName(folderBox.Text, null);
                destPreviewText.Text = "Destination: " + prefix + "ultimate/mods/" + folder + "/";
            }
        }

        void UpdateInstallButtonState()
        {
            if (busy || currentAnalysis == null) { installBtn.IsEnabled = false; return; }
            string err;
            bool valid = ModLinkEngine.ValidateRemaps(currentAnalysis.Slots, CollectRemapRequests(), out err);
            installBtn.IsEnabled = valid;
        }

        void StartInstall()
        {
            if (busy || currentAnalysis == null || string.IsNullOrEmpty(extractedModRoot)) return;

            var remaps = CollectRemapRequests();
            string valErr;
            if (!ModLinkEngine.ValidateRemaps(currentAnalysis.Slots, remaps, out valErr))
            {
                MessageBox.Show(this, valErr, "Slot Conflict", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string destFolder = currentAnalysis.IsPureSkylinePlugin
                ? ""
                : ModLinkEngine.SanitizeFat32FolderName(folderBox.Text, null);
            bool useOfflineSd = targetModeBox.SelectedIndex == 1;
            string offlineRoot = null;
            if (useOfflineSd)
            {
                var sel = sdDriveBox.SelectedItem as ComboBoxItem;
                offlineRoot = sel != null ? sel.Tag as string : null;
                if (string.IsNullOrEmpty(offlineRoot) || !Directory.Exists(offlineRoot))
                {
                    MessageBox.Show(this, "Please select a connected SD card drive letter.", "No SD Drive Selected", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            var changedRemaps = remaps.Where(r => r.IsChange).ToList();
            string remapSummary = changedRemaps.Count > 0
                ? "\nSlot remaps: " + string.Join(", ", changedRemaps.Select(r => r.Fighter + " " + r.FromSlot + "→" + r.ToSlot).ToArray())
                : "\nSlots: keeping original slots";
            string destDesc = currentAnalysis.IsPureSkylinePlugin
                ? "sd:/" + ModLinkEngine.SkylinePluginsRelPath + "/"
                : "sd:/ultimate/mods/" + destFolder + "/";

            var confirm = MessageBox.Show(this,
                "Install this mod now?\n\n" +
                "Destination: " + destDesc + remapSummary + "\n" +
                "Target: " + (useOfflineSd ? ("Offline SD " + offlineRoot) : "Auto (Live Wi-Fi FTP / Connected SD)") + "\n\n" +
                "Existing files at the destination will be backed up first, and every uploaded file is size-verified.",
                "Confirm Mod Install", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            SetBusy(true, "Installing mod…");
            var analysisRef = currentAnalysis;
            var profileRef = currentProfile;
            var fileRef = selectedFile;
            string modRootRef = extractedModRoot;

            var t = new Thread(() =>
            {
                try
                {
                    if (changedRemaps.Count > 0)
                    {
                        Log("Applying " + changedRemaps.Count + " character slot remap(s)…");
                        var remapRes = ModLinkEngine.ApplySlotRemaps(modRootRef, remaps);
                        foreach (var l in remapRes.Log) Log(l);
                        if (!remapRes.Ok)
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                SetBusy(false, "Slot remapping failed.");
                                MessageBox.Show(this, remapRes.Error, "Slot Remapping Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                            }));
                            return;
                        }
                    }

                    IPushTarget target = null;
                    if (useOfflineSd)
                    {
                        target = new SdPushTarget(offlineRoot);
                    }
                    else if (openSwitch != null)
                    {
                        var fs = openSwitch();
                        if (fs != null) target = PushEngine.Wrap(fs, null);
                    }

                    var installRes = ModLinkEngine.InstallStagedMod(modRootRef, destFolder, analysisRef.IsPureSkylinePlugin, target, m => Log(m));
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, installRes.Message);
                        if (installRes.Ok)
                        {
                            InstallSucceeded = true;
                            InstalledFolder = destFolder;
                            InstalledProfile = profileRef;
                            InstalledFile = fileRef;
                            InstalledAnalysis = analysisRef;
                            MessageBox.Show(this, installRes.Message, "Mod Installed", MessageBoxButton.OK, MessageBoxImage.Information);
                            DialogResult = true;
                            Close();
                        }
                        else if (installRes.Refused)
                        {
                            MessageBox.Show(this, installRes.Message, "Install Refused (Smash Running)", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                        else
                        {
                            MessageBox.Show(this, installRes.Message, "Install Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, "Install failed.");
                        Log("ERROR: " + ex.Message);
                        MessageBox.Show(this, "Install failed:\n\n" + ex.Message, "Install Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void CleanupStaging()
        {
            if (!string.IsNullOrEmpty(stagingDir) && Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, true); } catch { }
            }
            stagingDir = null;
        }
    }
}
