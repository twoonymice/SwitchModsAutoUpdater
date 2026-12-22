// v1.5.2: Disconnected / null state inside the main mod list (both Switch Mods and Smash Mods pages).
// When the Switch is not connected (at startup before any connection, when a scan finds nothing reachable,
// or when ConnectionMonitorV1438 transitions to Offline), stale rows are cleared on BOTH pages and a clean
// centered red disconnected message is shown inside the table area. Reconnecting hides it automatically.
using System;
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

        public Border DisconnectedListOverlayForTestV152 { get { return disconnectedListOverlayV152; } }
        public TextBlock DisconnectedListTextForTestV152 { get { return disconnectedListTitleV152; } }
        Button emptyStartBtnV155, emptyHowToBtnV155;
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

        UIElement WrapTableWithDisconnectedOverlayV152(DataGrid dg)
        {
            var host = new Grid();
            host.Children.Add(dg);

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 680,
                Margin = new Thickness(24)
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
            var emptyBtnsV155 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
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
            stack.Children.Add(BuildEmptyRcmPanelV157());   // v1.5.7: live RCM detector + giant Inject Payload button

            disconnectedListOverlayV152 = new Border
            {
                Tag = "DisconnectedListOverlayV152",
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = stack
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

        public void ExitDisconnectedListStateV152(bool triggerRescan)
        {
            bool wasDisconnected = isSwitchDisconnectedV152;
            isSwitchDisconnectedV152 = false;
            UpdateDisconnectedListUiV152();
            ClearDisconnectedVersionBadgesV158();   // v1.5.8
            if (triggerRescan && wasDisconnected && allRows.Count == 0 && !busy && !scanLoading && !isTestMode && !Program.SelfTestRunV1422)
            {
                bool isSmash = activePage == AppPage.Smash;
                RunUniversalScan(isSmash ? "Check Smash Mods" : "Check Switch Mods", null, false);
            }
        }

        internal void UpdateDisconnectedListUiV152()
        {
            if (disconnectedListOverlayV152 == null || grid == null) return;
            bool show = isSwitchDisconnectedV152 && allRows.Count == 0 && !scanLoading;
            if (disconnectedListSubV152 != null)
            {
                string pageName = activePage == AppPage.Smash ? "Smash Mods" : "Switch Mods";
                disconnectedListSubV152.Text = pageName + " — once connected, your installed mods will appear here automatically.";
            }
            disconnectedListOverlayV152.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            grid.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            UpdateEmptyRcmPollingV157();   // v1.5.7: poll RCM only while the empty state is shown
        }
    }
}
