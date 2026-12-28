// v2.1.3: lean self-tests for the unified bottom-right progress pill.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static Point OriginV213(FrameworkElement e, Window w)
        {
            if (e == null) return new Point(-1, -1);
            return e.TranslatePoint(new Point(0, 0), w);
        }

        static bool SamePosV213(Point a, Point b)
        {
            return Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5;
        }

        // Pill is inside the bottom-right region of the mod list host and ends left of the reserved vertical scrollbar.
        static bool PillBottomRightV213(MainWindow w, out string detail)
        {
            var pill = w.ProgressPillForTestV213;
            var host = w.ListHostForTestV213;
            detail = "";
            if (pill == null || host == null || pill.Visibility != Visibility.Visible) { detail = "pill hidden or missing"; return false; }
            w.UpdateLayout();
            Point p = pill.TranslatePoint(new Point(0, 0), host);
            double right = p.X + pill.ActualWidth, bottom = p.Y + pill.ActualHeight;
            double sbw = System.Windows.SystemParameters.VerticalScrollBarWidth;
            bool ok = pill.ActualWidth > 0 && pill.ActualHeight > 0
                && right <= host.ActualWidth - sbw + 0.5
                && right >= host.ActualWidth - sbw - 40
                && bottom <= host.ActualHeight + 0.5
                && bottom >= host.ActualHeight - 40
                && p.X >= host.ActualWidth / 2;
            detail = "pill=(" + p.X.ToString("0") + "," + p.Y.ToString("0") + " " + pill.ActualWidth.ToString("0") + "x" + pill.ActualHeight.ToString("0")
                + ") host=" + host.ActualWidth.ToString("0") + "x" + host.ActualHeight.ToString("0") + " sbw=" + sbw.ToString("0");
            return ok;
        }


        static string DumpToolbarV213(MainWindow w)
        {
            var sb = new System.Text.StringBuilder();
            foreach (FrameworkElement c in w.ToolbarBarForTest.Children)
                sb.Append("[" + c.GetType().Name + " " + Convert.ToString(c.Tag) + " " + c.Visibility + " h=" + c.ActualHeight.ToString("0.#") + " w=" + c.ActualWidth.ToString("0.#") + " m=" + c.Margin + "]");
            return sb.ToString();
        }


        static string DumpBtnV213(Button b)
        {
            if (b == null) return "null";
            return Convert.ToString(b.Content) + " en=" + b.IsEnabled + " bt=" + b.BorderThickness + " pad=" + b.Padding + " fs=" + b.FontSize + " h=" + b.ActualHeight.ToString("0.#") + " dh=" + b.DesiredSize.Height.ToString("0.#");
        }

        static void RunProgressPillTestsV213(Action<string, bool, string> check)
        {
            MainWindow win = null;
            bool wasEmu = EmulatorModeV200.On;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v213_" + Guid.NewGuid().ToString("N"));
            try
            {
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                bool detached = win.LegacyStripsDetachedForTestV213;
                bool idleHidden = win.ProgressPillForTestV213 != null && win.ProgressPillForTestV213.Visibility == Visibility.Collapsed;

                int combos = 0, shiftOk = 0, posOk = 0, detOk = 0, indetOk = 0, hideOk = 0;
                string notes = "";
                for (int mode = 0; mode < 2; mode++)
                {
                    if (mode == 1)
                    {
                        string sd = Path.Combine(tmp, "sdmc");
                        string mods = Path.Combine(sd, "ultimate", "mods");
                        Directory.CreateDirectory(mods);
                        var t = new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd, ModsRoot = mods, DataRoot = tmp };
                        win.EnterEmulatorModeV200(t);
                    }
                    else if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                    bool modeOk = (mode == 1) == EmulatorModeV200.On;
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash);
                        win.StopProgressForTestV213();
                        win.SetBusyForTestV213(false, null);
                        win.UpdateLayout();
                        combos++;
                        string tag = (mode == 1 ? "emu" : "hw") + (smash ? "/smash" : "/switch");
                        Point s0 = OriginV213(win.SearchBarForTestV213, win);
                        Point l0 = OriginV213(win.ListHostForTestV213, win);
                        double sh0 = win.SearchBarForTestV213.ActualHeight, lh0 = win.ListHostForTestV213.ActualHeight;
                        double gh0 = win.ModGridForTestV213.ActualHeight;

                        // (a) + (c) indeterminate scan start
                        win.StartProgressForTestV213(smash);
                        win.UpdateLayout();
                        bool indet = win.ProgressPillForTestV213.Visibility == Visibility.Visible && win.ProgressPillIndeterminateForTestV213
                            && win.ProgressPillSourceForTestV213 == "scan" && win.ProgressPillCancelVisibleForTestV213;
                        Point sA = OriginV213(win.SearchBarForTestV213, win);
                        Point lA = OriginV213(win.ListHostForTestV213, win);
                        // determinate progress
                        win.SetProgressTotalForTestV213(10);
                        win.SetProgressCountsForTestV213(5, 10, false);
                        win.UpdateLayout();
                        bool det = win.ProgressPillForTestV213.Visibility == Visibility.Visible && !win.ProgressPillIndeterminateForTestV213
                            && win.ProgressPillPercentForTestV213 == "25%" && win.ProgressPillTextForTestV213.StartsWith("Loading mods", StringComparison.Ordinal);
                        win.SetProgressCountsForTestV213(10, 10, true);
                        win.UpdateLayout();
                        det = det && win.ProgressPillPercentForTestV213 == "100%";
                        string d1;
                        bool pos1 = PillBottomRightV213(win, out d1);

                        // gallery panel loading (green bar removed) + deep scan + busy operation
                        win.StopProgressForTestV213();
                        win.SetGalleryModeForTestV1780(true);
                        win.SetGalleryPanelProgressForTestV213(true, 3, 12);
                        win.UpdateLayout();
                        bool panels = win.ProgressPillForTestV213.Visibility == Visibility.Visible && win.ProgressPillSourceForTestV213 == "panels"
                            && win.ProgressPillPercentForTestV213 == "25%" && win.LegacyStripsDetachedForTestV213;
                        win.SetGalleryPanelProgressForTestV213(false, 12, 12);
                        notes += " STEPG " + OriginV213(win.SearchBarForTestV213, win) + "/" + OriginV213(win.ListHostForTestV213, win);
                        win.SetGalleryModeForTestV1780(false);
                        notes += " STEPGoff " + OriginV213(win.SearchBarForTestV213, win) + "/" + OriginV213(win.ListHostForTestV213, win);
                        win.SetDeepScanStripForTestV213(true, "Deep Scan (Test): reading", 1, 4);
                        win.UpdateLayout();
                        bool deep = win.ProgressPillForTestV213.Visibility == Visibility.Visible && win.ProgressPillSourceForTestV213 == "deepscan"
                            && win.ProgressPillPercentForTestV213 == "25%" && win.ProgressPillCancelVisibleForTestV213;
                        win.SetDeepScanStripForTestV213(false, "", 0, 0);
                        notes += " STEPD " + OriginV213(win.SearchBarForTestV213, win) + "/" + OriginV213(win.ListHostForTestV213, win);
                        notes += " BTN0=" + DumpBtnV213(win.AlbumButtonForTestV211) + " DUMP0=" + DumpToolbarV213(win) + " HDR0=" + win.HeaderBorderForTestV1437.ActualHeight + " TB0=" + win.ToolbarBarForTest.ActualHeight + " PREBUSY " + OriginV213(win.SearchBarForTestV213, win);
                        win.SetBusyForTestV213(true, "Installing Test Mod");
                        win.UpdateLayout();
                        notes += " POSTBUSY " + OriginV213(win.SearchBarForTestV213, win) + " busyTextH=" + (win.BusyTextForTestV1752 != null ? win.BusyTextForTestV1752.ActualHeight.ToString() : "-") + " winH=" + win.ActualHeight + " HDR1=" + win.HeaderBorderForTestV1437.ActualHeight + " TB1=" + win.ToolbarBarForTest.ActualHeight + " DUMP1=" + DumpToolbarV213(win) + " BTN1=" + DumpBtnV213(win.AlbumButtonForTestV211);
                        bool busyPill = win.ProgressPillForTestV213.Visibility == Visibility.Visible && win.ProgressPillSourceForTestV213 == "busy"
                            && win.ProgressPillIndeterminateForTestV213 && win.ProgressPillTextForTestV213.StartsWith("Installing", StringComparison.Ordinal);

                        Point s1 = OriginV213(win.SearchBarForTestV213, win);
                        Point l1 = OriginV213(win.ListHostForTestV213, win);
                        double lh1V213 = win.ListHostForTestV213.ActualHeight, gh1V213 = win.ModGridForTestV213.ActualHeight;
                        bool noShift = SamePosV213(s0, s1) && SamePosV213(l0, l1)
                            && Math.Abs(sh0 - win.SearchBarForTestV213.ActualHeight) < 0.5
                            && Math.Abs(lh0 - win.ListHostForTestV213.ActualHeight) < 0.5
                            && Math.Abs(gh0 - win.ModGridForTestV213.ActualHeight) < 0.5;

                        // (b) resize keeps the pill bottom-right
                        double w0 = win.Width, h0 = win.Height;
                        win.Width = 1000; win.Height = 560;
                        win.UpdateLayout();
                        string d2;
                        bool pos2 = PillBottomRightV213(win, out d2);
                        win.Width = 1366; win.Height = 768;
                        win.UpdateLayout();
                        string d3;
                        bool pos3 = PillBottomRightV213(win, out d3);
                        win.Width = w0; win.Height = h0;
                        win.UpdateLayout();

                        win.SetBusyForTestV213(false, null);
                        win.UpdateLayout();
                        Point s2 = OriginV213(win.SearchBarForTestV213, win);
                        Point l2 = OriginV213(win.ListHostForTestV213, win);
                        bool hidden = win.ProgressPillForTestV213.Visibility == Visibility.Collapsed;
                        noShift = noShift && SamePosV213(s0, s2) && SamePosV213(l0, l2)
                            && Math.Abs(lh0 - win.ListHostForTestV213.ActualHeight) < 0.5;

                        notes += " SHIFT " + tag + " scanOnly sA=" + sA + " lA=" + lA + " s0=" + s0 + " s1=" + s1 + " s2=" + s2 + " l0=" + l0 + " l1=" + l1 + " l2=" + l2
                            + " sh=" + sh0 + "/" + win.SearchBarForTestV213.ActualHeight + " lh=" + lh0 + "/" + lh1V213 + "/" + win.ListHostForTestV213.ActualHeight
                            + " gh=" + gh0 + "/" + gh1V213 + "/" + win.ModGridForTestV213.ActualHeight;
                        if (noShift && modeOk) shiftOk++;
                        if (pos1 && pos2 && pos3) posOk++;
                        if (det && panels && deep) detOk++;
                        if (indet && busyPill) indetOk++;
                        if (hidden) hideOk++;
                        notes += " [" + tag + " mode=" + modeOk + " shift=" + noShift + " indet=" + indet + " det=" + det + " panels=" + panels
                            + " deep=" + deep + " busy=" + busyPill + " pos=" + pos1 + "/" + pos2 + "/" + pos3 + " hidden=" + hidden
                            + " pct=" + win.ProgressPillPercentForTestV213 + " " + d1 + " | " + d2 + " | " + d3 + "]";
                    }
                }
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();

                check("v2.1.3 pill: old progress strip, Deep Scan strip and green panel bar removed from layout; pill hidden when idle",
                    detached && idleHidden, "detached=" + detached + " idleHidden=" + idleHidden);
                check("v2.1.3 pill: showing/hiding progress never moves or resizes the search bar or mod list (Switch/Smash, Hardware/Emulator)",
                    combos == 4 && shiftOk == 4, "combos=" + combos + " ok=" + shiftOk + notes);
                check("v2.1.3 pill: stays bottom-right of the mod list, clear of the scrollbar, after resize",
                    combos == 4 && posOk == 4, "ok=" + posOk + notes);
                check("v2.1.3 pill: determinate and indeterminate updates across both tabs and modes, hides when idle",
                    combos == 4 && detOk == 4 && indetOk == 4 && hideOk == 4, "det=" + detOk + " indet=" + indetOk + " hide=" + hideOk + notes);
            }
            catch (Exception ex) { check("v2.1.3 progress pill", false, ex.ToString()); }
            finally
            {
                if (win != null)
                {
                    try { if (!wasEmu && EmulatorModeV200.On) win.EnterHardwareModeV200(); } catch { }
                    try { win.Close(); } catch { }
                }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
