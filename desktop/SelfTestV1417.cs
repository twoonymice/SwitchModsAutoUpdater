// v1.4.17 self-test suite:
//  1. App version is 1.4.17 (1.4.17.0)
//  2. sigpatches Uninstall deletes atmosphere/kip_patches, bootloader/patches.ini, and sigpatch subfolders in
//     atmosphere/exefs_patches while SPARING atmosphere/exefs_patches/NxThemesInstaller, and SwitchScanner no longer detects sigpatches
//  3. Comma-separated multi-path SwitchPath splits and deletes all listed paths; uninstalling nonexistent paths returns Ok=false (fails loudly)
//  4. In-place Uninstall on Switch Mods and Smash Mods removes ONLY that row, clears conflicts on remaining Smash mods, and increments FullScanCountForTest by 0
//  5. In-place Push Updates completion updates ONLY the pushed rows (Up to date, Updated — reboot Switch, Disabled) with 0 full rescans
//  6. In-place Install from Link (Switch Mods + Smash Skyline plugin) / Push Plugin inserts/updates ONLY the installed row with 0 full rescans
//  7. Conflicts column wording: default ComponentRow.ConflictLabel is "None" (never "—"), and ApplyToRows never sets "—" on any Smash row
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1417
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            Dispatcher.PushFrame(frame);
        }

        static void WriteFile(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content ?? "data", new UTF8Encoding(false));
        }

        static object GetField(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return f != null ? f.GetValue(obj) : null;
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

            // 1. Version
            check("1. App version is 1.4.17 (1.4.17.0)",
                RemoteSources.AppVersion == "1.4.26" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.26.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            string tmpRoot = Path.Combine(Path.GetTempPath(), "sua_test_v1417_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpRoot);

            try
            {
                // 2. sigpatches multi-path Uninstall spares NxThemesInstaller and Scanner no longer detects sigpatches
                try
                {
                    string sd = Path.Combine(tmpRoot, "sd_sigpatches");
                    WriteFile(sd, "atmosphere/package3", "pkg3");
                    WriteFile(sd, "atmosphere/exefs_patches/NxThemesInstaller/11111111.ips", "nxtheme");
                    WriteFile(sd, "atmosphere/exefs_patches/es_patches/22222222.ips", "espatch");
                    WriteFile(sd, "atmosphere/exefs_patches/nfim_ctest/33333333.ips", "nfim");
                    WriteFile(sd, "atmosphere/kip_patches/fs_patches/44444444.ips", "fspatch");
                    WriteFile(sd, "bootloader/patches.ini", "[FS:01]\n.nosigchk=0:0x1:0x1:00,01");

                    var beforeScan = SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SwitchOnly);
                    var sigRow = new ComponentRow
                    {
                        Component = "sigpatches (traditional)",
                        CatalogId = "sigpatches",
                        Category = "Patches",
                        SwitchPath = "atmosphere/exefs_patches, atmosphere/kip_patches, bootloader/patches.ini"
                    };
                    var req = UninstallEngine.BuildRequest(sigRow, new List<CatalogEntry>());
                    var res = UninstallEngine.Run(req, new SdPushTarget(sd), null);
                    var afterScan = SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SwitchOnly);

                    bool nxThemeKept = File.Exists(Path.Combine(sd, "atmosphere", "exefs_patches", "NxThemesInstaller", "11111111.ips"));
                    bool esGone = !Directory.Exists(Path.Combine(sd, "atmosphere", "exefs_patches", "es_patches"));
                    bool nfimGone = !Directory.Exists(Path.Combine(sd, "atmosphere", "exefs_patches", "nfim_ctest"));
                    bool kipGone = !Directory.Exists(Path.Combine(sd, "atmosphere", "kip_patches"));
                    bool iniGone = !File.Exists(Path.Combine(sd, "bootloader", "patches.ini"));
                    bool ok = beforeScan.HasSigpatches && res.Ok && res.DeletedFiles >= 4 && nxThemeKept && esGone && nfimGone && kipGone && iniGone && !afterScan.HasSigpatches;
                    check("2. sigpatches Uninstall removes all 3 sigpatch targets, spares NxThemesInstaller, and SwitchScanner no longer detects sigpatches",
                        ok,
                        "before=" + beforeScan.HasSigpatches + " ok=" + res.Ok + " delFiles=" + res.DeletedFiles + " nxKept=" + nxThemeKept +
                        " esGone=" + esGone + " kipGone=" + kipGone + " iniGone=" + iniGone + " after=" + afterScan.HasSigpatches);
                }
                catch (Exception ex) { check("2. sigpatches Uninstall", false, ex.ToString()); }

                // 3. Comma-separated multi-path split + fail loudly on 0 deletions
                try
                {
                    string sd = Path.Combine(tmpRoot, "sd_multipath");
                    WriteFile(sd, "switch/foo_a/app.nro", "a");
                    WriteFile(sd, "switch/foo_b.nro", "b");

                    var multiRow = new ComponentRow
                    {
                        Component = "MultiTool",
                        Category = "Homebrew App",
                        SwitchPath = "switch/foo_a, switch/foo_b.nro"
                    };
                    var req = UninstallEngine.BuildRequest(multiRow, new List<CatalogEntry>());
                    var res = UninstallEngine.Run(req, new SdPushTarget(sd), null);
                    bool bothGone = !Directory.Exists(Path.Combine(sd, "switch", "foo_a")) && !File.Exists(Path.Combine(sd, "switch", "foo_b.nro"));

                    // Second uninstall on already-gone paths MUST fail loudly (Ok == false)
                    var resMissing = UninstallEngine.Run(req, new SdPushTarget(sd), null);
                    bool failLoud = !resMissing.Ok && resMissing.DeletedFiles == 0 && resMissing.DeletedDirs == 0 &&
                                    (resMissing.Message ?? "").IndexOf("Nothing was removed", StringComparison.OrdinalIgnoreCase) >= 0;

                    check("3. Comma-separated multi-path SwitchPath deletes all targets; 0 deletions fails loudly (Ok=false)",
                        req.TargetPaths.Count == 2 && res.Ok && bothGone && failLoud,
                        "targets=" + req.TargetPaths.Count + " ok1=" + res.Ok + " bothGone=" + bothGone + " ok2=" + resMissing.Ok + " msg2=" + resMissing.Message);
                }
                catch (Exception ex) { check("3. Multi-path + fail loudly", false, ex.ToString()); }

                // 4, 5, 6, 7: MainWindow in-place row operations with 0 full rescans + Conflicts "None" wording
                MainWindow win = null;
                try
                {
                    win = new MainWindow(true);
                    win.WindowStartupLocation = WindowStartupLocation.Manual;
                    win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                    win.Show();
                    Pump(win);

                    int scans0 = win.FullScanCountForTest;

                    // 4a. In-place Uninstall on Switch Mods
                    var swList = (List<ComponentRow>)GetField(win, "switchRows");
                    var smList = (List<ComponentRow>)GetField(win, "smashRows");
                    var allList = (List<ComponentRow>)GetField(win, "allRows");

                    var swAtmo = new ComponentRow { Component = "Atmosphère", CatalogId = "atmosphere", Category = "CFW", Installed = "1.12.3", Latest = "1.12.3", Status = "Up to date", StatusKind = "ok", OnSwitch = "yes", SwitchPath = "atmosphere/package3" };
                    var swSig = new ComponentRow { Component = "sigpatches (traditional)", CatalogId = "sigpatches", Category = "Patches", Installed = "installed", Latest = "—", Status = "Installed", StatusKind = "ok", OnSwitch = "yes", SwitchPath = "atmosphere/exefs_patches, atmosphere/kip_patches, bootloader/patches.ini" };
                    swList.Clear(); swList.Add(swAtmo); swList.Add(swSig);
                    win.SwitchPageForTest(false);
                    win.ShowRowsForTest(new List<ComponentRow>(swList));
                    Pump(win);

                    win.RemoveUninstalledRowInPlace(swSig);
                    Pump(win);
                    bool swRemovedOk = swList.Count == 1 && swList[0] == swAtmo && allList.Count == 1 && win.FullScanCountForTest == scans0;

                    // 4b. In-place Uninstall on Smash Mods clears conflicts on remaining mod without touching SD/FTP
                    ModConflictDetector.Cache.Clear();
                    ModConflictDetector.Cache.ReplaceAll("test_v1417", new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "MarioRed", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fighter/mario/model/body/c00/model.numdlb" } },
                        { "MarioBlue", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "fighter/mario/model/body/c00/model.numdlb" } }
                    });
                    var smA = new ComponentRow { Component = "Mario Red", ModFolder = "MarioRed", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/MarioRed", Status = "Installed", StatusKind = "ok", OnSwitch = "yes" };
                    var smB = new ComponentRow { Component = "Mario Blue", ModFolder = "MarioBlue", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/MarioBlue", Status = "Installed", StatusKind = "ok", OnSwitch = "yes" };
                    smList.Clear(); smList.Add(smA); smList.Add(smB);
                    var initialConf = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                    ModConflictDetector.ApplyToRows(smList, initialConf);
                    win.SwitchPageForTest(true);
                    win.ShowRowsForTest(new List<ComponentRow>(smList));
                    Pump(win);

                    bool hadConflictBefore = smA.ConflictCount == 1 && smB.ConflictCount == 1;
                    win.RemoveUninstalledRowInPlace(smA);
                    Pump(win);
                    bool smRemovedOk = smList.Count == 1 && smList[0] == smB && smB.ConflictCount == 0 && smB.ConflictLabel == "None" && win.FullScanCountForTest == scans0;

                    check("4. In-place Uninstall removes ONLY that row on Switch & Smash Mods, clears Smash conflicts in memory, and triggers 0 full rescans",
                        swRemovedOk && hadConflictBefore && smRemovedOk,
                        "swRemovedOk=" + swRemovedOk + " hadConflict=" + hadConflictBefore + " smBConflict=" + smB.ConflictLabel + " scans=" + scans0 + "->" + win.FullScanCountForTest);

                    // 5. In-place Push Updates completion (Up to date, Reboot, InstalledDisabled) with 0 full rescans
                    var swHb = new ComponentRow { Component = "JKSV", Category = "Homebrew App", Installed = "v1.0", Latest = "v1.1", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push", OnSwitch = "yes" };
                    var swSys = new ComponentRow { Component = "ftpsrv", Category = "Sysmodule", Installed = "1.5.0", Latest = "1.6.1", Status = "Update available", StatusKind = "update", UpdateType = "Hekate Reboot", OnSwitch = "yes" };
                    var swDis = new ComponentRow { Component = "RiskyTool", Category = "Homebrew App", Installed = "v1.0", Latest = "v2.0", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push", OnSwitch = "yes" };
                    var swUntouched = new ComponentRow { Component = "OtherApp", Category = "Homebrew App", Installed = "v1.0", Latest = "v1.2", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push", OnSwitch = "yes" };
                    swList.AddRange(new[] { swHb, swSys, swDis, swUntouched });
                    win.SwitchPageForTest(false);
                    win.ShowRowsForTest(new List<ComponentRow>(swList));
                    Pump(win);

                    var pushRes = new PushResult();
                    pushRes.Items.Add(new PushItemResult { Name = "JKSV", Version = "v1.1", State = "ok" });
                    pushRes.Items.Add(new PushItemResult { Name = "ftpsrv", Version = "1.6.1", State = "ok" });
                    pushRes.Items.Add(new PushItemResult { Name = "RiskyTool", Version = "v2.0", State = "ok", InstalledDisabled = true });
                    var pushItems = new List<PushItem>
                    {
                        new PushItem { Name = "JKSV", Category = "Homebrew App", Latest = "v1.1" },
                        new PushItem { Name = "ftpsrv", Category = "Sysmodule", Latest = "1.6.1", UpdateType = "Hekate Reboot" },
                        new PushItem { Name = "RiskyTool", Category = "Homebrew App", Latest = "v2.0" }
                    };
                    win.RefreshRowsAfterPush(pushRes, pushItems);
                    Pump(win);
                    bool pushOk = swHb.Status == "Up to date" && swHb.Installed == "v1.1"
                               && swSys.Status == PostPushState.RebootStatus && swSys.Installed == "1.6.1"
                               && swDis.IsDisabled && swDis.Status == "Disabled"
                               && swUntouched.Status == "Update available"
                               && win.FullScanCountForTest == scans0;
                    check("5. In-place Push Updates refreshes ONLY pushed rows (Up to date, Reboot, Disabled) with 0 full rescans",
                        pushOk,
                        "hb=" + swHb.Status + " sys=" + swSys.Status + " dis=" + swDis.Status + " untouched=" + swUntouched.Status + " scans=" + win.FullScanCountForTest);

                    // 6. In-place Install from Link (Switch Mods + Smash Skyline Plugin / Push Plugin) with 0 full rescans
                    var swAnalysis = new SwitchPackageAnalysis
                    {
                        Kind = SwitchPackageKind.Overlay,
                        KindLabel = "Tesla / Ultrahand Overlay",
                        SuggestedName = "StatusMonitor",
                        OvlFiles = new List<string> { "StatusMonitor.ovl" }
                    };
                    var swPlan = new List<LinkInstallPlanItem>
                    {
                        new LinkInstallPlanItem { LocalRel = "StatusMonitor.ovl", RemoteRel = "switch/.overlays/StatusMonitor.ovl" }
                    };
                    var addedSw = win.UpsertInstalledSwitchRowInPlace(swAnalysis, swPlan, "StatusMonitor", "masagrator/Status-Monitor-Overlay", "v1.1.0", "Installed 1 file");
                    Pump(win);
                    bool swInstallOk = addedSw != null && swList.Contains(addedSw) && allList.Contains(addedSw)
                                    && addedSw.Category == "Overlay" && addedSw.Installed == "v1.1.0" && addedSw.Status == "Up to date"
                                    && win.FullScanCountForTest == scans0;

                    win.SwitchPageForTest(true);
                    win.ShowRowsForTest(new List<ComponentRow>(smList));
                    Pump(win);
                    var addedPlugs = win.UpsertInstalledSkylinePluginsInPlace(new[] { "libnew_plugin.nro" }, "owner/new-plugin", "v2.3.0", null);
                    Pump(win);
                    bool smInstallOk = addedPlugs.Count == 1 && smList.Contains(addedPlugs[0]) && allList.Contains(addedPlugs[0])
                                    && addedPlugs[0].Category == "Smash Plugin" && addedPlugs[0].Installed == "v2.3.0"
                                    && addedPlugs[0].ConflictLabel == "None"
                                    && win.FullScanCountForTest == scans0;

                    check("6. In-place Install from Link / Push Plugin inserts/updates ONLY the installed row on Switch & Smash Mods with 0 full rescans",
                        swInstallOk && smInstallOk,
                        "swInstallOk=" + swInstallOk + " smInstallOk=" + smInstallOk + " scans=" + win.FullScanCountForTest);

                    // 7. Conflicts column wording: default is "None" (never "—") and no Smash row ever shows "—"
                    var freshRow = new ComponentRow { Component = "Fresh" };
                    var disArc = new ComponentRow { Component = "Disabled Mod", ModFolder = "DisMod", Category = "Cosmetic Mod", IsCosmeticMod = true, IsDisabled = true, SwitchPath = "ultimate/disabled_mods/DisMod", Status = "Disabled" };
                    var pluginRow = new ComponentRow { Component = "MyPlugin", Category = "Smash Plugin", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libmy.nro" };
                    var checkRows = new List<ComponentRow> { smB, disArc, pluginRow, addedPlugs[0] };
                    ModConflictDetector.ApplyToRows(checkRows, new ConflictScanResult());
                    bool noDash = freshRow.ConflictLabel == "None" && freshRow.ConflictLevel == "none"
                               && checkRows.All(x => x.ConflictLabel == "None" && x.ConflictLabel != "—");
                    check("7. Conflicts column always displays 'None' (never '—') for default, clean, disabled, and plugin Smash rows",
                        noDash,
                        "fresh=" + freshRow.ConflictLabel + " labels=" + string.Join(",", checkRows.Select(x => x.ConflictLabel).ToArray()));

                    win.Close();
                }
                catch (Exception ex)
                {
                    try { if (win != null) win.Close(); } catch { }
                    check("4-7. MainWindow in-place & Conflicts wording", false, ex.ToString());
                }
            }
            finally
            {
                ModConflictDetector.Cache.Clear();
                try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
            }

            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed");
            string reportPath = Path.Combine(outDir, "selftest_v1417.txt");
            File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine(sb.ToString());
            return fail == 0 ? 0 : 1;
        }
    }
}
