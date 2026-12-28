// v1.5.2: Disconnected / null state inside the main mod list (both Switch Mods and Smash Mods pages).
// When the Switch is not connected (at startup before any connection, when a scan finds nothing reachable,
// or when ConnectionMonitorV1438 transitions to Offline), stale rows are cleared on BOTH pages and a clean
// centered red disconnected message is shown inside the table area. Reconnecting hides it automatically.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string DisconnectedListMsgV152 = "● Not connected — make sure your PC and Switch are on the same Wi-Fi (or hotspot) with ftpsrv running, connect via USB (Hekate), or plug in your Switch SD card.";

        Border tableBorderV152;
        Border disconnectedListOverlayV152;
        TextBlock disconnectedListTitleV152;
        TextBlock disconnectedListSubV152;
        bool isSwitchDisconnectedV152;
        bool emptyShownV1741;
        // v1.7.87: last computed empty-overlay state, shared with gallery host
        // visibility. Gallery mode must never hide this overlay (it lives in
        // the table host gallery mode collapses — launch showed only the
        // gallery's "No mods to show." even disconnected / connected-empty).
        bool emptyOverlayShowV1787;
        bool emptyNoModsV1787;
        public string EmptyListStateForTestV1787 { get { return EmptyListStateV1787(); } }
        public bool EmptyOverlayShownForTestV1787 { get { return emptyOverlayShowV1787; } }
        public UIElement TableHostForTestV1787 { get { return tableHostV1780; } }
        public UIElement GalleryHostForTestV1787 { get { return (UIElement)galleryHostWrapV17134 ?? galleryHostV1780; } }
        public Button EmptyHowToForTestV1787 { get { return emptyHowToBtnV155; } }
        public FrameworkElement EmptyRcmPanelForTestV1787 { get { return emptyRcmPanelV157; } }
        // Distinct list-area states: disconnected (incl. launch, before any
        // connection) / connected-empty (scanned, zero mods) show the overlay;
        // loading and filtered-empty never do.
        // Test seam: drive each empty state without a real Switch/scan.
        public void SetEmptyStateForTestV1787(bool disconnected, bool scanned, bool loading)
        {
            isSwitchDisconnectedV152 = disconnected;
            if (activePage == AppPage.Smash) smashScanned = scanned; else switchScanned = scanned;
            scanLoading = loading;
            UpdateDisconnectedListUiV152();
        }
        // v1.7.89 test seam: rows land exactly like scan completion does
        // (allRows replaced, live view synced, scanned, loading cleared,
        // empty-state UI refreshed) without a real Switch/scan.
        public void SimulateScanRowsLandedForTestV1789(List<ComponentRow> rows)
        {
            allRows.Clear(); if (rows != null) allRows.AddRange(rows);
            SyncLiveView();
            if (activePage == AppPage.Smash) smashScanned = true; else switchScanned = true;
            scanLoading = false;
            UpdateDisconnectedListUiV152();
        }
        internal string EmptyListStateV1787()
        {
            if (isSwitchDisconnectedV152) return "disconnected";
            bool scanned = activePage == AppPage.Smash ? smashScanned : switchScanned;
            if (allRows.Count == 0 && scanned && !scanLoading) return "connected-empty";
            if (allRows.Count == 0) return "loading";
            return "mods";
        }

        public bool ModGridVisibleForTestV1510 { get { return grid != null && grid.Visibility == Visibility.Visible; } }
        public bool IsSwitchDisconnectedForTestV1510 { get { return isSwitchDisconnectedV152; } }
        public void ShowRowsForTestV1510(List<ComponentRow> rows) { ShowRows(rows); }
        public Border CompactToggleForTestV1510 { get { return compactToggle; } }
        public Border DisconnectedListOverlayForTestV152 { get { return disconnectedListOverlayV152; } }
        public TextBlock DisconnectedListTextForTestV152 { get { return disconnectedListTitleV152; } }
        Button emptyStartBtnV155, emptyHowToBtnV155, emptyStarterBtnV1741;
        public Button EmptyStarterButtonForTestV1741 { get { return emptyStarterBtnV1741; } }
        public const string EmptyStartButtonTextV155 = "Get Started / Start from Unmodded Switch";
        public Button EmptyStartButtonForTestV155 { get { return emptyStartBtnV155; } }
        public Button EmptyHowToButtonForTestV155 { get { return emptyHowToBtnV155; } }

        Button MakeEmptyStateButtonV155(string label, bool primary)
        {
            var b = new Button
            {
                Content = label,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(26, 12, 26, 12),
                MinHeight = 52,
                Foreground = Brushes.White,
                Background = primary ? Accent : new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xD6)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(8)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }

        public bool IsDisconnectedListShownForTestV152 { get { return disconnectedListOverlayV152 != null && disconnectedListOverlayV152.Visibility == Visibility.Visible; } }

        // v1.5.10: the offline stack (title + onboarding buttons + RCM panel) is vertically centered while it fits, but when the
        // list area is shorter than the stack (windowed mode) it is top-aligned inside a ScrollViewer, so the "Not connected"
        // title can never be pushed above the top edge of the list area.
        ScrollViewer WrapEmptyStackScrollV1510(StackPanel stack)
        {
            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Focusable = false
            };
            var inner = new Grid();
            inner.Children.Add(stack);
            sv.Content = inner;
            Action fit = () =>
            {
                double vp = sv.ViewportHeight > 0 ? sv.ViewportHeight : sv.ActualHeight;
                inner.MinHeight = Math.Max(0, vp);
            };
            sv.SizeChanged += (s, e) => fit();
            sv.ScrollChanged += (s, e) => fit();
            return sv;
        }

        UIElement WrapTableWithDisconnectedOverlayV152(DataGrid dg)
        {
            var host = new Grid();
            host.Children.Add(dg);

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 680,
                Margin = new Thickness(24, 14, 24, 14)   // v1.5.10: tighter vertical margins so the offline stack fits windowed mode
            };

            disconnectedListTitleV152 = new TextBlock
            {
                Text = DisconnectedListMsgV152,
                Foreground = Red,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            stack.Children.Add(disconnectedListTitleV152);

            disconnectedListSubV152 = new TextBlock
            {
                Text = "Switch Mods — waiting for a connected Switch or SD card.",
                Foreground = Muted,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            stack.Children.Add(disconnectedListSubV152);

            // v1.5.5: two large side-by-side onboarding buttons for new users, only in the no-connection empty state.
            var emptyBtnsV155 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };   // v1.5.10
            emptyStartBtnV155 = MakeEmptyStateButtonV155("Get Started / Start from Unmodded Switch", true);
            emptyStartBtnV155.Margin = new Thickness(0, 0, 12, 0);
            emptyStartBtnV155.ToolTip = "Start from a completely unmodded Switch: guided walkthrough for RCM, one-click APX driver install, injecting Hekate, and installing Starter Essentials.";
            emptyStartBtnV155.Click += (s, e) => { try { OpenStartUnmoddedWizard(0); } catch { } };
            emptyHowToBtnV155 = MakeEmptyStateButtonV155("How to Connect?", false);
            emptyHowToBtnV155.MinWidth = 220;
            emptyHowToBtnV155.ToolTip = "How to connect your Switch over Wi-Fi FTP (ftpsrv) or via SD card.";
            emptyHowToBtnV155.Click += (s, e) => { try { OpenConnectGuide(); } catch { } };
            emptyBtnsV155.Children.Add(emptyStartBtnV155);
            emptyBtnsV155.Children.Add(emptyHowToBtnV155);
            stack.Children.Add(emptyBtnsV155);
            // v1.7.41: giant Install Starter Essentials button (same action as Starter Essentials button).
            emptyStarterBtnV1741 = MakeEmptyStateButtonV155("Install Starter Essentials Kit", true);
            emptyStarterBtnV1741.FontSize = 20; emptyStarterBtnV1741.MinHeight = 64; emptyStarterBtnV1741.MinWidth = 460;
            emptyStarterBtnV1741.Margin = new Thickness(0, 12, 0, 0);
            emptyStarterBtnV1741.ToolTip = "Install the Starter Essentials kit (Atmosphère, Hekate, homebrew and Smash essentials) to your Switch SD card.";
            emptyStarterBtnV1741.Click += (s, e) => { try { OpenStarter(); } catch { } };
            stack.Children.Add(emptyStarterBtnV1741);
            stack.Children.Add(BuildEmptyRcmPanelV157());   // v1.5.7: live RCM detector + giant Inject Payload button

            disconnectedListOverlayV152 = new Border
            {
                Tag = "DisconnectedListOverlayV152",
                Background = new SolidColorBrush(Color.FromArgb(0x80, 0x0D, 0x12, 0x1C)),   // v1.5.13: 50% transparent dark glass so custom background artwork shows through while mod list stays Collapsed
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = WrapEmptyStackScrollV1510(stack)   // v1.5.10
            };
            host.Children.Add(disconnectedListOverlayV152);

            tableBorderV152 = new Border
            {
                Background = TableBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6),
                Child = host,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            // In normal interactive startup (not self-tests), start in disconnected null state until a source connects.
            if (!isTestMode && !Program.SelfTestRunV1422)
            {
                isSwitchDisconnectedV152 = true;
                UpdateDisconnectedListUiV152();
                Loaded += (s, e) => { if (isSwitchDisconnectedV152) ApplyDisconnectedVersionBadgesV158(); };   // v1.5.8: badges exist after construction
            }

            return tableBorderV152;
        }

        public void EnterDisconnectedListStateV152()
        {
            if (EmulatorModeV200.On && System.IO.Directory.Exists(EmulatorModeV200.Active.SdRoot)) return;   // v2.0.0
            CancelBgPreloadV165("Switch disconnected", false);   // v1.6.5: stop background preload of the other page
            isSwitchDisconnectedV152 = true;
            switchRows.Clear();
            smashRows.Clear();
            allRows.Clear();
            switchScanned = false;
            smashScanned = false;
            if (summaryText != null)
            {
                summaryText.Text = "Not connected";
                summaryText.Foreground = Red;
            }
            UpdatePushButton();
            BuildFilterPills();
            RefreshGridView();
            UpdateDisconnectedListUiV152();
            ApplyDisconnectedVersionBadgesV158();   // v1.5.8
        }

        // v1.6.7: a finished scan that opened the SD card / FTP source is authoritative. If the background connection monitor had
        // marked Offline earlier (e.g. its first probe raced the launch scan while the USB SD Tools drive was still settling), the
        // monitor state is corrected first so the v1.5.13 guard below cannot keep the disconnected overlay / grayed controls.
        internal void ReconcileConnectedUiAfterScanV167(string kind)
        {
            try
            {
                bool usbV210 = UsbConnectionsV210.IsUsbKind(kind) && !EmulatorModeV200.On;   // v2.1.0
                if (kind != "sd" && kind != "ftp" && !usbV210) return;
                if (usbV210 && connCoreV1438 != null && !UsbConnectionsV210.IsUsbState(connCoreV1438.State))
                {
                    connCoreV1438.NoteUsbV210(kind);
                    ApplyUsbHeaderV210(connCoreV1438.State, -2);
                }
                if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Offline)
                {
                    if (kind == "sd") connCoreV1438.NoteSd(connSdRootV1438 ?? "");
                    else connCoreV1438.NoteFtp(lastFtpEndpoint);
                }
                if (isSwitchDisconnectedV152) ExitDisconnectedListStateV152(false);
                else UpdateDisconnectedListUiV152();
                ApplyBusyButtonStatesV1435();
            }
            catch { }
        }

        public void ExitDisconnectedListStateV152(bool triggerRescan)
        {
            // v1.5.13: never hide or flicker the offline panel while the connection monitor still reports Offline.
            if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Offline)
            {
                isSwitchDisconnectedV152 = true;
                UpdateDisconnectedListUiV152();
                return;
            }
            bool wasDisconnected = isSwitchDisconnectedV152;
            isSwitchDisconnectedV152 = false;
            UpdateDisconnectedListUiV152();
            ClearDisconnectedVersionBadgesV158();   // v1.5.8
            // v1.7.74: versions detected while the disconnected guard was up were stored
            // but never shown; re-apply them now that we are connected again.
            if (consoleVersions != null) UpdateVersionBadges(consoleVersions);
            else if (LastConsoleVersions != null) UpdateVersionBadges(LastConsoleVersions);
            if (triggerRescan && wasDisconnected && allRows.Count == 0 && !busy && !scanLoading && !isTestMode && !Program.SelfTestRunV1422)
            {
                bool isSmash = activePage == AppPage.Smash;
                RunUniversalScan(isSmash ? "Check Smash Mods" : "Check Switch Mods", null, false);
            }
        }

        internal void UpdateDisconnectedListUiV152()
        {
            if (disconnectedListOverlayV152 == null || grid == null) return;
            // v1.5.10: while the connection monitor reports Offline, background refreshes / cache loads can never bring the list back.
            if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Offline && !isSwitchDisconnectedV152) isSwitchDisconnectedV152 = true;
            string emptyStateV1787 = EmptyListStateV1787();
            bool noMods = emptyStateV1787 == "connected-empty";   // v1.7.41
            bool show = emptyStateV1787 == "disconnected" || noMods;
            bool wasShowingV1787 = emptyOverlayShowV1787;
            emptyOverlayShowV1787 = show;
            emptyNoModsV1787 = noMods;
            if (disconnectedListTitleV152 != null)
                disconnectedListTitleV152.Text = noMods ? "No mods detected on this SD card yet." : DisconnectedListMsgV152;
            if (show && !emptyShownV1741) { emptyShownV1741 = true; NudgeWindowForListV1740(); }   // v1.7.41: nudge when empty state appears
            if (!show) emptyShownV1741 = false;
            if (disconnectedListSubV152 != null)
            {
                string pageName = activePage == AppPage.Smash ? "Smash Mods" : "Switch Mods";
                disconnectedListSubV152.Text = noMods ? pageName + " — install the Starter Essentials kit, or start from an unmodded Switch." : pageName + " — once connected, your installed mods will appear here automatically.";
            }
            disconnectedListOverlayV152.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            grid.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            // v1.7.87: empty overlay outranks gallery mode. While it shows, the
            // table host (overlay's parent) is visible and the gallery host is
            // collapsed, whatever the persisted gallery preference; otherwise
            // hosts follow gallery mode. On leaving the empty state in gallery
            // mode, rebuild panels so no stale "No mods to show." remains.
            if (tableHostV1780 != null) tableHostV1780.Visibility = (show || !galleryModeV1780) ? Visibility.Visible : Visibility.Collapsed;
            if (galleryHostWrapV17134 != null) galleryHostWrapV17134.Visibility = (!show && galleryModeV1780) ? Visibility.Visible : Visibility.Collapsed;
            else if (galleryHostV1780 != null) galleryHostV1780.Visibility = (!show && galleryModeV1780) ? Visibility.Visible : Visibility.Collapsed;
            // v1.7.89: refresh whenever gallery is the visible host, not only
            // on the overlay->hidden transition. At launch with persisted
            // gallery, ExitDisconnected fires while rows are still 0 (that
            // consumed the transition and painted "Loading mods..."), then
            // scan rows land via SyncLiveView/RefreshRowFilterIfActive --
            // neither rebuilt the gallery, so it stayed empty forever even
            // though the table had every mod.
            if (!show && galleryModeV1780) RefreshGalleryV1780();
            if (show)
            {
                // v1.7.46: connected-but-no-mods empty state is separate from disconnected state.
                // Connected: giant Install Starter Essentials Kit + Start from Unmodded only.
                // Disconnected: Get Started / How to Connect / RCM panel only.
                if (emptyStartBtnV155 != null) { emptyStartBtnV155.Visibility = Visibility.Visible; emptyStartBtnV155.IsEnabled = true; }
                if (emptyHowToBtnV155 != null) { emptyHowToBtnV155.Visibility = noMods ? Visibility.Collapsed : Visibility.Visible; emptyHowToBtnV155.IsEnabled = !noMods; }
                if (emptyStarterBtnV1741 != null) { emptyStarterBtnV1741.Visibility = noMods ? Visibility.Visible : Visibility.Collapsed; emptyStarterBtnV1741.IsEnabled = noMods; }
                if (emptyRcmPanelV157 != null) emptyRcmPanelV157.Visibility = noMods ? Visibility.Collapsed : Visibility.Visible;
            }
            if (show && EmulatorModeV200.On) ApplyEmulatorEmptyStateV200();   // v2.0.0
            UpdateEmptyRcmPollingV157();   // v1.5.7: poll RCM only while the empty state is shown
            UpdateOfflineDisabledControlsV1510();   // v1.5.10
            if (compactToggle != null) compactToggle.Visibility = isSwitchDisconnectedV152 ? Visibility.Collapsed : Visibility.Visible;
            if (galleryToggleV1780 != null) galleryToggleV1780.Visibility = isSwitchDisconnectedV152 ? Visibility.Collapsed : Visibility.Visible;   // v1.7.87
            UpdateOverlayPromptV1511();   // v1.5.11   // v1.5.10: hide Compact while not connected
        }
    }
}
