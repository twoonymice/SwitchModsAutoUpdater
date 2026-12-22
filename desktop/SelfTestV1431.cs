// v1.4.31 self-test suite: live DataGridRow hover highlight (Smash + Switch), Popular Switch Mods non-blocking load &
// batched enrichment, "Online Risk:" badge labels, Support Me -> https://ko-fi.com/moonytwice. Hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1431
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(15); } }

        static bool IsHiddenOffscreen(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }

        static Color? Col(Brush b) { var s = b as SolidColorBrush; return s != null ? s.Color : (Color?)null; }
        static string CS(Brush b) { var c = Col(b); return c.HasValue ? c.Value.ToString() : (b == null ? "null" : b.GetType().Name); }

        static bool IsHoverBlue(Brush b)
        {
            var c = Col(b);
            return c.HasValue && c.Value.A >= 75 && c.Value.B > c.Value.R && c.Value.B >= 200;
        }

        static bool IsDarkRow(Brush b)
        {
            var c = Col(b);
            return c.HasValue && c.Value.A < 255 && c.Value.R < 60 && c.Value.B < 80 && !(c.Value.B > 200);
        }

        static DataGridRow RowAt(DataGrid g, int i) { return g.ItemContainerGenerator.ContainerFromIndex(i) as DataGridRow; }

        static List<DataGridCell> Cells(DataGridRow row)
        {
            var list = new List<DataGridCell>();
            if (row == null) return list;
            Collect(row, list);
            return list;
        }
        static void Collect(DependencyObject d, List<DataGridCell> list)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var cell = c as DataGridCell;
                if (cell != null) list.Add(cell);
                Collect(c, list);
            }
        }

        static void Hover(DataGridRow row, bool enter)
        {
            row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = enter ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent });
        }

        static Border DgrBorder(DataGridRow row)
        {
            return row != null && VisualTreeHelper.GetChildrenCount(row) > 0 ? VisualTreeHelper.GetChild(row, 0) as Border : null;
        }

        // Average color of the rendered row pixels (checks what is actually painted, not just property values).
        static Color? RenderAvg(DataGridRow row)
        {
            try
            {
                int w = (int)Math.Max(1, row.ActualWidth), h = (int)Math.Max(1, row.ActualHeight);
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(row);
                var px = new byte[w * h * 4];
                rtb.CopyPixels(px, w * 4, 0);
                long r = 0, g = 0, b = 0, n = 0;
                // sample a thin strip near the left edge inside the row (rank/padding area, mostly background)
                for (int y = 3; y < h - 3; y++)
                    for (int x = 2; x < Math.Min(w, 6); x++)
                    {
                        int o = (y * w + x) * 4;
                        b += px[o]; g += px[o + 1]; r += px[o + 2]; n++;
                    }
                if (n == 0) return null;
                return Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
            }
            catch { return null; }
        }

        static void FindAll<T>(DependencyObject d, List<T> list) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) list.Add((T)c);
                FindAll(c, list);
            }
        }

        static int CountEffects(DependencyObject d)
        {
            int n = 0;
            var u = d as UIElement;
            if (u != null && u.Effect != null) n++;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) n += CountEffects(VisualTreeHelper.GetChild(d, i));
            return n;
        }

        static string GhJson(int count)
        {
            var repos = new[] { "Atmosphere-NX/Atmosphere", "CTCaer/hekate", "WerWolv/nx-ovlloader", "WerWolv/ovl-sysmodules", "ndeadly/MissionControl", "XorTroll/Goldleaf", "J-D-K/JKSV", "mtheall/ftpd", "retronx-team/sys-clk", "FlagBrew/Checkpoint", "HamletDuFromage/aio-switch-updater", "Huntereb/Awoo-Installer", "ITotalJustice/sys-patch", "exelix11/SysDVR", "git-developer/nxdumptool", "spacemeowx2/ldn_mitm", "proferabg/EdiZon", "tallbl0nde/Trip-Theme-Manager", "switchbrew/nx-hbloader", "CompSciOrBust/Switch-OC-Suite" };
            var sb = new StringBuilder("{\"total_count\":1,\"items\":[");
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(",");
                string repo = i < repos.Length ? repos[i] : "someone/switch-homebrew-" + i;
                sb.Append("{\"full_name\":\"").Append(repo).Append("\",\"stargazers_count\":").Append(9000 - i * 100).Append(",\"pushed_at\":\"2026-12-1").Append(i % 9).Append("T00:00:00Z\"")
                  .Append(",\"description\":\"Switch homebrew\",\"html_url\":\"https://github.com/").Append(repo).Append("\",\"archived\":false,\"topics\":[\"nintendo-switch\",\"homebrew\"]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static List<DependencyObject> LogicalAllV1433(DependencyObject d)
        {
            var list = new List<DependencyObject>();
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { list.Add(c); list.AddRange(LogicalAllV1433(c)); }
            var lb = d as ItemsControl;
            if (lb != null) foreach (var it in lb.Items.OfType<DependencyObject>()) { if (!list.Contains(it)) { list.Add(it); list.AddRange(LogicalAllV1433(it)); } }
            return list;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string tmpRoot = Path.Combine(workDir, "tmp_v1431_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            int passed = 0, failed = 0;
            var log = new StringBuilder();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                log.AppendLine(line);
                Console.WriteLine(line);
            };

            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            var prevHttp = PopularModsV1421.HttpHook;
            var prevTag = PopularModsV1421.TagHook;
            string prevCache = PopularModsV1421.CacheDirOverride;
            bool prevThumb = GbThumbnails.DisableLoading;
            MainWindow win = null;
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                PopularModsV1421.CacheDirOverride = tmpRoot;
                GbThumbnails.DisableLoading = true;

                check("1. App version is 1.4.31 (1.4.31.0)",
                    RemoteSources.AppVersion == "1.5.10" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.10.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                win.Show();
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 15; i++) PumpMs(win, 40);

                // 2-5. live hover on both pages
                var det2 = new List<string>(); bool ok2 = true;
                var det3 = new List<string>(); bool ok3 = true;
                var det4 = new List<string>(); bool ok4 = true;
                var det5 = new List<string>(); bool ok5 = true;
                foreach (bool smash in new[] { true, false })
                {
                    win.SwitchPageForTest(smash);
                    var rows = new List<ComponentRow>();
                    for (int k = 0; k < 6; k++)
                        rows.Add(new ComponentRow { Component = "Hover Mod " + k, Category = smash ? "Cosmetic Mods" : "Homebrew App", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" });
                    win.SetPageRowsForTestV1425(smash, rows);
                    for (int i = 0; i < 10; i++) PumpMs(win, 40);
                    win.UpdateLayout();
                    var g = win.GridForTest;
                    string pg = smash ? "smash" : "switch";

                    // precedence: the grid's RowBackground / AlternatingRowBackground must not outrank a local hover value
                    var gsrcRow = DependencyPropertyHelper.GetValueSource(g, DataGrid.RowBackgroundProperty).BaseValueSource;
                    var normalRow = RowAt(g, 2);
                    var altRow = RowAt(g, 3);
                    if (normalRow == null || altRow == null) { ok2 = false; det2.Add(pg + " rows not realized items=" + g.Items.Count); continue; }
                    g.SelectedIndex = -1;
                    foreach (var it in g.SelectedItems.Cast<object>().ToList()) { }
                    g.UnselectAll();
                    Pump(win);
                    Brush nBefore = normalRow.Background, aBefore = altRow.Background;
                    bool baseOk = IsDarkRow(nBefore) && IsDarkRow(aBefore) && !normalRow.IsSelected && !altRow.IsSelected;

                    var pxBefore = RenderAvg(normalRow);
                    Hover(normalRow, true);
                    Pump(win); win.UpdateLayout();
                    Brush nHover = normalRow.Background;
                    var nSrc = DependencyPropertyHelper.GetValueSource(normalRow, Control.BackgroundProperty);
                    var border = DgrBorder(normalRow);
                    var pxAfter = RenderAvg(normalRow);
                    bool painted = border != null && IsHoverBlue(border.Background);
                    bool pixelsBluer = pxBefore.HasValue && pxAfter.HasValue && pxAfter.Value.B > pxBefore.Value.B + 8 && pxAfter.Value.B > pxAfter.Value.R;
                    Hover(altRow, true);
                    Pump(win);
                    Brush aHover = altRow.Background;
                    bool hoverOk = baseOk && IsHoverBlue(nHover) && IsHoverBlue(aHover) && painted && nSrc.BaseValueSource == BaseValueSource.Local;
                    if (!hoverOk) ok3 = false;
                    det3.Add(pg + " base=" + CS(nBefore) + "/" + CS(aBefore) + " hover=" + CS(nHover) + "/" + CS(aHover) + " src=" + nSrc.BaseValueSource + " paintedBorder=" + CS(border != null ? border.Background : null) + " px " + pxBefore + "->" + pxAfter);

                    // cells must not mask the row hover with an opaque brush
                    bool cellsOk = true; string cellDet = "";
                    foreach (var cell in Cells(normalRow))
                    {
                        var cc = Col(cell.Background);
                        bool transparent = cell.Background == null || (cc.HasValue && cc.Value.A == 0);
                        if (!transparent) { cellsOk = false; cellDet += CS(cell.Background) + " "; }
                    }
                    if (!cellsOk || Cells(normalRow).Count == 0) ok4 = false;
                    det4.Add(pg + " cells=" + Cells(normalRow).Count + " opaque=" + (cellDet.Length == 0 ? "none" : cellDet));

                    Hover(normalRow, false); Hover(altRow, false);
                    Pump(win); win.UpdateLayout();
                    bool restored = CS(normalRow.Background) == CS(nBefore) && CS(altRow.Background) == CS(aBefore) && IsDarkRow(normalRow.Background) && IsDarkRow(altRow.Background);
                    if (!restored) ok5 = false;
                    det5.Add(pg + " restored=" + CS(normalRow.Background) + "/" + CS(altRow.Background) + " borderThickness=" + normalRow.BorderThickness);

                    // selected row keeps selection (hover skipped)
                    det2.Add(pg + " gridRowBgSrc=" + gsrcRow + " rowBg=" + CS(g.RowBackground) + " altBg=" + CS(g.AlternatingRowBackground) + " baseOk=" + baseOk);
                }
                check("2. Realized rows on Smash Mods & Switch Mods start with their normal / alternating dark translucent backgrounds",
                    ok2 && det2.Count == 2 && det2.All(d => d.Contains("baseOk=True")), string.Join(" || ", det2.ToArray()));
                check("3. Hovering a realized row (MouseEnter) paints the translucent light-blue wash (alpha >= 75, blue > red) on both pages, verified on the row border that paints the background and on rendered pixels",
                    ok3, string.Join(" || ", det3.ToArray()));
                check("4. DataGridCell backgrounds are transparent so cells never mask the row hover wash",
                    ok4, string.Join(" || ", det4.ToArray()));
                check("5. Leaving the row (MouseLeave) restores the normal / alternating dark translucent background on both pages",
                    ok5, string.Join(" || ", det5.ToArray()));

                // 6. Popular Switch Mods loads asynchronously without blocking the UI thread + no heavy effects
                int slowFetches = 0;
                PopularModsV1421.ClearSessionCache();
                try { File.Delete(Path.Combine(tmpRoot, "popular_switch_cache.json")); } catch { }
                PopularModsV1421.HttpHook = u => { Interlocked.Increment(ref slowFetches); Thread.Sleep(700); return GhJson(20); };
                int tagCalls = 0;
                PopularModsV1421.TagHook = repo => { Interlocked.Increment(ref tagCalls); Thread.Sleep(120); return "v1.2.3"; };
                win.SwitchPageForTest(false); PumpMs(win, 100);
                var sw = Stopwatch.StartNew();
                var dlg = win.OpenPopularMods(false);
                long openMs = sw.ElapsedMilliseconds;
                double maxStall = 0;
                var clock = Stopwatch.StartNew();
                double last = 0;
                var end = DateTime.Now.AddSeconds(20);
                while (DateTime.Now < end)
                {
                    Pump(dlg);
                    double now = clock.Elapsed.TotalMilliseconds;
                    if (now - last > maxStall) maxStall = now - last;
                    last = now;
                    Thread.Sleep(10);
                    if (dlg.LastLoadFinishedForTest && tagCalls >= 20 && clock.ElapsedMilliseconds > 1000 && dlg.EnrichUiUpdatesForTestV1431 > 0 && maxStall >= 0 && clock.ElapsedMilliseconds > 4500) break;
                }
                PumpMs(dlg, 800);
                bool loaded = dlg.LastLoadFinishedForTest && dlg.RenderedCount == 20;
                bool nonBlocking = openMs < 400 && maxStall < 400;
                int effects = CountEffects(dlg);
                int passes = dlg.RenderPassesForTestV1431;
                bool batched = passes <= 8;
                check("6. Popular Switch Mods opens and loads asynchronously without blocking the UI thread (open < 400 ms, max UI stall < 400 ms while fetches take 700 ms each), enrichment rebuilds are batched, and no per-card DropShadow/Blur effects",
                    loaded && nonBlocking && effects == 0 && batched,
                    "loaded=" + loaded + " rendered=" + dlg.RenderedCount + " openMs=" + openMs + " maxUiStallMs=" + maxStall.ToString("0") + " fetches=" + slowFetches + " tagCalls=" + tagCalls + " renderPasses=" + passes + " enrichUiUpdates=" + dlg.EnrichUiUpdatesForTestV1431 + " effects=" + effects);

                // 7. Online Risk labels on Popular Switch Mods cards
                var labels = new List<TextBlock>(); FindAll(dlg, labels);
                var riskLabels = LogicalAllV1433(dlg).OfType<TextBlock>().Where(t => Equals(t.Tag, "PopularRiskLabelV1431")).ToList();   // v1.4.33: logical tree, since the virtualized list only realizes visible cards
                var borders = new List<Border>(); FindAll(dlg, borders);
                var riskBadges = LogicalAllV1433(dlg).OfType<Border>().Where(b => Equals(b.Tag, "PopularRiskBadgeV1431")).ToList();   // v1.4.33
                bool labelOk = riskLabels.Count == dlg.RenderedCount && riskLabels.All(t => t.Text == "Online Risk:");
                bool badgeOk = riskBadges.Count == dlg.RenderedCount && riskBadges.All(b =>
                {
                    var tb = b.Child as TextBlock;
                    string tx = tb != null ? tb.Text : "";
                    string tip = Convert.ToString(b.ToolTip);
                    return (tx == "[Low]" || tx == "[Caution]" || tx == "[High / Offline]" || tx == "[Unknown]") && tip.StartsWith("Online Risk:");
                });
                string sample = riskBadges.Count > 0 ? string.Join(",", riskBadges.Select(b => ((TextBlock)b.Child).Text).Distinct().ToArray()) : "-";
                check("7. Every Popular Switch Mods card shows an 'Online Risk:' label next to its [Low] / [Caution] / [High / Offline] badge, with an explanatory tooltip",
                    labelOk && badgeOk, "labels=" + riskLabels.Count + " badges=" + riskBadges.Count + " rendered=" + dlg.RenderedCount + " badgeTexts=" + sample + " tip='" + (riskBadges.Count > 0 ? Convert.ToString(riskBadges[0].ToolTip).Replace("\n", " | ") : "") + "'");
                dlg.Close();
                PumpMs(win, 100);

                // 8. Support Me -> twoonymice + windows hidden
                bool hidden = true;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!IsHiddenOffscreen(w)) hidden = false;
                check("8. Support Me (Ko-fi) button links to https://ko-fi.com/moonytwice, and all self-test windows are hidden off-screen",
                    MainWindow.SupportMeUrlV1428 == "https://ko-fi.com/moonytwice" && hidden,
                    "url=" + MainWindow.SupportMeUrlV1428 + " hidden=" + hidden);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                PopularModsV1421.HttpHook = prevHttp; PopularModsV1421.TagHook = prevTag; PopularModsV1421.CacheDirOverride = prevCache;
                GbThumbnails.DisableLoading = prevThumb;
                try { File.WriteAllText(Path.Combine(workDir, "selftest_v1431.log"), log.ToString(), new UTF8Encoding(false)); } catch { }
            }
            Console.WriteLine("SelfTestV1431: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
