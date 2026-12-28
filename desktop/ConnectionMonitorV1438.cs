// v1.4.38: live background Switch connection / offline monitor.
// The header connection label ("● Connected at ...", "● SD card connected (...)", "● Not connected — ...") used to change only
// when a scan, ping or script run finished, so after undocking / unplugging the Switch it could keep saying "Connected" for a long
// time. A lightweight DispatcherTimer now re-checks the connection every 7 s (plus right away when the window is activated if the
// last check is more than 3 s old). The probe itself runs on a thread-pool thread with a single-flight guard, is skipped while any
// scan / update / install / toggle / push / ping is running, and never runs live during self-tests (the self-test drives the state
// machine through an injectable probe).
//   * SD card: the SD root the last scan used must still exist and still look like a Switch SD card. If it is gone the label flips
//     to Offline immediately (or to Wi-Fi FTP when the Switch answers there).
//   * Wi-Fi FTP: a fast TCP connect (900 ms timeout) to the last known Switch IP / port, closed right away (no FTP login, so ftpsrv
//     session limits are never touched). Two consecutive failed probes are required to flip Connected -> Offline (no flicker on a
//     brief Wi-Fi hiccup; an undocked Switch shows Offline within ~15 s). The first successful probe flips Offline -> Connected.
using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public enum ConnKindV1438 { Unknown, Sd, Ftp, Offline, UsbBridge, Mtp }   // v2.1.0: USB Bridge + MTP

    public sealed class ConnProbeResultV1438
    {
        public bool SdPresent;
        public string SdRoot = "";
        public bool FtpTargetKnown;
        public bool FtpReachable;
        public string FtpEndpoint = "";
        public bool FtpProbed;
        public bool UsbBridgePresent;   // v2.1.0
        public bool MtpPresent;         // v2.1.0
        public int UsbSmashState = -1;  // v2.1.0: 1 running, 0 not, -1 unknown
    }

    // Pure, deterministic state machine (no UI, no I/O) so the self-test can drive it with an injected probe.
    public sealed class ConnMonitorCoreV1438
    {
        public const int FtpFailuresToOffline = 2;
        public ConnKindV1438 State = ConnKindV1438.Unknown;
        public int ConsecutiveFtpFailures;
        public string SdRoot = "";
        public string FtpEndpoint = "";
        public int ProbesRun, ProbesSkippedBusy;
        public Func<ConnKindV1438, ConnProbeResultV1438> Probe;

        public void NoteSd(string root) { State = ConnKindV1438.Sd; SdRoot = root ?? ""; ConsecutiveFtpFailures = 0; }
        public void NoteFtp(string endpoint) { State = ConnKindV1438.Ftp; if (!string.IsNullOrEmpty(endpoint)) FtpEndpoint = endpoint; ConsecutiveFtpFailures = 0; }
        public void NoteUsbV210(string kind) { State = UsbConnectionsV210.StateFor(kind); ConsecutiveFtpFailures = 0; }   // v2.1.0
        public void NoteOffline() { State = ConnKindV1438.Offline; ConsecutiveFtpFailures = 0; }

        // Runs one probe (unless busy) and applies its result. Returns true when the connection state changed.
        public bool Step(bool busy)
        {
            if (busy) { ProbesSkippedBusy++; return false; }
            if (Probe == null) return false;
            ConnProbeResultV1438 r;
            try { r = Probe(State); } catch { r = null; }
            ProbesRun++;
            if (r == null) return false;
            return Apply(r);
        }

        public bool Apply(ConnProbeResultV1438 r)
        {
            var before = State;
            if (!string.IsNullOrEmpty(r.FtpEndpoint)) FtpEndpoint = r.FtpEndpoint;
            // v2.1.0: SD Card > USB Bridge > MTP > Wi-Fi FTP.
            if (r.UsbBridgePresent || r.MtpPresent || UsbConnectionsV210.IsUsbState(State))
            {
                bool ftpUp = r.FtpTargetKnown && r.FtpReachable;
                string pick = UsbConnectionsV210.Choose(r.SdPresent, r.UsbBridgePresent, r.MtpPresent, ftpUp);
                State = UsbConnectionsV210.StateFor(pick);
                if (State == ConnKindV1438.Sd && !string.IsNullOrEmpty(r.SdRoot)) SdRoot = r.SdRoot;
                ConsecutiveFtpFailures = 0;
                return State != before;
            }
            switch (State)
            {
                case ConnKindV1438.Sd:
                    if (r.SdPresent) { if (!string.IsNullOrEmpty(r.SdRoot)) SdRoot = r.SdRoot; ConsecutiveFtpFailures = 0; break; }
                    // SD card removed / unplugged: immediate.
                    if (r.FtpTargetKnown && r.FtpReachable) { State = ConnKindV1438.Ftp; ConsecutiveFtpFailures = 0; }
                    else State = ConnKindV1438.Offline;
                    break;
                case ConnKindV1438.Ftp:
                    if (!r.FtpTargetKnown) break;   // nothing to probe -> leave the label alone
                    if (r.FtpReachable) { ConsecutiveFtpFailures = 0; break; }
                    ConsecutiveFtpFailures++;
                    if (ConsecutiveFtpFailures >= FtpFailuresToOffline)
                    {
                        ConsecutiveFtpFailures = 0;
                        if (r.SdPresent) { State = ConnKindV1438.Sd; SdRoot = r.SdRoot ?? ""; }
                        else State = ConnKindV1438.Offline;
                    }
                    break;
                default:   // Unknown / Offline
                    if (r.SdPresent) { State = ConnKindV1438.Sd; SdRoot = r.SdRoot ?? ""; ConsecutiveFtpFailures = 0; }
                    else if (r.FtpTargetKnown && r.FtpReachable) { State = ConnKindV1438.Ftp; ConsecutiveFtpFailures = 0; }
                    else if (State == ConnKindV1438.Unknown && (r.FtpTargetKnown || r.FtpProbed)) State = ConnKindV1438.Offline;
                    break;
            }
            return State != before;
        }
    }

    public partial class MainWindow
    {
        internal const int ConnMonitorIntervalMsV1438 = 7000;
        internal const int ConnMonitorActivateAfterMsV1438 = 3000;
        internal const int ConnMonitorFtpTimeoutMsV1438 = 900;

        readonly ConnMonitorCoreV1438 connCoreV1438 = new ConnMonitorCoreV1438();
        DispatcherTimer connTimerV1438;
        int connProbeFlightV1438;                 // single-flight guard (Interlocked)
        bool connMonitorStoppedV1438;
        bool usbDriverHintShownV210;
        DateTime connLastCheckUtcV1438 = DateTime.MinValue;
        string connSdRootV1438 = "";              // SD root the last SD scan used
        string connSdDescV1438 = "";
        public int ConnMonitorUiUpdatesV1438 { get; private set; }
        public ConnMonitorCoreV1438 ConnCoreForTestV1438 { get { return connCoreV1438; } }
        public bool ConnMonitorTimerRunningForTestV1438 { get { return connTimerV1438 != null && connTimerV1438.IsEnabled; } }
        public TextBlock LinkTextForTestV1438 { get { return linkText; } }
        public bool LinkOnlineForTestV1438 { get { return linkOnline; } }
        public string BusyTextValueForTestV1438 { get { return busyText != null ? busyText.Text : null; } }

        // Self-test hook: runs one monitor step synchronously with the injected probe (core.Probe); updates the header label on change.
        public bool ConnMonitorStepForTestV1438(bool forceBusy)
        {
            bool changed = connCoreV1438.Step(forceBusy || ConnMonitorBusyV1438());
            if (changed) ApplyConnMonitorUiV1438(null);
            return changed;
        }
        public void ApplyConnMonitorUiForTestV1438() { ApplyConnMonitorUiV1438(null); }
        public void SetBusyForTestV1438(bool on) { SetBusy(on, on ? "Self-test operation" : null); }

        // Called once from the constructor.
        internal void InitConnMonitorV1438()
        {
            Closed += (s, e) => StopConnMonitorV1438();
            // Never start live probing in self-tests / test windows.
            if (isTestMode || Program.SelfTestRunV1422) return;
            connTimerV1438 = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ConnMonitorIntervalMsV1438) };
            connTimerV1438.Tick += (s, e) => RequestConnCheckV1438(false);
            Activated += (s, e) =>
            {
                if ((DateTime.UtcNow - connLastCheckUtcV1438).TotalMilliseconds > ConnMonitorActivateAfterMsV1438) RequestConnCheckV1438(false);
            };
            connTimerV1438.Start();
        }

        internal void StopConnMonitorV1438()
        {
            connMonitorStoppedV1438 = true;
            try { if (connTimerV1438 != null) connTimerV1438.Stop(); } catch { }
        }

        bool ConnMonitorBusyV1438()
        {
            return busy || scanLoading || externalWriteV1435;
        }

        // ---- hooks from the existing scan / ping paths (UI thread) ----
        internal void NoteConnSourceV1438(string kind, string sourceDescription, string ftpEndpoint)
        {
            try
            {
                if (kind == "sd")
                {
                    string d = sourceDescription ?? "";
                    connSdDescV1438 = d;
                    connSdRootV1438 = d.StartsWith("SD card drive ", StringComparison.Ordinal) ? d.Substring(14).Trim() : "";
                    connCoreV1438.NoteSd(connSdRootV1438);
                }
                else if (kind == "ftp")
                {
                    connCoreV1438.NoteFtp(ftpEndpoint);
                }
                else if (UsbConnectionsV210.IsUsbKind(kind) && !EmulatorModeV200.On)   // v2.1.0
                {
                    connCoreV1438.NoteUsbV210(kind);
                    ApplyUsbHeaderV210(connCoreV1438.State, -2);
                    ExitDisconnectedListStateV152(false);
                }
                connLastCheckUtcV1438 = DateTime.UtcNow;
                NoteConnUiStateForEjectV154();   // v1.5.4
                RefreshSdFreeIndicatorV161();    // v1.6.1: SD scan connected/changed the SD root
            }
            catch { }
        }

        internal void NoteConnFtpLinkV1438(bool online, string ipPort)
        {
            if (online) connCoreV1438.NoteFtp(ipPort); else connCoreV1438.NoteOffline();
            connLastCheckUtcV1438 = DateTime.UtcNow;
            RefreshSdFreeIndicatorV161();    // v1.6.1
        }

        internal void NoteConnOfflineV1438() { if (connCoreV1438.State != ConnKindV1438.Sd) { connCoreV1438.NoteOffline(); connLastCheckUtcV1438 = DateTime.UtcNow; RefreshSdFreeIndicatorV161(); } }   // v1.6.1

        // ---- scheduling ----
        internal int ForcedConnCheckRequestsForTestV159;
        void RequestConnCheckV1438(bool force)
        {
            if (force) ForcedConnCheckRequestsForTestV159++;   // v1.5.9: self-test hook
            if (connMonitorStoppedV1438) return;
            if (EmulatorModeV200.On) return;   // v2.0.0
            if (ConnMonitorBusyV1438()) { connCoreV1438.ProbesSkippedBusy++; return; }
            if (Interlocked.CompareExchange(ref connProbeFlightV1438, 1, 0) != 0) return;   // a probe is already running
            connLastCheckUtcV1438 = DateTime.UtcNow;
            var startState = connCoreV1438.State;
            string sdRoot = connSdRootV1438;
            string ftpEp = connCoreV1438.FtpEndpoint;
            string lastIp = lastKnownIp;
            Task.Factory.StartNew(() =>
            {
                ConnProbeResultV1438 res = null;
                try { res = ProbeConnectionV1438(startState, sdRoot, ftpEp, lastIp); } catch { res = null; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (connMonitorStoppedV1438 || res == null || EmulatorModeV200.On) return;
                            connCoreV1438.ProbesRun++;
                            // An operation started meanwhile (or the scan changed the state): drop this stale result.
                            if (ConnMonitorBusyV1438() || connCoreV1438.State != startState) return;
                            AdjustProbeForSelectedTargetV151(res);   // v1.5.1: follow the user's chosen source
                            if (connCoreV1438.Apply(res)) { SwitchScanner.ForgetCachedSource(); ApplyConnMonitorUiV1438(res); }   // v2.1.0: follow the new transport
                            else if (connCoreV1438.State == ConnKindV1438.UsbBridge) ApplyUsbHeartbeatV210(res.UsbSmashState);
                            if (UsbConnectionsV210.NeedsDriver && !usbDriverHintShownV210) { usbDriverHintShownV210 = true; AppendLog("A Switch USB Bridge was found, but Windows has no WinUSB driver for it. " + WinUsbBridgeV210.DriverHint); }
                            else if (!UsbConnectionsV210.NeedsDriver) usbDriverHintShownV210 = false;
                            CheckMultiSourceTargetsV151(true);      // v1.5.1: ask when 2+ sources are available
                        }
                        finally { Interlocked.Exchange(ref connProbeFlightV1438, 0); }
                    }));
                }
                catch { Interlocked.Exchange(ref connProbeFlightV1438, 0); }
            });
        }

        // Background thread: no UI access, no FTP login, never logs hosts / credentials.
        internal static ConnProbeResultV1438 ProbeConnectionV1438(ConnKindV1438 state, string sdRoot, string ftpEndpoint, string lastIp)
        {
            var r = new ConnProbeResultV1438();
            AppSettings s;
            try { s = AppSettings.Load(); } catch { s = new AppSettings(); }
            string mode = (s.ConnectionMode ?? "auto").ToLowerInvariant();

            // SD card
            if (mode != "ftp")
            {
                if (state == ConnKindV1438.Sd && !string.IsNullOrEmpty(sdRoot))
                {
                    if (SdRootValidV1438(sdRoot)) { r.SdPresent = true; r.SdRoot = sdRoot; }
                }
                else if (state != ConnKindV1438.Sd)
                {
                    try
                    {
                        var found = new System.Collections.Generic.List<string>();
                        if (!string.IsNullOrEmpty(s.SdDrive) && LocalSdFs.LooksLikeSwitchSd(s.SdDrive)) found.Add(s.SdDrive);
                        else found.AddRange(LocalSdFs.FindSwitchSdDrives());
                        if (found.Count > 0) { r.SdPresent = true; r.SdRoot = found[0]; }
                    }
                    catch { }
                }
                else
                {
                    // SD state without a remembered root: any Switch SD drive still present?
                    try { var f = LocalSdFs.FindSwitchSdDrives(); if (f.Count > 0) { r.SdPresent = true; r.SdRoot = f[0]; } } catch { }
                }
            }

            // v2.1.0: USB Bridge, then MTP, ahead of Wi-Fi FTP (Hardware Mode, auto connection only).
            var selV210 = SwitchTargetPickerV151.Selected;
            if (mode == "auto" && !r.SdPresent && UsbConnectionsV210.Allowed && !(selV210 != null && selV210.Kind == "ftp"))
            {
                try
                {
                    var u = UsbConnectionsV210.FindUsb();
                    if (u != null)
                    {
                        r.UsbBridgePresent = true;
                        var info = u.Client.LastInfo;
                        if (info != null) r.UsbSmashState = info.SmashRunning ? 1 : 0;
                    }
                    else if (UsbConnectionsV210.FindMtp() != null) r.MtpPresent = true;
                }
                catch { }
                if (r.UsbBridgePresent || r.MtpPresent) return r;
            }

            // Wi-Fi FTP: only when the SD card is not the (still present) source.
            bool sdIsSource = state == ConnKindV1438.Sd && r.SdPresent;
            if (!sdIsSource && mode != "sd")
            {
                string host = ""; int port = s.FtpPort > 0 ? s.FtpPort : 5000;
                if (!string.IsNullOrEmpty(ftpEndpoint))
                {
                    int c = ftpEndpoint.LastIndexOf(':');
                    host = c > 0 ? ftpEndpoint.Substring(0, c) : ftpEndpoint;   // port always comes from Settings (FtpPort)
                }
                if (host.Length == 0 && !string.IsNullOrEmpty(s.FtpHost)) host = s.FtpHost;
                if (host.Length == 0 && !string.IsNullOrEmpty(lastIp)) host = lastIp;
                if (host.Length == 0) { try { host = Heartbeat.CachedIp() ?? ""; } catch { } }
                if (host.Length > 0)
                {
                    r.FtpTargetKnown = true;
                    r.FtpEndpoint = host + ":" + port;
                    r.FtpProbed = true;
                    r.FtpReachable = TcpProbeV1438(host, port, ConnMonitorFtpTimeoutMsV1438);
                }
            }
            return r;
        }

        // v1.5.1: when the user picked a target, the monitor tracks that source instead of whichever one it finds first.
        internal static void AdjustProbeForSelectedTargetV151(ConnProbeResultV1438 res)
        {
            var sel = SwitchTargetPickerV151.Selected;
            if (sel == null || res == null) return;
            if (sel.Kind == "sd")
            {
                if (SdRootValidV1438(sel.SdRoot)) { res.SdPresent = true; res.SdRoot = sel.SdRoot; }
            }
            else if (sel.Kind == "ftp")
            {
                if (res.FtpTargetKnown && res.FtpReachable) { res.SdPresent = false; res.UsbBridgePresent = false; res.MtpPresent = false; }   // stay on Wi-Fi while the chosen Switch answers
            }
        }

        internal static bool SdRootValidV1438(string root)
        {
            try { return !string.IsNullOrEmpty(root) && Directory.Exists(root) && LocalSdFs.LooksLikeSwitchSd(root); }
            catch { return false; }
        }

        // Fast TCP connect with timeout; the socket is closed immediately (no FTP login).
        internal static bool TcpProbeV1438(string host, int port, int timeoutMs)
        {
            TcpClient c = null;
            try
            {
                c = new TcpClient();
                var ar = c.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                c.EndConnect(ar);
                return c.Connected;
            }
            catch { return false; }
            finally { try { if (c != null) c.Close(); } catch { } }
        }

        FrameworkElement linkInfoPanelV1438;
        // Caps the connection label to the width of its WrapPanel so the single-line ellipsized text never widens the header.
        internal void CapLinkTextWidthV1438()
        {
            if (linkText == null) return;
            // v1.5.6: measure against the WrapPanel that holds the connection label, NOT the label's direct parent. Since v1.5.4 the
            // label sits in a horizontal StackPanel that sizes itself to its children, so capping to that parent's width fed back
            // into itself and shrank the label on every layout pass (down to ~38px, showing only "● S…").
            if (connTopRowV1514 != null) linkInfoPanelV1438 = connTopRowV1514;   // v1.5.14: top header row spanning left + middle columns
            else if (connTopWrapV1514 != null) linkInfoPanelV1438 = connTopWrapV1514;   // v1.5.14: full-width top header row (left + middle columns)
            else if (connDetailsStackV1514 != null) linkInfoPanelV1438 = connDetailsStackV1514;   // v1.5.14: top of the right header details stack
            else if (connRowV156 != null) linkInfoPanelV1438 = connRowV156;   // v1.5.6: full-width connection row
            else if (linkInfoPanelV1438 == null || !(linkInfoPanelV1438 is WrapPanel))
            {
                DependencyObject d = linkText;
                WrapPanel wp = null;
                while (d != null && wp == null) { d = VisualTreeHelper.GetParent(d); wp = d as WrapPanel; }
                linkInfoPanelV1438 = wp ?? (linkText.Parent as FrameworkElement);
            }
            if (linkInfoPanelV1438 == null) return;
            double avail = linkInfoPanelV1438.ActualWidth;
            if (avail <= 40) return;
            var grp = (ejectGroupV154 as StackPanel) ?? (linkText.Parent as StackPanel);
            var linkVp = linkMarqueeV166 != null ? linkMarqueeV166.Viewport : null;
            if (grp != null && grp.Orientation == Orientation.Horizontal && grp != linkInfoPanelV1438)
            {
                // (do not force the row to the full width: that would push the other status items onto extra lines and grow the header)
                foreach (UIElement c in grp.Children)
                {
                    var fe = c as FrameworkElement;
                    if (fe == null || fe == linkText || fe == linkVp || fe.Visibility == Visibility.Collapsed) continue;
                    avail -= fe.ActualWidth + fe.Margin.Left + fe.Margin.Right;
                }
            }
            // v1.5.6: on narrow windows the bottom row also holds the green status text; if the connection message would not fit
            // beside it on one line, wrap the connection message earlier so the status text keeps a usable width.
            if (connRowV156 != null && busyText != null && ReferenceEquals(HeaderTextHostV166(busyText).Parent, connRowV156) && avail < 1000)
            {
                var ft = new FormattedText(linkText.Text ?? "", System.Globalization.CultureInfo.CurrentUICulture, linkText.FlowDirection,
                    new Typeface(linkText.FontFamily, linkText.FontStyle, linkText.FontWeight, linkText.FontStretch), linkText.FontSize, Brushes.White, 1.0);
                double reserve = 300;
                if (ft.WidthIncludingTrailingWhitespace > avail - reserve - 8 && avail - reserve > 200) avail = avail - reserve;
            }
            double w = avail - HeaderTextHostV166(linkText).Margin.Left - HeaderTextHostV166(linkText).Margin.Right;
            // v1.6.4: the label lives in the right-aligned connection group (horizontal StackPanel). On narrow windows the group's
            // MaxWidth can be smaller than the details width used above, so the label was arranged narrower than the width it
            // wrapped for and its right edge (ends of lines) was clipped, e.g. 1366x768 at 125% DPI. Never wrap wider than the
            // group (minus siblings such as Change Target) or the label's own arranged width.
            if (grp != null && grp != linkInfoPanelV1438)
            {
                // Only the group's MaxWidth (set from the header layout, not from its children) is used: the group's ActualWidth
                // follows the label width and would feed back into itself, shrinking the label on every layout pass.
                double gw = (!double.IsNaN(grp.MaxWidth) && !double.IsInfinity(grp.MaxWidth)) ? grp.MaxWidth : 0;
                if (gw > 0)
                {
                    foreach (UIElement c in grp.Children)
                    {
                        var fe = c as FrameworkElement;
                        if (fe == null || fe == linkText || fe == linkVp || fe.Visibility == Visibility.Collapsed) continue;
                        gw -= fe.ActualWidth + fe.Margin.Left + fe.Margin.Right;
                    }
                    gw -= HeaderTextHostV166(linkText).Margin.Left + HeaderTextHostV166(linkText).Margin.Right;
                    if (gw > 40 && gw < w) w = gw;
                }
            }
            if (w <= 40) return;
            // v1.6.7: the available width limits the marquee VIEWPORT, never linkText.MaxWidth (which clipped the scrolling text).
            SetLinkViewportLimitV167(Math.Floor(w));
        }

        // ---- UI ----
        internal void ApplyConnMonitorUiV1438(ConnProbeResultV1438 r)
        {
            RefreshSdFreeIndicatorV161();    // v1.6.1: also refresh while busy (the early return below would skip it)
            if (linkText == null || ConnMonitorBusyV1438()) return;
            if (EmulatorModeV200.On) { ApplyEmulatorLinkV200(); return; }   // v2.0.0
            var st = connCoreV1438.State;
            if (st == ConnKindV1438.Sd)
            {
                string root = !string.IsNullOrEmpty(connCoreV1438.SdRoot) ? connCoreV1438.SdRoot : (r != null ? r.SdRoot : "");
                string desc = (!string.IsNullOrEmpty(connSdDescV1438) && string.Equals(connSdRootV1438.TrimEnd('\\', '/'), (root ?? "").TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    ? connSdDescV1438 : new LocalSdFs(root ?? "").Describe();
                linkText.Text = "● " + SwitchTargetV151.Sd(root).Label + " — connected (" + desc + ")";   // v1.5.1
                linkText.Foreground = Green;
                linkOnline = false;
                if (connectBanner != null) connectBanner.Visibility = Visibility.Collapsed;
                if (!string.IsNullOrEmpty(root)) { connSdRootV1438 = root; connSdDescV1438 = desc; }
                ExitDisconnectedListStateV152(true);   // v1.5.2: hide disconnected list state & repopulate on reconnect
            }
            else if (UsbConnectionsV210.IsUsbState(st))   // v2.1.0
            {
                ApplyUsbHeaderV210(st, r != null ? r.UsbSmashState : -2);
                ExitDisconnectedListStateV152(true);
            }
            else if (st == ConnKindV1438.Ftp)
            {
                string ep = !string.IsNullOrEmpty(connCoreV1438.FtpEndpoint) ? connCoreV1438.FtpEndpoint : (r != null ? r.FtpEndpoint : "");
                SetLink(true, ep);
                ExitDisconnectedListStateV152(true);   // v1.5.2: hide disconnected list state & repopulate on reconnect
            }
            else if (st == ConnKindV1438.Offline)
            {
                SetLink(false, null);
                EnterDisconnectedListStateV152();   // v1.5.2: clear stale rows on both pages & show red disconnected state
                linkText.ToolTip = "Switch offline — last checked " + DateTime.Now.ToString("h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture) + " by the background connection monitor";
                if (hbText != null) { hbText.Text = "Smash heartbeat: unknown"; hbText.ToolTip = "Smash heartbeat unknown — Switch not reachable"; hbText.Foreground = Red; }   // v1.5.8
                UpdateSmashBallFlamesV180();
            }
            ConnMonitorUiUpdatesV1438++;
            NoteConnUiStateForEjectV154();   // v1.5.4: Eject SD button visibility + unexpected SD removal reminder
            RefreshSdFreeIndicatorV161();    // v1.6.1: live SD free-space readout on hot-plug / disconnect
        }
    }
}
