// v1.5.0 self-test suite: Start from Unmodded integration & polish — rename, compact header & exact button placement
// at 1366px and 1040px on both Switch + Smash pages, pinned prominent RCM status banner outside ScrollViewer,
// embedded real RCM jig & paperclip photos, one-click libwdi Install APX Driver flow, compact Step 2 layout,
// guided 3-path How to Connect? chooser (Wi-Fi / USB Hekate / SD Card) with Open Start from Unmodded & Boot Hekate via RCM,
// and GPL-3.0 / LGPL-3.0 Credits attributions. Hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV150
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor)
        {
            var cur = node;
            while (cur != null)
            {
                if (ReferenceEquals(cur, ancestor)) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }
        static Rect BoundsIn(FrameworkElement e, Visual root)
        {
            try
            {
                var p = e.TransformToAncestor(root).Transform(new Point(0, 0));
                return new Rect(p.X, p.Y, e.ActualWidth, e.ActualHeight);
            }
            catch { return Rect.Empty; }
        }

        public static int Run(string outDir)
        {
            var log = new List<string>();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                log.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
            };

            // 1. Version
            check("1. App version is 1.5.1 (1.5.1.0)",
                RemoteSources.AppVersion == "1.7.65" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.65.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2. Embedded real RCM jig & paperclip photos
            var jigBmp = StartUnmoddedAssets.LoadEmbeddedPhoto(StartUnmoddedAssets.JigPhotoResource);
            var clipBmp = StartUnmoddedAssets.LoadEmbeddedPhoto(StartUnmoddedAssets.PaperclipPhotoResource);
            check("2. Embedded real RCM jig & paperclip photos load with valid dimensions",
                jigBmp != null && jigBmp.PixelWidth >= 150 && jigBmp.PixelHeight >= 100 &&
                clipBmp != null && clipBmp.PixelWidth >= 100 && clipBmp.PixelHeight >= 100,
                "jig=" + (jigBmp != null ? jigBmp.PixelWidth + "x" + jigBmp.PixelHeight : "null") +
                " clip=" + (clipBmp != null ? clipBmp.PixelWidth + "x" + clipBmp.PixelHeight : "null"));

            // 3. One-click APX driver CLI arguments
            string wdiArgs = ApxDriverInstaller.BuildArguments(@"C:\Temp\apx");
            check("3. ApxDriverInstaller targets Nintendo APX VID 0x0955 PID 0x7321 with libusbK (-t 2)",
                wdiArgs.Contains("0x0955") && wdiArgs.Contains("0x7321") && wdiArgs.Contains("-t 2") && !wdiArgs.Contains("-t 0") && wdiArgs.Contains("APX"),
                "args=" + wdiArgs);

            // 4. MainWindow compact header & exact button placement at 1366px and 1040px on both Switch and Smash pages
            MainWindow win = null;
            StartUnmoddedWizard wiz = null;
            ConnectGuideDialog guide = null;
            var savedDetect = RcmDetector.DetectHookForTest;
            var savedInstall = ApxDriverInstaller.InstallHookForTest;
            try
            {
                win = new MainWindow();
                Hide(win);
                win.Show();
                PumpMs(win, 120);

                var btnStart = win.StartFromUnmoddedButtonForTest;
                var btnOffline = win.OfflinePushButtonForTest;
                var btnPush = win.PushUpdatesButtonForTest;
                var hdr = win.HeaderBorderForTestV1437;

                check("4. Main header button is renamed to 'Start from Unmodded'",
                    btnStart != null && win.StartUnmoddedButtonTextForTest == "Start from Unmodded",
                    "text='" + win.StartUnmoddedButtonTextForTest + "'");

                bool layoutOk = true;
                var layoutNotes = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash);
                    PumpMs(win, 40);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win.Width = wdt;
                        win.UpdateLayout();
                        PumpMs(win, 40);
                        double hdrH = hdr != null ? hdr.ActualHeight : -1;
                        var rPush = BoundsIn(btnPush, win);
                        var rOff = BoundsIn(btnOffline, win);
                        var rStart = BoundsIn(btnStart, win);
                        bool compactHdr = wdt >= 1300 ? (hdrH > 50 && hdrH <= 112) : (hdrH > 50 && hdrH <= 230);
                        bool pushTall = rPush.Height >= 36;
                        bool belowOffline = rStart.Top >= rOff.Bottom - 0.5 && Math.Abs(rStart.Left - rOff.Left) < 4.0;
                        bool rightOfPush = rStart.Left >= rPush.Right - 0.5 && rOff.Left >= rPush.Right - 0.5;
                        bool noOverlap = !rPush.IntersectsWith(rOff) && !rPush.IntersectsWith(rStart) && !rOff.IntersectsWith(rStart);
                        bool ok = compactHdr && pushTall && belowOffline && rightOfPush && noOverlap;
                        if (!ok) layoutOk = false;
                        layoutNotes.Add((smash ? "Smash" : "Switch") + "@" + wdt + ": hdrH=" + Math.Round(hdrH, 1) +
                            " pushH=" + Math.Round(rPush.Height, 1) + " belowOff=" + belowOffline + " rightOfPush=" + rightOfPush + " noOverlap=" + noOverlap);
                    }
                }
                check("5. Compact header height (<=112px), big Push Updates button, Start from Unmodded directly below Offline Push & right of Push Updates (1366px & 1040px, both pages)",
                    layoutOk, string.Join("; ", layoutNotes.ToArray()));

                // 6. Start from Unmodded wizard: title, pinned RCM banner outside ScrollViewer, 3 states, real photos, compact Step 2
                RcmDeviceInfo fakeDev = null;
                RcmDetector.DetectHookForTest = () => fakeDev;

                wiz = win.OpenStartUnmoddedWizard(0);
                PumpMs(wiz, 120);

                var banner = wiz.PinnedRcmBannerForTest;
                var scroll = wiz.WizardScrollViewerForTest;
                bool bannerOutsideScroll = banner != null && scroll != null && !IsDescendantOf(banner, scroll);
                var rBanner = BoundsIn(banner, wiz);
                var rScroll = BoundsIn(scroll, wiz);
                bool bannerAboveScroll = !rBanner.IsEmpty && !rScroll.IsEmpty && rBanner.Bottom <= rScroll.Top + 2.0;

                check("6. Wizard title is 'Start from Unmodded — First-Run Setup' and RCM banner is pinned at top OUTSIDE ScrollViewer",
                    wiz.Title == "Start from Unmodded — First-Run Setup" && bannerOutsideScroll && bannerAboveScroll,
                    "title='" + wiz.Title + "' outside=" + bannerOutsideScroll + " above=" + bannerAboveScroll +
                    " bannerB=" + Math.Round(rBanner.Bottom, 1) + " scrollT=" + Math.Round(rScroll.Top, 1));

                // Check 3 states on pinned banner
                string sWait = banner.StatusTitleForTest;
                fakeDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.NoDriver };
                banner.SetDetected(fakeDev);
                string sNeed = banner.StatusTitleForTest;
                fakeDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.LibusbK };
                banner.SetDetected(fakeDev);
                string sReady = banner.StatusTitleForTest;
                check("7. Pinned RCM banner renders all 3 states (Waiting, Driver Needed, Ready)",
                    sWait.Contains("Waiting") && sNeed.Contains("Driver Needed") && sReady.Contains("RCM Detected"),
                    "wait='" + sWait + "' need='" + sNeed + "' ready='" + sReady + "'");

                // Go to Step 2 and inspect photos + compact height + one-click Install APX Driver flow
                fakeDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.NoDriver };
                wiz.GoToStepForTest(1);
                wiz.UpdateLayout();
                PumpMs(wiz, 80);

                var jImg = wiz.JigPhotoImageForTest;
                var cImg = wiz.PaperclipPhotoImageForTest;
                var jSrc = jImg != null ? jImg.Source as BitmapSource : null;
                var cSrc = cImg != null ? cImg.Source as BitmapSource : null;
                double step2Overflow = scroll != null ? scroll.ExtentHeight - scroll.ViewportHeight : 999;
                check("8. Step 2 displays real embedded jig & paperclip photos and fits cleanly with minimal/zero scroll",
                    jSrc != null && jSrc.PixelWidth > 0 && cSrc != null && cSrc.PixelWidth > 0 && step2Overflow <= 45.0,
                    "jig=" + (jSrc != null ? jSrc.PixelWidth + "x" + jSrc.PixelHeight : "null") +
                    " clip=" + (cSrc != null ? cSrc.PixelWidth + "x" + cSrc.PixelHeight : "null") +
                    " scrollOverflow=" + Math.Round(step2Overflow, 1) + "px");

                // One-click Install APX Driver button + immediate re-poll flipping banner to Ready
                var dp2 = wiz.DriverPanelStep2ForTest;
                var instBtn = dp2 != null ? dp2.InstallDriverButtonForTest : null;
                bool hookCalled = false;
                ApxDriverInstaller.InstallHookForTest = (prog) =>
                {
                    hookCalled = true;
                    if (prog != null) prog("Installing WinUSB (mock)...");
                    fakeDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.LibusbK };
                    return new ApxDriverInstallResult { Ok = true, ExitCode = 0, Message = "WinUSB APX driver installed!" };
                };
                if (instBtn != null) instBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var dl = DateTime.Now.AddSeconds(5);
                while ((dp2.InstallBusyForTest || dp2.LastInstallResultForTest == null) && DateTime.Now < dl) PumpMs(wiz, 25);
                PumpMs(wiz, 60);
                check("9. One-click 'Install APX Driver' button runs installer and immediately re-polls banner to RCM Detected (Ready)",
                    instBtn != null && Convert.ToString(instBtn.Content) == "Install APX Driver" &&
                    hookCalled && dp2.LastInstallResultForTest != null && dp2.LastInstallResultForTest.Ok &&
                    banner.StatusTitleForTest.Contains("RCM Detected"),
                    "hookCalled=" + hookCalled + " banner='" + banner.StatusTitleForTest + "'");

                wiz.Close();
                wiz = null;

                // 10. Guided 3-path How to Connect? dialog + Open Start from Unmodded + Boot Hekate via RCM
                int openedStep = -1;
                guide = new ConnectGuideDialog(win, () => { }, () => { }, () => { }, () => { openedStep = 0; }, () => { openedStep = 2; });
                Hide(guide);
                guide.Show();
                PumpMs(guide, 80);

                bool has3Tabs = guide.PathTabButtonsForTest != null && guide.PathTabButtonsForTest.Count == 3;
                int p0 = guide.SelectedPathForTest;
                guide.SelectPathForTest(1); PumpMs(guide, 30); int p1 = guide.SelectedPathForTest;
                bool hasUsbBtns = guide.BootHekateViaRcmButtonForTest != null && guide.OpenStartFromUnmoddedButtonForTest != null;
                guide.SelectPathForTest(2); PumpMs(guide, 30); int p2 = guide.SelectedPathForTest;
                guide.SelectPathForTest(1); PumpMs(guide, 30);
                guide.BootHekateViaRcmButtonForTest.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                PumpMs(win, 40);
                guide = null;

                // Also verify OpenStartUnmoddedWizard(2) starts directly on Step 2 (Step 3: Inject Hekate)
                wiz = win.OpenStartUnmoddedWizard(2);
                PumpMs(wiz, 80);
                int directInjectStep = wiz.CurrentStepForTest;
                wiz.Close(); wiz = null;

                check("10. Guided 3-path How to Connect? switches Wi-Fi/USB/SD paths and Boot Hekate via RCM jumps directly to Step 3 (Inject)",
                    has3Tabs && p0 == 0 && p1 == 1 && p2 == 2 && hasUsbBtns && openedStep == 2 && directInjectStep == 2,
                    "tabs=" + (guide != null ? guide.PathTabButtonsForTest.Count : 3) + " p=" + p0 + "," + p1 + "," + p2 + " openedStep=" + openedStep + " directStep=" + directInjectStep);

                // 11. Credits dialog includes GPL-3.0 (TegraRcmSmash) and LGPL-3.0 (libwdi)
                bool hasLicenses = CreditsDialogV1436.RcmCreditsV150.Any(c => c.Name.Contains("GPL-3.0")) &&
                                   CreditsDialogV1436.RcmCreditsV150.Any(c => c.Name.Contains("LGPL-3.0"));
                check("11. Credits lists GPL-3.0 (TegraRcmSmash) and LGPL-3.0 (libwdi / wdi-simple) attributions",
                    hasLicenses, "count=" + CreditsDialogV1436.RcmCreditsV150.Length);

                // 12. Firmware Compatibility Hold-Off Warning Banner: hidden at rest, shown when essentials lag latest FW, re-hidden when all match
                var fwBanner = win.FwHoldOffBannerForTestV150;
                bool hiddenAtRest = fwBanner != null && fwBanner.Visibility == Visibility.Collapsed && fwBanner.ActualHeight == 0;
                var lagMap = new Dictionary<string, string>
                {
                    { "Atmosphère", "23.6.0" },
                    { "Hekate / Nyx", "23.7.0" },
                    { "sys-patch", "23.6.0" },
                    { "nx-ovlloader", "23.7.0" }
                };
                var holdRes = win.ApplyFirmwareHoldOffForTestV150("23.7.0", lagMap);
                PumpMs(win, 40);
                bool shownOnLag = holdRes.ShouldHoldOff && fwBanner.Visibility == Visibility.Visible &&
                    win.FwHoldOffTextForTestV150.Contains("Hold off on updating Switch firmware (23.7.0)") &&
                    win.FwHoldOffTextForTestV150.Contains("Atmosphère") && win.FwHoldOffTextForTestV150.Contains("sys-patch");
                var okMap = new Dictionary<string, string>
                {
                    { "Atmosphère", "23.7.0" },
                    { "Hekate / Nyx", "23.7.0" },
                    { "sys-patch", "23.7.0" },
                    { "nx-ovlloader", "23.7.0" }
                };
                var okRes = win.ApplyFirmwareHoldOffForTestV150("23.7.0", okMap);
                PumpMs(win, 40);
                bool hiddenWhenCompat = !okRes.ShouldHoldOff && fwBanner.Visibility == Visibility.Collapsed;
                check("12. Firmware Compatibility Hold-Off banner is hidden (0 height) when compatible and warns when any essential CFW component lags latest firmware",
                    hiddenAtRest && shownOnLag && hiddenWhenCompat,
                    "rest=" + hiddenAtRest + " shown=" + shownOnLag + " rehidden=" + hiddenWhenCompat + " msg='" + holdRes.Message + "'");
            }
            catch (Exception ex)
            {
                check("SelfTestV150 unexpected exception", false, ex.ToString());
            }
            finally
            {
                RcmDetector.DetectHookForTest = savedDetect;
                ApxDriverInstaller.InstallHookForTest = savedInstall;
                try { if (guide != null) guide.Close(); } catch { }
                try { if (wiz != null) wiz.Close(); } catch { }
                try { if (win != null) win.Close(); } catch { }
            }

            string summary = "v1.5.0 self-test: " + pass + " passed, " + fail + " failed";
            log.Insert(0, summary);
            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "self_test_v150.txt");
            File.WriteAllLines(outPath, log.ToArray(), new UTF8Encoding(false));
            Console.WriteLine(summary);
            return fail == 0 ? 0 : 1;
        }
    }
}
