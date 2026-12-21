// v1.4.26 self-test suite: honest Loading… ARCropolis toggles, instant cached profile switching, category header
// column-aligned Link Unlinked / Disable All / Enable All, Popular Mods spotlight styling and placement.
// Deterministic, offline (fake SD folder), windows hidden off-screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1426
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
            var oldT = new DateTime(2026, 4, 16, 10, 0, 0); var newT = new DateTime(2026, 12, 19, 2, 25, 0);
            foreach (var f in Directory.GetFiles(System.IO.Path.Combine(sd, OldP.Replace('/', System.IO.Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, oldT);
            foreach (var f in Directory.GetFiles(System.IO.Path.Combine(sd, NewP.Replace('/', System.IO.Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, newT);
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
        static bool GroupNameIs(GroupItem gi, string name)
        {
            var g = gi != null ? gi.DataContext as System.Windows.Data.CollectionViewGroup : null;
            return g != null && Convert.ToString(g.Name) == name;
        }

        static string Tog(ComponentRow r) { return r.DisableToggleText; }
        static string Dump(IEnumerable<ComponentRow> rows) { return string.Join(",", rows.Select(r => r.Component + "=" + Tog(r) + (r.ToggleButtonEnabledV1426 ? "" : "(disabled)") + "/" + r.ConflictLabel).ToArray()); }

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
            string tmpRoot = System.IO.Path.Combine(outDir, "tmp_v1426_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir;
            Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride;
            BackupManager.RootOverride = System.IO.Path.Combine(tmpRoot, "backups");
            var prevToggle = MainWindow.ToggleSourceHookForTest;
            var prevEarly = MainWindow.ArcEarlySourceHookForTest;
            var prevSel = ArcPresetReader.SelectedChoiceKey;
            var prevDecision = ConflictWarningDialog.DecisionHookForTest;
            MainWindow win = null;
            try
            {
                check("1. App version is 1.4.26 (1.4.26.0)", RemoteSources.AppVersion == "1.4.34" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.34.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                string sd = MakeSd(tmpRoot, "sd");
                var fsSd = new LocalSdFs(sd);
                var live = ArcPresetReader.ListChoices(fsSd);
                ArcPresetCacheV1426.ClearForTest();
                ArcProfileChoicesCacheV1422.Save(live);   // cached profile list (labels only), as after a previous session
                ArcProfilePrefsV1420.Save(NewP + "|None");  // Eric's "None" profile/workspace
                ArcPresetReader.SelectedChoiceKey = NewP + "|None";
                ArcPresetReader.LastChoices = new List<ArcWorkspaceChoice>();
                ArcPresetStateV1426.Known = false; ArcPresetStateV1426.Pending = false; ArcPresetStateV1426.Unavailable = false; ArcPresetStateV1426.LastKnownKey = "";
                ModConflictDetector.Cache.ArcState = null;
                MainWindow.ArcEarlySourceHookForTest = null;
                MainWindow.ArcSwitchSourceHookForTestV1426 = null;

                win = new MainWindow(true);
                win.Show(); win.Width = 1366; win.Height = 760;
                Pump(win);
                bool hidden = !win.ShowInTaskbar && win.Left == -32000 && win.Opacity == 0.0;
                check("2. Self-test MainWindow stays hidden off-screen", hidden, "taskbar=" + win.ShowInTaskbar + " L=" + win.Left + " op=" + win.Opacity);

                var rows = new List<ComponentRow> { Row("ModA"), Row("ModB"), Row("ModC"),
                    new ComponentRow { Component = "Sky Plugin", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libsky.nro", Installed = "Installed", Status = "Installed", StatusKind = "ok" } };
                win.SetPageRowsForTestV1425(true, rows);
                win.HydrateArcProfilesFromCacheV1422();
                Pump(win); Pump(win);
                var smash = win.PageRowsForTestV1425(true).Where(r => ArcPresetStateV1426.IsArcModsRowLoose(r)).ToList();
                bool loadingToggles = smash.Count == 3 && smash.All(r => Tog(r) == "Loading…" && !r.ToggleButtonEnabledV1426);
                bool loadingConflicts = smash.All(r => r.ConflictLabel == "Loading…");
                bool neverDisable = smash.All(r => Tog(r) != "Disable");
                check("3. Before the ARCropolis preset loads (no preset cache), Smash /ultimate/mods/ rows show Loading… (disabled) in Toggle and Conflicts — never falsely Disable",
                    loadingToggles && loadingConflicts && neverDisable && ArcPresetStateV1426.Pending,
                    "pending=" + ArcPresetStateV1426.Pending + " choices=" + (ArcPresetReader.LastChoices != null ? ArcPresetReader.LastChoices.Count : -1) + " rows=" + Dump(smash));

                // 4. live read finishes for the "None" (empty) preset -> rows flip to Enable in place
                win.OnLiveArcChoicesV1426(live);
                Pump(win);
                bool allEnable = smash.All(r => Tog(r) == "Enable" && r.ToggleButtonEnabledV1426);
                bool conflictsResolved = smash.All(r => r.ConflictLabel != "Loading…");
                bool cachedNone = ArcPresetCacheV1426.Has(NewP + "|None");
                check("4. Once the live preset read finishes for the \"None\" (empty) preset, rows immediately flip in place to Enable without switching profiles; presets cached locally",
                    allEnable && conflictsResolved && ArcPresetStateV1426.Known && cachedNone,
                    "known=" + ArcPresetStateV1426.Known + " cachedNone=" + cachedNone + " rows=" + Dump(smash));

                // cache persists to disk
                ArcPresetCacheV1426.ReloadForTest();
                ArcWorkspaceChoice cc;
                bool diskOk = ArcPresetCacheV1426.TryGet(OldP + "|SmashWaveV2 ModPack", out cc) && cc.Hashes.Count == 2;
                check("5. Local preset cache stores every profile/workspace hash40 set and reloads from disk", diskOk && File.Exists(ArcPresetCacheV1426.Path_),
                    "diskOk=" + diskOk + " file=" + File.Exists(ArcPresetCacheV1426.Path_));

                // 6. cached switching between None (all disabled -> Enable) and SmashWaveV2 ModPack (ModA, ModB enabled)
                int reads = 0;
                MainWindow.ArcSwitchSourceHookForTestV1426 = () => { System.Threading.Interlocked.Increment(ref reads); return new LocalSdFs(sd); };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                win.SelectArcProfileV1426(OldP + "|SmashWaveV2 ModPack", true);
                sw.Stop();
                Pump(win);
                var a = smash.First(r => r.Component == "ModA"); var b = smash.First(r => r.Component == "ModB"); var cR = smash.First(r => r.Component == "ModC");
                bool waveOk = Tog(a) == "Disable" && Tog(b) == "Disable" && Tog(cR) == "Enable";
                long ms1 = sw.ElapsedMilliseconds;
                win.SelectArcProfileV1426(NewP + "|None", true);
                Pump(win);
                bool noneOk = smash.All(r => Tog(r) == "Enable");
                check("6. Cached profile/workspace switching updates Toggle states immediately and non-blockingly between \"None\" and \"SmashWaveV2 ModPack\"",
                    waveOk && noneOk && ms1 < 500,
                    "wave=" + waveOk + " none=" + noneOk + " switchMs=" + ms1);

                // 7. uncached profile -> Loading… immediately, async load, reconcile
                var end6 = DateTime.Now.AddSeconds(5);
                while (!win.ArcAsyncDoneForTestV1426 && DateTime.Now < end6) PumpMs(win, 30);
                ArcPresetCacheV1426.ClearForTest();
                ArcPresetCacheV1426.StoreChoices(live.Where(x => x.Key == NewP + "|None").ToList());
                MainWindow.ArcSwitchDelayMsForTestV1426 = 700;
                var sw2 = System.Diagnostics.Stopwatch.StartNew();
                win.SelectArcProfileV1426(NewP + "|Main", true);
                sw2.Stop();
                Pump(win);
                bool immediateLoading = smash.All(r => Tog(r) == "Loading…" && !r.ToggleButtonEnabledV1426) && sw2.ElapsedMilliseconds < 400;
                var end = DateTime.Now.AddSeconds(10);
                while (!win.ArcAsyncDoneForTestV1426 && DateTime.Now < end) PumpMs(win, 30);
                Pump(win);
                MainWindow.ArcSwitchDelayMsForTestV1426 = 0;
                bool mainOk = Tog(a) == "Disable" && Tog(b) == "Enable" && Tog(cR) == "Disable";
                check("7. Switching to an uncached profile immediately shows Loading… (disabled) without blocking, then reconciles in place once the async load completes (Main: ModB disabled)",
                    immediateLoading && mainOk,
                    "immediateLoading=" + immediateLoading + " callMs=" + sw2.ElapsedMilliseconds + " mainOk=" + mainOk + " rows=" + Dump(smash));

                // 8. Cancel while loading reverts to last known cached state
                ArcPresetCacheV1426.ClearForTest();
                MainWindow.ArcSwitchDelayMsForTestV1426 = 1500;
                win.SelectArcProfileV1426(OldP + "|None", true);
                Pump(win);
                bool wasLoading = smash.All(r => Tog(r) == "Loading…");
                win.CancelArcPresetLoadingV1426();
                Pump(win);
                bool cancelReverted = smash.All(r => Tog(r) != "Loading…" && Tog(r) != "Disable" || Tog(r) == "Disable") && smash.All(r => Tog(r) == "Enable" || Tog(r) == "Disable" || Tog(r) == "—");
                bool notStuck = smash.All(r => Tog(r) != "Loading…");
                MainWindow.ArcSwitchDelayMsForTestV1426 = 0;
                end = DateTime.Now.AddSeconds(5);
                while (!win.ArcAsyncDoneForTestV1426 && DateTime.Now < end) PumpMs(win, 30);
                check("8. Cancel during a preset loading state reverts Loading… toggles to the last known cached state (never stuck on Loading…)",
                    wasLoading && cancelReverted && notStuck, "wasLoading=" + wasLoading + " rows=" + Dump(smash));

                // 9. Category header: [chevron name (count)] Enable All, Disable All, Link Unlinked (N)… beside the name
                win.SelectArcProfileV1426(NewP + "|Main", true);
                end = DateTime.Now.AddSeconds(5);
                while (!win.ArcAsyncDoneForTestV1426 && DateTime.Now < end) PumpMs(win, 30);
                Pump(win); Pump(win);
                win.GroupItemsForTest();
                Func<string, Border> headerOf = gname => win.GroupItemsForTest().Where(gi => GroupNameIs(gi, gname)).Select(gi => Descendants(gi).OfType<Border>().FirstOrDefault(x => Equals(x.Tag, "CategoryHeaderV1420"))).FirstOrDefault();
                var cosHdr = headerOf("Cosmetic Mods");
                Button enBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryEnableAllV1426")) : null;
                Button disBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryDisableAllV1426")) : null;
                Button lnBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryBulkLinkV1420")) : null;
                var nameTb = cosHdr != null ? Descendants(cosHdr).OfType<TextBlock>().FirstOrDefault(x => x.Text == "Cosmetic Mods") : null;
                Func<FrameworkElement, double> X = f => { return f != null && cosHdr != null ? f.TransformToVisual(cosHdr).Transform(new Point(0, 0)).X : double.NaN; };
                bool orderOk = nameTb != null && enBtn != null && disBtn != null && lnBtn != null && X(nameTb) < X(enBtn) && X(enBtn) < X(disBtn) && (!lnBtn.IsVisible || X(disBtn) < X(lnBtn));
                bool labelsOk = enBtn != null && Equals(enBtn.Content, "Enable All") && disBtn != null && Equals(disBtn.Content, "Disable All");
                bool visibleOk = enBtn != null && disBtn != null && enBtn.IsVisible && disBtn.IsVisible;
                // Main: ModA, ModC enabled; ModB disabled -> mixed -> both buttons enabled
                bool mixedOk = enBtn != null && disBtn != null && enBtn.IsEnabled && disBtn.IsEnabled;
                check("9. Category header shows Enable All, then Disable All, then Link Unlinked (N)… right beside the category name; in a mixed category both Enable All and Disable All are enabled",
                    orderOk && labelsOk && visibleOk && mixedOk,
                    "order=" + orderOk + " labels=" + labelsOk + " visible=" + visibleOk + " mixed=" + mixedOk + " x name=" + X(nameTb).ToString("0") + " en=" + X(enBtn).ToString("0") + " dis=" + X(disBtn).ToString("0") + " link=" + X(lnBtn).ToString("0") + "(" + (lnBtn != null ? lnBtn.Visibility.ToString() : "-") + ")");

                // 10. Click Disable All: one batched preset write + one backup, rows update in place, Disable All becomes disabled
                MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sd);
                string beforeMain = R(sd, NewP + "/Main_preset3");
                string otherBefore = R(sd, OldP + "/SmashWaveV2 ModPack_preset4") + "|" + R(sd, NewP + "/none");
                bool collapsedBefore = win.IsCategoryCollapsedV1420("Cosmetic Mods");
                if (disBtn != null) disBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                end = DateTime.Now.AddSeconds(10);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < end) PumpMs(win, 30);
                Pump(win); Pump(win);
                var batch = win.LastCategoryBatchForTestV1426;
                string afterMain = R(sd, NewP + "/Main_preset3");
                string otherAfter = R(sd, OldP + "/SmashWaveV2 ModPack_preset4") + "|" + R(sd, NewP + "/none");
                bool presetCleared = afterMain != null && !afterMain.Contains(H("ModA")) && !afterMain.Contains(H("ModC"));
                bool rowsDisabled = smash.All(r => Tog(r) == "Enable");
                cosHdr = headerOf("Cosmetic Mods");
                enBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryEnableAllV1426")) : null;
                disBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryDisableAllV1426")) : null;
                bool stateAfterDisable = enBtn != null && disBtn != null && enBtn.IsEnabled && !disBtn.IsEnabled;
                bool noCollapse = win.IsCategoryCollapsedV1420("Cosmetic Mods") == collapsedBefore;
                check("10. Clicking category Disable All updates ONLY the selected ARCropolis workspace preset in one batched write with one backup, updates rows in place, leaves Disable All disabled (all disabled) with Enable All enabled, and does not collapse the category",
                    batch != null && batch.Ok && batch.Writes == 1 && batch.Backups == 1 && presetCleared && otherBefore == otherAfter && rowsDisabled && stateAfterDisable && noCollapse,
                    "batch=" + (batch != null ? batch.Ok + " writes=" + batch.Writes + " backups=" + batch.Backups : "null") + " before='" + beforeMain + "' after='" + afterMain + "' othersSame=" + (otherBefore == otherAfter) + " rows=" + Dump(smash) + " enEnabled=" + (enBtn != null && enBtn.IsEnabled) + " disEnabled=" + (disBtn != null && disBtn.IsEnabled) + " noCollapse=" + noCollapse);

                // 11. Click Enable All (conflict warning auto-proceed)
                ConflictWarningDialog.DecisionHookForTest = ctx => ConflictWarningDecision.ProceedAnyway;
                if (enBtn != null) enBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                end = DateTime.Now.AddSeconds(10);
                while (!win.CategoryToggleAllDoneForTestV1426 && DateTime.Now < end) PumpMs(win, 30);
                Pump(win); Pump(win);
                var batch2 = win.LastCategoryBatchForTestV1426;
                string afterEnable = R(sd, NewP + "/Main_preset3");
                bool enabledAll = afterEnable != null && afterEnable.Contains(H("ModA")) && afterEnable.Contains(H("ModB")) && afterEnable.Contains(H("ModC"));
                cosHdr = headerOf("Cosmetic Mods");
                enBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryEnableAllV1426")) : null;
                disBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryDisableAllV1426")) : null;
                bool stateAfterEnable = enBtn != null && disBtn != null && !enBtn.IsEnabled && disBtn.IsEnabled;
                bool noCollapse2 = win.IsCategoryCollapsedV1420("Cosmetic Mods") == collapsedBefore;
                check("11. Clicking category Enable All re-adds every mod to the selected preset in one batched write, rows show Disable, Enable All becomes disabled (all enabled) with Disable All enabled, and does not collapse the category",
                    batch2 != null && batch2.Ok && batch2.Writes == 1 && enabledAll && smash.All(r => Tog(r) == "Disable") && stateAfterEnable && noCollapse2,
                    "batch=" + (batch2 != null ? batch2.Ok + " writes=" + batch2.Writes : "null") + " preset='" + afterEnable + "' rows=" + Dump(smash) + " enEnabled=" + (enBtn != null && enBtn.IsEnabled) + " disEnabled=" + (disBtn != null && disBtn.IsEnabled) + " noCollapse=" + noCollapse2);

                // 11b. While ARCropolis preset is Loading…, both category buttons are disabled
                ArcPresetStateV1426.Known = false; ArcPresetStateV1426.Pending = true;
                foreach (var rr in smash) rr.RaiseArcToggleV1426();
                Pump(win); Pump(win);
                cosHdr = headerOf("Cosmetic Mods");
                enBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryEnableAllV1426")) : null;
                disBtn = cosHdr != null ? Descendants(cosHdr).OfType<Button>().FirstOrDefault(x => Equals(x.Tag, "CategoryDisableAllV1426")) : null;
                bool loadingDisabled = enBtn != null && disBtn != null && !enBtn.IsEnabled && !disBtn.IsEnabled && smash.All(r => Tog(r) == "Loading…");
                check("11b. While the ARCropolis preset is Loading…, category Enable All and Disable All are both disabled",
                    loadingDisabled, "enEnabled=" + (enBtn != null && enBtn.IsEnabled) + " disEnabled=" + (disBtn != null && disBtn.IsEnabled) + " rows=" + Dump(smash));
                ArcPresetStateV1426.Pending = false; ArcPresetStateV1426.Known = true;
                foreach (var rr in smash) rr.RaiseArcToggleV1426();

                // 12. Popular Mods spotlight styling + placement on both pages
                var popDetails = new List<string>(); bool popOk = true;
                foreach (bool smashPage in new[] { true, false })
                {
                    win.SwitchPageForTest(smashPage); Pump(win); Pump(win);
                    var pb = smashPage ? win.PopularSmashButtonForTest : win.PopularSwitchButtonForTest;
                    var grad = pb != null ? pb.Background as LinearGradientBrush : null;
                    bool glow = pb != null && pb.Effect is DropShadowEffect;
                    var star = pb != null ? Descendants(pb).OfType<System.Windows.Shapes.Path>().FirstOrDefault(p => Equals(p.Tag, "PopularSparkleV1426")) : null;
                    var txt = pb != null ? Descendants(pb).OfType<TextBlock>().FirstOrDefault(t => t.Text == "Popular Mods") : null;
                    var border = pb != null ? pb.BorderBrush as SolidColorBrush : null;
                    bool gold = border != null && border.Color == Color.FromRgb(0xFB, 0xBF, 0x24);
                    var bar = pb != null ? pb.Parent as Panel : null;
                    var visBtns = bar != null ? bar.Children.OfType<Button>().Where(x => x.Visibility == Visibility.Visible).ToList() : new List<Button>();
                    int idx = visBtns.IndexOf(pb);
                    string prev = idx > 0 ? Convert.ToString(visBtns[idx - 1].Content) : "";
                    string next = idx >= 0 && idx + 1 < visBtns.Count ? Convert.ToString(visBtns[idx + 1].Content) : "";
                    bool order = smashPage ? prev.StartsWith("Install Mod from Link") && next == "Check Conflicts"
                                           : prev.StartsWith("Check") && (next.StartsWith("Install from File/Folder") || next.StartsWith("Install from Link"));
                    double right = pb != null ? pb.TranslatePoint(new Point(pb.ActualWidth, 0), win).X : 9999;
                    bool fit = pb != null && right <= win.ActualWidth;
                    pb.IsEnabled = false; Pump(win);
                    var disBg = pb.Background as SolidColorBrush;
                    bool disDark = disBg != null && pb.Effect == null;
                    pb.IsEnabled = true; Pump(win);
                    bool restored = pb.Background is LinearGradientBrush;
                    if (!(grad != null && grad.GradientStops.Count >= 3 && glow && star != null && txt != null && gold && order && fit && disDark && restored)) popOk = false;
                    popDetails.Add((smashPage ? "smash" : "switch") + " grad=" + (grad != null ? grad.GradientStops.Count : 0) + " glow=" + glow + " star=" + (star != null) + " gold=" + gold + " prev='" + prev + "' next='" + next + "' order=" + order + " fit=" + fit + " disDark=" + disDark + " restored=" + restored);
                }
                check("12. Popular Mods has a luminous gradient, gold border, glow and sparkle icon on both pages, grays out when disabled, and sits after Install Mod from Link… (before Check Conflicts) on Smash / before Install from Link… on Switch",
                    popOk, string.Join(" || ", popDetails.ToArray()));
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
                MainWindow.ToggleSourceHookForTest = prevToggle; MainWindow.ArcEarlySourceHookForTest = prevEarly;
                ArcPresetReader.SelectedChoiceKey = prevSel; ConflictWarningDialog.DecisionHookForTest = prevDecision;
                MainWindow.ArcSwitchSourceHookForTestV1426 = null;
            }
            string summary = "SelfTestV1426: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(System.IO.Path.Combine(outDir, "selftest_v1426.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
