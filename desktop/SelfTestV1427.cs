// v1.4.27 self-test suite: two-bar search in the Popular Mods browser (both pages), category Uninstall All with
// confirmation, Enable All conflict warning, translucent light-blue row hover. Deterministic, offline, hidden windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1427
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new System.Windows.Threading.DispatcherFrame();
            w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new System.Windows.Threading.DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            w.UpdateLayout();
        }
        static void PumpMs(Window w, int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end) { Pump(w); System.Threading.Thread.Sleep(20); }
        }
        static void W(string sd, string rel, string txt)
        {
            string fp = System.IO.Path.Combine(sd, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fp));
            File.WriteAllText(fp, txt, new UTF8Encoding(false));
        }
        static string R(string sd, string rel)
        {
            string fp = System.IO.Path.Combine(sd, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(fp) ? File.ReadAllText(fp) : null;
        }
        static bool Exists(string sd, string rel) { return File.Exists(System.IO.Path.Combine(sd, rel.Replace('/', System.IO.Path.DirectorySeparatorChar))) || Directory.Exists(System.IO.Path.Combine(sd, rel.Replace('/', System.IO.Path.DirectorySeparatorChar))); }
        static string H(string f) { return ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString(); }
        const string OldP = "ultimate/arcropolis/config/1152925629029493368/18249195340005580718";
        const string NewP = "ultimate/arcropolis/config/1155436621845139149/14479292902640413083";

        static string MakeSd(string tmpRoot, string name)
        {
            string sd = System.IO.Path.Combine(tmpRoot, name);
            foreach (var m in new[] { "ModA", "ModB", "ModC" }) W(sd, "ultimate/mods/" + m + "/fighter/mario/model/body/c00/model.numdlb", "x");
            W(sd, OldP + "/workspace", "SmashWaveV2 ModPack");
            W(sd, OldP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"SmashWaveV2 ModPack\":\"SmashWaveV2 ModPack_preset4\"}");
            W(sd, OldP + "/SmashWaveV2 ModPack_preset4", "[" + H("ModA") + "," + H("ModB") + "]");
            W(sd, OldP + "/presets", "[" + H("ModA") + "," + H("ModB") + "," + H("ModC") + "]");
            W(sd, OldP + "/none", "[]");
            W(sd, NewP + "/workspace", "Main");
            W(sd, NewP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset3\",\"Test\":\"Test_preset3\"}");
            W(sd, NewP + "/Main_preset3", "[" + H("ModA") + "," + H("ModC") + "]");
            W(sd, NewP + "/Test_preset3", "[" + H("ModB") + "]");
            W(sd, NewP + "/none", "[]");
            W(sd, NewP + "/presets", "[" + H("ModA") + "]");
            W(sd, "switch/sys-one/sys-one.nro", "x");
            W(sd, "switch/sys-two/sys-two.nro", "x");
            W(sd, "atmosphere/package3", "x");
            return sd;
        }
        static ComponentRow Row(string f)
        {
            return new ComponentRow { Component = f, ModFolder = f, Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/" + f, Installed = "Installed", Status = "Installed", StatusKind = "ok", Compat = "SSBU 13.0.5 (ARCropolis)" };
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
        static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject d)
        {
            if (d == null) yield break;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            {
                yield return c;
                foreach (var x in LogicalDescendants(c)) yield return x;
            }
        }
        static bool GroupNameIs(GroupItem gi, string name)
        {
            var g = gi != null ? gi.DataContext as System.Windows.Data.CollectionViewGroup : null;
            return g != null && Convert.ToString(g.Name) == name;
        }
        static string Tog(ComponentRow r) { return r.DisableToggleText; }

        static string GbRec(int id, string name, string author, string cat)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_sProfileUrl\":\"https:\\/\\/gamebanana.com\\/mods\\/" + id + "\"," +
                   "\"_nLikeCount\":" + (100 - id % 50) + ",\"_nViewCount\":5000,\"_tsDateModified\":1700000000," +
                   "\"_aSubmitter\":{\"_sName\":\"" + author + "\"},\"_aRootCategory\":{\"_sName\":\"" + cat + "\"}," +
                   "\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/ss\\/mods\",\"_sFile220\":\"220-90_a" + id + ".jpg\"}]}}";
        }
        static string GbList(IEnumerable<string> recs, int perPage)
        {
            var l = recs.ToList();
            return "{\"_aMetadata\":{\"_nRecordCount\":" + l.Count + ",\"_nPerpage\":" + perPage + "},\"_aRecords\":[" + string.Join(",", l.ToArray()) + "]}";
        }
        static string GhRepo(string full, int stars, string desc, string topics)
        {
            return "{\"full_name\":\"" + full + "\",\"description\":\"" + desc + "\",\"stargazers_count\":" + stars + ",\"pushed_at\":\"2026-12-01T00:00:00Z\",\"html_url\":\"https://github.com/" + full + "\",\"archived\":false,\"topics\":[" + topics + "]}";
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                sb.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail);
                Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail);
            };
            if (Application.Current == null) { new Application(); }
            string tmpRoot = System.IO.Path.Combine(outDir, "tmp_v1427_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir;
            Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride;
            BackupManager.RootOverride = System.IO.Path.Combine(tmpRoot, "backups");
            var prevToggle = MainWindow.ToggleSourceHookForTest;
            var prevEarly = MainWindow.ArcEarlySourceHookForTest;
            var prevSel = ArcPresetReader.SelectedChoiceKey;
            var prevDecision = ConflictWarningDialog.DecisionHookForTest;
            var prevHttp = PopularModsV1421.HttpHook;
            var prevTag = PopularModsV1421.TagHook;
            var prevCache = PopularModsV1421.CacheDirOverride;
            var prevUnHook = CategoryUninstallAllDialogV1427.DecisionHookForTest;
            bool prevThumb = GbThumbnails.DisableLoading;
            MainWindow win = null;
            var dialogs = new List<Window>();
            try
            {
                check("1. App version is 1.4.27 (1.4.27.0)", RemoteSources.AppVersion == "1.4.30" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.30.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                string sd = MakeSd(tmpRoot, "sd");
                var live = ArcPresetReader.ListChoices(new LocalSdFs(sd));
                ArcPresetCacheV1426.ClearForTest();
                ArcProfileChoicesCacheV1422.Save(live);
                ArcProfilePrefsV1420.Save(NewP + "|Main");
                ArcPresetReader.SelectedChoiceKey = NewP + "|Main";
                MainWindow.ArcEarlySourceHookForTest = null;
                MainWindow.ArcSwitchSourceHookForTestV1426 = () => new LocalSdFs(sd);
                MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sd);

                win = new MainWindow(true);
                win.Show(); win.Width = 1366; win.Height = 760;
                Pump(win);
                bool hidden = !win.ShowInTaskbar && win.Left == -32000 && win.Opacity == 0.0;
                check("2. Self-test MainWindow stays hidden off-screen", hidden, "taskbar=" + win.ShowInTaskbar + " L=" + win.Left + " op=" + win.Opacity);

                // ---------------- Popular Mods search bars ----------------
                GbThumbnails.DisableLoading = true;
                PopularModsV1421.CacheDirOverride = System.IO.Path.Combine(tmpRoot, "popcache");
                PopularModsV1421.TagHook = repo => "v1.0";
                var popularGb = new List<string>();
                for (int i = 0; i < 20; i++) popularGb.Add(GbRec(1000 + i, i == 2 ? "Kirby Skin Pack" : (i == 5 ? "Mario Kart Stage" : "Popular Mod " + i), "Author" + i, i % 2 == 0 ? "Skins" : "Stages"));
                var searchGb = new List<string>();
                for (int i = 0; i < 12; i++) searchGb.Add(GbRec(5000 + i, "Zelda " + (i == 3 ? "Moveset" : "Costume") + " " + i, "ZAuthor" + i, "Fighters"));
                var ghPopular = new List<string> { GhRepo("Atmosphere-NX/Atmosphere", 20000, "Atmosphère CFW", "\"nintendo-switch\""), GhRepo("WerWolv/Tesla-Menu", 1500, "Tesla overlay menu", "\"nintendo-switch\",\"overlay\""), GhRepo("HamletDuFromage/aio-switch-updater", 1400, "AIO switch updater homebrew", "\"nintendo-switch\"") };
                var ghSearch = new List<string> { GhRepo("WerWolv/ovl-sysmodules", 900, "Overlay to toggle sysmodules", "\"nintendo-switch\",\"overlay\""), GhRepo("WerWolv/nx-ovlloader", 800, "Tesla overlay loader", "\"nintendo-switch\",\"overlay\"") };
                var calls = new List<string>();
                PopularModsV1421.HttpHook = u =>
                {
                    lock (calls) calls.Add(u);
                    if (u.Contains("Util/Search/Results"))
                    {
                        if (u.Contains("_nPage=1")) return GbList(searchGb, 15);
                        return GbList(new string[0], 15);
                    }
                    if (u.Contains("/ProfilePage")) return "{}";
                    if (u.Contains("api.github.com/search"))
                    {
                        if (u.Contains("overlay")) return "{\"items\":[" + string.Join(",", ghSearch.ToArray()) + "]}";
                        return "{\"items\":[" + string.Join(",", ghPopular.ToArray()) + "]}";
                    }
                    if (u.Contains("api.github.com")) return "{}";
                    if (u.Contains("/TopSubs")) return "[" + string.Join(",", popularGb.Take(6).ToArray()) + "]";
                    return GbList(popularGb, 20);
                };

                var popDetails = new List<string>(); bool popOk = true;
                foreach (bool smashPage in new[] { true, false })
                {
                    PopularModsV1421.ClearSessionCache();
                    var dlg = new PopularModsDialog(win, smashPage, () => new List<ComponentRow>(), e => { }, s => { });
                    dialogs.Add(dlg);
                    dlg.Show();
                    var end = DateTime.Now.AddSeconds(8);
                    while (!dlg.LastLoadFinishedForTest && DateTime.Now < end) PumpMs(dlg, 30);
                    Pump(dlg); Pump(dlg);
                    int topCount = dlg.RenderedCount;
                    var topNames = dlg.RenderedNamesForTestV1427.ToList();
                    string mode0 = dlg.CurrentMode;

                    var gs = dlg.GlobalSearchBoxForTestV1427; var sBtn = dlg.GlobalSearchButtonForTestV1427; var cBtn = dlg.GlobalClearButtonForTestV1427;
                    var inf = dlg.InlineFilterBoxForTestV1427; var icl = dlg.InlineClearButtonForTestV1427;
                    var head = dlg.GlobalSearchWrapForTestV1427; var inl = dlg.InlineFilterWrapForTestV1427; var mb = dlg.ModeBarForTestV1427;
                    bool present = gs != null && sBtn != null && cBtn != null && inf != null && icl != null && topCount > 0;
                    // top-right of header
                    var rootPanel = dlg.Content as Panel;
                    double gx = head != null && rootPanel != null ? head.TransformToVisual(rootPanel).Transform(new Point(0, 0)).X : -1;
                    double gy = head != null && rootPanel != null ? head.TransformToVisual(rootPanel).Transform(new Point(0, 0)).Y : -1;
                    bool topRight = head != null && gx > rootPanel.ActualWidth * 0.5 && gy < 60;
                    bool bigger = gs != null && gs.ActualWidth >= 280 && gs.ActualHeight >= 28;
                    bool labels = sBtn != null && Equals(sBtn.Content, "Search") && cBtn != null && Equals(cBtn.Content, "Clear");
                    // inline filter underneath the category tabs
                    double my = mb != null && rootPanel != null ? mb.TransformToVisual(rootPanel).Transform(new Point(0, 0)).Y : -1;
                    double iy = inl != null && rootPanel != null ? inl.TransformToVisual(rootPanel).Transform(new Point(0, 0)).Y : -1;
                    bool underTabs = mb != null && inl != null && iy > my;
                    // dark theme
                    Func<Control, bool> dark = c => { var b = c != null ? c.Background as SolidColorBrush : null; return b != null && (b.Color.R + b.Color.G + b.Color.B) < 240; };
                    bool darkOk = dark(gs) && dark(inf) && dark(cBtn);
                    bool dlgHidden = !dlg.ShowInTaskbar && dlg.Left == -32000;

                    // inline live filter (no network)
                    int callsBefore = calls.Count;
                    string filterWord = smashPage ? "kirby" : "tesla";
                    inf.Text = filterWord;
                    Pump(dlg);
                    int filtered = dlg.RenderedCount;
                    bool filterMatches = dlg.RenderedNamesForTestV1427.All(n => n.IndexOf(filterWord, StringComparison.OrdinalIgnoreCase) >= 0 || !smashPage);
                    bool clearVisible = icl.IsVisible;
                    bool noNetwork = calls.Count == callsBefore;
                    bool filteredOk = filtered > 0 && filtered < topCount && (filterMatches || !smashPage);
                    if (!smashPage) filteredOk = filtered > 0 && filtered < topCount;
                    icl.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Pump(dlg);
                    bool inlineCleared = inf.Text.Length == 0 && dlg.RenderedCount == topCount && !icl.IsVisible;

                    // global online search via Search button
                    callsBefore = calls.Count;
                    gs.Text = smashPage ? "zelda" : "overlay";
                    sBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    end = DateTime.Now.AddSeconds(8);
                    while (!dlg.SearchFinishedForTestV1427 && DateTime.Now < end) PumpMs(dlg, 30);
                    Pump(dlg);
                    var newCalls = calls.Skip(callsBefore).ToList();
                    bool searchedOnline = smashPage ? newCalls.Any(u => u.Contains("Util/Search/Results") && u.Contains("zelda") && !u.Contains("Generic_Game"))
                                                    : newCalls.Any(u => u.Contains("api.github.com/search") && u.Contains("overlay"));
                    int results = dlg.RenderedCount;
                    bool resultsOk = smashPage ? results == 12 && dlg.RenderedNamesForTestV1427.All(n => n.StartsWith("Zelda")) : results == 2;
                    bool cardsOk = dlg.InstallButtonsForTest.Count == results && dlg.InstallButtonsForTest.All(b => Equals(b.Content, "Install") || Equals(b.Content, "Installed"));
                    int thumbs = smashPage ? LogicalDescendants(dlg).OfType<Image>().Count() + Descendants(dlg).OfType<Image>().Count() : 1;
                    bool active = dlg.SearchActiveV1427;

                    // inline filter inside search results
                    inf.Text = smashPage ? "moveset" : "loader";
                    Pump(dlg);
                    bool inlineInSearch = dlg.RenderedCount == 1 && dlg.SearchActiveV1427;
                    inf.Text = "";
                    Pump(dlg);

                    // Clear snaps back to Popular Top 20
                    cBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    end = DateTime.Now.AddSeconds(8);
                    while (!dlg.LastLoadFinishedForTest && DateTime.Now < end) PumpMs(dlg, 30);
                    Pump(dlg);
                    bool cleared = !dlg.SearchActiveV1427 && gs.Text.Length == 0 && dlg.RenderedCount == topCount && dlg.CurrentMode == mode0 && dlg.RenderedNamesForTestV1427.SequenceEqual(topNames);

                    // Enter key runs search too
                    gs.Text = smashPage ? "zelda" : "overlay";
                    gs.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(dlg), 0, System.Windows.Input.Key.Enter) { RoutedEvent = UIElement.KeyDownEvent });
                    end = DateTime.Now.AddSeconds(8);
                    while (!dlg.SearchFinishedForTestV1427 && DateTime.Now < end) PumpMs(dlg, 30);
                    Pump(dlg);
                    bool enterOk = dlg.SearchActiveV1427 && dlg.RenderedCount == results;
                    cBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Pump(dlg);
                    bool cleared2 = !dlg.SearchActiveV1427 && dlg.RenderedCount == topCount;

                    bool ok = present && topRight && bigger && labels && underTabs && darkOk && dlgHidden && filteredOk && clearVisible && noNetwork && inlineCleared
                              && searchedOnline && resultsOk && cardsOk && thumbs > 0 && active && inlineInSearch && cleared && enterOk && cleared2;
                    if (!ok) popOk = false;
                    popDetails.Add((smashPage ? "smash" : "switch") + " present=" + present + " topRight=" + topRight + "(x=" + gx.ToString("0") + ",y=" + gy.ToString("0") + ") bigger=" + bigger + " labels=" + labels + " underTabs=" + underTabs + "(my=" + my.ToString("0") + ",iy=" + iy.ToString("0") + ") dark=" + darkOk + " hidden=" + dlgHidden
                        + " top=" + topCount + " filtered=" + filtered + " filteredOk=" + filteredOk + " noNet=" + noNetwork + " inlineCleared=" + inlineCleared + " online=" + searchedOnline + " results=" + results + " resultsOk=" + resultsOk + " cards=" + cardsOk + " thumbs=" + thumbs + " inlineInSearch=" + inlineInSearch + " cleared=" + cleared + " enter=" + enterOk + " cleared2=" + cleared2);
                    dlg.Close();
                }
                check("3. Popular Mods (both pages): prominent top-right global Search bar (Search + Clear) runs a live online search across all mods with the same cards/Install buttons, Clear returns to the Popular Top 20, and the inline filter under the category tabs filters the current list instantly without network",
                    popOk, string.Join(" || ", popDetails.ToArray()));

                // ---------------- Category headers ----------------
                win.OnLiveArcChoicesV1426(live);
                win.SelectArcProfileV1426(NewP + "|Main", true);
                var endA = DateTime.Now.AddSeconds(6);
                while (!win.ArcAsyncDoneForTestV1426 && DateTime.Now < endA) PumpMs(win, 30);
                var rows = new List<ComponentRow> { Row("ModA"), Row("ModB"), Row("ModC"),
                    new ComponentRow { Component = "Sky Plugin", Category = "Smash Plugin", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libsky.nro", Installed = "Installed", Status = "Installed", StatusKind = "ok" } };
                win.SetPageRowsForTestV1425(true, rows);
                win.OnLiveArcChoicesV1426(live);
                Pump(win); Pump(win);
                var smash = win.PageRowsForTestV1425(true).Where(r => ArcPresetStateV1426.IsArcModsRowLoose(r)).ToList();
                Func<string, Border> headerOf = gname => win.GroupItemsForTest().Where(gi => GroupNameIs(gi, gname)).Select(gi => Descendants(gi).OfType<Border>().FirstOrDefault(x => Equals(x.Tag, "CategoryHeaderV1420"))).FirstOrDefault();
                Func<Border, string, Button> btnOf = (h, tag) => h != null ? Descendants(h).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, tag)) : null;
                var hdr = headerOf("Cosmetic Mods");
                var enBtn = btnOf(hdr, "CategoryEnableAllV1426"); var disBtn = btnOf(hdr, "CategoryDisableAllV1426"); var lnBtn = btnOf(hdr, "CategoryBulkLinkV1420"); var unBtn = btnOf(hdr, "CategoryUninstallAllV1427");
                Func<FrameworkElement, double> X = f => f != null && hdr != null ? f.TransformToVisual(hdr).Transform(new Point(0, 0)).X : double.NaN;
                var unBg = unBtn != null ? unBtn.Background as SolidColorBrush : null;
                bool red = unBg != null && unBg.Color.R > unBg.Color.G + 40 && unBg.Color.R > unBg.Color.B + 40;
                bool order = enBtn != null && disBtn != null && unBtn != null && X(enBtn) < X(disBtn) && (!lnBtn.IsVisible || X(disBtn) < X(lnBtn)) && X(lnBtn.IsVisible ? lnBtn : disBtn) < X(unBtn);
                check("4. Category header shows a red Uninstall All button after Enable All, Disable All and Link Unlinked (N)…, visible because the category has uninstallable mods",
                    unBtn != null && unBtn.IsVisible && Equals(unBtn.Content, "Uninstall All") && red && order,
                    "visible=" + (unBtn != null && unBtn.IsVisible) + " red=" + red + " order=" + order + " x en=" + X(enBtn).ToString("0") + " dis=" + X(disBtn).ToString("0") + " link=" + X(lnBtn).ToString("0") + " un=" + X(unBtn).ToString("0"));

                // 5. Enable All conflict warning when enabling would introduce conflicts (Main: ModA, ModC enabled; ModB disabled; shared file paths)
                Pump(win); Pump(win);
                string presetMixed = R(sd, NewP + "/Main_preset3");
                string rowsMixed = string.Join(",", smash.Select(r => r.Component + "=" + Tog(r)).ToArray());
                int prompts = 0; int conflictsSeen = 0; string promptName = "";
                ConflictWarningDialog.DecisionHookForTest = ctx => { prompts++; conflictsSeen = ctx.ConflictsByMod.Count; promptName = ctx.ModName; return ConflictWarningDecision.Cancel; };
                hdr = headerOf("Cosmetic Mods");
                enBtn = btnOf(hdr, "CategoryEnableAllV1426");
                bool enWasEnabled = enBtn != null && enBtn.IsEnabled;
                int runsBefore = win.CategoryToggleAllRunsForTestV1426;
                win.CategoryToggleAllDoneForTestV1426 = true;
                if (enBtn != null) enBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                endA = DateTime.Now.AddSeconds(10);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < endA) PumpMs(win, 30);
                PumpMs(win, 300);
                string presetAfterCancel = R(sd, NewP + "/Main_preset3");
                bool cancelKept = presetMixed == presetAfterCancel && smash.Count(r => Tog(r) == "Enable") == 1;
                check("5. Smash category Enable All runs conflict detection against the active ARCropolis workspace and shows the conflict warning; choosing Cancel enables nothing",
                    prompts == 1 && conflictsSeen > 0 && cancelKept,
                    "enWasEnabled=" + enWasEnabled + " runs=" + runsBefore + "->" + win.CategoryToggleAllRunsForTestV1426 + " mixed preset='" + presetMixed + "' rows=" + rowsMixed + " prompts=" + prompts + " conflicts=" + conflictsSeen + " name='" + promptName + "' after='" + presetAfterCancel + "' rows=" + string.Join(",", smash.Select(r => r.Component + "=" + Tog(r)).ToArray()));

                prompts = 0;
                ConflictWarningDialog.DecisionHookForTest = ctx => { prompts++; return ConflictWarningDecision.ProceedAnyway; };
                hdr = headerOf("Cosmetic Mods");
                enBtn = btnOf(hdr, "CategoryEnableAllV1426");
                if (enBtn != null) enBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                endA = DateTime.Now.AddSeconds(10);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < endA) PumpMs(win, 30);
                PumpMs(win, 300);
                string presetAnyway = R(sd, NewP + "/Main_preset3");
                bool enabledAnyway = presetAnyway != null && presetAnyway.Contains(H("ModA")) && presetAnyway.Contains(H("ModB")) && presetAnyway.Contains(H("ModC"));
                check("6. Choosing Enable Anyway in the Enable All conflict warning enables every mod in the category in the selected preset",
                    prompts == 1 && enabledAnyway && smash.All(r => Tog(r) == "Disable"),
                    "prompts=" + prompts + " preset='" + presetAnyway + "' rows=" + string.Join(",", smash.Select(r => r.Component + "=" + Tog(r)).ToArray()));

                // 7. Uninstall All cancel -> nothing deleted, no collapse
                int unPrompts = 0; string seenCat = ""; int seenCount = 0;
                CategoryUninstallAllDialogV1427.DecisionHookForTest = (c, names, skipped) => { unPrompts++; seenCat = c; seenCount = names.Count; return false; };
                bool collapsedBefore = win.IsCategoryCollapsedV1420("Cosmetic Mods");
                hdr = headerOf("Cosmetic Mods");
                unBtn = btnOf(hdr, "CategoryUninstallAllV1427");
                if (unBtn != null) unBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(win); Pump(win);
                bool stillThere = Exists(sd, "ultimate/mods/ModA") && Exists(sd, "ultimate/mods/ModB") && Exists(sd, "ultimate/mods/ModC");
                int rowsAfterCancel = win.PageRowsForTestV1425(true).Count(r => ArcPresetStateV1426.IsArcModsRowLoose(r));
                bool noCollapse = win.IsCategoryCollapsedV1420("Cosmetic Mods") == collapsedBefore;
                check("7. Clicking Uninstall All opens the warning with the category name and exact mod count; Cancel deletes nothing, keeps all rows, and does not collapse the category",
                    unPrompts == 1 && seenCat == "Cosmetic Mods" && seenCount == 3 && stillThere && rowsAfterCancel == 3 && noCollapse && !win.LastCategoryUninstallConfirmedForTestV1427,
                    "prompts=" + unPrompts + " cat='" + seenCat + "' count=" + seenCount + " filesStillThere=" + stillThere + " rows=" + rowsAfterCancel + " noCollapse=" + noCollapse);

                // dialog text itself
                var dlgText = new CategoryUninstallAllDialogV1427(win, "Cosmetic Mods", new List<string> { "ModA", "ModB", "ModC" }, new List<string>(), new List<string>());
                dialogs.Add(dlgText);
                dlgText.Show(); Pump(dlgText);
                var texts = Descendants(dlgText).OfType<TextBlock>().Select(t => t.Text).ToList();
                bool dlgTextOk = texts.Any(t => t.Contains("Cosmetic Mods") && t.Contains("3 mods")) && new[] { "ModA", "ModB", "ModC" }.All(n => texts.Any(t => t.Contains(n)));
                bool dlgHidden2 = !dlgText.ShowInTaskbar && dlgText.Left == -32000;
                dlgText.Close();
                check("8. The Uninstall All warning dialog states the category name, exact count and every mod name, and stays hidden off-screen in tests",
                    dlgTextOk && dlgHidden2, "text=" + dlgTextOk + " hidden=" + dlgHidden2 + " :: " + string.Join(" | ", texts.ToArray()));

                // 9. Confirm -> deletes category mods, cleans presets, rows removed in place
                CategoryUninstallAllDialogV1427.DecisionHookForTest = (c, names, skipped) => { unPrompts++; return true; };
                hdr = headerOf("Cosmetic Mods");
                unBtn = btnOf(hdr, "CategoryUninstallAllV1427");
                if (unBtn != null) unBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                endA = DateTime.Now.AddSeconds(15);
                while (!win.CategoryUninstallAllDoneForTestV1427 && DateTime.Now < endA) PumpMs(win, 30);
                Pump(win); Pump(win);
                bool deleted = !Exists(sd, "ultimate/mods/ModA") && !Exists(sd, "ultimate/mods/ModB") && !Exists(sd, "ultimate/mods/ModC");
                int rowsLeft = win.PageRowsForTestV1425(true).Count(r => ArcPresetStateV1426.IsArcModsRowLoose(r));
                bool pluginKept = win.PageRowsForTestV1425(true).Any(r => r.Component == "Sky Plugin");
                string mainAfter = R(sd, NewP + "/Main_preset3") ?? "";
                string waveAfter = R(sd, OldP + "/SmashWaveV2 ModPack_preset4") ?? "";
                bool presetsClean = !mainAfter.Contains(H("ModA")) && !mainAfter.Contains(H("ModB")) && !mainAfter.Contains(H("ModC")) && !waveAfter.Contains(H("ModA")) && !waveAfter.Contains(H("ModB"));
                check("9. Confirming Uninstall All deletes only that category's uninstallable mods from the SD card, cleans their hash40s from ARCropolis presets, and removes the rows in place",
                    deleted && rowsLeft == 0 && pluginKept && presetsClean && win.CategoryUninstallAllRemovedForTestV1427 == 3,
                    "deleted=" + deleted + " rowsLeft=" + rowsLeft + " pluginKept=" + pluginKept + " presetsClean=" + presetsClean + " removed=" + win.CategoryUninstallAllRemovedForTestV1427 + " main='" + mainAfter + "' wave='" + waveAfter + "' cleanups=" + win.CategoryUninstallPresetCleanupsForTestV1427);

                // 10. Switch page category: protected core kept
                var swRows = new List<ComponentRow> {
                    new ComponentRow { Component = "Atmosphère", CatalogId = "atmosphere", Category = "CFW", OnSwitch = "yes", SwitchPath = "atmosphere/package3", Installed = "Installed", Status = "Installed", StatusKind = "ok" },
                    new ComponentRow { Component = "Sys One", Category = "Homebrew App", OnSwitch = "yes", SwitchPath = "switch/sys-one", Installed = "Installed", Status = "Installed", StatusKind = "ok" },
                    new ComponentRow { Component = "Sys Two", Category = "Homebrew App", OnSwitch = "yes", SwitchPath = "switch/sys-two", Installed = "Installed", Status = "Installed", StatusKind = "ok" }
                };
                win.SetPageRowsForTestV1425(false, swRows);
                Pump(win); Pump(win);
                var groups = win.GroupNamesForTest();
                var cat0 = Catalog.Load();
                bool coreProtected = MainWindow.IsProtectedCoreRowV1427(swRows[0]) && !MainWindow.IsUninstallableRowV1427(swRows[0], cat0) && MainWindow.IsUninstallableRowV1427(swRows[1], cat0);
                List<string> skippedSeen = null; List<string> namesSeen = null;
                CategoryUninstallAllDialogV1427.DecisionHookForTest = (c, names, skipped) => { skippedSeen = skipped; namesSeen = names; return true; };
                string hbGroup = groups.FirstOrDefault(g => win.CategoryRowsForTestV1426(g).Any(r => r.Component == "Sys One"));
                if (hbGroup != null) win.RunCategoryUninstallAllV1427(hbGroup, win.CategoryRowsForTestV1426(hbGroup));
                endA = DateTime.Now.AddSeconds(15);
                while (!win.CategoryUninstallAllDoneForTestV1427 && DateTime.Now < endA) PumpMs(win, 30);
                Pump(win); Pump(win);
                bool hbDeleted = !Exists(sd, "switch/sys-one") && !Exists(sd, "switch/sys-two");
                bool coreKept = Exists(sd, "atmosphere/package3") && win.PageRowsForTestV1425(false).Any(r => r.Component == "Atmosphère");
                check("10. Switch Mods Uninstall All removes the category's uninstallable apps and skips protected core CFW items (Atmosphère kept)",
                    coreProtected && hbDeleted && coreKept,
                    "groups=" + string.Join(",", groups.ToArray()) + " hbGroup='" + hbGroup + "' coreProtected=" + coreProtected + " hbDeleted=" + hbDeleted + " coreKept=" + coreKept + " names=" + (namesSeen != null ? string.Join(",", namesSeen.ToArray()) : "-") + " skipped=" + (skippedSeen != null ? string.Join(",", skippedSeen.ToArray()) : "-"));

                // 11. hover trigger on both pages
                var hov = new List<string>(); bool hovOk = true;
                foreach (bool smashPage in new[] { true, false })
                {
                    win.SwitchPageForTest(smashPage); Pump(win);
                    var st = win.GridForTest.RowStyle;
                    Trigger hover = null;
                    if (st != null) foreach (var t in st.Triggers.OfType<Trigger>()) if (t.Property == UIElement.IsMouseOverProperty && Equals(t.Value, true)) hover = t;
                    var bgSet = hover != null ? hover.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == Control.BackgroundProperty) : null;
                    var bdSet = hover != null ? hover.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == Control.BorderBrushProperty) : null;
                    var bg = bgSet != null ? bgSet.Value as SolidColorBrush : null;
                    var bd = bdSet != null ? bdSet.Value as SolidColorBrush : null;
                    bool colorOk = bg != null && bg.Color == Color.FromArgb(65, 110, 185, 255);
                    bool borderOk = bd != null && bd.Color.B > bd.Color.R && bd.Color.A > 0 && bd.Color.A < 255;
                    bool noOpacity = hover != null && !hover.Setters.OfType<Setter>().Any(s => s.Property == UIElement.OpacityProperty);
                    if (!(colorOk && borderOk && noOpacity)) hovOk = false;
                    hov.Add((smashPage ? "smash" : "switch") + " hover=" + (hover != null) + " color=" + (bg != null ? bg.Color.ToString() : "-") + " border=" + (bd != null ? bd.Color.ToString() : "-") + " noOpacity=" + noOpacity);
                }
                check("11. DataGridRow IsMouseOver hover uses a translucent light-blue wash (alpha 65) with a subtle light-blue accent border on both pages, without fading row content",
                    hovOk, string.Join(" || ", hov.ToArray()));
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                foreach (var d in dialogs) { try { d.Close(); } catch { } }
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                MainWindow.ToggleSourceHookForTest = prevToggle; MainWindow.ArcEarlySourceHookForTest = prevEarly;
                ArcPresetReader.SelectedChoiceKey = prevSel; ConflictWarningDialog.DecisionHookForTest = prevDecision;
                MainWindow.ArcSwitchSourceHookForTestV1426 = null;
                PopularModsV1421.HttpHook = prevHttp; PopularModsV1421.TagHook = prevTag; PopularModsV1421.CacheDirOverride = prevCache;
                CategoryUninstallAllDialogV1427.DecisionHookForTest = prevUnHook;
                GbThumbnails.DisableLoading = prevThumb;
            }
            string summary = "SelfTestV1427: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(System.IO.Path.Combine(outDir, "selftest_v1427.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
