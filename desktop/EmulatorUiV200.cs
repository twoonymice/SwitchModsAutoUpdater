// v2.0.0: Emulator Mode <-> Hardware Mode toggle and the Emulator Mode interface.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string EmulatorModeLabelV200 = "Emulator Mode";
        public const string HardwareModeLabelV200 = "Hardware Mode";
        static readonly string[] EmulatorFilterNamesV200 = { "All", SectionMap.Smash, SectionMap.SmashData, SectionMap.Exefs };

        Button modeToggleBtnV200, pingSwitchBtnV200, launchEmuBtnV200, chooseEmuBtnV200;
        StackPanel emuHeaderStackV200;
        Border emuToolsPanelV200, emuBannerV200;
        WrapPanel emuToolsRowV200;
        TextBlock emuBannerTextV200;
        Button emuBannerFixV200;
        readonly List<Button> emuToolButtonsV200 = new List<Button>();
        bool emuUiAppliedV200;
        string hardwareSdRootV200 = "";
        readonly Dictionary<FrameworkElement, object> savedTipsV200 = new Dictionary<FrameworkElement, object>();
        Visibility savedTargetSwitchV200 = Visibility.Collapsed;
        Visibility savedFwHoldV200 = Visibility.Collapsed;

        public Button ModeToggleForTestV200 { get { return modeToggleBtnV200; } }
        public Button LaunchEmulatorButtonForTestV200 { get { return launchEmuBtnV200; } }
        public Button ChooseEmulatorButtonForTestV200 { get { return chooseEmuBtnV200; } }
        public StackPanel EmulatorHeaderStackForTestV200 { get { return emuHeaderStackV200; } }
        public Border EmulatorToolsPanelForTestV200 { get { return emuToolsPanelV200; } }
        public WrapPanel EmulatorToolsRowForTestV200 { get { return emuToolsRowV200; } }
        public List<Button> EmulatorToolButtonsForTestV200 { get { return emuToolButtonsV200; } }
        public Border EmulatorBannerForTestV200 { get { return emuBannerV200; } }
        public string EmulatorBannerTextForTestV200 { get { return emuBannerTextV200 != null ? emuBannerTextV200.Text : ""; } }
        public string TitleTextForTestV200 { get { return titleText != null ? titleText.Text : ""; } }
        public Button PageSwitchForTestV200 { get { return pageSwitchBtn; } }
        public List<string> FilterNamesForTestV200 { get { return filterPills.Select(p => Convert.ToString(p.Tag)).ToList(); } }
        public Func<List<EmulatorTargetV200>, EmulatorTargetV200> EmulatorPickerHookForTestV200;
        public EmulatorPickerDialogV200 LastEmulatorPickerForTestV200;

        public List<FrameworkElement> HardwareOnlyControlsForTestV200()
        {
            var l = new List<FrameworkElement> { howToConnectBtn, sideBtnColV169, ejectSdBtnV154 != null ? ejectSdBtnV154.Parent as FrameworkElement : null,
                pingSwitchBtnV200, rcmDongleBtnV1742, stageFwBtn, payloadsBtn, installFromLinkSwitchBtn };
            return l.Where(x => x != null).ToList();
        }

        // v2.0.1 (Eric): rich purple mode toggle with its own hover / pressed shades and crisp white text.
        public static readonly Brush ModePurpleV201 = FrozenModeBrushV201(0x6D, 0x28, 0xD9);
        public static readonly Brush ModePurpleHoverV201 = FrozenModeBrushV201(0x7C, 0x3A, 0xED);
        public static readonly Brush ModePurplePressedV201 = FrozenModeBrushV201(0x5B, 0x21, 0xB6);
        public static readonly Brush ModePurpleEdgeV201 = FrozenModeBrushV201(0xA7, 0x8B, 0xFA);
        static Brush FrozenModeBrushV201(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static ControlTemplate modeToggleTemplateV201;

        static ControlTemplate ModeToggleTemplateV201()
        {
            if (modeToggleTemplateV201 != null) return modeToggleTemplateV201;
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Brushes.White);
            bd.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ModePurpleHoverV201, "bd"));
            var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, ModePurplePressedV201, "bd"));
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(UiThemeV1423.DisabledBgColor), "bd"));
            disabled.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(UiThemeV1423.DisabledBorderColor), "bd"));
            t.Triggers.Add(hover);
            t.Triggers.Add(pressed);
            t.Triggers.Add(disabled);
            t.Seal();
            modeToggleTemplateV201 = t;
            return t;
        }

        // v2.0.1: the Active Profile panel and the mode toggle share one row under the main action buttons.
        StackPanel profileModeRowV201;
        public StackPanel ProfileModeRowForTestV201 { get { return profileModeRowV201; } }
        FrameworkElement BuildProfileModeRowV201()
        {
            profileModeRowV201 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Tag = "ProfileModeRowV201" };
            var panel = BuildProfilePanelV190();
            profileModeRowV201.Children.Add(panel);
            profileModeRowV201.Children.Add(BuildModeToggleV200());
            // Keep the profile panel + toggle inside the Auto-sized left header column so the column never widens.
            Action cap = () =>
            {
                double w = Math.Max(headerTitleRowV1437 != null ? headerTitleRowV1437.ActualWidth : 0, headerPushRowV1437 != null ? headerPushRowV1437.ActualWidth : 0);
                if (w <= 0 || modeToggleBtnV200 == null) return;
                double used = modeToggleBtnV200.ActualWidth + modeToggleBtnV200.Margin.Left + modeToggleBtnV200.Margin.Right;
                profilePanelV190.MaxWidth = Math.Max(300, Math.Floor(w - used));
            };
            if (headerTitleRowV1437 != null) headerTitleRowV1437.SizeChanged += (s, e) => cap();
            if (headerPushRowV1437 != null) headerPushRowV1437.SizeChanged += (s, e) => cap();
            modeToggleBtnV200.SizeChanged += (s, e) => cap();
            return profileModeRowV201;
        }

        static bool PersistModeV201(bool test) { return !test || EmulatorModeV200.StoreOverrideForTest != null; }

        // v2.0.1: reopen in whichever mode was last used. If Emulator Mode was last but the saved emulator folder is gone,
        // use the only detected emulator when there is exactly one; otherwise stay in Hardware Mode and say why.
        public string RestoreLastModeV201()
        {
            try
            {
                if (EmulatorModeV200.On || EmulatorModeV200.LoadLastModeV201() != EmulatorModeV200.ModeEmulatorV201) return "hardware";
                var saved = EmulatorModeV200.LoadConfig();
                if (saved != null) { EnterEmulatorModeV200(saved); return EmulatorModeV200.On ? "emulator" : "hardware"; }
                var raw = EmulatorModeV200.LoadSavedTargetRawV201();
                var found = EmulatorModeV200.Detect();
                if (raw != null && found.Count == 1 && EmulatorModeV200.Validate(found[0]) == null)
                {
                    EnterEmulatorModeV200(found[0]);
                    if (EmulatorModeV200.On) { AppendLog("Emulator Mode: the saved emulator folder was not found, so " + found[0].Name + " was detected and opened instead."); return "emulator-redetected"; }
                }
                if (emuUiAppliedV200) { RestoreHardwareUiV200(); SwitchPage(activePage, false); }
                AppendLog("Started in Hardware Mode: Emulator Mode was last used, but the saved emulator folder" + (raw != null ? " (" + raw.SdRoot + ")" : "") + " no longer exists.");
                return "hardware-fallback";
            }
            catch (Exception ex) { AppendLog("Could not restore the last mode: " + ex.Message); return "hardware"; }
        }

        FrameworkElement BuildModeToggleV200()
        {
            modeToggleBtnV200 = MakeButton(EmulatorModeLabelV200, false, (s, e) => ToggleEmulatorModeV200());
            modeToggleBtnV200.Tag = "ModeToggleV200";
            modeToggleBtnV200.FontSize = 12;
            modeToggleBtnV200.FontWeight = FontWeights.Bold;
            modeToggleBtnV200.Padding = new Thickness(12, 3, 12, 3);
            // v2.0.1: sits directly to the right of the Active Profile panel, vertically centred with it.
            modeToggleBtnV200.Margin = new Thickness(8, 3, 0, 3);
            modeToggleBtnV200.HorizontalAlignment = HorizontalAlignment.Left;
            modeToggleBtnV200.VerticalAlignment = VerticalAlignment.Center;
            modeToggleBtnV200.Height = 30;
            modeToggleBtnV200.MinWidth = 118;
            modeToggleBtnV200.Foreground = Brushes.White;
            modeToggleBtnV200.Background = ModePurpleV201;
            modeToggleBtnV200.BorderBrush = ModePurpleEdgeV201;
            modeToggleBtnV200.BorderThickness = new Thickness(1);
            modeToggleBtnV200.Template = ModeToggleTemplateV201();
            modeToggleBtnV200.ToolTip = "Switch to Emulator Mode to manage Smash mods for an emulator on this PC.";
            return modeToggleBtnV200;
        }

        Border BuildEmulatorToolsPanelV200()
        {
            emuToolsRowV200 = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            emuToolsRowV200.Children.Add(new TextBlock { Text = "Emulator Tools:", Foreground = UtilityPanelV189.Text, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            AddEmuToolV200("exefs Patches", "EmuToolPatchesV200", "List and toggle exefs patches in the emulator's Smash mod folder.", () => ShowToolWindowV1514(new ExefsPatchesDialogV200(this, EmulatorModeV200.Active, () => RescanEmulatorV200("Refresh after exefs patch change"))));
            AddEmuToolV200("Shader Cache", "EmuToolShadersV200", "Back up, clear or restore the emulator's Smash shader cache.", () => ShowToolWindowV1514(new ShaderCacheDialogV200(this, EmulatorModeV200.Active)));
            AddEmuToolV200("Sync Switch ↔ Emulator", "EmuToolSyncV200", "Copy cosmetic mods, ARCropolis workspaces or profiles between your Switch SD card and the emulator.", OpenEmulatorSyncV200);
            AddEmuToolV200("Open Mod Folder", "EmuToolModsV200", "Open the emulator's native Smash mod folder (exefs).", () => { if (EmulatorModeV200.On) OpenEmulatorFolderV200(EmulatorModeV200.Active.ModsRoot); });
            emuToolsPanelV200 = UtilityPanelV189.Make(emuToolsRowV200, "EmulatorToolsPanelV200");
            emuToolsPanelV200.Padding = new Thickness(8, 1, 6, 1);
            emuToolsPanelV200.Margin = new Thickness(0, 0, 8, ToolbarRowGapV1424);
            emuToolsPanelV200.Visibility = Visibility.Collapsed;
            return emuToolsPanelV200;
        }

        void AddEmuToolV200(string text, string tag, string tip, Action act)
        {
            var b = MakeButton(text, false, (s, e) => { if (!EmulatorModeV200.On) return; try { act(); } catch (Exception ex) { AppendLog("Could not open " + text + ": " + ex.Message); } });
            b.Tag = tag; b.ToolTip = tip;
            b.FontSize = 11.5; b.Padding = new Thickness(8, 3, 8, 3); b.Height = 26;
            b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(2, 2, 2, 2);
            if (newWorkspaceBtnV1429 != null) { b.Background = newWorkspaceBtnV1429.Background; b.BorderBrush = newWorkspaceBtnV1429.BorderBrush; b.Foreground = newWorkspaceBtnV1429.Foreground; }
            emuToolButtonsV200.Add(b);
            emuToolsRowV200.Children.Add(b);
        }

        Border BuildEmulatorBannerV200()
        {
            emuBannerV200 = new Border
            {
                Tag = "EmulatorBannerV200",
                Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x26, 0x18)), BorderBrush = Amber, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 5, 8, 5), Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed
            };
            var row = new DockPanel { LastChildFill = true };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            emuBannerFixV200 = MakeButton("Copy Skyline to exefs", true, (s, e) => FixMisplacedSkylineV200());
            emuBannerFixV200.FontSize = 11.5; emuBannerFixV200.Padding = new Thickness(10, 2, 10, 2);
            var close = MakeButton("Dismiss", false, (s, e) => { emuBannerDismissedV200 = emuBannerTextV200.Text; emuBannerV200.Visibility = Visibility.Collapsed; });
            close.FontSize = 11.5; close.Padding = new Thickness(10, 2, 10, 2); close.Margin = new Thickness(0);
            btns.Children.Add(emuBannerFixV200); btns.Children.Add(close);
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);
            emuBannerTextV200 = MakeText("", 12, Fg);
            emuBannerTextV200.TextWrapping = TextWrapping.Wrap;
            emuBannerTextV200.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(emuBannerTextV200);
            emuBannerV200.Child = row;
            return emuBannerV200;
        }
        string emuBannerDismissedV200 = "";

        void InitEmulatorModeV200()
        {
            emuHeaderStackV200 = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, Tag = "EmulatorHeaderStackV200" };
            launchEmuBtnV200 = MakeButton("▶ Launch Emulator", false, (s, e) => LaunchEmulatorV200());
            launchEmuBtnV200.Tag = "LaunchEmulatorV200";
            launchEmuBtnV200.FontSize = 13; launchEmuBtnV200.FontWeight = FontWeights.Bold;
            launchEmuBtnV200.Padding = new Thickness(14, 4, 14, 4); launchEmuBtnV200.Margin = new Thickness(0);
            launchEmuBtnV200.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x8B, 0x57)); launchEmuBtnV200.Foreground = Brushes.White;
            chooseEmuBtnV200 = MakeButton("Choose Emulator ▾", false, (s, e) => ChooseEmulatorV200());
            chooseEmuBtnV200.Tag = "ChooseEmulatorV200";
            chooseEmuBtnV200.FontSize = 11; chooseEmuBtnV200.Height = 17; chooseEmuBtnV200.Padding = new Thickness(8, 0, 8, 0); chooseEmuBtnV200.Margin = new Thickness(0, 1, 0, 0);
            chooseEmuBtnV200.ToolTip = "Switch to another emulator or browse for a portable emulator folder.";
            emuHeaderStackV200.Children.Add(launchEmuBtnV200);
            emuHeaderStackV200.Children.Add(chooseEmuBtnV200);
            emuHeaderStackV200.SizeChanged += (s, e) => CapHeaderStatusWidthV1437();
            ((Panel)headerPushRowV1437).Children.Add(emuHeaderStackV200);
            // v2.0.1: restore the last selected mode once the window is loaded (never inside self-tests).
            Loaded += (s, e) => { if (!isTestMode && !Program.SelfTestRunV1422) RestoreLastModeV201(); };
            Closed += (s, e) => { if (emuUiAppliedV200) EmulatorModeV200.Leave(); };
        }

        // ---------------- switching ----------------
        public void ToggleEmulatorModeV200()
        {
            if (MutatingBusyV1435 || profileSwitchingV190) { AppendLog("Wait for the current change to finish before switching modes."); return; }
            if (EmulatorModeV200.On) { EnterHardwareModeV200(); return; }
            var saved = EmulatorModeV200.LoadConfig();
            EmulatorTargetV200 pick = saved;
            if (pick == null)
            {
                var found = EmulatorModeV200.Detect();
                if (found.Count == 1) pick = found[0];
                else pick = PickEmulatorV200(found, null);
            }
            if (pick == null) { AppendLog("Emulator Mode was not opened: no emulator was chosen."); return; }
            EnterEmulatorModeV200(pick);
        }

        public void ChooseEmulatorV200()
        {
            if (MutatingBusyV1435) return;
            var found = EmulatorModeV200.Detect();
            var cur = EmulatorModeV200.Active;
            if (cur != null && !found.Any(f => EmulatorModeV200.Same(f.SdRoot, cur.SdRoot) && f.Name == cur.Name)) found.Insert(0, cur.Clone());
            var pick = PickEmulatorV200(found, cur);
            if (pick != null) EnterEmulatorModeV200(pick);
        }

        EmulatorTargetV200 PickEmulatorV200(List<EmulatorTargetV200> found, EmulatorTargetV200 current)
        {
            if (EmulatorPickerHookForTestV200 != null) return EmulatorPickerHookForTestV200(found);
            var dlg = new EmulatorPickerDialogV200(this, found, current);
            LastEmulatorPickerForTestV200 = dlg;
            if (isTestMode || Program.SelfTestRunV1422) return null;
            dlg.ShowDialog();
            return dlg.Result;
        }

        void StopModeWorkV200()
        {
            if (scanLoading) { CancelActiveScan("cancelled by mode switch"); StopProgress(null); SetBusy(false, null); }
            CancelBgPreloadV165("mode switch", false);
            if (conflictCtsV1425 != null) { try { conflictCtsV1425.Cancel(); } catch { } }
            if (profileSyncQueuedV190 && profileSyncTimerV190 != null) { profileSyncTimerV190.Stop(); profileSyncQueuedV190 = false; SyncActiveProfileV190(); }
            arcEarlyFetchGenV1422++;
            arcSwitchGenV1426++;
            CloseModeDialogsV200();
        }

        void CloseModeDialogsV200()
        {
            try
            {
                // Dialogs opened for the previous mode must not keep writing to the other target.
                foreach (Window w in OwnedWindows.Cast<Window>().ToList())
                    try { w.Close(); } catch { }
            }
            catch { }
        }

        void ResetModeStateV200()
        {
            SwitchScanner.ForgetCachedSource();
            switchRows.Clear(); smashRows.Clear(); allRows.Clear();
            switchScanned = false; smashScanned = false;
            missingSwitchEssentials = null; missingSmashEssentials = null; smashDetectedCoreCountV169 = -1;
            smasherNormalHostWidthV169 = double.NaN;
            consoleVersions = null;
            LastConsoleVersions = null;
            ModConflictDetector.Cache.Clear();
            ArcPresetCacheV1426.ResetMemoryV200();
            PostPushState.ResetMemoryV200();
            ArcPresetReader.InvalidateFreshChoicesV1422();
            ArcPresetReader.LastChoices = new List<ArcWorkspaceChoice>();
            ArcPresetReader.LastSelectedKey = "";
            ArcPresetReader.LastFs = null;
            ArcPresetReader.SelectedChoiceKey = null;
            ArcPresetStateV1426.Known = false; ArcPresetStateV1426.Pending = false; ArcPresetStateV1426.Unavailable = false;
            ArcPresetStateV1426.LastKnownKey = ""; ArcPresetStateV1426.PendingKey = "";
            arcPrefLoadedV1420 = false; arcCacheHydratedV1422 = false;
            HydrateArcProfilesFromCacheV1422();
            profilesV190 = LoadProfilesForModeV200();
            FillProfileBoxV190();
            if (fwBadgeText != null) { fwBadgeText.Text = "Switch firmware: …"; fwBadgeText.Foreground = Muted; }
            if (ssbuBadgeText != null) { ssbuBadgeText.Text = "SSBU version: …"; ssbuBadgeText.Foreground = Muted; }
            scanText.Text = "Last scanned: —";
        }

        ProfileStoreV190 LoadProfilesForModeV200()
        {
            bool test = ProfileTestModeV190;
            if (EmulatorModeV200.On && test && EmulatorModeV200.StoreOverrideForTest != null)
                return ProfileStoreV190.LoadFromV200(true, Path.Combine(EmulatorModeV200.StateDir(EmulatorModeV200.Active), "profiles.json"));
            return ProfileStoreV190.Load(!test || ProfileStoreV190.PathOverrideForTest != null);
        }

        public void EnterEmulatorModeV200(EmulatorTargetV200 t)
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1: thin top loading bar
            string err = EmulatorModeV200.Validate(t);
            if (err != null) { AppendLog("Emulator Mode: " + err); if (!ProfileTestModeV190) MessageBox.Show(this, err, "Emulator Mode", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            StopModeWorkV200();
            if (!EmulatorModeV200.On)
            {
                hardwareSdRootV200 = connCoreV1438.State == ConnKindV1438.Sd ? ActiveSdRootV154() : "";
                savedTargetSwitchV200 = targetSwitchBtnV151 != null ? targetSwitchBtnV151.Visibility : Visibility.Collapsed;
                savedFwHoldV200 = fwHoldOffBannerV150 != null ? fwHoldOffBannerV150.Visibility : Visibility.Collapsed;
            }
            EmulatorModeV200.Enter(t);
            UsbConnectionsV210.Release();   // v2.1.0: USB transports are Hardware Mode only
            UsbConnectionsV210.NeedsDriver = false;
            UpdateUsbDriverButtonV210(false);
            if (!ProfileTestModeV190 || EmulatorModeV200.StoreOverrideForTest != null) EmulatorModeV200.SaveConfig(EmulatorModeV200.Active);
            if (PersistModeV201(ProfileTestModeV190)) EmulatorModeV200.SaveLastModeV201(true);   // v2.0.1
            ResetModeStateV200();
            linkOnline = false;
            connSdRootV1438 = new LocalSdFs(EmulatorModeV200.Active.SdRoot).RootPath;
            connSdDescV1438 = "SD card drive " + connSdRootV1438;
            connCoreV1438.NoteSd(connSdRootV1438);
            isSwitchDisconnectedV152 = false;
            versionsNotDetectedV158 = false;
            ApplyEmulatorLinkV200();
            UpdateEmulatorRunningV200();
            AppendLog("Emulator Mode: " + EmulatorModeV200.Active.Display + " (" + EmulatorModeV200.Active.SdRoot + ").");
            SwitchPage(activePage, false);
            UpdateExfatBannerV159();
            UpdateSdFreeIndicatorV1514();
            UpdateOverlayPromptV1511();
            ApplyBusyButtonStatesV1435();
            UpdateOfflineDisabledControlsV1510();
            UpdateEmulatorBannerV200();
            UpdateSmashBallFlamesV180();   // v2.0.1
            if (!ProfileTestModeV190)
            {
                HydrateCachedRowsV1423(activePage, true);
                RunUniversalScan("Check Emulator Mods", null, false);
            }
        }

        public void EnterHardwareModeV200()
        {
            PageLoadBarV221.Pulse(this);   // v2.2.1: thin top loading bar
            if (!EmulatorModeV200.On) return;
            StopModeWorkV200();
            EmulatorModeV200.Leave();
            if (PersistModeV201(ProfileTestModeV190)) EmulatorModeV200.SaveLastModeV201(false);   // v2.0.1
            RestoreHardwareUiV200();
            ResetModeStateV200();
            connCoreV1438.State = ConnKindV1438.Unknown;
            connCoreV1438.SdRoot = "";
            connSdRootV1438 = ""; connSdDescV1438 = "";
            lastSeenConnKindV154 = ConnKindV1438.Unknown;
            lastSdRootSeenV154 = "";
            exfatCheckedRootV159 = "";
            linkOnline = false;
            linkText.Text = "Checking Switch Wi-Fi connection…"; linkText.Foreground = Muted;
            hbText.Text = "Smash heartbeat: …"; hbText.Foreground = Amber; hbText.ToolTip = null;
            AppendLog("Hardware Mode.");
            UpdateSmashBallFlamesV180();   // v2.0.1: off unless Smash is running on the Switch
            SwitchPage(activePage, false);
            UpdateEjectSdButtonV154();
            UpdateSdFreeIndicatorV1514();
            ApplyBusyButtonStatesV1435();
            UpdateOfflineDisabledControlsV1510();
            if (!ProfileTestModeV190)
            {
                HydrateCachedRowsV1423(activePage, true);
                RunUniversalScan(activePage == AppPage.Smash ? "Check Smash Mods" : "Check Switch Mods", null, false);
            }
        }

        void TipV200(FrameworkElement e, string tip)
        {
            if (e == null) return;
            if (!savedTipsV200.ContainsKey(e)) savedTipsV200[e] = e.ToolTip;
            e.ToolTip = tip;
        }

        void RestoreHardwareUiV200()
        {
            emuUiAppliedV200 = false;
            modeToggleBtnV200.Content = EmulatorModeLabelV200;
            modeToggleBtnV200.Background = ModePurpleV201;   // v2.0.1: purple in both modes
            modeToggleBtnV200.ToolTip = "Switch to Emulator Mode to manage Smash mods for an emulator on this PC.";
            emuHeaderStackV200.Visibility = Visibility.Collapsed;
            emuToolsPanelV200.Visibility = Visibility.Collapsed;
            emuBannerV200.Visibility = Visibility.Collapsed;
            foreach (var c in new FrameworkElement[] { howToConnectBtn, sideBtnColV169, ejectSdBtnV154 != null ? ejectSdBtnV154.Parent as FrameworkElement : null, pingSwitchBtnV200, rcmDongleBtnV1742, pingedText, badgeBorders.Count > 0 ? badgeBorders[0] : null })
                if (c != null) c.Visibility = Visibility.Visible;
            if (targetSwitchBtnV151 != null) targetSwitchBtnV151.Visibility = savedTargetSwitchV200;
            if (fwHoldOffBannerV150 != null) fwHoldOffBannerV150.Visibility = savedFwHoldV200;
            openSdCardBtn.Content = OpenSdCard.ButtonLabel;
            pushLocalPluginBtn.Content = "Push Local Plugin (.nro)…";
            starterEssentialsBtn.Content = "Starter Essentials…";
            starterEssentialsBtn.ToolTip = "Install missing essentials (Atmosphère, Hekate, sys-patch, ftpsrv, nx-ovlloader, Ultrahand, SwitchUpdater.ovl) on a blank, stock or partially modded SD card.";
            pushInsteadBtn.ToolTip = "Push Updates to Switch even though some Starter Essentials are missing: download every row marked Update available and push it to the Switch.";
            if (emptyStarterBtnV1741 != null) { emptyStarterBtnV1741.Content = "Install Starter Essentials Kit"; emptyStarterBtnV1741.ToolTip = "Install the Starter Essentials kit (Atmosphère, Hekate, homebrew and Smash essentials) to your Switch SD card."; }
            foreach (var kv in savedTipsV200) kv.Key.ToolTip = kv.Value;
            savedTipsV200.Clear();
        }

        void ApplyEmulatorUiV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null || emuHeaderStackV200 == null) return;
            emuUiAppliedV200 = true;
            bool smash = activePage == AppPage.Smash;
            modeToggleBtnV200.Content = HardwareModeLabelV200;
            modeToggleBtnV200.Background = ModePurpleV201;   // v2.0.1: purple in both modes
            modeToggleBtnV200.ToolTip = "Switch back to Hardware Mode for your real Switch.";
            foreach (var c in new FrameworkElement[] { howToConnectBtn, sideBtnColV169, ejectSdBtnV154 != null ? ejectSdBtnV154.Parent as FrameworkElement : null, pingSwitchBtnV200, rcmDongleBtnV1742,
                stageFwBtn, payloadsBtn, installFromLinkSwitchBtn, targetSwitchBtnV151, pingedText, badgeBorders.Count > 0 ? badgeBorders[0] : null, connectBanner, overlayBanner, fwHoldOffBannerV150 })
                if (c != null) c.Visibility = Visibility.Collapsed;
            emuHeaderStackV200.Visibility = Visibility.Visible;
            double h = pushBtn.Height;
            if (double.IsNaN(h) || h <= 0)
            {
                sideBtnColV169.Visibility = Visibility.Visible;
                sideBtnColV169.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                h = sideBtnColV169.DesiredSize.Height;
                sideBtnColV169.Visibility = Visibility.Collapsed;
                if (h <= 0) h = 44;
                pushBtn.VerticalAlignment = VerticalAlignment.Top; pushBtn.Height = h;
            }
            launchEmuBtnV200.Height = h;
            bool canLaunch = EmulatorModeV200.CanLaunch(t);
            launchEmuBtnV200.Content = canLaunch ? "▶ Launch Emulator" : "Set Emulator .exe";
            launchEmuBtnV200.ToolTip = canLaunch ? "Start " + t.Name + " (" + t.ExePath + ")." : "Choose the " + t.Name + " program so it can be launched from here.";
            chooseEmuBtnV200.Content = (t.Name.Length > 22 ? t.Name.Substring(0, 22) + "…" : t.Name) + " ▾";
            emuToolsPanelV200.Visibility = Visibility.Visible;
            if (safetyCol != null) safetyCol.Header = "Emulator";
            scanBtn.Content = smash ? "Scan Smash / Emulator" : "Scan Emulator";
            openSdCardBtn.Content = "Open Emulator SD";
            TipV200(openSdCardBtn, "Open the emulator's virtual SD card folder: " + t.SdRoot);
            pushLocalPluginBtn.Content = "Install Local Plugin (.nro)…";
            TipV200(pushLocalPluginBtn, "Copy a Smash plugin (.nro) into the emulator's Skyline plugins folder.");
            TipV200(popularSwitchBtn, "Browse emulator-friendly GitHub Smash mods and GameBanana Smash mods.");
            TipV200(popularSmashBtn, "Browse GameBanana Smash mods and emulator-friendly GitHub Smash mods.");
            TipV200(installFromFileSwitchBtnV1428, "Install a local ARCropolis mod folder or archive, or a Skyline .nro plugin, into the emulator.");
            TipV200(installFromFileSmashBtnV1428, "Install a local ARCropolis mod folder or archive, or a Skyline .nro plugin, into the emulator.");
            TipV200(toolsBtnV1514, "Emulator tools and Smash mod tools.");
            TipV200(helpBtnV171, "Support report and feedback.");
            TipV200(pageSwitchBtn, "Switch between the Emulator Mods page and the Smash Mods page.");
            TipV200(profileBoxV190, "The profile whose plugins, ARCropolis workspace and cosmetic mods are in your emulator. Pick another profile to apply its setup.");
            foreach (var b in smashToolButtonsV190) TipV200(b, Convert.ToString(b.Content) + " for your emulator's Smash mods.");
            TipV200(checkBtn, "Check your emulator's Smash mods for updates.");
            TipV200(scanBtn, "Scan your emulator's folders for installed mods.");
            if (!smash) installModFromLinkBtn.Visibility = Visibility.Visible;
            UpdateEmulatorKitButtonV200();
            UpdatePushButton();
            UpdateEmulatorBannerV200();
        }

        void ApplyEmulatorLinkV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null || linkText == null) return;
            linkOnline = false;
            if (connectBanner != null) connectBanner.Visibility = Visibility.Collapsed;
            linkText.Text = "● Emulator Mode: " + t.Display + " — connected (" + t.SdRoot + ")";
            linkText.Foreground = Green;
        }

        // v2.0.1: Smash Ball flames in Emulator Mode: emulator confirmed running, or smash_heartbeat.txt on the
        // emulator's virtual SD card actively ticking (its content changed within the last few checks).
        bool emuFlamesActiveV201;
        string emuHbLastV201;
        DateTime emuHbChangedUtcV201 = DateTime.MinValue;
        internal bool EmulatorFlamesActiveForTestV201 { get { return emuFlamesActiveV201; } }

        bool EmulatorHeartbeatTickingV201(EmulatorTargetV200 t)
        {
            string cur = null;
            try
            {
                string p = Path.Combine(t.SdRoot ?? "", "ultimate", "autoupdater", "smash_heartbeat.txt");
                if (File.Exists(p))
                {
                    using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) cur = sr.ReadToEnd().Trim();
                }
            }
            catch { cur = null; }
            if (cur == null) { emuHbLastV201 = null; emuHbChangedUtcV201 = DateTime.MinValue; return false; }
            if (emuHbLastV201 != null && cur != emuHbLastV201) emuHbChangedUtcV201 = DateTime.UtcNow;
            emuHbLastV201 = cur;
            return emuHbChangedUtcV201 != DateTime.MinValue && (DateTime.UtcNow - emuHbChangedUtcV201).TotalSeconds <= 15;
        }

        void UpdateEmulatorRunningV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null || hbText == null) return;
            string proc = EmulatorModeV200.RunningProcess(t);
            bool ticking = EmulatorHeartbeatTickingV201(t);
            emuFlamesActiveV201 = proc.Length > 0 || ticking;
            hbText.Text = proc.Length > 0 ? "Emulator: running" : "Emulator: closed";
            hbText.Foreground = proc.Length > 0 ? Amber : Green;
            hbText.ToolTip = proc.Length > 0 ? t.Name + " is open. Close it before changing mod files." : t.Name + " is not running. Safe to apply changes.";
            if (proc.Length == 0 && ticking) hbText.ToolTip = t.Name + " is not running, but Smash is writing its heartbeat on the emulator's SD card.";
            UpdateSmashBallFlamesV180();   // v2.0.1: flames follow the running-emulator status
        }

        void UpdateEmulatorPushButtonV200()
        {
            if (pushBtn == null) return;
            bool smash = activePage == AppPage.Smash;
            string baseLabel = smash ? "Apply Smash Updates to Emulator" : "Apply Updates to Emulator";
            int n = allRows.Count(r => r.StatusKind == "update" || (r.Status ?? "").StartsWith("Update available", StringComparison.OrdinalIgnoreCase));
            UpdateSmasherEssentialsKitV169();
            if (StarterMissing || SmasherKitActiveV169)
            {
                pushBtn.Content = smash ? EmulatorKitsV200.SmasherLabel : EmulatorKitsV200.StarterLabel + " (" + missingStarterEssentials.Count + " missing)";
                if (smash && smasherCtaHostV169 != null && !double.IsNaN(smasherCtaHostV169.Width))
                {
                    pushInsteadBtn.Content = "Apply Updates";
                    FitSmasherKitPairV169(smasherCtaHostV169.Width);
                    pushBtn.ToolTip = "Install the missing Smash mod framework pieces into your emulator.";
                    pushInsteadBtn.ToolTip = "Apply updates to the emulator without installing the kit.";
                    return;
                }
                pushBtn.ToolTip = "Install the missing Smash mod framework pieces into your emulator.";
                pushInsteadBtn.Content = baseLabel;
                pushInsteadBtn.ToolTip = "Apply updates to the emulator without installing the kit.";
                return;
            }
            pushInsteadBtn.Content = baseLabel;
            pushBtn.Content = n > 0 ? baseLabel + " (" + n + ")" : baseLabel;
            pushBtn.ToolTip = "Download every row marked \"Update available\" and apply it to your emulator, after a confirmation.";
        }

        void UpdateEmulatorKitButtonV200()
        {
            if (starterEssentialsBtn == null) return;
            bool smash = activePage == AppPage.Smash;
            starterEssentialsBtn.Content = (smash ? EmulatorKitsV200.SmasherLabel : EmulatorKitsV200.StarterLabel) + "…";
            starterEssentialsBtn.ToolTip = smash ? "Emulator-friendly Smash staples such as Smashline and Training Modpack." : "Install Skyline (exefs), ARCropolis (sdmc), nro-hook, param-hook and imgui-smash into your emulator.";
            starterEssentialsBtn.Visibility = !smash && StarterMissing ? Visibility.Collapsed : Visibility.Visible;
        }

        void ApplyEmulatorEmptyStateV200()
        {
            if (emptyStartBtnV155 != null) emptyStartBtnV155.Visibility = Visibility.Collapsed;
            if (emptyHowToBtnV155 != null) emptyHowToBtnV155.Visibility = Visibility.Collapsed;
            if (emptyRcmPanelV157 != null) emptyRcmPanelV157.Visibility = Visibility.Collapsed;
            if (emptyStarterBtnV1741 != null)
            {
                emptyStarterBtnV1741.Visibility = Visibility.Visible; emptyStarterBtnV1741.IsEnabled = true;
                emptyStarterBtnV1741.Content = activePage == AppPage.Smash ? "Install " + EmulatorKitsV200.SmasherLabel : "Install " + EmulatorKitsV200.StarterLabel;
                emptyStarterBtnV1741.ToolTip = "Install the Smash mod framework into your emulator.";
            }
            if (disconnectedListTitleV152 != null) disconnectedListTitleV152.Text = "No mods detected in this emulator yet.";
            if (disconnectedListSubV152 != null) disconnectedListSubV152.Text = "Install the emulator kit to get started, or sync mods from your Switch SD card.";
        }

        internal void UpdateEmulatorBannerV200()
        {
            if (emuBannerV200 == null) return;
            var t = EmulatorModeV200.Active;
            if (t == null) { emuBannerV200.Visibility = Visibility.Collapsed; return; }
            var warns = EmulatorModeV200.Warnings(switchRows.Concat(smashRows));
            if (warns.Count == 0) { emuBannerV200.Visibility = Visibility.Collapsed; return; }
            string text = "⚠ Emulator compatibility: " + string.Join("  ", warns.Take(2).ToArray()) + (warns.Count > 2 ? "  (+" + (warns.Count - 2) + " more)" : "");
            emuBannerTextV200.Text = text;
            emuBannerTextV200.ToolTip = string.Join("\n", warns.ToArray());
            bool misplaced = EmulatorModeV200.MisplacedSkyline(t).Length > 0 && !File.Exists(Path.Combine(EmulatorModeV200.SkylineExefs(t), "subsdk9"));
            emuBannerFixV200.Visibility = misplaced ? Visibility.Visible : Visibility.Collapsed;
            emuBannerV200.Visibility = text == emuBannerDismissedV200 ? Visibility.Collapsed : Visibility.Visible;
        }

        void FixMisplacedSkylineV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null || !ConfirmV1514(this, "Copy Skyline from the emulator's SD folder into " + EmulatorModeV200.SkylineExefs(t) + "?")) return;
            if (!TryBeginWriteV1737("Copying Skyline")) return;
            try { string e = EmulatorModeV200.MoveMisplacedSkyline(t); AppendLog(e.Length == 0 ? "Copied Skyline into the emulator's exefs folder." : e); }
            catch (Exception ex) { AppendLog("Could not copy Skyline: " + ex.Message); }
            finally { EndExternalWriteV1435(); }
            RescanEmulatorV200("Refresh after Skyline copy");
        }

        internal bool ConfirmEmulatorWriteV200(string why)
        {
            if (Dispatcher.CheckAccess()) return EmulatorModeV200.ConfirmWrite(this, why);
            return (bool)Dispatcher.Invoke(new Func<bool>(() => EmulatorModeV200.ConfirmWrite(this, why)));
        }

        internal void RescanEmulatorV200(string label)
        {
            if (!EmulatorModeV200.On) return;
            switchScanned = false; smashScanned = false;
            UpdateEmulatorBannerV200();
            if (ProfileTestModeV190) return;
            if (!busy || scanLoading) RunUniversalScan(label, null, false);
        }

        void RefreshEmulatorPageAfterInstallV200()
        {
            if (activePage == AppPage.Smash) { switchScanned = false; UpdateEmulatorBannerV200(); return; }
            if (ProfileTestModeV190) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => RescanEmulatorV200("Refresh after install")));
        }

        void OpenEmulatorFolderV200(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (OpenSdCard.LaunchHookForTest != null) { OpenSdCard.LaunchHookForTest("explorer.exe", "\"" + dir + "\""); return; }
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = false });
                AppendLog("Opened " + dir + ".");
            }
            catch (Exception ex) { AppendLog("Could not open " + dir + ": " + ex.Message); }
        }

        void LaunchEmulatorV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null) return;
            if (!EmulatorModeV200.CanLaunch(t))
            {
                if (ProfileTestModeV190) return;
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose the " + t.Name + " program", Filter = "Programs (*.exe)|*.exe" };
                if (dlg.ShowDialog(this) != true) return;
                t.ExePath = dlg.FileName;
                EmulatorModeV200.SaveConfig(t);
                ApplyEmulatorUiV200();
                return;
            }
            string err = EmulatorModeV200.Launch(t);
            AppendLog(err.Length == 0 ? "Launched " + t.Name + "." : err);
            if (err.Length > 0 && !ProfileTestModeV190) MessageBox.Show(this, err, "Launch Emulator", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void OpenEmulatorKitV200(bool smasher)
        {
            var t = EmulatorModeV200.Active;
            if (t == null) return;
            var dlg = new EmulatorKitDialogV200(this, t, smasher, l => AppendLog(l), () => RescanEmulatorV200("Refresh after emulator kit"));
            ShowToolWindowV1514(dlg);
        }

        PopularModsDialog OpenEmulatorBrowseV200(bool smash)
        {
            Func<List<ComponentRow>> rows = () => smashRows.Concat(switchRows).ToList();
            Action<PopularModEntry> install = e =>
            {
                if (e.CatalogId == "ozone") { OpenEmulatorKitV200(false); return; }
                OpenInstallModFromLink(e.InstallUrl);
            };
            var dlg = new PopularModsDialog(this, smash, rows, install, l => AppendLog(l), false, install, rows, install, rows);
            LastPopularDialogForTest = dlg;
            dlg.Show();
            return dlg;
        }

        void OpenEmulatorSyncV200()
        {
            var t = EmulatorModeV200.Active;
            if (t == null) return;
            var drives = new List<string>();
            if (!string.IsNullOrEmpty(hardwareSdRootV200) && Directory.Exists(hardwareSdRootV200)) drives.Add(hardwareSdRootV200);
            if (!ProfileTestModeV190)
            {
                try
                {
                    var s = AppSettings.Load();
                    if (!string.IsNullOrEmpty(s.SdDrive) && LocalSdFs.LooksLikeSwitchSd(s.SdDrive) && !drives.Any(d => EmulatorModeV200.Same(d, s.SdDrive))) drives.Add(s.SdDrive);
                    foreach (var d in LocalSdFs.FindSwitchSdDrives()) if (!drives.Any(x => EmulatorModeV200.Same(x, d))) drives.Add(d);
                }
                catch { }
            }
            string hwPath = ProfileStoreV190.PathOverrideForTest ?? ProfileStoreV190.HardwarePathV200;
            var dlg = new EmulatorSyncDialogV200(this, t, drives, () => ProfileStoreV190.LoadFromV200(true, hwPath), () => profilesV190, l => AppendLog(l), () =>
            {
                FillProfileBoxV190();
                UpdateProfileIndicatorV190();
                RescanEmulatorV200("Refresh after sync");
            });
            ShowToolWindowV1514(dlg);
        }

        void InstallLocalEmulatorPluginV200()
        {
            if (WriteBlockedV1435) return;
            var t = EmulatorModeV200.Active;
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose a Smash plugin (.nro) for the emulator", Filter = "Smash plugins (*.nro)|*.nro" };
            if (dlg.ShowDialog(this) != true) return;
            string file = dlg.FileName, name = Path.GetFileName(file);
            string warn = EmulatorModeV200.CompatWarning("", name, name);
            if (MessageBox.Show(this, "Install " + name + " into " + t.Name + "'s Skyline plugins folder?" + (warn.Length > 0 ? "\n\n⚠ " + warn : ""), "Install Local Plugin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!TryBeginWriteV1737("Installing " + name)) return;
            try
            {
                var target = new SdPushTarget(t.SdRoot);
                string rel = SmashStarterKit.PluginDir + "/" + name;
                var bk = BackupManager.Begin("install_" + name);
                if (bk != null) bk.Target = target.Describe();
                target.MakeDir(SmashStarterKit.PluginDir);
                BackupManager.BeforeChange(target, rel);
                target.Put(rel, file);
                string bm = BackupManager.End();
                if (bm.Length > 0) AppendLog(bm);
                UpsertInstalledSkylinePluginsInPlace(new[] { name }, "", "");
            }
            catch (Exception ex) { AppendLog("Could not install " + name + ": " + ex.Message); MessageBox.Show(this, ex.Message, "Install Local Plugin", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { EndExternalWriteV1435(); }
        }

        ContextMenu BuildEmulatorToolsMenuV200()
        {
            var cm = new ContextMenu();
            Action<string, Action> add = (label, act) => { var mi = new MenuItem { Header = label }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            foreach (var b in emuToolButtonsV200) { var bb = b; add(Convert.ToString(b.Content) + "…", () => bb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))); }
            add("Choose Emulator…", ChooseEmulatorV200);
            cm.Items.Add(new Separator());
            add("Fighter Slots (c00–c07+)…", () => ShowToolWindowV1514(BuildFighterSlotsDialogV1514()));
            add("Sounds Mod Manager…", () => ShowToolWindowV1514(BuildMusicDialogV1514()));
            add("Export / Import Loadout…", () => ShowToolWindowV1514(BuildLoadoutDialogV1514()));
            add("Mod-Crash Bisect Wizard…", () => ShowToolWindowV1514(BuildBisectDialogV160()));
            add("ARCropolis & Plugin Config Editor…", () => ShowToolWindowV1514(BuildArcConfigDialogV160()));
            cm.Items.Add(new Separator());
            var tray = new MenuItem { Header = "Minimize to System Tray & Check for Updates", IsCheckable = true, IsChecked = TraySettingV1514.Load() };
            tray.Click += (s, e) => SetTrayModeV1514(tray.IsChecked);
            cm.Items.Add(tray);
            return cm;
        }

        ContextMenu BuildEmulatorHelpMenuV200()
        {
            var cm = new ContextMenu();
            Action<string, Action> add = (label, act) => { var mi = new MenuItem { Header = label }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add("Copy Privacy-Redacted Support Report…", () => ShowToolWindowV1514(BuildSupportReportDialogV160()));
            add("Feedback…", () => OpenFeedbackDialogV170());
            return cm;
        }
    }
}
