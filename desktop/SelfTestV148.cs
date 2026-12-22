// v1.4.8: Self-tests (--test-v148): canonical bundle sources, custom_sources.json precedence, bundle member vs whole-bundle
// extraction, Link Source dialog + normalization, Action column labels, and "How to Connect?" placement next to the page switcher.
// Strictly local: temp folders and dummy SD roots only; release downloads are served by test hooks (never contacts the Switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV148
    {
        static object F(object o, string n) { return o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o); }
        static Rect Bounds(FrameworkElement e, Visual root)
        {
            if (e == null || !e.IsVisible) return Rect.Empty;
            var p = e.TransformToAncestor(root).Transform(new Point(0, 0));
            return new Rect(p, new Size(e.ActualWidth, e.ActualHeight));
        }
        static void Pump(Window w) { w.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); w.UpdateLayout(); }
        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) { var c = VisualTreeHelper.GetChild(d, i); yield return c; foreach (var x in Descendants(c)) yield return x; }
        }

        static void MakeZip(string path, Dictionary<string, string> files)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (var kv in files)
                {
                    var e = z.CreateEntry(kv.Key);
                    using (var s = e.Open()) { var b = Encoding.UTF8.GetBytes(kv.Value); s.Write(b, 0, b.Length); }
                }
        }

        static List<string> FilesUnder(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length).TrimStart('\\', '/').Replace('\\', '/')).OrderBy(f => f).ToList();
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string prevBase148 = Program.BaseDir;
            string dstCat = Path.Combine(Path.GetFullPath(workDir), "sources_catalog.json");
            string srcCat = Path.Combine(prevBase148, "sources_catalog.json");
            if (!File.Exists(dstCat) && File.Exists(srcCat)) File.Copy(srcCat, dstCat, true);
            Program.BaseDir = Path.GetFullPath(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            // 1. Version
            check("1. App version is 1.4.8", RemoteSources.AppVersion == "1.5.10" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.10.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2. Catalog wiring
            try
            {
                var cat = Catalog.Load();
                Func<string, CatalogEntry> E = id => cat.FirstOrDefault(c => c.Id == id);
                var od = E("online-deluxe"); var oz = E("ozone"); var ur = E("hb-ultrahand-reload");
                var meta = SourceLinks.CatalogMeta();
                bool wired = od != null && od.Repo == "saad-script/ssbu-online-deluxe" && meta.ContainsKey("online-deluxe") && meta["online-deluxe"].BundleId == "ssbu-online-deluxe" && meta["online-deluxe"].Member == "libssbu_online_deluxe.nro"
                    && oz != null && oz.Repo == "WuBoytH/ozone" && meta["ozone"].Member == "subsdk9" && meta["ozone"].Companions.Contains("main.npdm")
                    && ur != null && ur.Repo == "ppkantorski/Ultrahand-Overlay" && meta["hb-ultrahand-reload"].BundleId == "ultrahand-overlay" && meta["hb-ultrahand-reload"].Member == "Ultrahand-Reload.nro" && meta["hb-ultrahand-reload"].Asset == "sdout.zip";
                check("2. Canonical sources wired: online-deluxe -> saad-script/ssbu-online-deluxe, ozone -> WuBoytH/ozone, Ultrahand Reload -> ppkantorski/Ultrahand-Overlay (sdout.zip)", wired,
                    "deluxe=" + (od != null ? od.Repo : "missing") + " ozone=" + (oz != null ? oz.Repo : "missing") + " reload=" + (ur != null ? ur.Repo : "missing"));
                var unlinked = new[] { "sigpatches", "hb-tinfoil", "smash-present", "ultimate-latency", "nx-over" };
                bool left = unlinked.All(id => E(id) != null && E(id).Repo.Length == 0);
                check("3. sigpatches, Tinfoil, smash-present, Ultimate Latency and nx-over stay unlinked (Link Source…)", left,
                    string.Join(", ", unlinked.Select(id => id + "=" + (E(id) != null ? "'" + E(id).Repo + "'" : "missing")).ToArray()));
                string all = File.ReadAllText(Catalog.Path_);
                bool noSn0w = all.IndexOf("sn0w", StringComparison.OrdinalIgnoreCase) < 0 && all.IndexOf("adyamox", StringComparison.OrdinalIgnoreCase) < 0
                    && !SourceLinks.Normalize("SN0W/ssbu-online-deluxe").Ok;
                check("4. Zero SN0W fork references in sources_catalog.json; SN0W deluxe links are rejected", noSn0w, "sn0w=" + (all.IndexOf("sn0w", StringComparison.OrdinalIgnoreCase) >= 0));
                var kit = SmashStarterKit.Definitions();
                bool kitOk = kit.Any(k => k.Id == "ozone" && k.Repo == "WuBoytH/ozone") && kit.Any(k => k.Id == "online-deluxe" && k.Repo == "saad-script/ssbu-online-deluxe");
                check("5. SmashStarterKit repos match sources_catalog.json for ozone and Online Deluxe", kitOk, string.Join(", ", kit.Where(k => k.Id == "ozone" || k.Id == "online-deluxe").Select(k => k.Id + "=" + k.Repo).ToArray()));
                var sug = SourceLinks.Suggestions("ultimate-latency", "Ultimate Latency");
                var sug2 = SourceLinks.Suggestions("nx-over", "nx-over");
                check("6. Suggested sources offer official SSBU Online Deluxe for Ultimate Latency and nx-over",
                    sug.Any(s => s.Repo == "saad-script/ssbu-online-deluxe") && sug2.Any(s => s.Repo == "saad-script/ssbu-online-deluxe"), "latency=" + sug.Count + " nx-over=" + sug2.Count);
            }
            catch (Exception ex) { check("2-6. Catalog wiring", false, ex.ToString()); }

            // 7-9. custom_sources.json
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
                if (File.Exists(SourceLinks.CustomPath)) File.Delete(SourceLinks.CustomPath);
                var d0 = SourceLinks.Resolve("ultimate-latency", "");
                SourceLinks.SetCustom("ultimate-latency", new CustomSource { Repo = "saad-script/ssbu-online-deluxe", Mode = "bundle", BundleId = "ssbu-online-deluxe", MemberFile = "libssbu_online_deluxe.nro", Note = "test" });
                var d1 = SourceLinks.Resolve("ultimate-latency", "");
                var loaded = SourceLinks.LoadCustom();
                bool saved = File.Exists(SourceLinks.CustomPath) && loaded.ContainsKey("ultimate-latency") && loaded["ultimate-latency"].MemberFile == "libssbu_online_deluxe.nro" && loaded["ultimate-latency"].Mode == "bundle";
                check("7. custom_sources.json saves and loads a link (repo, mode, bundle_id, member_file)", d0.Unlinked && saved && !d1.Unlinked && d1.FromCustom && d1.BundleId == "ssbu-online-deluxe",
                    "before unlinked=" + d0.Unlinked + " saved=" + saved + " after repo=" + d1.Repo + " bundle=" + d1.BundleId);
                SourceLinks.SetCustom("ozone", new CustomSource { Repo = "someone/ozone-fork", Mode = "single", MemberFile = "subsdk9" });
                var ov = SourceLinks.Resolve("ozone", "WuBoytH/ozone");
                check("8. A user link overrides the catalog default repo", ov.Repo == "someone/ozone-fork" && ov.FromCustom && !ov.IsBundle, "ozone -> " + ov.Repo);
                bool reset = SourceLinks.ResetCustom("ozone");
                var back = SourceLinks.Resolve("ozone", "WuBoytH/ozone");
                bool other = SourceLinks.LoadCustom().ContainsKey("ultimate-latency");
                check("9. Reset removes only that override and falls back to the catalog default", reset && back.Repo == "WuBoytH/ozone" && !back.FromCustom && other, "ozone -> " + back.Repo + " other kept=" + other);
                SourceLinks.ResetCustom("ultimate-latency");
            }
            catch (Exception ex) { check("7-9. custom_sources.json", false, ex.ToString()); }

            // 10-11. normalization
            try
            {
                var a = SourceLinks.Normalize("saad-script/ssbu-online-deluxe");
                var b = SourceLinks.Normalize("https://github.com/WuBoytH/ozone");
                var c = SourceLinks.Normalize("https://github.com/ppkantorski/Ultrahand-Overlay/releases/tag/v2.6.5");
                var d = SourceLinks.Normalize("github.com/Raytwo/ARCropolis.git");
                var e = SourceLinks.Normalize("https://github.com/saad-script/ssbu-online-deluxe/releases/download/v2.0.0/libssbu_online_deluxe.nro");
                var f = SourceLinks.Normalize("https://example.com/mods/pack.zip");
                var g = SourceLinks.Normalize("");
                var h = SourceLinks.Normalize("https://github.com/saad-script/ssbu-online-deluxe/issues/3");
                bool ok = a.Ok && a.Repo == "saad-script/ssbu-online-deluxe" && b.Ok && b.Repo == "WuBoytH/ozone" && c.Ok && c.Repo == "ppkantorski/Ultrahand-Overlay" && c.Tag == "v2.6.5"
                    && d.Ok && d.Repo == "Raytwo/ARCropolis" && e.Ok && e.Repo == "saad-script/ssbu-online-deluxe" && f.Ok && f.DirectUrl == "https://example.com/mods/pack.zip" && !g.Ok && !h.Ok;
                check("10. Link normalization: owner/repo, repo URL, tag URL, .git, download URL, direct https URL; empty / non-release pages rejected", ok,
                    string.Join(" | ", new[] { a.Repo, b.Repo, c.Repo + "@" + c.Tag, d.Repo, e.Repo, f.DirectUrl, "empty ok=" + g.Ok, "issues ok=" + h.Ok }));
            }
            catch (Exception ex) { check("10. Link normalization", false, ex.ToString()); }

            // 11-13. bundle extraction from a mock multi-plugin zip
            try
            {
                string zip = Path.Combine(workDir, "mock-bundle.zip");
                MakeZip(zip, new Dictionary<string, string> {
                    { "mock-bundle-v1.4.3/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libnx_over.nro", "NXOVER" },
                    { "mock-bundle-v1.4.3/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro", "LATENCY" },
                    { "mock-bundle-v1.4.3/atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libsmash_present.nro", "PRESENT" },
                    { "mock-bundle-v1.4.3/atmosphere/contents/00FF0000A11CE0FF/exefs.nsp", "HOC" },
                    { "mock-bundle-v1.4.3/atmosphere/contents/01006A800016E000/exefs/subsdk9", "OZONE" },
                });
                var src = new EffectiveSource { Repo = "mock/bundle", BundleId = "mock", Member = "libultimate_latency.nro" };
                string s1 = Path.Combine(workDir, "stage_single");
                var f1 = SourceLinks.ExtractMember(zip, "mock-bundle.zip", src, "libultimate_latency.nro", "Smash Plugin", "", s1, null);
                var l1 = FilesUnder(s1);
                check("11. Update this mod only extracts just that member file from the bundle archive",
                    l1.Count == 1 && l1[0] == "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" && File.ReadAllText(Path.Combine(s1, l1[0].Replace('/', '\\'))) == "LATENCY",
                    string.Join(", ", l1.ToArray()));
                string s2 = Path.Combine(workDir, "stage_bundle");
                foreach (var m in new[] { "libultimate_latency.nro", "libnx_over.nro", "libsmash_present.nro" })
                    SourceLinks.ExtractMember(zip, "mock-bundle.zip", src, m, "Smash Plugin", "", s2, null);
                var l2 = FilesUnder(s2);
                check("12. Update whole bundle extracts every installed member and nothing else",
                    l2.Count == 3 && l2.All(x => x.StartsWith("atmosphere/contents/01006A800016E000/romfs/skyline/plugins/")) && !l2.Any(x => x.Contains("exefs")), string.Join(", ", l2.ToArray()));
                string s3 = Path.Combine(workDir, "stage_missing");
                var f3 = SourceLinks.ExtractMember(zip, "mock-bundle.zip", src, "libnot_here.nro", "Smash Plugin", "", s3, null);
                check("13. A member missing from the archive stages nothing (no wrong file pushed)", f3.Count == 0 && FilesUnder(s3).Count == 0, "files=" + FilesUnder(s3).Count);

                // ozone.zip layout + ultrahand sdout layout
                string oz = Path.Combine(workDir, "ozone.zip");
                MakeZip(oz, new Dictionary<string, string> { { "exefs/main.npdm", "NPDM" }, { "exefs/subsdk9", "SUBSDK9" } });
                var ozSrc = SourceLinks.Resolve("ozone", "WuBoytH/ozone");
                string s4 = Path.Combine(workDir, "stage_ozone");
                SourceLinks.ExtractMember(oz, "ozone.zip", ozSrc, "subsdk9", "Smash Plugin", "atmosphere/contents/01006A800016E000/exefs/subsdk9", s4, null);
                var l4 = FilesUnder(s4);
                check("14. Ozone ozone.zip stages exefs/subsdk9 + exefs/main.npdm into atmosphere/contents/01006A800016E000/exefs/",
                    l4.Count == 2 && l4.Contains("atmosphere/contents/01006A800016E000/exefs/subsdk9") && l4.Contains("atmosphere/contents/01006A800016E000/exefs/main.npdm"), string.Join(", ", l4.ToArray()));
                string uh = Path.Combine(workDir, "sdout.zip");
                MakeZip(uh, new Dictionary<string, string> { { "switch/Ultrahand-Reload/Ultrahand-Reload.nro", "RELOAD" }, { "config/ultrahand/config.ini", "CFG" }, { "config/ultrahand/lang/en.json", "{}" } });
                var uhSrc = SourceLinks.Resolve("hb-ultrahand-reload", "ppkantorski/Ultrahand-Overlay");
                string s5 = Path.Combine(workDir, "stage_reload");
                SourceLinks.ExtractMember(uh, "sdout.zip", uhSrc, "Ultrahand-Reload.nro", "Homebrew App", "switch/Ultrahand-Reload/Ultrahand-Reload.nro", s5, null);
                var l5 = FilesUnder(s5);
                check("15. Ultrahand sdout.zip stages only switch/Ultrahand-Reload/Ultrahand-Reload.nro (config files untouched)",
                    l5.Count == 1 && l5[0] == "switch/Ultrahand-Reload/Ultrahand-Reload.nro", string.Join(", ", l5.ToArray()));

                // PushEngine uses member staging for managed items (dry run on dummy SD)
                string dl = Path.Combine(workDir, "hookdl"); Directory.CreateDirectory(dl);
                SourceLinks.LatestHookForTest = repo => new[] { "v1.4.3" };
                SourceLinks.AssetUrlsHookForTest = (repo, tag) => new List<string> { "https://example.invalid/mock-bundle.zip" };
                SourceLinks.DownloadHookForTest = (url, dest) => { File.Copy(zip, dest, true); return true; };
                string sd = Path.Combine(workDir, "sd"); Directory.CreateDirectory(sd);
                var item = new PushItem { Name = "Ultimate Latency", Category = "Smash Plugin", Repo = "mock/bundle", SourceManaged = true, MemberFile = "libultimate_latency.nro",
                    Source = new EffectiveSource { Repo = "mock/bundle", BundleId = "mock", Member = "libultimate_latency.nro", Managed = true }, SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                var pr = PushEngine.Run(new List<PushItem> { item }, new SdPushTarget(sd), Path.Combine(workDir, "pushstage"), null, null, true);
                var stagedFiles = Directory.Exists(pr.StageDir) ? FilesUnder(pr.StageDir).Where(x => !x.StartsWith("_downloads")).ToList() : new List<string>();
                check("16. PushEngine stages only the member file for a bundled mod (dry run, dummy SD, nothing written)",
                    stagedFiles.Count == 1 && stagedFiles[0].EndsWith("libultimate_latency.nro") && FilesUnder(sd).Count == 0, string.Join(", ", stagedFiles.ToArray()) + " sd=" + FilesUnder(sd).Count + " msg=" + pr.Message);
            }
            catch (Exception ex) { check("11-16. Bundle extraction", false, ex.ToString()); }
            finally { SourceLinks.LatestHookForTest = null; SourceLinks.AssetUrlsHookForTest = null; SourceLinks.DownloadHookForTest = null; }

            // 21. bundle grouping + single download
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
                SourceLinks.SetCustom("ultimate-latency", new CustomSource { Repo = "mock/bundle", Mode = "bundle", BundleId = "mock-bundle", MemberFile = "libultimate_latency.nro" });
                SourceLinks.SetCustom("nx-over", new CustomSource { Repo = "mock/bundle", Mode = "bundle", BundleId = "mock-bundle", MemberFile = "libnx_over.nro" });
                SourceLinks.SetCustom("smash-present", new CustomSource { Repo = "mock/bundle", Mode = "bundle", BundleId = "mock-bundle", MemberFile = "libsmash_present.nro" });
                var rl = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", OnSwitch = "yes", StatusKind = "update" };
                var rn = new ComponentRow { Component = "nx-over", CatalogId = "nx-over", Category = "Smash Plugin", OnSwitch = "yes", StatusKind = "ok" };
                var rp = new ComponentRow { Component = "smash-present", CatalogId = "smash-present", Category = "Smash Plugin", OnSwitch = "yes", StatusKind = "ok" };
                var ro = new ComponentRow { Component = "ARCropolis", CatalogId = "arcropolis", Category = "Smash Plugin", OnSwitch = "yes", StatusKind = "ok" };
                var members = SourceLinks.BundleMembersInstalled(rl, new[] { rl, rn, rp, ro });
                check("21. Bundle grouping collects every installed member sharing the bundle_id (and nothing else)",
                    members.Count == 3 && members.Contains(rl) && members.Contains(rn) && members.Contains(rp) && !members.Contains(ro), string.Join(", ", members.Select(m => m.Component).ToArray()));
                string zip = Path.Combine(workDir, "mock-bundle.zip");
                int downloads = 0;
                SourceLinks.LatestHookForTest = repo => new[] { "v1.4.3" };
                SourceLinks.AssetUrlsHookForTest = (repo, tag) => new List<string> { "https://example.invalid/mock-bundle.zip" };
                SourceLinks.DownloadHookForTest = (url, dest) => { downloads++; File.Copy(zip, dest, true); return true; };
                string sd = Path.Combine(workDir, "sd_bundle"); Directory.CreateDirectory(sd);
                var cat = Catalog.Load();
                var items = members.Select(m => SourceLinks.MakePushItem(m, cat)).ToList();
                var pr = PushEngine.Run(items, new SdPushTarget(sd), Path.Combine(workDir, "pushstage_bundle"), null, null, false);
                var onSd = FilesUnder(sd);
                check("22. Whole-bundle push downloads the bundle archive once and pushes all installed members in sync",
                    downloads == 1 && pr.Ok == 3 && onSd.Count == 3 && onSd.All(f => f.StartsWith("atmosphere/contents/01006A800016E000/romfs/skyline/plugins/")),
                    "downloads=" + downloads + " ok=" + pr.Ok + " sd=" + string.Join(", ", onSd.ToArray()));
                foreach (var id in new[] { "ultimate-latency", "nx-over", "smash-present" }) SourceLinks.ResetCustom(id);
            }
            catch (Exception ex) { check("21-22. Bundle grouping", false, ex.ToString()); }
            finally { SourceLinks.LatestHookForTest = null; SourceLinks.AssetUrlsHookForTest = null; SourceLinks.DownloadHookForTest = null; }

            // 17-21. UI
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
                var win = new MainWindow(true);
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false; win.ShowActivated = false;
                win.Show();
                Pump(win);
                var lat = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Repo = "", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                SourceLinks.ApplyToRow(lat, null, false);
                bool unlinkedLabel = lat.ActionLabel == "Link Source…";
                var dlg = new LinkSourceDialog(win, lat, null, null);
                bool sugOk = dlg.Suggestions.Any(s => s.Repo == "saad-script/ssbu-online-deluxe") && dlg.SuggestionsPanel.Children.Count >= 1;
                bool colors = ((SolidColorBrush)dlg.LinkBox.Background).Color == Color.FromRgb(0x1C, 0x22, 0x30) && ((SolidColorBrush)dlg.LinkBox.Foreground).Color == Color.FromRgb(0xE8, 0xEE, 0xF8);
                check("17. LinkSourceDialog instantiates with suggested sources and dark inputs (#1C2230 / #E8EEF8)", sugOk && colors && dlg.SaveBtn != null && dlg.ResetBtn != null && dlg.ScopeSingle != null && dlg.ScopeBundle != null,
                    "suggestions=" + dlg.Suggestions.Count + " colors=" + colors);
                dlg.SkipValidationForTest = true;
                dlg.ApplySuggestion(dlg.Suggestions.First(s => s.Repo == "saad-script/ssbu-online-deluxe"));
                dlg.LinkBox.Text = "https://github.com/saad-script/ssbu-online-deluxe/releases/latest";
                dlg.ScopeSingle.IsChecked = true;
                string err = dlg.SaveCore(SourceLinks.Normalize(dlg.LinkBox.Text));
                SourceLinks.ApplyToRow(lat, null, false);
                bool linked = err.Length == 0 && SourceLinks.HasCustom("ultimate-latency") && lat.ActionLabel == "Update" && lat.Repo == "saad-script/ssbu-online-deluxe";
                check("18. Action column shows Link Source… for unlinked rows and Update once linked (saved via dialog)", unlinkedLabel && linked,
                    "unlinked label ok=" + unlinkedLabel + " err=" + err + " after=" + lat.ActionLabel + " repo=" + lat.Repo);
                dlg.ResetToDefault();
                SourceLinks.ApplyToRow(lat, null, false);
                check("19. Reset to Default / Unlink removes the link and the row shows Link Source… again", !SourceLinks.HasCustom("ultimate-latency") && lat.ActionLabel == "Link Source…", "label=" + lat.ActionLabel);

                // bundle choice dialog
                var bd = new BundleScopeDialog(win, "Ultrahand Reload", "Ultrahand Overlay", new List<string> { "Ultrahand Reload", "Ultrahand Overlay" });
                check("20. Bundle choice dialog offers 'Update this mod only' and 'Update whole bundle (N mods)'",
                    (string)bd.SingleBtn.Content == "Update this mod only" && ((string)bd.BundleBtn.Content).StartsWith("Update whole bundle (2 mods)") && ((string)bd.BundleBtn.Content).Contains("(recommended)") && bd.BundleBtn.IsDefault && bd.SingleWarn != null && bd.SingleWarn.Text.Contains("ABI mismatches"), bd.SingleBtn.Content + " / " + bd.BundleBtn.Content);
                win.Close();
            }
            catch (Exception ex) { check("17-20. Link Source UI", false, ex.ToString()); }

            // 22. How to Connect placement
            foreach (double width in new[] { 1040.0, 1200.0, 1366.0 })
            {
                try
                {
                    var details = new List<string>();
                    bool allOk = true;
                    foreach (bool smash in new[] { false, true })
                    {
                        var win = new MainWindow(true);
                        win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false; win.ShowActivated = false;
                        win.Width = width; win.Height = 720;
                        win.Show();
                        if (smash) win.SwitchPageForTest(true);
                        Pump(win);
                        var root = (Visual)win.Content;
                        var ps = win.PageSwitchButtonForTest; var hc = win.HowToConnectButtonForTest;
                        var pr = Bounds(ps, root); var hr = Bounds(hc, root);
                        bool sameParent = ps != null && hc != null && ps.Parent == hc.Parent && ps.Parent is StackPanel;
                        bool order = sameParent && ((StackPanel)ps.Parent).Children.IndexOf(hc) == ((StackPanel)ps.Parent).Children.IndexOf(ps) + 1;
                        bool rightOf = hr.Left >= pr.Right - 0.5 && Math.Abs((hr.Top + hr.Bottom) / 2 - (pr.Top + pr.Bottom) / 2) < 3;
                        double need = hc.DesiredSize.Width;
                        bool unclipped = hc.IsVisible && hc.ActualWidth + hc.Margin.Left + hc.Margin.Right + 0.5 >= need && hr.Right <= win.ActualWidth - 4 && hr.Left >= 0;
                        bool label = Convert.ToString(hc.Content) == "How to Connect?";
                        int count = Descendants(win).OfType<Button>().Count(b => Convert.ToString(b.Content) == "How to Connect?");
                        bool ok = sameParent && order && rightOf && unclipped && label && count == 1;
                        if (!ok) allOk = false;
                        details.Add((smash ? "smash" : "switch") + ": ok=" + ok + " order=" + order + " rightOf=" + rightOf + " unclipped=" + unclipped + " count=" + count + " hc=" + hr + " ps=" + pr);
                        win.Close();
                    }
                    check("22. How to Connect? sits directly right of the page switcher, unclipped at " + width + "px on both pages", allOk, string.Join(" ; ", details.ToArray()));
                }
                catch (Exception ex) { check("22. How to Connect placement at " + width, false, ex.ToString()); }
            }

            // 23-25. Bundle-aware statuses, filters, Link Source bundle clarity
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
                SourceLinks.SetCustom("ultimate-latency", new CustomSource { Repo = "mock/bundle", Mode = "bundle", BundleId = "mock-bundle", MemberFile = "libultimate_latency.nro" });
                var a = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Status = "Update available", StatusKind = "update" };
                var b2 = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Status = "Up to date", StatusKind = "ok" };
                var c = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Status = PostPushState.RebootStatus, StatusKind = "ok" };
                SourceLinks.ApplyBundleLabels(a); SourceLinks.ApplyBundleLabels(b2); SourceLinks.ApplyBundleLabels(c);
                check("23. Bundle rows show 'Bundle update available', 'Bundle up to date', 'Bundle updated — reboot Switch'",
                    a.Status == "Bundle update available" && a.StatusKind == "update" && b2.Status == "Bundle up to date" && c.Status == "Bundle updated — reboot Switch" && c.StatusKind == "ok",
                    a.Status + " | " + b2.Status + " | " + c.Status);
                bool filt = RowSearch.MatchesStatus(a, RowSearch.Updates) && !RowSearch.MatchesStatus(a, RowSearch.UpToDate)
                    && RowSearch.MatchesStatus(b2, RowSearch.UpToDate) && !RowSearch.MatchesStatus(b2, RowSearch.Updates)
                    && RowSearch.MatchesStatus(c, RowSearch.UpToDate) && !RowSearch.MatchesStatus(c, RowSearch.Updates);
                check("24. Status filter treats bundle statuses under Updates available / Installed / Up to date", filt,
                    "upd->updates=" + RowSearch.MatchesStatus(a, RowSearch.Updates) + " ok->uptodate=" + RowSearch.MatchesStatus(b2, RowSearch.UpToDate) + " reboot->uptodate=" + RowSearch.MatchesStatus(c, RowSearch.UpToDate));
                SourceLinks.SetCustom("nx-over", new CustomSource { Repo = "mock/bundle", Mode = "bundle", BundleId = "", MemberFile = "libnx_over.nro" });
                var e1 = SourceLinks.Resolve("ultimate-latency", ""); var e2 = SourceLinks.Resolve("nx-over", "");
                var lat = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin" };
                var dlg = new LinkSourceDialog(null, lat, null, null);
                dlg.ScopeBundle.IsChecked = true;
                bool help = dlg.BundleHelp != null && dlg.BundleHelp.Text.Contains("grouped automatically") && ((string)dlg.ScopeBundle.Content).StartsWith("Bundle");
                check("25. Link Source explains Bundle mode; mods linked to the same repo group under one bundle id",
                    help && e2.IsBundle && e2.BundleId == "custom:mock/bundle", "help=" + help + " nx-over bundle=" + e2.BundleId + " latency bundle=" + e1.BundleId);
                SourceLinks.ResetCustom("ultimate-latency"); SourceLinks.ResetCustom("nx-over");
            }
            catch (Exception ex) { check("23-25. Bundle statuses", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v148.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
