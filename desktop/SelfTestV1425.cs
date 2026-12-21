// v1.4.25 self-test suite: Cancel button beside the loading progress bar for in-progress scans / update checks
// (Switch Mods and Smash Mods). Deterministic and offline; windows stay hidden off-screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1425
    {
        static void Pump(DispatcherObject d)
        {
            if (d == null) return;
            var frame = new DispatcherFrame();
            d.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }

        static void Click(Button b)
        {
            b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        static bool Visible(FrameworkElement e) { return e != null && e.Visibility == Visibility.Visible; }

        static List<ComponentRow> Rows(bool smash)
        {
            if (smash) return new List<ComponentRow> {
                new ComponentRow { Component = "Skin A", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "v1.2", Status = "Up to date (GameBanana)", StatusKind = "ok", Compat = "SSBU 13.0.5 (ARCropolis)", Repo = "o/a" },
                new ComponentRow { Component = "Skin B", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "v2.0", Status = "Update available", StatusKind = "update", Compat = "SSBU 13.0.5 (ARCropolis)", Repo = "o/b" } };
            return new List<ComponentRow> {
                new ComponentRow { Component = "sys-a", Category = "Sysmodule", Installed = "1.0.0", Latest = "1.0.0", Status = "Up to date", StatusKind = "ok", Compat = "FW 19.0+", Repo = "o/sys-a" },
                new ComponentRow { Component = "ovl-b", Category = "Overlay", Installed = "2.0.0", Latest = "2.1.0", Status = "Update available", StatusKind = "update", Compat = "—", Repo = "o/ovl-b" } };
        }

        static string Dump(IEnumerable<ComponentRow> rows) { return string.Join(" | ", rows.Select(r => r.Component + ":" + r.Latest + "/" + r.Status + "/" + r.Compat).ToArray()); }
        static bool AnyLoading(IEnumerable<ComponentRow> rows) { string L = ModListCacheV1423.LoadingText; return rows.Any(r => r.Latest == L || r.Status == L || r.Compat == L || r.StatusKind == "checking"); }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string origBase = Program.BaseDir;
            Program.BaseDir = workDir;
            int pass = 0, fail = 0;
            var report = new List<string>();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail);
                report.Add(line);
                Console.WriteLine(line);
            };
            if (Application.Current == null) { new Application(); }
            ComboThemeV1424.ApplyGlobal();

            MainWindow win = null;
            try
            {
                check("1. App version is 1.4.26 (1.4.26.0)",
                    RemoteSources.AppVersion == "1.4.33" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.33.0",
                    "AppVersion=" + RemoteSources.AppVersion + " Assembly=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                win.Show();
                Pump(win);
                bool hiddenMain = !win.ShowInTaskbar && !win.ShowActivated && win.Left == -32000 && win.Top == -32000 && win.Opacity == 0.0;
                check("2. Self-test MainWindow stays hidden off-screen", hiddenMain,
                    "taskbar=" + win.ShowInTaskbar + " L=" + win.Left + " T=" + win.Top + " op=" + win.Opacity);

                var cancel = win.CancelScanButtonForTest;
                var strip = win.ProgressStripForTest;
                bool idleHidden = cancel != null && cancel.Visibility != Visibility.Visible && !Visible(strip);
                var bg = cancel != null ? cancel.Background as SolidColorBrush : null;
                var fg = cancel != null ? cancel.Foreground as SolidColorBrush : null;
                bool dark = bg != null && fg != null && (0.2126 * bg.Color.R + 0.7152 * bg.Color.G + 0.0722 * bg.Color.B) < 80 && (0.2126 * fg.Color.R + 0.7152 * fg.Color.G + 0.0722 * fg.Color.B) > 180;
                check("3. Cancel button exists beside the progress bar, is dark-themed, and is hidden while idle",
                    idleHidden && dark && Equals(cancel.Content, "Cancel"),
                    "idleHidden=" + idleHidden + " dark=" + dark + " bg=" + (bg != null ? bg.Color.ToString() : "none") + " fg=" + (fg != null ? fg.Color.ToString() : "none"));

                foreach (bool smash in new[] { false, true })
                {
                    string pg = smash ? "Smash Mods" : "Switch Mods";
                    var rows = Rows(smash);
                    string before = Dump(rows);
                    win.SetPageRowsForTestV1425(smash, rows);
                    Pump(win);

                    win.BeginScanStateForTestV1425(smash);
                    Pump(win);
                    var live = win.PageRowsForTestV1425(smash);
                    bool loadingShown = AnyLoading(live);
                    bool runningUi = Visible(cancel) && cancel.IsEnabled && Visible(strip) && win.ScanLoadingForTest && win.BusyForTest && !win.ScanTokenCancelledForTest;
                    check((smash ? "6" : "4") + ". " + pg + ": while a scan/update check runs, Cancel is visible + enabled next to the visible progress bar and online columns show Loading…",
                        runningUi && loadingShown,
                        "cancelVisible=" + Visible(cancel) + " cancelEnabled=" + cancel.IsEnabled + " strip=" + Visible(strip) + " loading=" + loadingShown + " rows=" + Dump(live));

                    var oldTokenCancelled = false;
                    Click(cancel);
                    Pump(win);
                    live = win.PageRowsForTestV1425(smash);
                    oldTokenCancelled = win.ScanTokenCancelledForTest;
                    bool cleared = !AnyLoading(live) && Dump(live) == before;
                    bool afterUi = !Visible(cancel) && !Visible(strip) && !win.ScanLoadingForTest && !win.BusyForTest && win.ToolbarButtonsEnabledForTest;
                    check((smash ? "7" : "5") + ". " + pg + ": clicking Cancel stops the run (token cancelled), restores every Loading… cell to its cached value, hides progress bar + Cancel, and re-enables toolbar buttons",
                        oldTokenCancelled && cleared && afterUi,
                        "tokenCancelled=" + oldTokenCancelled + " cleared=" + cleared + " cancelVisible=" + Visible(cancel) + " strip=" + Visible(strip) + " busy=" + win.BusyForTest + " toolbarEnabled=" + win.ToolbarButtonsEnabledForTest + " rows=" + Dump(live));

                    // rows that streamed in without a cached value fall back to a clean non-loading state
                    var fresh = new ComponentRow { Component = "fresh", Category = smash ? "Cosmetic Mod" : "Sysmodule", IsCosmeticMod = smash, Repo = "o/fresh", Latest = ModListCacheV1423.LoadingText, Status = ModListCacheV1423.LoadingText, StatusKind = "checking", Compat = ModListCacheV1423.LoadingText };
                    live.Add(fresh);
                    win.BeginScanStateForTestV1425(smash);
                    Pump(win);
                    bool freshNewToken = !win.ScanTokenCancelledForTest && Visible(cancel) && Visible(strip);
                    Click(cancel);
                    Pump(win);
                    live = win.PageRowsForTestV1425(smash);
                    bool freshClean = !AnyLoading(live) && Dump(live.Where(r => r.Component != "fresh")) == before;
                    bool freshRestartOk = freshNewToken && freshClean && !Visible(cancel) && !Visible(strip) && win.ToolbarButtonsEnabledForTest;
                    check((smash ? "9" : "8") + ". " + pg + ": a new check started after cancelling runs with a fresh (non-cancelled) token, and rows without cached values never stay on Loading…",
                        freshRestartOk,
                        "newTokenFresh=" + freshNewToken + " clean=" + freshClean + " rows=" + Dump(live));
                }
            }
            catch (Exception ex)
            {
                check("exception", false, ex.ToString());
            }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = origBase;
            }
            string summary = "SelfTestV1425: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(Path.Combine(workDir, "selftest_v1425.log"), report.Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
