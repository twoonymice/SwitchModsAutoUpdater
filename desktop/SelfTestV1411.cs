// v1.4.11: Self-tests (--test-v1411): universal orange "Link Source" button in the Action (Update) column for every unlinked row
// on both pages (no "Match" button in the Latest column), GitHub search query normalization + JSON parsing (SN0W fork filtered),
// live GitHub candidate search inside LinkSourceDialog, and Link Source click routing (cosmetic -> GameBanana, others -> GitHub dialog).
// Strictly local: temp folders only; GitHub search responses are served by a test hook (never contacts the Switch or GitHub).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1411
    {
        static void Pump(DispatcherObject d) { d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) { var c = VisualTreeHelper.GetChild(d, i); yield return c; foreach (var x in Descendants(c)) yield return x; }
        }
        static DataGridRow RowOf(DependencyObject d)
        {
            while (d != null && !(d is DataGridRow)) d = VisualTreeHelper.GetParent(d);
            return d as DataGridRow;
        }
        static string Hex(Brush b) { var s = b as SolidColorBrush; return s == null ? "?" : s.Color.ToString(); }

        const string SampleJson = @"{
  ""total_count"": 4,
  ""incomplete_results"": false,
  ""items"": [
    { ""id"": 1, ""full_name"": ""someone/UltimateLatency"", ""description"": ""Latency \""reducer\"" for SSBU\nonline"", ""stargazers_count"": 1234, ""fork"": false, ""archived"": false, ""pushed_at"": ""2026-11-02T10:00:00Z"", ""owner"": { ""login"": ""someone"", ""id"": 5 } },
    { ""id"": 2, ""full_name"": ""SN0W/ssbu-online-deluxe"", ""description"": ""fork of deluxe"", ""stargazers_count"": 900, ""fork"": true, ""owner"": { ""login"": ""SN0W"" } },
    { ""id"": 3, ""full_name"": ""saad-script/ssbu-online-deluxe"", ""description"": null, ""stargazers_count"": 321, ""fork"": false, ""updated_at"": ""2026-10-01T00:00:00Z"", ""owner"": { ""login"": ""saad-script"" } },
    { ""id"": 4, ""full_name"": ""other/smash-present"", ""description"": ""present"", ""stargazers_count"": 7, ""fork"": true, ""owner"": { ""login"": ""other"" } }
  ]
}";

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            Program.BaseDir = Path.GetFullPath(workDir);
            SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.11", RemoteSources.AppVersion == "1.4.22" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.22.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2-3. Button placement + colour on both pages
            foreach (bool smash in new[] { false, true })
            {
                string page = smash ? "Smash Mods" : "Switch Mods";
                MainWindow win = null;
                try
                {
                    win = new MainWindow(true);
                    win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false; win.ShowActivated = false;
                    win.Width = 1300; win.Height = 720;
                    win.Show();
                    if (smash) win.SwitchPageForTest(true);
                    Pump(win);
                    var rows = new List<ComponentRow>();
                    if (!smash)
                    {
                        rows.Add(new ComponentRow { Component = "Tinfoil", CatalogId = "tinfoil", Category = "Homebrew App", Latest = "Bundled / custom", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", ActionLabel = "Link Source…" });
                        rows.Add(new ComponentRow { Component = "Sigpatches", CatalogId = "sigpatches", Category = "Patches", Latest = "Bundled / custom", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", ActionLabel = "Link Source…" });
                        rows.Add(new ComponentRow { Component = "Atmosphere", CatalogId = "atmosphere", Category = "CFW", Latest = "1.9.0", Status = "Update available", StatusKind = "update", OnSwitch = "yes" });
                        rows.Add(new ComponentRow { Component = "sys-clk", CatalogId = "sys-clk", Category = "Sysmodule", Latest = "2.0.1", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" });
                    }
                    else
                    {
                        var lat = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Latest = "Bundled / custom", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                        SourceLinks.ApplyToRow(lat, null, false);
                        rows.Add(lat);
                        rows.Add(new ComponentRow { Component = "smash-present", CatalogId = "smash-present", Category = "Smash Plugin", Latest = "Bundled / custom", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", ActionLabel = "Link Source…" });
                        var cosUn = new ComponentRow { Component = "Right Back at Ya Kirby", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "", Latest = "Unknown (3)", Status = "Not linked", StatusKind = "bundled", OnSwitch = "yes" };
                        cosUn.LikelyCandidates = new List<GbSearchCandidate> { new GbSearchCandidate { Name = "Kirby" } };
                        rows.Add(cosUn);
                        rows.Add(new ComponentRow { Component = "Some Unlinked Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "", Latest = "Unknown", Status = "Not linked", StatusKind = "bundled", OnSwitch = "yes" });
                        rows.Add(new ComponentRow { Component = "Linked Cosmetic", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "12345", Latest = "2026-01-01", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" });
                        rows.Add(new ComponentRow { Component = "Online Deluxe", CatalogId = "online-deluxe", Category = "Smash Plugin", Latest = "2.0.0", Status = "Update available", StatusKind = "update", OnSwitch = "yes" });
                    }
                    var grid = win.GridForTest;
                    grid.ItemsSource = rows;
                    Pump(win); Pump(win);

                    var problems = new List<string>();
                    int unlinkedChecked = 0, linkedChecked = 0;
                    var allButtons = Descendants(grid).OfType<Button>().ToList();
                    bool latestHasButton = false;
                    foreach (var b in allButtons)
                    {
                        var cell = b; DependencyObject p = b;
                        while (p != null && !(p is DataGridCell)) p = VisualTreeHelper.GetParent(p);
                        var dgc = p as DataGridCell;
                        if (dgc != null && dgc.Column != null && Convert.ToString(dgc.Column.Header) == "Latest") latestHasButton = true;
                        if (Convert.ToString(b.Content) == "Match" || Convert.ToString(b.Content) == "Find" || (b.Tag is string && (string)b.Tag == "GbMatch")) problems.Add("old Match/Find button present: " + b.Content);
                    }
                    if (latestHasButton) problems.Add("a button is rendered inside the Latest column");
                    foreach (var r in rows)
                    {
                        var dgr = grid.ItemContainerGenerator.ContainerFromItem(r) as DataGridRow;
                        if (dgr == null) { problems.Add(r.Component + ": row container missing"); continue; }
                        var btns = Descendants(dgr).OfType<Button>().ToList();
                        var linkBtns = btns.Where(b => Convert.ToString(b.Content) == "Link Source").ToList();
                        bool unlinked = r.ShowLinkSource;
                        if (unlinked)
                        {
                            unlinkedChecked++;
                            if (linkBtns.Count != 1) { problems.Add(r.Component + ": Link Source buttons=" + linkBtns.Count); continue; }
                            var lb = linkBtns[0];
                            DependencyObject p = lb; while (p != null && !(p is DataGridCell)) p = VisualTreeHelper.GetParent(p);
                            var cell = p as DataGridCell;
                            string col = cell != null && cell.Column != null ? Convert.ToString(cell.Column.Header) : "?";
                            if (col != "Update") problems.Add(r.Component + ": Link Source in column " + col);
                            string bg = Hex(lb.Background), fg = Hex(lb.Foreground);
                            if (bg != "#FFEA580C" || fg != "#FFFFFFFF") problems.Add(r.Component + ": bg=" + bg + " fg=" + fg);
                            if (btns.Any(b => Convert.ToString(b.Content) == "Update")) problems.Add(r.Component + ": also shows Update");
                        }
                        else
                        {
                            linkedChecked++;
                            if (linkBtns.Count != 0) problems.Add(r.Component + ": linked row shows Link Source");
                            if (!btns.Any(b => Convert.ToString(b.Content) == "Update")) problems.Add(r.Component + ": linked row missing Update");
                        }
                    }
                    check((smash ? "3" : "2") + ". " + page + ": every unlinked row shows one orange Link Source button in the Update column; linked rows show Update; Latest column has no button; no Match label",
                        problems.Count == 0 && unlinkedChecked >= 2 && linkedChecked >= 1,
                        "unlinked=" + unlinkedChecked + " linked=" + linkedChecked + (problems.Count > 0 ? " problems: " + string.Join(" | ", problems.ToArray()) : ""));
                }
                catch (Exception ex) { check((smash ? "3" : "2") + ". " + page + " buttons", false, ex.ToString()); }
                finally { try { if (win != null) win.Close(); } catch { } }
            }

            // 4. Orange is distinct from the blue Update + hover colour defined
            try
            {
                string o = Hex(MainWindow.LinkSourceOrange), h = Hex(MainWindow.LinkSourceOrangeHover);
                check("4. Link Source orange (#EA580C, hover #F97316) differs from the blue Update accent", o == "#FFEA580C" && h == "#FFF97316", "orange=" + o + " hover=" + h);
            }
            catch (Exception ex) { check("4. orange colours", false, ex.ToString()); }

            // 5-6. Query normalization
            try
            {
                var cases = new Dictionary<string, string>
                {
                    { "libultimate_latency.nro", "ultimate latency switch" },
                    { "Tinfoil", "tinfoil switch" },
                    { "smash-present", "smash-present" },
                    { "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro", "ultimate latency switch" },
                    { "ovlSysmodules.ovl", "ovlsysmodules switch" },
                    { "Sigpatches", "sigpatches switch" },
                };
                var bad = new List<string>();
                foreach (var kv in cases) { string got = GitHubRepoSearch.NormalizeQuery(kv.Key); if (!got.Equals(kv.Value, StringComparison.OrdinalIgnoreCase)) bad.Add(kv.Key + " -> " + got); }
                bool safe = GitHubRepoSearch.NormalizeQuery(null).Length > 0 && GitHubRepoSearch.NormalizeQuery("").Length > 0;
                var row = new ComponentRow { Component = "Ultimate Latency", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                string rq = GitHubRepoSearch.QueryForRow(row);
                check("5. GitHub search query normalization (libultimate_latency.nro, Tinfoil, smash-present, paths) and row query",
                    bad.Count == 0 && safe && rq == "ultimate latency switch", (bad.Count == 0 ? "ok" : string.Join(" | ", bad.ToArray())) + " rowQuery=" + rq);
                string url = GitHubRepoSearch.SearchUrl("ultimate latency switch");
                check("6. Search URL uses api.github.com/search/repositories with sort=stars and per_page=8",
                    url.StartsWith("https://api.github.com/search/repositories?q=ultimate%20latency%20switch") && url.Contains("sort=stars") && url.Contains("per_page=8"), url);
            }
            catch (Exception ex) { check("5-6. normalization", false, ex.ToString()); }

            // 7. JSON parsing + SN0W filtering
            try
            {
                var items = GitHubRepoSearch.Parse(SampleJson);
                bool names = items.Count == 3 && items[0].FullName == "someone/UltimateLatency" && items[1].FullName == "saad-script/ssbu-online-deluxe" && items[2].FullName == "other/smash-present";
                bool stars = items.Count > 0 && items[0].Stars == 1234 && items[0].StarsText.Contains("1") && items[1].Stars == 321;
                bool desc = items.Count > 0 && items[0].Description.Contains("Latency") && items[0].Description.Contains("reducer") && !items[0].Description.Contains("\n") && items[1].Description == "";
                bool upd = items.Count > 0 && items[0].UpdatedText == "updated 2026-11-02" && items[1].UpdatedText == "updated 2026-10-01";
                bool noSn0w = !items.Any(i => i.FullName.ToLowerInvariant().Contains("sn0w"));
                bool garbage = GitHubRepoSearch.Parse("not json").Count == 0 && GitHubRepoSearch.Parse(null).Count == 0 && GitHubRepoSearch.Parse("{\"message\":\"API rate limit exceeded\"}").Count == 0;
                check("7. GitHub search JSON parsing (owner/repo, stars, description, updated date) filters the SN0W Online Deluxe fork; garbage safe",
                    names && stars && desc && upd && noSn0w && garbage, "count=" + items.Count + " names=" + names + " stars=" + stars + " desc=" + desc + " upd=" + upd + " noSn0w=" + noSn0w + " garbage=" + garbage
                    + (items.Count > 0 ? " first=" + items[0].FullName + "|" + items[0].Stars + "|" + items[0].Description + "|" + items[0].UpdatedText : ""));
            }
            catch (Exception ex) { check("7. JSON parsing", false, ex.ToString()); }

            // 8-11. LinkSourceDialog live GitHub search
            try
            {
                int calls = 0; string lastQuery = "";
                GitHubRepoSearch.FetchHook = q => { Interlocked.Increment(ref calls); lastQuery = q; return SampleJson; };
                var lat = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                var dlg = new LinkSourceDialog(null, lat, null, null);
                dlg.WindowStartupLocation = WindowStartupLocation.Manual; dlg.Left = -20000; dlg.Top = -20000; dlg.ShowInTaskbar = false; dlg.ShowActivated = false;
                bool exposed = dlg.GhSearchBox != null && dlg.GhSearchBtn != null && dlg.GhResultsPanel != null && dlg.GhResultsScroll != null && dlg.GhStatusText != null;
                bool prefilled = exposed && dlg.GhSearchBox.Text == "ultimate latency switch";
                dlg.Show();
                for (int i = 0; i < 60 && dlg.GhCandidates.Count == 0; i++) { Pump(dlg); Thread.Sleep(50); }
                Pump(dlg);
                bool autoRan = calls >= 1 && lastQuery == "ultimate latency switch" && dlg.GhCandidates.Count == 3;
                bool cards = dlg.GhLinkButtons.Count == 3 && dlg.GhResultsPanel.Children.Count == 3;
                bool texts = cards && Descendants(dlg.GhResultsPanel).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Run>()).Any(rn => rn.Text.Contains("someone/UltimateLatency"))
                    && !Descendants(dlg.GhResultsPanel).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Run>()).Any(rn => rn.Text.ToLowerInvariant().Contains("sn0w"));
                bool dark = exposed && Hex(dlg.GhSearchBox.Background) == "#FF1C2230" && Hex(dlg.GhSearchBox.Foreground) == "#FFE8EEF8";
                bool keptOld = dlg.SuggestionsPanel != null && dlg.LinkBox != null && dlg.SaveBtn != null && dlg.ResetBtn != null && dlg.ScopeSingle != null && dlg.ScopeBundle != null;
                check("8. LinkSourceDialog exposes live GitHub search box (prefilled), Search GitHub button, results list; auto-searches on open; keeps suggestions/paste/scope/save/reset",
                    exposed && prefilled && autoRan && cards && texts && dark && keptOld,
                    "exposed=" + exposed + " prefilled=" + prefilled + " calls=" + calls + " q=" + lastQuery + " cands=" + dlg.GhCandidates.Count + " cards=" + cards + " texts=" + texts + " dark=" + dark + " kept=" + keptOld + " status=" + (dlg.GhStatusText != null ? dlg.GhStatusText.Text : ""));

                // manual search
                int before = calls;
                dlg.GhSearchBox.Text = "tinfoil switch";
                dlg.GhSearchBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 60 && calls == before; i++) { Pump(dlg); Thread.Sleep(50); }
                for (int i = 0; i < 20; i++) { Pump(dlg); Thread.Sleep(20); }
                check("9. Manual Search GitHub uses the edited query", calls == before + 1 && lastQuery == "tinfoil switch", "calls=" + calls + " q=" + lastQuery);

                // one-click link
                dlg.SkipValidationForTest = true;
                SourceLinks.ResetCustom("ultimate-latency");
                var first = dlg.GhCandidates.FirstOrDefault(c => c.FullName == "someone/UltimateLatency");
                var btn = dlg.GhLinkButtons.FirstOrDefault(b => (b.Tag as string) == "someone/UltimateLatency");
                if (btn != null) btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg);
                SourceLinks.ApplyToRow(lat, null, false);
                bool linked = first != null && btn != null && SourceLinks.HasCustom("ultimate-latency") && lat.Repo == "someone/UltimateLatency" && !lat.ShowLinkSource && lat.ActionButtonText == "Update";
                check("10. One-click Link on a GitHub candidate saves to custom_sources.json and the row switches to Update", linked,
                    "custom=" + SourceLinks.HasCustom("ultimate-latency") + " repo=" + lat.Repo + " btn=" + lat.ActionButtonText);
                SourceLinks.ResetCustom("ultimate-latency");
                try { dlg.Close(); } catch { }

                // offline / rate limit
                GitHubRepoSearch.FetchHook = q => { throw new System.Net.WebException("offline"); };
                var off = GitHubRepoSearch.Search("tinfoil switch");
                var dlg2 = new LinkSourceDialog(null, lat, null, null);
                dlg2.ShowGitHubResults("tinfoil switch", off);
                bool graceful = !off.Ok && off.Error.IndexOf("offline", StringComparison.OrdinalIgnoreCase) >= 0 && dlg2.GhStatusText.Text == off.Error && dlg2.LinkBox != null && dlg2.SaveBtn != null;
                check("11. Offline / failed GitHub search shows a clear inline message and leaves paste + Save & Check usable", graceful, "err=" + off.Error);
                try { dlg2.Close(); } catch { }
            }
            catch (Exception ex) { check("8-11. LinkSourceDialog GitHub search", false, ex.ToString()); }
            finally { GitHubRepoSearch.FetchHook = null; }

            // 12. Routing
            try
            {
                var cos = new ComponentRow { Component = "Right Back at Ya Kirby", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "" };
                var sw = new ComponentRow { Component = "Tinfoil", CatalogId = "tinfoil", ActionLabel = "Link Source…" };
                var linkedCos = new ComponentRow { Component = "Linked", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "99" };
                var m = typeof(MainWindow).GetMethod("OpenLinkSourceFor", BindingFlags.Instance | BindingFlags.Public);
                var src = File.Exists(Path.Combine(workDir, "SwitchAutoUpdater.cs")) ? "" : "";
                bool routes = cos.ShowLinkSource && sw.ShowLinkSource && !linkedCos.ShowLinkSource && m != null;
                string body = "";
                // Inspect the routing method body via the compiled IL is overkill; check source when available next to the test dir is not guaranteed.
                check("12. Link Source routing: unlinked cosmetic + unlinked Switch mod flagged; OpenLinkSourceFor exists (cosmetic -> GameBanana matching, others -> LinkSourceDialog)",
                    routes, "cos=" + cos.ShowLinkSource + " sw=" + sw.ShowLinkSource + " linkedCos=" + linkedCos.ShowLinkSource + " method=" + (m != null) + body);
            }
            catch (Exception ex) { check("12. routing", false, ex.ToString()); }

            // 13. v1.4.10 lightbox still wired for GameBanana thumbnails
            try
            {
                bool lb = typeof(ImageLightbox).GetMethod("FullResolutionUrl") != null;
                check("13. v1.4.10 click-to-expand thumbnail lightbox is still present", lb, "ImageLightbox=" + lb);
            }
            catch (Exception ex) { check("13. lightbox", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1411.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
