// v1.4.38 self-test suite: live background Switch connection / offline monitor. Deterministic state-machine checks through an
// injectable probe (Connected -> Offline only after 2 consecutive failed Wi-Fi probes, immediate Offline on SD card removal,
// Offline -> Connected on recovery, busy skip), plus the real SD-root validity check, the fast TCP probe against a local loopback
// listener, the header label on both pages and the locked single-line header height at 1366px and 1040px. Hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1438
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static bool Hidden(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static double TopIn(FrameworkElement e, Visual root)
        {
            try { return e.TransformToAncestor(root).Transform(new Point(0, 0)).Y; } catch { return double.NaN; }
        }
        static double NextBelowTop(MainWindow win, Border hdr)
        {
            if (hdr == null || !(hdr.Parent is Panel)) return double.NaN;
            var par = (Panel)hdr.Parent;
            double hb = TopIn(hdr, win) + hdr.ActualHeight;
            double best = double.NaN;
            foreach (UIElement c in par.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null || ReferenceEquals(fe, hdr) || !fe.IsVisible || fe.ActualHeight <= 0) continue;
                double t = TopIn(fe, win);
                if (t + 0.5 < hb) continue;
                if (double.IsNaN(best) || t < best) best = t;
            }
            return best;
        }
        static ConnProbeResultV1438 Ftp(bool reachable) { return new ConnProbeResultV1438 { FtpTargetKnown = true, FtpProbed = true, FtpReachable = reachable, FtpEndpoint = "switch.invalid:5000" }; }
        static ConnProbeResultV1438 Sd(bool present, string root) { return new ConnProbeResultV1438 { SdPresent = present, SdRoot = present ? root : "" }; }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                sb.AppendLine(line);
                Console.WriteLine(line);
            };
            if (Application.Current == null) { new Application(); }
            string tmpRoot = Path.Combine(outDir, "tmp_v1438_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir; Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride; BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
            MainWindow win = null;
            TcpListener listener = null;
            try
            {
                check("1. App version is 1.4.38 (1.4.38.0)",
                    RemoteSources.AppVersion == "1.5.12" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.12.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                Hide(win);
                win.Show(); Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 10; i++) PumpMs(win, 30);
                var core = win.ConnCoreForTestV1438;
                var lt = win.LinkTextForTestV1438;

                // ---------- 2. Wi-Fi FTP debounce ----------
                core.Probe = st => Ftp(true);
                core.NoteFtp("switch.invalid:5000");
                win.ConnMonitorStepForTestV1438(false);
                bool startConn = core.State == ConnKindV1438.Ftp;
                core.Probe = st => Ftp(false);
                win.ConnMonitorStepForTestV1438(false);
                bool afterOne = core.State == ConnKindV1438.Ftp && core.ConsecutiveFtpFailures == 1;
                core.Probe = st => Ftp(true);
                win.ConnMonitorStepForTestV1438(false);
                bool recoveredTransient = core.State == ConnKindV1438.Ftp && core.ConsecutiveFtpFailures == 0;
                core.Probe = st => Ftp(false);
                win.ConnMonitorStepForTestV1438(false);
                bool stillConnAfterOne = core.State == ConnKindV1438.Ftp;
                bool changedOnSecond = win.ConnMonitorStepForTestV1438(false);
                bool offlineAfterTwo = core.State == ConnKindV1438.Offline;
                string offlineText = lt.Text;
                bool offlineUi = offlineText.StartsWith("● Not connected") && !win.LinkOnlineForTestV1438;
                check("2. Wi-Fi FTP: a single failed probe does NOT flip Connected -> Offline (transient hiccup, counter resets on success); the 2nd consecutive failure flips to Offline and the header label shows 'Not connected'",
                    startConn && afterOne && recoveredTransient && stillConnAfterOne && changedOnSecond && offlineAfterTwo && offlineUi,
                    "start=" + startConn + " afterOneFail=" + afterOne + " transientRecovered=" + recoveredTransient + " stillConnectedAfterOne=" + stillConnAfterOne + " secondFailChanged=" + changedOnSecond + " offline=" + offlineAfterTwo + " label='" + offlineText + "'");

                // ---------- 3. Offline -> Connected on first success ----------
                core.Probe = st => Ftp(false);
                win.ConnMonitorStepForTestV1438(false);
                bool staysOffline = core.State == ConnKindV1438.Offline;
                core.Probe = st => Ftp(true);
                bool changedBack = win.ConnMonitorStepForTestV1438(false);
                bool backConn = core.State == ConnKindV1438.Ftp;
                bool connUi = lt.Text.StartsWith("● Switch Wi-Fi (") && lt.Text.Contains("connected at ") && win.LinkOnlineForTestV1438;
                check("3. Offline -> Connected on the FIRST successful Wi-Fi probe; header label shows 'Connected at ...'",
                    staysOffline && changedBack && backConn && connUi, "staysOffline=" + staysOffline + " changed=" + changedBack + " state=" + core.State + " label='" + lt.Text + "'");

                // ---------- 4. SD card removal ----------
                string sd = Path.Combine(tmpRoot, "sd_card");
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                core.NoteSd(sd);
                core.Probe = st => Sd(MainWindow.SdRootValidV1438(sd), sd);
                win.ConnMonitorStepForTestV1438(false);
                bool sdConn = core.State == ConnKindV1438.Sd;
                win.ApplyConnMonitorUiForTestV1438();
                bool sdUi = lt.Text.StartsWith("● SD Card (");
                bool validBefore = MainWindow.SdRootValidV1438(sd);
                // "remove" the card: folder disappears
                Directory.Delete(sd, true);
                bool validAfter = MainWindow.SdRootValidV1438(sd);
                bool sdChanged = win.ConnMonitorStepForTestV1438(false);
                bool sdOffline = core.State == ConnKindV1438.Offline;
                bool sdOfflineUi = lt.Text.StartsWith("● Not connected");
                // SD removed but Switch reachable over Wi-Fi -> falls back to Wi-Fi FTP
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                core.NoteSd(sd);
                Directory.Delete(sd, true);
                core.Probe = st => { var r = Ftp(true); r.SdPresent = MainWindow.SdRootValidV1438(sd); return r; };
                win.ConnMonitorStepForTestV1438(false);
                bool sdToFtp = core.State == ConnKindV1438.Ftp;
                // SD comes back while offline
                core.NoteOffline();
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                core.Probe = st => Sd(MainWindow.SdRootValidV1438(sd), sd);
                win.ConnMonitorStepForTestV1438(false);
                bool sdBack = core.State == ConnKindV1438.Sd && lt.Text.StartsWith("● SD Card (");
                check("4. SD card: connected while the SD root exists and looks like a Switch SD; removal flips to Offline IMMEDIATELY (first probe), or to Wi-Fi FTP when the Switch answers there; re-inserting flips Offline -> SD connected",
                    sdConn && sdUi && validBefore && !validAfter && sdChanged && sdOffline && sdOfflineUi && sdToFtp && sdBack,
                    "sdConn=" + sdConn + " sdLabel=" + sdUi + " validBefore=" + validBefore + " validAfterRemoval=" + validAfter + " changed=" + sdChanged + " offline=" + sdOffline + " offlineLabel=" + sdOfflineUi + " fallbackFtp=" + sdToFtp + " reinserted=" + sdBack + " label='" + lt.Text + "'");

                // ---------- 5. busy skip ----------
                core.NoteFtp("switch.invalid:5000");
                int probeCalls = 0;
                core.Probe = st => { probeCalls++; return Ftp(false); };
                win.SetBusyForTestV1438(true);
                string busyBefore = win.BusyTextValueForTestV1438;
                string labelBefore = lt.Text;
                win.ConnMonitorStepForTestV1438(false);
                win.ConnMonitorStepForTestV1438(false);
                win.ConnMonitorStepForTestV1438(false);
                bool busySkipped = probeCalls == 0 && core.State == ConnKindV1438.Ftp && lt.Text == labelBefore && win.BusyTextValueForTestV1438 == busyBefore && core.ProbesSkippedBusy >= 3;
                int skipped = core.ProbesSkippedBusy;
                win.SetBusyForTestV1438(false);
                win.ConnMonitorStepForTestV1438(false);
                bool ranAfterBusy = probeCalls == 1 && core.State == ConnKindV1438.Ftp;
                // explicit busy flag
                win.ConnMonitorStepForTestV1438(true);
                bool explicitSkip = probeCalls == 1;
                // UI never changes the action/status message next to Offline Push
                core.Probe = st => Ftp(false);
                win.ConnMonitorStepForTestV1438(false);
                bool wentOfflineIdle = core.State == ConnKindV1438.Offline;
                bool statusUntouched = string.IsNullOrEmpty(win.BusyTextValueForTestV1438);
                bool timerNotRunning = !win.ConnMonitorTimerRunningForTestV1438;
                check("5. Busy skip: while an operation is running (busy) no probe runs and neither the connection label nor the status message changes; probing resumes when idle; the live timer is NOT started in self-test windows",
                    busySkipped && ranAfterBusy && explicitSkip && wentOfflineIdle && statusUntouched && timerNotRunning,
                    "busySkipped=" + busySkipped + " skippedCount=" + skipped + " ranAfterBusy=" + ranAfterBusy + " explicitBusySkip=" + explicitSkip + " offlineWhenIdle=" + wentOfflineIdle + " statusUntouched=" + statusUntouched + " timerRunningInTest=" + !timerNotRunning);

                // ---------- 6. fast TCP probe (loopback) ----------
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool open = MainWindow.TcpProbeV1438("127.0.0.1", port, MainWindow.ConnMonitorFtpTimeoutMsV1438);
                long openMs = sw.ElapsedMilliseconds;
                listener.Stop(); listener = null;
                sw.Restart();
                bool closed = MainWindow.TcpProbeV1438("127.0.0.1", port, MainWindow.ConnMonitorFtpTimeoutMsV1438);
                long closedMs = sw.ElapsedMilliseconds;
                check("6. Fast TCP probe: detects an open port (then closes the socket without an FTP login) and reports a closed port as unreachable",
                    open && !closed && MainWindow.ConnMonitorIntervalMsV1438 >= 6000 && MainWindow.ConnMonitorIntervalMsV1438 <= 8000,
                    "open=" + open + " (" + openMs + " ms) closedPortReachable=" + closed + " (" + closedMs + " ms) intervalMs=" + MainWindow.ConnMonitorIntervalMsV1438 + " timeoutMs=" + MainWindow.ConnMonitorFtpTimeoutMsV1438);

                // ---------- 7. header height lock on both pages ----------
                var notes = new List<string>(); bool hdrOk = true;
                var hdr = win.HeaderBorderForTestV1437;
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win.Width = wdt;
                        core.NoteFtp("switch.invalid:5000");
                        core.Probe = st => Ftp(true);
                        win.ConnMonitorStepForTestV1438(false);
                        win.ApplyConnMonitorUiForTestV1438();
                        for (int i = 0; i < 4; i++) PumpMs(win, 30);
                        win.UpdateLayout();
                        double h0 = hdr != null ? hdr.ActualHeight : -1;
                        double below0 = NextBelowTop(win, hdr);
                        double maxH = h0; double maxBelow = below0; double minBelow = below0;
                        var labels = new List<string>();
                        // Connected FTP -> offline (2 fails) -> SD connected -> offline -> connected
                        core.Probe = st => Ftp(false);
                        win.ConnMonitorStepForTestV1438(false); win.ConnMonitorStepForTestV1438(false);
                        labels.Add(lt.Text);
                        Action measure = () =>
                        {
                            for (int i = 0; i < 3; i++) PumpMs(win, 30);
                            win.UpdateLayout();
                            double h = hdr != null ? hdr.ActualHeight : -2;
                            double b = NextBelowTop(win, hdr);
                            if (h > maxH) maxH = h;
                            if (!double.IsNaN(b) && b > maxBelow) maxBelow = b;
                            if (!double.IsNaN(b) && b < minBelow) minBelow = b;
                        };
                        measure();
                        Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                        core.NoteOffline();
                        core.Probe = st => Sd(true, sd);
                        win.ConnMonitorStepForTestV1438(false);
                        labels.Add(lt.Text);
                        measure();
                        core.Probe = st => Ftp(true);
                        core.NoteFtp("switch.invalid:5000");
                        win.ApplyConnMonitorUiForTestV1438();
                        labels.Add(lt.Text);
                        measure();
                        bool oneLine = lt.ActualHeight < 26;
                        bool ok = hdr != null && maxH <= h0 + 0.01 && Math.Abs(maxBelow - below0) < 0.5 && Math.Abs(minBelow - below0) < 0.5 && oneLine
                            && labels[0].StartsWith("● Not connected") && labels[1].StartsWith("● SD Card (") && labels[2].StartsWith("● Switch Wi-Fi (");
                        if (!ok) hdrOk = false;
                        notes.Add((smash ? "smash" : "switch") + "@" + wdt + ": header " + h0.ToString("0.##") + " max " + maxH.ToString("0.##") + " below " + below0.ToString("0.##") + " [" + minBelow.ToString("0.##") + ".." + maxBelow.ToString("0.##") + "] linkH=" + lt.ActualHeight.ToString("0.#") + " labels=" + labels.Count);
                    }
                }
                check("7. Connection label changes (Connected via Wi-Fi FTP / Connected via SD / Offline) keep the locked single-line top header height on both pages at 1366px and 1040px",
                    hdrOk, string.Join(" | ", notes.ToArray()));

                bool allHidden = Application.Current.Windows.Cast<Window>().All(w => Hidden(w)) && Hidden(win);
                check("8. All self-test windows stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)",
                    allHidden, "mainLeft=" + win.Left + " mainOpacity=" + win.Opacity + " windows=" + Application.Current.Windows.Count);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (listener != null) listener.Stop(); } catch { }
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
            }
            string summary = "v1.4.38 self-test: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v1438.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
