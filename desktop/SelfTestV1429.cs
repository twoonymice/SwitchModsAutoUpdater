// v1.4.29 self-test suite: larger page icon directly to the left of the top-left title on both pages
// (flat white Smash cross-circle logo on Smash Mods, handheld icon on Switch Mods), larger than the
// page-switcher button icons, vertically centered, no overlap/clipping at 1366px, hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1429
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(15); } }

        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            if (root == null) yield break;
            var q = new Queue<DependencyObject>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int n = VisualTreeHelper.GetChildrenCount(cur);
                for (int i = 0; i < n; i++)
                {
                    var ch = VisualTreeHelper.GetChild(cur, i);
                    yield return ch;
                    q.Enqueue(ch);
                }
            }
        }

        static Rect BoundsIn(FrameworkElement fe, Visual rel)
        {
            if (fe == null) return Rect.Empty;
            try { return fe.TransformToAncestor(rel).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight)); }
            catch { return Rect.Empty; }
        }

        static string GeomKey(FrameworkElement icon)
        {
            var parts = new List<string>();
            foreach (var d in Descendants(icon))
            {
                var p = d as System.Windows.Shapes.Path;
                if (p != null && p.Data != null) parts.Add("P:" + p.Data.ToString() + ":" + (p.Fill != null ? p.Fill.ToString() : "null"));
                var e = d as Ellipse;
                if (e != null) parts.Add("E:" + e.Width + "x" + e.Height + ":" + e.Margin + ":" + (e.Fill != null ? e.Fill.ToString() : "null"));
            }
            return string.Join("|", parts.ToArray());
        }

        static Viewbox FindIconViewbox(DependencyObject root)
        {
            if (root is Viewbox) return (Viewbox)root;
            return Descendants(root).OfType<Viewbox>().FirstOrDefault();
        }

        class PageCheck
        {
            public bool ok; public string detail;
        }

        static PageCheck CheckPage(MainWindow win, bool smash)
        {
            var pc = new PageCheck();
            var host = win.TitleIconHostForTestV1429;
            var title = win.TitleTextForTestV1429;
            var sw = win.PageSwitchButtonForTest;
            if (host == null || title == null || sw == null) { pc.detail = "missing host/title/switch"; return pc; }
            var icon = host.Children.Count == 1 ? host.Children[0] as FrameworkElement : null;
            string expectedTag = smash ? "TitleIconSmashV1429" : "TitleIconSwitchV1429";
            bool tagOk = icon != null && Equals(icon.Tag, expectedTag);
            string expectedTitle = smash ? "Smash Mods Auto-Updater" : "Switch Mods Auto-Updater";
            bool titleOk = title.Text == expectedTitle;

            Rect hb = BoundsIn(host, win), tb = BoundsIn(title, win), sb = BoundsIn(sw, win);
            bool leftOfTitle = !hb.IsEmpty && !tb.IsEmpty && hb.Right <= tb.Left + 0.5 && hb.Left < tb.Left;
            double gap = tb.Left - hb.Right;
            bool gapOk = gap >= 4 && gap <= 16;
            double iconCenter = hb.Top + hb.Height / 2, titleCenter = tb.Top + tb.Height / 2;
            bool vCentered = Math.Abs(iconCenter - titleCenter) <= 2.0;
            bool visible = host.IsVisible && icon != null && icon.IsVisible && hb.Width >= 26 && hb.Height >= 26 && hb.Left >= 0 && hb.Top >= 0;

            // page-switcher button icon: on the Switch page the switcher shows the Smash icon, on the Smash page it shows the handheld icon
            var swIcon = FindIconViewbox(sw.Content as DependencyObject);
            double swSize = swIcon != null ? Math.Max(swIcon.ActualWidth, swIcon.ActualHeight) : 0;
            double titleSize = icon != null ? Math.Max(icon.ActualWidth, icon.ActualHeight) : 0;
            bool larger = titleSize >= 26 && titleSize <= 30 && swSize > 0 && titleSize > swSize;

            // exact same geometry as the counterpart page-switcher icon (the switcher on the OTHER page shows this page's icon)
            string titleGeom = icon != null ? GeomKey(icon) : "";
            win.SwitchPageForTest(!smash);
            Pump(win); Pump(win);
            var otherSwIcon = FindIconViewbox(sw.Content as DependencyObject);
            string otherGeom = otherSwIcon != null ? GeomKey(otherSwIcon) : "(none)";
            win.SwitchPageForTest(smash);
            Pump(win); Pump(win);
            bool sameGeom = titleGeom.Length > 0 && titleGeom == otherGeom;
            // re-check after switching back
            var icon2 = host.Children.Count == 1 ? host.Children[0] as FrameworkElement : null;
            bool restored = icon2 != null && Equals(icon2.Tag, expectedTag);

            bool noOverlapSwitch = hb.Right <= sb.Left + 0.5;
            var howTo = Descendants(win).OfType<Button>().FirstOrDefault(b => (b.Content as string) == "How to Connect?");
            var support = win.SupportMeButtonForTestV1428;
            Rect howB = BoundsIn(howTo, win), supB = BoundsIn(support, win);
            bool howOk = howTo != null && howTo.IsVisible && howB.Left >= sb.Right - 0.5 && howB.Right <= win.ActualWidth + 0.5;
            bool supOk = support != null && support.IsVisible && supB.Right <= win.ActualWidth + 0.5 && supB.Left >= howB.Right - 0.5;
            bool titleFits = tb.Right <= sb.Left + 0.5;
            // title text must render fully (not trimmed)
            bool titleFull = title.ActualWidth + 1 >= MeasureText(title);

            pc.ok = tagOk && titleOk && leftOfTitle && gapOk && vCentered && visible && larger && sameGeom && restored && noOverlapSwitch && howOk && supOk && titleFits && titleFull;
            pc.detail = string.Format("{0}: tag={1} title='{2}' leftOfTitle={3} gap={4:0.#} vCentered={5}(d={6:0.##}) visible={7} titleIcon={8:0.#}px switcherIcon={9:0.#}px larger={10} sameGeom={11} restored={12} noOverlapSwitcher={13} howToOk={14} supportOk={15} titleFits={16} titleFull={17} winW={18:0.#} supportRight={19:0.#}",
                smash ? "smash" : "switch", tagOk, title.Text, leftOfTitle, gap, vCentered, iconCenter - titleCenter, visible, titleSize, swSize, larger, sameGeom, restored, noOverlapSwitch, howOk, supOk, titleFits, titleFull, win.ActualWidth, supB.Right);
            return pc;
        }

        static double MeasureText(TextBlock tb)
        {
            var ft = new FormattedText(tb.Text ?? "", System.Globalization.CultureInfo.CurrentCulture, tb.FlowDirection, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.White);
            return ft.Width;
        }

        static void W(string root, string rel, string body)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            File.WriteAllText(p, body, new UTF8Encoding(false));
        }
        static string R(string root, string rel)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }
        static bool Exists(string root, string rel)
        {
            string p = System.IO.Path.Combine(root, rel.Replace('/', System.IO.Path.DirectorySeparatorChar));
            return File.Exists(p) || Directory.Exists(p);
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
            string tmpRoot = System.IO.Path.Combine(outDir, "tmp_v1429_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir; Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride; BackupManager.RootOverride = System.IO.Path.Combine(tmpRoot, "backups");

            MainWindow win = null;
            try
            {
                check("1. App version is 1.4.29 (1.4.29.0)",
                    RemoteSources.AppVersion == "1.5.12" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.12.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                win.Show(); win.Width = 1366; win.Height = 760;
                Pump(win); Pump(win); PumpMs(win, 150);

                bool winHidden = win.Opacity == 0.0 && win.Left == -32000 && !win.ShowInTaskbar;
                check("2. MainWindow stays hidden off-screen in self-tests (Opacity=0, Left=-32000, ShowInTaskbar=false)",
                    winHidden, "Opacity=" + win.Opacity + " Left=" + win.Left + " ShowInTaskbar=" + win.ShowInTaskbar);

                // Switch Mods page (startup page)
                win.SwitchPageForTest(false);
                Pump(win); Pump(win);
                var swRes = CheckPage(win, false);
                check("3. Switch Mods title header has the larger Switch handheld icon directly to the left of 'Switch Mods Auto-Updater', same geometry as the Switch page-switcher icon, centered, no overlap/clipping at 1366px",
                    swRes.ok, swRes.detail);

                // Smash Mods page
                win.SwitchPageForTest(true);
                Pump(win); Pump(win);
                var smRes = CheckPage(win, true);
                check("4. Smash Mods title header has the larger flat white Smash cross-circle logo directly to the left of 'Smash Mods Auto-Updater', same geometry as the Smash page-switcher icon, centered, no overlap/clipping at 1366px",
                    smRes.ok, smRes.detail);

                // Smash logo is white
                var host = win.TitleIconHostForTestV1429;
                var smashIcon = host != null && host.Children.Count == 1 ? host.Children[0] as FrameworkElement : null;
                var smashPath = smashIcon != null ? Descendants(smashIcon).OfType<System.Windows.Shapes.Path>().FirstOrDefault() : null;
                bool white = smashPath != null && smashPath.Fill is SolidColorBrush && ((SolidColorBrush)smashPath.Fill).Color == Colors.White;
                check("5. Smash title icon is the flat white Smash cross-circle logo", white, "fill=" + (smashPath != null ? Convert.ToString(smashPath.Fill) : "(none)"));

                // ---------- v1.4.29: ARCropolis Workspace (Preset) Creator ----------
                var prevWsHook = ArcNewWorkspaceDialogV1429.DecisionHookForTest;
                try
                {
                    string sd2 = System.IO.Path.Combine(tmpRoot, "sd_ws");
                    Directory.CreateDirectory(sd2);
                    string pd = "ultimate/arcropolis/config/1111111111111111/2222222222222222";
                    Func<string, string> H = m => ArcPresetReader.Hash40("sd:/ultimate/mods/" + m).ToString();
                    W(sd2, pd + "/workspace", "Main");
                    W(sd2, pd + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset1\"}");
                    W(sd2, pd + "/none", "[]");
                    W(sd2, pd + "/presets", "[" + H("SafeSkin") + "]");
                    W(sd2, pd + "/Main_preset1", "[" + H("SafeSkin") + "," + H("RiskyMoveset") + "]");
                    W(sd2, "ultimate/mods/SafeSkin/fighter/mario/model/body/c00/model.numdlb", "a");
                    W(sd2, "ultimate/mods/RiskyMoveset/fighter/mario/motion/body/c00/a00wait1.nuanmb", "b");
                    W(sd2, "ultimate/mods/OtherSkin/ui/replace/chara/chara_2_mario_00.bntx", "c");
                    Func<ISwitchFs> openSd2 = () => new LocalSdFs(sd2);
                    MainWindow.ToggleSourceHookForTest = openSd2;
                    win.LocalInstallSourceHookForTestV1428 = openSd2;
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    var live = ArcPresetReader.ListChoices(openSd2());
                    ArcPresetReader.RememberChoicesV1422(openSd2(), live);
                    ArcPresetReader.SelectedChoiceKey = pd + "|Main";

                    Func<ComponentRow, string, string, ComponentRow> mkRow = (r0, folder, safety) => { r0.Component = folder; r0.ModFolder = folder; r0.Category = "Cosmetic Mod"; r0.IsCosmeticMod = true; r0.OnSwitch = "yes"; r0.SwitchPath = "ultimate/mods/" + folder; r0.Installed = "Installed"; r0.SafetyLabel = safety; return r0; };
                    var wsRows = new List<ComponentRow> {
                        mkRow(new ComponentRow(), "SafeSkin", "Wi-Fi Safe"),
                        mkRow(new ComponentRow(), "OtherSkin", "Wi-Fi Safe"),
                        mkRow(new ComponentRow(), "RiskyMoveset", "Wi-Fi Unsafe")
                    };
                    win.SetPageRowsForTestV1425(true, wsRows);
                    win.RefreshArcProfileChoicesV1420();
                    win.SelectArcProfileV1426(pd + "|Main", false);
                    Pump(win); Pump(win);

                    var nb = win.NewWorkspaceButtonForTestV1429;
                    var box = win.ArcProfileBoxForTest;
                    bool btnVisible = nb != null && nb.Visibility == Visibility.Visible;
                    bool beside = false; string place = "";
                    if (nb != null && box != null && nb.Parent is Panel && ReferenceEquals(nb.Parent, box.Parent))
                    {
                        var par = (Panel)nb.Parent;
                        int ib = par.Children.IndexOf(box), inb = par.Children.IndexOf(nb);
                        beside = inb == ib + 1;
                        place = "boxIdx=" + ib + " btnIdx=" + inb;
                    }
                    Rect nbB = BoundsIn(nb, win);
                    bool btnFits = nb != null && nbB.Right <= win.ActualWidth + 0.5 && nb.ActualWidth > 20;
                    win.SwitchPageForTest(false); Pump(win);
                    bool hiddenOnSwitch = nb != null && nb.Visibility != Visibility.Visible;
                    win.SwitchPageForTest(true); Pump(win);
                    check("7. Compact '+ New Workspace' button sits right beside the ARCropolis: dropdown on Smash Mods only, fits at 1366px",
                        btnVisible && beside && btnFits && hiddenOnSwitch && nb.Content as string == "+ New Workspace",
                        "visible=" + btnVisible + " " + place + " fits=" + btnFits + " right=" + nbB.Right.ToString("0.#") + " hiddenOnSwitchPage=" + hiddenOnSwitch);

                    // Dialog UI
                    var dlg = new ArcNewWorkspaceDialogV1429(win, new List<string> { "Main", "Default" }, "Main", openSd2(), pd);
                    dlg.Show(); Pump(dlg);
                    var radios = Descendants(dlg).OfType<RadioButton>().Select(x => Convert.ToString(x.Content)).ToList();
                    bool dlgDark = dlg.Background is SolidColorBrush && ((SolidColorBrush)dlg.Background).Color.R < 0x40;
                    bool dlgHidden = dlg.Opacity == 0.0 && dlg.Left == -32000 && !dlg.ShowInTaskbar;
                    bool radiosOk = radios.Any(x => x.StartsWith("Empty")) && radios.Any(x => x.StartsWith("Copy Current Workspace")) && radios.Contains("Wi-Fi Safe Mods Only");
                    dlg.NameBoxForTest.Text = "main";
                    var createBtn = Descendants(dlg).OfType<Button>().FirstOrDefault(x => Convert.ToString(x.Content) == "Create Workspace");
                    if (createBtn != null) createBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Pump(dlg);
                    bool dlgDupBlocked = dlg.IsVisible && dlg.ErrorTextForTest.Text.Contains("already a workspace");
                    dlg.NameBoxForTest.Text = "bad/name";
                    if (createBtn != null) createBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Pump(dlg);
                    bool dlgUnsafeBlocked = dlg.IsVisible && dlg.ErrorTextForTest.Text.Contains("can't be used");
                    try { dlg.Close(); } catch { }
                    check("8. New Workspace dialog is dark, offers Empty / Copy Current Workspace / Wi-Fi Safe Mods Only, blocks duplicate & unsafe names, stays hidden off-screen",
                        dlgDark && radiosOk && dlgDupBlocked && dlgUnsafeBlocked && dlgHidden,
                        "dark=" + dlgDark + " radios=" + string.Join(",", radios.ToArray()) + " dupBlocked=" + dlgDupBlocked + " unsafeBlocked=" + dlgUnsafeBlocked + " hidden=" + dlgHidden);

                    string listBefore = R(sd2, pd + "/workspace_list");
                    Func<string, ArcWorkspaceStartV1429, bool, ArcWorkspaceCreateResultV1429> create = (nm, st, confirm) =>
                    {
                        ArcNewWorkspaceDialogV1429.DecisionHookForTest = (ex, cur) => new ArcNewWorkspaceDialogV1429.Decision { Confirmed = confirm, Name = nm, Start = st };
                        win.NewWorkspaceDoneForTestV1429 = false;
                        win.OpenNewWorkspaceDialogV1429();
                        var dl = DateTime.Now.AddSeconds(15);
                        while (!win.NewWorkspaceDoneForTestV1429 && DateTime.Now < dl) PumpMs(win, 25);
                        Pump(win); Pump(win);
                        return win.LastNewWorkspaceResultForTestV1429;
                    };
                    Func<string> selKey = () => { var c = box.SelectedItem as ArcWorkspaceChoice; return c != null ? c.Key : ""; };
                    Func<string, bool> inDropdown = k => box.Items.OfType<ArcWorkspaceChoice>().Any(c => c.Key == k);
                    Func<string, ComponentRow> rowOf = f => win.PageRowsForTestV1425(true).FirstOrDefault(r => string.Equals(r.ModFolder ?? "", f, StringComparison.OrdinalIgnoreCase));
                    Func<string, bool> rowDisabled = f => { var r = rowOf(f); return r != null && DisableToggle.IsDisabledRow(r); };

                    create("Nope", ArcWorkspaceStartV1429.Empty, false);
                    bool cancelClean = R(sd2, pd + "/workspace_list") == listBefore && !Exists(sd2, pd + "/Nope");
                    var dup = create("main", ArcWorkspaceStartV1429.Empty, true);
                    bool dupRejected = dup != null && !dup.Ok && dup.Message.Contains("already a workspace") && R(sd2, pd + "/workspace_list") == listBefore;
                    var emptyN = create("   ", ArcWorkspaceStartV1429.Empty, true);
                    bool emptyRejected = emptyN != null && !emptyN.Ok && R(sd2, pd + "/workspace_list") == listBefore;
                    var bad = create("a:b", ArcWorkspaceStartV1429.Empty, true);
                    bool badRejected = bad != null && !bad.Ok && R(sd2, pd + "/workspace_list") == listBefore;
                    check("9. Cancel, duplicate (case-insensitive), empty and unsafe workspace names change nothing",
                        cancelClean && dupRejected && emptyRejected && badRejected,
                        "cancelClean=" + cancelClean + " dup=" + (dup != null ? dup.Message : "null") + " empty=" + emptyRejected + " unsafe=" + badRejected);

                    var e1 = create("EmptyWs", ArcWorkspaceStartV1429.Empty, true);
                    string list1 = R(sd2, pd + "/workspace_list") ?? "";
                    string pEmpty = R(sd2, pd + "/EmptyWs");
                    bool emptyNative = list1.Contains("\"EmptyWs\":\"EmptyWs\"") && list1.Contains("\"Main\":\"Main_preset1\"") && list1.Contains("\"Default\":\"presets\"") && (pEmpty ?? "").Trim() == "[]";
                    bool emptySelected = selKey() == pd + "|EmptyWs" && inDropdown(pd + "|EmptyWs");
                    ArcWorkspaceChoice cachedE; bool emptyCached = ArcPresetCacheV1426.TryGet(pd + "|EmptyWs", out cachedE) && cachedE.Hashes.Count == 0;
                    bool emptyRows = rowDisabled("SafeSkin") && rowDisabled("RiskyMoveset") && rowDisabled("OtherSkin");
                    bool activeUntouched = (R(sd2, pd + "/workspace") ?? "").Trim() == "Main";
                    string bkRoot = System.IO.Path.Combine(tmpRoot, "backups");
                    bool backedUp = Directory.Exists(bkRoot) && Directory.GetDirectories(bkRoot).Any(d => System.IO.Path.GetFileName(d).Contains("arc_workspace_create") && Directory.GetFiles(d, "*workspace_list*", SearchOption.AllDirectories).Length > 0);
                    check("10. Empty workspace created in ARCropolis native format (workspace_list '<name>':'<name>' + preset file []), backed up, added to dropdown, selected, cached, rows refreshed in place",
                        e1 != null && e1.Ok && emptyNative && emptySelected && emptyCached && emptyRows && activeUntouched && backedUp,
                        "ok=" + (e1 != null && e1.Ok) + " msg=" + (e1 != null ? e1.Message : "null") + " native=" + emptyNative + " list=" + list1 + " preset=" + pEmpty + " selected=" + selKey() + " cached=" + emptyCached + " rowsDisabled=" + emptyRows + " activeUntouched=" + activeUntouched + " backedUp=" + backedUp);

                    win.SelectArcProfileV1426(pd + "|Main", false); Pump(win); Pump(win);
                    string dbgBeforeCopy = "sel=" + selKey() + " key=" + ArcPresetReader.SelectedChoiceKey + " last=" + ArcPresetReader.LastSelectedKey + " cur=" + ((box.SelectedItem as ArcWorkspaceChoice) != null ? (box.SelectedItem as ArcWorkspaceChoice).PresetFile : "");
                    var c1 = create("CopyWs", ArcWorkspaceStartV1429.CopyCurrent, true);
                    var copyToks = ArcPresetToggleV1422.ParseTokens(R(sd2, pd + "/CopyWs") ?? "").Select(ArcWorkspaceCreatorV1429.TokVal).OrderBy(x => x).ToList();
                    var mainToks = new[] { ArcWorkspaceCreatorV1429.TokVal(H("SafeSkin")), ArcWorkspaceCreatorV1429.TokVal(H("RiskyMoveset")) }.OrderBy(x => x).ToList();
                    bool copySame = copyToks.SequenceEqual(mainToks);
                    bool copySelected = selKey() == pd + "|CopyWs" && inDropdown(pd + "|CopyWs");
                    bool copyRows = !rowDisabled("SafeSkin") && !rowDisabled("RiskyMoveset") && rowDisabled("OtherSkin");
                    check("11. Copy Current Workspace copies the selected workspace's preset, is selected in the dropdown and refreshes rows in place",
                        c1 != null && c1.Ok && copySame && copySelected && copyRows,
                        "ok=" + (c1 != null && c1.Ok) + " same=" + copySame + " preset=" + R(sd2, pd + "/CopyWs") + " selected=" + selKey() + " beforeCopy: " + dbgBeforeCopy + " rows=" + copyRows + " SafeSkinDis=" + rowDisabled("SafeSkin") + " RiskyDis=" + rowDisabled("RiskyMoveset") + " OtherDis=" + rowDisabled("OtherSkin"));

                    var w1 = create("WifiWs", ArcWorkspaceStartV1429.WifiSafeOnly, true);
                    var wifiToks = ArcPresetToggleV1422.ParseTokens(R(sd2, pd + "/WifiWs") ?? "").Select(ArcWorkspaceCreatorV1429.TokVal).OrderBy(x => x).ToList();
                    var wifiExp = new[] { ArcWorkspaceCreatorV1429.TokVal(H("SafeSkin")), ArcWorkspaceCreatorV1429.TokVal(H("OtherSkin")) }.OrderBy(x => x).ToList();
                    bool wifiSame = wifiToks.SequenceEqual(wifiExp);
                    bool wifiSelected = selKey() == pd + "|WifiWs" && inDropdown(pd + "|WifiWs");
                    bool wifiRows = !rowDisabled("SafeSkin") && !rowDisabled("OtherSkin") && rowDisabled("RiskyMoveset");
                    check("12. Wi-Fi Safe Mods Only workspace enables exactly the Wi-Fi Safe mods, is selected and refreshes rows in place",
                        w1 != null && w1.Ok && wifiSame && wifiSelected && wifiRows,
                        "ok=" + (w1 != null && w1.Ok) + " same=" + wifiSame + " preset=" + R(sd2, pd + "/WifiWs") + " selected=" + selKey() + " rows=" + wifiRows);

                    win.SelectArcProfileV1426(pd + "|EmptyWs", false); Pump(win); Pump(win);
                    bool swEmpty = selKey() == pd + "|EmptyWs" && rowDisabled("SafeSkin") && rowDisabled("OtherSkin");
                    win.SelectArcProfileV1426(pd + "|CopyWs", false); Pump(win); Pump(win);
                    bool swCopy = selKey() == pd + "|CopyWs" && !rowDisabled("SafeSkin") && !rowDisabled("RiskyMoveset") && rowDisabled("OtherSkin");
                    string finalList = R(sd2, pd + "/workspace_list") ?? "";
                    bool allListed = finalList.Contains("EmptyWs") && finalList.Contains("CopyWs") && finalList.Contains("WifiWs") && !finalList.Contains("Nope");
                    check("13. Switching between the new workspaces in the ARCropolis dropdown updates the Smash Mods rows in place",
                        swEmpty && swCopy && allListed, "sel=" + selKey() + " key=" + ArcPresetReader.SelectedChoiceKey + " SafeDis=" + rowDisabled("SafeSkin") + " OtherDis=" + rowDisabled("OtherSkin") + " swEmpty=" + swEmpty + " swCopy=" + swCopy + " list=" + finalList);
                }
                finally { ArcNewWorkspaceDialogV1429.DecisionHookForTest = prevWsHook; }

                bool winHiddenEnd = win.Opacity == 0.0 && win.Left == -32000 && !win.ShowInTaskbar;
                bool othersHidden = Application.Current.Windows.Cast<Window>().All(w => w.Opacity == 0.0 && w.Left == -32000 && !w.ShowInTaskbar);
                check("6. All self-test windows remain hidden off-screen (Opacity=0, Left=-32000, ShowInTaskbar=false)",
                    winHiddenEnd && othersHidden, "main=" + winHiddenEnd + " all=" + othersHidden + " count=" + Application.Current.Windows.Count);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
            }

            string summary = "SelfTestV1429: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(System.IO.Path.Combine(outDir, "selftest_v1429.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
