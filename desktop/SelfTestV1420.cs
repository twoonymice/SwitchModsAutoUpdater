// v1.4.20 self-test suite:
//  1. App version is 1.4.20 (1.4.20.0)
//  2. 3-state left-click sort cycle: click 1 primary, click 2 reverse, click 3 resets to default order (arrow removed)
//  3. Switching columns mid-cycle starts at click 1 on the new column
//  4. State-first sorting (Unknown / Incompatible compatibility on top, Unknown online risk on top)
//  5. Right-click header menus: items exist per column on both pages and trigger filter / sort / reset; dropdown stays in sync
//  6. Tooltips + Conflicts column only on Smash Mods + mod list transparency (~10% more transparent)
//  7. Collapsible category headers: collapse hides rows, expand restores, state kept across in-place updates / sorts / filters
//  8. Category bulk auto-link: candidate selection (only high confidence pre-checked), review dialog banner + open buttons
//  9. Bulk link backup created before links are written; checked links saved and rows get browser URLs in place
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1420
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            Dispatcher.PushFrame(frame);
            w.UpdateLayout();
        }

        static void PumpMs(Window w, int ms)
        {
            var end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end) { Pump(w); System.Threading.Thread.Sleep(20); }
        }

        static ComponentRow R(string name, string safety, string compat, string status, string kind, string cat = "Sysmodule")
        {
            return new ComponentRow { Component = name, SafetyLevel = safety, SafetyLabel = safety == "unsafe" ? "High" : safety == "caution" ? "Caution" : safety == "safe" ? "Low" : "Unknown", Compat = compat, Status = status, StatusKind = kind, Installed = "1.0.0", Latest = "1.0.0", Category = cat, ConflictLabel = "None" };
        }

        static string Names(IEnumerable<string> n) { return string.Join(",", n.ToArray()); }

        static byte AlphaOf(Brush b) { var s = b as SolidColorBrush; return s != null ? s.Color.A : (byte)255; }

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

            check("1. App version is 1.4.20 (1.4.20.0)",
                RemoteSources.AppVersion == "1.4.21" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.21.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            string prevBase = Program.BaseDir;
            string prevBk = BackupManager.RootOverride;
            string prevCustom = SourceLinks.CustomPathOverride;
            string tmpRoot = Path.Combine(Path.GetTempPath(), "sua_test_v1420_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpRoot);
            Program.BaseDir = tmpRoot;
            BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
            SourceLinks.CustomPathOverride = Path.Combine(tmpRoot, "custom_sources.json");
            MainWindow win = null;
            try
            {
                // 4. state-first sorting (pure)
                var comp = new List<ComponentRow> {
                    R("okA", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok"),
                    R("unkB", "safe", "Verify FW 23.6.0 compatibility before updating", "Up to date", "ok"),
                    R("badC", "safe", "Incompatible with current firmware", "Up to date", "ok"),
                    R("okD", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok"),
                    R("unkE", "safe", "—", "Up to date", "ok") };
                string cu = Names(ColumnSortV1420.SortTop(comp, ColumnSortV1419.Compat, ColumnSortV1420.TopUnknown).Select(r => r.Component));
                string ci = Names(ColumnSortV1420.SortTop(comp, ColumnSortV1419.Compat, ColumnSortV1420.TopIncompatible).Select(r => r.Component));
                var risk = new List<ComponentRow> { R("safe", "safe", "", "", "ok"), R("unknown", "unknown", "", "", "ok"), R("caution", "caution", "", "", "ok"), R("unsafe", "unsafe", "", "", "ok"), R("unknown2", "", "", "", "ok") };
                string ru = Names(ColumnSortV1420.SortTop(risk, ColumnSortV1419.Safety, ColumnSortV1420.TopUnknown).Select(r => r.Component));
                check("4. State-first sorting: Unknown Compatibility on top, Incompatible on top, Unknown online risk / Wi-Fi on top (stable within groups)",
                    cu == "unkB,unkE,okA,okD,badC" && ci == "badC,okA,okD,unkB,unkE" && ru == "unknown,unknown2,unsafe,caution,safe",
                    "compatUnknownFirst=" + cu + " compatIncompatFirst=" + ci + " riskUnknownFirst=" + ru);

                win = new MainWindow();
                win.Show();
                Pump(win);
                win.Width = 1366; win.Height = 760; Pump(win);

                // 2 & 3. 3-state cycle on both pages
                var cyc = new List<string>(); bool cycOk = true, switchOk = true;
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    win.ClearSortV1419();
                    string cat = smash ? "Smash Plugin" : "Sysmodule";
                    var rows = new List<ComponentRow> {
                        R("Zeta", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok", cat),
                        R("alpha", "unsafe", "Verify FW compatibility", "Update available", "update", cat),
                        R("Mid", "caution", "Incompatible with current firmware", "Up to date", "ok", cat),
                        R("beta", "unknown", "Compatible (FW 23.6.0)", "Up to date", "ok", cat) };
                    win.SetRowsForTest(rows); Pump(win);
                    win.ClearSearchForTest(); Pump(win);
                    string def = Names(win.DisplayedRowNamesForTest());
                    win.ClickSortForTest(ColumnSortV1419.Component); Pump(win);
                    string c1 = Names(win.DisplayedRowNamesForTest()); string k1 = win.SortKeyForTest; bool f1 = win.SortFlippedForTest;
                    string h1 = string.Join("|", win.HeaderTextsForTest().ToArray());
                    win.ClickSortForTest(ColumnSortV1419.Component); Pump(win);
                    string c2 = Names(win.DisplayedRowNamesForTest()); bool f2 = win.SortFlippedForTest;
                    string h2 = string.Join("|", win.HeaderTextsForTest().ToArray());
                    win.ClickSortForTest(ColumnSortV1419.Component); Pump(win);
                    string c3 = Names(win.DisplayedRowNamesForTest()); string k3 = win.SortKeyForTest;
                    string h3 = string.Join("|", win.HeaderTextsForTest().ToArray());
                    bool ok = c1 == "alpha,beta,Mid,Zeta" && k1 == "component" && !f1 && h1.Contains("Component ▲")
                        && c2 == "Zeta,Mid,beta,alpha" && f2 && h2.Contains("Component ▼")
                        && c3 == def && k3 == null && !h3.Contains("▲") && !h3.Contains("▼");
                    if (!ok) cycOk = false;

                    // risk column 3-state
                    win.ClickSortForTest(ColumnSortV1419.Safety);
                    string s1 = Names(win.DisplayedRowNamesForTest());
                    win.ClickSortForTest(ColumnSortV1419.Safety);
                    string s2 = Names(win.DisplayedRowNamesForTest());
                    win.ClickSortForTest(ColumnSortV1419.Safety);
                    string s3 = Names(win.DisplayedRowNamesForTest());
                    bool rok = s1 == "alpha,Mid,beta,Zeta" && s2 == "Zeta,beta,Mid,alpha" && s3 == def && win.SortKeyForTest == null;
                    if (!rok) cycOk = false;
                    cyc.Add((smash ? "Smash" : "Switch") + ": default=" + def + " c1=" + c1 + " c2=" + c2 + " c3=" + c3 + " risk=" + s1 + "/" + s2 + "/" + s3);

                    // 3. switch columns mid-cycle
                    win.ClearSortV1419();
                    win.ClickSortForTest(ColumnSortV1419.Component);   // comp click 1
                    win.ClickSortForTest(ColumnSortV1419.Component);   // comp click 2 (reverse)
                    win.ClickSortForTest(ColumnSortV1419.Safety);      // new column -> click 1
                    bool sw1 = win.SortKeyForTest == "safety" && !win.SortFlippedForTest && Names(win.DisplayedRowNamesForTest()) == "alpha,Mid,beta,Zeta";
                    win.ClickSortForTest(ColumnSortV1419.Component);   // back to component -> click 1 again (not reset)
                    bool sw2 = win.SortKeyForTest == "component" && !win.SortFlippedForTest && Names(win.DisplayedRowNamesForTest()) == "alpha,beta,Mid,Zeta";
                    win.ClickSortForTest(ColumnSortV1419.Component);
                    win.ClickSortForTest(ColumnSortV1419.Component);
                    bool sw3 = win.SortKeyForTest == null;
                    win.ClickSortForTest(ColumnSortV1419.Component);
                    bool sw4 = win.SortKeyForTest == "component" && !win.SortFlippedForTest;
                    if (!(sw1 && sw2 && sw3 && sw4)) switchOk = false;
                    cyc[cyc.Count - 1] += " switch=" + sw1 + "," + sw2 + "," + sw3 + "," + sw4;
                    win.ClearSortV1419();
                }
                check("2. 3-state left-click cycle on both pages: click 1 primary (▲/▼), click 2 reverse, click 3 resets active sort to null and restores default row order (arrow removed)",
                    cycOk, string.Join(" || ", cyc.ToArray()));
                check("3. Switching columns mid-cycle starts at click 1 (primary) on the new column; after a reset the next click starts at click 1",
                    switchOk, string.Join(" || ", cyc.ToArray()));

                // 5. right-click header menus
                var menuNotes = new List<string>(); bool menuOk = true;
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    win.ClearSortV1419(); win.ClearSearchForTest();
                    string cat = smash ? "Smash Plugin" : "Sysmodule";
                    var rows = new List<ComponentRow> {
                        R("Zeta", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok", cat),
                        R("alpha", "unsafe", "Verify FW compatibility", "Update available", "update", cat),
                        R("Mid", "caution", "Incompatible with current firmware", "Up to date", "ok", cat),
                        R("beta", "unknown", "Compatible (FW 23.6.0)", "Disabled", "disabled", cat) };
                    rows[3].IsDisabled = true;
                    if (smash) { rows[0].ConflictCount = 3; rows[0].ConflictLevel = "conflict"; rows[0].ConflictLabel = "3 conflicts"; }
                    win.SetRowsForTest(rows); Pump(win);

                    var menus = win.HeaderMenusForTest;
                    int sortableWithMenu = menus.Count;
                    bool dark = menus.Values.All(m => AlphaOf(m.Background) == 255 && ((SolidColorBrush)m.Background).Color.R < 0x40);

                    var compatL = win.HeaderMenuLabelsForTest(ColumnSortV1419.Compat);
                    var safeL = win.HeaderMenuLabelsForTest(ColumnSortV1419.Safety);
                    var statL = win.HeaderMenuLabelsForTest(ColumnSortV1419.Status);
                    var compL = win.HeaderMenuLabelsForTest(ColumnSortV1419.Component);
                    var confL = win.HeaderMenuLabelsForTest(ColumnSortV1419.Conflicts);
                    bool compatOk = new[] { "Filter: Show All", "Filter: Compatible", "Filter: Unknown Compatibility", "Filter: Incompatible", "Sort: Compatible First", "Sort: Unknown First", "Sort: Incompatible First", "Reset Sort" }.All(compatL.Contains);
                    bool safeOk = smash
                        ? new[] { "Filter: Show All", "Filter: Wi-Fi Unsafe / Offline", "Filter: Wi-Fi Caution", "Filter: Wi-Fi Unknown", "Filter: Wi-Fi Safe", "Sort: Unsafe → Safe", "Sort: Safe → Unsafe", "Sort: Unknown First", "Reset Sort" }.All(safeL.Contains)
                        : new[] { "Filter: Show All", "Filter: High / Offline", "Filter: Caution", "Filter: Unknown", "Filter: Low", "Sort: High → Low", "Sort: Low → High", "Sort: Unknown First", "Reset Sort" }.All(safeL.Contains);
                    bool statOk = new[] { "Filter: Show All", "Filter: Updates Available", "Filter: Disabled", "Filter: Unmatched / Unknown", "Filter: Installed / Up to Date", "Reset Sort" }.All(statL.Contains);
                    bool compOk = compL.Contains("Sort: A → Z") && compL.Contains("Sort: Z → A") && compL.Contains("Reset to Default Order");
                    bool confOk = !smash || new[] { "Filter: Show All", "Filter: Has Conflicts", "Sort: Most Conflicts First", "Sort: Least First", "Reset Sort" }.All(confL.Contains);

                    // actions
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Compat, "Filter: Unknown Compatibility"); Pump(win);
                    bool fUnknown = win.StatusFilterValueForTest == "Unknown Compatibility" && Equals(win.StatusFilterBoxForTest.SelectedItem, "Unknown Compatibility")
                        && Names(win.DisplayedRowNamesForTest()) == "alpha";
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Safety, smash ? "Filter: Wi-Fi Safe" : "Filter: Low"); Pump(win);
                    bool fSafe = win.StatusFilterValueForTest == (smash ? "Wi-Fi Safe" : "Online Risk: Low") && Names(win.DisplayedRowNamesForTest()) == "Zeta";
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Status, "Filter: Show All"); Pump(win);
                    bool fAll = win.StatusFilterValueForTest == "All" && win.DisplayedRowNamesForTest().Count == 4;

                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Compat, "Sort: Unknown First"); Pump(win);
                    string su = Names(win.DisplayedRowNamesForTest());
                    bool sUnknown = su == "alpha,Zeta,beta,Mid" && win.SortTopStateForTest == "unknown";
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Compat, "Sort: Incompatible First"); Pump(win);
                    string si = Names(win.DisplayedRowNamesForTest());
                    bool sIncompat = si == "Mid,Zeta,beta,alpha";
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Safety, "Sort: Unknown First"); Pump(win);
                    string sru = Names(win.DisplayedRowNamesForTest());
                    bool sRiskUnknown = sru == "beta,alpha,Mid,Zeta";
                    // left-click after a state-first sort reverses, next resets
                    win.ClickSortForTest(ColumnSortV1419.Safety); Pump(win);
                    bool afterTop = win.SortKeyForTest == "safety" && win.SortFlippedForTest && win.SortTopStateForTest == null;
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Component, "Sort: Z → A"); Pump(win);
                    bool rev = Names(win.DisplayedRowNamesForTest()) == "Zeta,Mid,beta,alpha";
                    win.ClickHeaderMenuItemForTest(ColumnSortV1419.Compat, "Reset Sort"); Pump(win);
                    string hs = string.Join("|", win.HeaderTextsForTest().ToArray());
                    bool reset = win.SortKeyForTest == null && !hs.Contains("▲") && !hs.Contains("▼");

                    bool ok = sortableWithMenu >= 7 && dark && compatOk && safeOk && statOk && compOk && confOk && fUnknown && fSafe && fAll && sUnknown && sIncompat && sRiskUnknown && afterTop && rev && reset;
                    if (!ok) menuOk = false;
                    menuNotes.Add((smash ? "Smash" : "Switch") + ": menus=" + sortableWithMenu + " dark=" + dark + " compat=[" + string.Join(";", compatL.ToArray()) + "] safe=[" + string.Join(";", safeL.ToArray()) + "] status=[" + string.Join(";", statL.ToArray()) + "] comp=[" + string.Join(";", compL.ToArray()) + "] conf=[" + string.Join(";", confL.ToArray()) + "]"
                        + " fUnknown=" + fUnknown + " fSafe=" + fSafe + " fAll=" + fAll + " unknownFirst=" + su + " incompatFirst=" + si + " riskUnknownFirst=" + sru + " afterTop=" + afterTop + " rev=" + rev + " reset=" + reset);
                    win.ClearSortV1419(); win.ClearSearchForTest(); Pump(win);
                }
                check("5. Right-click dark header menus on both pages list the column's filter / sort / state-first / reset items and trigger them (filter synced with top dropdown, state-first sorts, reset)",
                    menuOk, string.Join(" || ", menuNotes.ToArray()));

                // 6. tooltips, conflicts column visibility, transparency
                var tipNotes = new List<string>(); bool tipOk = true, confVisOk = true;
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    var keys = win.SortKeysForTest;
                    bool tips = keys.Keys.All(c => c.HeaderStyle != null && c.HeaderStyle.Setters.OfType<Setter>().Any(st => st.Property == FrameworkElement.ToolTipProperty && Convert.ToString(st.Value) == HeaderSortMenuV1420.Tooltip)
                        || (c.HeaderStyle != null && c.HeaderStyle.BasedOn != null));
                    bool ctx = keys.Keys.All(c => win.HeaderMenusForTest.ContainsKey(c));
                    var visHeaders = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Select(c => Convert.ToString(c.Header).Replace(" ▲", "").Replace(" ▼", "")).ToList();
                    bool confVis = smash ? visHeaders.Contains("Conflicts") : !visHeaders.Contains("Conflicts");
                    if (!(tips && ctx)) tipOk = false;
                    if (!confVis) confVisOk = false;
                    tipNotes.Add((smash ? "Smash" : "Switch") + ": tips=" + tips + " ctx=" + ctx + " visibleHeaders=" + string.Join(",", visHeaders.ToArray()));
                }
                byte aBg = AlphaOf(win.GridForTest.Background), aRow = AlphaOf(win.GridForTest.RowBackground), aAlt = AlphaOf(win.GridForTest.AlternatingRowBackground);
                bool alphaOk = aBg == 120 && aRow == 120 && aAlt == 90;
                check("6. Sortable header tooltip says 'Click to sort (3rd click resets) · Right-click for filter & sort menu', every sortable header has the right-click menu, Conflicts column visible only on Smash Mods, mod list alpha TableBg 145->120 and TableAltBg 115->90",
                    tipOk && confVisOk && alphaOk, string.Join(" || ", tipNotes.ToArray()) + " alpha bg=" + aBg + " row=" + aRow + " alt=" + aAlt + " tip='" + HeaderSortMenuV1420.Tooltip + "'");

                // 7. collapsible categories
                var catNotes = new List<string>(); bool catOk = true;
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    win.ClearSortV1419(); win.ClearSearchForTest();
                    var rows = new List<ComponentRow>();
                    if (smash)
                    {
                        rows.Add(R("Skin A", "safe", "", "Up to date", "ok", "Cosmetic Mod"));
                        rows.Add(R("Skin B", "safe", "", "Up to date", "ok", "Cosmetic Mod"));
                        rows.Add(R("Plugin X", "safe", "", "Up to date", "ok", "Smash Plugin"));
                        rows.Add(R("Plugin Y", "safe", "", "Up to date", "ok", "Smash Plugin"));
                    }
                    else
                    {
                        rows.Add(R("sys-a", "safe", "", "Up to date", "ok", "Sysmodule"));
                        rows.Add(R("sys-b", "safe", "", "Up to date", "ok", "Sysmodule"));
                        rows.Add(R("hb-a.nro", "safe", "", "Up to date", "ok", "Homebrew App"));
                        rows.Add(R("hb-b.nro", "safe", "", "Up to date", "ok", "Homebrew App"));
                    }
                    rows[1].ActionLabel = "Link Source…";
                    win.SetRowsForTest(rows); PumpMs(win, 200);
                    var groups = win.GroupNamesForTest();
                    string g0 = groups.FirstOrDefault() ?? "";
                    string g1 = groups.Skip(1).FirstOrDefault() ?? "";
                    bool grouped = groups.Count >= 2;
                    bool initExpanded = win.GroupRowsVisibleForTest(g0) && win.GroupChevronForTest(g0) == "▾";
                    win.ToggleCategoryV1420(g0); PumpMs(win, 150);
                    bool collapsed = !win.GroupRowsVisibleForTest(g0) && win.GroupChevronForTest(g0) == "▸" && win.GroupRowsVisibleForTest(g1);
                    // in-place row update (toggle/link style) keeps collapse
                    rows[0].Status = "Update available"; rows[0].StatusKind = "update";
                    win.SetRowsForTest(rows.ToList()); PumpMs(win, 200);
                    bool keptInPlace = win.IsCategoryCollapsedV1420(g0) && !win.GroupRowsVisibleForTest(g0);
                    win.ClickSortForTest(ColumnSortV1419.Component); PumpMs(win, 150);
                    bool keptSort = !win.GroupRowsVisibleForTest(g0);
                    win.SetSearchForTest("a", "All"); PumpMs(win, 150);
                    bool keptFilter = !win.GroupRowsVisibleForTest(g0);
                    win.ClearSearchForTest(); win.ClearSortV1419(); PumpMs(win, 150);
                    win.ToggleCategoryV1420(g0); PumpMs(win, 150);
                    bool expanded = win.GroupRowsVisibleForTest(g0) && win.GroupChevronForTest(g0) == "▾";
                    string gUnl = rows[1].Section, gLinked = rows[2].Section;
                    var bb = win.GroupBulkButtonForTest(gLinked);
                    var bb0 = win.GroupBulkButtonForTest(gUnl);
                    // the group holding rows[1] (unlinked) -> button visible "Link Unlinked (1)…"; the other group has none
                    string btnText = bb0 != null ? Convert.ToString(bb0.Content) : "(none)";
                    bool btnOk = bb0 != null && bb0.Visibility == Visibility.Visible && btnText == "Link Unlinked (1)…" && (bb == null || bb.Visibility == Visibility.Collapsed);
                    if (!(grouped && initExpanded && collapsed && keptInPlace && keptSort && keptFilter && expanded && btnOk)) catOk = false;
                    catNotes.Add((smash ? "Smash" : "Switch") + ": groups=" + string.Join(",", groups.ToArray()) + " init=" + initExpanded + " collapsed=" + collapsed + " keptInPlace=" + keptInPlace + " keptSort=" + keptSort + " keptFilter=" + keptFilter + " expanded=" + expanded + " btn='" + btnText + "' btnOk=" + btnOk);
                }
                check("7. Collapsible category headers on both pages: ▾ expanded / ▸ collapsed, collapse hides that category's rows, expand restores, collapsed state kept across in-place updates, sorts and filters; 'Link Unlinked (N)…' button shown only for categories with unlinked mods",
                    catOk, string.Join(" || ", catNotes.ToArray()));

                // 8. bulk candidate selection
                var hi = R("High Mod", "safe", "", "Installed", "installed", "Cosmetic Mod"); hi.IsCosmeticMod = true; hi.ModFolder = "High Mod";
                var med = R("Medium Mod", "safe", "", "Installed", "installed", "Cosmetic Mod"); med.IsCosmeticMod = true; med.ModFolder = "Medium Mod";
                var low = R("Low Sys", "safe", "", "Installed", "installed", "Sysmodule"); low.ActionLabel = "Link Source…";
                var none = R("No Match", "safe", "", "Installed", "installed", "Sysmodule"); none.ActionLabel = "Link Source…";
                var linked = R("Linked", "safe", "", "Up to date", "ok", "Sysmodule");
                CategoryBulkLinkV1420.LookupHookForTest = r =>
                {
                    if (r == hi) return new BulkLinkCandidateV1420 { IsGameBanana = true, CandidateName = "High Mod GB", LinkTarget = "111", Url = "https://gamebanana.com/mods/111", Confidence = 96, ConfidenceLabel = "high", Gb = new GbSearchCandidate { ModId = "111", Name = "High Mod GB", ProfileUrl = "https://gamebanana.com/mods/111" } };
                    if (r == med) return new BulkLinkCandidateV1420 { IsGameBanana = true, CandidateName = "Medium GB", LinkTarget = "222", Url = "https://gamebanana.com/mods/222", Confidence = 68, ConfidenceLabel = "medium", Gb = new GbSearchCandidate { ModId = "222", Name = "Medium GB" } };
                    if (r == low) return new BulkLinkCandidateV1420 { CandidateName = "someone/low", LinkTarget = "someone/low", Url = "https://github.com/someone/low", Confidence = 40, ConfidenceLabel = "low" };
                    return new BulkLinkCandidateV1420 { Note = "No match" };
                };
                var all = new List<ComponentRow> { hi, med, low, none, linked };
                var unl = CategoryBulkLinkV1420.UnlinkedIn(all, null);
                var cands = unl.Select(r => CategoryBulkLinkV1420.Lookup(r, false)).ToList();
                bool selOk = unl.Count == 4 && cands[0].Checked && !cands[1].Checked && !cands[2].Checked && !cands[3].Checked && cands[0].HighConfidence && !cands[1].HighConfidence;
                var dlg = new BulkLinkReviewDialogV1420(win, "Cosmetic Mods", cands);
                var states = dlg.CheckedStatesForTest;
                bool dlgOk = dlg.BannerTextForTest.Contains(CategoryBulkLinkV1420.WarningText) && states.SequenceEqual(new[] { true, false, false, false })
                    && dlg.LinkButtonTextForTest == "Link Checked (1)" && dlg.OpenButtonsForTest == 3;
                dlg.SetCheckedForTest(1, true);
                bool dlgToggle = dlg.LinkButtonTextForTest == "Link Checked (2)";
                dlg.SetCheckedForTest(1, false);
                dlg.Close();
                check("8. Category bulk auto-link: only unlinked mods are looked up, only high-confidence (>=75 / GameBanana high) matches pre-checked, medium/low/no-match unchecked; review dialog shows the amber warning banner, 'Link Checked (N)' and an open-in-browser button per candidate",
                    selOk && dlgOk && dlgToggle, "unlinked=" + unl.Count + " checked=" + string.Join(",", cands.Select(c => c.Checked.ToString()).ToArray()) + " dlgStates=" + string.Join(",", states.Select(b => b.ToString()).ToArray()) + " banner=" + dlgOk + " toggle=" + dlgToggle + " openBtns=" + dlg.OpenButtonsForTest);

                // 9. backup before bulk link + saving
                File.WriteAllText(Path.Combine(tmpRoot, "gamebanana_mods.json"), "{ \"mods\": [] }");
                File.WriteAllText(Path.Combine(tmpRoot, "sources_catalog.json"), "{ \"catalog\": [] }");
                File.WriteAllText(SourceLinks.CustomPath, "{ \"sources\": [] }");
                string gbBefore = File.ReadAllText(Path.Combine(tmpRoot, "gamebanana_mods.json"));
                bool backupSeenBeforeWrite = false;
                CategoryBulkLinkV1420.GbLinkHookForTest = (folder, c) =>
                {
                    var dirs = Directory.Exists(BackupManager.Root) ? Directory.GetDirectories(BackupManager.Root, "*_bulk_link_sources*") : new string[0];
                    backupSeenBeforeWrite = dirs.Any(d => File.Exists(Path.Combine(d, "bulk_link_manifest.json")) && File.Exists(Path.Combine(d, "gamebanana_mods.json")) && File.ReadAllText(Path.Combine(d, "gamebanana_mods.json")) == gbBefore);
                    GameBananaClient.SaveSingleMapping(new GbModMapping { Folder = folder, ModId = c.ModId, Url = c.ProfileUrl, Name = c.Name });
                    return null;
                };
                int savedN = win.ApplyBulkLinksV1420(cands.Where(c => c.Checked).ToList());
                // also save the medium one explicitly (user checked it) to test GitHub custom source path
                var gh = new BulkLinkCandidateV1420 { Row = low, IsGameBanana = false, CandidateName = "someone/low", LinkTarget = "someone/low", Url = "https://github.com/someone/low", Confidence = 40 };
                int savedGh = win.ApplyBulkLinksV1420(new List<BulkLinkCandidateV1420> { gh });
                PumpMs(win, 300);
                string bkDir = win.LastBulkLinkBackupForTest;
                bool bkOk = Directory.Exists(bkDir) && File.Exists(Path.Combine(bkDir, "bulk_link_manifest.json")) && File.Exists(Path.Combine(bkDir, "sources_catalog.json")) && File.Exists(Path.Combine(bkDir, "custom_sources.json"));
                string manifest = bkOk ? File.ReadAllText(Path.Combine(bkDir, "bulk_link_manifest.json")) : "";
                var map = GameBananaClient.LoadMappings();
                bool gbSaved = map.ContainsKey("High Mod") && map["High Mod"].ModId == "111";
                bool ghSaved = SourceLinks.HasCustom(SourceLinks.RowKey(low));
                string hiUrl = BrowserLinks.UrlFor(hi);
                string lowUrl = BrowserLinks.UrlFor(low);
                bool urlOk = hiUrl == "https://gamebanana.com/mods/111" && lowUrl == "https://github.com/someone/low" && !hi.ShowLinkSource && !low.ShowLinkSource;
                int bkCount = Directory.GetDirectories(BackupManager.Root, "*_bulk_link_sources*").Length;
                check("9. Pre-bulk-link backup: timestamped backups\\*_bulk_link_sources folder with gamebanana_mods.json / sources_catalog.json / custom_sources.json copies + bulk_link_manifest.json is created BEFORE links are written; checked links saved and rows get open-in-browser URLs in place",
                    savedN == 1 && savedGh == 1 && backupSeenBeforeWrite && bkOk && manifest.Contains("Low Sys") && gbSaved && ghSaved && urlOk && bkCount == 2,
                    "saved=" + savedN + "+" + savedGh + " backupBeforeWrite=" + backupSeenBeforeWrite + " bkDir=" + bkDir + " gbSaved=" + gbSaved + " ghSaved=" + ghSaved + " hiUrl=" + hiUrl + " lowUrl=" + lowUrl + " backups=" + bkCount);

                // 10. ARCropolis profiles: newest profile's active workspace is the ground truth (never union)
                try
                {
                    string prevSel = ArcPresetReader.SelectedChoiceKey;
                    ArcPresetReader.SelectedChoiceKey = null;
                    string sd = Path.Combine(tmpRoot, "arc_multi");
                    Action<string, string> W = (rel, txt) => { string fp = Path.Combine(sd, rel.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(fp)); File.WriteAllText(fp, txt); };
                    Func<string, string> H = f => ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString();
                    foreach (var m in new[] { "ModA", "ModB" }) W("ultimate/mods/" + m + "/fighter/mario/model/body/c00/model.numdlb", "x");
                    W("ultimate/mods/ModC/fighter/fox/model/body/c00/model.numdlb", "x");
                    // Real layout from Eric's Switch: several <uid0>/<uid1> profile folders, workspace + workspace_list + preset files of decimal hash40 values.
                    string oldP = "ultimate/arcropolis/config/1152925629029493368/18249195340005580718";
                    string newP = "ultimate/arcropolis/config/1155436621845139149/14479292902640413083";
                    W(oldP + "/workspace", "SmashWaveV2 ModPack");
                    W(oldP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"SmashWaveV2 ModPack\":\"SmashWaveV2 ModPack_preset4\"}");
                    W(oldP + "/SmashWaveV2 ModPack_preset4", "[" + H("ModA") + "," + H("ModB") + "]");
                    W(oldP + "/presets", "[" + H("ModA") + "," + H("ModB") + "," + H("ModC") + "]");
                    W(oldP + "/none", "[249874392824]");
                    W(newP + "/workspace", "Main");
                    W(newP + "/workspace_list", "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset3\",\"Test\":\"Test_preset3\"}");
                    W(newP + "/Main_preset3", "[" + H("ModA") + ",\r\n" + H("ModC") + "]");   // ModB disabled in the active profile
                    W(newP + "/Test_preset3", "[" + H("ModB") + "]");
                    W(newP + "/none", "[]");
                    W(newP + "/presets", "[" + H("ModA") + "]");
                    var oldT = new DateTime(2026, 4, 16, 10, 0, 0); var newT = new DateTime(2026, 12, 19, 2, 25, 0);
                    foreach (var f in Directory.GetFiles(Path.Combine(sd, oldP.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, oldT);
                    foreach (var f in Directory.GetFiles(Path.Combine(sd, newP.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTime(f, newT);
                    var fsA = new LocalSdFs(sd);
                    var choices = ArcPresetReader.ListChoices(fsA);
                    var st = ArcPresetReader.Read(fsA, new[] { "ModA", "ModB", "ModC" });
                    bool newest = st.HasPreset && !st.IsDisabledInArc("ModA") && st.IsDisabledInArc("ModB") && !st.IsDisabledInArc("ModC") && st.SelectedKey == newP + "|Main";
                    ModConflictDetector.Cache.Clear();
                    var cres = ModConflictDetector.ScanEnabledMods(fsA, true, null, System.Threading.CancellationToken.None);
                    var crows = new List<ComponentRow> {
                        new ComponentRow { Component = "ModA", ModFolder = "ModA", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModA" },
                        new ComponentRow { Component = "ModB", ModFolder = "ModB", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ModB" } };
                    ModConflictDetector.ApplyToRows(crows, cres);
                    bool noneLbl = crows[0].ConflictLabel == "None" && crows[1].ConflictLabel == "None";
                    // pick the old profile's active workspace -> ModB enabled there -> conflict appears
                    ArcPresetReader.SelectedChoiceKey = oldP + "|SmashWaveV2 ModPack";
                    var stOld = ArcPresetReader.Read(fsA, new[] { "ModA", "ModB", "ModC" });
                    ModConflictDetector.Cache.ArcState = stOld;
                    var cres2 = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                    ModConflictDetector.ApplyToRows(crows, cres2);
                    bool oldSel = !stOld.IsDisabledInArc("ModB") && stOld.IsDisabledInArc("ModC") && crows[1].ConflictLabel == "1 conflict";
                    // newest profile, workspace "None" (empty preset []) -> everything disabled
                    ArcPresetReader.SelectedChoiceKey = newP + "|None";
                    var stNone = ArcPresetReader.Read(fsA, new[] { "ModA", "ModB", "ModC" });
                    bool noneWs = stNone.HasPreset && stNone.IsDisabledInArc("ModA") && stNone.IsDisabledInArc("ModB") && stNone.IsDisabledInArc("ModC");
                    // prefs round trip keeps compact_mode
                    File.WriteAllText(Path.Combine(tmpRoot, "ui_prefs.json"), "{\r\n  \"compact_mode\": true\r\n}\r\n");
                    ArcProfilePrefsV1420.Save(newP + "|Test");
                    bool prefOk = ArcProfilePrefsV1420.Load() == newP + "|Test" && File.ReadAllText(Path.Combine(tmpRoot, "ui_prefs.json")).Contains("\"compact_mode\": true");
                    ArcPresetReader.SelectedChoiceKey = prevSel;
                    ModConflictDetector.Cache.Clear();
                    check("10. ARCropolis: with multiple profile UID folders, conflicts use the newest profile's active workspace only (older profile where ModB is enabled is NOT unioned) so ModB shows 'None'; picking another profile/workspace recalculates; empty 'None' workspace disables all; choice saved in ui_prefs.json",
                        choices.Count == 7 && newest && noneLbl && oldSel && noneWs && prefOk,
                        "choices=" + choices.Count + " [" + string.Join("; ", choices.Select(c => c.Label).ToArray()) + "] newest=" + newest + " src=" + st.Source + " labels=" + noneLbl + " [" + crows[0].ConflictLabel + "/" + crows[1].ConflictLabel + "] oldSel=" + oldSel + " noneWs=" + noneWs + " pref=" + prefOk);
                }
                catch (Exception ex) { check("10. ARCropolis profiles", false, ex.ToString()); }

                CategoryBulkLinkV1420.LookupHookForTest = null;
                CategoryBulkLinkV1420.GbLinkHookForTest = null;
                win.Close();
            }
            catch (Exception ex) { check("UI tests 2-9", false, ex.ToString()); try { if (win != null) win.Close(); } catch { } }
            finally
            {
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk; SourceLinks.CustomPathOverride = prevCustom;
                try { Directory.Delete(tmpRoot, true); } catch { }
            }

            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed.");
            File.WriteAllText(Path.Combine(outDir, "selftest_v1420.txt"), sb.ToString(), new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }
    }
}
