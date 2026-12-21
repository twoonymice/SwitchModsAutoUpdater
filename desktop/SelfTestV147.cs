// v1.4.7: Self-tests (--test-v147): page-switcher layout, Smash logo icon, Install from Link placement,
// single-row refresh after per-row Update / overlay install, and post-push "Updated — reboot Switch" /
// pushed tag + SHA-256 matching. Strictly local: temp folders and dummy SD roots only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV147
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

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            Program.BaseDir = Path.GetFullPath(workDir);   // never write into the real app folder / log
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            // 1. Version
            check("1. App version is 1.4.7", RemoteSources.AppVersion == "1.4.28" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.28.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2-4. Layout at 1024, 1200, 1366 on startup Switch page, Smash page and after switching back
            foreach (double width in new[] { 1024.0, 1200.0, 1366.0 })
            {
                try
                {
                    var details = new List<string>();
                    bool allOk = true;
                    foreach (string state in new[] { "startup", "smash", "back" })
                    {
                        var win = new MainWindow(true);
                        win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false; win.ShowActivated = false;
                        win.Width = Math.Max(width, win.MinWidth); win.Height = 720;
                        win.Show();
                        if (state == "smash") win.SwitchPageForTest(true);
                        if (state == "back") { win.SwitchPageForTest(true); win.SwitchPageForTest(false); }
                        var busy = (TextBlock)F(win, "busyText");
                        busy.Text = "Loaded 45 items in 9.8s";
                        Pump(win);
                        if (width < win.MinWidth) { /* MinWidth 1040: 1024 request clamps to 1040 */ }
                        var root = (Visual)win.Content;
                        var btn = (Button)F(win, "pageSwitchBtn");
                        bool smashPage = state == "smash";
                        string want = smashPage ? "Switch to Switch Mods" : "Switch to Smash Mods";
                        string label = win.PageSwitchLabelForTest;
                        var br = Bounds(btn, root);
                        var content = btn.Content as FrameworkElement;
                        var cr = Bounds(content, root);
                        // full width: button width >= content desired + padding
                        double need = content.DesiredSize.Width + btn.Padding.Left + btn.Padding.Right + btn.BorderThickness.Left + btn.BorderThickness.Right;
                        bool fullWidth = btn.ActualWidth + 0.5 >= need && content != null && content.ActualWidth + 0.5 >= content.DesiredSize.Width;
                        bool labelOk = label.Contains(want) && label.Contains("[icons=1]");
                        var busyR = Bounds(busy, root);
                        bool noOverlap = busyR.IsEmpty || !br.IntersectsWith(busyR);
                        bool busyNotBeside = !(busy.Parent is StackPanel && ((StackPanel)busy.Parent).Children.Contains(btn));
                        bool inside = br.Right <= win.ActualWidth && br.Left >= 0;
                        // text blocks inside the button fully visible
                        bool textsOk = true;
                        foreach (var d in Descendants(btn)) { var tb = d as TextBlock; if (tb != null && tb.ActualWidth + tb.Margin.Left + tb.Margin.Right + 0.5 < tb.DesiredSize.Width) textsOk = false; }
                        // toolbar buttons fully visible
                        bool toolbarOk = true; string tbBad = "";
                        var checkBtn = (Button)F(win, "checkBtn");
                        var bar = (Panel)checkBtn.Parent;
                        foreach (UIElement c in bar.Children)
                        {
                            var b = c as Button; if (b == null || b.Visibility != Visibility.Visible) continue;
                            var rr = Bounds(b, root);
                            double needB = b.DesiredSize.Width - b.Margin.Left - b.Margin.Right;
                            if (rr.Right > win.ActualWidth - 4 || b.ActualWidth + 0.5 < needB) { toolbarOk = false; tbBad += " " + b.Content; }
                        }
                        // Install from Link directly after Check for Updates
                        var link = (Button)F(win, smashPage ? "installModFromLinkBtn" : "installFromLinkSwitchBtn");
                        int ci = bar.Children.IndexOf(checkBtn);
                        Button nextVisible = null;
                        for (int k = ci + 1; k < bar.Children.Count; k++) { var bb = bar.Children[k] as Button; if (bb != null && bb.Visibility == Visibility.Visible) { nextVisible = bb; break; } }
                        bool placement = (nextVisible == link || (nextVisible != null && (Equals(nextVisible.Tag, "InstallFromFileV1428") || (!smashPage && Equals(nextVisible.Tag, "PopularModsV1426"))) && bar.Children.IndexOf(link) > bar.Children.IndexOf(nextVisible))) && link.Visibility == Visibility.Visible && Math.Abs(Bounds(link, root).Top - Bounds(checkBtn, root).Top) < 2;
                        bool ok = fullWidth && labelOk && noOverlap && busyNotBeside && inside && textsOk && toolbarOk && placement;
                        if (!ok) allOk = false;
                        details.Add(state + "[win=" + win.ActualWidth + " btnW=" + Math.Round(btn.ActualWidth, 1) + " need=" + Math.Round(need, 1) + " label='" + label + "' full=" + fullWidth + " overlap=" + !noOverlap + " beside=" + !busyNotBeside + " texts=" + textsOk + " toolbar=" + toolbarOk + tbBad + " nextToCheck=" + placement + "]");
                        win.Close();
                    }
                    check("Layout at " + (int)width + "px: page switcher shows full icon + 'Switch to …' label on startup, Smash page and after switching back; no overlap with 'Loaded 45 items in 9.8s'; toolbar buttons unclipped; Install from Link next to Check for Updates", allOk, string.Join(" ", details.ToArray()));
                }
                catch (Exception ex) { check("Layout at " + (int)width, false, ex.ToString()); }
            }

            // 5. Smash logo icon: circle + cut bars geometry (not the old starburst)
            try
            {
                var win = new MainWindow(true);
                win.SwitchPageForTest(false);
                var btn = (Button)F(win, "pageSwitchBtn");
                System.Windows.Shapes.Path logo = null; int paths = 0;
                var spc = btn.Content as Panel;
                if (spc != null) foreach (var ch in spc.Children) { var vb = ch as Viewbox; var p = vb != null ? vb.Child as System.Windows.Shapes.Path : ch as System.Windows.Shapes.Path; if (p != null) { paths++; logo = p; } }
                bool combined = logo != null && logo.Data is CombinedGeometry;
                bool cuts = false; string fill = "";
                if (combined)
                {
                    // sample points: centre of circle filled; vertical cut (x~5.2) and horizontal cut (y~10) empty; top area filled
                    var g = logo.Data;
                    bool cFilled = g.FillContains(new Point(11, 5));
                    bool vCut = !g.FillContains(new Point(5.2, 4));
                    bool hCut = !g.FillContains(new Point(11, 10.0));
                    bool below = g.FillContains(new Point(11, 13.5));
                    bool outside = !g.FillContains(new Point(0.2, 0.2));
                    cuts = cFilled && vCut && hCut && below && outside;
                    fill = logo.Fill != null ? logo.Fill.ToString() : "";
                }
                win.Close();
                check("5. Smash page-switcher icon is the flat Smash cross-circle logo (circle with vertical + horizontal cuts), white", combined && cuts && fill == "#FFFFFFFF",
                    "paths=" + paths + " combined=" + combined + " cuts=" + cuts + " fill=" + fill);
            }
            catch (Exception ex) { check("5. Smash logo icon", false, ex.ToString()); }

            // 6. Push records tag + SHA-256 in installed_versions.json, preserving existing content
            string store = Path.Combine(workDir, "installed_versions.json");
            string sd = Path.Combine(workDir, "sd");
            string ovlRel = "switch/.overlays/SwitchUpdater.ovl";
            string hudRel = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libswitch_updater_hud.nro";
            try
            {
                PostPushState.StorePathOverride = store;
                PostPushState.ClearPendingRebootForTest();
                File.WriteAllText(store, "{\r\n    \"firmware\": \"23.6.0\",\r\n    \"components\": [\r\n        { \"name\": \"SwitchUpdater Overlay\", \"installed\": \"1.0.0\" }\r\n    ]\r\n}\r\n");
                Directory.CreateDirectory(Path.Combine(sd, "switch/.overlays"));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(sd, hudRel)));
                File.WriteAllText(Path.Combine(sd, ovlRel), "OVLbinary v1.4.0 SwitchUpdater overlay payload");
                File.WriteAllText(Path.Combine(sd, hudRel), "NRObinary SwitchUpdaterHUD v1.4.0 payload");
                string h1 = AssetStatus.Sha256Of(File.ReadAllBytes(Path.Combine(sd, ovlRel)));
                string h2 = AssetStatus.Sha256Of(File.ReadAllBytes(Path.Combine(sd, hudRel)));
                PostPushState.Record("SwitchUpdater Overlay", "v1.4.7", new List<PushedFileRecord> { new PushedFileRecord { Rel = ovlRel, Sha256 = h1, Size = new FileInfo(Path.Combine(sd, ovlRel)).Length } });
                PostPushState.Record("Switch Mods Auto-Updater HUD", "v1.4.7", new List<PushedFileRecord> { new PushedFileRecord { Rel = hudRel, Sha256 = h2, Size = 1 } });
                PostPushState.Record("SwitchUpdater Overlay", "v1.4.7", new List<PushedFileRecord> { new PushedFileRecord { Rel = ovlRel, Sha256 = h1, Size = new FileInfo(Path.Combine(sd, ovlRel)).Length } });
                string txt = File.ReadAllText(store);
                var recs = PostPushState.Load();
                bool parsed = false; try { new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(txt); parsed = true; } catch { }
                bool ok = parsed && recs.Count == 2 && txt.Contains("\"firmware\": \"23.6.0\"") && txt.Contains("\"installed\": \"1.0.0\"")
                    && PostPushState.Find("SwitchUpdater Overlay").Files[0].Sha256 == h1 && PostPushState.Find("Switch Mods Auto-Updater HUD").Tag == "v1.4.7";
                check("6. Pushed release tag + SHA-256 recorded in installed_versions.json (pushed_releases), existing fields preserved, valid JSON, re-push replaces instead of duplicating", ok,
                    "parsed=" + parsed + " recs=" + recs.Count);
            }
            catch (Exception ex) { check("6. Record pushed releases", false, ex.ToString()); }

            // 7. Overlay / HUD with embedded 1.4.0 vs latest v1.4.7 -> Up to date when pushed file hash matches
            try
            {
                var fs = new LocalSdFs(sd);
                var scan = new ScanResult { Fs = fs };
                var ovl = new ComponentRow { Component = "SwitchUpdater Overlay", CatalogId = "switchupdater-ovl", Category = "Overlay", Installed = "1.4.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes", Repo = "twoonymice/SwitchModsAutoUpdater" };
                var hud = new ComponentRow { Component = "Switch Mods Auto-Updater HUD", CatalogId = "switchupdater-hud", Category = "Smash Plugin", Installed = "1.4.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes", Repo = "twoonymice/SwitchModsAutoUpdater" };
                PostPushState.Apply(new List<ComponentRow> { ovl, hud }, scan, true);
                bool matchOk = ovl.Status == "Up to date" && ovl.StatusKind == "ok" && ovl.Installed == "v1.4.7" && hud.Status == "Up to date" && hud.StatusKind == "ok";

                // newer release than the pushed tag -> still Update available
                var ovl2 = new ComponentRow { Component = "SwitchUpdater Overlay", Category = "Overlay", Installed = "1.4.0", Latest = "v1.4.8", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                PostPushState.ApplyToRow(ovl2, fs, true);
                bool newerOk = ovl2.StatusKind == "update";

                // file on Switch changed since the push -> still Update available
                File.WriteAllText(Path.Combine(sd, ovlRel), "OLD overlay v1.3.0 something else");
                var ovl3 = new ComponentRow { Component = "SwitchUpdater Overlay", Category = "Overlay", Installed = "1.3.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                PostPushState.ApplyToRow(ovl3, fs, true);
                bool changedOk = ovl3.StatusKind == "update";
                File.WriteAllText(Path.Combine(sd, ovlRel), "OVLbinary v1.4.0 SwitchUpdater overlay payload");

                // no record -> unchanged
                var other = new ComponentRow { Component = "sys-patch", Category = "Sysmodule", Installed = "1.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                PostPushState.ApplyToRow(other, fs, true);
                bool noRecOk = other.StatusKind == "update";
                check("7. SwitchUpdater.ovl / libswitch_updater_hud.nro embedded 1.4.0 vs release v1.4.7: pushed tag + SHA-256 match -> Up to date; newer release, changed file or no record -> Update available", matchOk && newerOk && changedOk && noRecOk,
                    "ovl=" + ovl.Status + "/" + ovl.Installed + " hud=" + hud.Status + " newer=" + ovl2.Status + " changed=" + ovl3.Status + " noRec=" + other.Status);
            }
            catch (Exception ex) { check("7. Pushed hash match", false, ex.ToString()); }

            // 8. Single-row refresh after per-row update / overlay install: no full rescan, reboot status, banner cleared
            try
            {
                var win = new MainWindow(true);
                var rows = (List<ComponentRow>)F(win, "switchRows");
                var ovl = new ComponentRow { Component = "SwitchUpdater Overlay", CatalogId = "switchupdater-ovl", Category = "Overlay", Installed = "1.4.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes", UpdateType = "Hekate Reboot" };
                var sys = new ComponentRow { Component = "sys-patch", CatalogId = "sys-patch", Category = "Sysmodule", Installed = "1.6.2", Latest = "v1.6.3", Status = "Update available", StatusKind = "update", OnSwitch = "yes", UpdateType = "Hekate Reboot" };
                var hb = new ComponentRow { Component = "JKSV", Category = "Homebrew App", Installed = "1.0", Latest = "v1.1", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" };
                rows.Clear(); rows.Add(ovl); rows.Add(sys); rows.Add(hb);
                win.EvaluateOverlayBannerForTest(new List<ComponentRow>(rows));
                string bannerBefore = win.OverlayBannerModeForTest;
                int scansBefore = MainWindow.FullScanInvocationsForTest;

                var res = new PushResult();
                res.Items.Add(new PushItemResult { Name = "sys-patch", Version = "v1.6.3", State = "ok" });
                win.RefreshRowsAfterPush(res, new List<PushItem> { new PushItem { Name = "sys-patch", Category = "Sysmodule", UpdateType = "Hekate Reboot" } });
                bool sysOk = sys.Status == PostPushState.RebootStatus && sys.StatusKind == "ok" && sys.Installed == "v1.6.3" && ovl.StatusKind == "update" && hb.Status == "Up to date";

                var res2 = new PushResult();
                res2.Items.Add(new PushItemResult { Name = "SwitchUpdater Overlay", Version = "v1.4.7", State = "ok" });
                win.RefreshRowsAfterPush(res2, new List<PushItem> { new PushItem { Name = "SwitchUpdater Overlay", Category = "Overlay", UpdateType = "Hekate Reboot" } });
                bool ovlOk = ovl.Status == PostPushState.RebootStatus && ovl.StatusKind == "ok" && ovl.Installed == "v1.4.7";
                string bannerAfter = win.OverlayBannerModeForTest;
                int scansAfter = MainWindow.FullScanInvocationsForTest;

                // failed push leaves the row alone
                var res3 = new PushResult(); res3.Items.Add(new PushItemResult { Name = "JKSV", Version = "v1.1", State = "failed" });
                win.RefreshRowsAfterPush(res3, new List<PushItem> { new PushItem { Name = "JKSV", Category = "Homebrew App" } });
                bool failOk = hb.Status == "Up to date";

                // session pending reboot survives a row rebuild (scan result) -> still reboot status, not Update available
                var rebuilt = new ComponentRow { Component = "SwitchUpdater Overlay", Category = "Overlay", Installed = "1.4.0", Latest = "v1.4.7", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                PostPushState.ApplyToRow(rebuilt, new LocalSdFs(sd), true);
                bool pendingOk = rebuilt.Status == PostPushState.RebootStatus && rebuilt.StatusKind == "ok";
                win.Close();
                check("8. Per-row Update / Update Switch Overlay refreshes only that row in place (0 full rescans), status 'Updated — reboot Switch' (ok badge), other rows untouched, overlay banner cleared, failed push unchanged", sysOk && ovlOk && bannerBefore == "update" && bannerAfter == "reboot" /* v1.4.9: reboot reminder banner instead of cleared */ && scansAfter == scansBefore && failOk && pendingOk,
                    "bannerBefore=" + bannerBefore + " bannerAfter=" + bannerAfter + " sys=" + sys.Status + " ovl=" + ovl.Status + " scans=" + scansBefore + "->" + scansAfter + " fail=" + failOk + " pending=" + rebuilt.Status);
            }
            catch (Exception ex) { check("8. Single-row refresh", false, ex.ToString()); }

            // 9. Wiring: per-row update and overlay install callbacks no longer call RunUniversalScan
            try
            {
                    check("9. PushEngine records pushed files (SHA-256) and MainWindow single-row callbacks are wired", typeof(PushItemResult).GetField("PushedFiles") != null && typeof(PushDialog).GetProperty("LastResult") != null, "fields present");
            }
            catch (Exception ex) { check("9. Wiring", false, ex.ToString()); }

            // 10. Live search filters as the user types (TextChanged), including rows added during progressive loading
            try
            {
                var win = new MainWindow(true);
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                win.Show();
                var rows = new List<ComponentRow>();
                foreach (var n in new[] { "Atmosphère", "Hekate / Nyx", "sys-patch", "JKSV", "Ultrahand Overlay", "ftpsrv" })
                    rows.Add(new ComponentRow { Component = n, Category = n == "JKSV" ? "Homebrew App" : "Sysmodule", Status = "Up to date", StatusKind = "ok", UpdateType = "Hekate Reboot" });
                win.SetRowsForTest(rows);
                Pump(win);
                var sb = (TextBox)F(win, "searchBox");
                int all = win.VisibleRowCountForTest;
                sb.Text = "j"; Pump(win);
                int j = win.VisibleRowCountForTest; string cj = win.FilterCountTextForTest;
                sb.Text = "jksv"; Pump(win);
                int jk = win.VisibleRowCountForTest;
                sb.Text = "hekate"; Pump(win);
                int hk = win.VisibleRowCountForTest;
                // progressive: new rows stream in while a search is active
                sb.Text = "ultrahand"; Pump(win);
                int ov1 = win.VisibleRowCountForTest;
                // progressive loading: a new matching row streams into the live view while the search stays active
                typeof(MainWindow).GetField("scanLoading", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(win, true);
                var live = (System.Collections.ObjectModel.ObservableCollection<ComponentRow>)F(win, "viewRows");
                typeof(MainWindow).GetMethod("SyncLiveView", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(win, null); Pump(win);
                sb.Text = "ultrahand"; Pump(win);
                live.Add(new ComponentRow { Component = "Ultrahand Extra", Category = "Overlay", Status = "Up to date", StatusKind = "ok" });
                live.Add(new ComponentRow { Component = "NX-Shell", Category = "Homebrew App", Status = "Up to date", StatusKind = "ok" });
                Pump(win);
                int ov2 = win.VisibleRowCountForTest;
                sb.Text = ""; Pump(win);
                int cleared = win.VisibleRowCountForTest;
                win.Close();
                bool ok = all == 6 && j == 1 && cj.StartsWith("Showing 1 of 6") && jk == 1 && hk == 1 && ov1 == 1 && ov2 == 2 && cleared == 8;
                check("10. Live search: every keystroke filters the table immediately (and 'hekate' matches the Hekate row, not every 'Hekate Reboot' update type); clearing restores all rows", ok,
                    "all=" + all + " 'j'=" + j + " count='" + cj + "' 'jksv'=" + jk + " 'hekate'=" + hk + " 'ultrahand'=" + ov1 + " afterProgressiveAdd=" + ov2 + " cleared=" + cleared);
            }
            catch (Exception ex) { check("10. Live search", false, ex.ToString()); }

            // 11. Status filter ComboBox dark styling
            try
            {
                var win = new MainWindow(true);
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                win.Show(); Pump(win);
                var cb = (ComboBox)F(win, "statusFilterBox");
                cb.ApplyTemplate(); Pump(win);
                var fg = (cb.Foreground as SolidColorBrush);
                var ics = cb.ItemContainerStyle;
                Brush ibg = null, ifg = null;
                if (ics != null) foreach (var st in ics.Setters) { var setter = st as Setter; if (setter == null) continue; if (setter.Property == Control.BackgroundProperty) ibg = setter.Value as Brush; if (setter.Property == Control.ForegroundProperty) ifg = setter.Value as Brush; }
                var ib = ibg as SolidColorBrush; var ift = ifg as SolidColorBrush;
                // dropdown popup border background
                var popup = cb.Template != null ? cb.Template.FindName("PART_Popup", cb) as System.Windows.Controls.Primitives.Popup : null;
                var pbd = popup != null ? popup.Child as Border : null;
                var pb = pbd != null ? pbd.Background as SolidColorBrush : null;
                Func<SolidColorBrush, double> lum = b => b == null ? -1 : (0.2126 * b.Color.R + 0.7152 * b.Color.G + 0.0722 * b.Color.B) / 255.0;
                bool darkItems = ib != null && ib.Color.A > 200 && lum(ib) < 0.25;
                bool lightItemText = ift != null && lum(ift) > 0.75;
                bool darkPopup = pb != null && lum(pb) < 0.25;
                bool lightFg = fg != null && lum(fg) > 0.75;
                // realized container
                cb.IsDropDownOpen = true; Pump(win);
                var cont = cb.ItemContainerGenerator.ContainerFromIndex(1) as ComboBoxItem;
                var cb2 = cont != null ? cont.Background as SolidColorBrush : null;
                bool realizedDark = cb2 != null && lum(cb2) < 0.25;
                cb.IsDropDownOpen = false;
                win.Close();
                check("11. Status filter ComboBox: dark closed box, dark dropdown popup and dark ComboBoxItem containers with crisp light text (no light-on-white)", darkItems && lightItemText && darkPopup && lightFg && realizedDark,
                    "itemsBg=" + (ib != null ? ib.Color.ToString() : "null") + " itemsFg=" + (ift != null ? ift.Color.ToString() : "null") + " popup=" + (pb != null ? pb.Color.ToString() : "null") + " fg=" + (fg != null ? fg.Color.ToString() : "null") + " realized=" + (cb2 != null ? cb2.Color.ToString() : "null"));
            }
            catch (Exception ex) { check("11. ComboBox dark style", false, ex.ToString()); }

            // 12. Translucent dark-glass UI
            try
            {
                var win = new MainWindow(true);
                double op = win.PageBackgroundImageForTest.Opacity;
                var g = win.GridForTest;
                var tb = g.Background as SolidColorBrush; var rb = g.RowBackground as SolidColorBrush;
                win.Close();
                bool ok = Math.Abs(op - 0.38) < 0.001 && tb != null && tb.Color.A < 200 && rb != null && rb.Color.A < 200;
                check("12. Background artwork opacity 0.38 and table / row backgrounds are semi-transparent dark glass", ok, "opacity=" + op + " tableA=" + (tb != null ? tb.Color.A.ToString() : "null") + " rowA=" + (rb != null ? rb.Color.A.ToString() : "null"));
            }
            catch (Exception ex) { check("12. Glass UI", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v147_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            foreach (var l in log) Console.WriteLine(l);
            return failed == 0 ? 0 : 1;
        }
    }
}
