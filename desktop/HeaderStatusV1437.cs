// v1.4.37: long status / last-action messages next to "Offline Push" (e.g. "Created ARCropolis workspace ...") never widen the
// left header column, so the middle info WrapPanel never wraps onto extra lines and the top header never grows downward.
// The status text is capped to the space left inside the title row's width, ellipsized (NoWrap + CharacterEllipsis), and the
// full message is available as its tooltip.
using System;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        Border headerBorderV1437;
        FrameworkElement headerTitleRowV1437, headerPushRowV1437;
        public TextBlock BusyStatusRowForTestV151 { get { return busyText; } }
        public FrameworkElement HeaderPushRowForTestV151 { get { return headerPushRowV1437; } }
        public Button PushInsteadButtonForTestV151 { get { return pushInsteadBtn; } }
        public Border HeaderBorderForTestV1437 { get { return headerBorderV1437; } }
        public TextBlock BusyTextForTestV1437 { get { return busyText; } }

        internal void CapHeaderStatusWidthV1437()
        {
            try
            {
                if (busyText == null || headerTitleRowV1437 == null || headerPushRowV1437 == null) return;
                var busyHostV166 = HeaderTextHostV166(busyText);   // v1.6.6: marquee viewport sits where busyText used to be
                double titleW = headerTitleRowV1437.ActualWidth;
                if (titleW <= 0) return;
                // v1.5.1: the status text is on its own line below the big button, so it may use the whole left column width.
                if (busyHostV166.Parent is StackPanel && ReferenceEquals(busyHostV166.Parent, headerTitleRowV1437.Parent))
                {
                    double full = Math.Floor(titleW - busyHostV166.Margin.Left - busyHostV166.Margin.Right - 12);
                    if (EmulatorModeV200.On && emuHeaderStackV200 != null && emuHeaderStackV200.ActualWidth > 0) full = Math.Min(full, Math.Floor(headerPushRowV1437.ActualWidth - emuHeaderStackV200.ActualWidth - 16));   // v2.0.0
                    else if (sdOptionsBtnV1742 != null && sdOptionsBtnV1742.ActualWidth > 0)   // v1.7.52: busy line shares options row; stop before the button
                        full = Math.Min(full, Math.Floor(headerPushRowV1437.ActualWidth - sdOptionsBtnV1742.ActualWidth - 24));
                    if (full < 24) full = 24;
                    SetBusyViewportLimitV167(full);   // v1.6.7: limit the viewport, not busyText itself
                    SyncHeaderStatusTipV1437();
                    return;
                }
                // v1.5.6: the status text now shares the bottom header row with the connection label; use that row's free width.
                if (connRowV156 != null && ReferenceEquals(busyHostV166.Parent, connRowV156))
                {
                    double rowW = connRowV156.ActualWidth;
                    foreach (UIElement c in connRowV156.Children)
                    {
                        var fe = c as FrameworkElement;
                        if (fe == null || ReferenceEquals(fe, busyHostV166) || fe.Visibility == Visibility.Collapsed) continue;
                        rowW -= fe.ActualWidth + fe.Margin.Left + fe.Margin.Right;
                    }
                    double a2 = Math.Floor(rowW - busyHostV166.Margin.Left - busyHostV166.Margin.Right - 8);
                    if (a2 < 24) a2 = 24;
                    SetBusyViewportLimitV167(a2);   // v1.6.7
                    SyncHeaderStatusTipV1437();
                    return;
                }
                var row = headerPushRowV1437 as Panel;
                if (row == null) return;
                double used = 0;
                foreach (UIElement c in row.Children)
                {
                    if (ReferenceEquals(c, busyHostV166)) continue;
                    var fe = c as FrameworkElement;
                    if (fe == null || fe.Visibility == Visibility.Collapsed) continue;
                    used += fe.ActualWidth + fe.Margin.Left + fe.Margin.Right;
                }
                double avail = Math.Floor(titleW - used - busyHostV166.Margin.Left - busyHostV166.Margin.Right);
                if (avail < 24) avail = 24;
                SetBusyViewportLimitV167(avail);   // v1.6.7
                SyncHeaderStatusTipV1437();
            }
            catch { }
        }

        // v2.1.0: header status for the USB Bridge and MTP transports (Hardware Mode only).
        // smash: 1 running, 0 not running, -1 unknown, -2 use the last known USB Bridge state.
        internal void ApplyUsbHeaderV210(ConnKindV1438 st, int smash)
        {
            if (EmulatorModeV200.On || linkText == null || !UsbConnectionsV210.IsUsbState(st)) return;
            linkText.Text = "● " + UsbConnectionsV210.Label(st);
            linkText.ToolTip = st == ConnKindV1438.UsbBridge ? linkText.Text + "\n" + WinUsbBridgeV210.DriverHint : linkText.Text;
            linkText.Foreground = Green;
            linkOnline = false;
            if (connectBanner != null) connectBanner.Visibility = Visibility.Collapsed;
            if (st == ConnKindV1438.UsbBridge)
            {
                if (smash == -2)
                {
                    var u = UsbConnectionsV210.CurrentUsb;
                    var info = u != null ? u.Client.LastInfo : null;
                    smash = info == null ? -1 : (info.SmashRunning ? 1 : 0);
                }
                ApplyUsbHeartbeatV210(smash);
                try
                {
                    var choices = ArcPresetReader.LastChoices;
                    if (choices != null && choices.Count > 0 && UserNamesV202.CountV202 > 0)
                    {
                        UserNamesV202.ApplyV202(choices);
                        foreach (var c in choices) if (c != null && c.FromCacheV1422) c.CachedLabelV1422 = c.Label;
                        RefreshArcProfileChoicesV1420();
                    }
                }
                catch { }
            }
            else if (hbText != null)
            {
                hbText.Text = "Smash heartbeat: safe"; hbText.ToolTip = "MTP is open in Sphaira or DBI"; hbText.Foreground = Green;
                UpdateSmashBallFlamesV180();
            }
        }

        internal void ApplyUsbHeartbeatV210(int smash)
        {
            if (EmulatorModeV200.On || hbText == null) return;
            if (smash == 1) { hbText.Text = "Smash heartbeat: Smash running (USB Bridge)"; hbText.ToolTip = "Smash is running — plugin push paused"; hbText.Foreground = Red; }
            else if (smash == 0) { hbText.Text = "Smash heartbeat: safe"; hbText.ToolTip = "Home Menu — safe to push (USB Bridge)"; hbText.Foreground = Green; }
            else { hbText.Text = "Smash heartbeat: unknown"; hbText.ToolTip = "Smash heartbeat unavailable"; hbText.Foreground = Amber; }
            UpdateSmashBallFlamesV180();
        }

        internal void SyncHeaderStatusTipV1437()
        {
            if (busyText == null) return;
            string t = busyText.Text ?? "";
            object tip = string.IsNullOrEmpty(t) ? null : (object)t;
            if (!Equals(busyText.ToolTip, tip)) busyText.ToolTip = tip;
            RefreshHeaderMarqueeV166();
        }
    }
}
