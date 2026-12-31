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
        public UploadLinkV2218 InstalledUploadV2218 { get; private set; }
        UploadLinkV2218 selectedUploadV2218;
        List<UploadLinkV2218> linkedUploadsV2218 = new List<UploadLinkV2218>();
        List<string> linkedFoldersV2218 = new List<string>();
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
        string currentThumbUrl = "";   // v1.4.10
        // v1.7.86: install-menu thumbnail gallery (GameBanana preview media / GitHub README images)
        readonly List<string> currentGalleryUrls = new List<string>();
        string currentSourceUrl = "";
        TextBlock galleryCounterText;
        // v1.7.86: installed-slot scan cache for per-slot conflict notices
        List<FighterSlotEntryV1514> installedSlotEntriesV1786;
        bool slotScanRunningV1786 = false;
        public Window LastSlotManagerForTestV1786;
        public List<string> GalleryUrlsForTestV1786 { get { return new List<string>(currentGalleryUrls); } }
        TextBlock modNameText, modMetaText, modUrlText, fileCountText, modTypeBadge, guardrailText, validationText, destPreviewText, statusText;
        ComboBox filePicker, targetModeBox, sdDriveBox;
        // v1.4.6
        Border crossPageBanner;
        TextBlock crossPageText, switchFolderLabel, switchNotesText;
        CheckBox crossPageConfirm, homebrewFlatCheck;
        StackPanel switchOptionsPanel;
        TextBox switchFolderBox, treePreviewBox;
        SwitchPackageAnalysis switchAnalysis;
        List<LinkInstallPlanItem> switchPlan = new List<LinkInstallPlanItem>();
        string smashSwitchWarning = "";
        string downloadDisplayName = "";
        StackPanel filePickerRow, slotRowsPanel, sdDriveRow;
        CheckBox overrideCheck;

        class SlotRowControl
        {
            public FighterSlotInfo Info;
            public ComboBox TargetBox;
            public TextBlock ConflictText;   // v1.7.86 orange conflict notice next to the slot
            public Button SlotsBtn;          // v1.7.86 Fighter Slots manager button
        }
        readonly List<SlotRowControl> slotControls = new List<SlotRowControl>();

        readonly bool switchMode;
        public bool SwitchMode { get { return switchMode; } }
        public string SwitchInstalledSummary { get; private set; }
        // v1.4.17: structured install metadata so MainWindow updates only the installed row(s) in place (no full rescan).
        public SwitchPackageAnalysis InstalledSwitchAnalysis { get; private set; }
        public List<LinkInstallPlanItem> InstalledSwitchPlan { get; private set; }
        public string InstalledRepo { get; private set; }
        public string InstalledVersion { get; private set; }
        public string InstalledDisplayName { get; private set; }

        public InstallModFromLinkDialog(Window owner, Func<ISwitchFs> openSwitchFs, Action<string> logCallback)
            : this(owner, openSwitchFs, logCallback, false) { }

        // v1.4.6: switchPage=true opens the dialog in Switch Mods mode (sysmodules, SD-root packs, overlays, homebrew).
        public InstallModFromLinkDialog(Window owner, Func<ISwitchFs> openSwitchFs, Action<string> logCallback, bool switchPage)
        {
            Owner = owner;
            openSwitch = openSwitchFs;
            parentLog = logCallback;
            switchMode = switchPage;
            Title = switchPage ? "Install from Link (Switch Mods)" : "Install Smash Mod from Link";
            Width = 760; Height = 700; MinWidth = 660; MinHeight = 560;
            Background = Bg; Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Closed += (s, e) => CleanupStaging();
            BuildUi();
            Loaded += (s, e) => { if (!string.IsNullOrEmpty(InitialUrl)) { string u = InitialUrl; InitialUrl = ""; PrefillAndFetch(u); } };   // v1.4.21
        }

        // v1.4.21: Popular Mods "Install" opens this dialog with the link pre-filled and fetched (same pipeline afterwards).
        public string InitialUrl = "";
        public void PrefillAndFetch(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || urlBox == null) return;
            urlBox.Text = url.Trim();
            StartFetch();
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
            installBtn = MakeBtn(switchMode ? "Install" : "Install Mod", true, (s, e) => StartInstall());
            installBtn.FontWeight = FontWeights.Bold;
            installBtn.IsEnabled = false;
            closeBtn = MakeBtn("Close", false, (s, e) => Close());
            closeBtn.Margin = new Thickness(0);
            bottomBtns.Children.Add(installBtn);
            bottomBtns.Children.Add(closeBtn);
            DockPanel.SetDock(bottomBtns, Dock.Right);
            bottom.Children.Add(bottomBtns);
            statusText = new TextBlock { Text = switchMode ? "Paste a GitHub repo/release URL or a direct .zip / .7z / .rar / .nro / .ovl link to begin." : "Paste a GameBanana mod URL, GitHub repo/release URL, or direct .zip / .7z / .rar / .nro link to begin.", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
            bottom.Children.Add(statusText);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            // Scrollable body
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var body = new StackPanel();

            // ---- Step 1: Link Input ----
            body.Children.Add(new TextBlock { Text = switchMode ? "1. Link (GitHub Repo / Release or Direct Download)" : "1. Mod Link (GameBanana, GitHub Repo / Release, or Direct Download)", FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
            var linkRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
            fetchBtn = MakeBtn("Fetch / Inspect", true, (s, e) => StartFetch());
            fetchBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(fetchBtn, Dock.Right);
            linkRow.Children.Add(fetchBtn);
            urlBox = new TextBox
            {
                Background = Panel, Foreground = Fg, BorderBrush = BorderCol,
                Padding = new Thickness(8, 6, 8, 6), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = switchMode ? "Example: https://github.com/owner/repo or https://example.com/app.nro" : "Example: https://gamebanana.com/mods/123456, https://github.com/owner/repo or https://example.com/my_skin.zip"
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
            var thumbGrid = new Grid();
            thumbGrid.Children.Add(thumbImg);
            galleryCounterText = new TextBlock
            {
                Tag = "InstallGalleryCounterV1786", Foreground = Fg, FontSize = 11, FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x10, 0x12, 0x18)),
                Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 4, 4),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed
            };
            thumbGrid.Children.Add(galleryCounterText);
            thumbWrap.Child = thumbGrid;
            thumbWrap.Tag = "InstallThumbV1786";
            // v1.7.86: click the thumbnail to open the image gallery (like Details /
            // Popular Mods), lazily fetching the full image list from the source page.
            ImageLightbox.AttachExpandGallery(thumbWrap, () => modNameText != null ? modNameText.Text : "", () => currentThumbUrl, () => thumbImg.Source,
                () =>
                {
                    var known = new List<string>(currentGalleryUrls);
                    if (known.Count > 1) return known;
                    string src = currentSourceUrl;
                    if (string.IsNullOrEmpty(src)) return known;
                    var d = EssentialsDetailsFetcherV171.Fetch(src);
                    var merged = PopularGalleryV1763.Merge(currentThumbUrl, d != null ? d.ImageUrls : null);
                    foreach (var u in known) if (!merged.Contains(u)) merged.Add(u);
                    return merged;
                });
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
                else if (currentRelease != null && !string.IsNullOrEmpty(currentRelease.HtmlUrl))
                {
                    try { Process.Start(currentRelease.HtmlUrl); } catch { }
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
            filePicker = new ComboBox { Background = Panel2, Foreground = Fg, Padding = new Thickness(6, 5, 6, 5) };   // v1.4.24: light text on dark background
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
            folderBox.TextChanged += (s, e) => { if (folderBox.IsFocused) folderManuallyEdited = true; UpdateDestPreview(); PaintSlotConflictsV1786(); };   // v1.7.86
            anStack.Children.Add(folderBox);

            destPreviewText = new TextBlock { Foreground = Green, FontSize = 12, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
            anStack.Children.Add(destPreviewText);

            // v1.4.6: cross-page safety warning
            crossPageBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x33, 0x1E, 0x1E)),
                BorderBrush = Red, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed
            };
            var cpStack = new StackPanel();
            crossPageText = new TextBlock { Foreground = Fg, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            cpStack.Children.Add(crossPageText);
            crossPageConfirm = new CheckBox
            {
                Foreground = Amber, FontSize = 12, Margin = new Thickness(0, 6, 0, 0),
                Content = switchMode ? "Install anyway from the Switch Mods page (uses the Smash destination shown above)" : "Install anyway from the Smash Mods page (uses Switch SD-root paths)"
            };
            crossPageConfirm.Checked += (s, e) => { RebuildSwitchPlan(); UpdateDestPreview(); UpdateInstallButtonState(); };
            crossPageConfirm.Unchecked += (s, e) => { RebuildSwitchPlan(); UpdateDestPreview(); UpdateInstallButtonState(); };
            cpStack.Children.Add(crossPageConfirm);
            crossPageBanner.Child = cpStack;
            anStack.Children.Add(crossPageBanner);

            // v1.4.6: Switch Mods destination options
            switchOptionsPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
            switchFolderLabel = new TextBlock { Text = "Homebrew app folder name (FAT32-safe):", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 3) };
            switchOptionsPanel.Children.Add(switchFolderLabel);
            switchFolderBox = new TextBox { Background = Panel2, Foreground = Fg, BorderBrush = BorderCol, Padding = new Thickness(8, 5, 8, 5) };
            switchFolderBox.TextChanged += (s, e) => { RebuildSwitchPlan(); UpdateDestPreview(); };
            switchOptionsPanel.Children.Add(switchFolderBox);
            homebrewFlatCheck = new CheckBox { Content = "Place the .nro directly in sd:/switch/ (no app folder)", Foreground = Fg, FontSize = 12, Margin = new Thickness(0, 6, 0, 4) };
            homebrewFlatCheck.Checked += (s, e) => { RebuildSwitchPlan(); UpdateDestPreview(); };
            homebrewFlatCheck.Unchecked += (s, e) => { RebuildSwitchPlan(); UpdateDestPreview(); };
            switchOptionsPanel.Children.Add(homebrewFlatCheck);
            switchNotesText = new TextBlock { Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
            switchOptionsPanel.Children.Add(switchNotesText);
            switchOptionsPanel.Children.Add(new TextBlock { Text = "File tree preview (destination on SD card):", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 4, 0, 3) });
            treePreviewBox = new TextBox
            {
                IsReadOnly = true, Background = Panel2, Foreground = Fg, BorderBrush = BorderCol,
                FontFamily = new FontFamily("Consolas"), FontSize = 11, MaxHeight = 150,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            switchOptionsPanel.Children.Add(treePreviewBox);
            anStack.Children.Add(switchOptionsPanel);

            var targetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            targetRow.Children.Add(new TextBlock { Text = "Install via:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            targetModeBox = new ComboBox { Width = 280, Padding = new Thickness(6, 4, 6, 4) };
            targetModeBox.Items.Add("Auto (Live Wi-Fi FTP / Connected Switch SD)");
            targetModeBox.Items.Add("Offline SD Card (Choose Drive Letter)");
            targetModeBox.SelectedIndex = 0;
            if (EmulatorModeV200.On) { targetModeBox.Items.Clear(); targetModeBox.Items.Add(EmulatorModeV200.Active.Name + " emulator"); targetModeBox.SelectedIndex = 0; }   // v2.0.0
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

        bool mainWriteNotifiedV1435 = false;
        void NotifyMainWriteV1435(bool start)
        {
            if (start && !mainWriteNotifiedV1435) { mainWriteNotifiedV1435 = true; MainWriteNotifierV1435.Begin(Owner, "Installing mod"); }
            else if (!start && mainWriteNotifiedV1435) { mainWriteNotifiedV1435 = false; MainWriteNotifierV1435.End(Owner); }
        }
        protected override void OnClosed(EventArgs e) { NotifyMainWriteV1435(false); base.OnClosed(e); }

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
            if (switchMode && parsed.Kind == ModLinkKind.GameBanana)
            {
                MessageBox.Show(this, "GameBanana links are supported on the Smash Mods page. On the Switch Mods page, paste a GitHub repo/release URL or a direct .zip / .7z / .rar / .nro / .ovl link.", "Unsupported Link", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (parsed.Kind == ModLinkKind.Invalid)
            {
                MessageBox.Show(this, parsed.Error, "Invalid Mod Link", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            parsedLink = parsed;
            SetGalleryUrlsV1786(null, "");
            installedSlotEntriesV1786 = null;
            currentProfile = null;
            selectedFile = null;
            currentAnalysis = null;
            switchAnalysis = null;
            smashSwitchWarning = "";
            currentRelease = null;
            folderManuallyEdited = false;
            analysisCard.Visibility = Visibility.Collapsed;
            profileCard.Visibility = Visibility.Collapsed;
            installBtn.IsEnabled = false;

            if (parsed.Kind == ModLinkKind.GitHubRelease)
            {
                StartGitHubFetch(parsed.GitHub);
                return;
            }

            if (parsed.Kind == ModLinkKind.DirectArchive || parsed.Kind == ModLinkKind.DirectFile)
            {
                profileCard.Visibility = Visibility.Visible;
                thumbImg.Source = null; currentThumbUrl = ""; SetGalleryUrlsV1786(null, "");
                modNameText.Text = Path.GetFileNameWithoutExtension(parsed.SuggestedFileName);
                modMetaText.Text = (parsed.Kind == ModLinkKind.DirectFile ? "Direct file link (" : "Direct archive link (") + Path.GetExtension(parsed.SuggestedFileName) + ")";
                modUrlText.Text = parsed.NormalizedUrl;
                filePicker.Items.Clear();
                selectedFile = new GbFileInfo { FileName = parsed.SuggestedFileName, DownloadUrl = parsed.NormalizedUrl };
                filePicker.Items.Add(new ComboBoxItem { Content = parsed.SuggestedFileName, Tag = selectedFile });
                filePicker.SelectedIndex = 0;
                Log("Direct download detected: " + parsed.SuggestedFileName);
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
                var linkedV2218 = new List<UploadLinkV2218>();
                var linkedNamesV2218 = new List<string>();
                if (prof != null && !switchMode)
                {
                    try
                    {
                        foreach (var m in GameBananaClient.LoadMappings().Values)
                        {
                            if (m == null || m.ModId != prof.ModId) continue;
                            var r = UploadMatchV2218.Resolve(m, prof, true);
                            if (r.Link != null)
                            {
                                linkedV2218.Add(r.Link);
                                linkedNamesV2218.Add(m.Folder);
                            }
                        }
                    }
                    catch { }
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusy(false, null);
                    if (prof == null)
                    {
                        Log("Could not load GameBanana mod #" + parsed.GameBananaModId + ".");
                        MessageBox.Show(this, "Could not fetch mod details from GameBanana (mod #" + parsed.GameBananaModId + "). Check the URL and your internet connection.", "GameBanana Fetch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    linkedUploadsV2218 = linkedV2218;
                    linkedFoldersV2218 = linkedNamesV2218;
                    ShowProfile(prof);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        GitHubReleaseInfo currentRelease;

        void StartGitHubFetch(GitHubLinkInfo gh)
        {
            SetBusy(true, "Fetching GitHub release for " + gh.Owner + "/" + gh.Repo + "…");
            Log("Querying GitHub releases for " + gh.Owner + "/" + gh.Repo + (gh.Kind == GitHubLinkKind.TaggedRelease ? " (tag " + gh.Tag + ")" : " (latest)") + "…");
            var t = new Thread(() =>
            {
                GitHubReleaseInfo rel;
                try { rel = GitHubLinkEngine.FetchRelease(gh); }
                catch (Exception ex) { rel = new GitHubReleaseInfo { Error = ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusy(false, null);
                    if (rel == null || !rel.Ok)
                    {
                        string err = rel != null ? rel.Error : "Unknown error";
                        Log("ERROR: " + err);
                        MessageBox.Show(this, err, "GitHub Release Lookup Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    ShowGitHubRelease(rel);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void ShowGitHubRelease(GitHubReleaseInfo rel)
        {
            currentRelease = rel;
            profileCard.Visibility = Visibility.Visible;
            thumbImg.Source = null; currentThumbUrl = "";
            SetGalleryUrlsV1786(null, rel.HtmlUrl ?? "");
            FetchInstallGalleryAsyncV1786(rel.HtmlUrl ?? "");   // v1.7.86 README images + thumbnail
            modNameText.Text = !string.IsNullOrEmpty(rel.Name) ? rel.Name : (rel.Repo + " " + rel.Tag);
            var meta = new List<string>();
            meta.Add("GitHub: " + rel.Repo);
            if (!string.IsNullOrEmpty(rel.Author)) meta.Add("By " + rel.Author);
            if (!string.IsNullOrEmpty(rel.Tag)) meta.Add("Tag: " + rel.Tag);
            if (rel.Prerelease) meta.Add("Pre-release");
            modMetaText.Text = string.Join("  •  ", meta.ToArray());
            string notes = (rel.Body ?? "").Replace("\r", "").Trim();
            if (notes.Length > 280) notes = notes.Substring(0, 280).TrimEnd() + "…";
            modUrlText.Text = (!string.IsNullOrEmpty(rel.HtmlUrl) ? rel.HtmlUrl : "") + (notes.Length > 0 ? "\n" + notes : "");
            modUrlText.TextDecorations = null;

            filePicker.Items.Clear();
            var usable = rel.Assets.Where(a => GitHubLinkEngine.IsInstallableFileName(a.Name)).ToList();
            foreach (var a in usable)
            {
                bool pref = a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || a.Name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) || a.Name.EndsWith(".rar", StringComparison.OrdinalIgnoreCase) || a.Name.EndsWith(".ovl", StringComparison.OrdinalIgnoreCase) || a.Name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase);
                filePicker.Items.Add(new ComboBoxItem { Content = (pref ? "★ " : "") + a.Name + " (" + ModLinkEngine.FormatBytes(a.Size) + ")", Tag = new GbFileInfo { FileName = a.Name, DownloadUrl = a.DownloadUrl, FileSize = a.Size } });
            }
            if (usable.Count == 0)
            {
                Log("Release " + rel.Tag + " has no .zip / .7z / .rar / .nro / .ovl assets (" + rel.Assets.Count + " asset(s) total).");
                MessageBox.Show(this, "The GitHub release " + rel.Tag + " has no installable .zip, .7z, .rar, .nro or .ovl files.", "No Installable Assets", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            int pick = GitHubLinkEngine.PreferredAssetIndex(usable, switchMode);
            filePicker.SelectedIndex = pick < 0 ? 0 : pick;
            Log("Loaded GitHub release " + rel.Tag + " (" + usable.Count + " installable asset(s)).");
            if (usable.Count == 1) StartDownloadAndAnalyze();
            else statusText.Text = "Select a release asset from the dropdown and click \"Download & Analyze\".";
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
            currentThumbUrl = prof.ThumbnailUrl ?? "";   // v1.4.10
            // v1.7.86: full preview-media gallery on the thumbnail
            SetGalleryUrlsV1786(GalleryUrlsForInstallV1786(prof.ThumbnailUrl, prof.PreviewImageUrls), prof.ProfileUrl ?? "");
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
            // Prefer primary .zip, then .7z / .rar archive
            int pickIdx = -1;
            for (int i = 0; i < prof.Files.Count; i++)
                if (prof.Files[i].FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { pickIdx = i; break; }
            if (pickIdx < 0)
                for (int i = 0; i < prof.Files.Count; i++)
                    if (ArchiveExtractV1761.IsSupportedArchive(prof.Files[i].FileName)) { pickIdx = i; break; }
            if (pickIdx < 0) pickIdx = 0;
            selectedUploadV2218 = null;
            if (linkedUploadsV2218.Count > 0)
            {
                var resolvedLinks = linkedUploadsV2218.Where(l => l.Resolved).ToList();
                var distinctUploads = resolvedLinks.Select(l => l.FileId.Length > 0 ? l.FileId : l.FileName).Distinct().ToList();
                if (resolvedLinks.Count > 0 && distinctUploads.Count == 1 && resolvedLinks.Count == linkedUploadsV2218.Count)
                {
                    var wanted = UploadMatchV2218.FileFor(prof, resolvedLinks[0]);
                    pickIdx = wanted != null ? prof.Files.IndexOf(wanted) : -1;
                }
                else pickIdx = -1;
                for (int i = 0; i < linkedUploadsV2218.Count; i++)
                    Log("Linked mod \"" + linkedFoldersV2218[i] + "\": " + UploadMatchV2218.DisplayLink(prof.Name, linkedUploadsV2218[i]));
            }
            filePicker.SelectedIndex = pickIdx;
            Log("Loaded \"" + prof.Name + "\" (" + prof.Files.Count + " file(s) available).");

            if (prof.Files.Count == 1)
            {
                StartDownloadAndAnalyze();
            }
            else
            {
                statusText.Text = pickIdx < 0 && linkedUploadsV2218.Count > 0
                    ? "Several linked variants use this page, or the upload is ambiguous. Choose the upload to install from the dropdown."
                    : (pickIdx >= 0 && linkedUploadsV2218.Count > 0
                        ? "Selected the upload linked to " + linkedFoldersV2218[0] + ": " + UploadMatchV2218.DisplayLink(prof.Name, linkedUploadsV2218[0]) + ". Click \"Download & Analyze\"."
                        : "Select a file from the dropdown and click \"Download & Analyze\".");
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


        // ---- v1.7.86: install thumbnail gallery + slot conflict notices ----
        public static List<string> GalleryUrlsForInstallV1786(string thumbnailUrl, List<string> previewUrls)
        {
            return PopularGalleryV1763.Merge(thumbnailUrl ?? "", previewUrls);
        }

        // Enabled installed mods already occupying fighter+target slot (the mod being
        // installed, matched by folder name, never conflicts with itself).
        public static List<string> SlotConflictNamesV1786(List<FighterSlotEntryV1514> entries, string fighter, string targetSlot, string installingFolder)
        {
            var names = new List<string>();
            if (entries == null) return names;
            foreach (var e in entries)
            {
                if (e == null || !e.Enabled) continue;
                if (!string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(e.Slot, targetSlot, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(installingFolder) && string.Equals(e.ModName, installingFolder, StringComparison.OrdinalIgnoreCase)) continue;
                if (!names.Contains(e.ModName)) names.Add(e.ModName);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public static string SlotConflictNoticeV1786(string fighter, string targetSlot, List<string> names)
        {
            if (names == null || names.Count == 0) return "";
            return "\u26A0 Conflict: " + string.Join(", ", names.ToArray()) + " already enabled in "
                + FighterSlotsV1514.DisplayName(fighter) + " " + targetSlot;
        }

        void SetGalleryUrlsV1786(List<string> urls, string sourceUrl)
        {
            currentGalleryUrls.Clear();
            if (urls != null) currentGalleryUrls.AddRange(urls);
            currentSourceUrl = sourceUrl ?? "";
            if (galleryCounterText != null)
            {
                galleryCounterText.Text = "\U0001F5BC " + currentGalleryUrls.Count;
                galleryCounterText.Visibility = currentGalleryUrls.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // GitHub installs have no profile thumbnail: fetch README images for the gallery.
        void FetchInstallGalleryAsyncV1786(string sourceUrl)
        {
            if (string.IsNullOrEmpty(sourceUrl)) return;
            var t = new Thread(() =>
            {
                EssentialsLiveDetailsV171 d = null;
                try { d = EssentialsDetailsFetcherV171.Fetch(sourceUrl); } catch { }
                if (d == null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!string.Equals(currentSourceUrl, sourceUrl, StringComparison.OrdinalIgnoreCase)) return;   // stale
                    var urls = GalleryUrlsForInstallV1786(d.PreviewUrl, d.ImageUrls);
                    if (urls.Count == 0) return;
                    if (string.IsNullOrEmpty(currentThumbUrl) && !string.IsNullOrEmpty(d.PreviewUrl))
                    {
                        currentThumbUrl = d.PreviewUrl;
                        LoadThumbnailAsync(d.PreviewUrl);
                    }
                    SetGalleryUrlsV1786(urls, sourceUrl);
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        string InstallSdRootV1786()
        {
            try
            {
                if (targetModeBox != null && targetModeBox.SelectedIndex == 1 && sdDriveBox != null)
                {
                    var sel = sdDriveBox.SelectedItem as ComboBoxItem;
                    string drv = sel != null ? (sel.Tag as string ?? "") : "";
                    if (!string.IsNullOrEmpty(drv) && Directory.Exists(drv)) return drv;
                }
                var mw = Owner as MainWindow;
                if (mw != null) return mw.ToolSdRootV1514() ?? "";
            }
            catch { }
            return "";
        }

        // Scan installed slots once (background), then paint orange conflict notices.
        public void RefreshSlotConflictsV1786()
        {
            if (slotControls.Count == 0) return;
            if (installedSlotEntriesV1786 != null) { PaintSlotConflictsV1786(); return; }
            if (slotScanRunningV1786) return;
            string root = InstallSdRootV1786();
            if (string.IsNullOrEmpty(root)) return;   // FTP / no local SD: cannot scan installed slots
            slotScanRunningV1786 = true;
            var t = new Thread(() =>
            {
                List<FighterSlotEntryV1514> entries = null;
                try { entries = FighterSlotsV1514.ScanAll(root); } catch { }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    slotScanRunningV1786 = false;
                    installedSlotEntriesV1786 = entries ?? new List<FighterSlotEntryV1514>();
                    PaintSlotConflictsV1786();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // Test seam: inject installed entries and repaint notices synchronously.
        public void SetInstalledSlotEntriesForTestV1786(List<FighterSlotEntryV1514> entries)
        {
            installedSlotEntriesV1786 = entries;
            PaintSlotConflictsV1786();
        }

        void PaintSlotConflictsV1786()
        {
            string installing = folderBox != null ? ModLinkEngine.SanitizeFat32FolderName(folderBox.Text, null) : "";
            foreach (var sc in slotControls)
            {
                if (sc.ConflictText == null) continue;
                var item = sc.TargetBox.SelectedItem as ComboBoxItem;
                string target = item != null ? (item.Tag as string ?? sc.Info.Slot) : sc.Info.Slot;
                var names = SlotConflictNamesV1786(installedSlotEntriesV1786, sc.Info.Fighter, target, installing);
                string notice = SlotConflictNoticeV1786(sc.Info.Fighter, target, names);
                sc.ConflictText.Text = notice;
                sc.ConflictText.Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (sc.SlotsBtn != null) sc.SlotsBtn.Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void OpenFighterSlotsManagerV1786(string fighter)
        {
            try
            {
                var mw = Owner as MainWindow;
                if (mw == null) return;
                if (!string.IsNullOrEmpty(fighter)) MainWindow.PendingFighterSlotsFighterV171 = fighter;
                var w = mw.BuildFighterSlotsDialogV1514();
                LastSlotManagerForTestV1786 = w;
                mw.ShowToolFromSettingsV166(w);
            }
            catch { }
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
            var installProfileV2218 = currentProfile;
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
                    string dlExt = Path.GetExtension(archivePath).ToLowerInvariant();
                    Log(dlExt == ".nro" || dlExt == ".ovl" ? "Staging " + Path.GetFileName(archivePath) + "…" : "Extracting " + Path.GetFileName(archivePath) + "…");
                    string err;
                    if (!SwitchLinkEngine.StageDownload(archivePath, extractDir, out err))
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            SetBusy(false, "Extraction failed.");
                            Log("ERROR: " + err);
                            MessageBox.Show(this, err, "Archive Extraction Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }));
                        return;
                    }

                    if (switchMode)
                    {
                        var sw = SwitchLinkEngine.Analyze(extractDir, fileInfo.FileName);
                        Log("Classified as " + sw.KindLabel + " (" + sw.Files.Count + " file(s)).");
                        if (sw.LooksLikeSmash) Log("WARNING: " + sw.SmashReason);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            SetBusy(false, "Ready to configure and install.");
                            downloadDisplayName = fileInfo.FileName;
                            ShowSwitchAnalysis(sw);
                        }));
                        return;
                    }

                    extractedModRoot = ModLinkEngine.FindModRoot(extractDir);
                    selectedUploadV2218 = null;
                    if (installProfileV2218 != null && !string.IsNullOrEmpty(installProfileV2218.ModId))
                    {
                        extractedModRoot = SelectInstallVariantV2218(extractDir, extractedModRoot, installProfileV2218, fileInfo);
                    }
                    Log("Detected mod root: " + extractedModRoot.Substring(extractDir.Length).TrimStart('\\', '/'));
                    var analysis = ModLinkEngine.AnalyzeMod(extractedModRoot);
                    Log("Classified as " + analysis.ModTypeLabel + " (" + analysis.FileCount + " file(s), " + analysis.Slots.Count + " slot(s)).");
                    string smashWarn = SwitchLinkEngine.SmashPageSwitchWarning(extractDir);
                    if (smashWarn.Length > 0) Log("WARNING: " + smashWarn);

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, "Ready to configure and install.");
                        smashSwitchWarning = smashWarn;
                        downloadDisplayName = fileInfo.FileName;
                        ShowAnalysis(analysis);
                        switchAnalysis = null;
                        if (smashWarn.Length > 0)
                        {
                            // Stage the Switch package from its SD-root-aware root so it can be installed with exact paths if confirmed.
                            switchAnalysis = SwitchLinkEngine.Analyze(extractDir, fileInfo.FileName);
                            switchFolderBox.Text = SwitchLinkEngine.SanitizeFat32Name(switchAnalysis.SuggestedName, "Homebrew");
                            homebrewFlatCheck.IsChecked = false;
                            RebuildSwitchPlan();
                        }
                        ApplySmashCrossPageWarning();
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

        string SelectInstallVariantV2218(string extractDir, string defaultRoot, GbModProfile prof, GbFileInfo file)
        {
            string fid = UploadMatchV2218.FileId(file);
            var upload = new UploadMatchV2218.Upload
            {
                Id = fid, Name = file.FileName ?? "", Url = file.DownloadUrl ?? "", Md5 = file.Md5 ?? "",
                Description = file.Description ?? "", Size = file.FileSize, File = file
            };
            foreach (var f in Directory.GetFiles(extractDir, "*", SearchOption.AllDirectories))
                upload.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = f.Substring(extractDir.Length).TrimStart('\\', '/').Replace('\\', '/'), Size = new FileInfo(f).Length });
            var options = UploadMatchV2218.Split(upload);
            var matching = new List<UploadLinkV2218>();
            foreach (var l in linkedUploadsV2218)
            {
                bool same = l.Resolved && (l.FileId.Length > 0 && fid.Length > 0 ? l.FileId == fid : string.Equals(l.FileName, file.FileName, StringComparison.OrdinalIgnoreCase));
                if (same) matching.Add(l);
            }

            UploadMatchV2218.Option chosen = null;
            bool manual = false;
            var distinct = matching.Select(l => l.Subfolder ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinct.Count == 1)
            {
                var copy = matching[0].Clone();
                try
                {
                    string selectedRoot = UploadMatchV2218.SelectExtracted(extractDir, copy);
                    selectedUploadV2218 = copy;
                    selectedUploadV2218.FileId = fid;
                    selectedUploadV2218.FileName = file.FileName ?? "";
                    int idx = linkedUploadsV2218.IndexOf(matching[0]);
                    if (idx >= 0 && idx < linkedFoldersV2218.Count) linkedInstallFolderV2218 = linkedFoldersV2218[idx];
                    return selectedRoot;
                }
                catch (InvalidOperationException) { }
            }
            linkedInstallFolderV2218 = "";
            if (options.Count == 1) chosen = options[0];
            else if (options.Count > 1)
            {
                var r = new UploadMatchV2218.Result
                {
                    Options = options,
                    Link = new UploadLinkV2218 { ModId = prof.ModId, Status = "ambiguous" }
                };
                if (matching.Count > 1)
                    r.Ties = options.Where(o => matching.Any(l => string.Equals(l.Subfolder, o.Subfolder, StringComparison.OrdinalIgnoreCase))).ToList();
                UploadLinkV2218 pick = null;
                Dispatcher.Invoke(new Action(() => pick = UploadMatchV2218.Prompt(this, prof.Name ?? file.FileName, prof.ModId, prof.Name, r)));
                if (pick == null) throw new InvalidOperationException("No archive variant was selected. Choose a file and download it again to select a variant.");
                chosen = options.FirstOrDefault(o => string.Equals(o.Subfolder, pick.Subfolder, StringComparison.OrdinalIgnoreCase));
                manual = true;
            }
            if (chosen == null) return defaultRoot;
            selectedUploadV2218 = UploadMatchV2218.MakeLink(prof.ModId, chosen);
            selectedUploadV2218.Manual = manual;
            for (int i = 0; i < linkedUploadsV2218.Count && i < linkedFoldersV2218.Count; i++)
            {
                var l = linkedUploadsV2218[i];
                if (l.Resolved && l.FileId == fid && string.Equals(l.Subfolder, chosen.Subfolder, StringComparison.OrdinalIgnoreCase))
                    linkedInstallFolderV2218 = linkedFoldersV2218[i];
            }
            if (chosen.Subfolder.Length == 0)
                return options.Count == 1 ? defaultRoot : extractDir;
            string dir = extractDir;
            foreach (var part in chosen.Subfolder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) dir = Path.Combine(dir, part);
            return dir;
        }
        string linkedInstallFolderV2218 = "";

        void ShowAnalysis(ModAnalysis analysis)
        {
            currentAnalysis = analysis;
            analysisCard.Visibility = Visibility.Visible;
            folderBox.Visibility = Visibility.Visible;
            switchOptionsPanel.Visibility = Visibility.Collapsed;
            if (!switchMode && smashSwitchWarning.Length == 0) crossPageBanner.Visibility = Visibility.Collapsed;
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
                        Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Width = 230, TextWrapping = TextWrapping.Wrap
                    };
                    var arrow = new TextBlock { Text = "→", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
                    var box = new ComboBox { Width = 150, Padding = new Thickness(6, 3, 6, 3) };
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

                    // v1.7.86: orange conflict notice + Fighter Slots manager button next to the slot
                    var conflictText = new TextBlock
                    {
                        Tag = "InstallSlotConflictV1786",
                        Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
                        FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center, Width = 190,
                        Margin = new Thickness(10, 0, 0, 0), Visibility = Visibility.Collapsed
                    };
                    var slotsBtn = MakeBtn("Fighter Slots\u2026", false, null);
                    slotsBtn.Tag = "InstallSlotManagerBtnV1786";
                    slotsBtn.Padding = new Thickness(10, 4, 10, 4);
                    slotsBtn.Margin = new Thickness(8, 0, 0, 0);
                    slotsBtn.VerticalAlignment = VerticalAlignment.Center;
                    slotsBtn.Visibility = Visibility.Collapsed;
                    slotsBtn.ToolTip = "Open the Fighter Slots manager for " + FighterSlotsV1514.DisplayName(sl.Fighter) + " to move or disable the conflicting mod.";
                    string conflictFighter = sl.Fighter;
                    slotsBtn.Click += (s2, e2) => OpenFighterSlotsManagerV1786(conflictFighter);

                    row.Children.Add(lbl);
                    row.Children.Add(arrow);
                    row.Children.Add(box);
                    row.Children.Add(conflictText);
                    row.Children.Add(slotsBtn);
                    slotRowsPanel.Children.Add(row);
                    slotControls.Add(new SlotRowControl { Info = sl, TargetBox = box, ConflictText = conflictText, SlotsBtn = slotsBtn });
                }
            }

            RefreshSlotDropdownEnabled();
            RefreshSlotConflictsV1786();   // v1.7.86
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
            PaintSlotConflictsV1786();   // v1.7.86: target slot changed -> repaint notices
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
            if (!string.IsNullOrEmpty(linkedInstallFolderV2218)) baseName = linkedInstallFolderV2218;
            else if (selectedUploadV2218 != null)
            {
                // Give a newly installed add-on or variant its own folder instead of overwriting the main mod.
                var up = selectedUploadV2218;
                string shown = UploadMatchV2218.DisplayLink(baseName, up);
                string prefix = baseName + " — ";
                if (shown.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string rest = shown.Substring(prefix.Length);
                    int cut = rest.IndexOf(" (", StringComparison.Ordinal);
                    if (cut > 0) rest = rest.Substring(0, cut);
                    if (rest.Length > 0) baseName = baseName + " " + rest;
                }
            }
            string sanitized = ModLinkEngine.SanitizeFat32FolderName(baseName, CollectRemapRequests());
            folderBox.Text = sanitized;
        }

        void UpdateDestPreview()
        {
            if (UsesSwitchPlan || (switchMode && switchAnalysis != null))
            {
                if (switchAnalysis == null) return;
                bool off = targetModeBox.SelectedIndex == 1;
                string pre = "sd:/";
                if (off)
                {
                    var sdSel = sdDriveBox.SelectedItem as ComboBoxItem;
                    string drv = sdSel != null ? (sdSel.Tag as string ?? "") : "";
                    if (!string.IsNullOrEmpty(drv)) pre = drv;
                }
                destPreviewText.Text = "Destination: " + SwitchLinkEngine.DescribeDestinations(switchPlan).Replace("sd:/", pre) + " (" + switchPlan.Count + " file(s))";
                return;
            }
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
            if (!busy && switchMode && switchAnalysis != null)
            {
                bool blocked = switchAnalysis.Kind == SwitchPackageKind.Unknown || switchPlan.Count == 0
                    || (switchAnalysis.LooksLikeSmash && crossPageConfirm.IsChecked != true);
                installBtn.IsEnabled = !blocked;
                return;
            }
            if (!busy && !switchMode && smashSwitchWarning.Length > 0 && currentAnalysis != null)
            {
                if (crossPageConfirm.IsChecked != true) { installBtn.IsEnabled = false; return; }
                if (switchAnalysis != null) { installBtn.IsEnabled = switchPlan.Count > 0; return; }
            }
            if (busy || currentAnalysis == null) { installBtn.IsEnabled = false; return; }
            string err;
            bool valid = ModLinkEngine.ValidateRemaps(currentAnalysis.Slots, CollectRemapRequests(), out err);
            installBtn.IsEnabled = valid;
        }

        void StartInstall()
        {
            if (busy) return;
            if (switchMode)
            {
                if (switchAnalysis != null) StartSwitchPlanInstall();
                return;
            }
            if (smashSwitchWarning.Length > 0 && switchAnalysis != null && crossPageConfirm.IsChecked == true)
            {
                StartSwitchPlanInstall();
                return;
            }
            if (currentAnalysis == null || string.IsNullOrEmpty(extractedModRoot)) return;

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
                "Target: " + (EmulatorModeV200.On ? EmulatorModeV200.Active.Name + " emulator (" + EmulatorModeV200.Active.SdRoot + ")" : useOfflineSd ? ("Offline SD " + offlineRoot) : "Auto (Live Wi-Fi FTP / Connected SD)") + "\n\n" +
                "Existing files at the destination will be backed up first, and every uploaded file is size-verified.",
                "Confirm Mod Install", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
            {   // v1.5.9: exFAT / low free-space pre-flight check for SD card installs
                string sdRootV159 = useOfflineSd ? offlineRoot : null;
                if (sdRootV159 == null) { try { var lfs = openSwitch != null ? openSwitch() as LocalSdFs : null; if (lfs != null) sdRootV159 = lfs.RootPath; } catch { } }
                long estV159 = SdPreflightV159.DirectorySize(extractedModRoot);
                if (!string.IsNullOrEmpty(sdRootV159) && !SdPreflightV159.ConfirmIfNeeded(this, sdRootV159, estV159, "installing this mod")) return;
            }

            SetBusy(true, "Installing mod…");
            NotifyMainWriteV1435(true);   // v1.4.35: supersede a running page scan and mark the main window as writing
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
                                NotifyMainWriteV1435(false);   // v1.4.35
                                MessageBox.Show(this, remapRes.Error, "Slot Remapping Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                            }));
                            return;
                        }
                    }

                    ISwitchFs conflictFs = null;
                    IPushTarget target = null;
                    if (useOfflineSd)
                    {
                        conflictFs = new LocalSdFs(offlineRoot);
                        target = new SdPushTarget(offlineRoot);
                    }
                    else if (openSwitch != null)
                    {
                        conflictFs = openSwitch();
                        if (conflictFs != null) target = PushEngine.Wrap(conflictFs, null);
                    }

                    // v1.4.16: Pre-Install ARCropolis mod conflict check (runs on background thread, never freezes UI).
                    HashSet<string> incomingFiles = null;
                    if (!analysisRef.IsPureSkylinePlugin && conflictFs != null && target != null)
                    {
                        Dispatcher.BeginInvoke(new Action(() => SetBusy(true, "Checking enabled mods for file conflicts…")));
                        incomingFiles = ModConflictDetector.ScanLocalDirectory(modRootRef, CancellationToken.None);
                        var checkRes = ModConflictDetector.CheckIncomingAgainstEnabled(
                            destFolder,
                            incomingFiles,
                            conflictFs,
                            false,
                            p => Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (p.TotalMods > 0)
                                    SetBusy(true, "Checking conflicts (" + p.ScannedMods + " / " + p.TotalMods + "): " + p.CurrentMod + "…");
                            })),
                            CancellationToken.None);

                        if (checkRes.HasConflicts)
                        {
                            var ctx = new ConflictWarningContext
                            {
                                ModName = destFolder,
                                IsInstall = true,
                                ConflictsByMod = checkRes.ConflictsByMod,
                                AllOverlappingFiles = checkRes.AllOverlappingFiles
                            };
                            ConflictWarningDecision decision = ConflictWarningDecision.Cancel;
                            Dispatcher.Invoke(new Action(() => { decision = ConflictWarningDialog.Prompt(this, ctx); }));

                            if (decision == ConflictWarningDecision.Cancel)
                            {
                                Log("Install of " + destFolder + " cancelled due to mod conflict.");
                                Dispatcher.BeginInvoke(new Action(() => SetBusy(false, "Install cancelled — nothing was written.")));
                                NotifyMainWriteV1435(false);   // v1.4.35
                                return;
                            }
                            if (decision == ConflictWarningDecision.DisableConflictingAndProceed)
                            {
                                foreach (var conflictingFolder in checkRes.ConflictsByMod.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
                                {
                                    Log("Disabling conflicting mod: " + conflictingFolder + "…");
                                    var synth = new ComponentRow
                                    {
                                        Component = conflictingFolder,
                                        ModFolder = conflictingFolder,
                                        Category = "Cosmetic Mod",
                                        IsCosmeticMod = true,
                                        OnSwitch = "yes",
                                        SwitchPath = "ultimate/mods/" + conflictingFolder
                                    };
                                    var disRes = DisableToggle.Run(synth, target, m => Log(m));
                                    if (disRes.Ok) ModConflictDetector.Cache.RemoveMod(conflictingFolder);
                                    else Log("Warning: could not disable " + conflictingFolder + ": " + disRes.Message);
                                }
                            }
                        }
                    }

                    Dispatcher.BeginInvoke(new Action(() => SetBusy(true, "Installing mod…")));
                    var installRes = ModLinkEngine.InstallStagedMod(modRootRef, destFolder, analysisRef.IsPureSkylinePlugin, target, m => Log(m));
                    if (installRes.Ok && !analysisRef.IsPureSkylinePlugin && incomingFiles != null)
                        ModConflictDetector.Cache.UpsertMod(destFolder, incomingFiles);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, installRes.Message);
                        NotifyMainWriteV1435(false);   // v1.4.35
                        if (installRes.Ok)
                        {
                            InstallSucceeded = true;
                            InstalledFolder = destFolder;
                            InstalledProfile = profileRef;
                            InstalledFile = fileRef;
                            InstalledUploadV2218 = selectedUploadV2218;
                            InstalledAnalysis = analysisRef;
                            InstalledRepo = currentRelease != null ? (currentRelease.Repo ?? "") : "";
                            InstalledVersion = currentRelease != null ? (currentRelease.Tag ?? "") : "";
                            InstalledDisplayName = !string.IsNullOrEmpty(downloadDisplayName) ? downloadDisplayName : destFolder;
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
                        NotifyMainWriteV1435(false);   // v1.4.35
                        Log("ERROR: " + ex.Message);
                        MessageBox.Show(this, "Install failed:\n\n" + ex.Message, "Install Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }


        // ---------------- v1.4.6: Switch Mods mode & cross-page warnings ----------------
        bool UsesSwitchPlan
        {
            get
            {
                if (switchMode) return switchAnalysis != null;
                return smashSwitchWarning.Length > 0 && switchAnalysis != null && crossPageConfirm.IsChecked == true;
            }
        }

        void ShowSwitchAnalysis(SwitchPackageAnalysis sw)
        {
            switchAnalysis = sw;
            currentAnalysis = null;
            analysisCard.Visibility = Visibility.Visible;
            modTypeBadge.Text = sw.KindLabel;
            fileCountText.Text = sw.Files.Count + " file(s) detected";
            guardrailBanner.Visibility = Visibility.Collapsed;
            overrideCheck.Visibility = Visibility.Collapsed;
            slotRowsPanel.Children.Clear();
            slotControls.Clear();
            validationText.Visibility = Visibility.Collapsed;
            folderBox.Visibility = Visibility.Collapsed;
            crossPageConfirm.IsChecked = false;

            bool smash = sw.LooksLikeSmash;
            crossPageBanner.Visibility = smash ? Visibility.Visible : Visibility.Collapsed;
            if (smash) crossPageText.Text = "⚠ " + sw.SmashReason + " Please use \"Install Mod from Link (Recommended)…\" on the Smash Mods page instead, which handles Smash destinations and character slots.";

            switchOptionsPanel.Visibility = Visibility.Visible;
            bool hb = sw.Kind == SwitchPackageKind.HomebrewApp && !(smash && sw.NroFiles.All(f => Path.GetFileName(f).StartsWith("lib", StringComparison.OrdinalIgnoreCase)));
            bool smashModFolder = sw.Kind == SwitchPackageKind.SmashMod && sw.NroFiles.Count == 0;
            switchFolderLabel.Visibility = (hb || smashModFolder) ? Visibility.Visible : Visibility.Collapsed;
            switchFolderBox.Visibility = switchFolderLabel.Visibility;
            switchFolderLabel.Text = smashModFolder ? "Smash mod folder name (sd:/ultimate/mods/<name>/):" : "Homebrew app folder name (FAT32-safe):";
            homebrewFlatCheck.Visibility = hb ? Visibility.Visible : Visibility.Collapsed;
            homebrewFlatCheck.IsChecked = false;
            string sugg = sw.SuggestedName;
            if (string.IsNullOrEmpty(sugg) && currentRelease != null) sugg = currentRelease.Repo.Contains("/") ? currentRelease.Repo.Split('/')[1] : currentRelease.Repo;
            switchFolderBox.Text = SwitchLinkEngine.SanitizeFat32Name(sugg, "Homebrew");
            switchNotesText.Text = sw.Notes ?? "";
            switchNotesText.Visibility = string.IsNullOrEmpty(sw.Notes) ? Visibility.Collapsed : Visibility.Visible;
            RebuildSwitchPlan();
            UpdateDestPreview();
            UpdateInstallButtonState();
        }

        void ApplySmashCrossPageWarning()
        {
            if (switchMode) return;
            crossPageConfirm.IsChecked = false;
            if (smashSwitchWarning.Length > 0)
            {
                crossPageBanner.Visibility = Visibility.Visible;
                crossPageText.Text = "⚠ " + smashSwitchWarning + " Please use \"Install from Link…\" on the Switch Mods page instead.";
                crossPageConfirm.Visibility = Visibility.Visible;
            }
            else crossPageBanner.Visibility = Visibility.Collapsed;
            UpdateInstallButtonState();
        }

        void RebuildSwitchPlan()
        {
            if (switchAnalysis == null || switchFolderBox == null) { return; }
            bool force = switchMode ? (crossPageConfirm.IsChecked == true) : true;
            switchPlan = SwitchLinkEngine.BuildPlan(switchAnalysis, switchFolderBox.Text, homebrewFlatCheck.IsChecked == true, force);
            if (treePreviewBox != null)
            {
                var lines = switchPlan.Select(x => "sd:/" + x.RemoteRel).ToList();
                if (lines.Count > 400) { lines = lines.Take(400).ToList(); lines.Add("… (" + (switchPlan.Count - 400) + " more)"); }
                treePreviewBox.Text = lines.Count > 0 ? string.Join(Environment.NewLine, lines.ToArray()) : "(nothing to install)";
            }
        }

        void StartSwitchPlanInstall()
        {
            if (switchPlan == null || switchPlan.Count == 0)
            {
                MessageBox.Show(this, "Nothing installable was detected in this package.", "Nothing to Install", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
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
            string destDesc = SwitchLinkEngine.DescribeDestinations(switchPlan);
            if (EmulatorModeV200.On)   // v2.0.0
            {
                var smashOnlyV200 = switchPlan.Where(i => EmulatorModeV200.IsSmashPath(i.RemoteRel)).ToList();
                if (smashOnlyV200.Count == 0)
                {
                    MessageBox.Show(this, "This package is a Switch homebrew or system package and can't be installed in Emulator Mode. Switch to Hardware Mode to install it on your Switch.", "Not for Emulator Mode", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                switchPlan = smashOnlyV200;
                destDesc = SwitchLinkEngine.DescribeDestinations(switchPlan);
            }
            var confirm = MessageBox.Show(this,
                "Install now?\n\nType: " + switchAnalysis.KindLabel + "\nDestination: " + destDesc + "\nFiles: " + switchPlan.Count + "\n" +
                "Target: " + (EmulatorModeV200.On ? EmulatorModeV200.Active.Name + " emulator (" + EmulatorModeV200.Active.SdRoot + ")" : useOfflineSd ? ("Offline SD " + offlineRoot) : "Auto (Live Wi-Fi FTP / Connected SD)") + "\n\n" +
                "Existing files at the destination will be backed up first, and every uploaded file is size-verified.",
                "Confirm Install", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
            if (EmulatorModeV200.On && !EmulatorModeV200.ConfirmWrite(this, "installing this mod")) return;   // v2.0.0

            SetBusy(true, "Installing…");
            NotifyMainWriteV1435(true);   // v1.4.35: supersede a running page scan and mark the main window as writing
            string rootRef = switchAnalysis.Root;
            var planRef = switchPlan.ToList();
            string label = switchAnalysis.KindLabel;
            var t = new Thread(() =>
            {
                try
                {
                    IPushTarget target = null;
                    if (useOfflineSd) target = new SdPushTarget(offlineRoot);
                    else if (openSwitch != null)
                    {
                        var fs = openSwitch();
                        if (fs != null) target = PushEngine.Wrap(fs, null);
                    }
                    var installRes = SwitchLinkEngine.InstallPlan(rootRef, planRef, target, label, m => Log(m));
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, installRes.Message);
                        NotifyMainWriteV1435(false);   // v1.4.35
                        if (installRes.Ok)
                        {
                            InstallSucceeded = true;
                            SwitchInstalledSummary = installRes.Message;
                            InstalledFolder = switchFolderBox.Text;
                            InstalledSwitchAnalysis = switchAnalysis;
                            InstalledSwitchPlan = planRef;
                            InstalledRepo = currentRelease != null ? (currentRelease.Repo ?? "") : "";
                            InstalledVersion = currentRelease != null ? (currentRelease.Tag ?? "") : "";
                            InstalledDisplayName = !string.IsNullOrEmpty(downloadDisplayName) ? downloadDisplayName : switchFolderBox.Text;
                            MessageBox.Show(this, installRes.Message, "Installed", MessageBoxButton.OK, MessageBoxImage.Information);
                            DialogResult = true;
                            Close();
                        }
                        else if (installRes.Refused)
                            MessageBox.Show(this, installRes.Message, "Install Refused (Smash Running)", MessageBoxButton.OK, MessageBoxImage.Warning);
                        else
                            MessageBox.Show(this, installRes.Message, "Install Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetBusy(false, "Install failed.");
                        NotifyMainWriteV1435(false);   // v1.4.35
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
