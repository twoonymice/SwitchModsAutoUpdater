// v2.1.5: lean self-test that Row 1 of Utilities is as compact as Row 2 on both pages in Hardware Mode and Emulator Mode.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static double RowTopV215(FrameworkElement e, Window w)
        {
            return e.TransformToAncestor(w).Transform(new Point(0, 0)).Y;
        }

        static string RowHeightsV215(MainWindow win, out bool ok)
        {
            ok = false;
            win.UpdateLayout();
            var bar = win.ToolbarBarForTest;
            if (bar == null) return "no bar";
            double scanTop = RowTopV215(win.ScanButtonForTestV1435, win);
            double row1Max = 0, row2Max = 0;
            int n1 = 0, n2 = 0;
            string tall = "";
            foreach (UIElement c in bar.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible || fe.ActualHeight <= 0) continue;
                if (!(fe is Button) && !(fe is Border)) continue;
                double top = RowTopV215(fe, win);
                if (top < scanTop - 1)
                {
                    n1++;
                    if (fe.ActualHeight > row1Max + 0.01) { row1Max = fe.ActualHeight; tall = Convert.ToString(fe.Tag) + "/" + fe.GetType().Name; }
                }
                else if (Math.Abs(top - scanTop) <= 1 || top > scanTop)
                {
                    if (fe is Button) { n2++; row2Max = Math.Max(row2Max, fe.ActualHeight); }
                }
            }
            ok = n1 > 0 && n2 > 0 && row1Max <= row2Max + 0.5;
            return "row1Max=" + row1Max.ToString("0.##") + " (" + tall + ", n=" + n1 + ") row2Max=" + row2Max.ToString("0.##") + " (n=" + n2 + ")";
        }

        static void RunUtilitiesRow1TestsV215(Action<string, bool, string> check)
        {
            MainWindow win = null;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_row1_v215_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);
                win = new MainWindow(true);
                win.Width = 1920; win.Height = 1080;
                win.Show();
                win.UpdateLayout();
                int okCount = 0;
                string notes = "";
                for (int mode = 0; mode < 2; mode++)
                {
                    if (mode == 1)
                    {
                        string sd = Path.Combine(tmp, "sdmc");
                        string mods = Path.Combine(sd, "ultimate", "mods");
                        Directory.CreateDirectory(mods);
                        win.EnterEmulatorModeV200(new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd, ModsRoot = mods, DataRoot = tmp });
                    }
                    else if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                    for (int pg = 0; pg < 2; pg++)
                    {
                        win.SwitchPageForTest(pg == 1);
                        try { win.SetUtilitiesMinimizedForTestV214(false, false); } catch { }
                        win.UpdateLayout();
                        bool ok;
                        string d = RowHeightsV215(win, out ok);
                        // First layout on Hardware / Switch can report no Row 1 buttons before the utilities row is arranged.
                        if (!ok)
                        {
                            win.UpdateLayout();
                            try { win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(delegate { })); } catch { }
                            win.UpdateLayout();
                            d = RowHeightsV215(win, out ok);
                        }
                        if (ok) okCount++;
                        notes += " [" + (mode == 1 ? "emu" : "hw") + (pg == 1 ? "-smash" : "-switch") + " " + d + "]";
                    }
                }
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                check("v2.1.5 utilities: Row 1 is as compact as Row 2 (Switch/Smash, Hardware/Emulator)", okCount == 4, "ok=" + okCount + notes);
            }
            catch (Exception ex) { check("v2.1.5 utilities Row 1 height", false, ex.ToString()); }
            finally
            {
                if (win != null) { try { win.Close(); } catch { } }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
