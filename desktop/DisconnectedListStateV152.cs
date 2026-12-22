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
        }

        public void ExitDisconnectedListStateV152(bool triggerRescan)
        {
            bool wasDisconnected = isSwitchDisconnectedV152;
            isSwitchDisconnectedV152 = false;
            UpdateDisconnectedListUiV152();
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
        }
    }
}
