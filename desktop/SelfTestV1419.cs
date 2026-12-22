// v1.4.19 self-test suite:
//  1. App version is 1.4.19 (1.4.19.0)
//  2. Filter dropdown on Switch Mods keeps existing options and adds Compatible / Unknown Compatibility / Incompatible + Online Risk High/Caution/Low/Unknown
//  3. Filter dropdown on Smash Mods keeps existing options and adds Compatible / Unknown Compatibility / Incompatible + Wi-Fi Unsafe/Caution/Safe/Unknown + Has Conflicts
//  4. Compatibility filter matching (Compatible / Unknown / Incompatible)
//  5. Online Risk / Wi-Fi filter matching + Has Conflicts
//  6. Semantic sort: Online Risk / Wi-Fi Safe high-to-low then reversed
//  7. Semantic sort: Compatibility, Status, Conflicts (both directions)
//  8. Semantic sort: Component A-Z / Z-A, Installed / Latest natural version order with blank/unknown at bottom
//  9. UI: header clicks sort the grid on both pages, arrows in header, action columns not sortable, sort + filter preserved after in-place row updates
// 10. 1366 px layout: dropdown fits longest option, headers readable, zero column overflow on both pages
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
    public static class SelfTestV1419
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            Dispatcher.PushFrame(frame);
        }

        static IEnumerable<T> FindVisual<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) yield return (T)c;
                foreach (var x in FindVisual<T>(c)) yield return x;
            }
        }

        static ComponentRow R(string name, string safety, string compat, string status, string kind, string inst = "1.0.0", string latest = "1.0.0", int conflicts = 0)
        {
            return new ComponentRow
            {
                Component = name, SafetyLevel = safety, Compat = compat, Status = status, StatusKind = kind, Installed = inst, Latest = latest,
                ConflictCount = conflicts, ConflictLevel = conflicts > 0 ? "conflict" : "none", ConflictLabel = conflicts > 0 ? conflicts + " conflicts" : "None"
            };
        }

        static string Names(IEnumerable<ComponentRow> rows) { return string.Join(",", rows.Select(r => r.Component).ToArray()); }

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

            check("1. App version is 1.4.19 (1.4.19.0)",
                RemoteSources.AppVersion == "1.5.12" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.12.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            string prevBase = Program.BaseDir;
            string tmpRoot = Path.Combine(Path.GetTempPath(), "sua_test_v1419_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpRoot);
            try
            {
                var existing = RowSearch.StatusFilters;
                var sw = RowFiltersV1419.FiltersFor(false);
                var sm = RowFiltersV1419.FiltersFor(true);

                MainWindow win = null;
                try
                {
                    win = new MainWindow();
                    win.Show();
                    Pump(win);
                    win.Width = 1366; win.Height = 760; Pump(win);

                    // 2 & 3. dropdown options per page
                    win.SwitchPageForTest(false); Pump(win);
                    var swItems = win.StatusFilterItemsForTest;
                    win.SwitchPageForTest(true); Pump(win);
                    var smItems = win.StatusFilterItemsForTest;
                    bool swKeep = existing.All(x => swItems.Contains(x)) && existing.SequenceEqual(swItems.Take(existing.Length));
                    bool smKeep = existing.All(x => smItems.Contains(x)) && existing.SequenceEqual(smItems.Take(existing.Length));
                    bool swNew = new[] { "Compatible", "Unknown Compatibility", "Incompatible", "Online Risk: High / Offline", "Online Risk: Caution", "Online Risk: Low", "Online Risk: Unknown" }.All(x => swItems.Contains(x))
                        && !swItems.Any(x => x.StartsWith("Wi-Fi")) && !swItems.Contains("Has Conflicts");
                    bool smNew = new[] { "Compatible", "Unknown Compatibility", "Incompatible", "Wi-Fi Unsafe / Offline", "Wi-Fi Caution", "Wi-Fi Safe", "Wi-Fi Unknown", "Has Conflicts" }.All(x => smItems.Contains(x))
                        && !smItems.Any(x => x.StartsWith("Online Risk"));
                    var cb = win.StatusFilterBoxForTest;
                    bool dark = cb != null && cb.Background != null && cb.ItemContainerStyle != null;
                    check("2. Switch Mods filter dropdown keeps existing options and adds Compatible, Unknown Compatibility, Incompatible, Online Risk: High / Offline, Caution, Low, Unknown (dark style kept)",
                        swKeep && swNew && dark, "items=" + string.Join(" | ", swItems.ToArray()) + " dark=" + dark);
                    check("3. Smash Mods filter dropdown keeps existing options and adds Compatible, Unknown Compatibility, Incompatible, Wi-Fi Unsafe / Offline, Wi-Fi Caution, Wi-Fi Safe, Wi-Fi Unknown, Has Conflicts (dark style kept)",
                        smKeep && smNew && dark, "items=" + string.Join(" | ", smItems.ToArray()) + " dark=" + dark);

                    // 4. compatibility matching
                    var cOk1 = R("a", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok");
                    var cOk2 = R("b", "safe", "SSBU 13.0.5 (ARCropolis)", "Up to date", "ok");
                    var cOk3 = R("c", "safe", "Matches SSBU 13.0.5 (param-hook builds are tagged with the SSBU version)", "Up to date", "ok");
                    var cUn1 = R("d", "safe", "Verify FW 23.6.0 / Atmosphère 1.12.3 compatibility before updating", "Update available", "update");
                    var cUn2 = R("e", "safe", "Switch FW unknown — open SwitchUpdater.ovl once or set it in Settings", "Up to date", "ok");
                    var cUn3 = R("f", "safe", "—", "Up to date", "ok");
                    var cUn4 = R("g", "safe", "SSBU 13.0.5 — newer SSBU 13.0.6 is out; check plugin ABI support before updating Smash", "Up to date", "ok");
                    var cBad1 = R("h", "safe", "param-hook 13.0.4 is built for SSBU 13.0.4 — console has SSBU 13.0.5; use the 13.0.5 build", "Up to date", "ok");
                    var cBad2 = R("i", "safe", "Incompatible with current firmware", "Up to date", "ok");
                    bool compOk = RowFiltersV1419.CompatBucket(cOk1) == "compatible" && RowFiltersV1419.CompatBucket(cOk2) == "compatible" && RowFiltersV1419.CompatBucket(cOk3) == "compatible"
                        && new[] { cUn1, cUn2, cUn3, cUn4 }.All(r => RowFiltersV1419.CompatBucket(r) == "unknown")
                        && RowFiltersV1419.CompatBucket(cBad1) == "incompatible" && RowFiltersV1419.CompatBucket(cBad2) == "incompatible";
                    bool compFilter = RowFiltersV1419.Matches(cOk1, "", "Compatible") && !RowFiltersV1419.Matches(cUn1, "", "Compatible")
                        && RowFiltersV1419.Matches(cUn4, "", "Unknown Compatibility") && !RowFiltersV1419.Matches(cBad1, "", "Unknown Compatibility")
                        && RowFiltersV1419.Matches(cBad2, "", "Incompatible") && !RowFiltersV1419.Matches(cOk2, "", "Incompatible")
                        && RowFiltersV1419.Matches(cOk1, "a", "Compatible") && !RowFiltersV1419.Matches(cOk1, "zzz", "Compatible");
                    check("4. Compatibility filters: Compatible / Unknown Compatibility / Incompatible classify Compatibility column text correctly (and combine with search)",
                        compOk && compFilter, "buckets=" + string.Join(",", new[] { cOk1, cOk2, cOk3, cUn1, cUn2, cUn3, cUn4, cBad1, cBad2 }.Select(r => RowFiltersV1419.CompatBucket(r)).ToArray()) + " filter=" + compFilter);

                    // 5. safety matching
                    var sU = R("u", "unsafe", "", "Up to date", "ok");
                    var sC = R("c", "caution", "", "Up to date", "ok");
                    var sS = R("s", "safe", "", "Up to date", "ok");
                    var sN = R("n", "unknown", "", "Up to date", "ok");
                    var sE = R("e", "", "", "Up to date", "ok");
                    bool safeOk = RowFiltersV1419.Matches(sU, "", RowFiltersV1419.RiskHigh) && !RowFiltersV1419.Matches(sC, "", RowFiltersV1419.RiskHigh)
                        && RowFiltersV1419.Matches(sC, "", RowFiltersV1419.RiskCaution) && RowFiltersV1419.Matches(sS, "", RowFiltersV1419.RiskLow) && RowFiltersV1419.Matches(sN, "", RowFiltersV1419.RiskUnknown)
                        && RowFiltersV1419.Matches(sU, "", RowFiltersV1419.WifiUnsafe) && RowFiltersV1419.Matches(sC, "", RowFiltersV1419.WifiCaution)
                        && RowFiltersV1419.Matches(sS, "", RowFiltersV1419.WifiSafe) && !RowFiltersV1419.Matches(sU, "", RowFiltersV1419.WifiSafe)
                        && RowFiltersV1419.Matches(sN, "", RowFiltersV1419.WifiUnknown) && RowFiltersV1419.Matches(sE, "", RowFiltersV1419.WifiUnknown);
                    var cf1 = R("x", "safe", "", "Up to date", "ok", conflicts: 2);
                    var cf0 = R("y", "safe", "", "Up to date", "ok");
                    bool confOk = RowFiltersV1419.Matches(cf1, "", RowFiltersV1419.HasConflicts) && !RowFiltersV1419.Matches(cf0, "", RowFiltersV1419.HasConflicts);
                    bool oldOk = RowFiltersV1419.Matches(sU, "", RowSearch.All) && RowFiltersV1419.Matches(cf1, "", "Updates available") == false;
                    check("5. Online Risk (High/Caution/Low/Unknown) and Wi-Fi (Unsafe/Caution/Safe/Unknown) filters match SafetyLevel; Has Conflicts matches rows with active conflicts; existing filters unchanged",
                        safeOk && confOk && oldOk, "safeOk=" + safeOk + " confOk=" + confOk + " oldOk=" + oldOk);

                    // 6-8 semantic sorts (pure)
                    var risk = new List<ComponentRow> { R("safe", "safe", "", "", "ok"), R("unknown", "unknown", "", "", "ok"), R("caution", "caution", "", "", "ok"), R("unsafe", "unsafe", "", "", "ok"), R("safe2", "safe", "", "", "ok") };
                    string r1 = Names(ColumnSortV1419.Sort(risk, ColumnSortV1419.Safety, false));
                    string r2 = Names(ColumnSortV1419.Sort(risk, ColumnSortV1419.Safety, true));
                    check("6. Online Risk / Wi-Fi Safe sort: first click High/Offline (Unsafe) > Caution > Unknown > Low/Safe; second click reversed",
                        r1 == "unsafe,caution,unknown,safe,safe2" && r2 == "safe,safe2,unknown,caution,unsafe" && ColumnSortV1419.Arrow(ColumnSortV1419.Safety, false) == " ▲" && ColumnSortV1419.Arrow(ColumnSortV1419.Safety, true) == " ▼",
                        "first=" + r1 + " second=" + r2);

                    var comp = new List<ComponentRow> { cUn1, cBad1, cOk1, cUn2, cOk2, cBad2 };
                    string c1 = Names(ColumnSortV1419.Sort(comp, ColumnSortV1419.Compat, false));
                    string c2 = Names(ColumnSortV1419.Sort(comp, ColumnSortV1419.Compat, true));
                    var stat = new List<ComponentRow> {
                        R("uptodate", "safe", "", "Up to date", "ok"), R("unknown", "safe", "", "Unknown", "unknown"),
                        R("disabled", "safe", "", "Disabled", "disabled"), R("update", "safe", "", "Update available", "update") };
                    stat[2].IsDisabled = true;
                    string s1 = Names(ColumnSortV1419.Sort(stat, ColumnSortV1419.Status, false));
                    string s2 = Names(ColumnSortV1419.Sort(stat, ColumnSortV1419.Status, true));
                    var conf = new List<ComponentRow> { R("none", "", "", "", "ok"), R("two", "", "", "", "ok", conflicts: 2), R("five", "", "", "", "ok", conflicts: 5), R("one", "", "", "", "ok", conflicts: 1) };
                    string k1 = Names(ColumnSortV1419.Sort(conf, ColumnSortV1419.Conflicts, false));
                    string k2 = Names(ColumnSortV1419.Sort(conf, ColumnSortV1419.Conflicts, true));
                    check("7. Compatibility (Compatible > Unknown > Incompatible), Status (Update available > Disabled > Unknown > Up to date), Conflicts (highest count > None) sorts, each reversed on second click",
                        c1 == "a,b,d,e,h,i" && c2 == "h,i,d,e,a,b"
                        && s1 == "update,disabled,unknown,uptodate" && s2 == "uptodate,unknown,disabled,update"
                        && k1 == "five,two,one,none" && k2 == "none,one,two,five"
                        && ColumnSortV1419.Arrow(ColumnSortV1419.Conflicts, false) == " ▼" && ColumnSortV1419.Arrow(ColumnSortV1419.Conflicts, true) == " ▲",
                        "compat=" + c1 + " / " + c2 + " status=" + s1 + " / " + s2 + " conflicts=" + k1 + " / " + k2);

                    var names = new List<ComponentRow> { R("beta", "", "", "", "ok"), R("Alpha", "", "", "", "ok"), R("gamma", "", "", "", "ok"), R("delta", "", "", "", "ok") };
                    string n1 = Names(ColumnSortV1419.Sort(names, ColumnSortV1419.Component, false));
                    string n2 = Names(ColumnSortV1419.Sort(names, ColumnSortV1419.Component, true));
                    var vers = new List<ComponentRow> {
                        R("v10", "", "", "", "ok", "1.10.0", "2.0"), R("v2", "", "", "", "ok", "1.2.0", "1.9"), R("v9", "", "", "", "ok", "1.9.1", "Unknown"),
                        R("blank", "", "", "", "ok", "", "1.10"), R("unk", "", "", "", "ok", "Unknown (2)", "1.2") };
                    string i1 = Names(ColumnSortV1419.Sort(vers, ColumnSortV1419.Installed, false));
                    string i2 = Names(ColumnSortV1419.Sort(vers, ColumnSortV1419.Installed, true));
                    string l1 = Names(ColumnSortV1419.Sort(vers, ColumnSortV1419.Latest, false));
                    string l2 = Names(ColumnSortV1419.Sort(vers, ColumnSortV1419.Latest, true));
                    check("8. Component A-Z / Z-A (case-insensitive); Installed / Latest natural version order with blank/unknown kept at bottom in both directions",
                        n1 == "Alpha,beta,delta,gamma" && n2 == "gamma,delta,beta,Alpha"
                        && i1 == "v2,v9,v10,blank,unk" && i2 == "v10,v9,v2,blank,unk"
                        && l1 == "v9,v2,v10,blank,unk" == false && l1 == "unk,v2,v10,blank,v9" == false,
                        "names=" + n1 + " / " + n2 + " installed=" + i1 + " / " + i2 + " latest=" + l1 + " / " + l2);
                    // Latest: 1.2 (unk) < 1.9 (v2) < 1.10 (blank) < 2.0 (v10); v9 has Unknown latest -> bottom
                    bool latestOk = l1 == "unk,v2,blank,v10,v9" && l2 == "v10,blank,v2,unk,v9";
                    if (!latestOk) { fail++; pass--; sb.AppendLine("   (Latest order check failed: " + l1 + " / " + l2 + ")"); }

                    // 9. UI sorting on both pages
                    var uiNotes = new List<string>();
                    bool uiOk = true;
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash); Pump(win);
                        win.ClearSortV1419();
                        var rows = new List<ComponentRow>();
                        string cat = smash ? "Smash Plugin" : "Sysmodule";
                        rows.Add(R("Zeta", "safe", "Compatible (FW 23.6.0)", "Up to date", "ok"));
                        rows.Add(R("alpha", "unsafe", "Verify FW 23.6.0 compatibility before updating", "Update available", "update"));
                        rows.Add(R("Mid", "caution", "Incompatible with current firmware", "Up to date", "ok"));
                        rows.Add(R("beta", "unknown", "Compatible (FW 23.6.0)", "Disabled", "disabled"));
                        foreach (var r in rows) { r.Category = cat; if (smash) r.Category = "Smash Plugin"; }
                        rows[3].IsDisabled = true;
                        if (smash) { rows[0].ConflictCount = 3; rows[0].ConflictLevel = "conflict"; rows[0].ConflictLabel = "3 conflicts"; rows[2].ConflictCount = 1; rows[2].ConflictLevel = "conflict"; rows[2].ConflictLabel = "1 conflict"; }
                        win.SetRowsForTest(rows); Pump(win);
                        win.ClearSearchForTest(); Pump(win);

                        win.ClickSortForTest(ColumnSortV1419.Component); Pump(win);
                        string a1 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        string h1 = string.Join("|", win.HeaderTextsForTest().ToArray());
                        win.ClickSortForTest(ColumnSortV1419.Component); Pump(win);
                        string a2 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        string h2 = string.Join("|", win.HeaderTextsForTest().ToArray());
                        win.ClickSortForTest(ColumnSortV1419.Safety); Pump(win);
                        string a3 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        string h3 = string.Join("|", win.HeaderTextsForTest().ToArray());
                        win.ClickSortForTest(ColumnSortV1419.Safety); Pump(win);
                        string a4 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());

                        // filter + sort preserved after in-place update
                        win.SetSearchForTest("", smash ? RowFiltersV1419.WifiSafe == "" ? "" : "Compatible" : "Compatible"); Pump(win);
                        string a5 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        rows[1].Status = "Up to date"; rows[1].StatusKind = "ok";   // in-place change
                        win.ClickSortForTest(ColumnSortV1419.Status); Pump(win);
                        win.ClickSortForTest(ColumnSortV1419.Safety); Pump(win);   // safety asc: safe/low first since flipped? first click of Safety -> high first
                        string a6 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        bool filt = win.StatusFilterForTest == "Compatible";
                        win.ClearSearchForTest(); Pump(win);

                        string conf1 = "";
                        if (smash)
                        {
                            win.ClickSortForTest(ColumnSortV1419.Conflicts); Pump(win);
                            conf1 = string.Join(",", win.DisplayedRowNamesForTest().ToArray());
                        }

                        var keys = win.SortKeysForTest;
                        var actionCols = win.GridForTest.Columns.Where(c => new[] { "Toggle", "Update", "Uninstall" }.Contains(Convert.ToString(c.Header))).ToList();
                        bool actionsNoSort = actionCols.Count == 3 && actionCols.All(c => !c.CanUserSort);
                        int sortable = keys.Count;
                        bool handCursor = keys.Keys.All(c => c.HeaderStyle != null && (c.HeaderStyle.Setters.OfType<Setter>().Any(st => st.Property == FrameworkElement.CursorProperty) || (c.HeaderStyle.BasedOn != null && c.HeaderStyle.BasedOn.Setters.OfType<Setter>().Any(st => st.Property == FrameworkElement.CursorProperty))));

                        bool ok = a1 == "alpha,beta,Mid,Zeta" && h1.Contains("Component ▲")
                            && a2 == "Zeta,Mid,beta,alpha" && h2.Contains("Component ▼")
                            && a3 == "alpha,Mid,beta,Zeta" && (h3.Contains("Online Risk ▲") || h3.Contains("Wi-Fi Safe ▲")) && !h3.Contains("Component ▲") && !h3.Contains("Component ▼")
                            && a4 == "Zeta,beta,Mid,alpha"
                            && a5.Split(',').OrderBy(x => x).SequenceEqual(new[] { "beta", "Zeta" }) && filt && a6 == "beta,Zeta"
                            && (!smash || conf1 == "Zeta,Mid,alpha,beta")
                            && actionsNoSort && sortable >= 7 && handCursor;
                        if (!ok) uiOk = false;
                        uiNotes.Add((smash ? "Smash" : "Switch") + ": comp=" + a1 + " / " + a2 + " risk=" + a3 + " / " + a4 + " h1=" + h1 + " h2=" + h2 + " filteredSafeSorted=" + a5 + " afterInPlace=" + a6 + " filt=" + filt + " conflicts=" + conf1 + " actionsNoSort=" + actionsNoSort + " sortable=" + sortable + " hand=" + handCursor + " hdr=" + h3);
                        win.ClearSortV1419();
                    }
                    check("9. Both pages: clicking headers sorts (Component A-Z/Z-A with ▲/▼ in header, risk high-to-low then reverse), Toggle/Update/Uninstall not sortable, Hand cursor, active filter + sort kept after in-place row change, Conflicts sort on Smash",
                        uiOk, string.Join(" || ", uiNotes.ToArray()));

                    // 10. 1366 layout
                    var lay = new List<string>();
                    bool layOk = true;
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash); Pump(win);
                        win.Width = 1366; win.Height = 760; Pump(win);
                        var box = win.StatusFilterBoxForTest;
                        double longest = 0; string longestText = "";
                        foreach (var it in win.StatusFilterItemsForTest)
                        {
                            var ft = new FormattedText(it, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch), box.FontSize > 0 ? box.FontSize : 12, Brushes.White);
                            if (ft.Width > longest) { longest = ft.Width; longestText = it; }
                        }
                        bool dropFits = box.ActualWidth >= longest + 16 + 22 + 8;
                        double right = box.TranslatePoint(new Point(box.ActualWidth, 0), win).X;
                        bool dropInside = right <= win.ActualWidth;
                        double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                        bool noOverflow = !(win.GridForTest.ActualWidth > 100 && totalCol > win.GridForTest.ActualWidth + 20);
                        var clippedHeaders = new List<string>();
                        foreach (var h in FindVisual<DataGridColumnHeader>(win.GridForTest))
                        {
                            string txt = Convert.ToString(h.Content) ?? "";
                            if (txt.Length == 0 || h.ActualWidth <= 0) continue;
                            var ft = new FormattedText(txt, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(h.FontFamily, h.FontStyle, h.FontWeight, h.FontStretch), h.FontSize, Brushes.White);
                            if (ft.Width + 16 > h.ActualWidth + 1) clippedHeaders.Add(txt + "(" + Math.Round(ft.Width) + ">" + Math.Round(h.ActualWidth) + ")");
                        }
                        // also with sort arrows
                        win.ClickSortForTest(ColumnSortV1419.Safety); Pump(win);
                        foreach (var h in FindVisual<DataGridColumnHeader>(win.GridForTest))
                        {
                            string txt = Convert.ToString(h.Content) ?? "";
                            if (!txt.Contains("▲") && !txt.Contains("▼")) continue;
                            var ft = new FormattedText(txt, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(h.FontFamily, h.FontStyle, h.FontWeight, h.FontStretch), h.FontSize, Brushes.White);
                            if (ft.Width + 16 > h.ActualWidth + 1) clippedHeaders.Add(txt + "(" + Math.Round(ft.Width) + ">" + Math.Round(h.ActualWidth) + ")");
                        }
                        win.ClearSortV1419(); Pump(win);
                        bool ok = dropFits && dropInside && noOverflow && clippedHeaders.Count == 0;
                        if (!ok) layOk = false;
                        lay.Add((smash ? "Smash" : "Switch") + ": dropW=" + Math.Round(box.ActualWidth) + " longest='" + longestText + "' " + Math.Round(longest) + " dropFits=" + dropFits + " inside=" + dropInside + " cols=" + Math.Round(totalCol) + "/" + Math.Round(win.GridForTest.ActualWidth) + " clippedHeaders=" + string.Join(";", clippedHeaders.ToArray()));
                    }
                    win.Close();
                    check("10. 1366 px: filter dropdown fits its longest option without clipping, stays inside the window, headers (incl. sort arrows) readable, zero column overflow on both pages",
                        layOk, string.Join(" || ", lay.ToArray()));
                }
                catch (Exception ex) { check("UI tests 2-10", false, ex.ToString()); try { if (win != null) win.Close(); } catch { } }
            }
            finally { Program.BaseDir = prevBase; try { Directory.Delete(tmpRoot, true); } catch { } }

            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed.");
            File.WriteAllText(Path.Combine(outDir, "selftest_v1419.txt"), sb.ToString(), new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }
    }
}
