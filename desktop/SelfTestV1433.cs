// v1.4.33 self-test suite: "GitHub: MoonyTwice" badge (flat white GitHub Octocat vector icon) directly between the Support Me
// (Ko-fi) button and the "Discord: MoonySB" badge on both pages; click opens https://github.com/twoonymice (captured via
// BrowserLinks.OpenHookForTest, so no real browser window is launched); the Discord badge keeps its hover-animated MoonySB GIF.
// Hidden off-screen windows (Opacity = 0, Left = -32000, ShowInTaskbar = false).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1433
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
            if (e == null) return Rect.Empty;
            return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        }

        static void Hover(UIElement el, bool enter)
        {
            el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = enter ? UIElement.MouseEnterEvent : UIElement.MouseLeaveEvent });
        }

        static void Click(UIElement el)
        {
            el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }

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

        static string Fmt(Rect r) { return r.IsEmpty ? "empty" : string.Format("[{0:0.#},{1:0.#}-{2:0.#},{3:0.#}]", r.Left, r.Top, r.Right, r.Bottom); }

        class PageCheck { public bool ok; public string detail; }

        static PageCheck CheckPage(MainWindow win, bool smash)
        {
            var pc = new PageCheck();
            win.SwitchPageForTest(smash);
            for (int i = 0; i < 6; i++) PumpMs(win, 40);
            var support = win.SupportMeButtonForTestV1428;
            var gh = win.GitHubBadgeForTestV1433;
            var icon = win.GitHubIconForTestV1433;
            var label = win.GitHubLabelForTestV1433;
            var dc = win.DiscordBadgeForTestV1432;
            Rect sb = BoundsIn(support, win), gb = BoundsIn(gh, win), ib = BoundsIn(icon, win), lb = BoundsIn(label, win), db = BoundsIn(dc, win);

            bool visible = support != null && gh != null && dc != null && support.IsVisible && gh.IsVisible && dc.IsVisible
                && icon != null && icon.IsVisible && label != null && label.IsVisible;
            bool order = !sb.IsEmpty && !gb.IsEmpty && !db.IsEmpty
                && gb.Top >= sb.Bottom - 0.5 && db.Top >= gb.Bottom - 0.5
                && gb.Top - sb.Bottom <= 10 && db.Top - gb.Bottom <= 10;
            bool rightAligned = Math.Abs(gb.Right - sb.Right) <= 1.0 && Math.Abs(db.Right - gb.Right) <= 1.0;
            string text = label != null ? label.Text : null;
            bool textOk = text == "GitHub: MoonyTwice";
            bool beside = ib.Right <= lb.Left + 0.5 && Math.Abs((ib.Top + ib.Bottom) / 2 - (lb.Top + lb.Bottom) / 2) <= 3;

            // vector icon: a Path with geometry, flat white fill, no bitmap/GIF Image anywhere in the GitHub badge
            var desc = Descendants(gh).ToList();
            bool noImage = !desc.OfType<Image>().Any();
            int pathCount = desc.OfType<System.Windows.Shapes.Path>().Count();
            var fill = icon != null ? icon.Fill as SolidColorBrush : null;
            bool whiteFill = fill != null && fill.Color == Colors.White;
            bool hasGeometry = icon != null && icon.Data != null && !icon.Data.Bounds.IsEmpty && icon.Data.ToString().Length > 40;
            bool iconSized = icon != null && icon.ActualWidth >= 16 && Math.Abs(icon.ActualWidth - icon.ActualHeight) <= 1.0;
            bool vectorOk = noImage && pathCount == 1 && whiteFill && hasGeometry && iconSized;

            // same dark-glass pill styling as the Discord badge
            var dBorder = dc as Border;
            bool pill = gh != null && dBorder != null && gh.CornerRadius == dBorder.CornerRadius && gh.Padding == dBorder.Padding
                && gh.BorderThickness == dBorder.BorderThickness && gh.Cursor == Cursors.Hand;
            string tip = gh != null && gh.ToolTip != null ? gh.ToolTip.ToString() : null;
            bool tipOk = tip != null && tip.IndexOf("github.com/twoonymice", StringComparison.OrdinalIgnoreCase) >= 0;

            bool inWindow = gb.Right <= win.ActualWidth + 0.5 && gb.Left >= 0 && gb.Bottom <= win.ActualHeight + 0.5 && gb.Left > win.ActualWidth / 2;
            // v1.4.36: Support Me now sits in the top row (Credits | Support Me) inside the same header column as the GitHub / Discord badges.
            bool sameParent = support != null && gh != null && dc != null
                && VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(support)) == VisualTreeHelper.GetParent(gh) && VisualTreeHelper.GetParent(gh) == VisualTreeHelper.GetParent(dc);

            // Discord badge below still carries the circular MoonySB avatar image
            var dImg = win.DiscordAvatarImageForTestV1432;
            bool discordAvatar = dImg != null && dImg.IsVisible && dImg.Clip is EllipseGeometry;
            var dLabel = win.DiscordLabelForTestV1432;
            bool discordText = dLabel != null && dLabel.Text == "Discord: MoonySB";

            pc.ok = visible && order && rightAligned && textOk && beside && vectorOk && pill && tipOk && inWindow && sameParent && discordAvatar && discordText;
            pc.detail = string.Format("{0}: visible={1} order={2} rightAligned={3} text='{4}' iconLeftOfLabel={5} vectorIcon={6}(noImage={7} paths={8} white={9} geom={10} size={11:0.#}x{12:0.#}) pillMatchesDiscord={13} tooltip='{14}' inWindow={15} sameParent={16} discordAvatar={17} discordText={18} support={19} github={20} discord={21} winW={22:0.#}",
                smash ? "smash" : "switch", visible, order, rightAligned, text, beside, vectorOk, noImage, pathCount, whiteFill, hasGeometry,
                icon != null ? icon.ActualWidth : -1, icon != null ? icon.ActualHeight : -1, pill, tip, inWindow, sameParent, discordAvatar, discordText,
                Fmt(sb), Fmt(gb), Fmt(db), win.ActualWidth);
            return pc;
        }

        static string GhJsonV1433(int count)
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

        static void AgeCacheV1433(string path, TimeSpan by)
        {
            try
            {
                string j = File.ReadAllText(path);
                var m = System.Text.RegularExpressions.Regex.Match(j, "\"savedUtc\":\"([^\"]+)\"");
                if (!m.Success) return;
                DateTime d = DateTime.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
                j = j.Replace(m.Groups[0].Value, "\"savedUtc\":\"" + d.Subtract(by).ToString("o", System.Globalization.CultureInfo.InvariantCulture) + "\"");
                File.WriteAllText(path, j, new UTF8Encoding(false));
            }
            catch { }
        }

        static ScrollViewer FindSvV1433(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var sv = c as ScrollViewer; if (sv != null) return sv;
                var r = FindSvV1433(c); if (r != null) return r;
            }
            return null;
        }

        static int CountEffectsV1433(DependencyObject d)
        {
            int n = 0;
            var u = d as UIElement;
            if (u != null && u.Effect != null) n++;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) n += CountEffectsV1433(VisualTreeHelper.GetChild(d, i));
            return n;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string tmpRoot = System.IO.Path.Combine(workDir, "tmp_v1433_" + Guid.NewGuid().ToString("N").Substring(0, 8));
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
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = System.IO.Path.Combine(tmpRoot, "backups");
                GbThumbnails.DisableLoading = true;
                var opened = new List<string>();
                BrowserLinks.OpenHookForTest = u => { opened.Add(u); return true; };   // never launch a real browser

                check("1. App version is 1.4.33 (1.4.33.0)",
                    RemoteSources.AppVersion == "1.4.37" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.37.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                Hide(win);
                win.Show();
                Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 15; i++) PumpMs(win, 40);
                var waitEnd = DateTime.Now.AddSeconds(8);
                while (win.DiscordStaticFrameForTestV1432 == null && DateTime.Now < waitEnd) PumpMs(win, 30);

                var p1 = CheckPage(win, true);
                check("2. Smash Mods page: vertical order Support Me -> 'GitHub: MoonyTwice' -> 'Discord: MoonySB', GitHub badge has a flat white GitHub vector icon left of the label, Discord-matching pill, tooltip", p1.ok, p1.detail);
                var p2 = CheckPage(win, false);
                check("3. Switch Mods page: vertical order Support Me -> 'GitHub: MoonyTwice' -> 'Discord: MoonySB', GitHub badge has a flat white GitHub vector icon left of the label, Discord-matching pill, tooltip", p2.ok, p2.detail);

                check("4. GitHub badge constants: label 'GitHub: MoonyTwice', target URL https://github.com/twoonymice",
                    MainWindow.GitHubBadgeTextV1433 == "GitHub: MoonyTwice" && MainWindow.GitHubProfileUrlV1433 == "https://github.com/twoonymice",
                    "label=" + MainWindow.GitHubBadgeTextV1433 + " url=" + MainWindow.GitHubProfileUrlV1433);

                // 5/6. click opens GitHub profile (hooked, no browser launched)
                var gh = win.GitHubBadgeForTestV1433;
                foreach (bool smash in new[] { true, false })
                {
                    win.SwitchPageForTest(smash); PumpMs(win, 100);
                    int before = opened.Count;
                    Click(gh);
                    PumpMs(win, 60);
                    string got = opened.Count > before ? opened[opened.Count - 1] : "";
                    check((smash ? "5" : "6") + ". " + (smash ? "Smash" : "Switch") + " Mods page: clicking the GitHub badge opens https://github.com/twoonymice (captured by test hook, no browser window)",
                        opened.Count == before + 1 && got == "https://github.com/twoonymice",
                        "opened=" + (opened.Count - before) + " url='" + got + "' clicks=" + win.GitHubOpenCountForTestV1433);
                }

                // 7. Discord badge still: static frame 0 at rest
                var dBadge = win.DiscordBadgeForTestV1432;
                var dImg = win.DiscordAvatarImageForTestV1432;
                check("7. Discord: MoonySB badge below still shows the static MoonySB avatar frame 0 at rest (no animation running)",
                    !win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 == 0 && win.DiscordShowingStaticFrameForTestV1432,
                    "animating=" + win.DiscordAnimatingForTestV1432 + " index=" + win.DiscordFrameIndexForTestV1432 + " staticFrame0=" + win.DiscordShowingStaticFrameForTestV1432);

                // hovering the GitHub badge must not animate the Discord avatar
                Hover(gh, true); PumpMs(win, 200);
                bool ghHoverNoDiscordAnim = !win.DiscordAnimatingForTestV1432 && win.DiscordShowingStaticFrameForTestV1432;
                Hover(gh, false); PumpMs(win, 60);

                // 8. Discord hover animation still works and resets
                Hover(dBadge, true);
                var decEnd = DateTime.Now.AddSeconds(8);
                while (!win.DiscordAnimatingForTestV1432 && DateTime.Now < decEnd) PumpMs(win, 15);
                var seen = new HashSet<int>();
                var end = DateTime.Now.AddMilliseconds(700);
                while (DateTime.Now < end) { PumpMs(win, 15); seen.Add(win.DiscordFrameIndexForTestV1432); }
                bool animated = win.DiscordAnimatingForTestV1432 && seen.Count >= 3 && win.DiscordFrameCountForTestV1432 == 104;
                Hover(dBadge, false); PumpMs(win, 150);
                bool reset = !win.DiscordAnimatingForTestV1432 && win.DiscordFrameIndexForTestV1432 == 0 && win.DiscordShowingStaticFrameForTestV1432;
                check("8. Discord: MoonySB avatar still animates on hover and resets to frame 0 on leave; hovering the GitHub badge does not animate it",
                    animated && reset && ghHoverNoDiscordAnim,
                    "animated=" + animated + " distinctIndexes=" + seen.Count + " frames=" + win.DiscordFrameCountForTestV1432 + " resetAfterLeave=" + reset + " githubHoverLeftDiscordStatic=" + ghHoverNoDiscordAnim);

                // 9. layout at 1366 and 1040 on both pages
                var layout = new List<string>(); bool layoutOk = true;
                foreach (double wdt in new[] { 1366.0, 1040.0 })
                {
                    win.Width = wdt;
                    foreach (bool smash in new[] { true, false })
                    {
                        win.SwitchPageForTest(smash); PumpMs(win, 120);
                        Rect s = BoundsIn(win.SupportMeButtonForTestV1428, win), g = BoundsIn(gh, win), d = BoundsIn(dBadge, win);
                        bool inside = s.Right <= win.ActualWidth - 5 && g.Right <= win.ActualWidth - 5 && d.Right <= win.ActualWidth - 5
                            && g.Left > win.ActualWidth / 2 && d.Left > win.ActualWidth / 2 && s.Left > win.ActualWidth / 2
                            && d.Bottom <= win.ActualHeight - 5 && g.Top >= s.Bottom - 0.5 && d.Top >= g.Bottom - 0.5;
                        if (!inside) layoutOk = false;
                        layout.Add(string.Format("w={0:0.#} {1}: support={2} github={3} discord={4} inside={5}", win.ActualWidth, smash ? "smash" : "switch", Fmt(s), Fmt(g), Fmt(d), inside));
                    }
                }
                check("9. All 3 header items (Support Me, GitHub: MoonyTwice, Discord: MoonySB) fit cleanly inside the window at 1366px and 1040px on both pages", layoutOk, string.Join(" | ", layout.ToArray()));

                // 11-16. Popular Switch Mods: virtualized list, disk cache, streaming, UI responsiveness
                var prevHttp = PopularModsV1421.HttpHook;
                var prevTag = PopularModsV1421.TagHook;
                string prevCache = PopularModsV1421.CacheDirOverride;
                bool prevDiskDisabled = PopularDiskCacheV1433.DisabledForTest;
                try
                {
                    PopularModsV1421.CacheDirOverride = tmpRoot;
                    PopularDiskCacheV1433.DisabledForTest = false;
                    int fetches = 0;
                    PopularModsV1421.HttpHook = u => { Interlocked.Increment(ref fetches); Thread.Sleep(250); return GhJsonV1433(20); };
                    int tagCalls = 0;
                    PopularModsV1421.TagHook = repo => { Interlocked.Increment(ref tagCalls); Thread.Sleep(40); return "v2.0.0"; };
                    string stars = PopularModsV1421.GhStars, trend = PopularModsV1421.GhHot;

                    PopularModsV1421.ClearSessionCache();
                    foreach (var m in new[] { stars, trend }) try { File.Delete(PopularDiskCacheV1433.FileFor(false, m)); } catch { }
                    win.SwitchPageForTest(false); PumpMs(win, 100);
                    var swOpen = System.Diagnostics.Stopwatch.StartNew();
                    var dlg = win.OpenPopularMods(false);
                    long openMs = swOpen.ElapsedMilliseconds;
                    Hide(dlg);
                    double maxStall = 0;
                    Action<PopularModsDialog, int> watch = (d, maxMs) =>
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
                        var endT = DateTime.Now.AddMilliseconds(maxMs);
                        while (DateTime.Now < endT)
                        {
                            Pump(d);
                            double now = clock.Elapsed.TotalMilliseconds;
                            if (now - last > maxStall) maxStall = now - last;
                            last = now;
                            Thread.Sleep(8);
                            if (d.LastLoadFinishedForTest && clock.ElapsedMilliseconds > 1500) break;
                        }
                        PumpMs(d, 300);
                    };
                    watch(dlg, 15000);
                    var lb = dlg.ListBoxForTestV1433;
                    bool virt = lb != null && VirtualizingPanel.GetIsVirtualizing(lb) && VirtualizingPanel.GetVirtualizationMode(lb) == VirtualizationMode.Recycling
                        && VirtualizingPanel.GetScrollUnit(lb) == ScrollUnit.Pixel && ScrollViewer.GetCanContentScroll(lb)
                        && lb.ItemsPanel != null && lb.ItemsPanel.VisualTree != null && lb.ItemsPanel.VisualTree.Type == typeof(VirtualizingStackPanel);
                    int outerScroll = 0;
                    var parent = lb != null ? VisualTreeHelper.GetParent(lb) as Panel : null;
                    if (parent != null) foreach (var c in parent.Children) if (c is ScrollViewer) outerScroll++;
                    int effects = CountEffectsV1433(dlg);
                    bool coldLoaded = dlg.LastLoadFinishedForTest && dlg.RenderedCount == 20 && lb != null && lb.Items.Count == 20;
                    check("11. Popular Switch Mods uses a virtualized ListBox (recycling, pixel scroll, CanContentScroll, VirtualizingStackPanel) with no outer ScrollViewer and no DropShadow/Blur effects; cold open renders 20 cards",
                        virt && outerScroll == 0 && effects == 0 && coldLoaded,
                        "virtualized=" + virt + " outerScrollViewers=" + outerScroll + " effects=" + effects + " loaded=" + coldLoaded + " rendered=" + dlg.RenderedCount + " items=" + (lb == null ? -1 : lb.Items.Count) + " openMs=" + openMs + " streamChunks=" + dlg.StreamChunksForTestV1433 + " fetches=" + fetches);
                    bool streamed = dlg.StreamChunksForTestV1433 >= 5 && dlg.StreamFinishedForTestV1433;
                    check("12. Cards stream into the list incrementally in small background-priority chunks (more than one chunk for 20 cards)", streamed,
                        "streamChunks=" + dlg.StreamChunksForTestV1433 + " streamFinished=" + dlg.StreamFinishedForTestV1433);
                    bool diskWritten = File.Exists(PopularDiskCacheV1433.FileFor(false, stars));
                    double coldStall = maxStall;
                    dlg.Close(); PumpMs(win, 100);

                    var dlgT = win.OpenPopularMods(false); Hide(dlgT);
                    maxStall = 0; watch(dlgT, 15000);
                    dlgT.Load(trend, false);
                    var endT2 = DateTime.Now.AddSeconds(15);
                    while ((!dlgT.LastLoadFinishedForTest || dlgT.CurrentMode != trend) && DateTime.Now < endT2) PumpMs(dlgT, 20);
                    PumpMs(dlgT, 500);
                    bool trendDisk = File.Exists(PopularDiskCacheV1433.FileFor(false, trend));
                    dlgT.Close(); PumpMs(win, 100);

                    TimeSpan ageS, ageT;
                    var cs = PopularDiskCacheV1433.Load(false, stars, out ageS);
                    var ct = PopularDiskCacheV1433.Load(false, trend, out ageT);
                    bool ttlOk = PopularDiskCacheV1433.Ttl(false, stars) == TimeSpan.FromHours(6) && PopularDiskCacheV1433.Ttl(false, trend) >= TimeSpan.FromMinutes(30) && PopularDiskCacheV1433.Ttl(false, trend) <= TimeSpan.FromMinutes(60);
                    check("13. Disk cache round-trip: Most Starred (All-Time) and Trending lists are saved to disk and load back with 20 entries; TTLs 6 h / 30-60 min",
                        diskWritten && trendDisk && cs != null && cs.Items.Count == 20 && ct != null && ct.Items.Count == 20 && ttlOk,
                        "starsFile=" + diskWritten + " trendFile=" + trendDisk + " starsItems=" + (cs == null ? -1 : cs.Items.Count) + " trendItems=" + (ct == null ? -1 : ct.Items.Count) + " ttlStars=" + PopularDiskCacheV1433.Ttl(false, stars) + " ttlTrend=" + PopularDiskCacheV1433.Ttl(false, trend) + " ageStarsSec=" + ageS.TotalSeconds.ToString("0"));

                    PopularModsV1421.ClearSessionCache();
                    int fetchesBefore = fetches;
                    var sw2 = System.Diagnostics.Stopwatch.StartNew();
                    var dlg2 = win.OpenPopularMods(false); Hide(dlg2);
                    long untilShown = -1;
                    var e3 = DateTime.Now.AddSeconds(5);
                    while (DateTime.Now < e3) { Pump(dlg2); if (dlg2.RenderedCount == 20 && dlg2.ShownFromDiskCacheForTestV1433) { untilShown = sw2.ElapsedMilliseconds; break; } Thread.Sleep(2); }
                    bool freshNoRefresh = dlg2.ShownFromDiskCacheForTestV1433 && !dlg2.BackgroundRefreshStartedForTestV1433;
                    PumpMs(dlg2, 800);
                    bool noNetwork = fetches == fetchesBefore;
                    check("14. Reopening Popular Switch Mods with a fresh disk cache shows the saved Most Starred list instantly without any network fetch",
                        untilShown >= 0 && untilShown < 500 && freshNoRefresh && noNetwork && dlg2.RenderedCount == 20,
                        "shownFromDisk=" + dlg2.ShownFromDiskCacheForTestV1433 + " msUntilShown=" + untilShown + " backgroundRefresh=" + dlg2.BackgroundRefreshStartedForTestV1433 + " fetchesDuringReopen=" + (fetches - fetchesBefore) + " rendered=" + dlg2.RenderedCount);

                    dlg2.Close(); PumpMs(win, 60);
                    PopularModsV1421.ClearSessionCache();
                    AgeCacheV1433(PopularDiskCacheV1433.FileFor(false, stars), TimeSpan.FromHours(7));
                    fetchesBefore = fetches;
                    var dlg3 = win.OpenPopularMods(false); Hide(dlg3);
                    maxStall = 0;
                    var sw3 = System.Diagnostics.Stopwatch.StartNew();
                    long shownStale = -1;
                    var e4 = DateTime.Now.AddSeconds(5);
                    while (DateTime.Now < e4) { Pump(dlg3); if (dlg3.RenderedCount == 20 && dlg3.ShownFromDiskCacheForTestV1433) { shownStale = sw3.ElapsedMilliseconds; break; } Thread.Sleep(2); }
                    bool bgStarted = dlg3.BackgroundRefreshStartedForTestV1433;
                    var e5 = DateTime.Now.AddSeconds(15);
                    while (fetches == fetchesBefore && DateTime.Now < e5) PumpMs(dlg3, 20);
                    while (!dlg3.LastLoadFinishedForTest && DateTime.Now < e5) PumpMs(dlg3, 20);
                    PumpMs(dlg3, 1500);
                    TimeSpan ageAfter; PopularDiskCacheV1433.Load(false, stars, out ageAfter);
                    check("15. A stale disk cache (older than its TTL) is shown instantly and refreshed silently in the background, rewriting the cache",
                        shownStale >= 0 && shownStale < 500 && bgStarted && fetches > fetchesBefore && ageAfter < TimeSpan.FromMinutes(5) && dlg3.RenderedCount == 20,
                        "msUntilShown=" + shownStale + " backgroundRefresh=" + bgStarted + " fetches=" + (fetches - fetchesBefore) + " cacheAgeAfterSec=" + ageAfter.TotalSeconds.ToString("0") + " rendered=" + dlg3.RenderedCount);

                    var stalls = new List<string>(); double worst = 0;
                    Action<string, Action> timed = (name, act) =>
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0, mx = 0;
                        act();
                        var eT = DateTime.Now.AddSeconds(12);
                        while (DateTime.Now < eT)
                        {
                            Pump(dlg3);
                            double now = clock.Elapsed.TotalMilliseconds;
                            if (now - last > mx) mx = now - last;
                            last = now; Thread.Sleep(8);
                            if (dlg3.LastLoadFinishedForTest && clock.ElapsedMilliseconds > 1200) break;
                        }
                        PumpMs(dlg3, 300);
                        if (mx > worst) worst = mx;
                        stalls.Add(name + "=" + mx.ToString("0") + "ms");
                    };
                    timed("trendingTab", () => dlg3.Load(trend, false));
                    bool trendShown = dlg3.CurrentMode == trend && dlg3.RenderedCount == 20;
                    timed("starsTab", () => dlg3.Load(stars, false));
                    int fb = fetches;
                    timed("manualRefresh", () => dlg3.Load(stars, true));
                    bool refreshed = fetches > fb && dlg3.RenderedCount == 20;
                    var lb3 = dlg3.ListBoxForTestV1433;
                    int passesBefore = dlg3.RenderPassesForTestV1431;
                    var sv = lb3 != null ? FindSvV1433(lb3) : null;
                    if (sv != null) sv.ScrollToVerticalOffset(120);
                    PumpMs(dlg3, 200);
                    double offBefore = dlg3.ScrollOffsetForTestV1433;
                    PumpMs(dlg3, 2500);
                    double offAfter = dlg3.ScrollOffsetForTestV1433;
                    bool noRebuild = dlg3.RenderPassesForTestV1431 == passesBefore;
                    check("16. Tab switches and manual Refresh stay non-blocking (max UI-thread stall < 400 ms), manual Refresh forces a network pull, and background enrichment updates cards in place without rebuilding the list or moving the scroll offset",
                        worst < 400 && coldStall < 400 && trendShown && refreshed && noRebuild && Math.Abs(offAfter - offBefore) < 0.5,
                        string.Join(" ", stalls.ToArray()) + " coldStallMs=" + coldStall.ToString("0") + " trendShown=" + trendShown + " manualRefreshFetched=" + refreshed + " renderPassesDuringEnrich=" + (dlg3.RenderPassesForTestV1431 - passesBefore) + " inPlaceUpdates=" + dlg3.InPlaceUpdatesForTestV1433 + " scrollOffset=" + offBefore.ToString("0.#") + "->" + offAfter.ToString("0.#") + " scrollableHeight=" + (sv == null ? -1 : sv.ScrollableHeight));
                    dlg3.Close(); PumpMs(win, 100);
                }
                finally
                {
                    PopularModsV1421.HttpHook = prevHttp; PopularModsV1421.TagHook = prevTag; PopularModsV1421.CacheDirOverride = prevCache;
                    PopularDiskCacheV1433.DisabledForTest = prevDiskDisabled;
                    PopularModsV1421.ClearSessionCache();
                }

                // 10. Support Me URL, no unexpected browser opens, hidden windows
                bool hidden = true;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!IsHiddenOffscreen(w)) hidden = false;
                bool onlyGitHub = opened.Count == 2 && opened.All(u => u == "https://github.com/twoonymice");
                check("10. Support Me still links to https://ko-fi.com/moonytwice, only the two GitHub click URLs were requested (hooked), and all self-test windows are hidden off-screen",
                    MainWindow.SupportMeUrlV1428 == "https://ko-fi.com/moonytwice" && onlyGitHub && hidden && IsHiddenOffscreen(win),
                    "supportUrl=" + MainWindow.SupportMeUrlV1428 + " opened=[" + string.Join(",", opened.ToArray()) + "] hidden=" + hidden + " winLeft=" + win.Left + " opacity=" + win.Opacity + " taskbar=" + win.ShowInTaskbar);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                GbThumbnails.DisableLoading = prevThumb;
                BrowserLinks.OpenHookForTest = prevBrowserHook;
                try { File.WriteAllText(System.IO.Path.Combine(workDir, "selftest_v1433.log"), log.ToString(), new UTF8Encoding(false)); } catch { }
            }
            Console.WriteLine("SelfTestV1433: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}
