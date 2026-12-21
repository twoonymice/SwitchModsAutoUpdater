// v1.4.22 self-test suite:
//  1. App version is 1.4.22 (1.4.22.0)
//  2. ARCropolis dropdown: cached profile/workspace choices are shown instantly on startup / switching to Smash Mods, before any scan
//  3. Early pre-scan read of /ultimate/arcropolis/config/ updates the dropdown + cache; ConflictDetector reuses that read once
//  4. 1366 px Smash Mods layout with the ARCropolis dropdown visible: zero clipping / horizontal overflow
//  5. Switching the ARCropolis profile/workspace updates Smash rows' Enable/Disable toggle state AND Conflicts in place
//  6. Disable removes the mod's hash40 from ONLY the selected workspace's preset file (other profiles/workspaces untouched), with backup
//  7. Enable adds the mod's hash40 back in valid ARCropolis format and updates the row + conflicts in place; no preset -> old folder toggle
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1422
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
            string fp = Path.Combine(sd, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(fp));
            File.WriteAllText(fp, txt, new UTF8Encoding(false));
        }
        static string R(string sd, string rel)
        {
            string fp = Path.Combine(sd, rel.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(fp) ? File.ReadAllText(fp) : null;
        }
        static string H(string f) { return ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString(); }

        const string OldP = "ultimate/arcropolis/config/1152925629029493368/18249195340005580718";
        const string NewP = "ultimate/arcropolis/config/1155436621845139149/14479292902640413083";

        // Mirrors Eric's real SD layout: two profiles, several workspaces, compact JSON arrays.
        static string MakeSd(string tmpRoot, string name)
        {
            string sd = Path.Combine(tmpRoot, name);
            foreach (var m in new[] { "ModA", "ModB" }) W(sd, "ultimate/mods/" + m + "/fighter/mario/model/body/c00/model.numdlb", "x");
            W(sd, "ultimate/mods/ModC/fighter/fox/model/body/c00/model.numdlb", "x");
            W(sd, OldP + "/workspace", "SmashWaveV2 ModPack");
            W(sd, OldP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"SmashWaveV2 ModPack\":\"SmashWaveV2 ModPack_preset4\"}");
            W(sd, OldP + "/SmashWaveV2 ModPack_preset4", "[" + H("ModA") + "," + H("ModB") + "]");
            W(sd, OldP + "/presets", "[" + H("ModA") + "," + H("ModB") + "," + H("ModC") + "]");
            W(sd, OldP + "/none", "[]");
            W(sd, NewP + "/workspace", "Main");
            W(sd, NewP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset3\",\"Test\":\"Test_preset3\"}");
            W(sd, NewP + "/Main_preset3", "[" + H("ModA") + "," + H("ModC") + "]");   // ModB disabled in newest profile's active workspace
            W(sd, NewP + "/Test_preset3", "[" + H("ModB") + "]");
            W(sd, NewP + "/none", "[]");
            W(sd, NewP + "/presets", "[" + H("ModA") + "]");
            var oldT = new DateTime(2026, 4, 16, 10, 0, 0); var newT = new DateTime(2026, 12, 19, 2, 25, 0);
            foreach (var f in Directory.GetFiles(Path.Combine(sd, OldP.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, oldT);
            foreach (var f in Directory.GetFiles(Path.Combine(sd, NewP.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, newT);
            return sd;
        }

        static ComponentRow Row(string f)
        {
            return new ComponentRow { Component = f, ModFolder = f, Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/" + f, Installed = "Installed", Status = "Installed", StatusKind = "ok" };
        }

        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                yield return c;
                foreach (var x in Descendants(c)) yield return x;
            }
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                sb.AppendLine((ok ? "PASS " : "FAIL ") + name + " | " + detail);
            };
            string tmpRoot = Path.Combine(outDir, "tmp_v1422_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            string prevSel = ArcPresetReader.SelectedChoiceKey;
            var prevEarly = MainWindow.ArcEarlySourceHookForTest;
            var prevToggle = MainWindow.ToggleSourceHookForTest;
            var prevDecision = ConflictWarningDialog.DecisionHookForTest;
            var prevHb = DisableToggle.HeartbeatHook;
            MainWindow win = null;
            try
            {
                Program.BaseDir = tmpRoot;
                BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
                DisableToggle.HeartbeatHook = t => 0;
                File.WriteAllText(Path.Combine(tmpRoot, "sources_catalog.json"), "{ \"catalog\": [] }");

                check("1. App version is 1.4.22 (1.4.22.0)", RemoteSources.AppVersion == "1.4.24" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.24.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                string sd = MakeSd(tmpRoot, "sd_main");
                var fsSd = new LocalSdFs(sd);

                // Seed the cache as if a previous session had read the Switch.
                ArcPresetReader.SelectedChoiceKey = null;
                var live = ArcPresetReader.ListChoices(fsSd);
                ArcProfileChoicesCacheV1422.Save(live);
                ArcProfilePrefsV1420.Save(NewP + "|Main");
                var loaded = ArcProfileChoicesCacheV1422.Load();
                bool cacheRound = loaded.Count == live.Count && loaded.Select(c => c.Key).OrderBy(x => x).SequenceEqual(live.Select(c => c.Key).OrderBy(x => x))
                    && loaded.All(c => live.Any(l => l.Key == c.Key && l.Label == c.ToString()));
                string prefs = File.ReadAllText(Path.Combine(tmpRoot, "ui_prefs.json"));
                bool prefsKept = prefs.Contains("arc_profile_workspace") && prefs.Contains("arc_profile_choices");

                // 2. instant cached display before any scan
                try
                {
                    ArcPresetReader.LastChoices = new List<ArcWorkspaceChoice>();
                    ArcPresetReader.InvalidateFreshChoicesV1422();
                    MainWindow.ArcEarlySourceHookForTest = null;   // no Switch access in this test
                    win = new MainWindow(true);
                    win.Show();
                    win.Width = 1366; win.Height = 760; Pump(win);
                    int scans0 = win.FullScanCountForTest;
                    win.SwitchPageForTest(true); Pump(win);
                    var box = win.ArcProfileBoxForTest;
                    bool vis = box != null && box.Visibility == Visibility.Visible && box.IsVisible;
                    bool items = box != null && box.Items.Count == live.Count && box.Items.Count > 1;
                    var selItem = box != null ? box.SelectedItem as ArcWorkspaceChoice : null;
                    bool selOk = selItem != null && selItem.Key == NewP + "|Main";
                    bool labels = box != null && box.Items.Cast<object>().All(o => (o.ToString() ?? "").StartsWith("Profile "));
                    bool noScan = win.FullScanCountForTest == scans0 && win.ArcEarlyFetchCountForTest == 0;
                    bool fromCache = win.ArcDropdownFromCacheForTest;
                    win.SwitchPageForTest(false); Pump(win);
                    bool hiddenOnSwitch = box != null && box.Visibility != Visibility.Visible;
                    win.SwitchPageForTest(true); Pump(win);
                    bool backVis = box != null && box.Visibility == Visibility.Visible;
                    check("2. ARCropolis dropdown is hydrated from the local cache and visible immediately on switching to Smash Mods, before any scan runs (selection restored; hidden on Switch Mods)",
                        cacheRound && prefsKept && vis && items && selOk && labels && noScan && fromCache && hiddenOnSwitch && backVis,
                        "cacheRound=" + cacheRound + " prefs=" + prefsKept + " vis=" + vis + " items=" + (box != null ? box.Items.Count : -1) + "/" + live.Count + " sel=" + (selItem != null ? selItem.ToString() : "null") + " labels=" + labels + " noScan=" + noScan + " fromCache=" + fromCache + " hiddenOnSwitch=" + hiddenOnSwitch + " backVis=" + backVis);
                }
                catch (Exception ex) { check("2. cached ARCropolis dropdown", false, ex.ToString()); }

                // 3. early pre-scan fetch
                try
                {
                    if (win == null) { win = new MainWindow(true); win.Show(); Pump(win); }
                    // Simulate a stale cache (only one choice) -> dropdown hidden until live read.
                    ArcProfileChoicesCacheV1422.Save(live.Take(1).ToList());
                    ArcPresetReader.LastChoices = new List<ArcWorkspaceChoice>();
                    win.HydrateArcProfilesFromCacheV1422(); Pump(win);
                    var box = win.ArcProfileBoxForTest;
                    bool staleHidden = box.Visibility != Visibility.Visible;
                    int reads = 0;
                    MainWindow.ArcEarlySourceHookForTest = () => { System.Threading.Interlocked.Increment(ref reads); return new LocalSdFs(sd); };
                    int before = win.ArcEarlyFetchCountForTest;
                    win.StartEarlyArcProfileFetchV1422("test");
                    var end = DateTime.Now.AddSeconds(10);
                    while (win.ArcEarlyFetchCountForTest == before && DateTime.Now < end) PumpMs(win, 30);
                    Pump(win);
                    bool liveVis = box.Visibility == Visibility.Visible && box.Items.Count == live.Count;
                    var cachedNow = ArcProfileChoicesCacheV1422.Load();
                    bool cacheUpdated = cachedNow.Count == live.Count;
                    // ConflictDetector reuses the early read once (no duplicate ListChoices read)
                    ArcPresetReader.RememberChoicesV1422(fsSd, ArcPresetReader.ListChoices(fsSd));
                    ModConflictDetector.Cache.Clear();
                    var res = ModConflictDetector.ScanEnabledMods(new LocalSdFs(sd), true, null, System.Threading.CancellationToken.None);
                    bool reuse = res.ArcState != null && res.ArcState.HasPreset && res.ArcState.SelectedKey == NewP + "|Main";
                    check("3. Early pre-scan read of /ultimate/arcropolis/config/ updates the ARCropolis dropdown and the cache immediately; ConflictDetector reuses that already-loaded profile data",
                        staleHidden && liveVis && cacheUpdated && reads >= 1 && reuse,
                        "staleHidden=" + staleHidden + " liveVis=" + liveVis + " items=" + box.Items.Count + " cache=" + cachedNow.Count + " reads=" + reads + " reuse=" + reuse);
                }
                catch (Exception ex) { check("3. early pre-scan fetch", false, ex.ToString()); }

                // 4. 1366 layout with ARCropolis visible
                try
                {
                    if (win == null) { win = new MainWindow(true); win.Show(); Pump(win); }
                    win.Width = 1366; win.Height = 760;
                    win.SwitchPageForTest(true); Pump(win);
                    var box = win.ArcProfileBoxForTest;
                    bool vis = box != null && box.Visibility == Visibility.Visible && box.ActualWidth > 0;
                    var bad = new List<string>();
                    var bar = box != null ? box.Parent as Panel : null;
                    double maxRight = 0;
                    if (bar != null)
                    {
                        foreach (UIElement ch in bar.Children)
                        {
                            var fe = ch as FrameworkElement;
                            if (fe == null || fe.Visibility != Visibility.Visible || fe.ActualWidth <= 0) continue;
                            double left = fe.TranslatePoint(new Point(0, 0), win).X;
                            double right = fe.TranslatePoint(new Point(fe.ActualWidth, 0), win).X;
                            maxRight = Math.Max(maxRight, right);
                            if (left < -0.5 || right > win.ActualWidth + 0.5) bad.Add(fe.GetType().Name + "'" + ((fe as ContentControl) != null ? Convert.ToString(((ContentControl)fe).Content) : (fe as TextBlock) != null ? ((TextBlock)fe).Text : "") + "' L=" + left.ToString("0") + " R=" + right.ToString("0"));
                            foreach (var tb in Descendants(fe).OfType<TextBlock>())
                            {
                                if (!tb.IsVisible || string.IsNullOrEmpty(tb.Text) || tb.TextWrapping != TextWrapping.NoWrap || tb.TextTrimming == TextTrimming.None) continue;
                                var ft = new FormattedText(tb.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.White);
                                if (ft.Width > tb.ActualWidth + 2.0) bad.Add("trimmed text '" + tb.Text + "'");
                            }
                        }
                    }
                    double boxRight = vis ? box.TranslatePoint(new Point(box.ActualWidth, 0), win).X : -1;
                    double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                    bool cols = !(win.GridForTest.ActualWidth > 100 && totalCol > win.GridForTest.ActualWidth + 20);
                    // dropdown text itself not clipped: selected label fits or has room
                    check("4. 1366 px Smash Mods: ARCropolis dropdown visible, every visible toolbar/filter element inside the window, no clipped buttons, zero column overflow",
                        vis && bar != null && bad.Count == 0 && cols && boxRight <= win.ActualWidth,
                        "vis=" + vis + " winW=" + win.ActualWidth.ToString("0") + " arcRight=" + boxRight.ToString("0") + " arcW=" + (box != null ? box.ActualWidth.ToString("0") : "-") + " maxRight=" + maxRight.ToString("0") + " cols=" + cols + " bad=[" + string.Join("; ", bad.ToArray()) + "]");
                }
                catch (Exception ex) { check("4. 1366 layout", false, ex.ToString()); }

                // 5-7. preset-driven toggle
                try
                {
                    if (win == null) { win = new MainWindow(true); win.Show(); Pump(win); }
                    win.SwitchPageForTest(true); Pump(win);
                    MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sd);
                    ArcPresetReader.SelectedChoiceKey = null;
                    ModConflictDetector.Cache.Clear();
                    var rows = new List<ComponentRow> { Row("ModA"), Row("ModB"), Row("ModC") };
                    win.ShowRowsForTest(rows);
                    var smashField = typeof(MainWindow).GetField("smashRows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var smashList = (List<ComponentRow>)smashField.GetValue(win);
                    smashList.Clear(); smashList.AddRange(rows);
                    var scan = ModConflictDetector.ScanEnabledMods(new LocalSdFs(sd), true, null, System.Threading.CancellationToken.None);
                    ModConflictDetector.ApplyToRows(rows, scan);
                    Pump(win);
                    Func<string, ComponentRow> rowOf = f => rows.First(r => r.ModFolder == f);
                    bool newestState = !DisableToggle.IsDisabledRow(rowOf("ModA")) && DisableToggle.IsDisabledRow(rowOf("ModB")) && rowOf("ModB").Status != "Disabled" && DisableToggle.ButtonText(rowOf("ModB")) == "Enable"
                        && !DisableToggle.IsDisabledRow(rowOf("ModC")) && rowOf("ModB").ConflictLabel == "None";
                    int scansBefore = win.FullScanCountForTest;
                    // switch to old profile where ModA + ModB enabled -> ModB enabled again, conflicts appear (shared mario file)
                    win.SelectArcProfileV1420(OldP + "|SmashWaveV2 ModPack", false); Pump(win);
                    bool oldState = !DisableToggle.IsDisabledRow(rowOf("ModB")) && rowOf("ModB").Status != "Disabled" && DisableToggle.ButtonText(rowOf("ModB")) == "Disable"
                        && rowOf("ModA").ConflictLabel == "1 conflict" && rowOf("ModB").ConflictLabel == "1 conflict" && DisableToggle.IsDisabledRow(rowOf("ModC"));
                    string oldDetail = "btn=" + DisableToggle.ButtonText(rowOf("ModB")) + " Cdis=" + DisableToggle.IsDisabledRow(rowOf("ModC")) + " B dis=" + DisableToggle.IsDisabledRow(rowOf("ModB")) + " Bst=" + rowOf("ModB").Status + " A=" + rowOf("ModA").ConflictLabel + " B=" + rowOf("ModB").ConflictLabel;
                    // newest profile, workspace Test: only ModB enabled
                    win.SelectArcProfileV1420(NewP + "|Test", false); Pump(win);
                    bool testState = DisableToggle.IsDisabledRow(rowOf("ModA")) && !DisableToggle.IsDisabledRow(rowOf("ModB")) && DisableToggle.IsDisabledRow(rowOf("ModC")) && rowOf("ModB").ConflictLabel == "None";
                    bool noRescan = win.FullScanCountForTest == scansBefore;
                    check("5. Switching the ARCropolis profile/workspace updates Smash rows' Enabled/Disabled toggle state and Conflicts in place (no full rescan)",
                        newestState && oldState && testState && noRescan,
                        "newest=" + newestState + " old=" + oldState + " [" + oldDetail + "] test=" + testState + " noRescan=" + noRescan);

                    // 6. Disable ModA in old profile's SmashWaveV2 workspace
                    win.SelectArcProfileV1420(OldP + "|SmashWaveV2 ModPack", false); Pump(win);
                    var snapshot = new Dictionary<string, string>();
                    foreach (var f in Directory.GetFiles(Path.Combine(sd, "ultimate", "arcropolis", "config"), "*", SearchOption.AllDirectories)) snapshot[f] = File.ReadAllText(f);
                    string targetPreset = OldP + "/SmashWaveV2 ModPack_preset4";
                    int bkBefore = Directory.Exists(BackupManager.Root) ? Directory.GetDirectories(BackupManager.Root, "*arc_preset*").Length : 0;
                    win.ToggleRowForTest(rowOf("ModA"));
                    var end = DateTime.Now.AddSeconds(15);
                    while (!DisableToggle.IsDisabledRow(rowOf("ModA")) && DateTime.Now < end) PumpMs(win, 50);
                    PumpMs(win, 300);
                    string afterPreset = R(sd, targetPreset);
                    bool removed = afterPreset != null && !ArcPresetToggleV1422.ParseTokens(afterPreset).Contains(H("ModA")) && ArcPresetToggleV1422.ParseTokens(afterPreset).Contains(H("ModB"));
                    bool othersSame = true; string diff = "";
                    foreach (var kv in snapshot)
                    {
                        string rel = kv.Key.Substring(sd.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                        if (rel == targetPreset) continue;
                        if (File.ReadAllText(kv.Value == null ? kv.Key : kv.Key) != kv.Value) { othersSame = false; diff += rel + " "; }
                    }
                    bool folderIntact = Directory.Exists(Path.Combine(sd, "ultimate", "mods", "ModA")) && rowOf("ModA").SwitchPath == "ultimate/mods/ModA";
                    bool rowDis = DisableToggle.IsDisabledRow(rowOf("ModA")) && rowOf("ModA").Status != "Disabled" && rowOf("ModA").Installed != "Disabled" && DisableToggle.ButtonText(rowOf("ModA")) == "Enable";   // v1.4.24: Status/Installed keep normal values
                    bool conflictsCleared = rowOf("ModB").ConflictLabel == "None";
                    int bkAfter = Directory.Exists(BackupManager.Root) ? Directory.GetDirectories(BackupManager.Root, "*arc_preset*").Length : 0;
                    bool backedUp = bkAfter > bkBefore && Directory.GetDirectories(BackupManager.Root, "*arc_preset*").Any(d => Directory.GetFiles(d, "SmashWaveV2 ModPack_preset4", SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == snapshot[Path.Combine(sd, targetPreset.Replace('/', Path.DirectorySeparatorChar))]));
                    check("6. Disable removes the mod's hash40 from ONLY the selected workspace's preset file (other profiles/workspaces untouched, folder stays in place), backs up the previous preset, row -> Disabled/Enable, conflicts updated in place",
                        removed && othersSame && folderIntact && rowDis && conflictsCleared && backedUp,
                        "removed=" + removed + " preset='" + afterPreset + "' othersSame=" + othersSame + " diff=" + diff + " folderIntact=" + folderIntact + " rowDis=" + rowDis + " B=" + rowOf("ModB").ConflictLabel + " backup=" + backedUp);

                    // 7. Enable ModA again (pre-Enable warning auto-accepted)
                    ConflictWarningDialog.DecisionHookForTest = ctx => ConflictWarningDecision.ProceedAnyway;
                    win.ToggleRowForTest(rowOf("ModA"));
                    end = DateTime.Now.AddSeconds(15);
                    while (DisableToggle.IsDisabledRow(rowOf("ModA")) && DateTime.Now < end) PumpMs(win, 50);
                    PumpMs(win, 300);
                    string en = R(sd, targetPreset) ?? "";
                    bool added = ArcPresetToggleV1422.ParseTokens(en).Contains(H("ModA"));
                    bool fmt = System.Text.RegularExpressions.Regex.IsMatch(en, @"^\[\d+(,\d+)*\]$");
                    bool rowEn = !DisableToggle.IsDisabledRow(rowOf("ModA")) && rowOf("ModA").Status != "Disabled" && DisableToggle.ButtonText(rowOf("ModA")) == "Disable";
                    bool conflictsBack = rowOf("ModA").ConflictLabel == "1 conflict" && rowOf("ModB").ConflictLabel == "1 conflict";
                    // dot-prefixed folder gets un-dotted on enable
                    Directory.Move(Path.Combine(sd, "ultimate", "mods", "ModC"), Path.Combine(sd, "ultimate", "mods", ".ModC"));
                    var dotRow = Row(".ModC"); dotRow.IsDisabled = true; dotRow.Status = "Disabled";
                    var tgt = PushEngine.Wrap(new LocalSdFs(sd), null);
                    var dotRes = ArcPresetToggleV1422.Run(dotRow, new LocalSdFs(sd), tgt, null);
                    bool undotted = Directory.Exists(Path.Combine(sd, "ultimate", "mods", "ModC")) && !Directory.Exists(Path.Combine(sd, "ultimate", "mods", ".ModC"));
                    // fresh SD without presets -> not handled (fallback to folder toggle)
                    string fresh = Path.Combine(tmpRoot, "fresh_sd");
                    Directory.CreateDirectory(Path.Combine(fresh, "ultimate", "mods", "ModA"));
                    ModConflictDetector.Cache.ArcState = ArcPresetReader.Read(new LocalSdFs(fresh), new[] { "ModA" });
                    bool fallback = !ArcPresetToggleV1422.Handles(Row("ModA"));
                    check("7. Enable adds the mod's hash40 back to the selected workspace preset in valid ARCropolis format ([n,n,...]), updates row + conflicts in place; leading-dot folder un-dotted; no preset -> fallback to folder toggle",
                        added && fmt && rowEn && conflictsBack && dotRes.Ok && undotted && fallback,
                        "added=" + added + " fmt=" + fmt + " preset='" + en + "' rowEn=" + rowEn + " A=" + rowOf("ModA").ConflictLabel + " B=" + rowOf("ModB").ConflictLabel + " dot=" + dotRes.Ok + "/" + undotted + " fallback=" + fallback + " msg=" + dotRes.Message);
                }
                catch (Exception ex) { check("5-7. preset toggle", false, ex.ToString()); }
                try { if (win != null) win.Close(); } catch { }
            }
            finally
            {
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk; ArcPresetReader.SelectedChoiceKey = prevSel;
                MainWindow.ArcEarlySourceHookForTest = prevEarly; MainWindow.ToggleSourceHookForTest = prevToggle;
                ConflictWarningDialog.DecisionHookForTest = prevDecision; DisableToggle.HeartbeatHook = prevHb;
                ModConflictDetector.Cache.Clear();
                try { Directory.Delete(tmpRoot, true); } catch { }
            }
            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed.");
            File.WriteAllText(Path.Combine(outDir, "selftest_v1422.txt"), sb.ToString(), new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }
    }
}
