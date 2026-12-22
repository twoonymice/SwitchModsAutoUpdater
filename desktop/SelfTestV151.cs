// v1.5.1 self-test suite: RCM WinUSB SetupAPI interface-GUID lookup fix, Install APX Driver inside the pinned orange banner,
// green status text below the big Push Updates button, multi-source Switch target picker, Step 2 looping GIFs + RCM jig link,
// Step 1 unpatched-V1 warning + built-in offline serial checker + skip option. Hidden off-screen windows. Never injects.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV151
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
                cur = cur is Visual || cur is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur);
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
        static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T) yield return (T)c;
                foreach (var d in Descendants<T>(c)) yield return d;
            }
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

            check("1. App version is 1.5.1 (1.5.1.0)",
                RemoteSources.AppVersion == "1.5.4" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.4.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // ---------- 2. registry GUID parsing ----------
            var savedRegHook = UsbInterfacePaths.RegistryValuesHookForTest;
            try
            {
                var p1 = UsbInterfacePaths.ParseGuidValues(new[] { "{3A1CACB3-7E71-4C0A-A57B-737884ED565D}", "garbage", "" });
                var p2 = UsbInterfacePaths.ParseGuidValues("a5dcbf10-6530-11d2-901f-00c04fb951ed");
                var p3 = UsbInterfacePaths.ParseGuidValues(null);
                UsbInterfacePaths.RegistryValuesHookForTest = () => new List<object> { new[] { "{3A1CACB3-7E71-4C0A-A57B-737884ED565D}" }, "{A5DCBF10-6530-11D2-901F-00C04FB951ED}" };
                var cand = UsbInterfacePaths.CandidateInterfaceGuids();
                UsbInterfacePaths.RegistryValuesHookForTest = () => new List<object>();
                var candNoReg = UsbInterfacePaths.CandidateInterfaceGuids();
                bool cbOk = UsbInterfacePaths.DetailDataCbSizeFor(8) == 8 && UsbInterfacePaths.DetailDataCbSizeFor(4) == 6
                    && UsbInterfacePaths.DetailDataCbSize == (IntPtr.Size == 8 ? 8 : 6);
                check("2. Registry DeviceInterfaceGUIDs / DeviceInterfaceGUID parsing, dedupe, GUID_DEVINTERFACE_USB_DEVICE fallback, detail cbSize 8 (x64) / 6 (x86)",
                    p1.Count == 1 && p1[0] == new Guid("3A1CACB3-7E71-4C0A-A57B-737884ED565D") && p2.Count == 1 && p3.Count == 0
                    && cand.Count == 2 && cand[0] == new Guid("3A1CACB3-7E71-4C0A-A57B-737884ED565D") && cand[1] == new Guid(UsbInterfacePaths.UsbDeviceInterfaceGuid)
                    && candNoReg.Count == 1 && candNoReg[0] == new Guid(UsbInterfacePaths.UsbDeviceInterfaceGuid) && cbOk,
                    "cand=" + string.Join(",", cand.Select(g => g.ToString("B")).ToArray()) + " noReg=" + candNoReg.Count + " cb=" + UsbInterfacePaths.DetailDataCbSize);
            }
            catch (Exception ex) { check("2. registry GUID parsing", false, ex.ToString()); }
            finally { UsbInterfacePaths.RegistryValuesHookForTest = savedRegHook; }

            // ---------- 3. live read-only SetupAPI discovery with real GUIDs (never opens / injects) ----------
            try
            {
                var guids = UsbInterfacePaths.CandidateInterfaceGuids();
                var paths = UsbInterfacePaths.FindRcmInterfacePaths();
                bool allMatch = paths.All(p => UsbInterfacePaths.LooksLikeRcmDevicePath(p));
                bool nonNullGuids = guids.Count >= 1 && guids.All(g => g != Guid.Empty);
                RcmDeviceInfo live = null;
                try { live = RcmDetector.Detect(); } catch { }
                bool present = live != null;
                bool found = paths.Count > 0;
                // If the Switch is in RCM with WinUSB bound, the fixed lookup must find its device path.
                bool ok = nonNullGuids && allMatch && (!present || live.Driver != RcmDriverKind.WinUsbReady || found);
                check("3. SetupAPI enumeration uses real (non-null) interface GUIDs; read-only RCM path discovery" + (present ? " (Switch in RCM present, driver " + RcmDriverStates.ShortName(live.Driver) + ")" : " (no Switch in RCM present)"),
                    ok, "guids=" + string.Join(",", UsbInterfacePaths.LastGuidsTriedForTest.ToArray()) + " paths=" + paths.Count + (found ? " first=" + paths[0] : "") + " detectorViaInterface=" + (live != null && live.ViaInterface));
            }
            catch (Exception ex) { check("3. SetupAPI discovery", false, ex.ToString()); }

            // ---------- 4. serial checker unit checks ----------
            try
            {
                var a = SwitchSerialCheckV151.Check("XAW1004500");
                var b = SwitchSerialCheckV151.Check("XAW1008500");
                var c = SwitchSerialCheckV151.Check("XKW1001000");
                var d = SwitchSerialCheckV151.Check("XAW1015000");
                var e = SwitchSerialCheckV151.Check("xaj4 0040001234");
                var f = SwitchSerialCheckV151.Check("XAJ7004500");
                var g = SwitchSerialCheckV151.Check("XAW4");
                var h = SwitchSerialCheckV151.Check("XAW9001000");
                check("4. Offline serial checker: XAW1004500 Unpatched, XAW1008500 Possibly Patched, XKW1001000 & XAW1015000 Patched (+ XAJ4/XAJ7/XAW9/incomplete)",
                    a.Status == SerialPatchStatusV151.Unpatched && a.Badge == SwitchSerialCheckV151.BadgeUnpatched
                    && b.Status == SerialPatchStatusV151.PossiblyPatched && b.Badge == SwitchSerialCheckV151.BadgePossibly
                    && c.Status == SerialPatchStatusV151.Patched && d.Status == SerialPatchStatusV151.Patched && c.Badge == SwitchSerialCheckV151.BadgePatched
                    && e.Status == SerialPatchStatusV151.Unpatched && f.Status == SerialPatchStatusV151.PossiblyPatched
                    && g.Status == SerialPatchStatusV151.Incomplete && h.Status == SerialPatchStatusV151.Patched,
                    "a=" + a.Status + " b=" + b.Status + " c=" + c.Status + " d=" + d.Status + " e=" + e.Status + " f=" + f.Status + " g=" + g.Status + " h=" + h.Status);
            }
            catch (Exception ex) { check("4. serial checker", false, ex.ToString()); }

            // ---------- 5. target picker logic ----------
            var savedDetect = SwitchTargetPickerV151.DetectHookForTest;
            var savedPrompt = SwitchTargetPickerV151.PromptHookForTest;
            try
            {
                SwitchTargetPickerV151.ResetForTest();
                var sd = SwitchTargetV151.Sd("D:\\");
                var sd2 = SwitchTargetV151.Sd("E:");
                var wifi = SwitchTargetV151.Ftp("192.168.1.50:5000");
                bool labels = sd.Label == "SD Card (D:\\)" && sd2.Label == "SD Card (E:\\)" && wifi.Label == "Switch Wi-Fi (192.168.1.50)";
                bool one = !SwitchTargetPickerV151.NeedsChoice(new List<SwitchTargetV151> { sd });
                bool two = SwitchTargetPickerV151.NeedsChoice(new List<SwitchTargetV151> { sd, wifi });
                bool twoSd = SwitchTargetPickerV151.NeedsChoice(new List<SwitchTargetV151> { sd, sd2 });
                int prompts = 0;
                SwitchTargetPickerV151.ForcePromptForTest = true;
                SwitchTargetPickerV151.PromptHookForTest = list => { prompts++; return list.First(t => t.Kind == "sd"); };
                var chosen = SwitchTargetPickerV151.EnsureChoice(new List<SwitchTargetV151> { sd, wifi }, null);
                bool chosenSd = chosen != null && chosen.Key == sd.Key && prompts == 1;
                SwitchTargetPickerV151.EnsureChoice(new List<SwitchTargetV151> { sd, wifi }, null);
                bool noRepeat = prompts == 1;
                bool needsAfter = SwitchTargetPickerV151.NeedsChoice(new List<SwitchTargetV151> { sd, wifi });
                // monitor follows selection
                var pr = new ConnProbeResultV1438 { SdPresent = true, SdRoot = "D:\\", FtpTargetKnown = true, FtpReachable = true };
                SwitchTargetPickerV151.Select(wifi);
                MainWindow.AdjustProbeForSelectedTargetV151(pr);
                bool ftpWins = !pr.SdPresent;
                SwitchTargetPickerV151.ResetForTest();
                check("5. Multi-source target picker: 2+ sources (SD + Wi-Fi, or two SD cards) need a choice, prompt once, selection remembered; labels 'SD Card (D:\\)' vs 'Switch Wi-Fi (IP)'; monitor follows the chosen source",
                    labels && one && two && twoSd && chosenSd && noRepeat && !needsAfter && ftpWins,
                    "labels=" + labels + " one=" + one + " two=" + two + " twoSd=" + twoSd + " chosen=" + chosenSd + " noRepeat=" + noRepeat + " ftpWins=" + ftpWins + " sdLabel='" + sd.Label + "' wifiLabel='" + wifi.Label + "'");
            }
            catch (Exception ex) { check("5. target picker", false, ex.ToString()); }
            finally
            {
                SwitchTargetPickerV151.DetectHookForTest = savedDetect;
                SwitchTargetPickerV151.PromptHookForTest = savedPrompt;
                SwitchTargetPickerV151.ForcePromptForTest = false;
                SwitchTargetPickerV151.ResetForTest();
            }

            MainWindow win = null;
            StartUnmoddedWizard wiz = null;
            var savedRcm = RcmDetector.DetectHookForTest;
            var savedInstall = ApxDriverInstaller.InstallHookForTest;
            try
            {
                win = new MainWindow();
                Hide(win);
                win.Show();
                PumpMs(win, 150);

                // ---------- 6. status text below big button ----------
                var bt = win.BusyTextForTestV1437;
                var push = win.PushUpdatesButtonForTest;
                var off = win.OfflinePushButtonForTest;
                var start = win.StartFromUnmoddedButtonForTest;
                var hdr = win.HeaderBorderForTestV1437;
                bool statusOk = true;
                var notes = new List<string>();
                string longMsg = "Loaded 45 items in 9.8s — Created ARCropolis workspace 'My Very Long Tournament Practice Workspace' under profile 0123456789abcdef";
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win.Width = wdt;
                        bt.Text = "";
                        PumpMs(win, 60); win.UpdateLayout();
                        double h0 = hdr.ActualHeight;
                        bt.Text = longMsg; bt.Foreground = Brushes.LightGreen;
                        PumpMs(win, 60); win.UpdateLayout();
                        double h1 = hdr.ActualHeight;
                        var rB = BoundsIn(bt, win);
                        var rP = BoundsIn(push, win);
                        var rO = BoundsIn(off, win);
                        var rS = BoundsIn(start, win);
                        bool below = rB.Top >= rP.Bottom - 0.5;
                        bool wide = rB.Width >= rP.Width - 1 && bt.MaxWidth >= rP.Width + rO.Width - 4;
                        bool noOverlap = !rB.IntersectsWith(rP) && !rB.IntersectsWith(rO) && !rB.IntersectsWith(rS);
                        bool stable = Math.Abs(h1 - h0) < 0.5;
                        bool oneLine = bt.ActualHeight <= 18.5;
                        bool ok = below && wide && noOverlap && stable && oneLine && h1 < 240;
                        if (!ok) statusOk = false;
                        notes.Add((smash ? "Smash" : "Switch") + "@" + wdt + ": hdr " + h0.ToString("0.#") + "->" + h1.ToString("0.#") + " below=" + below + " statusW=" + rB.Width.ToString("0.#") + " maxW=" + bt.MaxWidth.ToString("0.#") + " pushW=" + rP.Width.ToString("0.#") + " wide=" + wide + " noOverlap=" + noOverlap + " oneLine=" + oneLine);
                    }
                }
                bt.Text = "";
                check("6. Green status text sits directly below the big Push Updates to Switch button with generous width, single line, header height stable at 1366px & 1040px on both pages",
                    statusOk, string.Join("; ", notes.ToArray()));

                // ---------- wizard ----------
                RcmDeviceInfo fakeDev = null;
                RcmDetector.DetectHookForTest = () => fakeDev;
                wiz = win.OpenStartUnmoddedWizard(0);
                PumpMs(wiz, 150);
                wiz.UpdateLayout();

                // 7. Step 1 warning + serial checker + skip
                var warn = wiz.UnpatchedWarningForTestV151;
                string warnText = "";
                if (warn != null) foreach (var tb in Descendants<TextBlock>(warn)) warnText += tb.Text + " ";
                bool warnOk = warn != null && warnText.Contains("unpatched V1") && warnText.Contains("modchip");
                bool noExtLink = !Descendants<Hyperlink>(wiz).Any(hl => (hl.NavigateUri != null && hl.NavigateUri.ToString().Contains("ismyswitchpatched")));
                var box = wiz.SerialBoxForTestV151;
                box.Text = "XAW1004500"; PumpMs(wiz, 30);
                string badge1 = wiz.SerialBadgeTextForTestV151;
                bool autoTicked = wiz.UnpatchedCheckForTestV151.IsChecked == true;
                box.Text = "XAW1008500"; PumpMs(wiz, 30);
                string badge2 = wiz.SerialBadgeTextForTestV151;
                box.Text = "XKW1001000"; PumpMs(wiz, 30);
                string badge3 = wiz.SerialBadgeTextForTestV151;
                bool untickedPatched = wiz.UnpatchedCheckForTestV151.IsChecked != true;
                box.Text = "XAW1015000"; PumpMs(wiz, 30);
                string badge4 = wiz.SerialBadgeTextForTestV151;
                var skip = wiz.SkipSerialCheckForTestV151;
                bool skipLabel = skip != null && Convert.ToString(skip.Content) == "I already know my Switch is unpatched / modded (skip serial check)";
                // gate: all three step-1 boxes needed unless skip
                wiz.SetStep1ChecksV151ForTest(true, true, false);
                skip.IsChecked = false; PumpMs(wiz, 20);
                bool blockedWithoutConfirm = !wiz.NextButtonForTest.IsEnabled;
                skip.IsChecked = true; PumpMs(wiz, 20);
                bool skipUnlocks = wiz.NextButtonForTest.IsEnabled && wiz.UnpatchedCheckForTestV151.IsChecked == true;
                skip.IsChecked = false;
                wiz.SetStep1ChecksV151ForTest(false, false, false);
                box.Text = "";
                var scroll = wiz.WizardScrollViewerForTest;
                double step1Overflow = scroll.ExtentHeight - scroll.ViewportHeight;
                check("7. Step 1: unpatched-V1 warning (no external link), offline serial box with live badges (Unpatched / Possibly Patched / Patched), confirmation checkbox auto-tick, skip checkbox unlocks Next, compact (scroll overflow " + Math.Round(step1Overflow, 1) + "px)",
                    warnOk && noExtLink && box != null && badge1 == SwitchSerialCheckV151.BadgeUnpatched && autoTicked
                    && badge2 == SwitchSerialCheckV151.BadgePossibly && badge3 == SwitchSerialCheckV151.BadgePatched && badge4 == SwitchSerialCheckV151.BadgePatched
                    && untickedPatched && skipLabel && blockedWithoutConfirm && skipUnlocks && wiz.UnpatchedCheckForTestV151 != null && step1Overflow <= 30,
                    "warn=" + warnOk + " noExtLink=" + noExtLink + " b1='" + badge1 + "' auto=" + autoTicked + " b2='" + badge2 + "' b3='" + badge3 + "' b4='" + badge4 + "' unticked=" + untickedPatched + " skipLabel=" + skipLabel + " blocked=" + blockedWithoutConfirm + " skipUnlocks=" + skipUnlocks);

                // 8. pinned banner Install APX Driver on Step 1
                var banner = wiz.PinnedRcmBannerForTest;
                fakeDev = new RcmDeviceInfo { Description = "Nintendo APX (RCM)", Driver = RcmDriverKind.NoDriver };
                banner.SetDetected(fakeDev);
                wiz.GoToStepForTest(0); PumpMs(wiz, 40); wiz.UpdateLayout();
                var bb = banner.InstallDriverButtonForTest;
                bool visibleStep1 = banner.IsDriverNeededStateForTest && banner.InstallButtonVisibleForTest && bb.IsVisible && IsDescendantOf(bb, banner) && wiz.CurrentStepForTest == 0;
                bool hookCalled = false;
                ApxDriverInstaller.InstallHookForTest = prog =>
                {
                    hookCalled = true;
                    fakeDev = new RcmDeviceInfo { Description = "Nintendo APX (RCM)", Driver = RcmDriverKind.LibusbK };
                    return new ApxDriverInstallResult { Ok = true, ExitCode = 0, Message = "WinUSB APX driver installed!" };
                };
                bb.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var dl = DateTime.Now.AddSeconds(5);
                while ((!hookCalled || wiz.LastBannerInstallResultForTest == null) && DateTime.Now < dl) PumpMs(wiz, 25);
                PumpMs(wiz, 80);
                bool turnedGreen = banner.StatusTitleForTest.Contains("RCM Detected");
                // v1.5.4: once libusbK is installed the banner keeps Install APX Driver available for reinstall / repair.
                bool hiddenWhenReady = banner.InstallButtonVisibleForTest && banner.InstalledBadgeVisibleForTestV154;
                fakeDev = null; banner.SetDetected(null);
                bool hiddenWhenWaiting = !banner.InstallButtonVisibleForTest;
                check("8. Pinned orange 'APX Connected — Driver Needed' banner shows a clickable Install APX Driver button on Step 1, runs the one-click installer and updates live to green",
                    visibleStep1 && hookCalled && wiz.LastBannerInstallResultForTest != null && wiz.LastBannerInstallResultForTest.Ok && turnedGreen && hiddenWhenReady && hiddenWhenWaiting,
                    "visibleStep1=" + visibleStep1 + " hook=" + hookCalled + " green=" + turnedGreen + " repairBtnAndBadgeWhenReady=" + hiddenWhenReady + " hiddenWaiting=" + hiddenWhenWaiting);

                // 9. Step 2 GIFs + jig link
                fakeDev = null;
                wiz.GoToStepForTest(1); PumpMs(wiz, 120); wiz.UpdateLayout();
                var jg = wiz.JigGifForTestV151;
                var cg = wiz.PaperclipGifForTestV151;
                int jf = jg != null ? jg.FrameCount : 0, cf = cg != null ? cg.FrameCount : 0;
                int j0 = jg != null ? jg.FrameIndex : -1;
                PumpMs(wiz, 900);
                bool jAnim = jg != null && jg.IsRunning && jg.FrameIndex != j0;
                bool cAnim = cg != null && cg.IsRunning;
                var link = wiz.MethodABuyLinkForTestV151;
                var panelA = wiz.MethodAPanelForTestV151;
                Hyperlink buyHl = null;
                if (link != null) foreach (var inl in link.Inlines) if (inl is Hyperlink) buyHl = (Hyperlink)inl;
                bool linkAtBottom = link != null && panelA != null && ReferenceEquals(((StackPanel)panelA.Child).Children[((StackPanel)panelA.Child).Children.Count - 1], link);
                bool linkOk = buyHl != null && string.Concat(buyHl.Inlines.OfType<Run>().Select(rr => rr.Text).ToArray()).Contains("RCM jig") && buyHl.NavigateUri != null && buyHl.NavigateUri.ToString().Contains("amazon") && new TextRange(link.ContentStart, link.ContentEnd).Text.Contains("RCM Loader");
                double step2Overflow = scroll.ExtentHeight - scroll.ViewportHeight;
                var jSrc = wiz.JigPhotoImageForTest != null ? wiz.JigPhotoImageForTest.Source as BitmapSource : null;
                check("9. Step 2 shows looping animated GIFs for the RCM jig & paperclip (multi-frame, animating) and the RCM jig buy link (+ optional RCM Loader note) at the bottom of the Method A panel; scroll overflow " + Math.Round(step2Overflow, 1) + "px",
                    jf > 5 && cf > 5 && jAnim && cAnim && linkAtBottom && linkOk && jSrc != null && step2Overflow <= 60,
                    "jigFrames=" + jf + " clipFrames=" + cf + " jigAnimating=" + jAnim + " clipRunning=" + cAnim + " linkBottom=" + linkAtBottom + " linkOk=" + linkOk);
            }
            catch (Exception ex)
            {
                check("SelfTestV151 unexpected exception", false, ex.ToString());
            }
            finally
            {
                RcmDetector.DetectHookForTest = savedRcm;
                ApxDriverInstaller.InstallHookForTest = savedInstall;
                try { if (wiz != null) wiz.Close(); } catch { }
                try { if (win != null) win.Close(); } catch { }
            }

            string summary = "v1.5.1 self-test: " + pass + " passed, " + fail + " failed";
            log.Insert(0, summary);
            Directory.CreateDirectory(outDir);
            File.WriteAllLines(Path.Combine(outDir, "self_test_v151.txt"), log.ToArray(), new UTF8Encoding(false));
            Console.WriteLine(summary);
            return fail == 0 ? 0 : 1;
        }
    }
}
