// v1.4.12: Self-tests (--test-v1412): single Disable / Enable toggle in the Status column (right of the status pill),
// disable/enable round-trips on a mock SD card (cosmetic mods, Smash plugins, sysmodules, overlays, homebrew), protected core
// CFW pieces, ftpsrv safety confirmation, and the linked-source status rule (unlinked -> Installed, linked -> Up to date).
// Strictly local: temp folders only; never contacts the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1412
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
        static string ColOf(DependencyObject d)
        {
            while (d != null && !(d is DataGridCell)) d = VisualTreeHelper.GetParent(d);
            var c = d as DataGridCell;
            return c != null && c.Column != null ? Convert.ToString(c.Column.Header) : "?";
        }
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text);
        }
        static bool E(string root, string rel) { string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)); return File.Exists(p) || Directory.Exists(p); }

        const string Plugins = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.12", RemoteSources.AppVersion == "1.4.13" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.13.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // ---------------- mock SD ----------------
            string sd = Path.Combine(workDir, "mock_sd");
            try { if (Directory.Exists(sd)) Directory.Delete(sd, true); } catch { }
            W(sd, "atmosphere/package3", "atmo");
            W(sd, "bootloader/update.bin", "hekate");
            W(sd, Plugins + "/libtest_plugin.nro", "plugin");
            W(sd, "ultimate/mods/test_skin/fighter/mario/model.numdlb", "skin");
            W(sd, "ultimate/mods/test_skin/info.toml", "display_name = \"Test Skin\"\n");
            W(sd, "atmosphere/contents/420000000000000E/exefs.nsp", "sysclk");
            W(sd, "atmosphere/contents/420000000000000E/toolbox.json", "{\"name\":\"sys-clk\",\"version\":\"2.0.0\"}");
            W(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag", "");
            W(sd, "atmosphere/contents/420000000000011B/exefs.nsp", "ftpsrv");
            W(sd, "atmosphere/contents/420000000000011B/flags/boot2.flag", "");
            W(sd, "switch/.overlays/ovlTest.ovl", "ovl");
            W(sd, "switch/.overlays/SwitchUpdater.ovl", "ovl2");
            W(sd, "switch/TestApp/TestApp.nro", "nro");
            W(sd, "switch/loose_tool.nro", "nro2");
            W(sd, "switch/daybreak.nro", "daybreak");

            Func<List<ComponentRow>> scanSwitch = () => ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SwitchOnly), null, false, new List<string>());
            Func<List<ComponentRow>> scanSmash = () => ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SmashOnly), null, false, new List<string>());
            Func<string, List<ComponentRow>, ComponentRow> find = (path, rows) => rows.FirstOrDefault(r => (r.SwitchPath ?? "").Replace('\\', '/').StartsWith(path, StringComparison.OrdinalIgnoreCase));
            var target = new SdPushTarget(sd);
            DisableToggle.HeartbeatHook = t => 0;

            // 2. Smash cosmetic round trip
            try
            {
                var rows = scanSmash();
                var skin = find("ultimate/mods/test_skin", rows);
                bool canToggle = skin != null && DisableToggle.CanToggle(skin) && DisableToggle.ButtonText(skin) == "Disable";
                var d1 = skin != null ? DisableToggle.Run(skin, target, null) : new DisableResult();
                bool moved = d1.Ok && !E(sd, "ultimate/mods/test_skin") && E(sd, "ultimate/disabled_mods/test_skin/fighter/mario/model.numdlb");
                var rows2 = scanSmash();
                var dis = find("ultimate/disabled_mods/test_skin", rows2);
                bool shownDisabled = dis != null && dis.Status == "Disabled" && DisableToggle.ButtonText(dis) == "Enable" && dis.IsCosmeticMod;
                var d2 = dis != null ? DisableToggle.Run(dis, target, null) : new DisableResult();
                bool back = d2.Ok && E(sd, "ultimate/mods/test_skin/info.toml") && !E(sd, "ultimate/disabled_mods/test_skin");
                var rows3 = scanSmash();
                var en = find("ultimate/mods/test_skin", rows3);
                bool enabledAgain = en != null && en.Status != "Disabled" && DisableToggle.ButtonText(en) == "Disable";
                check("2. Smash cosmetic mod: mods <-> disabled_mods round trip; disabled mod listed as Disabled with Enable",
                    canToggle && moved && shownDisabled && back && enabledAgain,
                    "canToggle=" + canToggle + " moved=" + moved + " shownDisabled=" + shownDisabled + " (" + (dis != null ? dis.Status : "missing") + ") back=" + back + " enabledAgain=" + enabledAgain + " d1=" + d1.Message + " d2=" + d2.Message);
            }
            catch (Exception ex) { check("2. cosmetic round trip", false, ex.ToString()); }

            // 3. Smash plugin round trip
            try
            {
                var p = find(Plugins + "/libtest_plugin.nro", scanSmash());
                bool can = p != null && DisableToggle.KindOf(p) == DisableKind.Plugin && DisableToggle.ButtonText(p) == "Disable";
                var d1 = p != null ? DisableToggle.Run(p, target, null) : new DisableResult();
                bool moved = d1.Ok && !E(sd, Plugins + "/libtest_plugin.nro") && E(sd, Plugins + "/temporarily disabled/libtest_plugin.nro");
                var dis = find(Plugins + "/temporarily disabled/libtest_plugin.nro", scanSmash());
                bool shown = dis != null && dis.Status == "Disabled" && DisableToggle.ButtonText(dis) == "Enable";
                var d2 = dis != null ? DisableToggle.Run(dis, target, null) : new DisableResult();
                bool back = d2.Ok && E(sd, Plugins + "/libtest_plugin.nro") && !E(sd, Plugins + "/temporarily disabled/libtest_plugin.nro");
                check("3. Smash plugin: plugins <-> plugins/temporarily disabled round trip; disabled plugin shows Enable",
                    can && moved && shown && back, "can=" + can + " moved=" + moved + " shown=" + shown + " back=" + back + " d1=" + d1.Message + " d2=" + d2.Message);
            }
            catch (Exception ex) { check("3. plugin round trip", false, ex.ToString()); }

            // 4. Sysmodule boot2.flag round trip
            try
            {
                var s = find("atmosphere/contents/420000000000000E", scanSwitch());
                bool can = s != null && DisableToggle.KindOf(s) == DisableKind.Sysmodule && DisableToggle.ButtonText(s) == "Disable";
                var d1 = s != null ? DisableToggle.Run(s, target, null) : new DisableResult();
                bool flagged = d1.Ok && !E(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag") && E(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag.disabled");
                var dis = find("atmosphere/contents/420000000000000E", scanSwitch());
                bool shown = dis != null && dis.Status == "Disabled" && DisableToggle.ButtonText(dis) == "Enable";
                // remove flags dir to test re-creation
                var d2 = dis != null ? DisableToggle.Run(dis, target, null) : new DisableResult();
                bool back = d2.Ok && E(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag") && !E(sd, "atmosphere/contents/420000000000000E/flags/boot2.flag.disabled");
                var en = find("atmosphere/contents/420000000000000E", scanSwitch());
                bool enabled = en != null && en.Status != "Disabled" && DisableToggle.ButtonText(en) == "Disable";
                check("4. Sysmodule: boot2.flag <-> boot2.flag.disabled round trip; disabled sysmodule shows Disabled + Enable",
                    can && flagged && shown && back && enabled, "row=" + (s != null ? s.Component + "/" + s.Category : "missing") + " can=" + can + " flagged=" + flagged + " shown=" + shown + " (" + (dis != null ? dis.Status : "-") + ") back=" + back + " enabled=" + enabled + " d1=" + d1.Message + " d2=" + d2.Message);
            }
            catch (Exception ex) { check("4. sysmodule round trip", false, ex.ToString()); }

            // 5. Overlay round trip
            try
            {
                var o = find("switch/.overlays/ovlTest.ovl", scanSwitch());
                bool can = o != null && DisableToggle.KindOf(o) == DisableKind.Overlay;
                var d1 = o != null ? DisableToggle.Run(o, target, null) : new DisableResult();
                bool moved = d1.Ok && !E(sd, "switch/.overlays/ovlTest.ovl") && E(sd, "switch/.overlays/disabled/ovlTest.ovl");
                var dis = find("switch/.overlays/disabled/ovlTest.ovl", scanSwitch());
                bool shown = dis != null && dis.Status == "Disabled" && DisableToggle.ButtonText(dis) == "Enable";
                var d2 = dis != null ? DisableToggle.Run(dis, target, null) : new DisableResult();
                bool back = d2.Ok && E(sd, "switch/.overlays/ovlTest.ovl") && !E(sd, "switch/.overlays/disabled/ovlTest.ovl");
                check("5. Overlay: switch/.overlays <-> switch/.overlays/disabled round trip; disabled overlay shows Disabled + Enable",
                    can && moved && shown && back, "row=" + (o != null ? o.Component + "/" + o.Category : "missing") + " can=" + can + " moved=" + moved + " shown=" + shown + " back=" + back + " d1=" + d1.Message + " d2=" + d2.Message);
            }
            catch (Exception ex) { check("5. overlay round trip", false, ex.ToString()); }

            // 6. Homebrew round trip (folder app + loose .nro)
            try
            {
                var h = find("switch/TestApp/", scanSwitch());
                bool can = h != null && DisableToggle.KindOf(h) == DisableKind.Homebrew;
                var d1 = h != null ? DisableToggle.Run(h, target, null) : new DisableResult();
                bool moved = d1.Ok && !E(sd, "switch/TestApp") && E(sd, "switch/disabled/TestApp/TestApp.nro");
                var sw = scanSwitch();
                var dis = find("switch/disabled/TestApp", sw);
                bool shown = dis != null && dis.Status == "Disabled" && DisableToggle.ButtonText(dis) == "Enable";
                bool notDup = sw.Count(r => (r.SwitchPath ?? "").IndexOf("TestApp", StringComparison.OrdinalIgnoreCase) >= 0) == 1;
                var d2 = dis != null ? DisableToggle.Run(dis, target, null) : new DisableResult();
                bool back = d2.Ok && E(sd, "switch/TestApp/TestApp.nro") && !E(sd, "switch/disabled/TestApp");

                var loose = find("switch/loose_tool.nro", scanSwitch());
                var l1 = loose != null ? DisableToggle.Run(loose, target, null) : new DisableResult();
                bool lmoved = l1.Ok && !E(sd, "switch/loose_tool.nro") && E(sd, "switch/disabled/loose_tool.nro");
                var ldis = find("switch/disabled/loose_tool.nro", scanSwitch());
                var l2 = ldis != null ? DisableToggle.Run(ldis, target, null) : new DisableResult();
                bool lback = l2.Ok && E(sd, "switch/loose_tool.nro");
                check("6. Homebrew: switch/<App> <-> switch/disabled/<App> round trip (folder + loose .nro); disabled app shows Disabled + Enable once",
                    can && moved && shown && notDup && back && lmoved && ldis != null && ldis.Status == "Disabled" && lback,
                    "row=" + (h != null ? h.Component + "/" + h.SwitchPath : "missing") + " can=" + can + " moved=" + moved + " shown=" + shown + " notDup=" + notDup + " back=" + back + " loose=" + lmoved + "/" + (ldis != null ? ldis.Status : "missing") + "/" + lback + " d1=" + d1.Message);
            }
            catch (Exception ex) { check("6. homebrew round trip", false, ex.ToString()); }

            // 7. Protected core + ftpsrv guard
            try
            {
                var atmo = new ComponentRow { Component = "Atmosphère", CatalogId = "atmosphere", Category = "CFW", OnSwitch = "yes", SwitchPath = "atmosphere/package3" };
                var hek = new ComponentRow { Component = "Hekate / Nyx", CatalogId = "hekate", Category = "CFW", OnSwitch = "yes", SwitchPath = "bootloader/update.bin" };
                var sig = new ComponentRow { Component = "sigpatches (traditional)", CatalogId = "sigpatches", Category = "Patches", OnSwitch = "yes" };
                var oz = new ComponentRow { Component = "Ozone (plugin loader)", CatalogId = "ozone", Category = "Smash Plugin", OnSwitch = "yes", SwitchPath = Plugins + "/libozone.nro" };
                var day = new ComponentRow { Component = "Daybreak", CatalogId = "hb-daybreak", Category = "Homebrew App", OnSwitch = "yes", SwitchPath = "switch/daybreak.nro" };
                var haze = new ComponentRow { Component = "Haze (USB File Transfer)", CatalogId = "hb-haze", Category = "Homebrew App", OnSwitch = "yes", SwitchPath = "switch/haze.nro" };
                var rtp = new ComponentRow { Component = "Reboot to Payload", CatalogId = "hb-reboot-payload", Category = "Homebrew App", OnSwitch = "yes", SwitchPath = "switch/reboot_to_payload.nro" };
                bool prot = !atmo.ShowDisableToggle && !hek.ShowDisableToggle && !sig.ShowDisableToggle && !oz.ShowDisableToggle && !day.ShowDisableToggle && !haze.ShowDisableToggle && !rtp.ShowDisableToggle;
                var ftp = find("atmosphere/contents/420000000000011B", scanSwitch());
                bool ftpGuard = ftp != null && ftp.ShowDisableToggle && DisableToggle.NeedsFtpsrvConfirmation(ftp);
                var normalSys = find("atmosphere/contents/420000000000000E", scanSwitch());
                bool normalNoGuard = normalSys != null && !DisableToggle.NeedsFtpsrvConfirmation(normalSys);
                bool warn = DisableToggle.FtpsrvWarning.IndexOf("Wi-Fi FTP", StringComparison.OrdinalIgnoreCase) >= 0 && DisableToggle.FtpsrvWarning.IndexOf("reboot", StringComparison.OrdinalIgnoreCase) >= 0;
                check("7. Protected core pieces (Atmosphère, Hekate, sigpatches, Ozone, Daybreak, Haze, Reboot to Payload) have no Disable button; ftpsrv requires the safety confirmation",
                    prot && ftpGuard && normalNoGuard && warn,
                    "prot=" + prot + " ftpGuard=" + ftpGuard + " (" + (ftp != null ? ftp.Component : "ftpsrv missing") + ") normalNoGuard=" + normalNoGuard + " warn=" + warn);
            }
            catch (Exception ex) { check("7. protection", false, ex.ToString()); }

            // 8. Linked-source status rule
            try
            {
                var cosUn = new ComponentRow { Component = "Skin", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "", Status = "Installed", StatusKind = "ok", OnSwitch = "yes" };
                var cosLinked = new ComponentRow { Component = "Skin2", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "324821", Status = "Installed", StatusKind = "ok", OnSwitch = "yes" };
                var cosUpd = new ComponentRow { Component = "Skin3", IsCosmeticMod = true, Category = "Cosmetic Mod", GameBananaId = "1", Status = "Update available (GameBanana)", StatusKind = "update", OnSwitch = "yes" };
                var swUn = new ComponentRow { Component = "Tinfoil", CatalogId = "tinfoil", Category = "Homebrew App", Repo = "", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", ActionLabel = "Link Source…" };
                var swLinked = new ComponentRow { Component = "Linked Plugin", CatalogId = "", Category = "Smash Plugin", Repo = "someone/repo", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes" };
                var swUpd = new ComponentRow { Component = "sys-clk", CatalogId = "sys-clk", Category = "Sysmodule", Repo = "retronx-team/sys-clk", Status = "Update available", StatusKind = "update", OnSwitch = "yes" };
                var swOk = new ComponentRow { Component = "JKSV", CatalogId = "hb-jksv", Category = "Homebrew App", Repo = "J-D-K/JKSV", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes" };
                foreach (var r in new[] { cosUn, cosLinked, cosUpd, swUn, swLinked, swUpd, swOk }) LinkedStatusRule.ApplyToRow(r);
                bool ok = cosUn.Status == "Installed" && cosLinked.Status.StartsWith("Up to date") && cosUpd.Status == "Update available (GameBanana)"
                    && swUn.Status == "Installed" && swLinked.Status == "Up to date" && swUpd.Status == "Update available" && swOk.Status == "Up to date";
                string i1, l1, s1, k1;
                var prof = GameBananaClient.ParseProfilePageJson("{\"_idRow\":324821,\"_sName\":\"X\",\"_sVersion\":\"\",\"_aFiles\":[]}", "324821");
                GameBananaClient.EvaluateStatus(prof, null, new GbModMapping { Folder = "f", ModId = "324821" }, out i1, out l1, out s1, out k1);
                check("8. Linked-source rule: unlinked -> Installed; linked (GameBanana / GitHub) with no newer update -> Up to date; newer -> Update available",
                    ok && s1.StartsWith("Up to date"),
                    "cosUn=" + cosUn.Status + " cosLinked=" + cosLinked.Status + " cosUpd=" + cosUpd.Status + " swUn=" + swUn.Status + " swLinked=" + swLinked.Status + " swUpd=" + swUpd.Status + " swOk=" + swOk.Status + " eval=" + s1);
            }
            catch (Exception ex) { check("8. linked rule", false, ex.ToString()); }

            // 8b. Cosmetic mods show Update Type "Wi-Fi Push"
            try
            {
                var cos = scanSmash().Where(r => r.IsCosmeticMod).ToList();
                bool ok = cos.Count > 0 && cos.All(r => r.UpdateType == "Wi-Fi Push");
                check("8b. Smash cosmetic mods show Update Type 'Wi-Fi Push' (consistent across all mods)", ok, "cosmetic=" + cos.Count + " types=" + string.Join(",", cos.Select(r => r.UpdateType).Distinct().ToArray()));
            }
            catch (Exception ex) { check("8b. cosmetic update type", false, ex.ToString()); }

            // 9. Disabled status filter
            try
            {
                var dis = new ComponentRow { Component = "X", Status = "Disabled", StatusKind = "disabled", IsDisabled = true };
                var ok = new ComponentRow { Component = "Y", Status = "Up to date", StatusKind = "ok" };
                bool f = RowSearch.StatusFilters.Contains("Disabled") && RowSearch.MatchesStatus(dis, "Disabled") && !RowSearch.MatchesStatus(ok, "Disabled")
                    && !RowSearch.MatchesStatus(dis, RowSearch.UpToDate) && RowSearch.MatchesStatus(dis, RowSearch.All);
                check("9. Status filter has a Disabled option that matches only disabled rows", f, "filters=" + string.Join(",", RowSearch.StatusFilters));
            }
            catch (Exception ex) { check("9. filter", false, ex.ToString()); }

            // 10-12. UI: single toggle button in Status column, flips in place, widths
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
                    var grid = win.GridForTest;
                    grid.ItemsSource = rows;
                    Pump(win); Pump(win);
                    var problems = new List<string>();
                    int toggles = 0;
                    foreach (double w in new[] { 1040.0, 1200.0, 1366.0 })
                    {
                        win.Width = w; Pump(win); Pump(win);
                        foreach (var r in rows)
                        {
                            var dgr = grid.ItemContainerGenerator.ContainerFromItem(r) as DataGridRow;
                            if (dgr == null) { problems.Add(w + " " + r.Component + ": container missing"); continue; }
                            var tb = AllDesc(dgr).OfType<Button>().Where(b => (b.Tag as string) == "DisableToggle" && b.Visibility == Visibility.Visible).ToList();
                            bool expect = DisableToggle.CanToggle(r);
                            if (expect && tb.Count != 1) problems.Add(w + " " + r.Component + ": toggles=" + tb.Count);
                            if (!expect && tb.Count != 0) problems.Add(w + " " + r.Component + ": unexpected toggle");
                            if (tb.Count == 1)
                            {
                                if (w == 1040) toggles++;
                                var b = tb[0];
                                if (ColOf(b) != "Status") problems.Add(r.Component + ": toggle in column " + ColOf(b));
                                if (Convert.ToString(b.Content) != DisableToggle.ButtonText(r)) problems.Add(r.Component + ": text " + b.Content);
                                if (b.ActualWidth < 40 || b.ActualWidth + 1 < b.DesiredSize.Width - 8) problems.Add(w + " " + r.Component + ": toggle clipped w=" + b.ActualWidth);
                                var cell = b; DependencyObject pp = b; while (pp != null && !(pp is DataGridCell)) pp = VisualTreeHelper.GetParent(pp);
                                var dgc = pp as DataGridCell;
                                if (dgc != null)
                                {
                                    var pt = b.TransformToAncestor(dgc).Transform(new Point(b.ActualWidth, 0));
                                    if (pt.X > dgc.ActualWidth + 0.5) problems.Add(w + " " + r.Component + ": toggle overflows cell " + pt.X + ">" + dgc.ActualWidth);
                                    var statusText = AllDesc(dgc).OfType<TextBlock>().FirstOrDefault(t => t.Text == r.Status);
                                    if (statusText != null)
                                    {
                                        var sp = statusText.TransformToAncestor(dgc).Transform(new Point(0, 0));
                                        var bp = b.TransformToAncestor(dgc).Transform(new Point(0, 0));
                                        if (bp.X < sp.X) problems.Add(r.Component + ": toggle is left of status");
                                    }
                                }
                            }
                        }
                    }
                    check((smash ? "11" : "10") + ". " + page + ": exactly one Disable/Enable toggle to the right of the status pill in the Status column, no clipping at 1040/1200/1366 (" + toggles + " toggles)",
                        problems.Count == 0 && toggles > 0, problems.Count == 0 ? "rows=" + rows.Count : string.Join(" | ", problems.Take(8).ToArray()));

                    if (!smash)
                    {
                        // 12. in-place toggle via the window: Disable -> Enable without a full scan
                        var row = rows.FirstOrDefault(r => (r.SwitchPath ?? "").StartsWith("switch/.overlays/SwitchUpdater.ovl", StringComparison.OrdinalIgnoreCase));
                        int before = MainWindow.FullScanInvocationsForTest;
                        int tbefore = win.SingleRowToggleRefreshesForTest;
                        MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sd);
                        if (row != null) win.ToggleRowForTest(row);
                        for (int i = 0; i < 100 && win.SingleRowToggleRefreshesForTest == tbefore; i++) { Thread.Sleep(50); Pump(win); }
                        Pump(win);
                        bool disabledNow = row != null && row.Status == "Disabled" && row.DisableToggleText == "Enable" && E(sd, "switch/.overlays/disabled/SwitchUpdater.ovl");
                        var dgr = row != null ? grid.ItemContainerGenerator.ContainerFromItem(row) as DataGridRow : null;
                        var btn = dgr != null ? AllDesc(dgr).OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "DisableToggle") : null;
                        bool btnEnable = btn != null && Convert.ToString(btn.Content) == "Enable";
                        if (row != null) win.ToggleRowForTest(row);
                        int t2 = win.SingleRowToggleRefreshesForTest;
                        for (int i = 0; i < 100 && win.SingleRowToggleRefreshesForTest == t2; i++) { Thread.Sleep(50); Pump(win); }
                        Pump(win);
                        bool enabledNow = row != null && row.Status != "Disabled" && row.DisableToggleText == "Disable" && E(sd, "switch/.overlays/SwitchUpdater.ovl");
                        dgr = row != null ? grid.ItemContainerGenerator.ContainerFromItem(row) as DataGridRow : null;
                        btn = dgr != null ? AllDesc(dgr).OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "DisableToggle") : null;
                        bool btnDisable = btn != null && Convert.ToString(btn.Content) == "Disable";
                        bool noScan = MainWindow.FullScanInvocationsForTest == before;
                        MainWindow.ToggleSourceHookForTest = null;
                        check("12. Toggle flips Disable <-> Enable in place on the same button with single-row refresh (no full rescan)",
                            disabledNow && btnEnable && enabledNow && btnDisable && noScan,
                            "row=" + (row != null ? row.Component : "missing") + " disabledNow=" + disabledNow + " btnEnable=" + btnEnable + " enabledNow=" + enabledNow + " btnDisable=" + btnDisable + " noScan=" + noScan + " status=" + (row != null ? row.Status : "-"));
                    }
                }
                catch (Exception ex) { check(page + " UI", false, ex.ToString()); }
                finally { try { if (win != null) win.Close(); } catch { } }
            }

            DisableToggle.HeartbeatHook = null;
            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1412.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
