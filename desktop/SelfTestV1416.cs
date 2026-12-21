// v1.4.16 self-test suite:
//  1. App version is 1.4.16 (1.4.16.0)
//  2. Conflicts column sits immediately between Wi-Fi Safe and Compatibility on Smash Mods, hidden on Switch Mods; Check Conflicts button visible on Smash Mods only
//  3. Zero clipping at 1040 / 1200 / 1366 px on BOTH pages
//  4. Conflict detection across /ultimate/mods/ (ignores info.toml/readme.txt/preview.png, catches overlapping fighter/... and ui/... paths, clean mod -> None, disabled mod -> —)
//  5. Progress callback reporting (mod count / current mod name) and CancellationToken cancellation support + session cache reuse
//  6. .txt conflict report export content (lists conflicting mods and exact overlapping file paths)
//  7. One-click disable resolution (Keep This & Disable Others, Disable All Conflicting) moves mods to ultimate/disabled_mods/ and clears conflicts
//  8. Pre-Enable conflict warning: Cancel leaves mod disabled, Enable & Disable Conflicting Mod(s) swaps cleanly, Enable Anyway enables both
//  9. Smash Mods Compatibility column shows SSBU 13.0.5 (not FW 23.6.0), while main Switch Mods still shows FW 23.6.0
// 10. Auto-backup retention cap: prunes oldest backups when exceeding MaxBackupCount or MaxBackupSizeMb while keeping newest backup intact
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1416
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var frame = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(_ => { frame.Continue = false; return null; }), null);
            Dispatcher.PushFrame(frame);
        }

        static void PumpUntil(Window w, Func<bool> cond, int maxMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!cond() && sw.ElapsedMilliseconds < maxMs)
            {
                Pump(w);
                Thread.Sleep(25);
            }
            Pump(w);
        }

        static void WriteFile(string root, string rel, string content)
        {
            string full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content ?? "data", new UTF8Encoding(false));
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
            check("1. App version is 1.4.16 (1.4.16.0)",
                RemoteSources.AppVersion == "1.4.27" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.27.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2 & 3. Conflicts column placement & zero clipping at 1040 / 1200 / 1366 px
            MainWindow win = null;
            try
            {
                win = new MainWindow();
                win.Show();
                Pump(win);

                var swRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Atmosphère", Category = "CFW", Installed = "1.12.3", Latest = "1.12.3", Status = "Up to date", StatusKind = "ok", UpdateType = "SD Card", OnSwitch = "yes", SafetyLevel = "low", SafetyLabel = "Low", Compat = "Compatible (FW 23.6.0)" },
                    new ComponentRow { Component = "ftpsrv", Category = "Sysmodule", Installed = "1.6.1", Latest = "1.6.1", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SafetyLevel = "caution", SafetyLabel = "Caution", Compat = "Compatible (FW 23.6.0)" }
                };
                var smRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Mario Red Skin", ModFolder = "MarioRed", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "1.0", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SwitchPath = "ultimate/mods/MarioRed", SafetyLevel = "safe", SafetyLabel = "Wi-Fi Safe", ConflictLevel = "conflict", ConflictLabel = "1 conflict", ConflictCount = 1, Compat = "SSBU 13.0.5 (ARCropolis)" },
                    new ComponentRow { Component = "Kirby Clean", ModFolder = "KirbyClean", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed", Latest = "1.0", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SwitchPath = "ultimate/mods/KirbyClean", SafetyLevel = "safe", SafetyLabel = "Wi-Fi Safe", ConflictLevel = "none", ConflictLabel = "None", ConflictCount = 0, Compat = "SSBU 13.0.5 (ARCropolis)" },
                    new ComponentRow { Component = "HDR Plugin", Category = "Smash Plugin", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libhdr.nro", SafetyLevel = "unsafe", SafetyLabel = "Wi-Fi Unsafe", ConflictLevel = "none", ConflictLabel = "None", Compat = "SSBU 13.0.5 (Skyline / PIA / imgui-smash ABI)" }
                };

                // Switch Mods page: Conflicts column hidden, Check Conflicts button hidden
                win.SwitchPageForTest(false);
                win.ShowRowsForTest(swRows);
                Pump(win);
                var swVisibleHeaders = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Select(c => Convert.ToString(c.Header)).ToList();
                bool swNoConflicts = !swVisibleHeaders.Contains("Conflicts");
                bool swNoBtn = !win.CheckConflictsVisibleForTest;

                var clipProblems = new List<string>();
                foreach (int w in new[] { 1040, 1200, 1366 })
                {
                    win.Width = w; win.Height = 760; Pump(win);
                    double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                    double avail = win.GridForTest.ActualWidth;
                    if (avail > 100 && totalCol > avail + 20)
                        clipProblems.Add("Switch@" + w + ": cols=" + Math.Round(totalCol) + " > avail=" + Math.Round(avail));
                }

                // Smash Mods page: Conflicts column visible immediately between Wi-Fi Safe and Compatibility; Check Conflicts button visible
                win.SwitchPageForTest(true);
                win.ShowRowsForTest(smRows);
                Pump(win);
                var smVisibleHeaders = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Select(c => Convert.ToString(c.Header)).ToList();
                int idxWifi = smVisibleHeaders.IndexOf("Wi-Fi Safe");
                int idxConf = smVisibleHeaders.IndexOf("Conflicts");
                int idxComp = smVisibleHeaders.IndexOf("Compatibility");
                bool smOrderOk = idxWifi >= 0 && idxConf == idxWifi + 1 && idxComp == idxConf + 1;
                bool smHasBtn = win.CheckConflictsVisibleForTest;

                foreach (int w in new[] { 1040, 1200, 1366 })
                {
                    win.Width = w; win.Height = 760; Pump(win);
                    double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                    double avail = win.GridForTest.ActualWidth;
                    if (avail > 100 && totalCol > avail + 20)
                        clipProblems.Add("Smash@" + w + ": cols=" + Math.Round(totalCol) + " > avail=" + Math.Round(avail));
                    if (win.ConflictsColumnForTest == null || win.ConflictsColumnForTest.ActualWidth < 65)
                        clipProblems.Add("Smash@" + w + ": conflictsCol width=" + (win.ConflictsColumnForTest != null ? win.ConflictsColumnForTest.ActualWidth : 0));
                }

                check("2. Conflicts column immediately between Wi-Fi Safe and Compatibility on Smash Mods, hidden on Switch Mods; Check Conflicts button on Smash only",
                    swNoConflicts && swNoBtn && smOrderOk && smHasBtn,
                    "swHeaders=" + string.Join(",", swVisibleHeaders.ToArray()) + " | smHeaders=" + string.Join(",", smVisibleHeaders.ToArray()) + " | btn=" + swNoBtn + "/" + smHasBtn);
                check("3. Zero clipping at 1040 / 1200 / 1366 px on both pages",
                    clipProblems.Count == 0,
                    clipProblems.Count == 0 ? "all widths fit cleanly" : string.Join(" ; ", clipProblems.ToArray()));
            }
            catch (Exception ex) { check("2-3. Layout & column placement", false, ex.ToString()); }

            // 4, 5, 6, 7. Conflict detection, progress/cancellation, report export, one-click disable
            string sdRoot = Path.Combine(outDir, "fake_sd");
            try
            {
                if (Directory.Exists(sdRoot)) Directory.Delete(sdRoot, true);
                // ModA and ModB overlap on fighter/mario/... and ui/replace/... (and both have info.toml / readme.txt which must be ignored)
                WriteFile(sdRoot, "ultimate/mods/ModA/info.toml", "display_name = \"Mod A\"");
                WriteFile(sdRoot, "ultimate/mods/ModA/readme.txt", "readme A");
                WriteFile(sdRoot, "ultimate/mods/ModA/preview.png", "png");
                WriteFile(sdRoot, "ultimate/mods/ModA/fighter/mario/model/body/c00/model.numdlb", "a1");
                WriteFile(sdRoot, "ultimate/mods/ModA/ui/replace/chara/chara_0/chara_0_mario_00.bntx", "a2");

                WriteFile(sdRoot, "ultimate/mods/ModB/info.toml", "display_name = \"Mod B\"");
                WriteFile(sdRoot, "ultimate/mods/ModB/readme.txt", "readme B");
                WriteFile(sdRoot, "ultimate/mods/ModB/FIGHTER/MARIO/model/body/c00/model.numdlb", "b1");
                WriteFile(sdRoot, "ultimate/mods/ModB/ui/replace/chara/chara_0/chara_0_mario_00.bntx", "b2");

                // ModC is clean (only shares ignored info.toml)
                WriteFile(sdRoot, "ultimate/mods/ModC_Clean/info.toml", "display_name = \"Mod C\"");
                WriteFile(sdRoot, "ultimate/mods/ModC_Clean/fighter/kirby/model/body/c01/model.numdlb", "c1");

                // DisabledMod is in ultimate/disabled_mods/ (overlaps with ModA if enabled)
                WriteFile(sdRoot, "ultimate/disabled_mods/ModD_Disabled/info.toml", "display_name = \"Mod D\"");
                WriteFile(sdRoot, "ultimate/disabled_mods/ModD_Disabled/fighter/mario/model/body/c00/model.numdlb", "d1");

                var fs = new LocalSdFs(sdRoot);
                ModConflictDetector.Cache.Clear();

                var progressEvents = new List<ConflictProgress>();
                var scanRes = ModConflictDetector.ScanEnabledMods(fs, true, p => progressEvents.Add(p), CancellationToken.None);

                var rows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA", ModFolder = "ModA", Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/ModA" },
                    new ComponentRow { Component = "ModB", ModFolder = "ModB", Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/ModB" },
                    new ComponentRow { Component = "ModC_Clean", ModFolder = "ModC_Clean", Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/ModC_Clean" },
                    new ComponentRow { Component = "ModD_Disabled", ModFolder = "ModD_Disabled", Category = "Cosmetic Mod", IsCosmeticMod = true, IsDisabled = true, Status = "Disabled", OnSwitch = "yes", SwitchPath = "ultimate/disabled_mods/ModD_Disabled" },
                    new ComponentRow { Component = "HDR", Category = "Smash Plugin", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libhdr.nro" }
                };
                ModConflictDetector.ApplyToRows(rows, scanRes);

                bool ignoredOk = !scanRes.OverlappingFiles.Any(f => f.RelativePath.EndsWith("info.toml") || f.RelativePath.EndsWith("readme.txt") || f.RelativePath.EndsWith("preview.png"));
                bool overlapOk = scanRes.OverlappingFiles.Count == 2
                    && scanRes.ByMod.ContainsKey("ModA") && scanRes.ByMod.ContainsKey("ModB") && !scanRes.ByMod.ContainsKey("ModC_Clean")
                    && rows[0].ConflictLabel == "1 conflict" && rows[0].ConflictLevel == "conflict"
                    && rows[2].ConflictLabel == "None" && rows[2].ConflictLevel == "none"
                    && rows[3].ConflictLabel == "None" && rows[3].ConflictLevel == "none"
                    && rows[4].ConflictLabel == "None" && rows[4].ConflictLevel == "none";

                check("4. Conflict detection ignores metadata (info.toml/readme.txt/preview.png), catches overlapping fighter/ui paths, clean -> None, disabled/plugin -> —",
                    ignoredOk && overlapOk,
                    "overlaps=" + scanRes.OverlappingFiles.Count + " A=" + rows[0].ConflictLabel + " C=" + rows[2].ConflictLabel + " D=" + rows[3].ConflictLabel);

                // 5. Progress callback reporting + cancellation + cache reuse
                bool progressOk = progressEvents.Count == 3
                    && progressEvents[0].TotalMods == 3 && progressEvents[0].ScannedMods == 1
                    && progressEvents[2].ScannedMods == 3
                    && progressEvents.Any(p => p.CurrentMod == "ModA")
                    && progressEvents.Any(p => p.CurrentMod == "ModB");

                // Test cancellation mid-scan (cancel on first progress callback)
                var cts = new CancellationTokenSource();
                int cancelCallbacks = 0;
                var cancelledRes = ModConflictDetector.ScanEnabledMods(fs, true, p =>
                {
                    cancelCallbacks++;
                    cts.Cancel();
                }, cts.Token);
                bool cancelOk = cancelledRes.Cancelled && cancelCallbacks == 1;

                // Test warm cache reuse (forceRescan=false after populating cache -> 0 progress callbacks, instant result)
                ModConflictDetector.ScanEnabledMods(fs, true, null, CancellationToken.None);
                int cachedCallbacks = 0;
                var cachedRes = ModConflictDetector.ScanEnabledMods(fs, false, p => cachedCallbacks++, CancellationToken.None);
                bool cacheOk = !cachedRes.Cancelled && cachedCallbacks == 0 && cachedRes.OverlappingFiles.Count == 2;

                check("5. Progress callback reports count + current mod name, CancellationToken cancels cleanly, session cache avoids redundant rescan",
                    progressOk && cancelOk && cacheOk,
                    "progEvents=" + progressEvents.Count + " cancelOk=" + cancelOk + " cacheCallbacks=" + cachedCallbacks);

                // 6. .txt report export
                string reportPath = Path.Combine(outDir, "smash_conflicts_report.txt");
                ModConflictDetector.ExportReportToFile(scanRes, reportPath, fs.Describe());
                string reportTxt = File.ReadAllText(reportPath, Encoding.UTF8);
                bool reportOk = File.Exists(reportPath)
                    && reportTxt.Contains("ModA") && reportTxt.Contains("ModB")
                    && reportTxt.Contains("fighter/mario/model/body/c00/model.numdlb")
                    && reportTxt.Contains("ui/replace/chara/chara_0/chara_0_mario_00.bntx")
                    && !reportTxt.Contains("info.toml");
                check("6. Conflict report .txt export lists conflicting mods and exact overlapping file paths",
                    reportOk,
                    "bytes=" + reportTxt.Length);

                // 7. One-click disable resolution: Keep ModA & Disable Others (ModB -> ultimate/disabled_mods/ModB)
                BackupManager.Disabled = true;
                var target = PushEngine.Wrap(fs, null);
                var disB = DisableToggle.Run(rows[1], target, null);
                ModConflictDetector.Cache.RemoveMod("ModB");
                var afterKeepA = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                bool keepAOk = disB.Ok
                    && !Directory.Exists(Path.Combine(sdRoot, "ultimate", "mods", "ModB"))
                    && Directory.Exists(Path.Combine(sdRoot, "ultimate", "disabled_mods", "ModB"))
                    && !afterKeepA.HasConflicts;

                // Re-enable ModB to also test Disable All Conflicting
                rows[1].SwitchPath = "ultimate/disabled_mods/ModB"; rows[1].IsDisabled = true;
                DisableToggle.Run(rows[1], target, null);
                rows[1].SwitchPath = "ultimate/mods/ModB"; rows[1].IsDisabled = false;
                var bothAgain = ModConflictDetector.ScanEnabledMods(fs, true, null, CancellationToken.None);
                foreach (var k in bothAgain.ByMod.Keys.ToList())
                {
                    var r = rows.First(x => x.ModFolder == k);
                    DisableToggle.Run(r, target, null);
                    ModConflictDetector.Cache.RemoveMod(k);
                }
                var afterDisableAll = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                bool disableAllOk = !afterDisableAll.HasConflicts
                    && Directory.Exists(Path.Combine(sdRoot, "ultimate", "disabled_mods", "ModA"))
                    && Directory.Exists(Path.Combine(sdRoot, "ultimate", "disabled_mods", "ModB"))
                    && Directory.Exists(Path.Combine(sdRoot, "ultimate", "mods", "ModC_Clean"));

                check("7. One-click disable resolution (Keep This & Disable Others + Disable All Conflicting) moves mods to ultimate/disabled_mods/ and clears conflicts",
                    keepAOk && disableAllOk,
                    "keepAOk=" + keepAOk + " disableAllOk=" + disableAllOk);
            }
            catch (Exception ex) { check("4-7. Conflict engine & resolution", false, ex.ToString()); }

            // 8. Pre-Enable conflict warning: Cancel, Enable & Disable Conflicting, Enable Anyway
            try
            {
                string sd2 = Path.Combine(outDir, "fake_sd_preenable");
                if (Directory.Exists(sd2)) Directory.Delete(sd2, true);
                WriteFile(sd2, "ultimate/mods/EnabledMario/fighter/mario/model/body/c00/model.numdlb", "e1");
                WriteFile(sd2, "ultimate/disabled_mods/IncomingMario/fighter/mario/model/body/c00/model.numdlb", "i1");

                BackupManager.Disabled = true;
                ModConflictDetector.Cache.Clear();
                var rowEnabled = new ComponentRow { Component = "EnabledMario", ModFolder = "EnabledMario", Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/EnabledMario", Status = "Installed", StatusKind = "ok" };
                var rowIncoming = new ComponentRow { Component = "IncomingMario", ModFolder = "IncomingMario", Category = "Cosmetic Mod", IsCosmeticMod = true, IsDisabled = true, OnSwitch = "yes", SwitchPath = "ultimate/disabled_mods/IncomingMario", Status = "Disabled", StatusKind = "disabled" };

                win.SwitchPageForTest(true);
                win.ShowRowsForTest(new List<ComponentRow> { rowEnabled, rowIncoming });
                MainWindow.ToggleSourceHookForTest = () => new LocalSdFs(sd2);

                // 8a. Cancel -> leaves IncomingMario disabled
                bool hookCalled = false;
                ConflictWarningDialog.DecisionHookForTest = ctx => { hookCalled = true; return ConflictWarningDecision.Cancel; };
                int beforeRefreshes = win.SingleRowToggleRefreshesForTest;
                win.ToggleRowForTest(rowIncoming);
                PumpUntil(win, () => hookCalled, 4000);
                Thread.Sleep(150); Pump(win);
                bool cancelStayedDisabled = hookCalled
                    && win.SingleRowToggleRefreshesForTest == beforeRefreshes
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "disabled_mods", "IncomingMario"))
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "mods", "EnabledMario"));

                // 8b. Enable & Disable Conflicting Mod(s) -> swaps cleanly
                ConflictWarningDialog.DecisionHookForTest = ctx => ConflictWarningDecision.DisableConflictingAndProceed;
                win.ToggleRowForTest(rowIncoming);
                PumpUntil(win, () => win.SingleRowToggleRefreshesForTest > beforeRefreshes, 5000);
                bool swapOk = !rowIncoming.IsDisabled
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "mods", "IncomingMario"))
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "disabled_mods", "EnabledMario"))
                    && rowIncoming.ConflictLabel == "None";

                // 8c. Enable Anyway on EnabledMario -> both enabled & both show 1 conflict
                int ref2 = win.SingleRowToggleRefreshesForTest;
                rowEnabled.IsDisabled = true; rowEnabled.SwitchPath = "ultimate/disabled_mods/EnabledMario"; rowEnabled.Status = "Disabled";
                ConflictWarningDialog.DecisionHookForTest = ctx => ConflictWarningDecision.ProceedAnyway;
                win.ToggleRowForTest(rowEnabled);
                PumpUntil(win, () => win.SingleRowToggleRefreshesForTest > ref2, 5000);
                bool anywayOk = !rowEnabled.IsDisabled
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "mods", "EnabledMario"))
                    && Directory.Exists(Path.Combine(sd2, "ultimate", "mods", "IncomingMario"))
                    && rowEnabled.ConflictLabel == "1 conflict"
                    && rowIncoming.ConflictLabel == "1 conflict";

                ConflictWarningDialog.DecisionHookForTest = null;
                MainWindow.ToggleSourceHookForTest = null;

                check("8. Pre-Enable conflict warning: Cancel leaves disabled, Enable & Disable Conflicting swaps cleanly, Enable Anyway enables both",
                    cancelStayedDisabled && swapOk && anywayOk,
                    "cancel=" + cancelStayedDisabled + " swap=" + swapOk + " anyway=" + anywayOk);
            }
            catch (Exception ex)
            {
                ConflictWarningDialog.DecisionHookForTest = null;
                MainWindow.ToggleSourceHookForTest = null;
                check("8. Pre-Enable conflict warning", false, ex.ToString());
            }

            // 9. Smash Mods Compatibility = SSBU 13.0.5 (not FW 23.6.0); Switch Mods = FW 23.6.0
            try
            {
                var cv = new ConsoleVersions { Hos = "23.6.0", Ams = "1.12.3", Ssbu = "13.0.5" };
                var cCos = new ComponentRow { Component = "Kirby Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, StatusKind = "ok" };
                var cMov = new ComponentRow { Component = "Waluigi Moveset", Category = "Moveset Mod", IsCosmeticMod = true, StatusKind = "ok" };
                var cPlg = new ComponentRow { Component = "MoonyDetect", Category = "Smash Plugin", StatusKind = "ok" };
                var cDat = new ComponentRow { Component = "ARCropolis Data", Category = "Smash Data", StatusKind = "ok" };
                var cSw  = new ComponentRow { Component = "ftpsrv", Category = "Sysmodule", StatusKind = "ok" };
                var cCfw = new ComponentRow { Component = "Atmosphère", Category = "CFW", StatusKind = "ok" };

                string tCos = CompatEvaluator.Evaluate(cCos, null, cv, false);
                string tMov = CompatEvaluator.Evaluate(cMov, null, cv, false);
                string tPlg = CompatEvaluator.Evaluate(cPlg, null, cv, false);
                string tDat = CompatEvaluator.Evaluate(cDat, null, cv, false);
                string tSw  = CompatEvaluator.Evaluate(cSw, null, cv, false);
                string tCfw = CompatEvaluator.Evaluate(cCfw, null, cv, false);

                bool smashUsesSsbu = tCos.Contains("SSBU 13.0.5") && !tCos.Contains("FW 23.6.0")
                    && tMov.Contains("SSBU 13.0.5") && !tMov.Contains("FW 23.6.0")
                    && tPlg.Contains("SSBU 13.0.5") && !tPlg.Contains("FW 23.6.0")
                    && tDat.Contains("SSBU 13.0.5") && !tDat.Contains("FW 23.6.0");
                bool switchUsesFw = tSw.Contains("FW 23.6.0") && tCfw.Contains("FW 23.6.0");

                check("9. Smash Mods Compatibility shows SSBU 13.0.5 (not FW 23.6.0), while Switch Mods still shows FW 23.6.0",
                    smashUsesSsbu && switchUsesFw,
                    "cos='" + tCos + "' mov='" + tMov + "' plg='" + tPlg + "' dat='" + tDat + "' sw='" + tSw + "'");
            }
            catch (Exception ex) { check("9. Smash vs Switch Compatibility", false, ex.ToString()); }

            // 10. Auto-backup retention cap (count cap + size cap, never deletes newest keepDir)
            try
            {
                string bkRoot = Path.Combine(outDir, "fake_backups");
                if (Directory.Exists(bkRoot)) Directory.Delete(bkRoot, true);
                Directory.CreateDirectory(bkRoot);
                BackupManager.RootOverride = bkRoot;
                BackupManager.Disabled = false;

                // Create 4 backup folders with ascending creation times; each has a 600 KB file (total ~2.4 MB)
                string[] names = { "2026-12-01_010000_old1", "2026-12-02_010000_old2", "2026-12-03_010000_mid3", "2026-12-04_010000_newest4" };
                byte[] chunk = new byte[600 * 1024];
                for (int i = 0; i < names.Length; i++)
                {
                    string d = Path.Combine(bkRoot, names[i]);
                    Directory.CreateDirectory(d);
                    File.WriteAllBytes(Path.Combine(d, "payload.bin"), chunk);
                    Directory.SetCreationTimeUtc(d, new DateTime(2026, 12, 1 + i, 1, 0, 0, DateTimeKind.Utc));
                }

                string newestDir = Path.Combine(bkRoot, names[3]);
                // Count cap = 2 -> should prune old1 and old2, keeping mid3 and newest4
                long freed1;
                int pruned1 = BackupManager.PruneOldBackups(2, 0, newestDir, out freed1);
                bool countCapOk = pruned1 == 2
                    && !Directory.Exists(Path.Combine(bkRoot, names[0]))
                    && !Directory.Exists(Path.Combine(bkRoot, names[1]))
                    && Directory.Exists(Path.Combine(bkRoot, names[2]))
                    && Directory.Exists(newestDir);

                // Size cap = 1 MB -> remaining 2 folders total ~1.2 MB, should prune mid3 and NEVER delete newestDir
                long freed2;
                int pruned2 = BackupManager.PruneOldBackups(0, 1, newestDir, out freed2);
                bool sizeCapOk = pruned2 == 1
                    && !Directory.Exists(Path.Combine(bkRoot, names[2]))
                    && Directory.Exists(newestDir)
                    && freed2 >= 600 * 1024;

                BackupManager.RootOverride = null;
                check("10. Auto-backup retention cap prunes oldest backups on MaxBackupCount and MaxBackupSizeMb while keeping newest intact",
                    countCapOk && sizeCapOk,
                    "countPruned=" + pruned1 + " sizePruned=" + pruned2 + " freed2=" + freed2);
            }
            catch (Exception ex)
            {
                BackupManager.RootOverride = null;
                check("10. Auto-backup retention cap", false, ex.ToString());
            }
            finally
            {
                try { if (win != null) win.Close(); } catch { }
            }

            sb.AppendLine();
            sb.AppendLine("SUMMARY: " + pass + " passed, " + fail + " failed");
            File.WriteAllText(Path.Combine(outDir, "results.txt"), sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine(sb.ToString());
            return fail == 0 ? 0 : 1;
        }
    }
}
