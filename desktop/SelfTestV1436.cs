// v1.4.36 self-test suite: "Credits" button directly left of "Support Me" (top row of the top-right header stack) on both the
// Switch Mods and Smash Mods pages, right-aligned with "GitHub: MoonyTwice" / "Discord: MoonySB" below, fitting at 1366px and
// 1040px; Credits stays enabled while scanning/loading and during SD/FTP writes; clicking Credits opens the dark-glass
// "Credits — Switch Mods Auto-Updater" dialog with MoonyTwice + upstream Switch & Smash credits, links routed through
// BrowserLinks.OpenHookForTest (no real browser), Close / Esc dismiss it. Hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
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
    public static class SelfTestV1436
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static bool IsHiddenOffscreen(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static Rect BoundsIn(FrameworkElement e, Visual root)
        {
            if (e == null || !e.IsVisible) return Rect.Empty;
            return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }
        static string Fmt(Rect r) { return r.IsEmpty ? "empty" : string.Format("[{0:0.#},{1:0.#}-{2:0.#},{3:0.#}]", r.Left, r.Top, r.Right, r.Bottom); }
        static bool Overlaps(Rect a, Rect b) { return !a.IsEmpty && !b.IsEmpty && a.IntersectsWith(b); }

        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                yield return c;
                foreach (var x in Descendants(c)) yield return x;
            }
        }

        static IEnumerable<Run> InlineRuns(InlineCollection inlines)
        {
            if (inlines == null) yield break;
            foreach (var i in inlines)
            {
                var r = i as Run; if (r != null) { yield return r; continue; }
                var sp = i as Span; if (sp != null) foreach (var x in InlineRuns(sp.Inlines)) yield return x;
            }
        }

        static string ButtonLabel(Button b)
        {
            if (b == null) return null;
            var s = b.Content as string; if (s != null) return s;
            var p = b.Content as Panel;
            if (p != null) foreach (var c in p.Children) { var t = c as TextBlock; if (t != null) return t.Text; }
            return b.Content != null ? b.Content.ToString() : null;
        }

        static void ClickLink(Hyperlink h)
        {
            h.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, h));
        }

        static void PressEscape(Window w)
        {
            var src = PresentationSource.FromVisual(w);
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            w.RaiseEvent(args);
        }

        class PageCheck { public bool ok; public string detail; }

        static PageCheck CheckPage(MainWindow win, bool smash, double width)
        {
            var pc = new PageCheck();
            win.Width = width;
            win.SwitchPageForTest(smash);
            for (int i = 0; i < 6; i++) PumpMs(win, 40);
            win.UpdateLayout();
            var credits = win.CreditsButtonForTestV1436;
            var support = win.SupportMeButtonForTestV1428;
            var gh = win.GitHubBadgeForTestV1433;
            var dc = win.DiscordBadgeForTestV1432;
            var topRow = win.HeaderTopRowForTestV1436;
            Rect c = BoundsIn(credits, win), s = BoundsIn(support, win), g = BoundsIn(gh, win), d = BoundsIn(dc, win);

            bool visible = credits != null && support != null && gh != null && dc != null && credits.IsVisible && support.IsVisible && gh.IsVisible && dc.IsVisible;
            bool label = ButtonLabel(credits) == "Credits";
            bool leftOfSupport = !c.IsEmpty && !s.IsEmpty && c.Right <= s.Left + 0.5 && s.Left - c.Right <= 20;
            bool sameRow = !c.IsEmpty && !s.IsEmpty && Math.Abs(c.Top - s.Top) <= 1.0 && Math.Abs(c.Height - s.Height) <= 1.0;
            bool inTopRow = topRow != null && Equals(topRow.Tag, "HeaderTopRowV1436") && VisualTreeHelper.GetParent(support) == topRow;
            var col = topRow != null ? VisualTreeHelper.GetParent(topRow) : null;
            bool columnOk = col != null && Equals((col as FrameworkElement) != null ? ((FrameworkElement)col).Tag : null, "HeaderRightColumnV1432")
                && VisualTreeHelper.GetParent(gh) == col && VisualTreeHelper.GetParent(dc) == col;
            bool below = !g.IsEmpty && !d.IsEmpty && g.Top >= s.Bottom - 0.5 && d.Top >= g.Bottom - 0.5;
            bool rightAligned = Math.Abs(s.Right - g.Right) <= 1.0 && Math.Abs(g.Right - d.Right) <= 1.0 && s.Right >= win.ActualWidth - 40;

            // left title / page switcher / How to Connect? must not collide with the Credits button
            Rect titleArea = Rect.Empty;
            var leftCandidates = Descendants(win).OfType<Button>().Where(b => b == win.PageSwitchButtonForTestV1435 || b == win.HowToConnectButtonForTest).ToList();
            bool collides = leftCandidates.Any(b => Overlaps(BoundsIn(b, win), c));
            var titles = Descendants(win).OfType<TextBlock>().Where(t => t.IsVisible && (t.Text == "Switch Mods Auto-Updater" || t.Text == "Smash Mods Auto-Updater")).ToList();
            collides = collides || titles.Any(t => Overlaps(BoundsIn(t, win), c));
            titleArea = titles.Count > 0 ? BoundsIn(titles[0], win) : Rect.Empty;

            bool inside = !c.IsEmpty && c.Left >= 0 && c.Right <= win.ActualWidth - 5 && c.Top >= 0 && c.Bottom <= win.ActualHeight - 5
                && s.Right <= win.ActualWidth - 5 && g.Right <= win.ActualWidth - 5 && d.Right <= win.ActualWidth - 5 && d.Bottom <= win.ActualHeight - 5
                && c.Left > win.ActualWidth / 2;

            // styling: dark-glass pill with border, white text, hand cursor, rounded template
            var bg = credits != null ? credits.Background as SolidColorBrush : null;
            bool darkGlass = bg != null && bg.Color.A < 0xFF && bg.Color.R < 0x60 && bg.Color.G < 0x60 && bg.Color.B < 0x70;
            bool bordered = credits != null && credits.BorderThickness.Left >= 1;
            var lbl = credits != null ? Descendants(credits).OfType<TextBlock>().FirstOrDefault() : null;
            var lf = lbl != null ? lbl.Foreground as SolidColorBrush : null;
            bool whiteText = lf != null && lf.Color.R >= 0xF0 && lf.Color.G >= 0xF0 && lf.Color.B >= 0xF0;
            bool hand = credits != null && credits.Cursor == Cursors.Hand;
            bool enabled = credits != null && credits.IsEnabled;

            pc.ok = visible && label && leftOfSupport && sameRow && inTopRow && columnOk && below && rightAligned && !collides && inside
                && darkGlass && bordered && whiteText && hand && enabled;
            pc.detail = string.Format("w={0:0.#} {1}: visible={2} label='{3}' leftOfSupport={4} sameRow={5}(h={6:0.#}/{7:0.#}) inTopRow={8} column={9} below={10} rightAligned={11} collidesLeft={12} inside={13} darkGlass={14} border={15} whiteText={16} hand={17} enabled={18} credits={19} support={20} github={21} discord={22} title={23}",
                win.ActualWidth, smash ? "smash" : "switch", visible, ButtonLabel(credits), leftOfSupport, sameRow, c.Height, s.Height, inTopRow, columnOk, below, rightAligned, collides, inside,
                darkGlass, bordered, whiteText, hand, enabled, Fmt(c), Fmt(s), Fmt(g), Fmt(d), Fmt(titleArea));
            return pc;
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string tmpRoot = Path.Combine(outDir, "tmp_" + Guid.NewGuid().ToString("N").Substring(0, 6));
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
            bool prevThumb = GbThumbnails.DisableLoading;
            var prevBrowserHook = BrowserLinks.OpenHookForTest;
            MainWindow win = null;
            var opened = new List<string>();
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                GbThumbnails.DisableLoading = true;
                BrowserLinks.OpenHookForTest = u => { opened.Add(u); return true; };   // never launch a real browser

                check("1. App version is 1.4.36 (1.4.37.0)",
                    RemoteSources.AppVersion == "1.5.11" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.11.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                Hide(win);
                win.Show();
                Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 15; i++) PumpMs(win, 40);

                // 2. placement on both pages at 1366 and 1040
                var notes = new List<string>(); bool placeOk = true;
                foreach (double wdt in new[] { 1366.0, 1040.0 })
                    foreach (bool smash in new[] { true, false })
                    {
                        var pc = CheckPage(win, smash, wdt);
                        if (!pc.ok) placeOk = false;
                        notes.Add(pc.detail);
                    }
                check("2. 'Credits' is a dark-glass button directly left of 'Support Me' on the top row of the top-right header on BOTH pages, right-aligned with 'GitHub: MoonyTwice' and 'Discord: MoonySB' below, fitting at 1366px and 1040px without overlapping the left title/buttons",
                    placeOk, string.Join(" | ", notes.ToArray()));

                // 3. enabled during scanning/loading and SD/FTP writes
                var busyNotes = new List<string>(); bool busyOk = true;
                foreach (bool smash in new[] { true, false })
                {
                    string pg = smash ? "smash" : "switch";
                    win.SwitchPageForTest(smash); PumpMs(win, 80);
                    var cr = win.CreditsButtonForTestV1436;
                    bool idle = cr.IsEnabled;
                    win.BeginScanStateForTestV1425(smash); PumpMs(win, 80);
                    bool scanning = cr.IsEnabled && cr.IsVisible && win.ScanningOnlyV1435;
                    bool scanGrayed = !win.CheckButtonForTestV1435.IsEnabled;   // sanity: scan-dependent buttons really are grayed
                    win.EndScanStateForTestV1435(); PumpMs(win, 80);
                    win.BeginMutatingStateForTestV1435(smash); PumpMs(win, 80);
                    bool writing = cr.IsEnabled && cr.IsVisible && win.MutatingBusyV1435;
                    bool writeGrayed = !win.CheckButtonForTestV1435.IsEnabled;
                    // Credits still opens while writing
                    cr.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    PumpMs(win, 120);
                    var dOpen = win.CreditsDialogForTestV1436;
                    bool openedWhileWriting = dOpen != null && dOpen.IsVisible;
                    if (dOpen != null) { dOpen.Close(); PumpMs(win, 60); }
                    win.EndMutatingStateForTestV1435(); PumpMs(win, 80);
                    win.BeginExternalWriteV1435("Installing mod"); PumpMs(win, 60);
                    bool extWrite = cr.IsEnabled && win.MutatingBusyV1435;
                    win.EndExternalWriteV1435(); PumpMs(win, 60);
                    bool after = cr.IsEnabled;
                    bool ok = idle && scanning && scanGrayed && writing && writeGrayed && openedWhileWriting && extWrite && after;
                    if (!ok) busyOk = false;
                    busyNotes.Add(string.Format("{0}: idle={1} scanning={2}(scanGrayedCheck={3}) writing={4}(writeGrayedCheck={5}) openedWhileWriting={6} externalWrite={7} after={8}", pg, idle, scanning, scanGrayed, writing, writeGrayed, openedWhileWriting, extWrite, after));
                }
                check("3. 'Credits' stays enabled (and opens) during scanning/loading and during SD/FTP writes on both pages", busyOk, string.Join(" | ", busyNotes.ToArray()));

                // 4. dialog contents + links + Close / Esc
                win.Width = 1366; win.SwitchPageForTest(false); PumpMs(win, 80);
                var creditsBtn = win.CreditsButtonForTestV1436;
                int before = opened.Count;
                creditsBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                PumpMs(win, 200);
                var dlg = win.CreditsDialogForTestV1436;
                bool dlgOpen = dlg != null && dlg.IsVisible;
                bool titleOk = dlg != null && dlg.Title == "Credits — Switch Mods Auto-Updater";
                bool dlgHidden = IsHiddenOffscreen(dlg);
                var texts = dlg != null ? Descendants(dlg).OfType<TextBlock>().SelectMany(t => InlineRuns(t.Inlines).Select(r => r.Text)).ToList() : new List<string>();
                string allText = string.Join(" ", texts.ToArray());
                string[] must = { "Created by:", "MoonyTwice", "GitHub: twoonymice", "Ko-fi: moonytwice", "Discord: MoonySB",
                    "Switch CFW, Sysmodules & Overlays", "Atmosphère", "Atmosphere-NX", "Hekate", "CTCaer", "Ultrahand Overlay", "ppkantorski", "nx-ovlloader", "ftpsrv", "ITotalJustice", "sys-patch", "impeeza", "Horizon-OC", "SwitchUpdater.ovl & Switch Updater HUD",
                    "Super Smash Bros. Ultimate Modding & Ecosystem", "ARCropolis", "Raytwo", "Skyline", "skyline-dev", "Smashline", "blujay-dev", "GameBanana", "Training Modpack", "jugeeya", "SSBU Online Deluxe", "saad-script", "Ultimate Latency", "MoonyDetect", "SableDetect", "nerf_0" };
                var missing = must.Where(m => allText.IndexOf(m, StringComparison.Ordinal) < 0).ToList();
                bool scrollable = dlg != null && dlg.ScrollForTest != null;
                var close = dlg != null ? dlg.CloseButtonForTest : null;
                bool closeOk = close != null && (close.Content as string) == "Close" && close.IsCancel;

                // click every link in the dialog
                var linkResults = new List<string>(); bool linksOk = dlg != null && dlg.LinksForTest.Count >= 19;
                if (dlg != null)
                {
                    for (int i = 0; i < dlg.LinksForTest.Count; i++)
                    {
                        var h = dlg.LinksForTest[i];
                        string expect = dlg.LinkUrlsForTest[i];
                        if (string.IsNullOrEmpty(expect)) continue;   // Discord copy link
                        int b4 = opened.Count;
                        ClickLink(h);
                        PumpMs(win, 20);
                        string got = opened.Count > b4 ? opened[opened.Count - 1] : "";
                        if (opened.Count != b4 + 1 || got != expect || !BrowserLinks.IsWebUrl(got)) { linksOk = false; linkResults.Add("MISMATCH " + expect + " -> " + got); }
                        else linkResults.Add(got);
                    }
                }
                bool creatorLinks = opened.Contains("https://github.com/twoonymice") && opened.Contains("https://ko-fi.com/moonytwice");
                int discordBefore = dlg != null ? dlg.DiscordCopyCountForTest : 0;
                if (dlg != null && dlg.DiscordLinkForTest != null) ClickLink(dlg.DiscordLinkForTest);
                PumpMs(win, 40);
                bool discordCopy = dlg != null && dlg.DiscordCopyCountForTest == discordBefore + 1;

                // Close button dismisses
                if (close != null) close.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                PumpMs(win, 150);
                bool closedByButton = dlg != null && !dlg.IsVisible && win.CreditsDialogForTestV1436 == null;

                // reopen and Esc dismisses
                creditsBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                PumpMs(win, 200);
                var dlg2 = win.CreditsDialogForTestV1436;
                bool reopened = dlg2 != null && dlg2.IsVisible && !ReferenceEquals(dlg2, dlg);
                bool dlg2Hidden = IsHiddenOffscreen(dlg2);
                if (dlg2 != null) PressEscape(dlg2);
                PumpMs(win, 150);
                bool closedByEsc = dlg2 != null && !dlg2.IsVisible && win.CreditsDialogForTestV1436 == null;

                check("4. Clicking 'Credits' opens the dark-glass 'Credits — Switch Mods Auto-Updater' dialog with MoonyTwice (GitHub / Ko-fi / Discord) + upstream Switch & Smash credits; every link routes through the test URL hook; Close and Esc dismiss it",
                    dlgOpen && titleOk && missing.Count == 0 && scrollable && closeOk && linksOk && creatorLinks && discordCopy && closedByButton && reopened && closedByEsc,
                    "open=" + dlgOpen + " title=" + titleOk + " missing=[" + string.Join(",", missing.ToArray()) + "] scroll=" + scrollable + " close=" + closeOk + " linksOk=" + linksOk + " links=[" + string.Join(",", linkResults.ToArray()) + "] creatorLinks=" + creatorLinks + " discordCopy=" + discordCopy + " closedByButton=" + closedByButton + " reopened=" + reopened + " closedByEsc=" + closedByEsc + " openedTotal=" + (opened.Count - before));

                // 5. hidden windows
                bool hidden = true;
                var wins = Application.Current != null ? Application.Current.Windows.OfType<Window>().ToList() : new List<Window>();
                if (wins.Any(w => !IsHiddenOffscreen(w))) hidden = false;
                check("5. All self-test windows (main window and Credits dialogs) stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)",
                    hidden && IsHiddenOffscreen(win) && dlgHidden && dlg2Hidden,
                    "allHidden=" + hidden + " windows=" + wins.Count + " mainLeft=" + win.Left + " mainOpacity=" + win.Opacity + " mainTaskbar=" + win.ShowInTaskbar + " dlgHidden=" + dlgHidden + " dlg2Hidden=" + dlg2Hidden);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                GbThumbnails.DisableLoading = prevThumb;
                BrowserLinks.OpenHookForTest = prevBrowserHook;
                string summary = "v1.4.36 self-test: " + passed + " passed, " + failed + " failed";
                Console.WriteLine(summary);
                try { File.WriteAllText(Path.Combine(outDir, "selftest_v1436.txt"), log.ToString() + summary + "\r\n"); } catch { }
            }
            return failed == 0 ? 0 : 1;
        }
    }
}
