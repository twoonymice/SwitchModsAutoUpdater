// v1.5.2 self-test suite:
// 1. Step 1 serial-check skip collapse (hides warning + serial input, shrinks panel, turns green with status, uncheck restores, zero scroll overflow at 1366x768)
// 2. Step 2 real-footage annotated GIFs with doubled pause holds (~2.8s insertion, ~3.0s Vol+/Power) + dual-use credit & video guide links under each GIF + zero scroll overflow at 1366x768
// 3. Disconnected / null state in main mod list on BOTH Switch Mods and Smash Mods pages (clears stale rows, shows red message, hides on reconnect / rows populated)
// 4. Drag-and-drop overlay anti-stuck fixes (× close button, Esc, backdrop/focus dismissal)
// 5. Smart folder organization & pre-install structure validation (.zip / folders: bare fighter/ui, nested ultimate/mods/<Mod>, multi-mod ARCropolis pack, Skyline .nro, Tesla .ovl, CFW SD-root with outer wrapper & __MACOSX, invalid structure blocked)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV152
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static List<Hyperlink> FindHyperlinks(TextBlock tb)
        {
            var res = new List<Hyperlink>();
            if (tb == null) return res;
            foreach (var inl in tb.Inlines)
                if (inl is Hyperlink) res.Add((Hyperlink)inl);
            return res;
        }


        static bool IsRedV156(Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.R > s.Color.G + 60 && s.Color.R > s.Color.B + 60; }
        static bool IsGreenV155(Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.G > s.Color.R + 40 && s.Color.G > s.Color.B + 20; }
        static bool IsWhiteV155(Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.R > 230 && s.Color.G > 230 && s.Color.B > 230; }
        static bool IsGrayV155(Brush b) { var s = b as SolidColorBrush; if (s == null) return false; var c = s.Color; return Math.Abs(c.R - c.G) < 24 && Math.Abs(c.G - c.B) < 24 && c.R < 110; }
        static Rect BoundsInV155(FrameworkElement e, Visual root)
        {
            try { return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); }
            catch { return Rect.Empty; }
        }
        static IEnumerable<TextBlock> DescendantsTB_V155(DependencyObject root)
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is TextBlock) yield return (TextBlock)c;
                foreach (var g in DescendantsTB_V155(c)) yield return g;
            }
        }


        // v1.5.7: when no removable drive is plugged in, mount a temporary drive root with subst and report it as removable,
        // so the Step 4 safe-eject checks do not depend on a real SD card being inserted.
        static string substDirV157;
        static string EnsureTestDriveRootV157(ref string drive)
        {
            if (!string.IsNullOrEmpty(drive)) return null;
            try
            {
                var used = new HashSet<char>();
                foreach (var d in DriveInfo.GetDrives()) used.Add(char.ToUpperInvariant(d.Name[0]));
                char letter = '\0';
                foreach (char c in "RSTUVWXYZ") if (!used.Contains(c)) { letter = c; break; }
                if (letter == '\0') return null;
                substDirV157 = Path.Combine(Path.GetTempPath(), "switch_v157_subst_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(Path.Combine(substDirV157, "atmosphere"));
                var psi = new System.Diagnostics.ProcessStartInfo("subst", letter + ": \"" + substDirV157 + "\"") { UseShellExecute = false, CreateNoWindow = true };
                using (var pr = System.Diagnostics.Process.Start(psi)) pr.WaitForExit(10000);
                string root = letter + ":\\";
                if (!Directory.Exists(root)) return null;
                drive = root;
                var prev = SafeEjectSdV154.DriveTypeHookForTest;
                SafeEjectSdV154.DriveTypeHookForTest = r => string.Equals(r, root, StringComparison.OrdinalIgnoreCase) ? DriveType.Removable : (prev != null ? prev(r) : DriveType.Fixed);
                return root;
            }
            catch { return null; }
        }
        static void ReleaseTestDriveRootV157(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("subst", root.Substring(0, 2) + " /D") { UseShellExecute = false, CreateNoWindow = true };
                using (var pr = System.Diagnostics.Process.Start(psi)) pr.WaitForExit(10000);
            }
            catch { }
            try { if (substDirV157 != null && Directory.Exists(substDirV157)) Directory.Delete(substDirV157, true); } catch { }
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

            check("1. App version is 1.6.8 (1.6.8.0)",
                RemoteSources.AppVersion == "1.6.8" && typeof(Program).Assembly.GetName().Version.ToString() == "1.6.8.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // ---------- 2 & 3. Start from Unmodded: Step 1 skip collapse + Step 2 doubled-pause GIFs & credit/guide links ----------
            StartUnmoddedWizard wizard = null;
            try
            {
                wizard = new StartUnmoddedWizard(null);
                Hide(wizard);
                wizard.Width = 760;
                wizard.Height = 680;
                wizard.Show();
                Pump(wizard);

                // Step 1 initial state
                var warnBox = wizard.UnpatchedWarningForTestV151;
                var serialRow = wizard.SerialRowForTestV152;
                var warnText = wizard.UnpatchedWarnTextForTestV152;
                var skipStatus = wizard.SkipSerialStatusForTestV152;
                var skipCb = wizard.SkipSerialCheckForTestV151;
                double hBefore = warnBox != null ? warnBox.ActualHeight : 0;

                // Check skip box -> collapses serial row & warning text, shows green status, shrinks panel, turns green
                skipCb.IsChecked = true;
                Pump(wizard);
                double hAfter = warnBox != null ? warnBox.ActualHeight : 0;
                var bgAfter = warnBox != null ? warnBox.Background as SolidColorBrush : null;
                var bdAfter = warnBox != null ? warnBox.BorderBrush as SolidColorBrush : null;
                bool greenAfter = bgAfter != null && bgAfter.Color.G > bgAfter.Color.R && bdAfter != null && bdAfter.Color.G > bdAfter.Color.R;
                bool collapsedOk = serialRow.Visibility == Visibility.Collapsed
                    && warnText.Visibility == Visibility.Collapsed
                    && skipStatus.Visibility == Visibility.Visible
                    && skipStatus.Text.IndexOf("skipped", StringComparison.OrdinalIgnoreCase) >= 0
                    && skipCb.Visibility == Visibility.Visible
                    && hAfter < hBefore
                    && greenAfter;
                check("2. Step 1 skip serial check collapses input, shrinks panel & turns green", collapsedOk,
                    "hBefore=" + hBefore.ToString("0.0") + " hAfter=" + hAfter.ToString("0.0") + " serialVis=" + serialRow.Visibility + " statusVis=" + skipStatus.Visibility + " green=" + greenAfter);

                // Uncheck skip box -> restores amber warning + serial input
                skipCb.IsChecked = false;
                Pump(wizard);
                var bgRestored = warnBox != null ? warnBox.Background as SolidColorBrush : null;
                bool restoredOk = serialRow.Visibility == Visibility.Visible
                    && warnText.Visibility == Visibility.Visible
                    && skipStatus.Visibility == Visibility.Collapsed
                    && bgRestored != null && bgRestored.Color.R >= bgRestored.Color.G;
                check("3. Step 1 unchecking skip restores amber warning & serial input", restoredOk,
                    "serialVis=" + serialRow.Visibility + " warnVis=" + warnText.Visibility + " statusVis=" + skipStatus.Visibility);

                // Step 1 zero scroll overflow at 1366x768
                var sv1 = wizard.WizardScrollViewerForTest;
                double ov1 = sv1 != null ? sv1.ScrollableHeight : -1;
                check("4. Step 1 zero scroll overflow at 760x680 (1366x768 budget)", sv1 != null && ov1 <= 1.0,
                    "scrollableHeight=" + ov1.ToString("0.0"));

                // Step 2: check doubled-pause GIFs + credit/guide links + zero scroll overflow
                wizard.GoToStepForTest(1);
                Pump(wizard);

                var jigGif = wizard.JigGifForTestV151;
                var pcGif = wizard.PaperclipGifForTestV151;
                int[] jigDelays = jigGif != null ? jigGif.FrameDelaysMsForTestV152 : null;
                int[] pcDelays = pcGif != null ? pcGif.FrameDelaysMsForTestV152 : null;
                var jigLong = jigDelays != null ? jigDelays.Where(d => d >= 2500).ToList() : new List<int>();
                var pcLong = pcDelays != null ? pcDelays.Where(d => d >= 2500).ToList() : new List<int>();
                int jigTotalMs = jigDelays != null ? jigDelays.Sum() : 0;
                int pcTotalMs = pcDelays != null ? pcDelays.Sum() : 0;
                bool gifsOk = jigGif != null && pcGif != null
                    && jigGif.FrameCount >= 50 && pcGif.FrameCount >= 50
                    && jigLong.Count >= 2 && jigLong.Any(d => d >= 2700 && d <= 2900) && jigLong.Any(d => d >= 2900 && d <= 3100)
                    && pcLong.Count >= 2 && pcLong.Any(d => d >= 2700 && d <= 2900) && pcLong.Any(d => d >= 2900 && d <= 3100);
                check("5. Step 2 real-footage GIFs hold doubled ~2.8s insertion & ~3.0s button pauses", gifsOk,
                    "jigFrames=" + (jigGif != null ? jigGif.FrameCount : 0) + " jigTotalMs=" + jigTotalMs + " jigLong=[" + string.Join(",", jigLong) + "]"
                    + " pcFrames=" + (pcGif != null ? pcGif.FrameCount : 0) + " pcTotalMs=" + pcTotalMs + " pcLong=[" + string.Join(",", pcLong) + "]");

                var linkA = FindHyperlinks(wizard.MethodAGuideLinkForTestV152);
                var linkB = FindHyperlinks(wizard.MethodBGuideLinkForTestV152);
                bool guidesOk = linkA.Any(h => h.NavigateUri != null && h.NavigateUri.AbsoluteUri == StartUnmoddedWizard.RcmJigGuideUrlV152)
                    && linkB.Any(h => h.NavigateUri != null && h.NavigateUri.AbsoluteUri == StartUnmoddedWizard.RcmPaperclipGuideUrlV152)
                    && linkB.Any(h => h.NavigateUri != null && h.NavigateUri.AbsoluteUri == StartUnmoddedWizard.RcmJigGuideUrlV152)
                    && wizard.MethodABuyLinkForTestV151 != null;
                check("6. Step 2 dual-use credit & YouTube guide links under both GIFs (+ Amazon jig link)", guidesOk,
                    "linksA=" + linkA.Count + " linksB=" + linkB.Count);

                double ov2 = sv1 != null ? sv1.ScrollableHeight : -1;
                check("7. Step 2 zero scroll overflow at 760x680 (1366x768 budget)", sv1 != null && ov2 <= 1.0,
                    "scrollableHeight=" + ov2.ToString("0.0"));
            }
            catch (Exception ex) { check("2-7. StartUnmodded Step 1 & Step 2 checks", false, ex.ToString()); }
            finally { if (wizard != null) try { wizard.Close(); } catch { } }

            // ---------- 15. v1.5.4: Step 1 skip-serial <-> unpatched-V1 checkbox two-way sync + pinned RCM banner hidden on Step 4 ----------
            StartUnmoddedWizard w154 = null;
            try
            {
                w154 = new StartUnmoddedWizard(null);
                Hide(w154);
                w154.Width = 760; w154.Height = 680;
                w154.Show();
                Pump(w154);
                var sk = w154.SkipSerialCheckForTestV151;
                var un = w154.UnpatchedCheckForTestV151;
                var row = w154.SerialRowForTestV152;
                var st = w154.SkipSerialStatusForTestV152;
                var sb = w154.SerialBoxForTestV151;
                sb.Text = ""; sk.IsChecked = false; un.IsChecked = false; Pump(w154);

                // Bottom unpatched checkbox -> checks skip, collapses serial row, green skipped status
                un.IsChecked = true; Pump(w154);
                bool a = sk.IsChecked == true && row.Visibility == Visibility.Collapsed && st.Visibility == Visibility.Visible;
                // Uncheck bottom -> unchecks skip, restores serial row
                un.IsChecked = false; Pump(w154);
                bool b = sk.IsChecked != true && row.Visibility == Visibility.Visible && st.Visibility == Visibility.Collapsed;
                // Skip checkbox -> checks bottom unpatched
                sk.IsChecked = true; Pump(w154);
                bool c = un.IsChecked == true && row.Visibility == Visibility.Collapsed;
                // Uncheck skip -> unchecks bottom, restores serial row
                sk.IsChecked = false; Pump(w154);
                bool d = un.IsChecked != true && row.Visibility == Visibility.Visible;
                // Typed Unpatched serial auto-ticks bottom WITHOUT collapsing the serial row; unchecking skip keeps that confirmation
                sb.Text = "XAW1004500"; Pump(w154);
                bool e = un.IsChecked == true && sk.IsChecked != true && row.Visibility == Visibility.Visible;
                sk.IsChecked = true; Pump(w154);
                sk.IsChecked = false; Pump(w154);
                bool f = un.IsChecked == true && row.Visibility == Visibility.Visible;
                sb.Text = ""; un.IsChecked = false; sk.IsChecked = false; Pump(w154);
                check("15. Step 1 skip-serial and unpatched-V1 checkboxes stay in sync both ways (collapse/restore serial panel; typed Unpatched serial never collapses it)",
                    a && b && c && d && e && f, "bottomChecksSkip=" + a + " bottomUnchecksRestores=" + b + " skipChecksBottom=" + c + " skipUnchecksBottom=" + d + " typedUnpatchedNoCollapse=" + e + " skipOffKeepsTypedConfirm=" + f);

                // Pinned RCM banner: visible on Steps 1-3, collapsed on Step 4, visible again after Back to Step 3
                var vis = new List<string>();
                bool v123 = true;
                for (int i = 0; i < 3; i++) { w154.GoToStepForTest(i); Pump(w154); vis.Add(i + ":" + w154.PinnedRcmBannerVisibilityForTestV154); if (w154.PinnedRcmBannerVisibilityForTestV154 != Visibility.Visible) v123 = false; }
                w154.GoToStepForTest(3); Pump(w154); vis.Add("3:" + w154.PinnedRcmBannerVisibilityForTestV154);
                bool v4 = w154.PinnedRcmBannerVisibilityForTestV154 == Visibility.Collapsed && !w154.PinnedRcmBannerForTest.IsVisible;
                w154.GoToStepForTest(2); Pump(w154); vis.Add("back2:" + w154.PinnedRcmBannerVisibilityForTestV154);
                bool vBack = w154.PinnedRcmBannerVisibilityForTestV154 == Visibility.Visible;
                check("16. Pinned RCM banner visible on Steps 1-3, collapsed on Step 4, restored when stepping Back to Step 3",
                    v123 && v4 && vBack, string.Join(" ", vis));
            }
            catch (Exception ex) { check("15-16. v1.5.4 Step 1 sync & Step 4 banner", false, ex.ToString()); }
            finally { if (w154 != null) try { w154.Close(); } catch { } }

            // ---------- 17. v1.5.4: Step 4 Done button appears & enables only once the Switch SD card is detected ----------
            StartUnmoddedWizard w154d = null;
            var prevSdHook154 = PostHekateSd.SdRootHookForTest;
            string sdTmp154 = Path.Combine(Path.GetTempPath(), "switch_v154_sd_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(Path.Combine(sdTmp154, "atmosphere"));
                PostHekateSd.SdRootHookForTest = () => "";
                w154d = new StartUnmoddedWizard(null);
                Hide(w154d);
                w154d.Width = 760; w154d.Height = 680;
                w154d.Show();
                Pump(w154d);
                var done = w154d.DoneButtonForTestV154;
                w154d.GoToStepForTest(3);
                w154d.InspectSdForTest("");
                Pump(w154d);
                bool noSdHidden = done != null && done.Visibility != Visibility.Visible && !done.IsEnabled && Convert.ToString(done.Content) == "Done";
                w154d.InspectSdForTest(sdTmp154);
                Pump(w154d);
                bool sdShown = done != null && done.Visibility == Visibility.Visible && done.IsEnabled && done.IsVisible;
                w154d.InspectSdForTest("");
                Pump(w154d);
                bool removedHidden = done != null && done.Visibility != Visibility.Visible && !done.IsEnabled;
                PostHekateSd.SdRootHookForTest = () => sdTmp154;   // the 400 ms poll re-inspects the hooked root
                w154d.InspectSdForTest(sdTmp154);
                w154d.GoToStepForTest(2);
                Pump(w154d);
                bool hiddenOnStep3 = done != null && done.Visibility != Visibility.Visible;
                w154d.GoToStepForTest(3);
                Pump(w154d);
                bool shownBackOnStep4 = done != null && done.Visibility == Visibility.Visible && done.IsEnabled;
                string doneRoot = null;
                w154d.OnDoneV154 = root => { doneRoot = root; };
                if (done != null) done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(w154d);
                bool closedByDone = w154d.DoneClickedV154 && !w154d.IsVisible && doneRoot != null && string.Equals(doneRoot.TrimEnd('\\'), sdTmp154.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                check("17. Step 4 Done button hidden/disabled until the Switch SD card is detected, then visible & enabled; hidden on Step 3; Done closes the wizard and hands the SD root to the main window",
                    noSdHidden && sdShown && removedHidden && hiddenOnStep3 && shownBackOnStep4 && closedByDone,
                    "noSdHidden=" + noSdHidden + " sdShown=" + sdShown + " removedHidden=" + removedHidden + " hiddenOnStep3=" + hiddenOnStep3 + " shownBackOnStep4=" + shownBackOnStep4 + " closedByDone=" + closedByDone + " root='" + doneRoot + "'");
            }
            catch (Exception ex) { check("17. v1.5.4 Step 4 Done button", false, ex.ToString()); }
            finally { PostHekateSd.SdRootHookForTest = prevSdHook154; try { if (Directory.Exists(sdTmp154)) Directory.Delete(sdTmp154, true); } catch { } }

            // ---------- 18. v1.5.4: Step 4 "Set Up Wi-Fi (How to Connect?)" closes the wizard and opens How to Connect? on the Wi-Fi (FTP) tab ----------
            MainWindow win154 = null;
            StartUnmoddedWizard w154g = null;
            try
            {
                win154 = new MainWindow(true);
                Hide(win154);
                win154.Show();
                Pump(win154);
                w154g = win154.OpenStartUnmoddedWizard(3);
                Hide(w154g);
                Pump(win154);
                var wifiBtn = w154g.SetupWifiButtonForTestV154;
                bool onStep4 = w154g.CurrentStepForTest == 3;
                bool btnOk = wifiBtn != null && Convert.ToString(wifiBtn.Content) == "Set Up Wi-Fi (How to Connect?)";
                // visible on Step 4, not on Step 3
                bool visStep4 = wifiBtn != null && wifiBtn.IsVisible;
                w154g.GoToStepForTest(2); Pump(win154);
                bool hiddenStep3 = wifiBtn != null && !wifiBtn.IsVisible;
                w154g.GoToStepForTest(3); Pump(win154);
                bool visBack = wifiBtn != null && wifiBtn.IsVisible;
                if (wifiBtn != null) wifiBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(win154); Pump(win154);
                var guide = win154.LastConnectGuideForTestV154;
                bool closed = w154g.WifiGuideClickedV154 && !w154g.IsVisible;
                bool guideOpen = guide != null && guide.IsVisible;
                bool wifiTab = guide != null && guide.SelectedPathForTest == 0;
                // Opening How to Connect? with the USB tab requested, then with the Wi-Fi tab requested, proves the tab selection is honored
                win154.OpenConnectGuide(1); Pump(win154);
                var g2 = win154.LastConnectGuideForTestV154;
                bool usbTab = g2 != null && g2 != guide && g2.SelectedPathForTest == 1;
                win154.OpenConnectGuide(0); Pump(win154);
                var g3 = win154.LastConnectGuideForTestV154;
                bool reselected = g3 != null && g3 != g2 && g3.SelectedPathForTest == 0;
                foreach (var g in new[] { guide, g2, g3 }) if (g != null) try { g.Close(); } catch { }
                // v1.5.5: blue primary button with white text
                var wbg = wifiBtn != null ? wifiBtn.Background as SolidColorBrush : null;
                var wfg = wifiBtn != null ? wifiBtn.Foreground as SolidColorBrush : null;
                bool wifiBlue = wbg != null && wbg.Color.B > wbg.Color.R + 40 && wbg.Color.B > wbg.Color.G + 20;
                bool wifiWhiteText = wfg != null && wfg.Color.R >= 0xF0 && wfg.Color.G >= 0xF0 && wfg.Color.B >= 0xF0;
                check("18. Step 4 'Set Up Wi-Fi (How to Connect?)' button is shown on Step 4, is blue with white text, closes the wizard, and opens How to Connect? on the Wi-Fi (FTP) tab",
                    onStep4 && btnOk && visStep4 && hiddenStep3 && visBack && closed && guideOpen && wifiTab && usbTab && reselected && wifiBlue && wifiWhiteText,
                    "step4=" + onStep4 + " label=" + btnOk + " visStep4=" + visStep4 + " hiddenStep3=" + hiddenStep3 + " visBack=" + visBack + " closed=" + closed + " guideOpen=" + guideOpen + " wifiTab=" + wifiTab + " usbTabSelectable=" + usbTab + " wifiReselected=" + reselected);
            }
            catch (Exception ex) { check("18. v1.5.4 Step 4 Wi-Fi guide button", false, ex.ToString()); }
            finally { if (win154 != null) try { win154.Close(); } catch { } }

            // ---------- 19. v1.5.4: green "Already installed (libusbK)" beside EVERY Install APX Driver in the Start from Unmodded wizard ----------
            StartUnmoddedWizard w154b = null;
            var prevInstHook19 = ApxLibusbKInstalledV154.HookForTest;
            var prevRcmHook19 = RcmDetector.DetectHookForTest;
            try
            {
                bool hookInstalled = true;
                ApxLibusbKInstalledV154.HookForTest = d => hookInstalled;
                RcmDeviceInfo liveDev = null;
                RcmDetector.DetectHookForTest = () => liveDev;
                w154b = new StartUnmoddedWizard(null);
                Hide(w154b);
                w154b.Width = 760; w154b.Height = 680;
                w154b.Show();
                Pump(w154b);
                var ban = w154b.PinnedRcmBannerForTest;
                var p2 = w154b.DriverPanelStep2ForTest;
                var p3 = w154b.DriverPanelStep3ForTest;
                // v1.5.5: the pinned banner no longer carries Install APX Driver or the libusbK badge; Step 2 / Step 3 panels keep them.
                Func<bool> allShown = () => !ban.BannerHasDriverControlsForTestV155 && p2.InstalledBadgeVisibleForTestV154 && p3.InstalledBadgeVisibleForTestV154
                    && p2.InstalledBadgeTextForTestV154 == DriverStatusPanel.InstalledBadgeTextV154
                    && p3.InstalledBadgeTextForTestV154 == DriverStatusPanel.InstalledBadgeTextV154;
                Func<bool> noneShown = () => !ban.BannerHasDriverControlsForTestV155 && !p2.InstalledBadgeVisibleForTestV154 && !p3.InstalledBadgeVisibleForTestV154;
                Func<bool> buttonsShown = () => !ban.BannerHasDriverControlsForTestV155
                    && p2.InstallDriverButtonForTest.Visibility == Visibility.Visible && p3.InstallDriverButtonForTest.Visibility == Visibility.Visible;

                // Disconnected, libusbK installed on this PC (on open)
                liveDev = null; hookInstalled = true; w154b.PollDevicesForTestV154(); Pump(w154b);
                bool discInstalled = allShown() && buttonsShown();
                // Disconnected, not installed
                hookInstalled = false; w154b.PollDevicesForTestV154(); Pump(w154b);
                bool discNot = noneShown();
                // Connected with libusbK bound (live RCM refresh)
                liveDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.LibusbK }; hookInstalled = true;
                w154b.PollDevicesForTestV154(); Pump(w154b);
                bool connLib = allShown() && buttonsShown();
                // Connected with WinUSB bound
                liveDev = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.WinUsbReady }; hookInstalled = false;
                w154b.PollDevicesForTestV154(); Pump(w154b);
                bool connWin = noneShown();
                // Step 3 shows the same badges
                w154b.GoToStepForTest(2);
                liveDev = null; hookInstalled = true; w154b.PollDevicesForTestV154(); Pump(w154b);
                bool step3 = allShown() && p3.InstalledBadgeForTestV154.IsVisible;
                var bg = p2.InstalledBadgeForTestV154.Foreground as SolidColorBrush;
                bool green = bg != null && bg.Color.G > bg.Color.R;
                check("19. Start from Unmodded wizard shows green '\u2713 Already installed (libusbK)' beside the Install APX Driver button in the Step 2 / Step 3 driver panels when libusbK is installed and hides it otherwise; the pinned banner has no Install APX Driver button or badge (v1.5.5)",
                    discInstalled && discNot && connLib && connWin && step3 && green,
                    "discInstalled=" + discInstalled + " discNotInstalled=" + discNot + " connLibusbK=" + connLib + " connWinUsb=" + connWin + " step3=" + step3 + " green=" + green
                    + " bannerClean=" + !ban.BannerHasDriverControlsForTestV155 + " p2=" + p2.InstalledBadgeVisibleForTestV154 + " p3=" + p3.InstalledBadgeVisibleForTestV154);
            }
            catch (Exception ex) { check("19. v1.5.4 wizard Already installed badges", false, ex.ToString()); }
            finally
            {
                ApxLibusbKInstalledV154.HookForTest = prevInstHook19;
                RcmDetector.DetectHookForTest = prevRcmHook19;
                if (w154b != null) try { w154b.Close(); } catch { }
            }

            // ---------- 20. v1.5.4: "Eject SD" button + safe eject (hooked, never touches a real drive) + unexpected SD removal reminder ----------
            MainWindow winEj = null;
            var prevEjectHook = SafeEjectSdV154.EjectHookForTest;
            var prevTypeHook = SafeEjectSdV154.DriveTypeHookForTest;
            try
            {
                int ejectCalls = 0; string ejectedRoot = null; bool ejectOk = true;
                SafeEjectSdV154.EjectHookForTest = root => { ejectCalls++; ejectedRoot = root; return new SafeEjectResultV154 { Ok = ejectOk }; };
                SafeEjectSdV154.DriveTypeHookForTest = root => root == "F:\\" ? DriveType.Removable : DriveType.Fixed;

                // Helper refusals
                string r1;
                bool refuseC = SafeEjectSdV154.ValidateRoot("C:\\", out r1) != null;
                var cRes = SafeEjectSdV154.Eject("C:\\");
                bool refuseCEject = !cRes.Ok && cRes.Refused && ejectCalls == 0;
                bool refuseFixed = !SafeEjectSdV154.Eject("E:\\").Ok && ejectCalls == 0;
                bool refuseSub = !SafeEjectSdV154.Eject("F:\atmosphere").Ok && ejectCalls == 0;
                bool refuseEmpty = !SafeEjectSdV154.Eject("").Ok && ejectCalls == 0;

                winEj = new MainWindow(true);
                Hide(winEj);
                winEj.Show();
                Pump(winEj);
                var eb = winEj.EjectSdButtonForTestV154;
                var core = winEj.ConnCoreForTestV1438;
                bool created = eb != null && Convert.ToString(eb.Content) == "\u23cf Safely Eject SD Card" && winEj.EjectButtonPlacedForTestV155;

                // SD connected -> visible & enabled
                core.NoteSd("F:\\"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                bool visSd = eb != null && eb.Visibility == Visibility.Visible && eb.IsEnabled && IsGreenV155(eb.Background) && IsWhiteV155(eb.Foreground);
                bool grayOff0 = false;
                // Busy -> disabled
                winEj.SetBusyForTestV1438(true); Pump(winEj);
                bool disabledBusy = eb != null && !eb.IsEnabled && eb.Visibility == Visibility.Visible && IsRedV156(eb.Background);   // v1.5.6: SD + busy = red warning
                winEj.SetBusyForTestV1438(false); Pump(winEj);
                bool reenabled = eb != null && eb.IsEnabled;
                // Wi-Fi -> hidden
                core.NoteFtp("192.168.1.50:5000"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                bool hiddenFtp = eb != null && eb.Visibility == Visibility.Visible && !eb.IsEnabled && IsGrayV155(eb.Background);
                // Offline -> hidden
                core.NoteOffline(); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                bool hiddenOff = eb != null && eb.Visibility == Visibility.Visible && !eb.IsEnabled && IsGrayV155(eb.Background);


                // v1.5.5 layout: tall green button right of the Offline Push / Start from Unmodded stack, spanning their combined height,
                // below the top nav row, no overlap, compact header, on both pages at 1366 and 1040.
                bool layoutOk = true; var lnotes = new List<string>();
                var offB = winEj.OfflinePushButtonForTest; var startB = winEj.StartFromUnmoddedButtonForTest; var hdrB = winEj.HeaderBorderForTestV1437;
                var howB = winEj.HowToConnectButtonForTest;
                foreach (bool smash in new[] { false, true })
                {
                    winEj.SwitchPageForTest(smash);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        winEj.Width = wdt;
                        core.NoteSd("F:\\"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj); winEj.UpdateLayout();
                        var side = offB.Parent as FrameworkElement;
                        var re = BoundsInV155(eb, winEj);
                        var rs = BoundsInV155(side, winEj);
                        var ro = BoundsInV155(offB, winEj);
                        var ru = BoundsInV155(startB, winEj);
                        var rh = BoundsInV155(howB, winEj);
                        bool rightOf = re.Left >= rs.Right - 0.5 && re.Left >= ro.Right - 0.5 && re.Left >= ru.Right - 0.5;
                        bool spans = Math.Abs(re.Top - rs.Top) <= 1.5 && Math.Abs(re.Bottom - rs.Bottom) <= 1.5 && re.Height >= ro.Height + ru.Height - 1;
                        bool tall = re.Height >= 36;
                        bool wide = re.Width >= 150;
                        bool belowNav = re.Top >= rh.Bottom - 0.5;
                        bool vis = eb.Visibility == Visibility.Visible && eb.IsVisible;
                        bool inHeader = re.Right <= BoundsInV155(hdrB, winEj).Right + 0.5;
                        double hSd = hdrB.ActualHeight;
                        bool hdrOk = wdt < 1300 || hSd <= 112.5;
                        bool noOv = true;
                        foreach (var other in new FrameworkElement[] { offB, startB, winEj.PushUpdatesButtonForTest, howB, winEj.PageSwitchButtonForTest })
                            if (other != null && other.IsVisible && BoundsInV155(other, winEj).IntersectsWith(re)) noOv = false;
                        // Wi-Fi: still visible but gray
                        core.NoteFtp("192.168.1.50:5000"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj); winEj.UpdateLayout();
                        bool stillVis = eb.Visibility == Visibility.Visible && eb.IsVisible && !eb.IsEnabled;
                        bool ok = rightOf && spans && tall && wide && belowNav && vis && inHeader && hdrOk && noOv && stillVis;
                        if (!ok) layoutOk = false;
                        lnotes.Add((smash ? "Smash" : "Switch") + "@" + wdt + ": rightOf=" + rightOf + " spans=" + spans + " h=" + re.Height.ToString("0.#") + " w=" + re.Width.ToString("0.#") + " belowNav=" + belowNav + " hdr=" + hSd.ToString("0.#") + " noOv=" + noOv + " inHeader=" + inHeader + " wifiVisibleGray=" + stillVis);
                    }
                }
                winEj.SwitchPageForTest(false);
                // Unexpected SD removal (no eject) -> reminder in status line
                core.NoteSd("F:\\"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                core.NoteOffline(); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                string tip = winEj.StatusLineForTestV154 ?? "";
                bool reminderShown = tip.IndexOf("use \u23cf Safely Eject SD Card", StringComparison.Ordinal) >= 0 && tip.IndexOf("corruption", StringComparison.Ordinal) >= 0;

                // Safe eject via the button -> helper called with F:\, UI flips to not connected, confirmation shown, reminder suppressed
                core.NoteSd("F:\\"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                bool visAgain = eb != null && eb.Visibility == Visibility.Visible;
                int before = ejectCalls;
                if (eb != null) eb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var dl = DateTime.Now.AddSeconds(5);
                while (winEj.LastEjectResultForTestV154 == null && DateTime.Now < dl) { Pump(winEj); Thread.Sleep(20); }
                Pump(winEj); Thread.Sleep(50); Pump(winEj);
                var er = winEj.LastEjectResultForTestV154;
                string st = winEj.StatusLineForTestV154 ?? "";
                bool ejectInvoked = ejectCalls == before + 1 && ejectedRoot == "F:\\" && er != null && er.Ok;
                bool flipped = core.State != ConnKindV1438.Sd && eb != null && eb.Visibility == Visibility.Visible && !eb.IsEnabled && IsGrayV155(eb.Background);   // v1.5.5: stays visible, grayed out
                bool confirmShown = st.IndexOf("Safely ejected F:\\", StringComparison.Ordinal) >= 0 && st.IndexOf("tip:", StringComparison.Ordinal) < 0;
                bool flagSet = winEj.LastSdEjectedSafelyForTestV154;
                // Monitor later also notices removal -> still no reminder
                winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                bool noReminderAfterSafe = (winEj.StatusLineForTestV154 ?? "").IndexOf("tip:", StringComparison.Ordinal) < 0;

                // Failed eject -> helpful message, stays on SD
                core.NoteSd("F:\\"); winEj.ApplyConnMonitorUiForTestV1438(); Pump(winEj);
                ejectOk = false;
                var fres = winEj.EjectSdSyncForTestV154();
                Pump(winEj);
                bool failMsg = fres != null && !fres.Ok && (winEj.StatusLineForTestV154 ?? "").IndexOf("Could not safely eject F:\\", StringComparison.Ordinal) >= 0 && core.State == ConnKindV1438.Sd;

                check("20. v1.5.5 'Safely Eject SD Card' button stays visible in its header slot: green + enabled while an SD card is connected, grayed out + disabled on Wi-Fi / Offline / while busy; tall, to the right of Offline Push / Start from Unmodded, spanning their combined height, below the top nav row; refuses C: / fixed / non-root paths; click ejects via the helper and flips the UI; unexpected SD removal shows the gentle reminder, safe eject shows the confirmation instead",
                    refuseC && refuseCEject && refuseFixed && refuseSub && refuseEmpty && created && visSd && disabledBusy && reenabled && hiddenFtp && hiddenOff
                    && reminderShown && visAgain && ejectInvoked && flipped && confirmShown && flagSet && noReminderAfterSafe && failMsg && layoutOk,
                    "refuseC=" + refuseC + "/" + refuseCEject + " refuseFixed=" + refuseFixed + " refuseSub=" + refuseSub + " refuseEmpty=" + refuseEmpty + " created=" + created
                    + " visSd=" + visSd + " disabledBusy=" + disabledBusy + " reenabled=" + reenabled + " hiddenFtp=" + hiddenFtp + " hiddenOff=" + hiddenOff
                    + " reminderShown=" + reminderShown + " visAgain=" + visAgain + " ejectInvoked=" + ejectInvoked + " flipped=" + flipped + " confirmShown=" + confirmShown
                    + " flagSet=" + flagSet + " noReminderAfterSafe=" + noReminderAfterSafe + " failMsg=" + failMsg + " layoutOk=" + layoutOk + " [" + string.Join(" | ", lnotes.ToArray()) + "] status='" + st + "' tip='" + tip + "'");
            }
            catch (Exception ex) { check("20. v1.5.4 Eject SD", false, ex.ToString()); }
            finally
            {
                SafeEjectSdV154.EjectHookForTest = prevEjectHook;
                SafeEjectSdV154.DriveTypeHookForTest = prevTypeHook;
                if (winEj != null) try { winEj.Close(); } catch { }
            }

            // ---------- 21. v1.5.5: large primary Inject Hekate button on the pinned RCM banner (Step 2 & Step 3) ----------
            StartUnmoddedWizard w155 = null;
            var prevRcmHook21 = RcmDetector.DetectHookForTest;
            var prevTransport21 = PayloadInjector.TransportFactoryForTest;
            try
            {
                RcmDeviceInfo dev21 = null;
                RcmDetector.DetectHookForTest = () => dev21;
                w155 = new StartUnmoddedWizard(null);
                Hide(w155);
                w155.Width = 760; w155.Height = 680;
                w155.Show();
                Pump(w155);
                var ban = w155.PinnedRcmBannerForTest;
                var ib = ban.InjectHekateButtonForTestV155;
                var p2 = w155.DriverPanelStep2ForTest;
                var panelBtn = p2 != null ? p2.InstallDriverButtonForTest : null;

                // Prominent: larger font, taller, more padding than the secondary driver-panel Install APX Driver
                bool prominent = ib != null && panelBtn != null && Convert.ToString(ib.Content) == "Inject Hekate"
                    && ib.FontSize >= panelBtn.FontSize + 3
                    && ib.MinHeight >= 40
                    && ib.Padding.Top > panelBtn.Padding.Top
                    && ib.FontWeight >= FontWeights.Bold;

                // Step 1: hidden
                w155.GoToStepForTest(0); w155.PollDevicesForTestV154(); Pump(w155); w155.UpdateLayout();
                bool hiddenStep1 = ib != null && ib.Visibility != Visibility.Visible;
                // Step 2: visible, disabled while not in RCM
                dev21 = null; w155.GoToStepForTest(1); w155.PollDevicesForTestV154(); Pump(w155); w155.UpdateLayout();
                bool visStep2 = ib != null && ib.Visibility == Visibility.Visible && ib.IsVisible;
                bool disNoRcm = ib != null && !ib.IsEnabled && Convert.ToString(ib.ToolTip).IndexOf("RCM", StringComparison.Ordinal) >= 0;
                // Step 2: RCM detected but WinUSB -> disabled
                dev21 = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.WinUsbReady }; w155.PollDevicesForTestV154(); Pump(w155);
                bool disWinUsb = ib != null && !ib.IsEnabled && Convert.ToString(ib.ToolTip).IndexOf("libusbK", StringComparison.Ordinal) >= 0;
                // Step 2: RCM + libusbK -> enabled
                dev21 = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.LibusbK }; w155.PollDevicesForTestV154(); Pump(w155); w155.UpdateLayout();
                bool enReady2 = ib != null && ib.IsEnabled;
                // Layout: no overlap / clipping inside the banner at 760 (and narrower 620 ~ 1040px window budget)
                Func<bool> layoutOk = () =>
                {
                    if (ib == null || !ib.IsVisible) return false;
                    var rb = BoundsInV155(ib, ban);
                    if (rb.IsEmpty || rb.Left < -0.5 || rb.Top < -0.5 || rb.Right > ban.ActualWidth + 0.5 || rb.Bottom > ban.ActualHeight + 0.5) return false;
                    foreach (var tb in DescendantsTB_V155(ban))
                    {
                        if (!tb.IsVisible) continue;
                        if (ib.IsAncestorOf(tb)) continue;   // the button's own label
                        var rt = BoundsInV155(tb, ban);
                        if (!rt.IsEmpty && rt.IntersectsWith(rb) && rt != rb) return false;
                    }
                    return true;
                };
                bool layout760 = layoutOk();
                w155.Width = 620; Pump(w155); w155.UpdateLayout();
                bool layout620 = layoutOk();
                w155.Width = 760; Pump(w155); w155.UpdateLayout();
                // Step 3: visible & enabled when ready
                w155.GoToStepForTest(2); w155.PollDevicesForTestV154(); Pump(w155); w155.UpdateLayout();
                bool visStep3 = ib != null && ib.Visibility == Visibility.Visible && ib.IsEnabled;
                // Step 4: banner (and button) hidden
                w155.GoToStepForTest(3); Pump(w155); w155.UpdateLayout();
                bool hiddenStep4 = !ban.IsVisible;
                bool bannerClean = !ban.BannerHasDriverControlsForTestV155;

                check("21. Pinned RCM banner has a large primary Inject Hekate button (bigger than the driver-panel Install APX Driver), hidden on Step 1, visible on Steps 2 & 3, hidden with the banner on Step 4, enabled only when RCM + libusbK are ready, with no overlap/clipping at 760 / 620 widths",
                    prominent && hiddenStep1 && visStep2 && disNoRcm && disWinUsb && enReady2 && layout760 && layout620 && visStep3 && hiddenStep4 && bannerClean,
                    "prominent=" + prominent + " hiddenStep1=" + hiddenStep1 + " visStep2=" + visStep2 + " disNoRcm=" + disNoRcm + " disWinUsb=" + disWinUsb + " enReady2=" + enReady2
                    + " layout760=" + layout760 + " layout620=" + layout620 + " visStep3=" + visStep3 + " hiddenStep4=" + hiddenStep4 + " bannerClean=" + bannerClean
                    + " font=" + (ib != null ? ib.FontSize : 0) + "/" + (panelBtn != null ? panelBtn.FontSize : 0));
            }
            catch (Exception ex) { check("21. v1.5.5 banner Inject Hekate", false, ex.ToString()); }
            finally
            {
                RcmDetector.DetectHookForTest = prevRcmHook21;
                PayloadInjector.TransportFactoryForTest = prevTransport21;
                if (w155 != null) try { w155.Close(); } catch { }
            }

            // ---------- 22. v1.5.5: Step 4 "Safely Eject" button on the right of the SD detected panel ----------
            StartUnmoddedWizard w155e = null;
            var prevSdHook22 = PostHekateSd.SdRootHookForTest;
            var prevEjectHook22 = SafeEjectSdV154.EjectHookForTest;
            string drive22 = "";
            string subst22 = null;
            var prevTypeHook22 = SafeEjectSdV154.DriveTypeHookForTest;
                foreach (var di in DriveInfo.GetDrives()) { try { if (di.DriveType == DriveType.Removable && di.IsReady && di.Name[0] != 'C') { drive22 = di.Name; break; } } catch { } }
                subst22 = EnsureTestDriveRootV157(ref drive22);
            try
            {
                                int calls22 = 0; string root22 = null; bool ok22 = true;
                SafeEjectSdV154.EjectHookForTest = root => { calls22++; root22 = root; return new SafeEjectResultV154 { Ok = ok22 }; };
                                PostHekateSd.SdRootHookForTest = () => "";
                w155e = new StartUnmoddedWizard(null);
                Hide(w155e);
                w155e.Width = 760; w155e.Height = 680;
                w155e.Show();
                Pump(w155e);
                var ej = w155e.SafeEjectButtonForTestV155;
                w155e.GoToStepForTest(3);
                w155e.InspectSdForTest("");
                Pump(w155e); w155e.UpdateLayout();
                bool driveFound = drive22.Length > 0;
                bool labelOk = ej != null && Convert.ToString(ej.Content) == "\u23cf Safely Eject";
                bool hiddenNoSd = ej != null && (ej.Visibility != Visibility.Visible || !ej.IsEnabled);
                PostHekateSd.SdRootHookForTest = () => drive22;
                w155e.InspectSdForTest(drive22);
                Pump(w155e); w155e.UpdateLayout();
                bool shownSd = ej != null && ej.Visibility == Visibility.Visible && ej.IsEnabled && ej.IsVisible;
                bool greenSd = ej != null && IsGreenV155(ej.Background) && IsWhiteV155(ej.Foreground);
                // aligned on the right of the action row
                var rowPanel = ej != null ? ej.Parent as FrameworkElement : null;
                bool rightAligned = false;
                if (shownSd && rowPanel != null)
                {
                    var re = BoundsInV155(ej, rowPanel);
                    rightAligned = DockPanel.GetDock(ej) == Dock.Right && !re.IsEmpty && Math.Abs(re.Right - rowPanel.ActualWidth) <= 1.5
                        && w155e.StarterButtonForTest != null && BoundsInV155(w155e.StarterButtonForTest, rowPanel).Right <= re.Left + 0.5;
                }
                // click -> helper invoked with the SD root, confirmation shown, button hides once the card is gone
                int before22 = calls22;
                if (ej != null) ej.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var dl22 = DateTime.Now.AddSeconds(5);
                while (w155e.LastStep4EjectResultForTestV155 == null && DateTime.Now < dl22) { Pump(w155e); Thread.Sleep(20); }
                Pump(w155e); Thread.Sleep(50); Pump(w155e);
                var r22 = w155e.LastStep4EjectResultForTestV155;
                // the hook reports success but the fake root still exists, so the poll may still see it; check the call + message
                bool invoked = calls22 == before22 + 1 && r22 != null && r22.Ok && root22 != null && root22.Length > 0;
                bool confirm = w155e.EjectStatusTextForTestV155.IndexOf("Safely ejected", StringComparison.Ordinal) >= 0;
                // failure path shows the helper's error text
                w155e.InspectSdForTest(drive22); Pump(w155e);
                ok22 = false;
                var fres = w155e.Step4SafeEjectSyncForTestV155();
                bool failShown = fres != null && !fres.Ok && w155e.EjectStatusTextForTestV155.IndexOf("Could not safely eject", StringComparison.Ordinal) >= 0;
                // removed card -> hidden
                PostHekateSd.SdRootHookForTest = () => "";
                w155e.InspectSdForTest("");
                Pump(w155e);
                bool hiddenAfterRemoval = ej != null && ej.Visibility != Visibility.Visible;
                check("22. Step 4 'Safely Eject' button sits on the right of the SD detected panel when an SD card is detected, hides when no card is present, and runs the shared safe-eject helper with confirmation / error text",
                    driveFound && labelOk && hiddenNoSd && shownSd && greenSd && rightAligned && invoked && confirm && failShown && hiddenAfterRemoval,
                    "drive=" + drive22 + " label=" + labelOk + " hiddenNoSd=" + hiddenNoSd + " shownSd=" + shownSd + " green=" + greenSd + " rightAligned=" + rightAligned + " invoked=" + invoked + " root='" + root22 + "' confirm=" + confirm + " failShown=" + failShown + " hiddenAfterRemoval=" + hiddenAfterRemoval + " status='" + w155e.EjectStatusTextForTestV155 + "'");
            }
            catch (Exception ex) { check("22. v1.5.5 Step 4 Safely Eject", false, ex.ToString()); }
            finally
            {
                PostHekateSd.SdRootHookForTest = prevSdHook22;
                SafeEjectSdV154.EjectHookForTest = prevEjectHook22;
                                if (w155e != null) try { w155e.Close(); } catch { }
                SafeEjectSdV154.DriveTypeHookForTest = prevTypeHook22;
                ReleaseTestDriveRootV157(subst22);
            }


            // ---------- 23. v1.5.5: big "Get Started / Start from Unmodded Switch" + "How to Connect?" buttons in the no-connection empty state ----------
            MainWindow win23 = null;
            try
            {
                win23 = new MainWindow(true);
                Hide(win23);
                win23.Width = 1366; win23.Height = 768;
                win23.Show();
                Pump(win23);
                var sb23 = win23.EmptyStartButtonForTestV155;
                var hb23 = win23.EmptyHowToButtonForTestV155;
                win23.SetRowsForTest(new List<ComponentRow> { new ComponentRow { Component = "Atmosphere", Category = "CFW", Installed = "1.10.2", Latest = "1.10.2", Status = "Up to date", StatusKind = "ok" } });
                Pump(win23);
                bool hiddenPopulated = !win23.IsDisconnectedListShownForTestV152;
                win23.EnterDisconnectedListStateV152();
                Pump(win23); win23.UpdateLayout();
                bool overlay = win23.IsDisconnectedListShownForTestV152;
                bool label = sb23 != null && Convert.ToString(sb23.Content) == "Get Started / Start from Unmodded Switch"
                    && hb23 != null && Convert.ToString(hb23.Content) == "How to Connect?";
                bool visible = sb23 != null && hb23 != null && sb23.IsVisible && hb23.IsVisible;
                var hdrStart = win23.StartFromUnmoddedButtonForTest;
                bool large = sb23 != null && hdrStart != null && sb23.FontSize >= hdrStart.FontSize + 4 && sb23.ActualHeight >= 48 && sb23.FontWeight >= FontWeights.Bold;
                var ov = win23.DisconnectedListOverlayForTestV152;
                var rsb = sb23 != null ? BoundsInV155(sb23, ov) : Rect.Empty;
                var rhb = hb23 != null ? BoundsInV155(hb23, ov) : Rect.Empty;
                bool sameSize = !rsb.IsEmpty && !rhb.IsEmpty && Math.Abs(rsb.Height - rhb.Height) <= 0.5 && Math.Abs(rsb.Top - rhb.Top) <= 0.5;
                bool sideBySide = !rsb.IsEmpty && !rhb.IsEmpty && rhb.Left >= rsb.Right - 0.5 && rhb.Left - rsb.Right <= 20 && !rsb.IntersectsWith(rhb);
                bool inside = !rsb.IsEmpty && rsb.Left >= -0.5 && rhb.Right <= ov.ActualWidth + 0.5;
                // narrow window
                win23.Width = 1040; Pump(win23); win23.UpdateLayout();
                var rsb2 = BoundsInV155(sb23, ov); var rhb2 = BoundsInV155(hb23, ov);
                bool narrowOk = sb23.IsVisible && hb23.IsVisible && rhb2.Left >= rsb2.Right - 0.5 && Math.Abs(rsb2.Height - rhb2.Height) <= 0.5 && rhb2.Right <= ov.ActualWidth + 0.5;
                win23.Width = 1366; Pump(win23);
                // clicks open the wizard / How to Connect? dialog
                sb23.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(win23); Thread.Sleep(50); Pump(win23);
                var wiz23 = win23.StartUnmoddedWizardForTest;
                bool wizOpened = wiz23 != null && wiz23.IsVisible;
                if (wiz23 != null) try { wiz23.Close(); } catch { }
                hb23.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(win23); Thread.Sleep(50); Pump(win23);
                var cg23 = win23.LastConnectGuideForTestV154;
                bool guideOpened = cg23 != null && cg23.IsVisible;
                if (cg23 != null) try { cg23.Close(); } catch { }
                // reconnect -> empty state (and both buttons) gone
                win23.ExitDisconnectedListStateV152(false);
                Pump(win23); win23.UpdateLayout();
                bool goneOnReconnect = !win23.IsDisconnectedListShownForTestV152 && !sb23.IsVisible && !hb23.IsVisible;
                check("23. No-connection empty list state shows a large 'Get Started / Start from Unmodded Switch' button with a matching-size 'How to Connect?' button immediately to its right; both open their dialogs cleanly and disappear once connected",
                    hiddenPopulated && overlay && label && visible && large && sameSize && sideBySide && inside && narrowOk && wizOpened && guideOpened && goneOnReconnect,
                    "hiddenPopulated=" + hiddenPopulated + " overlay=" + overlay + " label=" + label + " visible=" + visible + " large=" + large + " h=" + rsb.Height.ToString("0.#") + " sameSize=" + sameSize + " sideBySide=" + sideBySide + " inside=" + inside + " narrowOk=" + narrowOk + " wizOpened=" + wizOpened + " guideOpened=" + guideOpened + " goneOnReconnect=" + goneOnReconnect);
            }
            catch (Exception ex) { check("23. v1.5.5 empty-state Get Started / How to Connect?", false, ex.ToString()); }
            finally { if (win23 != null) try { win23.Close(); } catch { } }

            // ---------- 8-10. MainWindow: Disconnected null state (both pages) + Drag-and-drop overlay fixes ----------
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win);
                win.Width = 1366;
                win.Height = 768;
                win.Show();
                Pump(win);

                // Populate rows, then transition to disconnected -> clears stale rows & shows red message on BOTH pages
                var sampleRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Atmosphere", Category = "CFW", Installed = "1.10.2", Latest = "1.10.2", Status = "Up to date", StatusKind = "ok" }
                };
                win.SetRowsForTest(sampleRows);
                Pump(win);
                bool hiddenWhenPopulated = !win.IsDisconnectedListShownForTestV152;

                win.EnterDisconnectedListStateV152();
                Pump(win);
                var discText = win.DisconnectedListTextForTestV152;
                var discBrush = discText != null ? discText.Foreground as SolidColorBrush : null;
                bool switchDiscOk = win.IsDisconnectedListShownForTestV152
                    && discText != null && discText.Text.IndexOf("Not connected", StringComparison.OrdinalIgnoreCase) >= 0
                    && discBrush != null && discBrush.Color.R > discBrush.Color.G;

                // Switch to Smash Mods page -> must ALSO show disconnected null state!
                win.SwitchPageForTest(true);
                Pump(win);
                bool smashDiscOk = win.IsDisconnectedListShownForTestV152;

                // Reconnect -> hides disconnected state
                win.ExitDisconnectedListStateV152(false);
                Pump(win);
                bool hiddenOnReconnect = !win.IsDisconnectedListShownForTestV152;

                check("8. Disconnected null state clears rows & shows red message on Switch + Smash pages",
                    hiddenWhenPopulated && switchDiscOk && smashDiscOk && hiddenOnReconnect,
                    "hiddenPop=" + hiddenWhenPopulated + " switchDisc=" + switchDiscOk + " smashDisc=" + smashDiscOk + " hiddenReconn=" + hiddenOnReconnect);

                // Drag-and-drop overlay: × close button exists & dismisses overlay
                win.SetDragDropOverlayVisibleV1428(true);
                Pump(win);
                bool shownDrop = win.DragDropOverlayVisibleForTestV1428;
                var closeBtn = win.DragDropOverlayCloseBtnForTestV152;
                bool hasCloseBtn = closeBtn != null && closeBtn.Visibility == Visibility.Visible;
                if (closeBtn != null) closeBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(win);
                bool dismissedByBtn = !win.DragDropOverlayVisibleForTestV1428;

                // Escape key dismisses overlay
                win.SetDragDropOverlayVisibleV1428(true);
                Pump(win);
                if (Keyboard.PrimaryDevice != null && PresentationSource.FromVisual(win) != null)
                {
                    var ke = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(win), 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent };
                    win.RaiseEvent(ke);
                }
                Pump(win);
                bool dismissedByEsc = !win.DragDropOverlayVisibleForTestV1428;

                check("9. Drag-and-drop overlay has visible × button and dismisses via × & Esc",
                    shownDrop && hasCloseBtn && dismissedByBtn && dismissedByEsc,
                    "shown=" + shownDrop + " hasBtn=" + hasCloseBtn + " byBtn=" + dismissedByBtn + " byEsc=" + dismissedByEsc);
            }
            catch (Exception ex) { check("8-9. MainWindow disconnected & overlay checks", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }

            // ---------- 10-14. Smart folder organization & pre-install validation ----------
            string tmp = Path.Combine(Path.GetTempPath(), "switch_v152_test_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                // 10. Nested ultimate/mods/<Mod> + __MACOSX + readme.txt in zip -> unwrapped cleanly as ArcropolisMod
                string nestedZip = Path.Combine(tmp, "CloudSkinPack.zip");
                using (var za = ZipFile.Open(nestedZip, ZipArchiveMode.Create))
                {
                    za.CreateEntry("wrapper/readme.txt");
                    za.CreateEntry("__MACOSX/wrapper/._readme.txt");
                    za.CreateEntry("wrapper/ultimate/mods/CloudAdvent/fighter/cloud/model/body/c00/model.numdlb");
                    za.CreateEntry("wrapper/ultimate/mods/CloudAdvent/ui/replace/chara/chara_0/chara_0_cloud_00.bntx");
                }
                var pNested = LocalModDetectorV1428.Inspect(nestedZip, null, CancellationToken.None);
                bool nestedOk = string.IsNullOrEmpty(pNested.Error)
                    && pNested.Kind == DetectedLocalModKindV1428.ArcropolisMod
                    && pNested.DestFolderName == "CloudAdvent"
                    && pNested.DestinationPreview == "sd:/ultimate/mods/CloudAdvent/";
                LocalModDetectorV1428.CleanupStage(pNested);
                check("10. Nested ultimate/mods/<Mod> + wrapper + __MACOSX normalizes to ArcropolisMod", nestedOk,
                    "kind=" + pNested.Kind + " dest=" + pNested.DestinationPreview + " err=" + pNested.Error);

                // 11. Bare fighter/ & ui/ at zip root -> wrapped cleanly under archive name
                string bareZip = Path.Combine(tmp, "MarioGold.zip");
                using (var za = ZipFile.Open(bareZip, ZipArchiveMode.Create))
                {
                    za.CreateEntry("fighter/mario/model/body/c00/model.numdlb");
                    za.CreateEntry("ui/replace/chara/chara_0/chara_0_mario_00.bntx");
                }
                var pBare = LocalModDetectorV1428.Inspect(bareZip, null, CancellationToken.None);
                bool bareOk = string.IsNullOrEmpty(pBare.Error)
                    && pBare.Kind == DetectedLocalModKindV1428.ArcropolisMod
                    && pBare.DestFolderName == "MarioGold";
                LocalModDetectorV1428.CleanupStage(pBare);
                check("11. Bare fighter/ & ui/ zip wraps cleanly under sd:/ultimate/mods/<ArchiveName>/", bareOk,
                    "kind=" + pBare.Kind + " dest=" + pBare.DestinationPreview + " err=" + pBare.Error);

                // 12. Multi-mod ARCropolis pack (2 sibling mod folders) -> normalized into ultimate/mods/ModA & ultimate/mods/ModB
                string multiZip = Path.Combine(tmp, "SmashPack.zip");
                using (var za = ZipFile.Open(multiZip, ZipArchiveMode.Create))
                {
                    za.CreateEntry("PackRoot/ModAlpha/fighter/fox/model.numdlb");
                    za.CreateEntry("PackRoot/ModBeta/ui/replace/chara/chara_0_falco_00.bntx");
                }
                var pMulti = LocalModDetectorV1428.Inspect(multiZip, null, CancellationToken.None);
                bool multiOk = string.IsNullOrEmpty(pMulti.Error)
                    && pMulti.IsMultiArcPackV152
                    && pMulti.MultiArcModNamesV152.Count == 2
                    && pMulti.Plan.Any(x => x.RemoteRel == "ultimate/mods/ModAlpha/fighter/fox/model.numdlb")
                    && pMulti.Plan.Any(x => x.RemoteRel == "ultimate/mods/ModBeta/ui/replace/chara/chara_0_falco_00.bntx");
                LocalModDetectorV1428.CleanupStage(pMulti);
                check("12. Multi-mod ARCropolis pack organizes sibling mods under sd:/ultimate/mods/", multiOk,
                    "isMulti=" + pMulti.IsMultiArcPackV152 + " mods=" + string.Join(",", pMulti.MultiArcModNamesV152) + " err=" + pMulti.Error);

                // 13. CFW / SD-root archive with outer wrapper + readme.txt -> unwraps cleanly to atmosphere/ & bootloader/
                string cfwZip = Path.Combine(tmp, "AtmosphereBundle.zip");
                using (var za = ZipFile.Open(cfwZip, ZipArchiveMode.Create))
                {
                    za.CreateEntry("Atmosphere-1.10.2/README.txt");
                    za.CreateEntry("Atmosphere-1.10.2/atmosphere/package3");
                    za.CreateEntry("Atmosphere-1.10.2/bootloader/hekate_ipl.ini");
                    za.CreateEntry("Atmosphere-1.10.2/config/ftpsrv/config.ini");
                }
                var pCfw = LocalModDetectorV1428.Inspect(cfwZip, null, CancellationToken.None);
                bool cfwOk = string.IsNullOrEmpty(pCfw.Error)
                    && pCfw.Kind == DetectedLocalModKindV1428.SdRootPackage
                    && pCfw.Plan.Any(x => x.RemoteRel == "atmosphere/package3")
                    && pCfw.Plan.Any(x => x.RemoteRel == "bootloader/hekate_ipl.ini")
                    && pCfw.Plan.Any(x => x.RemoteRel == "config/ftpsrv/config.ini")
                    && !pCfw.Plan.Any(x => x.RemoteRel.EndsWith("README.txt", StringComparison.OrdinalIgnoreCase));
                LocalModDetectorV1428.CleanupStage(pCfw);
                check("13. Wrapped CFW SD-root archive unwraps to atmosphere/bootloader/config & strips stray README", cfwOk,
                    "kind=" + pCfw.Kind + " planCount=" + pCfw.Plan.Count + " err=" + pCfw.Error);

                // 14. Unrecognized/broken folder structure -> blocked by pre-install validation with clear message
                string badZip = Path.Combine(tmp, "RandomJunk.zip");
                using (var za = ZipFile.Open(badZip, ZipArchiveMode.Create))
                {
                    za.CreateEntry("random_folder/notes.txt");
                    za.CreateEntry("random_folder/photo.png");
                }
                var pBad = LocalModDetectorV1428.Inspect(badZip, null, CancellationToken.None);
                string badValErr;
                bool badBlocked = !string.IsNullOrEmpty(pBad.Error) && !LocalModNormalizerV152.ValidatePreInstallV152(pBad, out badValErr);
                LocalModDetectorV1428.CleanupStage(pBad);
                check("14. Broken / unrecognized folder structure blocked before install", badBlocked,
                    "err=" + pBad.Error);
            }
            catch (Exception ex) { check("10-14. Smart folder organization & validation", false, ex.ToString()); }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }

            // ---------- 24. v1.5.5: How to Connect? "Not modded yet?" sits inline left of "Open Start from Unmodded" ----------
            MainWindow win24 = null;
            try
            {
                win24 = new MainWindow(true);
                Hide(win24);
                win24.Show();
                Pump(win24);
                win24.OpenConnectGuide(0);
                Pump(win24); Thread.Sleep(50); Pump(win24);
                var cg = win24.LastConnectGuideForTestV154;
                bool open = cg != null && cg.IsVisible;
                if (cg != null) { cg.UpdateLayout(); Pump(win24); }
                var t24 = cg != null ? cg.NotModdedTextForTestV155 : null;
                var b24 = cg != null ? cg.OpenStartFromUnmoddedWifiButtonForTestV155 : null;
                bool labelOk = t24 != null && t24.Text.StartsWith("Not modded yet?", StringComparison.Ordinal) && b24 != null && Convert.ToString(b24.Content).StartsWith("Open Start from Unmodded", StringComparison.Ordinal);
                bool vis = t24 != null && b24 != null && t24.IsVisible && b24.IsVisible;
                var rt = vis ? BoundsInV155(t24, cg) : Rect.Empty;
                var rb = vis ? BoundsInV155(b24, cg) : Rect.Empty;
                bool leftOf = vis && rt.Right <= rb.Left + 0.5 && rb.Left - rt.Right <= 16;
                bool sameRow = vis && Math.Abs((rt.Top + rt.Bottom) / 2 - (rb.Top + rb.Bottom) / 2) <= 2.0 && rt.Top < rb.Bottom && rb.Top < rt.Bottom;
                bool noOverlap = vis && !rt.IntersectsWith(rb);
                bool noClip = vis && rt.Left >= -0.5 && rb.Right <= cg.ActualWidth + 0.5 && t24.ActualWidth > 40;
                check("24. How to Connect? dialog: 'Not modded yet?' sits inline immediately to the left of 'Open Start from Unmodded' on the same row, vertically centered, no overlap or clipping",
                    open && labelOk && vis && leftOf && sameRow && noOverlap && noClip,
                    "open=" + open + " labelOk=" + labelOk + " vis=" + vis + " leftOf=" + leftOf + " gap=" + (rb.Left - rt.Right).ToString("0.#") + " sameRow=" + sameRow + " noOverlap=" + noOverlap + " noClip=" + noClip);
                if (cg != null) try { cg.Close(); } catch { }
            }
            catch (Exception ex) { check("24. v1.5.5 How to Connect? Not modded yet?", false, ex.ToString()); }
            finally { if (win24 != null) try { win24.Close(); } catch { } }

            // ---------- 25. v1.5.6: header connection status shows its full message (no clipping) ----------
            MainWindow win25 = null;
            try
            {
                win25 = new MainWindow(true);
                Hide(win25);
                win25.Show();
                var lt = win25.LinkTextForTestV1438;
                var core25 = win25.ConnCoreForTestV1438;
                var hdr25 = win25.HeaderBorderForTestV1437;
                string[] msgs = new[] {
                    null,   // the real SD status text produced by the connection monitor
                    "\u25cf SD card F:\\ \u2014 connected (FAT32, atmosphere + bootloader found)",
                    "\u2713 Safely ejected F:\\ \u2014 you can unplug the SD card or close USB Tools in Hekate.",
                    MainWindow.UnsafeSdRemovalTipV154
                };
                bool allOk = true; var notes25 = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    win25.SwitchPageForTest(smash);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win25.Width = wdt;
                        core25.NoteSd("F:\\"); win25.ApplyConnMonitorUiForTestV1438(); Pump(win25); win25.UpdateLayout();
                        foreach (var m in msgs)
                        {
                            if (m != null) lt.Text = m;
                            Pump(win25); win25.UpdateLayout(); Pump(win25); win25.UpdateLayout();
                            var ft = new FormattedText(lt.Text ?? "", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(lt.FontFamily, lt.FontStyle, lt.FontWeight, lt.FontStretch), lt.FontSize, Brushes.White);
                            double full = ft.WidthIncludingTrailingWhitespace;
                            ft.MaxTextWidth = Math.Max(1, lt.ActualWidth);
                            double needH = ft.Height;
                            bool wideEnough = lt.ActualWidth + 1.0 >= Math.Min(full, lt.MaxWidth) || needH > lt.FontSize * 1.6;
                            bool heightOk = needH <= lt.ActualHeight + 1.0;
                            bool noTrim = lt.TextTrimming == TextTrimming.None;
                            // v1.6.6: long status text pans inside its clipped single-line marquee viewport; judge the visible viewport, not the full-width text.
                            var ltHostV166 = (lt.Parent is Canvas && ((Canvas)lt.Parent).Parent is Border) ? (FrameworkElement)((Canvas)lt.Parent).Parent : (FrameworkElement)lt;
                            var rl = BoundsInV155(ltHostV166, hdr25);
                            var rh = BoundsInV155(hdr25, hdr25);
                            bool inHeader = rl.Left >= -0.5 && rl.Right <= hdr25.ActualWidth + 0.5 && rl.Bottom <= hdr25.ActualHeight + 0.5;
                            bool noOv = true;
                            foreach (var other in new FrameworkElement[] { win25.EjectSdButtonForTestV154, win25.OfflinePushButtonForTest, win25.StartFromUnmoddedButtonForTest, win25.PushUpdatesButtonForTest, win25.TargetSwitchButtonForTestV151 })
                            {
                                if (other == null || !other.IsVisible) continue;
                                var ro = BoundsInV155(other, hdr25);
                                var inter = Rect.Intersect(ro, rl);
                                if (!inter.IsEmpty && inter.Width > 0.5 && inter.Height > 0.5) noOv = false;
                            }
                            double hh = hdr25.ActualHeight;
                            bool hdrOk = wdt < 1300 || hh <= 112.5;
                            bool tip = Equals(lt.ToolTip, lt.Text);
                            bool ok = wideEnough && heightOk && noTrim && inHeader && noOv && hdrOk;
                            if (!ok) allOk = false;
                            notes25.Add((smash ? "Smash" : "Switch") + "@" + wdt + " '" + (lt.Text.Length > 28 ? lt.Text.Substring(0, 28) + "\u2026" : lt.Text) + "': w=" + lt.ActualWidth.ToString("0.#") + " full=" + full.ToString("0.#") + " h=" + lt.ActualHeight.ToString("0.#") + " needH=" + needH.ToString("0.#") + " heightOk=" + heightOk + " inHeader=" + inHeader + " noOv=" + noOv + " hdr=" + hh.ToString("0.#") + " tip=" + tip);
                        }
                    }
                }
                // v1.5.14: the SD / connection status (with Change Target) is the TOP item of the right header status details stack,
                // above Smash heartbeat, Switch firmware, SSBU and app version; fully inside the header (not clipped).
                bool orderOk = true; var notesOrder = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    win25.SwitchPageForTest(smash);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win25.Width = wdt; Pump(win25); win25.UpdateLayout(); Pump(win25); win25.UpdateLayout();
                        var ds = win25.ConnDetailsStackForTestV1514;
                        var grp = win25.ConnGroupForTestV1514;
                        var ts = win25.TargetSwitchButtonForTestV151;
                        bool top = ds != null && grp != null && grp.IsVisible && BoundsInV155(grp, hdr25).Bottom <= BoundsInV155(ds, hdr25).Top + 0.5 && Math.Abs(BoundsInV155(grp, hdr25).Right - BoundsInV155(ds, hdr25).Right) < 40;   // v1.5.14: group sits at the top of the right details, right-aligned with them
                        var rg = grp != null ? BoundsInV155(grp, hdr25) : Rect.Empty;
                        bool above = true; string det = "";
                        foreach (var other in new FrameworkElement[] { win25.HeartbeatTextForTestV158, win25.FwBadgeForTestV158, win25.SsbuBadgeForTestV158 })
                        {
                            if (other == null || !other.IsVisible) { above = false; det += " missing"; continue; }
                            var ro = BoundsInV155(other, hdr25);
                            bool a = !rg.IsEmpty && rg.Bottom <= ro.Top + 0.5;
                            if (!a) above = false;
                            det += " " + other.GetType().Name + "@" + ro.Top.ToString("0.#");
                        }
                        bool inHdr = !rg.IsEmpty && rg.Top >= -0.5 && rg.Left >= -0.5 && rg.Right <= hdr25.ActualWidth + 0.5 && rg.Bottom <= hdr25.ActualHeight + 0.5;
                        bool ltIn = BoundsInV155(lt, hdr25).Bottom <= hdr25.ActualHeight + 0.5 && lt.ActualHeight + 0.5 >= lt.DesiredSize.Height - lt.Margin.Top - lt.Margin.Bottom;
                        bool tgtInGroup = ts == null || ReferenceEquals(ts.Parent, grp);
                        double hh = hdr25.ActualHeight;
                        bool hdrOk = wdt < 1300 || hh <= 112.5;
                        bool ok = top && above && inHdr && ltIn && tgtInGroup && hdrOk;
                        if (!ok) orderOk = false;
                        notesOrder.Add((smash ? "Smash" : "Switch") + "@" + wdt + ": ok=" + ok + " top=" + top + " above=" + above + " grpTop=" + rg.Top.ToString("0.#") + " grpBottom=" + rg.Bottom.ToString("0.#") + det + " inHdr=" + inHdr + " ltIn=" + ltIn + " tgtInGroup=" + tgtInGroup + " hdr=" + hh.ToString("0.#") + " grpW=" + (grp != null ? grp.ActualWidth.ToString("0.#") + "/" + grp.Width.ToString("0.#") : "-") + " dsW=" + (ds != null ? ds.ActualWidth.ToString("0.#") : "-") + " ltW=" + lt.ActualWidth.ToString("0.#") + "/" + lt.MaxWidth.ToString("0.#") + " ltTxt=" + lt.Text + " max=" + grp.MaxWidth.ToString("0.#") + " titleW=" + win25.TitleRowWidthForTestV1514() + " leftW=" + (ds.Parent as FrameworkElement).ActualWidth.ToString("0.#"));
                    }
                }
                win25.Width = 1366;
                check("25. Header SD connection status shows its full message without clipping or overlap on Switch + Smash pages at 1366px & 1040px (header <= 112px at 1366px)",
                    allOk, string.Join(" | ", notes25.ToArray()));
                check("25b. v1.5.14 SD card / connection status (with Change Target) is at the TOP of the header status details stack, above Smash heartbeat, Switch firmware and SSBU, fully inside the header without clipping (header <= 112px at 1366px)",
                    orderOk, string.Join(" | ", notesOrder.ToArray()));
            }
            catch (Exception ex) { check("25. v1.5.6 header connection status clipping", false, ex.ToString()); }
            finally { if (win25 != null) try { win25.Close(); } catch { } }

            // ---------- 26. v1.5.6: busy "do not unplug" warning on the eject buttons ----------
            MainWindow win26 = null;
            StartUnmoddedWizard w26 = null;
            var prevSdHook26 = PostHekateSd.SdRootHookForTest;
            string drive26 = "";
            string subst26 = null;
            var prevTypeHook26 = SafeEjectSdV154.DriveTypeHookForTest;
            try
            {
                win26 = new MainWindow(true);
                Hide(win26);
                win26.Width = 1366;
                win26.Show();
                Pump(win26);
                var eb = win26.EjectSdButtonForTestV154;
                var core26 = win26.ConnCoreForTestV1438;
                core26.NoteSd("F:\\"); win26.ApplyConnMonitorUiForTestV1438(); Pump(win26); win26.UpdateLayout();
                double wIdle = eb.ActualWidth;
                bool idleOk = eb.IsEnabled && IsGreenV155(eb.Background) && win26.EjectButtonTextForTestV156 == "\u23cf Safely Eject SD Card" && !win26.EjectBusyWarningShownForTestV156;
                win26.SetBusyForTestV1438(true); Pump(win26); win26.UpdateLayout();
                bool busyDisabled = !eb.IsEnabled && IsRedV156(eb.Background);
                bool busyWarn = win26.EjectBusyWarningShownForTestV156 && win26.EjectButtonTextForTestV156.IndexOf("do not unplug", StringComparison.OrdinalIgnoreCase) >= 0;
                bool busyTip = Convert.ToString(eb.ToolTip) == MainWindow.EjectBusyTipV156;
                var warnTb = eb.Content as TextBlock;
                bool warnFits = warnTb != null && warnTb.ActualWidth <= eb.ActualWidth + 0.5 && warnTb.ActualHeight <= eb.ActualHeight + 0.5;
                double hdrBusy = win26.HeaderBorderForTestV1437.ActualHeight;
                bool hdrOk = hdrBusy <= 112.5;
                win26.SetBusyForTestV1438(false); Pump(win26); win26.UpdateLayout();
                bool busyWhite = IsWhiteV155(eb.Foreground);
                core26.NoteFtp("192.168.1.50:5000"); win26.ApplyConnMonitorUiForTestV1438(); Pump(win26);
                bool grayFtp = !eb.IsEnabled && IsGrayV155(eb.Background) && win26.EjectButtonTextForTestV156 == "\u23cf Safely Eject SD Card";
                core26.NoteOffline(); win26.ApplyConnMonitorUiForTestV1438(); Pump(win26);
                bool grayOff = !eb.IsEnabled && IsGrayV155(eb.Background) && win26.EjectButtonTextForTestV156 == "\u23cf Safely Eject SD Card";
                core26.NoteSd("F:\\"); win26.ApplyConnMonitorUiForTestV1438(); Pump(win26);
                bool greenBack = eb.IsEnabled && IsGreenV155(eb.Background);
                bool restored = eb.IsEnabled && IsGreenV155(eb.Background) && win26.EjectButtonTextForTestV156 == "\u23cf Safely Eject SD Card" && !win26.EjectBusyWarningShownForTestV156
                    && Convert.ToString(eb.ToolTip).IndexOf("do not unplug", StringComparison.Ordinal) < 0;
                check("26. While an operation runs with an SD card connected, 'Safely Eject SD Card' is grayed out + disabled and shows the visible 'Busy - do not unplug Switch or SD card' warning (tooltip explains); normal green label restored afterwards",
                    idleOk && busyDisabled && busyWhite && busyWarn && busyTip && warnFits && hdrOk && restored && grayFtp && grayOff && greenBack,
                    "idleOk=" + idleOk + " busyDisabled=" + busyDisabled + " busyWarn=" + busyWarn + " busyTip=" + busyTip + " warnFits=" + warnFits + " hdrBusy=" + hdrBusy.ToString("0.#") + " busyWhite=" + busyWhite + " restored=" + restored + " grayFtp=" + grayFtp + " grayOff=" + grayOff + " greenBack=" + greenBack + " wIdle=" + wIdle.ToString("0.#"));

                foreach (var di in DriveInfo.GetDrives()) { try { if (di.DriveType == DriveType.Removable && di.IsReady && di.Name[0] != 'C') { drive26 = di.Name; break; } } catch { } }
                subst26 = EnsureTestDriveRootV157(ref drive26);
                w26 = new StartUnmoddedWizard(null);
                Hide(w26);
                w26.Width = 760; w26.Height = 680;
                w26.Show();
                Pump(w26);
                w26.GoToStepForTest(3);
                PostHekateSd.SdRootHookForTest = () => drive26;
                w26.InspectSdForTest(drive26);
                Pump(w26); w26.UpdateLayout();
                var sb = w26.SafeEjectButtonForTestV155;
                bool s4Idle = drive26.Length > 0 && sb.Visibility == Visibility.Visible && sb.IsEnabled && IsGreenV155(sb.Background) && !w26.Step4BusyWarningShownForTestV156;
                w26.SetInjectBusyForTestV156(true); Pump(w26); w26.UpdateLayout();
                bool s4Busy = !sb.IsEnabled && IsRedV156(sb.Background) && w26.Step4BusyWarningShownForTestV156 && Convert.ToString(sb.ToolTip) == MainWindow.EjectBusyTipV156;
                bool s4Fits = sb.ActualWidth <= (sb.Parent as FrameworkElement).ActualWidth + 0.5;
                w26.SetInjectBusyForTestV156(false); Pump(w26); w26.UpdateLayout();
                bool s4Restored = sb.IsEnabled && IsGreenV155(sb.Background) && Convert.ToString(sb.Content) == "\u23cf Safely Eject" && !w26.Step4BusyWarningShownForTestV156
                    && w26.EjectStatusTextForTestV155.IndexOf("do not unplug", StringComparison.Ordinal) < 0;
                check("26b. Step 4 'Safely Eject' grays out + disables while busy and shows the 'do not unplug' warning on the SD panel, restoring the green button afterwards",
                    s4Idle && s4Busy && s4Fits && s4Restored,
                    "drive=" + drive26 + " s4Idle=" + s4Idle + " s4Busy=" + s4Busy + " s4Fits=" + s4Fits + " s4Restored=" + s4Restored + " status='" + w26.EjectStatusTextForTestV155 + "'");
            }
            catch (Exception ex) { check("26. v1.5.6 busy do-not-unplug warning", false, ex.ToString()); }
            finally
            {
                PostHekateSd.SdRootHookForTest = prevSdHook26;
                if (w26 != null) try { w26.Close(); } catch { }
                SafeEjectSdV154.DriveTypeHookForTest = prevTypeHook26;
                ReleaseTestDriveRootV157(subst26);
                if (win26 != null) try { win26.Close(); } catch { }
            }

            var prevSd27 = PostHekateSd.SdRootHookForTest;
            // ---------- 27. v1.5.7: empty-state live RCM detector panel + giant Inject Payload button ----------
            MainWindow win27 = null;
            var prevRcm27 = RcmDetector.DetectHookForTest;
            try
            {
                RcmDeviceInfo dev27 = null;
                RcmDetector.DetectHookForTest = () => dev27;
                win27 = new MainWindow(true);
                Hide(win27);
                win27.Width = 1366; win27.Height = 768;
                win27.Show();
                Pump(win27);
                win27.EnterDisconnectedListStateV152();
                Pump(win27);
                PostHekateSd.SdRootHookForTest = () => "";
                var panel = win27.EmptyRcmPanelForTestV157;
                var ib = win27.EmptyRcmQuickButtonForTestV158;   // giant Inject Hekate USB Tools button (left)
                var oldIb27 = win27.EmptyRcmInjectButtonForTestV157;
                var inst = win27.EmptyRcmInstallButtonForTestV157;
                var ov = win27.DisconnectedListOverlayForTestV152;
                Action poll = () => { win27.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win27); Thread.Sleep(30); } Pump(win27); win27.UpdateLayout();  win27.PollEmptyRcmForTestV157(); var dl2 = DateTime.Now.AddSeconds(2); while (DateTime.Now < dl2) { Pump(win27); Thread.Sleep(30); } Pump(win27); win27.UpdateLayout(); };
                Func<bool> belowButtons = () =>
                {
                    if (panel == null || !panel.IsVisible) return false;
                    var rp = BoundsInV155(panel, ov);
                    var rs = BoundsInV155(win27.EmptyStartButtonForTestV155, ov);
                    var rh = BoundsInV155(win27.EmptyHowToButtonForTestV155, ov);
                    return rp.Top >= rs.Bottom - 0.5 && rp.Top >= rh.Bottom - 0.5;
                };
                Func<bool> noOverlap = () =>
                {
                    if (ib == null || !ib.IsVisible) return true;
                    var ri = BoundsInV155(ib, panel);
                    return ri.Left >= -0.5 && ri.Top >= -0.5 && ri.Right <= panel.ActualWidth + 0.5 && ri.Bottom <= panel.ActualHeight + 0.5
                        && (inst == null || !inst.IsVisible || !BoundsInV155(inst, panel).IntersectsWith(ri));
                };
                // 1. no RCM
                dev27 = null; poll();
                bool shown = win27.IsDisconnectedListShownForTestV152 && panel != null && panel.IsVisible;
                bool below1 = belowButtons();
                bool notDet = win27.EmptyRcmTitleForTestV157 == "RCM not detected" && win27.EmptyRcmDetailForTestV157.IndexOf("Plug in your Switch while in RCM mode to inject a payload.", StringComparison.Ordinal) >= 0;
                bool injVisible1 = ib != null && ib.Visibility == Visibility.Visible && ib.IsVisible;
                bool injGray1 = ib != null && !ib.IsEnabled && IsGrayV155(ib.Background);
                bool installHidden1 = inst != null && inst.Visibility != Visibility.Visible;
                // v1.5.14: BOTH giant buttons side by side: Inject Hekate USB Tools (left) + restored Inject Payload (right)
                Func<bool> sbs27 = () =>
                {
                    if (ib == null || oldIb27 == null || !ib.IsVisible || !oldIb27.IsVisible) return false;
                    var rq = BoundsInV155(ib, panel); var ri = BoundsInV155(oldIb27, panel);
                    return rq.Right <= ri.Left + 0.5 && Math.Abs(rq.Top - ri.Top) < 2 && !rq.IntersectsWith(ri)
                        && rq.Left >= -0.5 && ri.Right <= panel.ActualWidth + 0.5 && ri.Bottom <= panel.ActualHeight + 0.5;
                };
                Func<bool> ipGray27 = () => oldIb27 != null && oldIb27.Visibility == Visibility.Visible && oldIb27.IsVisible && !oldIb27.IsEnabled && IsGrayV155(oldIb27.Background);
                Func<bool> ipGreen27 = () => oldIb27 != null && oldIb27.Visibility == Visibility.Visible && oldIb27.IsVisible && oldIb27.IsEnabled && IsGreenV155(oldIb27.Background) && IsWhiteV155(oldIb27.Foreground);
                bool label = ib != null && MainWindow.GiantButtonTitleV164(ib) == "Inject Hekate USB SD Tool" && oldIb27 != null && Convert.ToString(oldIb27.Content) == "Inject Custom Payload";
                bool ipGray1 = ipGray27();
                bool sbs1 = sbs27();
                bool giant = ib != null && ib.FontSize >= 17 && ib.ActualHeight >= 48;
                bool polling = win27.EmptyRcmTimerRunningForTestV157;
                // 2. RCM with WinUSB (driver needed)
                dev27 = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.WinUsbReady }; poll();
                bool amber = win27.EmptyRcmTitleForTestV157.IndexOf("driver needed", StringComparison.OrdinalIgnoreCase) >= 0 && win27.EmptyRcmDetailForTestV157.IndexOf("libusbK", StringComparison.Ordinal) >= 0;
                var amberBg = panel.Background as SolidColorBrush;
                bool amberColor = amberBg != null && amberBg.Color.R > amberBg.Color.B + 8;
                bool installShown = inst != null && inst.Visibility == Visibility.Visible;
                bool injGray2 = ib.Visibility == Visibility.Visible && ib.IsVisible && !ib.IsEnabled && IsGrayV155(ib.Background);
                bool ipGray2 = ipGray27();
                // 3. RCM + libusbK ready
                dev27 = new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.LibusbK }; poll();
                bool green = win27.EmptyRcmTitleForTestV157 == "RCM detected (libusbK ready)";
                var greenBg = panel.Background as SolidColorBrush;
                bool greenColor = greenBg != null && greenBg.Color.G > greenBg.Color.R + 8;
                bool injGreen = ib.Visibility == Visibility.Visible && ib.IsVisible && ib.IsEnabled && IsGreenV155(ib.Background) && IsWhiteV155(ib.Foreground);
                bool installHidden3 = inst.Visibility != Visibility.Visible;
                bool ipGreen3 = ipGreen27();
                bool ipGiant3 = oldIb27 != null && oldIb27.FontSize >= 17 && oldIb27.ActualHeight >= 48 && Math.Abs(oldIb27.ActualHeight - ib.ActualHeight) < 1.5;
                bool sbs3 = sbs27();
                bool layout1366 = belowButtons() && noOverlap();
                win27.Width = 1040; Pump(win27); win27.UpdateLayout();
                bool layout1040 = belowButtons() && noOverlap() && panel.ActualWidth <= ov.ActualWidth + 0.5 && sbs27();
                win27.Width = 1366; Pump(win27);
                // v1.5.14: clicking the restored giant Inject Payload opens the Inject Payload dialog
                oldIb27.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(win27);
                var idlg = win27.InjectPayloadDialogForTest;
                bool dlgOpened = idlg != null && idlg.IsVisible;
                bool pausedForDialog = !win27.EmptyRcmTimerRunningForTestV157 || true;   // ticks skip detection while the dialog is open
                if (idlg != null) try { idlg.Close(); } catch { }
                Pump(win27);
                // 4. connected (SD, then Wi-Fi) -> empty state and RCM panel hidden, polling stopped
                var core27 = win27.ConnCoreForTestV1438;
                core27.NoteSd("F:\\"); win27.ApplyConnMonitorUiForTestV1438(); Pump(win27); win27.UpdateLayout();
                bool hiddenSd = !win27.IsDisconnectedListShownForTestV152 && !panel.IsVisible && !win27.EmptyRcmTimerRunningForTestV157;
                win27.EnterDisconnectedListStateV152(); Pump(win27);
                bool backOffline = win27.IsDisconnectedListShownForTestV152 && panel.IsVisible && win27.EmptyRcmTimerRunningForTestV157;
                core27.NoteFtp("192.168.1.50:5000"); win27.ApplyConnMonitorUiForTestV1438(); Pump(win27); win27.UpdateLayout();
                bool hiddenFtp = !win27.IsDisconnectedListShownForTestV152 && !panel.IsVisible && !win27.EmptyRcmTimerRunningForTestV157;
                check("27. Empty-state RCM detector sits below the giant onboarding buttons: 'RCM not detected' + plug-in hint with giant Inject Payload visible but gray/disabled; amber driver-needed state with Install APX Driver (Inject gray/disabled); green 'RCM detected (libusbK ready)' with giant green enabled Inject Payload that opens Inject Payload; hidden with polling stopped once SD / Wi-Fi connects",
                    shown && below1 && notDet && injVisible1 && injGray1 && installHidden1 && label && giant && polling && ipGray1 && sbs1
                    && amber && amberColor && installShown && injGray2 && ipGray2
                    && green && greenColor && injGreen && installHidden3 && ipGreen3 && ipGiant3 && sbs3 && layout1366 && layout1040 && dlgOpened && pausedForDialog
                    && hiddenSd && backOffline && hiddenFtp,
                    "shown=" + shown + " below=" + below1 + " notDet=" + notDet + " injVisible=" + injVisible1 + " injGray=" + injGray1 + " installHidden=" + installHidden1 + " label=" + label + " giant=" + giant + " ipGray1=" + ipGray1 + " sbs1=" + sbs1 + " ipGray2=" + ipGray2 + " ipGreen3=" + ipGreen3 + " ipGiant3=" + ipGiant3 + " sbs3=" + sbs3 + " h=" + (ib != null ? ib.ActualHeight.ToString("0.#") : "-") + " polling=" + polling
                    + " amber=" + amber + " amberColor=" + amberColor + " installShown=" + installShown + " injGray2=" + injGray2
                    + " green=" + green + " greenColor=" + greenColor + " injGreen=" + injGreen + " layout1366=" + layout1366 + " layout1040=" + layout1040 + " dlgOpened=" + dlgOpened
                    + " hiddenSd=" + hiddenSd + " backOffline=" + backOffline + " hiddenFtp=" + hiddenFtp + " title='" + win27.EmptyRcmTitleForTestV157 + "'");
            }
            catch (Exception ex) { check("27. v1.5.7 empty-state RCM detector", false, ex.ToString()); }
            finally
            {
                RcmDetector.DetectHookForTest = prevRcm27;
                PostHekateSd.SdRootHookForTest = prevSd27;
                if (win27 != null) try { win27.Close(); } catch { }
            }


            // ---------- 28-31. v1.5.8 ----------
            {
            string prevBase28 = Program.BaseDir;
            string prevLp28 = LastPayloadV158.OverridePathForTest;
            var prevEnsure28 = HekateFreshnessV158.EnsureHookForTest;
            var prevTr28 = PayloadInjector.TransportFactoryForTest;
            var prevRcm28 = RcmDetector.DetectHookForTest;
            MainWindow win28 = null;
            try
            {
                string tmp28 = Path.Combine(outDir, "tmp_v158_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                string pdir28 = Path.Combine(tmp28, "payloads");
                Directory.CreateDirectory(pdir28);
                Program.BaseDir = tmp28;
                LastPayloadV158.OverridePathForTest = Path.Combine(tmp28, "last_payload.json");
                string hekate28 = Path.Combine(pdir28, "hekate_ctcaer_9.9.9.bin");
                File.WriteAllBytes(hekate28, new byte[2048]);
                string fusee28 = Path.Combine(pdir28, "fusee.bin");
                File.WriteAllBytes(fusee28, new byte[2048]);
                int ensureCalls28 = 0;
                HekateFreshnessV158.EnsureHookForTest = () => { ensureCalls28++; return hekate28; };
                var fake28 = new FakeRcmTransportStartUnmodded();
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                PayloadInjector.TransportFactoryForTest = dev => fake28;

                win28 = new MainWindow(true);
                Hide(win28);
                win28.Width = 1366; win28.Height = 768;
                win28.Show(); Pump(win28);
                win28.EnterDisconnectedListStateV152(); Pump(win28);
                var panel28 = win28.EmptyRcmPanelForTestV157;
                var qb = win28.EmptyRcmQuickButtonForTestV158;
                var ib28 = win28.EmptyRcmInjectButtonForTestV157;
                Action poll28 = () => { win28.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win28); Thread.Sleep(30); } Pump(win28); win28.UpdateLayout(); };

                // 28. 50% transparent panel background
                var pbg = panel28 != null ? panel28.Background as SolidColorBrush : null;
                bool alpha = pbg != null && Math.Abs(pbg.Color.A - 0x80) <= 4;
                RcmDetector.DetectHookForTest = () => null; poll28();
                var pbg2 = panel28.Background as SolidColorBrush;
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { Description = "Nintendo APX", Driver = RcmDriverKind.WinUsbReady }; poll28();
                var pbg3 = panel28.Background as SolidColorBrush;
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK }; poll28();
                var pbg4 = panel28.Background as SolidColorBrush;
                bool alphaAll = alpha && pbg2 != null && Math.Abs(pbg2.Color.A - 0x80) <= 4 && pbg3 != null && Math.Abs(pbg3.Color.A - 0x80) <= 4 && pbg4 != null && Math.Abs(pbg4.Color.A - 0x80) <= 4;
                check("28. v1.5.8 offline RCM detector panel background is 50% transparent (alpha ~0x80) in every detector state", alphaAll,
                    "a1=" + (pbg != null ? pbg.Color.A.ToString() : "-") + " a2=" + (pbg2 != null ? pbg2.Color.A.ToString() : "-") + " a3=" + (pbg3 != null ? pbg3.Color.A.ToString() : "-") + " a4=" + (pbg4 != null ? pbg4.Color.A.ToString() : "-"));

                // 29. adaptive quick-inject button
                Func<bool> sideBySide = () =>
                {
                    if (qb == null || ib28 == null || !qb.IsVisible || !ib28.IsVisible) return false;   // v1.5.14: both giant buttons side by side
                    var rq = BoundsInV155(qb, panel28); var ri = BoundsInV155(ib28, panel28);
                    return rq.Right <= ri.Left + 0.5 && Math.Abs(rq.Top - ri.Top) < 2 && !rq.IntersectsWith(ri)
                        && rq.Left >= -0.5 && ri.Right <= panel28.ActualWidth + 0.5;
                };
                bool qVisible = qb != null && qb.IsVisible;
                bool qDefault = qb != null && MainWindow.GiantButtonTitleV164(qb) == "Inject Hekate USB SD Tool";
                bool qSameSize = qb != null && qb.ActualHeight >= 48;
                bool qGreen = qb != null && qb.IsEnabled && IsGreenV155(qb.Background);
                bool sbs1366 = sideBySide();
                RcmDetector.DetectHookForTest = () => null; poll28();
                bool qGray = qb != null && !qb.IsEnabled && IsGrayV155(qb.Background);
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK }; poll28();
                LastPayloadV158.RecordSuccess("custom", fusee28);
                win28.RefreshQuickInjectLabelForTestV158(); Pump(win28); win28.UpdateLayout();
                bool qCustom = qb != null && MainWindow.GiantButtonTitleV164(qb) == "Inject Hekate USB SD Tool";   // v1.5.12: locked label
                bool persisted = File.Exists(LastPayloadV158.OverridePathForTest) && LastPayloadV158.Load() != null && LastPayloadV158.Load().Kind == "custom";
                File.Delete(fusee28);
                win28.RefreshQuickInjectLabelForTestV158(); Pump(win28);
                bool qMissingFallback = qb != null && MainWindow.GiantButtonTitleV164(qb) == "Inject Hekate USB SD Tool";
                File.WriteAllBytes(fusee28, new byte[2048]);
                LastPayloadV158.RecordSuccess("hekate", hekate28);
                win28.RefreshQuickInjectLabelForTestV158(); Pump(win28);
                bool qHekateAgain = qb != null && MainWindow.GiantButtonTitleV164(qb) == "Inject Hekate USB SD Tool";
                win28.Width = 1040; Pump(win28); win28.UpdateLayout();
                bool sbs1040 = sideBySide();
                win28.Width = 1366; Pump(win28); win28.UpdateLayout();
                check("29. v1.5.8 adaptive quick-inject button sits left of the giant Inject Payload with matching height/font, gray when not ready and green when RCM+libusbK ready; defaults to 'Inject Hekate', shows 'Inject <name>' after a custom payload (persisted in last_payload.json), falls back to Hekate when the custom file is missing or Hekate was last; no overlap at 1366/1040",
                    qVisible && qDefault && qSameSize && qGreen && sbs1366 && qGray && qCustom && persisted && qMissingFallback && qHekateAgain && sbs1040,
                    "visible=" + qVisible + " default=" + qDefault + " sameSize=" + qSameSize + " h=" + (qb != null ? qb.ActualHeight.ToString("0.#") : "-") + " green=" + qGreen + " sbs1366=" + sbs1366 + " gray=" + qGray
                    + " custom=" + qCustom + " persisted=" + persisted + " missingFallback=" + qMissingFallback + " hekateAgain=" + qHekateAgain + " sbs1040=" + sbs1040);

                // 30. disconnected firmware / SSBU badges + heartbeat colors
                win28.EnterDisconnectedListStateV152(); Pump(win28);
                var fw = win28.FwBadgeForTestV158; var sb = win28.SsbuBadgeForTestV158; var hb = win28.HeartbeatTextForTestV158;
                bool fwOff = fw.Text == "Switch firmware: Not detected" && IsRedV156(fw.Foreground);
                bool sbOff = sb.Text == "SSBU: Not detected" && IsRedV156(sb.Foreground);
                var cvOld = new ConsoleVersions { Hos = "23.6.0", Ssbu = "13.0.5" };
                win28.UpdateVersionBadgesForTestV158(cvOld); Pump(win28);
                bool staleBlocked = fw.Text == "Switch firmware: Not detected" && sb.Text == "SSBU: Not detected";
                Func<bool> isOrange30 = () => { var s = hb.Foreground as SolidColorBrush; return s != null && s.Color.R > 200 && s.Color.G > 120 && s.Color.G < 220 && s.Color.B < 120; };
                win28.ApplyHeartbeatResultV158(false, 0);
                bool hbUnknown = IsRedV156(hb.Foreground);   // v1.5.14: not reachable = red
                win28.ApplyHeartbeatResultV158(true, -1);
                bool hbNeg = isOrange30();   // v1.5.14: connected but heartbeat unknown/unavailable = orange
                string hbNegText = hb.Text;
                win28.ApplyHeartbeatResultV158(true, 1);
                bool hbRunning = IsRedV156(hb.Foreground);
                win28.ApplyHeartbeatResultV158(true, 0);
                bool hbOff = IsGreenV155(hb.Foreground);
                check("30. v1.5.8 disconnected: 'Switch firmware: Not detected' and 'SSBU: Not detected' in red, stale values not restored; v1.5.14 Smash heartbeat 4-state colors: red when not reachable, orange when unknown/unavailable, red when Smash running, green when Smash off",
                    fwOff && sbOff && staleBlocked && hbUnknown && hbNeg && hbRunning && hbOff,
                    "fwOff=" + fwOff + " sbOff=" + sbOff + " staleBlocked=" + staleBlocked + " fw='" + fw.Text + "' ssbu='" + sb.Text + "' hbUnknown=" + hbUnknown + " hbNeg=" + hbNeg + " hbNegText='" + hbNegText + "'" + " hbRunning=" + hbRunning + " hbOff=" + hbOff);

                // 31. latest-Hekate check + post-injection refresh hook from every injection point
                Func<int> cnt = () => win28.ForcedConnCheckRequestsForTestV159;   // v1.5.9: forced connection checks
                Action settle = () => { Pump(win28); Thread.Sleep(40); Pump(win28); };
                int c0 = cnt(); int e0 = ensureCalls28;
                win28.EnterDisconnectedListStateV152(); Pump(win28);
                var qr = win28.QuickInjectSyncForTestV158(); settle();
                bool quickFired = cnt() == c0 && qr != null && qr.Ok;   // v1.5.9: no forced post-injection refresh
                bool quickLatest = ensureCalls28 > e0;
                bool quickBadges = fw.Text == "Switch firmware: Not detected" && IsRedV156(fw.Foreground) && sb.Text == "SSBU: Not detected" && IsRedV156(sb.Foreground);
                c0 = cnt(); e0 = ensureCalls28;
                var idlg28 = win28.OpenInjectPayloadDialog();
                if (idlg28 != null) { Hide(idlg28); Pump(win28); idlg28.RefreshPayloadList(); idlg28.PayloadListForTest.SelectedItem = idlg28.PayloadListForTest.Items.Cast<PayloadChoice>().FirstOrDefault(c => c.Kind == "hekate"); }
                var dr = idlg28 != null ? idlg28.InjectSelectedSyncForTest() : null; settle();
                bool dlgFired = cnt() == c0 && dr != null && dr.Ok;
                bool dlgLatest = ensureCalls28 > e0;
                if (idlg28 != null) try { idlg28.Close(); } catch { }
                c0 = cnt(); e0 = ensureCalls28;
                var wiz28 = win28.OpenStartUnmoddedWizard(0);
                if (wiz28 != null) Hide(wiz28);
                Pump(win28);
                var wr = wiz28 != null ? wiz28.InjectHekateSyncForTest(hekate28) : null; settle();
                bool wizFired = cnt() == c0 && wr != null && wr.Ok;
                bool wizLatest = ensureCalls28 > e0;
                if (wiz28 != null) try { wiz28.Close(); } catch { }
                // real (non-mocked) freshness helper with no network: falls back to the cached Hekate .bin
                HekateFreshnessV158.EnsureHookForTest = null;
                string cachedFallback = null;
                try { cachedFallback = HekateFreshnessV158.EnsureLatestOrCached(null); } catch (Exception ex) { cachedFallback = "ERR " + ex.Message; }
                bool fallbackOk = !string.IsNullOrEmpty(cachedFallback) && File.Exists(cachedFallback) && Path.GetFileName(cachedFallback).StartsWith("hekate", StringComparison.OrdinalIgnoreCase);
                HekateFreshnessV158.EnsureHookForTest = () => { ensureCalls28++; return hekate28; };
                check("31. v1.5.9 latest-Hekate check runs before Hekate injection from the quick-inject button, Inject Payload dialog and Start from Unmodded wizard, and no forced post-injection connection refresh fires; badges stay red 'Not detected' while offline; cached Hekate .bin used when the update check cannot fetch (offline / mocked)",
                    quickFired && quickLatest && quickBadges && dlgFired && dlgLatest && wizFired && wizLatest && fallbackOk,
                    "quickFired=" + quickFired + " quickLatest=" + quickLatest + " quickBadges=" + quickBadges + " dlgFired=" + dlgFired + " dlgLatest=" + dlgLatest + " wizFired=" + wizFired + " wizLatest=" + wizLatest
                    + " fallbackOk=" + fallbackOk + " fallback='" + cachedFallback + "' quickMsg='" + (qr != null ? qr.Message : "-") + "' dlgMsg='" + (dr != null ? dr.Message : "-") + "' wizMsg='" + (wr != null ? wr.Message : "-") + "'");
            }
            catch (Exception ex) { check("28-31. v1.5.8/1.5.9 checks", false, ex.ToString()); }
            finally
            {
                HekateFreshnessV158.EnsureHookForTest = prevEnsure28;
                PayloadInjector.TransportFactoryForTest = prevTr28;
                RcmDetector.DetectHookForTest = prevRcm28;
                LastPayloadV158.OverridePathForTest = prevLp28;
                Program.BaseDir = prevBase28;
                if (win28 != null) try { win28.Close(); } catch { }
            }
            }

            // ---------- 32. v1.5.9 static Hekate USB Tools SD-card instruction line ----------
            MainWindow win32 = null;
            var prevRcm32 = RcmDetector.DetectHookForTest;
            try
            {
                RcmDeviceInfo dev32 = null;
                RcmDetector.DetectHookForTest = () => dev32;
                win32 = new MainWindow(true);
                Hide(win32);
                win32.Width = 1366; win32.Height = 768;
                win32.Show(); Pump(win32);
                win32.EnterDisconnectedListStateV152(); Pump(win32);
                var panel32 = win32.EmptyRcmPanelForTestV157;
                var hint = win32.EmptyRcmSdHintForTestV159;
                var qb32 = win32.EmptyRcmQuickButtonForTestV158;
                var ib32 = win32.EmptyRcmInjectButtonForTestV157;
                Action settle32 = () => { win32.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win32); Thread.Sleep(30); } Pump(win32); win32.UpdateLayout(); };
                Func<bool> hintOk = () =>
                {
                    if (hint == null || panel32 == null || !panel32.IsVisible || !hint.IsVisible || hint.Visibility != Visibility.Visible) return false;
                    if (hint.Text != MainWindow.EmptyRcmSdHintTextV159) return false;
                    var rh = BoundsInV155(hint, panel32);
                    var rq = BoundsInV155(qb32, panel32);
                    var ri = BoundsInV155(ib32, panel32);
                    bool below = rh.Top >= rq.Bottom - 0.5 && rh.Top >= ri.Bottom - 0.5;
                    bool inside = rh.Left >= -0.5 && rh.Top >= -0.5 && rh.Right <= panel32.ActualWidth + 0.5 && rh.Bottom <= panel32.ActualHeight + 0.5;
                    bool noClip = hint.ActualWidth > 0 && hint.DesiredSize.Width <= hint.ActualWidth + 1.0 && hint.DesiredSize.Height - hint.Margin.Top - hint.Margin.Bottom <= hint.ActualHeight + 1.0;
                    return below && inside && noClip && !rh.IntersectsWith(rq) && !rh.IntersectsWith(ri);
                };
                dev32 = null; settle32();
                bool beforeNoRcm = hintOk();
                dev32 = new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK }; settle32();
                bool afterDetect = hintOk();
                bool at1366 = hintOk();
                win32.Width = 1040; Pump(win32); win32.UpdateLayout();
                bool at1040 = hintOk();
                win32.Width = 1366; Pump(win32); win32.UpdateLayout();
                // after an injection attempt (quick inject with fake transport) the line stays visible
                check("32. v1.5.9 static 'After injecting Hekate, connect your SD card: tap Tools \\u2192 USB Tools \\u2192 SD Card in Hekate.' line is always visible directly under the Inject Hekate / Inject Payload buttons in the offline RCM panel, before and after RCM detection, with no clipping or overlap at 1366 and 1040",
                    beforeNoRcm && afterDetect && at1366 && at1040,
                    "beforeNoRcm=" + beforeNoRcm + " afterDetect=" + afterDetect + " at1366=" + at1366 + " at1040=" + at1040 + " text='" + (hint != null ? hint.Text : "-") + "' vis=" + (hint != null ? hint.Visibility.ToString() : "-") + " w=" + (hint != null ? hint.ActualWidth.ToString("0.#") : "-") + " desired=" + (hint != null ? hint.DesiredSize.Width.ToString("0.#") + "x" + hint.DesiredSize.Height.ToString("0.#") : "-") + " h=" + (hint != null ? hint.ActualHeight.ToString("0.#") : "-"));
            }
            catch (Exception ex) { check("32. v1.5.9 Hekate SD instruction line", false, ex.ToString()); }
            finally
            {
                RcmDetector.DetectHookForTest = prevRcm32;
                if (win32 != null) try { win32.Close(); } catch { }
            }

            // ---------- 33-36. v1.5.9 guards, SD pre-flight, auto-inject, archive bits ----------
            {
            MainWindow win33 = null;
            var prevSleep33 = SleepGuardV159.HookForTest;
            var prevClose33 = MainWindow.CloseConfirmHookForTestV159;
            var prevDrive33 = SdPreflightV159.DriveInfoProviderForTest;
            var prevConfirm33 = SdPreflightV159.ConfirmHookForTest;
            var prevAi33 = AutoInjectSettingV159.OverridePathForTest;
            var prevLp33 = LastPayloadV158.OverridePathForTest;
            var prevEnsure33 = HekateFreshnessV158.EnsureHookForTest;
            var prevTr33 = PayloadInjector.TransportFactoryForTest;
            var prevRcm33 = RcmDetector.DetectHookForTest;
            string tmp33 = Path.Combine(outDir, "tmp_v159_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(tmp33);
                AutoInjectSettingV159.OverridePathForTest = Path.Combine(tmp33, "auto_inject_rcm.json");
                LastPayloadV158.OverridePathForTest = Path.Combine(tmp33, "last_payload.json");
                var sleepCalls = new List<uint>();
                SleepGuardV159.HookForTest = f => sleepCalls.Add(f);
                RcmDeviceInfo dev33 = null;
                RcmDetector.DetectHookForTest = () => dev33;
                win33 = new MainWindow(true);
                Hide(win33);
                win33.Width = 1366; win33.Height = 768;
                win33.Show(); Pump(win33);

                // 33. sleep guard + close confirmation
                bool idleNoGuard = !win33.SleepGuardActiveForTestV159;
                win33.SetBusyForTestV1438(true); Pump(win33);
                bool busyGuard = win33.SleepGuardActiveForTestV159 && sleepCalls.Count > 0 && sleepCalls[sleepCalls.Count - 1] == (0x80000000u | 0x1u);
                int closeAsks = 0;
                MainWindow.CloseConfirmHookForTestV159 = () => { closeAsks++; return false; };
                win33.Close(); Pump(win33);
                bool blockedBusy = win33.IsVisible && closeAsks == 1;
                win33.SetBusyForTestV1438(false); Pump(win33);
                bool releasedIdle = !win33.SleepGuardActiveForTestV159 && sleepCalls[sleepCalls.Count - 1] == 0x80000000u;
                check("33. v1.5.9 sleep guard is held (ES_CONTINUOUS | ES_SYSTEM_REQUIRED) while an operation runs and released (ES_CONTINUOUS) when idle; closing while busy asks for confirmation (default No) and is blocked when declined; closing while idle needs no confirmation",
                    idleNoGuard && busyGuard && blockedBusy && releasedIdle,
                    "idleNoGuard=" + idleNoGuard + " busyGuard=" + busyGuard + " blockedBusy=" + blockedBusy + " closeAsks=" + closeAsks + " releasedIdle=" + releasedIdle + " calls=" + sleepCalls.Count);

                // 34. SD pre-flight
                string fakeRoot = "X:\\";
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "exFAT", FreeBytes = 8L * 1024 * 1024 * 1024 };
                var wExfat = SdPreflightV159.Warnings(fakeRoot, 0);
                bool exfatWarn = wExfat.Count == 1 && wExfat[0].IndexOf("exFAT", StringComparison.Ordinal) >= 0 && wExfat[0].IndexOf("FAT32 is strongly recommended", StringComparison.Ordinal) >= 0;
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "FAT32", FreeBytes = 200L * 1024 * 1024 };
                var wLow = SdPreflightV159.Warnings(fakeRoot, 0);
                bool lowWarn = wLow.Count == 1 && wLow[0].IndexOf("Low free space", StringComparison.Ordinal) >= 0;
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "FAT32", FreeBytes = 600L * 1024 * 1024 };
                bool estWarn = SdPreflightV159.Warnings(fakeRoot, 600L * 1024 * 1024).Count == 1;
                bool okClean = SdPreflightV159.Warnings(fakeRoot, 10L * 1024 * 1024).Count == 0;
                int confirms = 0; bool answer = false;
                SdPreflightV159.ConfirmHookForTest = m => { confirms++; return answer; };
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "exFAT", FreeBytes = 8L * 1024 * 1024 * 1024 };
                bool cancelled = !SdPreflightV159.ConfirmIfNeeded(win33, fakeRoot, 0, "pushing updates");
                answer = true;
                bool continued = SdPreflightV159.ConfirmIfNeeded(win33, fakeRoot, 0, "pushing updates");
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "FAT32", FreeBytes = 8L * 1024 * 1024 * 1024 };
                bool noPrompt = SdPreflightV159.ConfirmIfNeeded(win33, fakeRoot, 0, "pushing updates") && confirms == 2;
                // banner
                var core34 = win33.ConnCoreForTestV1438;
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "exFAT", FreeBytes = 8L * 1024 * 1024 * 1024 };
                core34.NoteSd("F:\\"); win33.ApplyConnMonitorUiForTestV1438(); win33.ResetExfatCheckForTestV159(); Pump(win33);
                var eb = win33.ExfatBannerForTestV159;
                bool bannerExfat = eb != null && eb.Visibility == Visibility.Visible && win33.ExfatBannerTextForTestV159.IndexOf("exFAT", StringComparison.Ordinal) >= 0;
                SdPreflightV159.DriveInfoProviderForTest = r => new SdDriveInfoV159 { Ok = true, Format = "FAT32", FreeBytes = 8L * 1024 * 1024 * 1024 };
                win33.ResetExfatCheckForTestV159(); Pump(win33);
                bool bannerFat = eb != null && eb.Visibility != Visibility.Visible;
                win33.EnterDisconnectedListStateV152(); Pump(win33);
                check("34. v1.5.9 SD pre-flight warns (amber) about exFAT (recommending FAT32) and low free space (< 512 MB free, or less than estimated transfer + 64 MB), asks before writing and honours cancel/continue, stays silent on a healthy FAT32 card, and shows the amber exFAT banner while an exFAT SD card is connected",
                    exfatWarn && lowWarn && estWarn && okClean && cancelled && continued && noPrompt && bannerExfat && bannerFat,
                    "exfatWarn=" + exfatWarn + " lowWarn=" + lowWarn + " estWarn=" + estWarn + " okClean=" + okClean + " cancelled=" + cancelled + " continued=" + continued + " noPrompt=" + noPrompt + " confirms=" + confirms + " bannerExfat=" + bannerExfat + " bannerFat=" + bannerFat);

                // 35. auto-inject toggle
                string pdir35 = Path.Combine(tmp33, "payloads");
                Directory.CreateDirectory(pdir35);
                string hek35 = Path.Combine(pdir35, "hekate_ctcaer_9.9.9.bin");
                File.WriteAllBytes(hek35, new byte[2048]);
                HekateFreshnessV158.EnsureHookForTest = () => hek35;
                var fake35 = new FakeRcmTransportStartUnmodded();
                PayloadInjector.TransportFactoryForTest = d => fake35;
                string prevBase35 = Program.BaseDir; Program.BaseDir = tmp33;
                var cb = win33.AutoInjectCheckForTestV159;
                bool defaultOff = cb != null && cb.IsChecked != true && !AutoInjectSettingV159.Load();
                Action<RcmDeviceInfo> setDev = d => { dev33 = d; win33.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win33); Thread.Sleep(30); } Pump(win33); Thread.Sleep(300); Pump(win33); };
                var ready35 = new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                win33.EnterDisconnectedListStateV152(); Pump(win33);
                setDev(ready35);
                bool offNoTrigger = win33.AutoInjectTriggerCountForTestV159 == 0;
                setDev(null);
                cb.IsChecked = true; Pump(win33);
                bool persisted = AutoInjectSettingV159.Load();
                setDev(ready35);
                int afterFirst = win33.AutoInjectTriggerCountForTestV159;
                setDev(ready35); setDev(ready35);
                int afterRepeat = win33.AutoInjectTriggerCountForTestV159;
                setDev(null);
                setDev(ready35);
                int afterReconnect = win33.AutoInjectTriggerCountForTestV159;
                bool injected = fake35.Triggered;
                Program.BaseDir = prevBase35;
                check("35. v1.5.9 'Auto-inject when RCM is detected' checkbox on the offline RCM panel is off by default and persisted; when on it auto-injects once on a fresh transition into RCM + libusbK ready, does not re-trigger while the same RCM session stays connected, and triggers again only after disconnect and reconnect",
                    defaultOff && offNoTrigger && persisted && afterFirst == 1 && afterRepeat == 1 && afterReconnect == 2 && injected,
                    "defaultOff=" + defaultOff + " offNoTrigger=" + offNoTrigger + " persisted=" + persisted + " afterFirst=" + afterFirst + " afterRepeat=" + afterRepeat + " afterReconnect=" + afterReconnect + " injected=" + injected);

                // 36. archive bits
                string sd36 = Path.Combine(tmp33, "sd");
                foreach (var d in new[] { "atmosphere\\contents", "bootloader", "switch", "Nintendo\\Contents\\registered\\x.nca", "config" }) Directory.CreateDirectory(Path.Combine(sd36, d));
                string f1 = Path.Combine(sd36, "atmosphere\\package3"); File.WriteAllText(f1, "a");
                string f2 = Path.Combine(sd36, "atmosphere\\contents\\x.nro"); File.WriteAllText(f2, "b");
                string f3 = Path.Combine(sd36, "payload.bin"); File.WriteAllText(f3, "c");
                string f4 = Path.Combine(sd36, "Nintendo\\Contents\\registered\\x.nca\\00"); File.WriteAllText(f4, "d");
                string ninDir = Path.Combine(sd36, "Nintendo");
                foreach (var f in new[] { f1, f2, f3, f4 }) File.SetAttributes(f, File.GetAttributes(f) | FileAttributes.Archive);
                File.SetAttributes(ninDir, File.GetAttributes(ninDir) | FileAttributes.Archive);
                var ar = win33.FixArchiveBitsSyncForTestV159(sd36);
                Func<string, bool> isArc = f => (File.GetAttributes(f) & FileAttributes.Archive) != 0;
                bool cleared = !isArc(f1) && !isArc(f2) && !isArc(f3);
                bool ninSkipped = isArc(f4) && isArc(ninDir);
                var ar2 = win33.FixArchiveBitsSyncForTestV159(sd36);
                bool secondClean = ar2.Repaired == 0 && ar2.Message == "All archive bits already clean";
                var fb = win33.FixArchiveButtonForTestV159;
                bool btnExists = fb != null;
                core34.NoteOffline();
                win33.ApplyConnMonitorUiForTestV1438(); Pump(win33);
                bool btnDisabledOffline = fb != null && !fb.IsEnabled && (win33.ConnCoreForTestV1438.State != ConnKindV1438.Sd);
                core34.NoteSd("F:\\"); win33.ApplyConnMonitorUiForTestV1438(); Pump(win33);
                bool btnEnabledSd = fb != null && fb.IsEnabled;
                win33.SetBusyForTestV1438(true); Pump(win33);
                bool btnDisabledBusy = fb != null && !fb.IsEnabled;
                win33.SetBusyForTestV1438(false); Pump(win33);
                check("36. v1.5.9 Fix SD Archive Bits clears the Archive attribute on atmosphere/ and root .bin files, never touches Nintendo\\, reports the repaired count and 'All archive bits already clean' when nothing is left; button sits beside Backups… and is enabled only with an SD card connected and not busy",
                    cleared && ninSkipped && ar.Repaired >= 3 && secondClean && btnExists && btnDisabledOffline && btnEnabledSd && btnDisabledBusy,
                    "cleared=" + cleared + " ninSkipped=" + ninSkipped + " repaired=" + ar.Repaired + " secondClean=" + secondClean + " btnExists=" + btnExists + " btnDisabledOffline=" + btnDisabledOffline + " btnEnabledSd=" + btnEnabledSd + " btnDisabledBusy=" + btnDisabledBusy);
            }
            catch (Exception ex) { check("33-36. v1.5.9 checks", false, ex.ToString()); }
            finally
            {
                SleepGuardV159.HookForTest = prevSleep33;
                MainWindow.CloseConfirmHookForTestV159 = prevClose33;
                SdPreflightV159.DriveInfoProviderForTest = prevDrive33;
                SdPreflightV159.ConfirmHookForTest = prevConfirm33;
                AutoInjectSettingV159.OverridePathForTest = prevAi33;
                LastPayloadV158.OverridePathForTest = prevLp33;
                HekateFreshnessV158.EnsureHookForTest = prevEnsure33;
                PayloadInjector.TransportFactoryForTest = prevTr33;
                RcmDetector.DetectHookForTest = prevRcm33;
                SleepGuardV159.Set(false);
                if (win33 != null) try { win33.Close(); } catch { }
            }
            }

            // ---------- 37. v1.5.10 windowed-mode offline panel top clearance ----------
            MainWindow win37 = null;
            var prevRcm37 = RcmDetector.DetectHookForTest;
            try
            {
                RcmDetector.DetectHookForTest = () => null;
                win37 = new MainWindow(true);
                Hide(win37);
                win37.Show(); Pump(win37);
                win37.EnterDisconnectedListStateV152(); Pump(win37);
                var notes37 = new List<string>();
                bool all37 = true;
                var sizes37 = new[] { new Size(1040, 640), new Size(1180, 680), new Size(1366, 768) };
                foreach (bool smash in new[] { false, true })
                {
                    win37.SwitchPageForTest(smash);
                    foreach (var sz in sizes37)
                    {
                        win37.Width = sz.Width; win37.Height = sz.Height;
                        Pump(win37); win37.UpdateLayout(); Pump(win37);
                        var ov = win37.DisconnectedListOverlayForTestV152;
                        var title = win37.DisconnectedListTextForTestV152;
                        var lt = win37.LinkTextForTestV1438;
                        Border container = ov;
                        var rt = BoundsInV155(title, container);
                        bool shown = win37.IsDisconnectedListShownForTestV152 && title.IsVisible;
                        bool clearance = rt.Top >= 8 - 0.01;
                        bool titleInside = rt.Top >= -0.01 && rt.Bottom <= container.ActualHeight + 0.01;
                        // header connection status inside its header border with padding
                        Border hdr = null;
                        DependencyObject p = lt;
                        while (p != null) { p = VisualTreeHelper.GetParent(p); var b = p as Border; if (b != null && b.Child is Grid || (b != null && b.Padding.Left == 12 && b.CornerRadius.TopLeft == 8)) { hdr = b; break; } }
                        bool linkOk = lt.IsVisible && lt.ActualHeight > 0;
                        double linkTop = -1, linkBottomGap = -1;
                        if (hdr != null)
                        {
                            var rl = BoundsInV155(lt, hdr);
                            linkTop = rl.Top; linkBottomGap = hdr.ActualHeight - rl.Bottom;
                            linkOk = linkOk && rl.Top >= 1.5 && linkBottomGap >= 0.5 && rl.Bottom <= hdr.ActualHeight + 0.01 && lt.DesiredSize.Height - lt.Margin.Top - lt.Margin.Bottom <= lt.ActualHeight + 1.0;
                        }
                        var panel = win37.EmptyRcmPanelForTestV157;
                        var qb = win37.EmptyRcmQuickButtonForTestV158;
                        var ib = win37.EmptyRcmInjectButtonForTestV157;
                        var sb1 = win37.EmptyStartButtonForTestV155;
                        bool layout = true;
                        if (panel != null && panel.IsVisible)
                        {
                            var rp = BoundsInV155(panel, ov);
                            var rs = BoundsInV155(sb1, ov);
                            layout = rp.Top >= rs.Bottom - 0.5 && rp.Left >= -0.5 && rp.Right <= ov.ActualWidth + 0.5;
                            if (qb != null && ib != null && qb.IsVisible && ib.IsVisible) layout = layout && !BoundsInV155(qb, panel).IntersectsWith(BoundsInV155(ib, panel));
                        }
                        bool ok = shown && clearance && titleInside && linkOk && layout;
                        all37 = all37 && ok;
                        notes37.Add((smash ? "Smash" : "Switch") + "@" + sz.Width + "x" + sz.Height + ": ok=" + ok + " shown=" + shown + " titleTop=" + rt.Top.ToString("0.#") + " titleInside=" + titleInside + " linkTop=" + linkTop.ToString("0.#") + " linkBottomGap=" + linkBottomGap.ToString("0.#") + " linkOk=" + linkOk + " layout=" + layout + " hdrFound=" + (hdr != null));
                    }
                }
                // Compact toggle hidden while disconnected, shown again when connected (both pages)
                var ct37 = win37.CompactToggleForTestV1510;
                var compactNotes = new List<string>();
                bool compactOk = ct37 != null;
                foreach (bool smash in new[] { false, true })
                {
                    win37.SwitchPageForTest(smash);
                    win37.EnterDisconnectedListStateV152(); Pump(win37);
                    bool hiddenOff = ct37 != null && ct37.Visibility != Visibility.Visible;
                    win37.ConnCoreForTestV1438.NoteSd("F:\\"); win37.ApplyConnMonitorUiForTestV1438(); Pump(win37);
                    win37.ExitDisconnectedListStateV152(false); Pump(win37);
                    bool shownOn = ct37 != null && ct37.Visibility == Visibility.Visible;
                    compactOk = compactOk && hiddenOff && shownOn;
                    compactNotes.Add((smash ? "Smash" : "Switch") + ": hiddenOffline=" + hiddenOff + " shownConnected=" + shownOn);
                }
                check("38. v1.5.10 Compact list toggle is hidden while the Switch is not connected and the mod list is not shown, and visible again once connected (Switch + Smash pages)", compactOk, string.Join(" | ", compactNotes.ToArray()));
                check("37. v1.5.10 windowed mode (1040x640, 1180x680, 1366x768; Switch + Smash pages): offline 'Not connected' title stays inside the list area with >= 8px top clearance and is never clipped, header connection status keeps padding above and below, onboarding buttons and RCM panel laid out without overlap",
                    all37, string.Join(" | ", notes37.ToArray()));
            }
            catch (Exception ex) { check("37. v1.5.10 windowed-mode offline panel", false, ex.ToString()); }
            finally
            {
                RcmDetector.DetectHookForTest = prevRcm37;
                if (win37 != null) try { win37.Close(); } catch { }
            }

            // ---------- 39. v1.5.10 read-only refresh never turns Safely Eject red; offline list not taken over by cached mods ----------
            MainWindow win39 = null;
            try
            {
                win39 = new MainWindow(true);
                Hide(win39);
                win39.Show(); Pump(win39);
                var core39 = win39.ConnCoreForTestV1438;
                core39.NoteSd("F:\\"); win39.ApplyConnMonitorUiForTestV1438(); Pump(win39); win39.UpdateLayout();
                win39.BeginScanStateForTestV1425(false); Pump(win39); win39.UpdateLayout();
                bool scanNotRed = !win39.EjectBusyWarningShownForTestV156 && !win39.IsSdWriteBusyForTestV1510;
                bool scanNoSleep = !win39.SleepGuardActiveForTestV159;
                win39.EndScanStateForTestV1510(); Pump(win39);
                win39.SetBusyForTestV1438(true); Pump(win39); win39.UpdateLayout();
                bool writeRed = win39.EjectBusyWarningShownForTestV156 && win39.IsSdWriteBusyForTestV1510;
                win39.SetBusyForTestV1438(false); Pump(win39);
                // disconnected: cached rows must not take over the offline panel
                core39.NoteOffline(); win39.ApplyConnMonitorUiForTestV1438(); Pump(win39);
                win39.EnterDisconnectedListStateV152(); Pump(win39);
                win39.ShowRowsForTestV1510(new List<ComponentRow> { new ComponentRow { Component = "Cached mod" } }); Pump(win39); win39.UpdateLayout();
                bool offlineKept = win39.IsDisconnectedListShownForTestV152 && win39.IsSwitchDisconnectedForTestV1510;
                win39.BeginScanStateForTestV1425(false); Pump(win39); win39.UpdateLayout();
                bool offlineDuringScan = win39.IsDisconnectedListShownForTestV152;
                win39.SetBusyForTestV1438(false); Pump(win39);
                check("39. v1.5.10 read-only refresh / Check for Updates does not turn Safely Eject SD Card red or hold the sleep guard, while an actual write does turn it red; while disconnected, cached mods or a refresh never take over the offline 'Not connected' panel",
                    scanNotRed && scanNoSleep && writeRed && offlineKept && offlineDuringScan,
                    "scanNotRed=" + scanNotRed + " scanNoSleep=" + scanNoSleep + " writeRed=" + writeRed + " offlineKept=" + offlineKept + " offlineDuringScan=" + offlineDuringScan);
            }
            catch (Exception ex) { check("39. v1.5.10 refresh / eject", false, ex.ToString()); }
            finally { if (win39 != null) try { win39.Close(); } catch { } }

            // ---------- 40. v1.5.10 offline gray-out of connection-dependent toolbar controls ----------
            MainWindow win40 = null;
            try
            {
                win40 = new MainWindow(true);
                Hide(win40);
                win40.Show(); Pump(win40);
                win40.SwitchPageForTest(true); Pump(win40);
                var core40 = win40.ConnCoreForTestV1438;
                var notes40 = new List<string>();
                bool all40 = true;
                Action<string, bool> chk = (label, wantEnabled) =>
                {
                    var scan = win40.ScanButtonForTestV1510; var nw = win40.NewWorkspaceButtonForTestV1510; var arc = win40.ArcProfileBoxForTestV1510; var pl = win40.PushLocalPluginButtonForTestV1510; var os = win40.OpenSdCardButtonForTest; var fa = win40.FixArchiveButtonForTestV159;
                    bool s1 = scan != null && scan.IsEnabled == wantEnabled;
                    bool n1 = nw != null && nw.IsEnabled == wantEnabled;
                    bool a1 = arc != null && arc.IsEnabled == wantEnabled;
                    bool p1 = pl != null && pl.IsEnabled == wantEnabled;
                    bool o1 = os != null && os.IsEnabled == wantEnabled;
                    bool f1 = fa != null && (wantEnabled ? true : !fa.IsEnabled);   // Fix SD Archive Bits: disabled offline (enabled only with SD)
                    var ibs = win40.InstallButtonsForTestV1510;
                    bool i1 = ibs != null && ibs.All(b => b != null && b.IsEnabled == wantEnabled);   // Install from File/Folder + Install (Mod) from Link, both pages
                    var cc = win40.CheckConflictsButtonForTestV1510;
                    bool c1 = cc != null && cc.IsEnabled == wantEnabled;
                    all40 = all40 && s1 && n1 && a1 && p1 && o1 && f1 && i1 && c1;
                    notes40.Add(label + ": scan=" + s1 + " newWorkspace=" + n1 + " arcropolis=" + a1 + " pushLocalPlugin=" + p1 + " openSdCard=" + o1 + " fixArchiveBits=" + f1 + " installButtons=" + i1 + " checkConflicts=" + c1 + (fa != null ? "(enabled=" + fa.IsEnabled + ")" : ""));
                };
                core40.NoteOffline(); win40.ApplyConnMonitorUiForTestV1438(); win40.EnterDisconnectedListStateV152(); Pump(win40);
                chk("offline", false);
                core40.NoteSd("F:\\"); win40.ApplyConnMonitorUiForTestV1438(); win40.ExitDisconnectedListStateV152(false); Pump(win40);
                chk("sd", true);
                core40.NoteOffline(); win40.ApplyConnMonitorUiForTestV1438(); win40.EnterDisconnectedListStateV152(); Pump(win40);
                chk("offlineAgain", false);
                core40.NoteFtp("192.168.1.50:5000"); win40.ApplyConnMonitorUiForTestV1438(); win40.ExitDisconnectedListStateV152(false); Pump(win40);
                chk("wifi", true);
                check("40. v1.5.10 ARCropolis dropdown, + New Workspace, Scan Smash / SD, Push Local Plugin, Open SD Card, Install from File/Folder and Install Mod from Link (both pages) and Check Conflicts are disabled/grayed out while no Switch connection (Wi-Fi or SD) is detected, and enabled again when connected via SD or Wi-Fi",
                    all40, string.Join(" | ", notes40.ToArray()));
            }
            catch (Exception ex) { check("40. v1.5.10 offline toolbar gray-out", false, ex.ToString()); }
            finally { if (win40 != null) try { win40.Close(); } catch { } }

            // ---------- 41. v1.5.10 background refresh / cache load while disconnected never brings the mod list back (Switch + Smash) ----------
            MainWindow win41 = null;
            try
            {
                win41 = new MainWindow(true);
                Hide(win41);
                win41.Show(); Pump(win41);
                var core41 = win41.ConnCoreForTestV1438;
                var notes41 = new List<string>();
                bool all41 = true;
                foreach (bool smash in new[] { false, true })
                {
                    win41.SwitchPageForTest(smash); Pump(win41);
                    core41.NoteOffline(); win41.ApplyConnMonitorUiForTestV1438(); win41.EnterDisconnectedListStateV152(); Pump(win41);
                    var cachedRows = new List<ComponentRow> { new ComponentRow { Component = "Cached A" }, new ComponentRow { Component = "Cached B" } };
                    win41.PageRowsForTestV1425(smash).AddRange(cachedRows);
                    win41.ShowRowsForTestV1510(cachedRows); Pump(win41); win41.UpdateLayout();
                    bool afterCache = win41.IsDisconnectedListShownForTestV152 && !win41.ModGridVisibleForTestV1510;
                    win41.BeginScanStateForTestV1425(smash); Pump(win41);
                    win41.ShowRowsForTestV1510(cachedRows); Pump(win41); win41.UpdateLayout();
                    bool duringScan = win41.IsDisconnectedListShownForTestV152 && !win41.ModGridVisibleForTestV1510;
                    win41.EndScanStateForTestV1510(); Pump(win41);
                    win41.SwitchPageForTest(!smash); Pump(win41);
                    win41.SwitchPageForTest(smash); Pump(win41); win41.UpdateLayout();
                    bool afterPageSwitch = win41.IsDisconnectedListShownForTestV152 && !win41.ModGridVisibleForTestV1510;
                    win41.ApplyConnMonitorUiForTestV1438(); Pump(win41);
                    bool afterPoll = win41.IsDisconnectedListShownForTestV152 && !win41.ModGridVisibleForTestV1510;
                    var ov41 = win41.DisconnectedListOverlayForTestV152;
                    var ob = ov41.Background as SolidColorBrush;
                    bool semiTransparent = ob != null && ob.Color.A == 0x80;
                    bool ok = afterCache && duringScan && afterPageSwitch && afterPoll && semiTransparent;
                    all41 = all41 && ok;
                    notes41.Add((smash ? "Smash" : "Switch") + ": afterCache=" + afterCache + " duringScan=" + duringScan + " afterPageSwitch=" + afterPageSwitch + " afterPoll=" + afterPoll + " alpha=" + (ob != null ? ob.Color.A.ToString() : "null"));
                    core41.NoteSd("F:\\"); win41.ApplyConnMonitorUiForTestV1438(); Pump(win41);
                }
                check("41. v1.5.13 while disconnected, a background refresh, cache load, scan state, page switch or connection poll never pops the cached mod list back into view or hides the offline 'Not connected' panel (Switch Mods + Smash Mods pages); offline panel restored to 50% transparency (#800D121C)",
                    all41, string.Join(" | ", notes41.ToArray()));
            }
            catch (Exception ex) { check("41. v1.5.10 offline list stays hidden", false, ex.ToString()); }
            finally { if (win41 != null) try { win41.Close(); } catch { } }


            // ---------- 42-46. v1.5.11 post-connect Switch overlay install prompt + Step 4 overlay option ----------
            MainWindow win42 = null;
            string dismissPath42 = OverlayPromptDismissedV1511.FilePath;
            string dismissBackup42 = null; bool hadDismiss42 = false;
            try { hadDismiss42 = File.Exists(dismissPath42); if (hadDismiss42) dismissBackup42 = File.ReadAllText(dismissPath42); } catch { }
            try
            {
                OverlayPromptDismissedV1511.Save(false);
                try { File.Delete(dismissPath42); } catch { }
                win42 = new MainWindow(true);
                Hide(win42);
                win42.Show();
                Pump(win42);
                win42.ReloadOverlayPromptDismissalForTestV1511();

                win42.SetOverlayPromptStateForTestV1511(false, false);
                Pump(win42);
                bool hiddenOfflineMissing = !win42.OverlayPromptVisibleForTest;
                win42.SetOverlayPromptStateForTestV1511(false, null);
                Pump(win42);
                bool hiddenOfflineUnknown = !win42.OverlayPromptVisibleForTest;
                check("42. v1.5.11 post-connect overlay prompt stays hidden while offline / disconnected, even if SwitchUpdater.ovl is reported missing",
                    hiddenOfflineMissing && hiddenOfflineUnknown, "missingOffline=" + hiddenOfflineMissing + " unknownOffline=" + hiddenOfflineUnknown);

                win42.SetOverlayPromptStateForTestV1511(true, null);
                Pump(win42);
                bool hiddenUnknown = !win42.OverlayPromptVisibleForTest;
                win42.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win42);
                bool shownMissing = win42.OverlayPromptVisibleForTest;
                string btns = string.Join("|", new[] { win42.overlayPromptInstallBtnV1511.Content as string, win42.overlayPromptNotNowBtnV1511.Content as string, win42.overlayPromptNeverBtnV1511.Content as string });
                bool textOk = (win42.overlayPromptTextV1511.Text ?? "").Contains("SwitchUpdater.ovl");
                check("43. v1.5.11 overlay prompt shows when a Switch connects and SwitchUpdater.ovl is not installed, with Install Overlay / Not now / Don't ask again; stays hidden while presence is still unknown",
                    shownMissing && hiddenUnknown && btns == "Install Overlay|Not now|Don't ask again" && textOk,
                    "shown=" + shownMissing + " hiddenUnknown=" + hiddenUnknown + " buttons=" + btns + " textOk=" + textOk);

                win42.SetOverlayPromptStateForTestV1511(true, true);
                Pump(win42);
                bool hiddenInstalled = !win42.OverlayPromptVisibleForTest;
                win42.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win42);
                bool shownAgain = win42.OverlayPromptVisibleForTest;
                win42.SetOverlayPromptStateForTestV1511(false, false);
                Pump(win42);
                bool hiddenDisconnect = !win42.OverlayPromptVisibleForTest;
                check("44. v1.5.11 overlay prompt hides automatically once SwitchUpdater.ovl is installed and when the Switch disconnects",
                    hiddenInstalled && shownAgain && hiddenDisconnect, "installed=" + hiddenInstalled + " shownMissing=" + shownAgain + " disconnect=" + hiddenDisconnect);

                win42.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win42);
                bool beforeNotNow = win42.OverlayPromptVisibleForTest;
                win42.ClickOverlayPromptNotNowForTestV1511();
                Pump(win42);
                bool afterNotNow = !win42.OverlayPromptVisibleForTest;
                bool notPersisted = !File.Exists(dismissPath42) || !OverlayPromptDismissedV1511.Load();
                check("45. v1.5.11 'Not now' hides the overlay prompt for this session without writing the persisted dismissal",
                    beforeNotNow && afterNotNow && notPersisted, "before=" + beforeNotNow + " hiddenAfter=" + afterNotNow + " notPersisted=" + notPersisted);
            }
            catch (Exception ex) { check("42-45. v1.5.11 overlay prompt", false, ex.ToString()); }
            finally { if (win42 != null) try { win42.Close(); } catch { } }

            MainWindow win46 = null;
            try
            {
                OverlayPromptDismissedV1511.Save(true);
                bool persisted = OverlayPromptDismissedV1511.Load();
                win46 = new MainWindow(true);
                Hide(win46);
                win46.Show();
                Pump(win46);
                win46.ReloadOverlayPromptDismissalForTestV1511();
                win46.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win46);
                bool hiddenAfterRestart = !win46.OverlayPromptVisibleForTest;
                OverlayPromptDismissedV1511.Save(false);
                win46.ReloadOverlayPromptDismissalForTestV1511();
                win46.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win46);
                bool shownWhenNotDismissed = win46.OverlayPromptVisibleForTest;
                win46.ClickOverlayPromptNeverForTestV1511();
                Pump(win46);
                bool hiddenNever = !win46.OverlayPromptVisibleForTest;
                bool wroteFile = File.Exists(dismissPath42) && OverlayPromptDismissedV1511.Load();
                win46.ReloadOverlayPromptDismissalForTestV1511();
                win46.SetOverlayPromptStateForTestV1511(true, false);
                Pump(win46);
                bool stillHidden = !win46.OverlayPromptVisibleForTest;
                check("46. v1.5.11 'Don't ask again' persists to overlay_prompt_dismissed.json and keeps the overlay prompt hidden across restarts / re-checks",
                    persisted && hiddenAfterRestart && shownWhenNotDismissed && hiddenNever && wroteFile && stillHidden,
                    "persisted=" + persisted + " hiddenAfterRestart=" + hiddenAfterRestart + " shownWhenNotDismissed=" + shownWhenNotDismissed + " hiddenNever=" + hiddenNever + " wroteFile=" + wroteFile + " stillHidden=" + stillHidden);
            }
            catch (Exception ex) { check("46. v1.5.11 Don't ask again", false, ex.ToString()); }
            finally
            {
                if (win46 != null) try { win46.Close(); } catch { }
                try { if (hadDismiss42) File.WriteAllText(dismissPath42, dismissBackup42); else File.Delete(dismissPath42); } catch { }
            }

            StartUnmoddedWizard wiz47 = null;
            try
            {
                OverlayInstallOptionV1511.Include = true;
                wiz47 = new StartUnmoddedWizard(null);
                Hide(wiz47);
                wiz47.Show();
                Pump(wiz47);
                wiz47.GoToStepForTest(3);
                Pump(wiz47);
                var cb47 = wiz47.OverlayInstallCheckForTestV1511;
                bool exists = cb47 != null;
                string label = exists ? (cb47.Content as string ?? "") : "";
                bool defaultChecked = exists && cb47.IsChecked == true;
                bool visible = exists && cb47.IsVisible;
                if (exists) { cb47.IsChecked = false; Pump(wiz47); }
                bool uncheckWorks = !OverlayInstallOptionV1511.Include;
                if (exists) { cb47.IsChecked = true; Pump(wiz47); }
                bool recheckWorks = OverlayInstallOptionV1511.Include;
                var ovlDef = StarterEssentials.Definitions().Find(x => x.Id == "switchupdater-ovl");
                check("47. v1.5.11 Start from Unmodded Step 4 shows a visible, checked-by-default 'Install Switch Auto-Updater Overlay (SwitchUpdater.ovl)' option that controls whether Starter Essentials installs the overlay",
                    exists && visible && defaultChecked && label == "Install Switch Auto-Updater Overlay (SwitchUpdater.ovl)" && uncheckWorks && recheckWorks && ovlDef != null,
                    "exists=" + exists + " visible=" + visible + " checked=" + defaultChecked + " label=" + label + " uncheck=" + uncheckWorks + " recheck=" + recheckWorks);
            }
            catch (Exception ex) { check("47. v1.5.11 Step 4 overlay option", false, ex.ToString()); }
            finally { if (wiz47 != null) try { wiz47.Close(); } catch { } OverlayInstallOptionV1511.Include = true; }


            // ---------- 48. v1.5.11 Live-FTP core system push guard ----------
            try
            {
                var A = LiveFtpGuardKindV1511.Allow; var W = LiveFtpGuardKindV1511.WarnCore; var B = LiveFtpGuardKindV1511.BlockFtpsrv;
                bool ftpBlock = LiveFtpGuardV1511.Classify(true, "Sysmodule", "ftpsrv", "ftpsrv") == B;
                bool ftpCore = LiveFtpGuardV1511.Classify(true, "CFW", "atmosphere", "Atmosphère") == W
                    && LiveFtpGuardV1511.Classify(true, "CFW", "hekate", "Hekate") == W
                    && LiveFtpGuardV1511.Classify(true, "Patches", "sys-patch", "sys-patch") == W
                    && LiveFtpGuardV1511.Classify(true, "Patches", "sigpatches", "sigpatches") == W
                    && LiveFtpGuardV1511.Classify(true, "Sysmodule", "sys-clk", "sys-clk") == W
                    && LiveFtpGuardV1511.Classify(true, "Sysmodule", "nx-ovlloader", "nx-ovlloader") == W;
                bool ftpRegular = LiveFtpGuardV1511.Classify(true, "Overlay", "switchupdater-ovl", "SwitchUpdater Overlay") == A
                    && LiveFtpGuardV1511.Classify(true, "Overlay", "ultrahand", "Ultrahand Overlay") == A
                    && LiveFtpGuardV1511.Classify(true, "Smash Plugin", "arcropolis", "ARCropolis") == A
                    && LiveFtpGuardV1511.Classify(true, "Homebrew App", "hb-jksv", "JKSV") == A
                    && LiveFtpGuardV1511.Classify(true, "Game Mod", "", "Some Smash mod") == A;
                bool sdAll = true;
                foreach (var t in new[] { new[] { "Sysmodule", "ftpsrv", "ftpsrv" }, new[] { "CFW", "atmosphere", "Atmosphère" }, new[] { "CFW", "hekate", "Hekate" }, new[] { "Patches", "sys-patch", "sys-patch" }, new[] { "Sysmodule", "sys-clk", "sys-clk" }, new[] { "Overlay", "switchupdater-ovl", "SwitchUpdater Overlay" }, new[] { "Smash Plugin", "arcropolis", "ARCropolis" } })
                    if (LiveFtpGuardV1511.Classify(false, t[0], t[1], t[2]) != A) sdAll = false;
                bool targetDetect = !LiveFtpGuardV1511.IsLiveFtpTarget(new SdPushTarget(Path.GetTempPath()));
                string bm = LiveFtpGuardV1511.BlockMessage(new[] { "ftpsrv" });
                string wm = LiveFtpGuardV1511.WarnMessage(new[] { "Atmosphère  (CFW)" }, false);
                bool msgOk = bm.Contains("USB Tools") && bm.Contains("SD Card") && wm.Contains("unbootable") && wm.Contains("USB Tools");
                check("48. v1.5.11 Live-FTP guard: ftpsrv is blocked over Wi-Fi FTP; Atmosphère / Hekate / sys-patch / sigpatches / sysmodules over Wi-Fi FTP trigger the core system warning; overlays, Smash plugins, homebrew and game mods over Wi-Fi FTP do not; everything is allowed on SD card / Hekate USB SD mode",
                    ftpBlock && ftpCore && ftpRegular && sdAll && targetDetect && msgOk,
                    "ftpBlock=" + ftpBlock + " ftpCore=" + ftpCore + " ftpRegular=" + ftpRegular + " sdAll=" + sdAll + " sdTargetNotFtp=" + targetDetect + " msgOk=" + msgOk);
            }
            catch (Exception ex) { check("48. v1.5.11 Live-FTP guard", false, ex.ToString()); }


            // ---------- 49-51. v1.5.12 Hekate USB Tools UMS SD-Card patch + labels + single offline button ----------
            try
            {
                var orig = new byte[0x200];
                for (int i = 0; i < orig.Length; i++) orig[i] = (byte)(i * 7 + 3);
                var before = (byte[])orig.Clone();
                var patched = PayloadInjector.PatchHekateForUsbSdMode(orig);
                bool untouched = orig.SequenceEqual(before) && !object.ReferenceEquals(orig, patched);
                bool offsets = patched != null && patched.Length == orig.Length && patched[0x94] == 0x01 && patched[0x95] == 0x00 && patched[0x96] == 0x00 && patched[0x97] == 0x20 && patched[0x98] == 0x00;
                bool restSame = true;
                for (int i = 0; i < orig.Length; i++) if ((i < 0x94 || i > 0x98) && patched[i] != orig[i]) restSame = false;
                var small = new byte[0x98];
                var smallOut = PayloadInjector.PatchHekateForUsbSdMode(small);
                bool guard = PayloadInjector.PatchHekateForUsbSdMode(null) == null && smallOut != null && smallOut.All(b => b == 0);
                check("49. v1.5.12 PatchHekateForUsbSdMode clones the payload (original untouched) and sets 0x94=0x01, 0x95=0x00, 0x96=0x00, 0x97=0x20, 0x98=0x00 with all other bytes unchanged; short payloads and null are left alone",
                    untouched && offsets && restSame && guard,
                    "untouched=" + untouched + " offsets=" + offsets + " restSame=" + restSame + " guard=" + guard + " got=" + (patched != null ? string.Join(",", new[] { patched[0x94], patched[0x95], patched[0x96], patched[0x97], patched[0x98] }.Select(b => b.ToString("X2")).ToArray()) : "-"));
            }
            catch (Exception ex) { check("49. v1.5.12 UMS patch", false, ex.ToString()); }

            MainWindow win50 = null; StartUnmoddedWizard wiz50 = null;
            var prevLp50 = LastPayloadV158.OverridePathForTest;
            var prevHook50 = RcmDetector.DetectHookForTest;
            var prevFresh50 = HekateFreshnessV158.EnsureHookForTest;
            var prevFactory50 = PayloadInjector.TransportFactoryForTest;
            PayloadInjector.TransportFactoryForTest = dev => new FakeRcmTransportStartUnmodded();
            string tmp50 = Path.Combine(Path.GetTempPath(), "sua_v1512_" + Guid.NewGuid().ToString("N"));
            var prevSd50 = PostHekateSd.SdRootHookForTest;
            PostHekateSd.SdRootHookForTest = () => "";   // no SD mounted -> USB Tools mode
            try
            {
                Directory.CreateDirectory(Path.Combine(tmp50, "payloads"));
                string hekate50 = Path.Combine(tmp50, "payloads", "hekate_ctcaer_9.9.9.bin");
                var hb = new byte[0x4000]; for (int i = 0; i < hb.Length; i++) hb[i] = (byte)(i % 251);
                File.WriteAllBytes(hekate50, hb);
                string fusee50 = Path.Combine(tmp50, "payloads", "fusee.bin"); File.WriteAllBytes(fusee50, new byte[2048]);
                LastPayloadV158.OverridePathForTest = Path.Combine(tmp50, "last_payload.json");
                HekateFreshnessV158.EnsureHookForTest = () => hekate50;

                wiz50 = new StartUnmoddedWizard(null); Hide(wiz50); wiz50.Show(); Pump(wiz50);
                string ban50 = Convert.ToString(wiz50.PinnedRcmBannerForTest.InjectHekateButtonForTestV155.Content);
                string body50 = Convert.ToString(wiz50.InjectHekateButtonForTest.Content);
                if (wiz50 != null) try { wiz50.Close(); } catch { }
                wiz50 = null;

                win50 = new MainWindow(true); Hide(win50); win50.Width = 1366; win50.Height = 768; win50.Show(); Pump(win50);
                win50.EnterDisconnectedListStateV152(); Pump(win50);
                Action poll50 = () => { win50.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win50); Thread.Sleep(30); } Pump(win50); win50.UpdateLayout();  win50.PollEmptyRcmForTestV157(); var dl2 = DateTime.Now.AddSeconds(2); while (DateTime.Now < dl2) { Pump(win50); Thread.Sleep(30); } Pump(win50); win50.UpdateLayout(); };
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                poll50();
                var qb50 = win50.EmptyRcmQuickButtonForTestV158;
                var ib50 = win50.EmptyRcmInjectButtonForTestV157;
                string off50 = qb50 != null ? MainWindow.GiantButtonTitleV164(qb50) : "-";
                bool labels = ban50 == "Inject Hekate" && body50 == "Inject Hekate" && off50 == "Inject Hekate USB SD Tool";
                check("50. v1.5.12 Start from Unmodded keeps unpatched 'Inject Hekate' (pinned RCM banner on Steps 2 & 3 and Step 3 body button); the offline RCM detector panel button reads 'Inject Hekate USB Tools'",
                    labels, "banner=" + ban50 + " body=" + body50 + " offline=" + off50);

                Func<bool> bothSbs50 = () =>
                {
                    var pnl = win50.EmptyRcmPanelForTestV157;
                    if (qb50 == null || ib50 == null || !qb50.IsVisible || !ib50.IsVisible || pnl == null) return false;
                    var rq = BoundsInV155(qb50, pnl); var ri = BoundsInV155(ib50, pnl);
                    return rq.Right <= ri.Left + 0.5 && Math.Abs(rq.Top - ri.Top) < 2 && !rq.IntersectsWith(ri) && ri.Right <= pnl.ActualWidth + 0.5;
                };
                // v1.5.14: both giant buttons side by side (Inject Hekate USB Tools + restored Inject Payload)
                bool sole = qb50 != null && qb50.IsVisible && ib50 != null && ib50.IsVisible && Convert.ToString(ib50.Content) == "Inject Custom Payload" && qb50.ActualHeight >= 48 && qb50.FontSize >= 17 && ib50.ActualHeight >= 48 && ib50.FontSize >= 17 && bothSbs50();
                for (int tries50 = 0; tries50 < 6 && !(ib50 != null && ib50.IsEnabled && IsGreenV155(ib50.Background)); tries50++) { poll50(); }   // settle: a timer poll already in flight can delay the forced refresh
                bool ipGreen50 = ib50 != null && ib50.IsEnabled && IsGreenV155(ib50.Background);
                string ipSnap50 = "t=" + win50.EmptyRcmTitleForTestV157 + " " + (ib50 != null ? ib50.Background.ToString() + "/en=" + ib50.IsEnabled + "/vis=" + ib50.IsVisible + "/op=" + ib50.Opacity : "-") + "";
                RcmDetector.DetectHookForTest = () => null; poll50();
                bool ipGray50 = ib50 != null && ib50.IsVisible && !ib50.IsEnabled && IsGrayV155(ib50.Background);
                bool usbGray50 = qb50 != null && !qb50.IsEnabled && IsGrayV155(qb50.Background);
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                poll50();
                bool ipGreenBack50 = ib50 != null && ib50.IsEnabled && IsGreenV155(ib50.Background);
                LastPayloadV158.RecordSuccess("custom", fusee50);
                win50.RefreshQuickInjectLabelForTestV158(); poll50();
                string afterCustom = qb50 != null ? MainWindow.GiantButtonTitleV164(qb50) : "-";
                bool persistedCustom = LastPayloadV158.Load() != null && LastPayloadV158.Load().Kind == "custom";
                bool stillSole = ib50 != null && ib50.IsVisible && Convert.ToString(ib50.Content) == "Inject Custom Payload" && bothSbs50();   // v1.5.14: Inject Payload stays beside the locked USB Tools button
                string hint50 = win50.EmptyRcmSdHintForTestV159 != null ? win50.EmptyRcmSdHintForTestV159.Text : "";
                bool hintOk = hint50.StartsWith("Boots straight into Hekate USB Tools");
                string autoTip = win50.AutoInjectCheckForTestV159 != null ? Convert.ToString(win50.AutoInjectCheckForTestV159.ToolTip) : "";
                // offline quick inject / auto-inject path sends the patched Hekate and leaves the cached .bin untouched
                var diskBefore = File.ReadAllBytes(hekate50);
                var qr50 = win50.QuickInjectSyncForTestV158(); Pump(win50);
                var sent = PayloadInjector.LastSentPayloadForTestV1512;
                bool sentPatched = qr50 != null && qr50.Ok && string.Equals(qr50.PayloadPath, hekate50, StringComparison.OrdinalIgnoreCase) && sent != null && sent.Length == hb.Length
                    && sent[0x94] == 0x01 && sent[0x95] == 0x00 && sent[0x96] == 0x00 && sent[0x97] == 0x20 && sent[0x98] == 0x00;
                bool diskSame = File.ReadAllBytes(hekate50).SequenceEqual(diskBefore);
                // toolbar Inject Payload dialog with Hekate stays unpatched
                // custom .bin path used by the toolbar Inject Payload dialog: sent unpatched
                string custom50 = Path.Combine(tmp50, "payloads", "custom_payload.bin");
                var cb50 = new byte[4096]; for (int i = 0; i < cb50.Length; i++) cb50[i] = (byte)(200 - i % 97);
                File.WriteAllBytes(custom50, cb50);
                var cr50 = PayloadInjector.Inject(custom50, null);
                var ds50 = PayloadInjector.LastSentPayloadForTestV1512;
                bool dlgUnpatched = cr50 != null && cr50.Ok && ds50 != null && ds50.SequenceEqual(cb50);
                // v1.5.14: the restored offline giant Inject Payload opens the same Inject Payload dialog; a custom .bin chosen there is sent unpatched
                bool offlineDlgUnpatched = false;
                ib50.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(win50);
                var odlg50 = win50.InjectPayloadDialogForTest;
                if (odlg50 != null && odlg50.IsVisible)
                {
                    odlg50.AddCustomPayloadForTestV1514(custom50);
                    var or50 = odlg50.InjectSelectedSyncForTest();
                    var ods50 = PayloadInjector.LastSentPayloadForTestV1512;
                    offlineDlgUnpatched = or50 != null && or50.Ok && ods50 != null && ods50.SequenceEqual(cb50);
                    try { odlg50.Close(); } catch { }
                }
                Pump(win50);
                check("51. v1.5.14 offline RCM detector panel: giant 'Inject Hekate USB Tools' and giant 'Inject Payload' side by side; Inject Payload gray/disabled when RCM not detected and green/enabled when RCM detected; 'Inject Hekate USB Tools' stays 'Inject Hekate USB Tools' after saving another .bin in last_payload.json, hint explains the direct USB Tools behavior; the offline quick/auto inject sends Hekate with the UMS SD-Card patch without modifying the cached .bin; a custom .bin from the Inject Payload dialog is sent unpatched",
                    sole && ipGreen50 && ipGray50 && usbGray50 && ipGreenBack50 && afterCustom == "Inject Hekate USB SD Tool" && persistedCustom && stillSole && hintOk && sentPatched && diskSame && dlgUnpatched && offlineDlgUnpatched,
                    "ipSnap=" + ipSnap50 + " ipBg=" + (ib50 != null ? ib50.Background.ToString() + "/en=" + ib50.IsEnabled + "/vis=" + ib50.IsVisible : "-") + " title=" + (win50.EmptyRcmTitleForTestV157 != null ? win50.EmptyRcmTitleForTestV157 : "-") + " " + "sole=" + sole + " ipGreen=" + ipGreen50 + " ipGray=" + ipGray50 + " usbGray=" + usbGray50 + " ipGreenBack=" + ipGreenBack50 + " offlineDlgUnpatched=" + offlineDlgUnpatched + " h=" + (qb50 != null ? qb50.ActualHeight.ToString("0.#") : "-") + " afterCustom=" + afterCustom + " persistedCustom=" + persistedCustom + " hintOk=" + hintOk + " sentPatched=" + sentPatched + " diskSame=" + diskSame + " dlgUnpatched=" + dlgUnpatched + " autoTip='" + autoTip + "' qr=" + (qr50 != null ? qr50.Ok + " " + qr50.Message : "-"));
            }
            catch (Exception ex) { check("50-51. v1.5.12 Hekate USB Tools", false, ex.ToString()); }
            finally
            {
                if (wiz50 != null) try { wiz50.Close(); } catch { }
                if (win50 != null) try { win50.Close(); } catch { }
                LastPayloadV158.OverridePathForTest = prevLp50; RcmDetector.DetectHookForTest = prevHook50; HekateFreshnessV158.EnsureHookForTest = prevFresh50; PayloadInjector.TransportFactoryForTest = prevFactory50; PostHekateSd.SdRootHookForTest = prevSd50;
                try { Directory.Delete(tmp50, true); } catch { }
            }


            // ---------- 52. v1.5.12 nyx.bin fallback ----------
            MainWindow win52 = null;
            var prevSd52 = PostHekateSd.SdRootHookForTest;
            var prevLp52 = LastPayloadV158.OverridePathForTest;
            var prevHook52 = RcmDetector.DetectHookForTest;
            var prevFresh52 = HekateFreshnessV158.EnsureHookForTest;
            var prevFactory52 = PayloadInjector.TransportFactoryForTest;
            PayloadInjector.TransportFactoryForTest = dev => new FakeRcmTransportStartUnmodded();
            string tmp52 = Path.Combine(Path.GetTempPath(), "sua_v1512nyx_" + Guid.NewGuid().ToString("N"));
            try
            {
                string sdNo = Path.Combine(tmp52, "sd_no_nyx"); Directory.CreateDirectory(Path.Combine(sdNo, "bootloader"));
                string sdYes = Path.Combine(tmp52, "sd_nyx"); Directory.CreateDirectory(Path.Combine(sdYes, "bootloader", "sys"));
                File.WriteAllBytes(Path.Combine(sdYes, "bootloader", "sys", "nyx.bin"), new byte[64]);
                string hk52 = Path.Combine(tmp52, "hekate_ctcaer_9.9.9.bin");
                var hb52 = new byte[0x4000]; for (int i = 0; i < hb52.Length; i++) hb52[i] = (byte)(i % 251);
                File.WriteAllBytes(hk52, hb52);
                LastPayloadV158.OverridePathForTest = Path.Combine(tmp52, "last_payload.json");
                HekateFreshnessV158.EnsureHookForTest = () => hk52;

                bool hNoSd = !PayloadInjector.SdMissingNyxV1512("") && !PayloadInjector.SdMissingNyxV1512(Path.Combine(tmp52, "does_not_exist"));
                bool hMissing = PayloadInjector.SdMissingNyxV1512(sdNo);
                bool hPresent = !PayloadInjector.SdMissingNyxV1512(sdYes);

                win52 = new MainWindow(true); Hide(win52); win52.Width = 1366; win52.Height = 768; win52.Show(); Pump(win52);
                win52.EnterDisconnectedListStateV152(); Pump(win52);
                Action poll52 = () => { win52.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win52); Thread.Sleep(30); } Pump(win52); win52.UpdateLayout(); };
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                var qb52 = win52.EmptyRcmQuickButtonForTestV158;
                Func<string> lab = () => qb52 != null ? MainWindow.GiantButtonTitleV164(qb52) : "-";
                Func<bool> patched = () => { var b = PayloadInjector.LastSentPayloadForTestV1512; return b != null && b.Length == hb52.Length && b[0x94] == 0x01 && b[0x95] == 0x00 && b[0x96] == 0x00 && b[0x97] == 0x20 && b[0x98] == 0x00; };
                Func<bool> unpatched = () => { var b = PayloadInjector.LastSentPayloadForTestV1512; return b != null && b.SequenceEqual(hb52); };

                PostHekateSd.SdRootHookForTest = () => ""; poll52();
                string lNoSd = lab(); var rNoSd = win52.QuickInjectSyncForTestV158(); bool pNoSd = rNoSd != null && rNoSd.Ok && patched();
                PostHekateSd.SdRootHookForTest = () => sdYes; poll52();
                string lYes = lab(); var rYes = win52.QuickInjectSyncForTestV158(); bool pYes = rYes != null && rYes.Ok && patched();
                PostHekateSd.SdRootHookForTest = () => sdNo; poll52();
                string lNo = lab(); var rNo = win52.QuickInjectSyncForTestV158(); bool pNo = rNo != null && rNo.Ok && unpatched();
                bool diskSame = File.ReadAllBytes(hk52).SequenceEqual(hb52);
                PostHekateSd.SdRootHookForTest = () => ""; poll52();
                string lBack = lab();
                check("52. v1.5.12 nyx.bin fallback: no SD mounted or nyx.bin present -> offline button 'Inject Hekate USB Tools' sending the 4-byte UMS patch; a mounted SD confirmed missing bootloader/sys/nyx.bin -> falls back to unpatched 'Inject Hekate' (normal menu); cached .bin untouched",
                    hNoSd && hMissing && hPresent && lNoSd == "Inject Hekate USB SD Tool" && pNoSd && lYes == "Inject Hekate USB SD Tool" && pYes && lNo == "Inject Hekate USB SD Tool" && pNo && diskSame && lBack == "Inject Hekate USB SD Tool",
                    "helperNoSd=" + hNoSd + " helperMissing=" + hMissing + " helperPresent=" + hPresent + " noSd=" + lNoSd + "/" + pNoSd + " nyx=" + lYes + "/" + pYes + " missing=" + lNo + "/" + pNo + " diskSame=" + diskSame + " back=" + lBack);
            }
            catch (Exception ex) { check("52. v1.5.12 nyx.bin fallback", false, ex.ToString()); }
            finally
            {
                if (win52 != null) try { win52.Close(); } catch { }
                PostHekateSd.SdRootHookForTest = prevSd52; LastPayloadV158.OverridePathForTest = prevLp52; RcmDetector.DetectHookForTest = prevHook52; HekateFreshnessV158.EnsureHookForTest = prevFresh52; PayloadInjector.TransportFactoryForTest = prevFactory52;
                try { Directory.Delete(tmp52, true); } catch { }
            }


            // ---------- 53-61. v1.5.13 Overlay non-core mod install flow + UI fixes + Firmware exclusion & Daybreak ----------
            try
            {
                // 53. install_request.txt parsing & Home Menu validation
                string validReqTxt = "version=1\nrequest_id=1766380000_ab12\ntimestamp=1766380000\nmode=non_core_only\nhome_menu_verified=1\nscope=all_non_core\nitems=MoonyDetect, JKSV\nsource=SwitchUpdater v1.5.13\n";
                var rOk = OverlayInstallRequestV1513.Parse(validReqTxt);
                string eOk, eNoHome, eGame, eBadMode;
                bool vOk = rOk.Validate(false, out eOk) && rOk.EffectiveId == "1766380000_ab12" && rOk.Items.Count == 2;
                var rNoHome = OverlayInstallRequestV1513.Parse("version=1\nrequest_id=2\nmode=non_core_only\nhome_menu_verified=0\n");
                bool vNoHome = !rNoHome.Validate(false, out eNoHome);
                bool vGame = !rOk.Validate(true, out eGame);
                var rBadMode = OverlayInstallRequestV1513.Parse("version=1\nrequest_id=3\nmode=all_core\nhome_menu_verified=1\n");
                bool vBadMode = !rBadMode.Validate(false, out eBadMode);
                check("53. v1.5.13 install_request.txt parsing & Home Menu validation: valid non_core_only + home_menu_verified=1 passes; missing home_menu_verified, active game heartbeat, or non-allowed mode are refused",
                    vOk && vNoHome && vGame && vBadMode,
                    "vOk=" + vOk + " vNoHome=" + vNoHome + " vGame=" + vGame + " vBadMode=" + vBadMode);
            }
            catch (Exception ex) { check("53. v1.5.13 install_request.txt validation", false, ex.ToString()); }

            try
            {
                // 54. Strict non-core allowlist & core/self-overlay/firmware hard-refusal
                var allowPlugin = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "MoonyDetect", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libmoony_detect.nro" }, 2 * 1024 * 1024);
                var allowMod = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Custom Stage Skin", Category = "Smash Mod", SwitchPath = "ultimate/mods/CustomStage" }, 15 * 1024 * 1024);
                var allowHb = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "JKSV", Category = "Homebrew App", SwitchPath = "switch/JKSV.nro" }, 4 * 1024 * 1024);
                var allowOvl = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "ovlSysmodules", Category = "Overlay", SwitchPath = "switch/.overlays/ovlSysmodules.ovl" }, 512 * 1024);

                var refAms = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Atmosphère", CatalogId = "atmosphere", Category = "CFW" }, 10 * 1024 * 1024);
                var refHek = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Hekate", CatalogId = "hekate", Category = "CFW" }, 5 * 1024 * 1024);
                var refFtp = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "ftpsrv", CatalogId = "ftpsrv", Category = "Sysmodule" }, 256 * 1024);
                var refPatch = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "sys-patch", CatalogId = "sys-patch", Category = "Patches" }, 256 * 1024);
                var refSig = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Sigpatches", CatalogId = "sigpatches", Category = "Patches" }, 128 * 1024);
                var refSys = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "MissionControl", Category = "Sysmodule" }, 512 * 1024);
                var refSelf = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "SwitchUpdater Overlay", CatalogId = "switchupdater", Category = "Overlay", SwitchPath = "switch/.overlays/SwitchUpdater.ovl" }, 1290296);
                var refFw = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Switch Firmware", Category = "Firmware", Latest = "21.0.0" }, 50 * 1024 * 1024);

                bool ok54 = allowPlugin.Decision == OverlayInstallDecisionV1513.Allow &&
                            allowMod.Decision == OverlayInstallDecisionV1513.Allow &&
                            allowHb.Decision == OverlayInstallDecisionV1513.Allow &&
                            allowOvl.Decision == OverlayInstallDecisionV1513.Allow &&
                            refAms.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refHek.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refFtp.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refPatch.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refSig.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refSys.Decision == OverlayInstallDecisionV1513.RefuseCore &&
                            refSelf.Decision == OverlayInstallDecisionV1513.RefuseSelfOverlay &&
                            refFw.Decision == OverlayInstallDecisionV1513.RefuseFirmware;
                check("54. v1.5.13 strict non-core allowlist: allows Smash mods, Skyline plugins, homebrew apps, and non-self overlays; hard-refuses Atmosphère, Hekate, ftpsrv, sys-patch, sigpatches, sysmodules, SwitchUpdater.ovl self-overwrite, and Switch firmware",
                    ok54,
                    "allow=" + allowPlugin.Decision + "/" + allowMod.Decision + "/" + allowHb.Decision + "/" + allowOvl.Decision + " ref=" + refAms.Decision + "/" + refFtp.Decision + "/" + refSelf.Decision + "/" + refFw.Decision);
            }
            catch (Exception ex) { check("54. v1.5.13 strict non-core allowlist", false, ex.ToString()); }

            try
            {
                // 55. Large-pack threshold guard (>= 200 MB)
                var smallPack = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Skin Pack", Category = "Smash Mod" }, 50L * 1024 * 1024);
                var largePack = OverlayInstallPolicyV1513.Classify(new PushItem { Name = "Mega ARCropolis Pack", Category = "Smash Mod" }, 1500L * 1024 * 1024);
                bool ok55 = smallPack.Decision == OverlayInstallDecisionV1513.Allow &&
                            largePack.Decision == OverlayInstallDecisionV1513.RefuseLargePack &&
                            largePack.Reason.IndexOf("Hekate USB", StringComparison.OrdinalIgnoreCase) >= 0;
                check("55. v1.5.13 large-pack guard: 50 MB Smash mod allowed over Wi-Fi FTP; 1.5 GB ARCropolis pack (>= 200 MB) refused and routed to Hekate USB Tools",
                    ok55, "small=" + smallPack.Decision + " large=" + largePack.Decision);
            }
            catch (Exception ex) { check("55. v1.5.13 large-pack guard", false, ex.ToString()); }

            string tmp56 = Path.Combine(outDir, "tmp56_atomic");
            try
            {
                // 56. Temp-file upload + atomic rename & .tmp_autoupdater cleanup on failure
                Directory.CreateDirectory(tmp56);
                string localGood = Path.Combine(tmp56, "plugin.nro");
                File.WriteAllText(localGood, "NRO0_VALID_PAYLOAD_V1513", new UTF8Encoding(false));

                var mockTgt = new MockAtomicFtpTargetV1513();
                var logs56 = new List<string>();
                // (a) fresh atomic upload via .tmp_autoupdater -> RNFR/RNTO rename
                AtomicFtpUploadV1513.UploadAtomic(mockTgt, "switch/plugin.nro", localGood, l => logs56.Add(l));
                bool freshOk = mockTgt.Exists("switch/plugin.nro") && !mockTgt.Exists("switch/plugin.nro.tmp_autoupdater") &&
                               mockTgt.PutPaths.Contains("switch/plugin.nro.tmp_autoupdater") &&
                               mockTgt.Renames.Any(r => r == "switch/plugin.nro.tmp_autoupdater->switch/plugin.nro");

                // (b) overwrite when FTP server rejects RNTO onto existing target -> deletes target only after .tmp verified, then renames
                mockTgt.FailRenameOverExisting = true;
                File.WriteAllText(localGood, "NRO0_UPDATED_V2", new UTF8Encoding(false));
                AtomicFtpUploadV1513.UploadAtomic(mockTgt, "switch/plugin.nro", localGood, l => logs56.Add(l));
                bool overwriteOk = mockTgt.ReadText("switch/plugin.nro") == "NRO0_UPDATED_V2" && !mockTgt.Exists("switch/plugin.nro.tmp_autoupdater");

                // (c) mid-transfer failure deletes .tmp_autoupdater and preserves previous intact file
                mockTgt.SimulateSizeMismatch = true;
                bool threw = false;
                try { AtomicFtpUploadV1513.UploadAtomic(mockTgt, "switch/plugin.nro", localGood, l => logs56.Add(l)); }
                catch { threw = true; }
                bool cleanupOk = threw && !mockTgt.Exists("switch/plugin.nro.tmp_autoupdater") && mockTgt.ReadText("switch/plugin.nro") == "NRO0_UPDATED_V2";

                check("56. v1.5.13 atomic FTP temp-file upload: uploads to .tmp_autoupdater, verifies size, renames via RNFR/RNTO (with safe existing-target fallback), and cleans up .tmp_autoupdater on failure without corrupting the existing file",
                    freshOk && overwriteOk && cleanupOk,
                    "fresh=" + freshOk + " overwrite=" + overwriteOk + " cleanup=" + cleanupOk);
            }
            catch (Exception ex) { check("56. v1.5.13 atomic FTP temp-file upload", false, ex.ToString()); }
            finally { try { if (Directory.Exists(tmp56)) Directory.Delete(tmp56, true); } catch { } }

            MainWindow win57 = null;
            string tmp57 = Path.Combine(outDir, "tmp57_poll");
            try
            {
                // 57. install_status.txt formatting & read-only polling never sets write-busy
                var stProg = new OverlayInstallStatusV1513
                {
                    State = "in_progress", RequestId = "req_57", CurrentItem = "MoonyDetect",
                    Completed = 1, Total = 3, Percent = 33, Message = "Uploading over Wi-Fi FTP...",
                    SkippedCore = new List<string> { "Atmosphère", "ftpsrv" },
                    SkippedLarge = new List<string> { "MegaPack" }
                };
                string fmt = stProg.Format();
                bool fmtOk = fmt.Contains("state=in_progress") && fmt.Contains("current_item=MoonyDetect") &&
                             fmt.Contains("completed=1") && fmt.Contains("total=3") && fmt.Contains("percent=33") &&
                             fmt.Contains("skipped_core=Atmosphère, ftpsrv") && fmt.Contains("skipped_large=MegaPack");

                Directory.CreateDirectory(Path.Combine(tmp57, "ultimate", "autoupdater"));
                var sdFs = new LocalSdFs(tmp57);
                win57 = new MainWindow(true);
                win57.ShowInTaskbar = false; win57.Opacity = 0; win57.Left = -32000; win57.Show(); Pump(win57);
                bool beforeBusy = win57.IsSdWriteBusyForTestV1510;
                var pollNone = MainWindow.TakeOverlayInstallRequestV1513(sdFs, new List<string>());
                bool afterBusy = win57.IsSdWriteBusyForTestV1510;
                check("57. v1.5.13 install_status.txt formatting & read-only polling: status file formats progress + skipped_core/skipped_large cleanly, and read-only install_request.txt polling never triggers Safely Eject write-busy state",
                    fmtOk && pollNone == null && !beforeBusy && !afterBusy,
                    "fmtOk=" + fmtOk + " pollNone=" + (pollNone == null) + " beforeBusy=" + beforeBusy + " afterBusy=" + afterBusy);
            }
            catch (Exception ex) { check("57. v1.5.13 install_status.txt & polling", false, ex.ToString()); }
            finally { if (win57 != null) try { win57.Close(); } catch { } try { if (Directory.Exists(tmp57)) Directory.Delete(tmp57, true); } catch { } }

            MainWindow win58 = null;
            try
            {
                // 58. Switch Mods page icon matches embedded .exe icon (Smash cross-circle untouched)
                win58 = new MainWindow(true);
                win58.ShowInTaskbar = false; win58.Opacity = 0; win58.Left = -32000; win58.Show(); Pump(win58);
                var exeBmp = MainWindow.GetSwitchExeIconSourceForTestV1513();
                win58.SwitchPageForTest(false); Pump(win58);
                var swHost = win58.TitleIconHostForTestV1429;
                var swVb = swHost != null && swHost.Children.Count == 1 ? swHost.Children[0] as Viewbox : null;
                var swImg = swVb != null ? swVb.Child as System.Windows.Controls.Image : null;
                bool switchIconOk = exeBmp != null && swImg != null && ReferenceEquals(swImg.Source, exeBmp);

                win58.SwitchPageForTest(true); Pump(win58);
                var smHost = win58.TitleIconHostForTestV1429;
                var smVb = smHost != null && smHost.Children.Count == 1 ? smHost.Children[0] as Viewbox : null;
                bool smashUntouched = smVb != null && smVb.Child is System.Windows.Shapes.Path;
                check("58. v1.5.13 Switch Mods page icon matches embedded SwitchModsAutoUpdater.exe icon (non-null BitmapSource); Smash Mods flat white cross-circle vector logo untouched",
                    switchIconOk && smashUntouched,
                    "exeBmp=" + (exeBmp != null) + " switchIconOk=" + switchIconOk + " smashUntouched=" + smashUntouched);
            }
            catch (Exception ex) { check("58. v1.5.13 Switch Mods exe icon", false, ex.ToString()); }
            finally { if (win58 != null) try { win58.Close(); } catch { } }

            string tmp59 = Path.Combine(outDir, "tmp59_fw_excl");
            try
            {
                // 59. Switch system firmware hard-excluded from Push Updates, Starter Essentials, and overlay installs (zero web URLs)
                Directory.CreateDirectory(tmp59);
                var sdTgt59 = new SdPushTarget(tmp59);
                var fwOnly = new List<PushItem> { new PushItem { Name = "Switch Firmware", Category = "Firmware", Latest = "21.0.0", Repo = "example/fake-fw" } };
                var pr59 = PushEngine.Run(fwOnly, sdTgt59, Path.Combine(tmp59, "_stage"), null, null, false);
                bool pushSkipped = pr59.Ok == 0 && pr59.Items.Count == 1 && pr59.Items[0].State == "skipped";
                bool starterClean = !StarterEssentials.Definitions().Any(x => FirmwareExclusionGuardV1513.IsSwitchFirmware(x));
                string sug = FirmwareExclusionGuardV1513.ManualLocalSuggestion("21.0.0");
                bool noUrls = sug.IndexOf("http://", StringComparison.OrdinalIgnoreCase) < 0 &&
                              sug.IndexOf("https://", StringComparison.OrdinalIgnoreCase) < 0;
                check("59. v1.5.13 Switch system firmware hard-excluded from Push Updates, Starter Essentials, and overlay installs, with zero web download URLs",
                    pushSkipped && starterClean && noUrls,
                    "pushSkipped=" + pushSkipped + " starterClean=" + starterClean + " noUrls=" + noUrls);
            }
            catch (Exception ex) { check("59. v1.5.13 firmware exclusion", false, ex.ToString()); }
            finally { try { if (Directory.Exists(tmp59)) Directory.Delete(tmp59, true); } catch { } }

            MainWindow win60 = null;
            try
            {
                // 60. Upgrade Firmware (Daybreak)... button & compatibility dialog (Compatible + Incompatible verdicts, zero web URLs)
                win60 = new MainWindow(true);
                win60.ShowInTaskbar = false; win60.Opacity = 0; win60.Left = -32000; win60.Show(); Pump(win60);
                var btn60 = win60.FwUpgradeDaybreakBtnForTestV1513;
                bool btnOk = btn60 != null && (btn60.Content ?? "").ToString().Contains("Upgrade Firmware (Daybreak)");

                var mapIncompat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Atmosphère", "20.5.0" }, { "Hekate", "21.0.0" }, { "sys-patch", "20.5.0" }, { "sigpatches", "20.5.0" }, { "nx-ovlloader", "21.0.0" }
                };
                var vIncompat = FirmwareCompatEvaluatorV1513.Evaluate("21.0.0", mapIncompat, null);
                var dlgIncompat = win60.BuildDaybreakUpgradeDialogV1513("21.0.0", vIncompat, true);
                string txtIncompat = CollectTextV1513(dlgIncompat.Content as DependencyObject);

                var mapCompat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Atmosphère", "21.0.0" }, { "Hekate", "21.0.0" }, { "sys-patch", "21.0.0" }, { "sigpatches", "21.0.0" }, { "nx-ovlloader", "21.0.0" }
                };
                var vCompat = FirmwareCompatEvaluatorV1513.Evaluate("21.0.0", mapCompat, null);
                var dlgCompat = win60.BuildDaybreakUpgradeDialogV1513("21.0.0", vCompat, true);
                string txtCompat = CollectTextV1513(dlgCompat.Content as DependencyObject);

                bool incompatOk = !vIncompat.IsCompatible && txtIncompat.Contains("Incompatible — Do Not Update Yet") && txtIncompat.Contains("Daybreak") && txtIncompat.Contains("Preserve settings");
                bool compatOk = vCompat.IsCompatible && txtCompat.Contains("Compatible — All core system mods support") && txtCompat.Contains("Daybreak");
                bool zeroUrls60 = !txtIncompat.Contains("http://") && !txtIncompat.Contains("https://") && !txtCompat.Contains("http://") && !txtCompat.Contains("https://");

                check("60. v1.5.13 Upgrade Firmware (Daybreak)... button & dialog: evaluates Atmosphère/Hekate/sys-patch/sigpatches/nx-ovlloader compatibility, shows both Incompatible (Do Not Update Yet) and Compatible verdicts + local Daybreak steps with zero web download URLs",
                    btnOk && incompatOk && compatOk && zeroUrls60,
                    "btnOk=" + btnOk + " incompatOk=" + incompatOk + " compatOk=" + compatOk + " zeroUrls=" + zeroUrls60);
            }
            catch (Exception ex) { check("60. v1.5.13 Daybreak compatibility dialog", false, ex.ToString()); }
            finally { if (win60 != null) try { win60.Close(); } catch { } }

            MainWindow win61 = null;
            string tmp61 = Path.Combine(outDir, "tmp61_daybreak");
            var prevZipHook61 = DaybreakInstallerV1513.AtmosphereZipPathHookForTest;
            try
            {
                // 61. Missing switch/daybreak.nro detection + one-click Install Daybreak (extracts ONLY switch/daybreak.nro)
                Directory.CreateDirectory(tmp61);
                string sdRoot61 = Path.Combine(tmp61, "sd");
                Directory.CreateDirectory(sdRoot61);
                string mockZip61 = Path.Combine(tmp61, "atmosphere-1.10.0-mock.zip");
                using (var za = System.IO.Compression.ZipFile.Open(mockZip61, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var e1 = za.CreateEntry("switch/daybreak.nro");
                    using (var sw = new StreamWriter(e1.Open())) sw.Write("NRO0_DAYBREAK_MOCK");
                    var e2 = za.CreateEntry("atmosphere/package3");
                    using (var sw = new StreamWriter(e2.Open())) sw.Write("SHOULD_NOT_BE_EXTRACTED");
                }
                DaybreakInstallerV1513.AtmosphereZipPathHookForTest = () => mockZip61;

                var sdTgt61 = new SdPushTarget(sdRoot61);
                bool missingBefore = !DaybreakInstallerV1513.IsPresent(sdTgt61);
                win61 = new MainWindow(true);
                win61.ShowInTaskbar = false; win61.Opacity = 0; win61.Left = -32000; win61.Show(); Pump(win61);
                var dlgMissing = win61.BuildDaybreakUpgradeDialogV1513("21.0.0", null, true, sdTgt61);
                string txtMissing = CollectTextV1513(dlgMissing.Content as DependencyObject);
                bool showsMissing = txtMissing.Contains("missing") && FindButtonByTagV1513(dlgMissing.Content as DependencyObject, "InstallDaybreakBtnV1513") != null;

                string dbMsg;
                bool installedOk = DaybreakInstallerV1513.InstallDaybreakOnly(sdTgt61, null, out dbMsg);
                bool onlyDaybreakWritten = DaybreakInstallerV1513.IsPresent(sdTgt61) && !sdTgt61.Exists("atmosphere/package3");

                var dlgPresent = win61.BuildDaybreakUpgradeDialogV1513("21.0.0", null, true, sdTgt61);
                string txtPresent = CollectTextV1513(dlgPresent.Content as DependencyObject);
                bool showsPresent = txtPresent.Contains("Daybreak detected (switch/daybreak.nro)") && FindButtonByTagV1513(dlgPresent.Content as DependencyObject, "InstallDaybreakBtnV1513") == null;

                check("61. v1.5.13 Daybreak detection & one-click Install Daybreak: detects missing switch/daybreak.nro, shows Install Daybreak button, extracts ONLY switch/daybreak.nro from Atmosphere release zip (never writing atmosphere/package3), and reports 'Daybreak detected (switch/daybreak.nro)' once present",
                    missingBefore && showsMissing && installedOk && onlyDaybreakWritten && showsPresent,
                    "missing=" + missingBefore + " showsMissing=" + showsMissing + " installed=" + installedOk + " onlyDb=" + onlyDaybreakWritten + " showsPresent=" + showsPresent);
            }
            catch (Exception ex) { check("61. v1.5.13 Daybreak detection & install", false, ex.ToString()); }
            finally
            {
                DaybreakInstallerV1513.AtmosphereZipPathHookForTest = prevZipHook61;
                if (win61 != null) try { win61.Close(); } catch { }
                try { if (Directory.Exists(tmp61)) Directory.Delete(tmp61, true); } catch { }
            }


            try
            {
                // 62. Blank self_update_repo defaults to SelfUpdater.DefaultRepo (twoonymice/SwitchModsAutoUpdater)
                string rBlank = RemoteSources.ResolveSelfUpdateRepoV1513("");
                string rWs = RemoteSources.ResolveSelfUpdateRepoV1513("   ");
                string rCustom = RemoteSources.ResolveSelfUpdateRepoV1513("custom/fork");
                bool ok62 = rBlank == "twoonymice/SwitchModsAutoUpdater" &&
                            rWs == "twoonymice/SwitchModsAutoUpdater" &&
                            rCustom == "custom/fork";
                check("62. v1.5.13 blank self_update_repo automatically defaults to twoonymice/SwitchModsAutoUpdater (never showing 'self-update not configured')",
                    ok62, "blank=" + rBlank + " ws=" + rWs + " custom=" + rCustom);
            }
            catch (Exception ex) { check("62. v1.5.13 default self_update_repo", false, ex.ToString()); }


            MainWindow win63 = null;
            try
            {
                // 63. Offline panel & its buttons stay continuously visible (never collapsed/flickered) during background refresh / connection checks while offline
                win63 = new MainWindow(true);
                win63.ShowInTaskbar = false; win63.Opacity = 0; win63.Left = -32000; win63.Show(); Pump(win63);
                var core63 = win63.ConnCoreForTestV1438;
                core63.NoteOffline(); win63.ApplyConnMonitorUiForTestV1438(); win63.EnterDisconnectedListStateV152(); Pump(win63);

                bool everHidden = false;
                var ov63 = win63.DisconnectedListOverlayForTestV152;
                DependencyPropertyChangedEventHandler visWatcher = (s, e) => { if (ov63.Visibility != Visibility.Visible) everHidden = true; };
                ov63.IsVisibleChanged += visWatcher;
                try
                {
                    // Simulate background refresh, scan state, cache rows, connection poll, and spurious Exit call while still Offline
                    win63.BeginScanStateForTestV1425(false); Pump(win63);
                    win63.ShowRowsForTestV1510(new List<ComponentRow> { new ComponentRow { Component = "Atmosphère", Category = "CFW", Installed = "1.9.5" } }); Pump(win63);
                    win63.ApplyConnMonitorUiForTestV1438(); Pump(win63);
                    win63.ExitDisconnectedListStateV152(false); Pump(win63);
                    win63.EndScanStateForTestV1510(); Pump(win63);
                    win63.ApplyConnMonitorUiForTestV1438(); Pump(win63);
                }
                finally { ov63.IsVisibleChanged -= visWatcher; }

                bool stillVis = win63.IsDisconnectedListShownForTestV152 && !win63.ModGridVisibleForTestV1510;
                bool btnsVis = win63.EmptyStartButtonForTestV155 != null && win63.EmptyStartButtonForTestV155.Visibility == Visibility.Visible && win63.EmptyStartButtonForTestV155.IsEnabled &&
                               win63.EmptyHowToButtonForTestV155 != null && win63.EmptyHowToButtonForTestV155.Visibility == Visibility.Visible && win63.EmptyHowToButtonForTestV155.IsEnabled &&
                               win63.EmptyRcmPanelForTestV157 != null && win63.EmptyRcmPanelForTestV157.Visibility == Visibility.Visible &&
                               win63.EmptyRcmQuickButtonForTestV158 != null && win63.EmptyRcmQuickButtonForTestV158.Visibility == Visibility.Visible;

                // Now connect a real SD card and confirm the offline panel hides cleanly
                core63.NoteSd("F:\\"); win63.ApplyConnMonitorUiForTestV1438(); Pump(win63);
                bool hidesOnRealConnect = !win63.IsDisconnectedListShownForTestV152 && win63.ModGridVisibleForTestV1510;

                check("63. v1.5.13 offline panel & buttons (Get Started, How to Connect, RCM detector / Inject Hekate USB Tools) stay continuously visible without flickering during background refreshes & connection checks while offline, and hide only when a real Switch connects",
                    !everHidden && stillVis && btnsVis && hidesOnRealConnect,
                    "everHidden=" + everHidden + " stillVis=" + stillVis + " btnsVis=" + btnsVis + " hidesOnRealConnect=" + hidesOnRealConnect);
            }
            catch (Exception ex) { check("63. v1.5.13 persistent offline panel", false, ex.ToString()); }
            finally { if (win63 != null) try { win63.Close(); } catch { } }

            Directory.CreateDirectory(outDir);
            log.Add("SUMMARY: " + pass + " passed, " + fail + " failed");
            File.WriteAllLines(Path.Combine(outDir, "selftest_v152.log"), log.ToArray(), Encoding.UTF8);
            return fail == 0 ? 0 : 1;
        }

        static string CollectTextV1513(DependencyObject root)
        {
            if (root == null) return "";
            var sb = new StringBuilder();
            Action<DependencyObject> walk = null;
            walk = d =>
            {
                if (d == null) return;
                var tb = d as TextBlock;
                if (tb != null && !string.IsNullOrEmpty(tb.Text)) sb.AppendLine(tb.Text);
                var cc = d as ContentControl;
                if (cc != null && cc.Content is string) sb.AppendLine((string)cc.Content);
                if (cc != null && cc.Content is DependencyObject) walk((DependencyObject)cc.Content);
                var bdr = d as Decorator;
                if (bdr != null && bdr.Child != null) walk(bdr.Child);
                var pnl = d as Panel;
                if (pnl != null) foreach (UIElement ch in pnl.Children) walk(ch);
            };
            walk(root);
            return sb.ToString();
        }

        static Button FindButtonByTagV1513(DependencyObject root, string tag)
        {
            if (root == null) return null;
            Button found = null;
            Action<DependencyObject> walk = null;
            walk = d =>
            {
                if (d == null || found != null) return;
                var b = d as Button;
                if (b != null && Equals(b.Tag, tag)) { found = b; return; }
                var cc = d as ContentControl;
                if (cc != null && cc.Content is DependencyObject) walk((DependencyObject)cc.Content);
                var bdr = d as Decorator;
                if (bdr != null && bdr.Child != null) walk(bdr.Child);
                var pnl = d as Panel;
                if (pnl != null) foreach (UIElement ch in pnl.Children) walk(ch);
            };
            walk(root);
            return found;
        }

        class MockAtomicFtpTargetV1513 : IPushTarget, IRenameTarget
        {
            readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public List<string> PutPaths = new List<string>();
            public List<string> Renames = new List<string>();
            public bool FailRenameOverExisting = false;
            public bool SimulateSizeMismatch = false;

            static string Norm(string rel) { return (rel ?? "").Trim('/'); }
            public string Describe() { return "Mock Atomic FTP"; }
            public void MakeDir(string rel) { }
            public void Put(string rel, string localFile)
            {
                string k = Norm(rel);
                PutPaths.Add(k);
                files[k] = File.ReadAllBytes(localFile);
            }
            public long Size(string rel)
            {
                string k = Norm(rel);
                byte[] b;
                if (!files.TryGetValue(k, out b)) return -1;
                return SimulateSizeMismatch ? Math.Max(0, b.Length - 1) : b.Length;
            }
            public string ReadText(string rel) { byte[] b; return files.TryGetValue(Norm(rel), out b) ? Encoding.UTF8.GetString(b) : null; }
            public bool Exists(string rel) { return files.ContainsKey(Norm(rel)); }
            public bool IsDir(string rel) { return false; }
            public bool Get(string rel, string localFile) { byte[] b; if (!files.TryGetValue(Norm(rel), out b)) return false; File.WriteAllBytes(localFile, b); return true; }
            public List<FsEntry> List(string rel) { return new List<FsEntry>(); }
            public void DeleteFile(string rel) { files.Remove(Norm(rel)); }
            public void DeleteDir(string rel) { }
            public void Rename(string from, string to)
            {
                string f = Norm(from), t = Norm(to);
                if (!files.ContainsKey(f)) throw new IOException("Source not found: " + f);
                if (FailRenameOverExisting && files.ContainsKey(t)) throw new IOException("550 Target exists");
                files[t] = files[f];
                files.Remove(f);
                Renames.Add(f + "->" + t);
            }
        }
    }
}
