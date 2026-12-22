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

        public static int Run(string outDir)
        {
            var log = new List<string>();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                log.Add((ok ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
            };

            check("1. App version is 1.5.4 (1.5.4.0)",
                RemoteSources.AppVersion == "1.5.4" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.4.0",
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

            Directory.CreateDirectory(outDir);
            log.Add("SUMMARY: " + pass + " passed, " + fail + " failed");
            File.WriteAllLines(Path.Combine(outDir, "selftest_v152.log"), log.ToArray(), Encoding.UTF8);
            return fail == 0 ? 0 : 1;
        }
    }
}
