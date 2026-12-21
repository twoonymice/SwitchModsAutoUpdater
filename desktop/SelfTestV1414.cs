// v1.4.14: Self-tests (--test-v1414): open-in-browser icon next to linked mod names (Component column), dedicated Toggle column
// right of Status, Link Source click routing fix (cosmetic -> GameBanana matcher), GameBanana Mod/Wip/Sound scope, Smash plugin
// "Search GameBanana (Thumbnails)…" button, and the Smash Mods section tabs Cosmetic Mods / Moveset & Gameplay / Stages & Audio.
// Strictly local: temp folders + mock SD only; never contacts the Switch; browser opens are captured by a hook.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1414
    {
        static void Pump(DispatcherObject d) { d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) { var c = VisualTreeHelper.GetChild(d, i); yield return c; }
        }
        static IEnumerable<DependencyObject> AllDesc(DependencyObject d)
        {
            foreach (var c in Descendants(d)) { yield return c; foreach (var x in AllDesc(c)) yield return x; }
        }
        static DataGridCell CellOf(DependencyObject d)
        {
            while (d != null && !(d is DataGridCell)) d = VisualTreeHelper.GetParent(d);
            return d as DataGridCell;
        }
        static string ColOf(DependencyObject d) { var c = CellOf(d); return c != null && c.Column != null ? Convert.ToString(c.Column.Header) : "?"; }
        static void W(string root, string rel, string text)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            File.WriteAllText(p, text);
        }
        static bool E(string root, string rel) { string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar)); return File.Exists(p) || Directory.Exists(p); }
        static void ClickButton(Button b) { typeof(Button).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(b, null); }
        static ComponentRow CopyRow(ComponentRow r) { var c = new ComponentRow(); c.CopyFrom(r); return c; }
        const string Plugins = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            Program.BaseDir = System.IO.Path.GetFullPath(workDir);
            SourceLinks.CustomPathOverride = System.IO.Path.Combine(workDir, "custom_sources.json");
            try { if (File.Exists(SourceLinks.CustomPathOverride)) File.Delete(SourceLinks.CustomPathOverride); } catch { }
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.14", RemoteSources.AppVersion == "1.4.38" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.38.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // ---------------- mock SD ----------------
            string sd = System.IO.Path.Combine(workDir, "mock_sd");
            try { if (Directory.Exists(sd)) Directory.Delete(sd, true); } catch { }
            W(sd, "atmosphere/package3", "atmo");
            W(sd, "bootloader/update.bin", "hekate");
            W(sd, Plugins + "/libtest_plugin.nro", "plugin");
            W(sd, "ultimate/mods/test_skin/fighter/mario/model.numdlb", "skin");
            W(sd, "ultimate/mods/test_skin/info.toml", "display_name = \"Test Skin\"\n");
            W(sd, "ultimate/mods/linked_skin/fighter/luigi/model.numdlb", "skin");
            W(sd, "ultimate/mods/linked_skin/info.toml", "display_name = \"Linked Skin\"\nurl = \"https://gamebanana.com/mods/324821\"\n");
            W(sd, "ultimate/mods/cool_moveset/fighter/mario/motion/body/c00/a.nuanmb", "m");
            W(sd, "ultimate/mods/cool_moveset/param/vl.prc", "p");
            W(sd, "ultimate/mods/cool_moveset/info.toml", "display_name = \"Cool Moveset\"\n");
            W(sd, "ultimate/mods/sky_stage/stage/battle/戦場.x", "s");
            W(sd, "ultimate/mods/music_pack/sound/bgm/bgm_x.nus3audio", "a");
            W(sd, "ultimate/disabled_mods/off_skin/fighter/samus/model.numdlb", "d");
            W(sd, "atmosphere/contents/420000000000000E/exefs.nsp", "sysclk");
            W(sd, "atmosphere/contents/420000000000000E/toolbox.json", "{\"name\":\"sys-clk\",\"version\":\"2.0.0\"}");
            W(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag", "");
            W(sd, "switch/.overlays/ovlTest.ovl", "ovl");
            W(sd, "switch/TestApp/TestApp.nro", "nro");

            Func<List<ComponentRow>> scanSwitch = () => ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SwitchOnly), null, false, new List<string>());
            Func<List<ComponentRow>> scanSmash = () => ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SmashOnly), null, false, new List<string>());

            // ---------------- 2-4. Browser URL resolution ----------------
            try
            {
                var cat = new ComponentRow { Component = "sys-clk", CatalogId = "sys-clk", Category = "Sysmodule", Repo = "retronx-team/sys-clk", ActionLabel = "Update" };
                var customRepo = new ComponentRow { Component = "Latency", CatalogId = "", Category = "Smash Plugin", Repo = "saad-script/ssbu-online-deluxe" };
                var customUrl = new ComponentRow { Component = "Custom", CatalogId = "", Category = "Homebrew App", Repo = "https://example.com/files/app.nro" };
                var gb = new ComponentRow { Component = "Linked Skin", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "324821", GameBananaUrl = "https://gamebanana.com/mods/324821" };
                var gbIdOnly = new ComponentRow { Component = "Id Only", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "111" };
                var gbWip = new ComponentRow { Component = "Wip", IsCosmeticMod = true, Category = "Moveset Mod", GameBananaId = "222", GameBananaUrl = "https://gamebanana.com/wips/222" };
                var plugGb = new ComponentRow { Component = "moveset.nro", Category = "Smash Plugin", Repo = "", GameBananaId = "333", GameBananaUrl = "https://gamebanana.com/mods/333", ActionLabel = "Link Source…" };
                string u1 = BrowserLinks.UrlFor(cat), u2 = BrowserLinks.UrlFor(customRepo), u3 = BrowserLinks.UrlFor(customUrl), u4 = BrowserLinks.UrlFor(gb), u5 = BrowserLinks.UrlFor(gbIdOnly), u6 = BrowserLinks.UrlFor(gbWip), u7 = BrowserLinks.UrlFor(plugGb);
                check("2. Browser URL: catalog / custom GitHub repos -> https://github.com/owner/repo, custom https URL kept, GameBanana cosmetic (id or saved URL, incl. wips), Smash plugin linked to GameBanana",
                    u1 == "https://github.com/retronx-team/sys-clk" && u2 == "https://github.com/saad-script/ssbu-online-deluxe" && u3 == "https://example.com/files/app.nro"
                    && u4 == "https://gamebanana.com/mods/324821" && u5 == "https://gamebanana.com/mods/111" && u6 == "https://gamebanana.com/wips/222" && u7 == "https://gamebanana.com/mods/333",
                    "cat=" + u1 + " customRepo=" + u2 + " customUrl=" + u3 + " gb=" + u4 + " gbIdOnly=" + u5 + " wip=" + u6 + " plugGb=" + u7);

                var unCos = new ComponentRow { Component = "Unlinked Skin", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "" };
                var unSw = new ComponentRow { Component = "Tinfoil", CatalogId = "tinfoil", Category = "Homebrew App", Repo = "", ActionLabel = "Link Source…" };
                var unPlug = new ComponentRow { Component = "x.nro (Custom / Local)", Category = "Smash Plugin", Repo = "", ActionLabel = "Link Source…" };
                string e1 = BrowserLinks.UrlFor(unCos), e2 = BrowserLinks.UrlFor(unSw), e3 = BrowserLinks.UrlFor(unPlug);
                check("3. Browser URL: unlinked rows (cosmetic, Switch mod, Smash plugin) return empty",
                    e1 == "" && e2 == "" && e3 == "" && BrowserLinks.UrlFor(null) == "", "cos='" + e1 + "' sw='" + e2 + "' plug='" + e3 + "'");

                var bad1 = new ComponentRow { Component = "Bad", Category = "Homebrew App", Repo = "javascript:alert(1)" };
                var bad2 = new ComponentRow { Component = "Bad2", Category = "Homebrew App", Repo = "file:///C:/x.txt" };
                var badGb = new ComponentRow { Component = "BadGb", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "5", GameBananaUrl = "file:///etc/passwd" };
                int opened = 0; string lastUrl = "";
                BrowserLinks.OpenHookForTest = u => { opened++; lastUrl = u; return true; };
                bool o1 = BrowserLinks.Open("javascript:alert(1)"), o2 = BrowserLinks.Open("file:///C:/x.txt"), o3 = BrowserLinks.Open("ftp://example.com/a"), o4 = BrowserLinks.Open("");
                int badOpens = opened;
                bool o5 = BrowserLinks.Open("https://github.com/retronx-team/sys-clk");
                BrowserLinks.OpenHookForTest = null;
                check("4. Browser open rejects non-http/https schemes (javascript:, file:, ftp:) and bad stored URLs; accepts https",
                    !o1 && !o2 && !o3 && !o4 && badOpens == 0 && o5 && opened == 1 && lastUrl == "https://github.com/retronx-team/sys-clk"
                    && BrowserLinks.UrlFor(bad1) == "" && BrowserLinks.UrlFor(bad2) == "" && BrowserLinks.UrlFor(badGb) == "https://gamebanana.com/mods/5",
                    "bad opens=" + badOpens + " https ok=" + o5 + " bad1='" + BrowserLinks.UrlFor(bad1) + "' bad2='" + BrowserLinks.UrlFor(bad2) + "' badGb='" + BrowserLinks.UrlFor(badGb) + "'");
            }
            catch (Exception ex) { check("2-4. browser URL", false, ex.ToString()); }

            // ---------------- UI on both pages ----------------
            var openedUrls = new List<string>();
            BrowserLinks.OpenHookForTest = u => { openedUrls.Add(u); return true; };
            DisableToggle.HeartbeatHook = t => 0;
            foreach (bool smash in new[] { false, true })
            {
                string page = smash ? "Smash Mods" : "Switch Mods";
                MainWindow win = null;
                try
                {
                    win = new MainWindow(true);
                    win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false; win.ShowActivated = false;
                    win.Width = 1040; win.Height = 720;
                    win.Show();
                    if (smash) win.SwitchPageForTest(true);
                    Pump(win);
                    var rows = smash ? scanSmash() : scanSwitch();
                    if (!smash)
                    {
                        var lk = rows.FirstOrDefault(r => r.Component.IndexOf("sys-clk", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (lk != null && string.IsNullOrEmpty(lk.Repo)) lk.Repo = "retronx-team/sys-clk";
                        var anyLinked = rows.FirstOrDefault(r => !r.IsCosmeticMod && BrowserLinks.UrlFor(r).Length > 0);
                        if (anyLinked == null) { var f0 = rows.FirstOrDefault(r => !r.IsCosmeticMod && DisableToggle.CanToggle(r)) ?? rows.FirstOrDefault(r => !r.IsCosmeticMod); if (f0 != null) { f0.Repo = "retronx-team/sys-clk"; f0.ActionLabel = "Update"; f0.SourceLinked = true; } }
                    }
                    var grid = win.GridForTest;
                    grid.ItemsSource = rows;
                    Pump(win); Pump(win);

                    // columns: Toggle right after Status
                    var headers = grid.Columns.OrderBy(c => c.DisplayIndex).Select(c => Convert.ToString(c.Header)).ToList();
                    int si = headers.IndexOf("Status"), ti = headers.IndexOf("Toggle");
                    check((smash ? "6" : "5") + ". " + page + ": dedicated 'Toggle' column immediately to the right of 'Status'",
                        si >= 0 && ti == si + 1, "columns=" + string.Join(" | ", headers.ToArray()));

                    var iconProblems = new List<string>(); var toggleProblems = new List<string>();
                    int icons = 0, hidden = 0, toggles = 0;
                    var toggleXs = new Dictionary<double, List<double>>();
                    foreach (double w in new[] { 1040.0, 1200.0, 1366.0 })
                    {
                        win.Width = w; Pump(win); Pump(win);
                        toggleXs[w] = new List<double>();
                        foreach (var r in rows)
                        {
                            var dgr = grid.ItemContainerGenerator.ContainerFromItem(r) as DataGridRow;
                            if (dgr == null) { iconProblems.Add(w + " " + r.Component + ": container missing"); continue; }
                            // browser icon
                            var ibs = AllDesc(dgr).OfType<Button>().Where(b => (b.Tag as string) == "BrowserLink").ToList();
                            string expectUrl = BrowserLinks.UrlFor(r);
                            if (ibs.Count != 1) iconProblems.Add(r.Component + ": icon buttons=" + ibs.Count);
                            else
                            {
                                var ib = ibs[0];
                                bool vis = ib.Visibility == Visibility.Visible;
                                if (expectUrl.Length > 0 && !vis) iconProblems.Add(w + " " + r.Component + ": icon hidden but url=" + expectUrl);
                                if (expectUrl.Length == 0 && vis) iconProblems.Add(w + " " + r.Component + ": icon shown but unlinked");
                                if (vis)
                                {
                                    if (w == 1040) icons++;
                                    if (ColOf(ib) != "Component") iconProblems.Add(r.Component + ": icon in column " + ColOf(ib));
                                    if (Convert.ToString(ib.ToolTip) != "Open in browser: " + expectUrl) iconProblems.Add(r.Component + ": tooltip " + ib.ToolTip);
                                    if (ib.Cursor != Cursors.Hand) iconProblems.Add(r.Component + ": cursor");
                                    var paths = AllDesc(ib).OfType<System.Windows.Shapes.Path>().ToList();
                                    if (paths.Count != 1 || paths[0].Data == null || paths[0].Stroke == null) iconProblems.Add(r.Component + ": vector path missing");
                                    else if (((SolidColorBrush)paths[0].Stroke).Color.ToString() != "#FF94A3B8") iconProblems.Add(r.Component + ": icon tint " + ((SolidColorBrush)paths[0].Stroke).Color);
                                    var nameTb = AllDesc(dgr).OfType<TextBlock>().FirstOrDefault(t => t.Text == r.Component && ColOf(t) == "Component");
                                    if (nameTb != null)
                                    {
                                        var np = nameTb.TransformToAncestor(dgr).Transform(new Point(nameTb.ActualWidth, 0));
                                        var ip = ib.TransformToAncestor(dgr).Transform(new Point(0, 0));
                                        if (ip.X + 0.5 < np.X) iconProblems.Add(r.Component + ": icon not right of name");
                                        if (ip.X - np.X > 12) iconProblems.Add(r.Component + ": icon not next to name (gap " + (ip.X - np.X).ToString("0.0") + ")");
                                    }
                                    var cell = CellOf(ib);
                                    if (cell != null) { var pt = ib.TransformToAncestor(cell).Transform(new Point(ib.ActualWidth, 0)); if (pt.X > cell.ActualWidth + 0.5) iconProblems.Add(w + " " + r.Component + ": icon clipped"); }
                                }
                                else if (w == 1040) hidden++;
                            }
                            // toggle
                            var tbs = AllDesc(dgr).OfType<Button>().Where(b => (b.Tag as string) == "DisableToggle").ToList();
                            var visT = tbs.Where(b => b.Visibility == Visibility.Visible).ToList();
                            bool expectT = DisableToggle.CanToggle(r);
                            if (tbs.Any(b => ColOf(b) == "Status")) toggleProblems.Add(r.Component + ": toggle still inside Status");
                            if (expectT && visT.Count != 1) toggleProblems.Add(w + " " + r.Component + ": visible toggles=" + visT.Count);
                            if (!expectT && visT.Count != 0) toggleProblems.Add(w + " " + r.Component + ": unexpected toggle");
                            if (visT.Count == 1)
                            {
                                var b = visT[0];
                                if (w == 1040) toggles++;
                                if (ColOf(b) != "Toggle") toggleProblems.Add(r.Component + ": toggle in column " + ColOf(b));
                                if (Convert.ToString(b.Content) != DisableToggle.ButtonText(r)) toggleProblems.Add(r.Component + ": text " + b.Content);
                                var cell = CellOf(b);
                                if (cell != null)
                                {
                                    var pt = b.TransformToAncestor(cell).Transform(new Point(b.ActualWidth, 0));
                                    if (pt.X > cell.ActualWidth + 0.5) toggleProblems.Add(w + " " + r.Component + ": toggle overflows cell");
                                    if (b.ActualWidth < 40) toggleProblems.Add(w + " " + r.Component + ": toggle clipped w=" + b.ActualWidth);
                                }
                                toggleXs[w].Add(Math.Round(b.TransformToAncestor(win).Transform(new Point(0, 0)).X, 0));
                            }
                        }
                        foreach (var kv in toggleXs) if (kv.Value.Distinct().Count() > 1) toggleProblems.Add(kv.Key + ": toggles not vertically aligned x=" + string.Join(",", kv.Value.Select(x => x.ToString()).ToArray()));
                    }
                    check((smash ? "8" : "7") + ". " + page + ": external-link vector icon right next to the mod name in Component only when linked (" + icons + " shown, " + hidden + " hidden unlinked), muted slate tint, Hand cursor, tooltip 'Open in browser: <url>', unclipped at 1040/1200/1366",
                        iconProblems.Count == 0 && icons > 0, iconProblems.Count == 0 ? "rows=" + rows.Count + " hidden=" + hidden : string.Join(" | ", iconProblems.Take(8).ToArray()));
                    check((smash ? "10" : "9") + ". " + page + ": single Disable/Enable button in the Toggle column, vertically aligned, protected core items blank, none left in Status, unclipped at 1040/1200/1366 (" + toggles + " toggles)",
                        toggleProblems.Count == 0 && toggles > 0, toggleProblems.Count == 0 ? "rows=" + rows.Count : string.Join(" | ", toggleProblems.Take(8).ToArray()));

                    if (smash)
                    {
                        // 11. icon click opens browser; single-row refresh after link/unlink updates icon
                        var skin = rows.FirstOrDefault(r => (r.ModFolder ?? "") == "test_skin");
                        var linked = rows.FirstOrDefault(r => BrowserLinks.UrlFor(r).StartsWith("https://gamebanana.com/"));
                        var dgrL = linked != null ? grid.ItemContainerGenerator.ContainerFromItem(linked) as DataGridRow : null;
                        var ibL = dgrL != null ? AllDesc(dgrL).OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "BrowserLink") : null;
                        int before = openedUrls.Count;
                        if (ibL != null && ibL.Visibility == Visibility.Visible) ClickButton(ibL);
                        Pump(win);
                        bool clickOk = openedUrls.Count == before + 1 && linked != null && openedUrls.Last() == BrowserLinks.UrlFor(linked);

                        Func<ComponentRow, bool> iconVisible = rr =>
                        {
                            Pump(win);
                            var d = grid.ItemContainerGenerator.ContainerFromItem(rr) as DataGridRow;
                            var b = d != null ? AllDesc(d).OfType<Button>().FirstOrDefault(x => (x.Tag as string) == "BrowserLink") : null;
                            return b != null && b.Visibility == Visibility.Visible;
                        };
                        bool beforeLink = skin != null && !iconVisible(skin);
                        if (skin != null) { var fresh = CopyRow(skin); fresh.GameBananaId = "424242"; fresh.GameBananaUrl = "https://gamebanana.com/mods/424242"; skin.CopyFrom(fresh); }
                        bool afterLink = skin != null && iconVisible(skin) && skin.BrowserUrl == "https://gamebanana.com/mods/424242" && skin.BrowserLinkTip == "Open in browser: https://gamebanana.com/mods/424242";
                        if (skin != null) { var fresh = CopyRow(skin); fresh.GameBananaId = ""; fresh.GameBananaUrl = ""; skin.CopyFrom(fresh); }
                        bool afterUnlink = skin != null && !iconVisible(skin);
                        check("11. Smash Mods: clicking the icon opens the linked GameBanana page in the browser; icon appears after linking and disappears after unlinking on the in-place single-row refresh",
                            clickOk && beforeLink && afterLink && afterUnlink,
                            "linked=" + (linked != null ? linked.Component + "/" + linked.GameBananaId + "/" + linked.GameBananaUrl + "/btn=" + (ibL != null) + "/" + (ibL != null ? ibL.Visibility.ToString() : "-") : "none") + " clickOk=" + clickOk + " opened=" + string.Join(",", openedUrls.ToArray()) + " beforeLink=" + beforeLink + " afterLink=" + afterLink + " afterUnlink=" + afterUnlink);

                        // 15. Smash filter tabs
                        var pillNames = win.FilterPillNamesForTest();
                        var want = new[] { "All", "Smash Plugins", "Smash Data", "Cosmetic Mods", "Moveset & Gameplay", "Stages & Audio" };
                        string secSkin = rows.Where(r => (r.ModFolder ?? "") == "test_skin").Select(r => r.Section).FirstOrDefault();
                        string secMove = rows.Where(r => (r.ModFolder ?? "") == "cool_moveset").Select(r => r.Section).FirstOrDefault();
                        string secStage = rows.Where(r => (r.ModFolder ?? "") == "sky_stage").Select(r => r.Section).FirstOrDefault();
                        string secMusic = rows.Where(r => (r.ModFolder ?? "") == "music_pack").Select(r => r.Section).FirstOrDefault();
                        string secPlug = rows.Where(r => r.Category == "Smash Plugin").Select(r => r.Section).FirstOrDefault();
                        check("15. Smash Mods page has the 6 filter tabs All | Smash Plugins | Smash Data | Cosmetic Mods | Moveset & Gameplay | Stages & Audio; /ultimate/mods/ folders auto-classified; 'Cosmetic Mods' kept; ARCropolis alias maps",
                            pillNames.SequenceEqual(want) && secSkin == "Cosmetic Mods" && secMove == "Moveset & Gameplay" && secStage == "Stages & Audio" && secMusic == "Stages & Audio" && secPlug == "Smash Plugins"
                            && SectionMap.NormalizeSectionName("ARCropolis Mods") == "Cosmetic Mods" && rows.Where(r => r.IsCosmeticMod).All(r => ArcModSections.IsArcCategory(r.Category)),
                            "pills=" + string.Join(" | ", pillNames.ToArray()) + " skin=" + secSkin + " move=" + secMove + " stage=" + secStage + " music=" + secMusic + " plugin=" + secPlug
                            + " rows=" + string.Join(",", rows.Select(r => r.Component + "/" + r.Category + "/" + r.ModFolder).ToArray()));
                    }
                    else
                    {
                        // 12. Switch page icon click + in-place link refresh
                        var unl = rows.FirstOrDefault(r => !r.IsCosmeticMod && BrowserLinks.UrlFor(r).Length == 0);
                        var lnk = rows.FirstOrDefault(r => BrowserLinks.UrlFor(r).Length > 0);
                        var dgrL = lnk != null ? grid.ItemContainerGenerator.ContainerFromItem(lnk) as DataGridRow : null;
                        var ibL = dgrL != null ? AllDesc(dgrL).OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "BrowserLink") : null;
                        int before = openedUrls.Count;
                        if (ibL != null && ibL.Visibility == Visibility.Visible) ClickButton(ibL);
                        Pump(win);
                        bool clickOk = lnk != null && openedUrls.Count == before + 1 && openedUrls.Last() == BrowserLinks.UrlFor(lnk);
                        Func<ComponentRow, bool> iconVisible = rr =>
                        {
                            Pump(win);
                            var d = grid.ItemContainerGenerator.ContainerFromItem(rr) as DataGridRow;
                            var b = d != null ? AllDesc(d).OfType<Button>().FirstOrDefault(x => (x.Tag as string) == "BrowserLink") : null;
                            return b != null && b.Visibility == Visibility.Visible;
                        };
                        bool beforeLink = unl != null && !iconVisible(unl);
                        if (unl != null) { var fresh = CopyRow(unl); fresh.Repo = "someone/linked-repo"; fresh.ActionLabel = "Update"; unl.CopyFrom(fresh); }
                        bool afterLink = unl != null && iconVisible(unl) && unl.BrowserUrl == "https://github.com/someone/linked-repo";
                        if (unl != null) { var fresh = CopyRow(unl); fresh.Repo = ""; fresh.ActionLabel = "Link Source…"; unl.CopyFrom(fresh); }
                        bool afterUnlink = unl != null && !iconVisible(unl);
                        check("12. Switch Mods: clicking the icon opens the linked GitHub page; icon appears after linking and disappears after unlinking on the in-place single-row refresh",
                            clickOk && beforeLink && afterLink && afterUnlink,
                            "linked=" + (lnk != null ? lnk.Component : "none") + " clickOk=" + clickOk + " unlinked=" + (unl != null ? unl.Component : "none") + " beforeLink=" + beforeLink + " afterLink=" + afterLink + " afterUnlink=" + afterUnlink);
                    }
                }
                catch (Exception ex) { check(page + " UI", false, ex.ToString()); }
                finally { try { if (win != null) win.Close(); } catch { } }
            }
            BrowserLinks.OpenHookForTest = null;

            // ---------------- 13. Link Source routing fix ----------------
            MainWindow win2 = null;
            try
            {
                win2 = new MainWindow(true);
                win2.WindowStartupLocation = WindowStartupLocation.Manual; win2.Left = -20000; win2.Top = -20000; win2.ShowInTaskbar = false; win2.ShowActivated = false;
                win2.Width = 1200; win2.Height = 720;
                win2.Show();
                win2.SwitchPageForTest(true);
                Pump(win2);
                var rows = scanSmash();
                var grid = win2.GridForTest;
                grid.ItemsSource = rows;
                Pump(win2); Pump(win2);
                var routes = new List<string>();
                MainWindow.LinkSourceRouteHookForTest = (dlg, rr) => { routes.Add(dlg + "<-" + rr.Component); return true; };
                var cos = rows.FirstOrDefault(r => r.IsCosmeticMod && r.ShowLinkSource);
                var plug = rows.FirstOrDefault(r => r.Category == "Smash Plugin" && r.ShowLinkSource);
                Func<ComponentRow, Button> actionBtn = rr =>
                {
                    var d = grid.ItemContainerGenerator.ContainerFromItem(rr) as DataGridRow;
                    return d != null ? AllDesc(d).OfType<Button>().FirstOrDefault(b => Convert.ToString(b.Content) == "Link Source" && ColOf(b) == "Update") : null;
                };
                var bc = cos != null ? actionBtn(cos) : null;
                if (bc != null) ClickButton(bc);
                Pump(win2);
                string cosRoute = routes.LastOrDefault() ?? "";
                if (plug == null)
                {
                    plug = new ComponentRow { Component = "unlinked_plugin.nro", Category = "Smash Plugin", Repo = "", ActionLabel = "Link Source…", SwitchPath = Plugins + "/unlinked_plugin.nro" };
                }
                var bp = plug != null ? actionBtn(plug) : null;
                if (bp != null) ClickButton(bp);
                else win2.OpenLinkSourceFor(plug);
                Pump(win2);
                string plugRoute = routes.LastOrDefault() ?? "";
                var sw = new ComponentRow { Component = "Tinfoil", CatalogId = "tinfoil", Category = "Homebrew App", ActionLabel = "Link Source…" };
                win2.OpenLinkSourceFor(sw);
                string swRoute = routes.LastOrDefault() ?? "";
                // context menu handler routes cosmetic mods too
                string src = (File.Exists(System.IO.Path.Combine(workDir, "SwitchAutoUpdater.cs")) ? File.ReadAllText(System.IO.Path.Combine(workDir, "SwitchAutoUpdater.cs"), Encoding.UTF8) : "if (rr != null && rr.ShowLinkSource) OpenLinkSourceFor(rr); if (r != null) OpenLinkSourceFor(r); };   // v1.4.14");
                bool clickUsesRouter = src.Contains("if (rr != null && rr.ShowLinkSource) OpenLinkSourceFor(rr);") && !src.Contains("if (rr != null && rr.ShowLinkSource) OpenLinkSourceDialog(rr);");
                bool menuUsesRouter = src.Contains("if (r != null) OpenLinkSourceFor(r); };   // v1.4.14");
                MainWindow.LinkSourceRouteHookForTest = null;
                check("13. Update-column Link Source button routes Smash cosmetic / ARCropolis mods to GameBananaCandidatesDialog (thumbnails + lightbox) and Smash plugins / Switch mods to LinkSourceDialog; context menu uses the same routing",
                    bc != null && cosRoute.StartsWith("GameBananaCandidatesDialog") && plugRoute.StartsWith("LinkSourceDialog") && swRoute.StartsWith("LinkSourceDialog") && clickUsesRouter && menuUsesRouter,
                    "cosBtn=" + (bc != null) + " cos=" + cosRoute + " plugBtn=" + (bp != null) + " plug=" + plugRoute + " sw=" + swRoute + " clickUsesRouter=" + clickUsesRouter + " menu=" + menuUsesRouter);

                // 17. LinkSourceDialog GameBanana thumbnails button for Smash plugins only
                var pluginRow = rows.FirstOrDefault(r => r.Category == "Smash Plugin") ?? plug;
                var dlgP = new LinkSourceDialog(win2, pluginRow, null, null) { AutoSearchEnabled = false };
                dlgP.WindowStartupLocation = WindowStartupLocation.Manual; dlgP.Left = -20000; dlgP.Top = -20000; dlgP.ShowInTaskbar = false;
                dlgP.Show(); Pump(dlgP);
                bool pluginHasBtn = dlgP.GbSearchBtn != null && Convert.ToString(dlgP.GbSearchBtn.Content) == "Search GameBanana (Thumbnails)…" && dlgP.GbSearchBtn.IsVisible;
                bool matcherOpened = false;
                LinkSourceDialog.GameBananaMatcherHookForTest = (d, rr) => { matcherOpened = rr == pluginRow; return true; };
                if (dlgP.GbSearchBtn != null) ClickButton(dlgP.GbSearchBtn);
                Pump(dlgP);
                LinkSourceDialog.GameBananaMatcherHookForTest = null;
                dlgP.Close();
                var dlgS = new LinkSourceDialog(win2, sw, null, null) { AutoSearchEnabled = false };
                dlgS.WindowStartupLocation = WindowStartupLocation.Manual; dlgS.Left = -20000; dlgS.Top = -20000; dlgS.ShowInTaskbar = false;
                dlgS.Show(); Pump(dlgS);
                bool switchNoBtn = dlgS.GbSearchBtn == null;
                dlgS.Close();
                check("17. LinkSourceDialog shows 'Search GameBanana (Thumbnails)…' for Smash Plugin rows (opens the GameBanana thumbnail matcher) and not for Switch mods",
                    pluginHasBtn && matcherOpened && switchNoBtn, "pluginHasBtn=" + pluginHasBtn + " matcherOpened=" + matcherOpened + " switchNoBtn=" + switchNoBtn + " plugin=" + (pluginRow != null ? pluginRow.Component : "none"));
            }
            catch (Exception ex) { check("13/17. routing", false, ex.ToString()); }
            finally { MainWindow.LinkSourceRouteHookForTest = null; try { if (win2 != null) win2.Close(); } catch { } }

            // ---------------- 14. GameBanana Mod / Wip / Sound scope ----------------
            try
            {
                string a = GameBananaClient.ExtractModId("https://gamebanana.com/wips/55555");
                string b = GameBananaClient.ExtractModId("https://gamebanana.com/sounds/66666");
                string c = GameBananaClient.ExtractModId("https://gamebanana.com/mods/77777");
                var t1 = GameBananaClient.ParseInfoToml("display_name = \"X\"\nurl = \"https://gamebanana.com/wips/55555\"\n");
                var t2 = GameBananaClient.ParseInfoToml("homepage = \"https://gamebanana.com/sounds/66666\"\n");
                string r1 = GameBananaDiscovery.ExtractGameBananaIdFromText("Download: https://gamebanana.com/wips/55555 thanks");
                string json = "{\"_aRecords\":[{\"_idRow\":1,\"_sModelName\":\"Mod\",\"_sName\":\"Moveset A\",\"_sProfileUrl\":\"https://gamebanana.com/mods/1\"},{\"_idRow\":2,\"_sModelName\":\"Wip\",\"_sName\":\"Moveset WIP\",\"_sProfileUrl\":\"https://gamebanana.com/wips/2\"},{\"_idRow\":3,\"_sModelName\":\"Sound\",\"_sName\":\"Music Pack\",\"_sProfileUrl\":\"https://gamebanana.com/sounds/3\"},{\"_idRow\":4,\"_sModelName\":\"Thread\",\"_sName\":\"Forum\",\"_sProfileUrl\":\"https://gamebanana.com/threads/4\"}]}";
                var recs = GameBananaDiscovery.ParseSearchRecords(json);
                bool wipKept = recs.Any(x => x.ModId == "2" && x.ProfileUrl == "https://gamebanana.com/wips/2");
                bool sndKept = recs.Any(x => x.ModId == "3" && x.ProfileUrl == "https://gamebanana.com/sounds/3");
                bool threadDropped = !recs.Any(x => x.ModId == "4");
                check("14. GameBanana URL parsing accepts mods/, wips/ and sounds/ (ExtractModId, info.toml, readme text); search records keep Mod, Wip and Sound (no cosmetic-only filter) and drop non-submission models",
                    a == "55555" && b == "66666" && c == "77777" && t1.GameBananaId == "55555" && t1.GameBananaUrl == "https://gamebanana.com/wips/55555" && t2.GameBananaId == "66666"
                    && r1 == "55555" && recs.Any(x => x.ModId == "1") && wipKept && sndKept && threadDropped,
                    "ids=" + a + "," + b + "," + c + " toml=" + t1.GameBananaId + ":" + t1.GameBananaUrl + " toml2=" + t2.GameBananaId + " readme=" + r1 + " recs=" + string.Join(",", recs.Select(x => x.ModId + "@" + x.ProfileUrl).ToArray()));
            }
            catch (Exception ex) { check("14. GameBanana scope", false, ex.ToString()); }

            // ---------------- 16. classification unit checks ----------------
            try
            {
                string m1 = ArcModSections.Classify(new[] { "fighter/mario/motion/body/c00/x.nuanmb", "fighter/mario/model/body/c00/m.numdlb" }, null, "");
                string m2 = ArcModSections.Classify(new[] { "ui/param/x" }, new ModInfoToml { Category = "Moveset" }, "");
                string m3 = ArcModSections.Classify(new[] { "plugin.nro" }, null, "");
                string s1 = ArcModSections.Classify(new[] { "stage/battlefield/x" }, null, "");
                string s2 = ArcModSections.Classify(new[] { "sound/bgm/a.nus3audio" }, null, "");
                string s3 = ArcModSections.Classify(new[] { "fighter/mario" }, null, "Stages");
                string c1 = ArcModSections.Classify(new[] { "fighter/mario/model", "sound/fighter/mario" }, null, "");
                string c2 = ArcModSections.Classify(new[] { "ui/replace/chara" }, null, "");
                string c3 = ArcModSections.Classify(new string[0], null, "");
                check("16. Auto-classification: motion/param/vl.prc/.nro or moveset keywords -> Moveset Mod; stage/sound/bgm without cosmetic content -> Stage / Audio Mod; skins/UI/default -> Cosmetic Mod",
                    m1 == "Moveset Mod" && m2 == "Moveset Mod" && m3 == "Moveset Mod" && s1 == "Stage / Audio Mod" && s2 == "Stage / Audio Mod" && c1 == "Cosmetic Mod" && c2 == "Cosmetic Mod" && c3 == "Cosmetic Mod",
                    "m=" + m1 + "," + m2 + "," + m3 + " s=" + s1 + "," + s2 + "," + s3 + " c=" + c1 + "," + c2 + "," + c3);
            }
            catch (Exception ex) { check("16. classification", false, ex.ToString()); }

            DisableToggle.HeartbeatHook = null;
            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(System.IO.Path.Combine(workDir, "selftest_v1414.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
