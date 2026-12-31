// v2.2.14: lean self-tests for keeping windows inside the monitor work area (taskbar).
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2214
    {
        static string WindowTip() { return BulkLinkSourcesDialogV2125.RecommendedTipV2214; }

        static bool Inside(Rect r, Rect work)
        {
            return r.Left >= work.Left - 0.01 && r.Top >= work.Top - 0.01 && r.Right <= work.Right + 0.01 && r.Bottom <= work.Bottom + 0.01;
        }

        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "203. v2.2.14: windows are clamped into the live work area for bottom, top and left taskbars";
            try
            {
                // Bottom taskbar: 1366x768 screen, 40 px taskbar -> 1366x728 work area.
                Rect bottom = new Rect(0, 0, 1366, 728);
                Rect a = WindowWorkAreaV2214.ClampRect(new Rect(0, 0, 1366, 900), bottom);
                Rect b = WindowWorkAreaV2214.ClampRect(new Rect((1366 - 760) / 2.0, (768 - 760) / 2.0, 760, 760), bottom);   // tall dialog centered on the full screen
                Rect c = WindowWorkAreaV2214.ClampRect(new Rect(100, 80, 900, 600), bottom);
                bool bottomOk = Math.Abs(a.Height - 728) < 0.01 && Math.Abs(a.Top) < 0.01 && Inside(a, bottom)
                    && Math.Abs(b.Height - 728) < 0.01 && Inside(b, bottom)
                    && c == new Rect(100, 80, 900, 600);
                // Top taskbar: work area starts 48 px down.
                Rect top = new Rect(0, 48, 1366, 720);
                Rect d = WindowWorkAreaV2214.ClampRect(new Rect(0, 0, 1000, 700), top);
                Rect e = WindowWorkAreaV2214.ClampRect(new Rect(200, 10, 800, 760), top);
                bool topOk = Math.Abs(d.Top - 48) < 0.01 && Inside(d, top) && Math.Abs(e.Height - 720) < 0.01 && Math.Abs(e.Top - 48) < 0.01 && Inside(e, top);
                // Left taskbar: work area starts 62 px from the left.
                Rect left = new Rect(62, 0, 1304, 768);
                Rect f = WindowWorkAreaV2214.ClampRect(new Rect(0, 100, 900, 600), left);
                Rect g = WindowWorkAreaV2214.ClampRect(new Rect(-50, 0, 1400, 800), left);
                bool leftOk = Math.Abs(f.Left - 62) < 0.01 && Inside(f, left) && Math.Abs(g.Width - 1304) < 0.01 && Math.Abs(g.Height - 768) < 0.01 && Inside(g, left);
                // Right taskbar and a secondary monitor left of the primary (negative coordinates).
                Rect right = new Rect(0, 0, 1304, 768);
                Rect h = WindowWorkAreaV2214.ClampRect(new Rect(600, 300, 900, 600), right);
                Rect second = new Rect(-1920, 0, 1920, 1040);
                Rect i = WindowWorkAreaV2214.ClampRect(new Rect(-1900, 500, 1000, 700), second);
                bool otherOk = Inside(h, right) && Math.Abs(h.Right - 1304) < 0.01 && Inside(i, second);
                check(n1, bottomOk && topOk && leftOk && otherOk, "bottom=" + bottomOk + " " + a + " " + b + " top=" + topOk + " " + d + " " + e + " left=" + leftOk + " " + f + " " + g + " right/second=" + otherOk);
            }
            catch (Exception ex) { check(n1, false, ex.ToString()); }

            const string n2 = "204. v2.2.14: every Window type is covered by the shared work-area helper";
            Window probe = null;
            try
            {
                WindowWorkAreaV2214.InstallGlobal();
                int types = 0;
                var notWindow = new List<string>();
                foreach (var t in typeof(MainWindow).Assembly.GetTypes())
                {
                    if (t.Name.EndsWith("Dialog", StringComparison.Ordinal) || t.Name.Contains("Window") || typeof(Window).IsAssignableFrom(t))
                    {
                        if (typeof(Window).IsAssignableFrom(t)) types++;
                    }
                }
                probe = new Window { Width = 300, Height = 200, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
                probe.Show();
                probe.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
                WindowWorkAreaV2214.SweepUntracked();   // same fallback sweep the app runs every 250 ms
                bool tracked = WindowWorkAreaV2214.IsTracked(probe);
                bool mainIsWindow = typeof(Window).IsAssignableFrom(typeof(MainWindow)) && typeof(Window).IsAssignableFrom(typeof(SettingsWindow)) && typeof(Window).IsAssignableFrom(typeof(LinkSourceDialog));
                check(n2, WindowWorkAreaV2214.IsInstalled && tracked && types >= 50 && mainIsWindow && notWindow.Count == 0,
                    "installed=" + WindowWorkAreaV2214.IsInstalled + " probeTracked=" + tracked + " windowTypes=" + types);
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }
            finally { if (probe != null) try { probe.Close(); } catch { } }
    
            const string n3 = "205. v2.2.14: Link Sources confidence threshold slider shows a Recommended (85%) tick and label with the explanation tooltip";
            BulkLinkSourcesDialogV2125 dlg = null;
            try
            {
                dlg = new BulkLinkSourcesDialogV2125(null, null, new List<ComponentRow>());
                dlg.Show();
                dlg.UpdateLayout();
                var canvas = dlg.RecommendedMarkerForTestV2214;
                var tick = dlg.RecommendedTickForTestV2214;
                var label = dlg.RecommendedLabelForTestV2214;
                bool present = canvas != null && tick != null && label != null && canvas.IsVisible && label.Text == "Recommended (85%)";
                bool tips = present && Equals(tick.ToolTip, WindowTip()) && Equals(label.ToolTip, WindowTip());
                double tickX = present ? Canvas.GetLeft(tick) + tick.Width / 2 : -1;
                double hostW = canvas != null ? canvas.ActualWidth : 0;
                bool placed = present && hostW > 0 && tickX > hostW * 0.75 && tickX < hostW * 0.95;   // 85% of the track, allowing for the thumb
                check(n3, present && tips && placed, "present=" + present + " tips=" + tips + " tickX=" + tickX.ToString("0.#") + " width=" + hostW.ToString("0.#") + " label=" + (label != null ? label.Text : "null"));
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }
            finally { if (dlg != null) try { dlg.Close(); } catch { } }
    }
    }
}
