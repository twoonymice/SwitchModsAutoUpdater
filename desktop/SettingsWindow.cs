using Microsoft.Win32;
// v1.6.6: 6-Tab Settings Window (Connection, RCM & Payloads, SD Card Management, Appearance & QoL, Updates & Backups, Tracked Sources).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class CatalogToggleRow
    {
        public bool Enabled { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Repo { get; set; }
        public string Id { get; set; }
    }

    public partial class SettingsWindow : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));

        ComboBox modeBox, sdBox, startupPageBox, densityBox;
        TextBox hostBox, portBox, userBox, manifestBox, selfBox, customNameBox, customRepoBox, fwBox, ssbuBox, maxBackupCountBox, maxBackupSizeBox;
        PasswordBox passBox;
        CheckBox clearPass, bgPreloadChk, trayChk, autoCheckUpdateChk, rememberBoundsChk, autoHideTaskbarRoomChkV2215, dongleAutoPushChk;
        Slider bgOpacitySlider;
        TextBlock bgOpacityVal, sdInfoText;
        DataGrid catalogGrid;
        TextBlock credNote;
        TabControl tabsV166;
        AppSettings settings;
        List<CatalogEntry> catalog;
        bool dongleAutoPushSyncingV166;

        public TabControl TabsForTestV166 { get { return tabsV166; } }
        public CheckBox DongleAutoPushCheckForTestV166 { get { return dongleAutoPushChk; } }
        public CheckBox BgPreloadCheckForTestV166 { get { return bgPreloadChk; } }
        public CheckBox TrayCheckForTestV166 { get { return trayChk; } }
        public CheckBox AutoHideTaskbarRoomCheckForTestV2215 { get { return autoHideTaskbarRoomChkV2215; } }
        public ComboBox StartupPageBoxForTestV166 { get { return startupPageBox; } }
        public Slider BgOpacitySliderForTestV166 { get { return bgOpacitySlider; } }
        public Button CreateEmuMmcBtnForTestV166 { get; private set; }
        public Button EjectSdBtnForTestV166 { get; private set; }

        public SettingsWindow()
        {
            Title = "Switch Mods Auto-Updater — Settings";
            Width = 900; Height = 720; MinWidth = 760; MinHeight = 560;
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            settings = AppSettings.Load();
            catalog = Catalog.Load();
            Build();
        }

        MainWindow OwnerMain() { return Owner as MainWindow; }
        TextBlock L(string t) { return new TextBlock { Text = t, Foreground = Muted, Margin = new Thickness(0, 8, 0, 2), TextWrapping = TextWrapping.Wrap }; }
        TextBlock H(string t, double topMargin = 0) { return new TextBlock { Text = t, FontSize = 16.5, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, topMargin, 0, 4) }; }
        TextBox T(string v) { return new TextBox { Text = v ?? "", Padding = new Thickness(6, 4, 6, 4), Background = Panel, Foreground = Fg, BorderBrush = Muted }; }

        Button ActionBtn(string label, Action onClick, string tag = null, bool enabled = true)
        {
            var b = new Button
            {
                Content = label,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 4, 8, 4),
                IsEnabled = enabled,
                Tag = tag
            };
            b.Click += (s, e) => { try { onClick(); } catch { } };
            return b;
        }

        void Build()
        {
            var root = new DockPanel { Margin = new Thickness(14) };

            // Bottom Save / Cancel bar
            var bottomWrap = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var save = new Button { Content = "Save", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(18, 6, 18, 6), IsCancel = true };
            save.Click += (s, e) => { SaveAll(); DialogResult = true; };
            bottom.Children.Add(save); bottom.Children.Add(cancel);
            DockPanel.SetDock(bottom, Dock.Right);
            bottomWrap.Children.Add(bottom);
            DockPanel.SetDock(bottomWrap, Dock.Bottom);
            root.Children.Add(bottomWrap);

            // 6-Tab TabControl
            tabsV166 = new TabControl { Background = Bg, BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x48)), Tag = "SettingsTabsV166" };
            tabsV166.Items.Add(BuildTab1Connection());
            tabsV166.Items.Add(BuildTab2RcmPayloads());
            tabsV166.Items.Add(BuildTab3SdManagement());
            tabsV166.Items.Add(BuildTab4AppearanceQol());
            tabsV166.Items.Add(BuildTab5UpdatesBackups());
            tabsV166.Items.Add(BuildTab6TrackedSources());
            if (EmulatorModeV200.On)   // v2.0.0: hardware-only settings stay saved but hidden in Emulator Mode
            {
                for (int i = 0; i < 3; i++) ((TabItem)tabsV166.Items[i]).Visibility = Visibility.Collapsed;
                var esp = new StackPanel { Margin = new Thickness(12) };
                var et = EmulatorModeV200.Active;
                esp.Children.Add(H("Emulator"));
                esp.Children.Add(L("Current emulator: " + et.Display));
                esp.Children.Add(L("Virtual SD card: " + et.SdRoot));
                esp.Children.Add(L("Smash mod folder: " + et.ModsRoot));
                esp.Children.Add(L("Emulator program: " + (string.IsNullOrEmpty(et.ExePath) ? "not set" : et.ExePath)));
                var eb = ActionBtn("Choose Emulator…", () => { var mw = OwnerMain(); if (mw != null) { Close(); mw.ChooseEmulatorV200(); } }, "SettingsChooseEmulatorV200");
                eb.HorizontalAlignment = HorizontalAlignment.Left; eb.Margin = new Thickness(0, 10, 0, 0);
                esp.Children.Add(eb);
                tabsV166.Items.Insert(0, MakeTab("Emulator", esp, "TabEmulatorV200"));
                tabsV166.SelectedIndex = 0;
            }
            root.Children.Add(tabsV166);
            TabThemeV167.Apply(tabsV166);   // v1.6.7

            Content = root;
        }

        TabItem MakeTab(string header, UIElement content, string tag)
        {
            return new TabItem { Header = header, Content = content, Foreground = Fg, Tag = tag };
        }

        // ---------------- Tab 1: Connection ----------------
        TabItem BuildTab1Connection()
        {
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(H("Connection"));
            sp.Children.Add(L("Scan source"));
            modeBox = new ComboBox { Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
            modeBox.Items.Add("Auto (SD card drive if inserted, otherwise Wi-Fi FTP)");
            modeBox.Items.Add("Wi-Fi FTP only");
            modeBox.Items.Add("SD card drive only");
            modeBox.SelectedIndex = settings.ConnectionMode == "ftp" ? 1 : settings.ConnectionMode == "sd" ? 2 : 0;
            sp.Children.Add(modeBox);

            var ftpGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            ftpGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ftpGrid.RowDefinitions.Add(new RowDefinition()); ftpGrid.RowDefinitions.Add(new RowDefinition());
            string[] heads = { "Switch IP (blank = auto-discover)", "Port", "FTP user", "FTP password" };
            for (int i = 0; i < 4; i++) { var h = L(heads[i]); Grid.SetColumn(h, i); ftpGrid.Children.Add(h); }
            hostBox = T(settings.FtpHost); hostBox.Margin = new Thickness(0, 0, 8, 0);
            portBox = T(settings.FtpPort.ToString()); portBox.Margin = new Thickness(0, 0, 8, 0);
            userBox = T(settings.FtpUser); userBox.Margin = new Thickness(0, 0, 8, 0);
            passBox = new PasswordBox { Padding = new Thickness(6, 4, 6, 4), Background = Panel, Foreground = Fg, BorderBrush = Muted };
            Grid.SetRow(hostBox, 1); Grid.SetColumn(hostBox, 0);
            Grid.SetRow(portBox, 1); Grid.SetColumn(portBox, 1);
            Grid.SetRow(userBox, 1); Grid.SetColumn(userBox, 2);
            Grid.SetRow(passBox, 1); Grid.SetColumn(passBox, 3);
            ftpGrid.Children.Add(hostBox); ftpGrid.Children.Add(portBox); ftpGrid.Children.Add(userBox); ftpGrid.Children.Add(passBox);
            sp.Children.Add(ftpGrid);

            string src;
            settings.ResolveCredential(out src);
            credNote = new TextBlock { Text = "Password: leave blank to keep the current one. Currently using login from: " + src + ". Passwords are never shown or logged.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            sp.Children.Add(credNote);
            clearPass = new CheckBox { Content = "Forget the FTP login saved in Settings (fall back to ftpsrv_config.ini)", Foreground = Fg, Margin = new Thickness(0, 6, 0, 0) };
            sp.Children.Add(clearPass);

            sp.Children.Add(L("SD card drive override (blank = auto-detect Switch SD drive)"));
            sdBox = new ComboBox { Width = 360, HorizontalAlignment = HorizontalAlignment.Left, IsEditable = true };
            sdBox.Items.Add("");
            if (!Program.SelfTestRunV1422)
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    try { if (d.IsReady) sdBox.Items.Add(d.RootDirectory.FullName + (LocalSdFs.LooksLikeSwitchSd(d.RootDirectory.FullName) ? "  (Switch SD detected)" : "")); } catch { }
                }
            }
            sdBox.Text = settings.SdDrive;
            sp.Children.Add(sdBox);

            var guideRow = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            guideRow.Children.Add(ActionBtn("How to Connect…", () =>
            {
                var mw = OwnerMain();
                if (mw != null) mw.OpenConnectGuide(-1);
            }, "SettingsHowToConnectV166"));
            sp.Children.Add(guideRow);

            return MakeTab("Connection", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "TabConnectionV166");
        }

        // ---------------- Tab 2: RCM & Payloads ----------------
        TabItem BuildTab2RcmPayloads()
        {
            var sp = new StackPanel { Margin = new Thickness(12) };
            AddAutoInjectSettingsV165(sp);

            sp.Children.Add(H("RCM Dongle Auto-Push", 18));
            sp.Children.Add(L("Synced with the RCM Dongle dialog. When enabled, Push Updates automatically backs up and updates assigned payload slots on a plugged-in RCM dongle."));
            dongleAutoPushChk = new CheckBox
            {
                Content = "Auto-push assigned payloads to RCM dongle during Push Updates",
                IsChecked = DongleAutoSyncSettingV162.Load(),
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 6),
                Tag = "SettingsDongleAutoPushV166"
            };
            dongleAutoPushChk.Checked += (s, e) => OnSettingsDongleAutoPushToggledV166(true);
            dongleAutoPushChk.Unchecked += (s, e) => OnSettingsDongleAutoPushToggledV166(false);
            sp.Children.Add(dongleAutoPushChk);
            Action syncDongle = () =>
            {
                if (dongleAutoPushChk == null) return;
                dongleAutoPushSyncingV166 = true;
                try
                {
                    bool on = DongleAutoSyncSettingV162.Load();
                    if ((dongleAutoPushChk.IsChecked == true) != on) dongleAutoPushChk.IsChecked = on;
                }
                finally { dongleAutoPushSyncingV166 = false; }
            };
            DongleAutoSyncSyncV166.Changed += syncDongle;
            Closed += (s, e) => { try { DongleAutoSyncSyncV166.Changed -= syncDongle; } catch { } };

            sp.Children.Add(H("Quick RCM Payload Shortcuts", 16));
            var quickRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            quickRow.Children.Add(ActionBtn("Inject Hekate (Standard)", () =>
            {
                var mw = OwnerMain();
                if (mw != null && !Program.SelfTestRunV1422) mw.StartStandardHekateFromSettingsV166();
            }, "SettingsInjectHekateStdV166"));
            quickRow.Children.Add(ActionBtn("Inject Hekate USB SD Tool", () =>
            {
                var mw = OwnerMain();
                if (mw != null && !Program.SelfTestRunV1422) mw.StartQuickInjectFromSettingsV166();
            }, "SettingsInjectHekateUsbV166"));
            quickRow.Children.Add(ActionBtn("Inject Custom Payload", () =>
            {
                var mw = OwnerMain();
                if (mw != null && !Program.SelfTestRunV1422) mw.OpenInjectPayloadDialogFromSettingsV166();
            }, "SettingsInjectCustomV166"));
            quickRow.Children.Add(ActionBtn("Open RCM Dongle Tool…", () =>
            {
                var mw = OwnerMain();
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildDongleDialogV1514());
            }, "SettingsOpenRcmDongleV166"));
            sp.Children.Add(quickRow);

            return MakeTab("RCM & Payloads", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "TabRcmPayloadsV166");
        }

        void OnSettingsDongleAutoPushToggledV166(bool on)
        {
            if (dongleAutoPushSyncingV166) return;
            DongleAutoSyncSettingV162.Save(on);
            DongleAutoSyncSyncV166.Raise();
        }

        // ---------------- Tab 3: SD Card Management ----------------
        TabItem BuildTab3SdManagement()
        {
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(H("Live SD Card Details"));

            var mw = OwnerMain();
            string sdRoot = mw != null ? mw.ToolSdRootV1514() : (MainWindow.ToolRootOverrideForTestV1514 ?? "");
            bool hasSd = sdRoot.Length > 0 && Directory.Exists(sdRoot);

            var cardBorder = new Border
            {
                Background = Panel,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x48)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 4, 0, 10)
            };
            sdInfoText = new TextBlock
            {
                Text = hasSd ? "Loading SD card details for " + sdRoot + "…" : "No Switch SD card connected. Connect via Hekate USB Tools or a card reader to manage SD card utilities.",
                Foreground = hasSd ? Fg : Muted,
                TextWrapping = TextWrapping.Wrap,
                Tag = "SettingsSdInfoTextV166"
            };
            cardBorder.Child = sdInfoText;
            sp.Children.Add(cardBorder);

            if (hasSd)
            {
                string r0 = sdRoot;
                Task.Factory.StartNew(() =>
                {
                    string summary = ReadSdCardSummaryV166(r0);
                    Dispatcher.BeginInvoke(new Action(() => { if (sdInfoText != null) sdInfoText.Text = summary; }));
                });
            }

            sp.Children.Add(H("SD Card Utilities", 6));
            var utilWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            utilWrap.Children.Add(ActionBtn("Open SD in Explorer", () =>
            {
                if (hasSd && !Program.SelfTestRunV1422) Process.Start("explorer.exe", "\"" + sdRoot + "\"");
            }, "SettingsSdExplorerV166", hasSd));
            utilWrap.Children.Add(ActionBtn("Fix Archive Bits", () =>
            {
                if (mw != null && hasSd) mw.RunFixArchiveBitsAsyncV162(this, sdRoot, "Settings", res => { });
            }, "SettingsSdFixArchiveV166", hasSd));
            utilWrap.Children.Add(ActionBtn("SD Health Check & Scan/Repair…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildHealthDialogV1514());
            }, "SettingsSdHealthV166", hasSd));
            utilWrap.Children.Add(ActionBtn("SD Storage & Cleanup…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildStorageDialogV1514());
            }, "SettingsSdStorageV166", hasSd));
            utilWrap.Children.Add(ActionBtn("SD-to-SD Migration…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildSdMigrationDialogV160());
            }, "SettingsSdMigrationV166", true));
            utilWrap.Children.Add(ActionBtn("Hekate NAND Archiver…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildNandArchiverDialogV160());
            }, "SettingsSdNandArchiverV166", hasSd));
            utilWrap.Children.Add(ActionBtn("Save-Backup Sync…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildSaveSyncDialogV160());
            }, "SettingsSdSaveSyncV166", hasSd));

            CreateEmuMmcBtnForTestV166 = ActionBtn("Create emuMMC Walkthrough…", () =>
            {
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildCreateEmuMmcWalkthroughV166());
            }, "SettingsCreateEmuMmcV166", true);
            utilWrap.Children.Add(CreateEmuMmcBtnForTestV166);

            bool busyEject = mw != null && mw.EjectShowsBusyWarningV162();
            EjectSdBtnForTestV166 = ActionBtn(busyEject ? "⚠ Busy — Do Not Unplug" : "⏏ Safely Eject SD Card", () =>
            {
                if (mw != null && hasSd && !mw.EjectShowsBusyWarningV162()) mw.TriggerSafeEjectFromSettingsV166();
            }, "SettingsSdEjectV166", hasSd && !busyEject);
            if (busyEject) EjectSdBtnForTestV166.Background = new SolidColorBrush(Color.FromRgb(0xC9, 0x3B, 0x3B));
            utilWrap.Children.Add(EjectSdBtnForTestV166);

            sp.Children.Add(utilWrap);
            return MakeTab("SD Card Management", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "TabSdManagementV166");
        }

        static string ReadSdCardSummaryV166(string root)
        {
            try
            {
                string driveLabel = root, fsName = "unknown", space = "n/a", dirty = "n/a";
                try
                {
                    string drvRoot = Path.GetPathRoot(root);
                    if (!string.IsNullOrEmpty(drvRoot) && drvRoot.Length >= 2 && drvRoot[1] == ':' && root.TrimEnd('\\').Length <= 3)
                    {
                        var di = new DriveInfo(drvRoot);
                        if (di.IsReady)
                        {
                            driveLabel = drvRoot + (string.IsNullOrEmpty(di.VolumeLabel) ? "" : " (" + di.VolumeLabel + ")");
                            fsName = di.DriveFormat;
                            long used = di.TotalSize - di.AvailableFreeSpace;
                            space = StorageReportV1514.Fmt(used) + " used / " + StorageReportV1514.Fmt(di.TotalSize) + " total (" + StorageReportV1514.Fmt(di.AvailableFreeSpace) + " free)";
                        }
                    }
                }
                catch { }
                try
                {
                    var dItem = SdVolumeHealthV162.CheckDirtyBit(root);
                    if (dItem != null) dirty = dItem.Detail;
                }
                catch { }
                bool hasAms = Directory.Exists(Path.Combine(root, "atmosphere"));
                bool hasHekate = Directory.Exists(Path.Combine(root, "bootloader"));
                bool hasEmu = File.Exists(Path.Combine(root, "emuMMC", "emummc.ini"));
                return "Drive: " + driveLabel + "  ·  Format: " + fsName
                    + "\nSpace: " + space
                    + "\nDirty-bit status: " + dirty
                    + "\nDetected: Atmosphère " + (hasAms ? "✓" : "✗")
                    + "  ·  Hekate " + (hasHekate ? "✓" : "✗")
                    + "  ·  emuMMC " + (hasEmu ? "✓" : "✗");
            }
            catch (Exception ex) { return "Could not read SD card info: " + ex.Message; }
        }

        // ---------------- Tab 4: Appearance & QoL ----------------
        TabItem BuildTab4AppearanceQol()
        {
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(H("Appearance & Quality of Life"));

            sp.Children.Add(L("Startup page"));
            startupPageBox = new ComboBox { Width = 280, HorizontalAlignment = HorizontalAlignment.Left, Tag = "SettingsStartupPageV166" };
            startupPageBox.Items.Add("Switch Mods");
            startupPageBox.Items.Add("Smash Mods");
            startupPageBox.Items.Add("Remember last page");
            string stp = UiPrefsV166.StartupPage;
            startupPageBox.SelectedIndex = stp == "smash" ? 1 : stp == "last" ? 2 : 0;
            sp.Children.Add(startupPageBox);

            bgPreloadChk = new CheckBox
            {
                Content = "Symmetric background preload (quietly preload the other page's mod list after foreground scan finishes)",
                IsChecked = UiPrefsV166.BackgroundPreloadEnabled,
                Foreground = Fg,
                Margin = new Thickness(0, 10, 0, 4),
                Tag = "SettingsBgPreloadV166"
            };
            sp.Children.Add(bgPreloadChk);

            sp.Children.Add(L("Background artwork dim / glass opacity"));
            var opRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bgOpacitySlider = new Slider { Minimum = 0.05, Maximum = 0.85, Value = UiPrefsV166.BgArtworkOpacity, Width = 260, TickFrequency = 0.05, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Tag = "SettingsBgOpacitySliderV166" };
            bgOpacityVal = new TextBlock { Text = Math.Round(bgOpacitySlider.Value * 100) + "%", Foreground = Fg, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bgOpacitySlider.ValueChanged += (s, e) => { if (bgOpacityVal != null) bgOpacityVal.Text = Math.Round(bgOpacitySlider.Value * 100) + "%"; };
            opRow.Children.Add(bgOpacitySlider);
            opRow.Children.Add(bgOpacityVal);
            sp.Children.Add(opRow);

            sp.Children.Add(L("Mod-row density"));
            densityBox = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Tag = "SettingsDensityV166" };
            densityBox.Items.Add("Normal");
            densityBox.Items.Add("Compact");
            densityBox.SelectedIndex = UiPrefsV166.CompactRowDensity ? 1 : 0;
            sp.Children.Add(densityBox);

            trayChk = new CheckBox
            {
                Content = "Minimize to System Tray & Check for Updates (synced with Tools ▾)",
                IsChecked = TraySettingV1514.Load(),
                Foreground = Fg,
                Margin = new Thickness(0, 12, 0, 4),
                Tag = "SettingsTrayModeV166"
            };
            sp.Children.Add(trayChk);

            autoCheckUpdateChk = new CheckBox
            {
                Content = "Automatically check for app updates on startup",
                IsChecked = UiPrefsV166.AutoCheckAppUpdates,
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 4),
                Tag = "SettingsAutoCheckUpdatesV166"
            };
            sp.Children.Add(autoCheckUpdateChk);

            rememberBoundsChk = new CheckBox
            {
                Content = "Remember window size and position",
                IsChecked = UiPrefsV166.RememberWindowBounds,
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 4),
                Tag = "SettingsRememberBoundsV166"
            };
            sp.Children.Add(rememberBoundsChk);

            autoHideTaskbarRoomChkV2215 = new CheckBox
            {
                Content = "Make room for auto-hide taskbar when it pops up",
                IsChecked = UiPrefsV166.AutoHideTaskbarRoomV2215,
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 2),
                Tag = "SettingsAutoHideTaskbarRoomV2215"
            };
            sp.Children.Add(autoHideTaskbarRoomChkV2215);
            sp.Children.Add(new TextBlock
            {
                Text = "When your Windows taskbar is set to auto-hide, shrink maximized or tall windows above it while it's showing and restore them when it hides.",
                Foreground = Muted,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20, 0, 0, 4)
            });

            AddDeepScanLimitsV2213(sp);   // v2.2.13
            AddDisabledModSettingsV2223(sp);   // v2.2.23
            AddVerifyFilesSettingV2223(sp);   // v2.2.23
            AddModDbSettingV2225(sp);   // v2.2.25

            return MakeTab("Appearance & QoL", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "TabAppearanceQolV166");
        }

        // ---------------- Tab 5: Updates & Backups ----------------
        TabItem BuildTab5UpdatesBackups()
        {
            var sp = new StackPanel { Margin = new Thickness(12) };
            sp.Children.Add(H("Remote sources & app updates"));
            sp.Children.Add(L("Remote sources manifest URL or GitHub owner/repo (optional — refreshes sources_catalog.json)"));
            manifestBox = T(settings.ManifestUrl); sp.Children.Add(manifestBox);
            sp.Children.Add(L("App self-update repo (GitHub owner/repo, optional)"));
            selfBox = T(settings.SelfUpdateRepo); sp.Children.Add(selfBox);

            sp.Children.Add(H("Switch firmware & SSBU version overrides", 14));
            sp.Children.Add(L("Leave blank to auto-detect from console_info.txt / installed_versions.json."));
            var verRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            fwBox = T(settings.SwitchFwOverride); fwBox.Width = 140; fwBox.Margin = new Thickness(0, 0, 16, 0);
            ssbuBox = T(settings.SsbuOverride); ssbuBox.Width = 140;
            verRow.Children.Add(new TextBlock { Text = "Switch FW override", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            verRow.Children.Add(fwBox);
            verRow.Children.Add(new TextBlock { Text = "SSBU override", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            verRow.Children.Add(ssbuBox);
            sp.Children.Add(verRow);
            var det = MainWindow.LastConsoleVersions;
            if (det != null)
                sp.Children.Add(new TextBlock { Text = "Currently detected: Switch FW " + (det.Hos.Length > 0 ? det.Hos + " (" + det.HosSource + ")" : "unknown") + " · SSBU " + (det.Ssbu.Length > 0 ? det.Ssbu + " (" + det.SsbuSource + ")" : "unknown"), Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });

            sp.Children.Add(H("Automatic backups", 14));
            var bkEnabled = new CheckBox { Content = "Automatic backups enabled (keeps the latest 2 per mod, removes backups older than 30 days, 2 GB total; see Storage below)", IsChecked = settings.BackupsEnabled, Foreground = Fg, Margin = new Thickness(0, 2, 0, 4) };
            bkEnabled.Checked += (s2, e2) => { settings.BackupsEnabled = true; settings.Save(); };
            bkEnabled.Unchecked += (s2, e2) => { settings.BackupsEnabled = false; settings.Save(); };
            sp.Children.Add(bkEnabled);
            var bkDirRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            var bkDirBox = T(settings.BackupDir); bkDirBox.Width = 420;
            bkDirBox.LostFocus += (s2, e2) => { settings.BackupDir = bkDirBox.Text.Trim(); settings.Save(); };
            bkDirRow.Children.Add(new TextBlock { Text = "Backup folder (blank = next to the app)", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            bkDirRow.Children.Add(bkDirBox);
            var bkBrowse = new Button { Content = "Browse…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0), Foreground = Fg, Background = Panel, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            bkBrowse.Click += (s2, e2) =>
            {
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Select where automatic backups are saved", ShowNewFolderButton = true })
                {
                    if (bkDirBox.Text.Trim().Length > 0) fb.SelectedPath = bkDirBox.Text.Trim();
                    if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    { bkDirBox.Text = fb.SelectedPath; settings.BackupDir = fb.SelectedPath; settings.Save(); }
                }
            };
            bkDirRow.Children.Add(bkBrowse);
            sp.Children.Add(bkDirRow);
            sp.Children.Add(L("Oldest backup snapshots are automatically pruned after each new backup when either limit is exceeded (0 = unlimited)."));
            var bkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            maxBackupCountBox = T(settings.MaxBackupCount.ToString()); maxBackupCountBox.Width = 90; maxBackupCountBox.Margin = new Thickness(0, 0, 16, 0);
            maxBackupSizeBox = T(settings.MaxBackupSizeMb.ToString()); maxBackupSizeBox.Width = 110;
            bkRow.Children.Add(new TextBlock { Text = "Max snapshots", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            bkRow.Children.Add(maxBackupCountBox);
            bkRow.Children.Add(new TextBlock { Text = "Max total size (MB)", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            bkRow.Children.Add(maxBackupSizeBox);
            sp.Children.Add(bkRow);

            int curBkCount; long curBkBytes;
            BackupManager.GetUsage(out curBkCount, out curBkBytes);
            sp.Children.Add(new TextBlock { Text = "Current backups: " + curBkCount + " snapshot" + (curBkCount == 1 ? "" : "s") + " using " + BackupManager.FormatBytes(curBkBytes) + " in " + BackupManager.Root, Foreground = Muted, Margin = new Thickness(0, 4, 0, 6), TextWrapping = TextWrapping.Wrap });

            var actionRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            actionRow.Children.Add(ActionBtn("Open Backups Folder", () =>
            {
                try { Directory.CreateDirectory(BackupManager.Root); if (!Program.SelfTestRunV1422) Process.Start("explorer.exe", "\"" + BackupManager.Root + "\""); } catch { }
            }, "SettingsOpenBackupsV166"));
            actionRow.Children.Add(ActionBtn("Export Config…", () => ExportPortableConfig(), "SettingsExportCfgV166"));
            actionRow.Children.Add(ActionBtn("Import Config…", () => ImportPortableConfig(), "SettingsImportCfgV166"));
            actionRow.Children.Add(ActionBtn("Multi-Switch Profiles…", () =>
            {
                var mw = OwnerMain();
                if (mw != null) mw.ShowToolFromSettingsV166(mw.BuildProfilesDialogV160());
            }, "SettingsProfilesV166"));
            if (EmulatorModeV200.On) actionRow.Children[actionRow.Children.Count - 1].Visibility = Visibility.Collapsed;   // v2.0.0
            sp.Children.Add(actionRow);

            AddStorageSectionV2218(sp);   // v2.2.18: storage usage, limits and Clean up now

            return MakeTab("Updates & Backups", new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "TabUpdatesBackupsV166");
        }

        // ---------------- Tab 6: Tracked Sources ----------------
        TabItem BuildTab6TrackedSources()
        {
            var dp = new DockPanel { Margin = new Thickness(12) };
            var hdr = H("Tracked components (sources_catalog.json)");
            DockPanel.SetDock(hdr, Dock.Top);
            dp.Children.Add(hdr);

            var addPanel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            addPanel.Children.Add(L("Add a custom component (GitHub owner/repo)"));
            var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            customNameBox = T(""); customNameBox.Width = 220; customNameBox.Margin = new Thickness(0, 0, 8, 0);
            customRepoBox = T(""); customRepoBox.Width = 260; customRepoBox.Margin = new Thickness(0, 0, 8, 0);
            var addBtn = new Button { Content = "Add", Padding = new Thickness(14, 4, 14, 4) };
            addBtn.Click += (s, e) => AddCustom();
            addRow.Children.Add(new TextBlock { Text = "Name:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            addRow.Children.Add(customNameBox);
            addRow.Children.Add(new TextBlock { Text = "owner/repo:", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            addRow.Children.Add(customRepoBox);
            addRow.Children.Add(addBtn);
            addPanel.Children.Add(addRow);
            DockPanel.SetDock(addPanel, Dock.Bottom);
            dp.Children.Add(addPanel);

            catalogGrid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, Background = Panel, Foreground = Fg, RowBackground = Panel, HeadersVisibility = DataGridHeadersVisibility.Column, Margin = new Thickness(0, 6, 0, 0) };
            catalogGrid.Columns.Add(new DataGridCheckBoxColumn { Header = "Track", Binding = new System.Windows.Data.Binding("Enabled") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged }, Width = 60 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "Component", Binding = new System.Windows.Data.Binding("Name"), IsReadOnly = true, Width = 250 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "Category", Binding = new System.Windows.Data.Binding("Category"), IsReadOnly = true, Width = 110 });
            catalogGrid.Columns.Add(new DataGridTextColumn { Header = "GitHub repo", Binding = new System.Windows.Data.Binding("Repo") { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus }, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            catalogGrid.ItemsSource = catalog.Select(c => new CatalogToggleRow { Enabled = c.Enabled, Name = c.Name, Category = c.Category, Repo = c.Repo, Id = c.Id }).ToList();
            dp.Children.Add(catalogGrid);

            return MakeTab("Tracked Sources", dp, "TabTrackedSourcesV166");
        }

        // v1.4.18: portable config
        public Func<PortableRowsSnapshot> PortableRowsProvider = null;
        public bool PortableConfigChanged = false;
        public static Func<string, string> ExportPathHookForTest = null;
        public static Func<string> ImportPathHookForTest = null;
        public static Func<PortableConfigData, string> ImportChoiceHookForTest = null;

        PortableRowsSnapshot Rows()
        {
            try { return PortableRowsProvider != null ? PortableRowsProvider() : new PortableRowsSnapshot(); }
            catch { return new PortableRowsSnapshot(); }
        }

        public string ExportPortableConfigTo(string path)
        {
            var snap = Rows();
            var d = PortableConfig.Collect(snap.SwitchRows, snap.SmashRows, snap.Scanned);
            PortableConfig.ExportToFile(path, d);
            return d.Summary();
        }

        void ExportPortableConfig()
        {
            try
            {
                string path;
                if (ExportPathHookForTest != null) path = ExportPathHookForTest(PortableConfig.DefaultFileName);
                else
                {
                    var dlg = new SaveFileDialog { Title = "Export portable config", Filter = "Portable config (*.json)|*.json", FileName = PortableConfig.DefaultFileName };
                    path = dlg.ShowDialog(this) == true ? dlg.FileName : null;
                }
                if (string.IsNullOrEmpty(path)) return;
                string sum = ExportPortableConfigTo(path);
                var snap = Rows();
                MessageBox.Show(this, "Exported portable config to:\n" + path + "\n\n" + sum + "."
                    + (snap.Scanned ? "" : "\n\nNote: the Switch has not been scanned in this session, so toggle states were not recorded. Scan first for a complete export.")
                    + "\n\nNo FTP logins, passwords, or Switch IP addresses are included, so the file is safe to share.", "Export Config");
            }
            catch (Exception ex) { MessageBox.Show(this, "Export failed: " + ex.Message, "Export Config", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        public PortableImportResult ApplyPortableImport(PortableConfigData d, bool replace)
        {
            var res = PortableConfig.Import(d, replace);
            if (res.Ok) PortableConfigChanged = true;
            return res;
        }

        void ImportPortableConfig()
        {
            try
            {
                string path;
                if (ImportPathHookForTest != null) path = ImportPathHookForTest();
                else
                {
                    var dlg = new OpenFileDialog { Title = "Import portable config", Filter = "Portable config (*.json)|*.json|All files (*.*)|*.*" };
                    path = dlg.ShowDialog(this) == true ? dlg.FileName : null;
                }
                if (string.IsNullOrEmpty(path)) return;
                string err;
                var d = PortableConfig.LoadFile(path, out err);
                if (d == null) { MessageBox.Show(this, "Cannot import this file.\n\n" + err + "\n\nNothing was changed.", "Import Config", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

                string choice;
                if (ImportChoiceHookForTest != null) choice = ImportChoiceHookForTest(d);
                else
                {
                    string preview = "Portable config from " + (d.ExportedAt.Length > 0 ? d.ExportedAt : "unknown date") + (d.AppVersion.Length > 0 ? " (app v" + d.AppVersion + ")" : "") + ":\n\n"
                        + "  •  " + d.LinkSourceOverrides.Count + " Link Source override(s)\n"
                        + "  •  " + d.GameBananaMappings.Count + " GameBanana mapping(s)\n"
                        + "  •  " + d.CustomComponentsJson.Count + " custom source(s)\n"
                        + "  •  " + d.ToggleStates.Count + " toggle state(s), " + d.DisabledCount + " disabled" + (d.HasToggleStates ? "" : " (not recorded in file)") + "\n"
                        + "  •  " + d.Preferences.Count + " preference(s)\n\n"
                        + "Yes = Merge (default): add/update entries from the file, keep your other local entries.\n"
                        + "No = Replace: replace your Link Source overrides, GameBanana mappings, custom sources and saved toggle states with the file's.\n"
                        + "Cancel = do nothing.\n\nYour current config files are backed up first. The Switch is never changed by an import.";
                    var r = MessageBox.Show(this, preview, "Import Config — preview", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                    choice = r == MessageBoxResult.Yes ? "merge" : r == MessageBoxResult.No ? "replace" : "cancel";
                }
                if (choice != "merge" && choice != "replace") return;
                var res = ApplyPortableImport(d, choice == "replace");
                if (!res.Ok) { MessageBox.Show(this, res.Message, "Import Config", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

                string extra = "";
                var snap = Rows();
                if (d.ToggleStates.Count > 0)
                {
                    if (snap.Scanned)
                    {
                        var all = snap.SwitchRows.Concat(snap.SmashRows).ToList();
                        var diffs = PortableConfig.DiffToggleStates(d.ToggleStates, all);
                        extra = "\n\nToggle states: " + diffs.Count + " difference(s) from your current Switch scan."
                            + (diffs.Count > 0 ? "\n  " + string.Join("\n  ", diffs.Take(15).ToArray()) + (diffs.Count > 15 ? "\n  …" : "") : "")
                            + "\nThey are saved in imported_toggle_states.json for review. Nothing on the Switch was changed — use the Toggle column to apply any change yourself.";
                    }
                    else extra = "\n\nToggle states were saved in imported_toggle_states.json. Scan the Switch to compare them. Nothing on the Switch was changed.";
                }
                MessageBox.Show(this, res.Message + "\n\nBackup of previous config: " + res.BackupDir + extra + "\n\nRestart or re-scan to see updated sources. Reopen Settings to see imported preferences.", "Import Config");
                settings = AppSettings.Load();
                catalog = Catalog.Load();
            }
            catch (Exception ex) { MessageBox.Show(this, "Import failed: " + ex.Message, "Import Config", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        void AddCustom()
        {
            catalogGrid.CommitEdit(DataGridEditingUnit.Row, true);
            string name = customNameBox.Text.Trim();
            string repo = customRepoBox.Text.Trim();
            if (name.Length == 0) { MessageBox.Show(this, "Enter a name for the custom component.", "Settings"); return; }
            var rows = ((List<CatalogToggleRow>)catalogGrid.ItemsSource).ToList();
            string id = "custom-" + name.ToLowerInvariant().Replace(" ", "-");
            var e = new CatalogEntry { Id = id, Name = name, Category = "Smash Plugin", Repo = repo, UpdateType = "Wi-Fi Push", Custom = true, Enabled = true };
            string stem = name.ToLowerInvariant().Replace(" ", "");
            e.Patterns.Add("*" + stem + "*");
            e.Files.Add(name);
            catalog.Add(e);
            rows.Add(new CatalogToggleRow { Enabled = true, Name = name, Category = e.Category, Repo = repo, Id = id });
            catalogGrid.ItemsSource = rows;
            customNameBox.Text = ""; customRepoBox.Text = "";
        }

        void SaveAll()
        {
            catalogGrid.CommitEdit(DataGridEditingUnit.Row, true);
            settings.ConnectionMode = modeBox.SelectedIndex == 1 ? "ftp" : modeBox.SelectedIndex == 2 ? "sd" : "auto";
            settings.FtpHost = hostBox.Text.Trim();
            int p; if (int.TryParse(portBox.Text.Trim(), out p) && p > 0) settings.FtpPort = p;
            string sd = (sdBox.Text ?? "").Trim();
            int paren = sd.IndexOf("  (", StringComparison.Ordinal);
            if (paren > 0) sd = sd.Substring(0, paren);
            settings.SdDrive = sd;
            settings.ManifestUrl = manifestBox.Text.Trim();
            settings.SelfUpdateRepo = selfBox.Text.Trim();
            settings.SwitchFwOverride = fwBox.Text.Trim();
            settings.SsbuOverride = ssbuBox.Text.Trim();
            int mbc; if (int.TryParse(maxBackupCountBox.Text.Trim(), out mbc) && mbc >= 0) settings.MaxBackupCount = mbc;
            int mbs; if (int.TryParse(maxBackupSizeBox.Text.Trim(), out mbs) && mbs >= 0) settings.MaxBackupSizeMb = mbs;
            if (clearPass.IsChecked == true) { settings.FtpUser = ""; settings.FtpPass = null; }
            else
            {
                if (userBox.Text.Trim().Length > 0) settings.FtpUser = userBox.Text.Trim();
                if (passBox.Password.Length > 0) settings.FtpPass = passBox.Password;
            }
            settings.Save();

            // v1.6.6 Appearance & QoL
            UiPrefsV166.StartupPage = startupPageBox.SelectedIndex == 1 ? "smash" : startupPageBox.SelectedIndex == 2 ? "last" : "switch";
            UiPrefsV166.BackgroundPreloadEnabled = bgPreloadChk.IsChecked == true;
            UiPrefsV166.BgArtworkOpacity = bgOpacitySlider.Value;
            UiPrefsV166.CompactRowDensity = densityBox.SelectedIndex == 1;
            UiPrefsV166.AutoCheckAppUpdates = autoCheckUpdateChk.IsChecked == true;
            UiPrefsV166.RememberWindowBounds = rememberBoundsChk.IsChecked == true;
            if (autoHideTaskbarRoomChkV2215 != null) UiPrefsV166.AutoHideTaskbarRoomV2215 = autoHideTaskbarRoomChkV2215.IsChecked == true;
            SaveDeepScanLimitsV2213();
            SaveModDbSettingV2225();   // v2.2.13
            SaveDisabledModSettingsV2223();   // v2.2.23
            SaveStorageLimitsV2218();   // v2.2.18
            DialogBlurBackgroundV2215.RefreshOpacityAll();   // v2.2.15
            WindowWorkAreaV2214.ReclampAll();   // v2.2.15
            var mw = OwnerMain();
            if (mw != null)
            {
                mw.SetTrayModeV1514(trayChk.IsChecked == true);
                mw.ApplyAppearancePrefsV166();
            }
            else
            {
                TraySettingV1514.Save(trayChk.IsChecked == true);
            }

            var rows = (List<CatalogToggleRow>)catalogGrid.ItemsSource;
            foreach (var r in rows)
            {
                var c = catalog.FirstOrDefault(x => x.Id == r.Id);
                if (c == null) continue;
                c.Enabled = r.Enabled;
                c.Repo = (r.Repo ?? "").Trim();
            }
            Catalog.Save(catalog);
        }
    }
}
