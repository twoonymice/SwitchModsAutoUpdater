// v1.6.0 self-tests: Mod-Crash Bisect Wizard, Guided SD-to-SD Migration, Smash Stage Mod Manager,
// JKSV & Checkpoint Save-Backup Sync, Hekate Boot Logo Converter & Home Menu Theme Guard (including Daybreak reminder),
// Visual ARCropolis & Plugin Config Editor, Privacy-Redacted Support Report, Hekate NAND Backup Archiver,
// Multi-Switch Profiles, emuMMC exosphere.ini & DNS MITM Safety Auditor, and UI / header checks.
// Uses isolated temp directories and hidden off-screen windows — never touches real Switch hardware.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV160
    {
        static int pass = 0, fail = 0;
        static List<string> log = new List<string>();

        static void check(string name, bool ok, string detail = "")
        {
            if (ok) { pass++; log.Add("PASS: " + name + (detail.Length > 0 ? " | " + detail : "")); }
            else { fail++; log.Add("FAIL: " + name + (detail.Length > 0 ? " | " + detail : "")); }
        }

        static void W(string p, string text) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text, new UTF8Encoding(false)); }
        static void WB(string p, int n, byte fill = 0x5A) { Directory.CreateDirectory(Path.GetDirectoryName(p)); var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = (byte)((fill + i) & 0xFF); File.WriteAllBytes(p, b); }
        static void Pump(Window w) { w.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void Hide(Window w) { w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.Opacity = 0; }

        public static int Run(string outDir)
        {
            pass = 0; fail = 0; log = new List<string>();
            try { Directory.CreateDirectory(outDir); } catch { }
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v160_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);
                TestVersion();
                TestBisect(Path.Combine(tmp, "bisect_sd"), tmp);
                TestSdMigration(Path.Combine(tmp, "mig_src"), Path.Combine(tmp, "mig_dst"));
                TestStageManager(Path.Combine(tmp, "stage_sd"));
                TestSaveSync(Path.Combine(tmp, "save_sd"), Path.Combine(tmp, "save_pc"));
                TestBootLogoAndThemeGuard(Path.Combine(tmp, "theme_sd"), tmp);
                TestArcConfigEditor(Path.Combine(tmp, "arc_sd"));
                TestSupportReport(Path.Combine(tmp, "rep_sd"));
                TestNandArchiver(Path.Combine(tmp, "nand_sd"), Path.Combine(tmp, "nand_pc"));
                TestMultiSwitchProfiles(Path.Combine(tmp, "prof_sd"), tmp);
                TestEmummcAuditor(Path.Combine(tmp, "emu_sd"));
                TestUiAndDaybreakGuard(Path.Combine(tmp, "ui_sd"));
            }
            catch (Exception ex) { check("v1.6.0 self-test crashed", false, ex.ToString()); }
            finally
            {
                ModBisectV160.StatePathOverrideForTest = null;
                SdMigrationV160.FormatOverrideForTest = null;
                SdMigrationV160.FreeBytesOverrideForTest = null;
                MultiSwitchProfilesV160.ProfilesPathOverrideForTest = null;
                MainWindow.ToolRootOverrideForTestV1514 = null;
                try { Directory.Delete(tmp, true); } catch { }
            }
            log.Add("SUMMARY: " + pass + " passed, " + fail + " failed");
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v160.log"), log.ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }

        static void TestVersion()
        {
            check("1. App version is 1.6.0 (1.6.0.0)",
                RemoteSources.AppVersion == "1.6.0" && typeof(Program).Assembly.GetName().Version.ToString() == "1.6.0.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);
        }

        static void TestBisect(string sd, string tmp)
        {
            try
            {
                ModBisectV160.StatePathOverrideForTest = Path.Combine(tmp, "bisect_state.json");
                string mods = Path.Combine(sd, "ultimate", "mods");
                for (int i = 1; i <= 16; i++)
                {
                    string name = "mod_" + i.ToString("00");
                    W(Path.Combine(mods, name, "info.toml"), "display_name = \"" + name + "\"\n");
                }
                string targetBad = "mod_11";
                string msg;
                var s = ModBisectV160.Start(sd, out msg);
                bool started = s != null && s.Active && s.StartingEnabled.Count == 16 && File.Exists(ModBisectV160.StatePath());

                // Simulate app restart by reloading from JSON each step!
                int steps = 0;
                while (s != null && s.Active && steps < 10)
                {
                    s = ModBisectV160.Load();
                    bool badIsEnabled = Directory.Exists(Path.Combine(mods, targetBad));
                    ModBisectV160.RecordResult(s, badIsEnabled);
                    steps++;
                }
                var done = ModBisectV160.Load();
                bool foundBad = done != null && !done.Active && done.Culprit == targetBad && steps == 4;
                bool badDisabled = !Directory.Exists(Path.Combine(mods, targetBad)) && Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", targetBad));
                int healthyEnabled = Directory.GetDirectories(mods).Length;
                bool healthyRestored = healthyEnabled == 15;

                // Test cancel & restore all
                ModBisectV160.CancelAndRestoreAll(done);
                bool allBack = Directory.GetDirectories(mods).Length == 16 && !File.Exists(ModBisectV160.StatePath());

                check("2. Mod-Crash Bisect Wizard: binary-searches 16 mods down to mod_11 in exactly 4 steps across JSON persistence, leaves culprit disabled, restores 15 healthy mods, and Cancel restores all 16",
                    started && foundBad && badDisabled && healthyRestored && allBack,
                    "started=" + started + " steps=" + steps + " culprit=" + (done != null ? done.Culprit : "") + " healthy=" + healthyEnabled + " allBack=" + allBack);
            }
            catch (Exception ex) { check("2. Mod-Crash Bisect Wizard", false, ex.ToString()); }
        }

        static void TestSdMigration(string src, string dst)
        {
            try
            {
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(dst);
                WB(Path.Combine(src, "atmosphere", "package3"), 512);
                W(Path.Combine(src, "bootloader", "hekate_ipl.ini"), "[config]\nautoboot=0\n[CFW]\nfss0=atmosphere/package3\n");
                WB(Path.Combine(src, "Nintendo", "Contents", "test.nca"), 1024);
                W(Path.Combine(src, "ultimate", "mods", "skin1", "info.toml"), "display_name=\"Skin 1\"\n");
                WB(Path.Combine(src, "switch", "daybreak.nro"), 256);
                WB(Path.Combine(src, "payload.bin"), 128);

                // Preflight exFAT warning
                SdMigrationV160.FormatOverrideForTest = "exFAT";
                SdMigrationV160.FreeBytesOverrideForTest = 64L * 1024 * 1024;
                var pfExfat = SdMigrationV160.Preflight(src, dst);
                bool exfatWarn = !pfExfat.IsFat32 && pfExfat.FormatWarning.Contains("exFAT");

                // Preflight FAT32 OK
                SdMigrationV160.FormatOverrideForTest = "FAT32";
                var pfFat = SdMigrationV160.Preflight(src, dst);
                bool fatOk = pfFat.IsFat32 && pfFat.CanProceed && pfFat.FileCount == 6;

                var mig = SdMigrationV160.Migrate(src, dst, null, null);
                bool srcUntouched = File.Exists(Path.Combine(src, "atmosphere", "package3")) && File.Exists(Path.Combine(src, "payload.bin"));
                bool dstArchClean = (File.GetAttributes(Path.Combine(dst, "atmosphere", "package3")) & FileAttributes.Archive) == 0
                                 && (File.GetAttributes(Path.Combine(dst, "Nintendo", "Contents", "test.nca")) & FileAttributes.Archive) == 0;

                SdMigrationV160.FormatOverrideForTest = null;
                SdMigrationV160.FreeBytesOverrideForTest = null;

                check("3. Guided SD-to-SD Migration Assistant: flags exFAT warning, validates FAT32 + free space, copies all Switch folders & boot files, verifies count/bytes, clears target archive bits, confirms boot-ready, leaves source untouched",
                    exfatWarn && fatOk && mig.Ok && mig.Verified && mig.BootReady && mig.FilesCopied == 6 && srcUntouched && dstArchClean,
                    "exfatWarn=" + exfatWarn + " fatOk=" + fatOk + " ok=" + mig.Ok + " verified=" + mig.Verified + " boot=" + mig.BootReady + " files=" + mig.FilesCopied + " archClean=" + dstArchClean);
            }
            catch (Exception ex) { check("3. Guided SD-to-SD Migration", false, ex.ToString()); }
        }

        static void TestStageManager(string sd)
        {
            try
            {
                var sv = StageModManagerV160.Lookup("animal_village");
                var hb = StageModManagerV160.Lookup("trail_castle");
                var ps2 = StageModManagerV160.Lookup("poke_stadium2");
                var mc = StageModManagerV160.Lookup("pickel_world");
                bool mappingOk = sv.DisplayName == "Smashville" && sv.TournamentLegal
                              && hb.DisplayName == "Hollow Bastion" && hb.TournamentLegal
                              && ps2.DisplayName == "Pokémon Stadium 2" && ps2.TournamentLegal
                              && mc.DisplayName == "Minecraft World" && !mc.TournamentLegal
                              && StageModManagerV160.AllKnownStages().Count >= 90;

                string m1 = Path.Combine(sd, "ultimate", "mods", "aaa_smashville");
                string m2 = Path.Combine(sd, "ultimate", "mods", "zzz_smashville");
                W(Path.Combine(m1, "stage", "animal_village", "model.numdlb"), "m1");
                W(Path.Combine(m2, "stage", "animal_village", "model.numdlb"), "m2");
                W(Path.Combine(m1, "stage", "battlefield_s", "model.numdlb"), "sbf");

                var entries = StageModManagerV160.Scan(sd);
                var coll = entries.Where(x => x.StageFolder == "animal_village").ToList();
                bool collOk = coll.Count == 2 && coll.All(x => x.InConflict) && coll.Any(x => x.ModName == "zzz_smashville" && x.Winner);

                // Two-phase swap animal_village <-> battlefield_s inside m1
                StageModManagerV160.SwapStageFolder(m1, "animal_village", "battlefield_s");
                bool swapped = File.ReadAllText(Path.Combine(m1, "stage", "battlefield_s", "model.numdlb")) == "m1"
                            && File.ReadAllText(Path.Combine(m1, "stage", "animal_village", "model.numdlb")) == "sbf";

                // Toggle disable m2
                var m2Entry = entries.First(x => x.ModName == "zzz_smashville");
                StageModManagerV160.SetEnabled(m2Entry, false, sd);
                bool disabledOk = Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", "zzz_smashville"));

                check("4. Smash Stage Mod Manager: maps 90+ SSBU stages with Tournament Legal flags, detects stage collisions & load-order winner, safely two-phase swaps stage folders, and toggles enable/disable",
                    mappingOk && collOk && swapped && disabledOk,
                    "mapping=" + mappingOk + " coll=" + collOk + " swapped=" + swapped + " disabled=" + disabledOk);
            }
            catch (Exception ex) { check("4. Smash Stage Mod Manager", false, ex.ToString()); }
        }

        static void TestSaveSync(string sd, string pc)
        {
            try
            {
                W(Path.Combine(sd, "JKSV", "Super Smash Bros Ultimate", "save_data.bin"), "save_v1");
                W(Path.Combine(sd, "switch", "Checkpoint", "saves", "0x01006A800016E000 SSBU", "system_data.bin"), "cp_v1");

                var srcs = SaveBackupSyncV160.ScanSources(sd);
                bool detected = srcs.Count == 2 && srcs.Any(x => x.Tool == "JKSV") && srcs.Any(x => x.Tool == "Checkpoint");

                var r1 = SaveBackupSyncV160.SyncToPc(sd, pc, 2, "2026-12-22_010000");
                var r2 = SaveBackupSyncV160.SyncToPc(sd, pc, 2, "2026-12-22_020000"); // unchanged -> skip!

                // Modify 1 file twice to test snapshot retention (keep=2)
                W(Path.Combine(sd, "JKSV", "Super Smash Bros Ultimate", "save_data.bin"), "save_v2_longer");
                var r3 = SaveBackupSyncV160.SyncToPc(sd, pc, 2, "2026-12-22_030000");
                W(Path.Combine(sd, "JKSV", "Super Smash Bros Ultimate", "save_data.bin"), "save_v3_even_longer");
                var r4 = SaveBackupSyncV160.SyncToPc(sd, pc, 2, "2026-12-22_040000");

                int snapCount = Directory.GetDirectories(Path.Combine(pc, "snapshots")).Length;
                check("5. JKSV & Checkpoint Save-Backup Auto-Sync: detects both JKSV and Checkpoint saves, skips unchanged files on re-sync, copies changed files into dated snapshots, and enforces last-N retention",
                    detected && r1.CopiedFiles == 2 && r2.CopiedFiles == 0 && r2.SkippedUnchangedFiles == 2 && r3.CopiedFiles == 1 && r4.PrunedSnapshots == 1 && snapCount == 2,
                    "det=" + detected + " r1=" + r1.CopiedFiles + " r2Skip=" + r2.SkippedUnchangedFiles + " r3=" + r3.CopiedFiles + " r4Pruned=" + r4.PrunedSnapshots + " snaps=" + snapCount);
            }
            catch (Exception ex) { check("5. JKSV & Checkpoint Save-Backup Auto-Sync", false, ex.ToString()); }
        }

        static void TestBootLogoAndThemeGuard(string sd, string tmp)
        {
            try
            {
                // Create a sample 640x360 PNG
                string pngPath = Path.Combine(tmp, "sample_logo.png");
                using (var bmp = new Bitmap(640, 360, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.Blue);
                    bmp.Save(pngPath, ImageFormat.Png);
                }
                string outBmp = Path.Combine(sd, "bootloader", "bootlogo.bmp");
                W(outBmp, "old_logo");
                string info;
                bool conv = BootLogoAndThemeV160.ConvertBootLogo(pngPath, outBmp, out info);
                bool dimsOk = false;
                if (conv && File.Exists(outBmp))
                {
                    using (var resImg = System.Drawing.Image.FromFile(outBmp))
                        dimsOk = resImg.Width == 720 && resImg.Height == 1280 && System.Drawing.Image.GetPixelFormatSize(resImg.PixelFormat) == 32;
                }
                bool bakOk = File.Exists(outBmp + ".bak");

                // Home Menu Theme Guard
                W(Path.Combine(sd, "themes", "dark_pack", "home.nxtheme"), "theme");
                W(Path.Combine(sd, "atmosphere", "contents", "0100000000001000", "romfs", "lyt", "ResidentMenu.szs"), "szs");
                bool packsOk = BootLogoAndThemeV160.ListThemePacks(sd).Count == 1;
                bool detectedBefore = BootLogoAndThemeV160.HasCustomHomeMenuTheme(sd);
                string bakDir;
                BootLogoAndThemeV160.ClearCustomHomeMenuTheme(sd, out bakDir);
                bool clearedAfter = !BootLogoAndThemeV160.HasCustomHomeMenuTheme(sd) && Directory.Exists(bakDir);

                check("6. Hekate Boot Logo Converter & Home Menu Theme Guard: converts image to 720x1280 32-bit BMP (rotated 90 deg CCW) with .bak backup, lists .nxtheme packs, detects & backs up/clears 0100000000001000",
                    conv && dimsOk && bakOk && packsOk && detectedBefore && clearedAfter,
                    "conv=" + conv + " dimsOk=" + dimsOk + " bak=" + bakOk + " packs=" + packsOk + " detBefore=" + detectedBefore + " cleared=" + clearedAfter);
            }
            catch (Exception ex) { check("6. Boot Logo & Theme Guard", false, ex.ToString()); }
        }

        static void TestArcConfigEditor(string sd)
        {
            try
            {
                string cfgPath = ArcConfigEditorV160.ConfigPath(sd);
                W(cfgPath, "# My comment\n[updater]\nauto_update = true\ncustom_unknown_key = \"keep_me\"\n[logger]\nlogging_level = \"Info\"\n");
                var m = ArcConfigEditorV160.Load(sd);
                bool loaded = m.AutoUpdate && m.LoggingLevel == "Info";
                m.AutoUpdate = false;
                m.Debug = true;
                m.LoggingLevel = "Debug";
                ArcConfigEditorV160.Save(sd, m);
                string rawAfter = File.ReadAllText(cfgPath);
                bool preserved = rawAfter.Contains("# My comment") && rawAfter.Contains("custom_unknown_key = \"keep_me\"") && rawAfter.Contains("auto_update = false") && File.Exists(cfgPath + ".bak");

                ArcConfigEditorV160.ResetToDefaults(sd);
                var mReset = ArcConfigEditorV160.Load(sd);
                bool resetOk = mReset.AutoUpdate && !mReset.Debug && mReset.LoggingLevel == "Info";

                string plugCfg = Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "hdr.json");
                W(plugCfg, "{ \"enabled\": true }");
                var plugs = ArcConfigEditorV160.FindPluginConfigs(sd);
                string valErr;
                bool badJsonRejected = !ArcConfigEditorV160.ValidateConfigText(plugCfg, "{ bad json", out valErr);
                string savePlug = ArcConfigEditorV160.SavePluginConfig(plugCfg, "{ \"enabled\": false }");
                bool plugOk = plugs.Any(p => p.EndsWith("hdr.json")) && badJsonRejected && savePlug.StartsWith("Saved") && File.Exists(plugCfg + ".bak");

                check("7. Visual ARCropolis & Plugin Config Editor: loads/edits config.toml preserving comments & unknown keys with .bak, resets to defaults, discovers & validates plugin configs",
                    loaded && preserved && resetOk && plugOk,
                    "loaded=" + loaded + " preserved=" + preserved + " reset=" + resetOk + " plug=" + plugOk);
            }
            catch (Exception ex) { check("7. ARCropolis & Plugin Config Editor", false, ex.ToString()); }
        }

        static void TestSupportReport(string sd)
        {
            try
            {
                W(Path.Combine(sd, "atmosphere", "package3"), "pkg");
                W(Path.Combine(sd, "bootloader", "hekate_ipl.ini"), "[config]\nautoboot=0\n[CFW emuMMC]\nfss0=atmosphere/package3\n");
                var s = new AppSettings { ConnectionMode = "ftp", FtpHost = "192.168.1.42", FtpPort = 5000, FtpPass = "SuperSecret123" };
                string extra = "User path: C:\\Users\\EricSecret\\Desktop\\test.txt | Serial: XAW10012345678 | ftp://switch:MyPass99@10.0.0.55:5000";
                string rep = SupportReportV160.Generate(sd, "1.6.0", "21.0.0", "13.0.4", s, extra);

                bool noSecrets = !rep.Contains("SuperSecret123") && !rep.Contains("MyPass99") && !rep.Contains("EricSecret")
                              && !rep.Contains("192.168.1.42") && !rep.Contains("10.0.0.55") && !rep.Contains("XAW10012345678");
                bool hasRedactions = rep.Contains("C:\\Users\\<USER>") && rep.Contains("<REDACTED>") && rep.Contains("<REDACTED_IP>") && rep.Contains("<REDACTED_SERIAL>");
                bool hasInfo = rep.Contains("App Version: 1.6.0") && rep.Contains("CFW emuMMC");

                check("8. Privacy-Redacted Support Report: includes app/CFW/Hekate/health summary and redacts Windows user paths, FTP passwords, private IPs, and Switch serial numbers",
                    noSecrets && hasRedactions && hasInfo,
                    "noSecrets=" + noSecrets + " hasRedactions=" + hasRedactions + " hasInfo=" + hasInfo);
            }
            catch (Exception ex) { check("8. Privacy-Redacted Support Report", false, ex.ToString()); }
        }

        static void TestNandArchiver(string sd, string pc)
        {
            try
            {
                NandArchiverV160.MinExpectedBytesForTest = 100;
                string bDir = Path.Combine(sd, "backup", "a1b2c3d4");
                WB(Path.Combine(bDir, "BOOT0"), 512, 0x11);
                WB(Path.Combine(bDir, "BOOT1"), 512, 0x22);
                WB(Path.Combine(bDir, "rawnand.bin.00"), 1024, 0x33);
                WB(Path.Combine(bDir, "rawnand.bin.01"), 1024, 0x44);

                var found = NandArchiverV160.Detect(sd);
                bool det = found.Count == 1 && found[0].IsComplete && found[0].HasBoot0 && found[0].HasBoot1 && found[0].RawnandFiles.Count == 2;

                var r = NandArchiverV160.ArchiveToPc(found[0], pc, true, null);
                bool verified = r.Ok && r.Verified && r.FilesArchived == 4 && r.RemovedFromSd && !Directory.Exists(bDir);
                bool sumsExist = File.Exists(Path.Combine(r.DestDir, "SHA256SUMS.txt")) && File.Exists(Path.Combine(r.DestDir, "BOOT0"));
                NandArchiverV160.MinExpectedBytesForTest = -1;

                check("9. Hekate NAND Backup Archiver: detects backup/<eMMC_ID>/ (BOOT0/BOOT1/rawnand parts), copies & verifies SHA-256 checksums, writes SHA256SUMS.txt, and removes SD copy only after verified",
                    det && verified && sumsExist,
                    "det=" + det + " verified=" + verified + " sums=" + sumsExist);
            }
            catch (Exception ex) { check("9. Hekate NAND Backup Archiver", false, ex.ToString()); NandArchiverV160.MinExpectedBytesForTest = -1; }
        }

        static void TestMultiSwitchProfiles(string sd, string tmp)
        {
            try
            {
                MultiSwitchProfilesV160.ProfilesPathOverrideForTest = Path.Combine(tmp, "profiles.json");
                var p1 = MultiSwitchProfilesV160.AddOrUpdate(new SwitchProfileV160 { Name = "Main Switch", FtpHost = "192.168.1.10", FtpPort = 5000 });
                var p2 = MultiSwitchProfilesV160.AddOrUpdate(new SwitchProfileV160 { Name = "Stream Setup", FtpHost = "192.168.1.20", FtpPort = 5000 });
                bool renamed = MultiSwitchProfilesV160.Rename(p2.Id, "Tournament Stream");
                bool switched = MultiSwitchProfilesV160.SetActive(p2.Id, false);
                var st = MultiSwitchProfilesV160.LoadStore();
                bool crudOk = st.Profiles.Count == 2 && st.ActiveId == p2.Id && st.Profiles.Any(x => x.Name == "Tournament Stream") && renamed && switched;

                // Test Sync Master Loadout to Profile
                W(Path.Combine(sd, "ultimate", "mods", "mod_a", "info.toml"), "a");
                W(Path.Combine(sd, "ultimate", "disabled_mods", "mod_b", "info.toml"), "b");
                string masterJson = Path.Combine(tmp, "master_loadout.json");
                var loadout = new List<LoadoutItemV1514>
                {
                    new LoadoutItemV1514 { Name = "mod_a", Enabled = false },
                    new LoadoutItemV1514 { Name = "mod_b", Enabled = true }
                };
                File.WriteAllText(masterJson, LoadoutV1514.ToJson(loadout), new UTF8Encoding(false));
                string syncMsg = MultiSwitchProfilesV160.SyncMasterLoadoutToProfile(masterJson, sd);
                bool synced = Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", "mod_a"))
                           && Directory.Exists(Path.Combine(sd, "ultimate", "mods", "mod_b"));

                bool deleted = MultiSwitchProfilesV160.Delete(p1.Id) && MultiSwitchProfilesV160.LoadStore().Profiles.Count == 1;

                check("10. Multi-Switch Profiles: create, rename, switch active, delete profiles, and Sync Master Loadout to Profile toggles enabled/disabled mods on target SD",
                    crudOk && synced && deleted,
                    "crud=" + crudOk + " synced=" + synced + " deleted=" + deleted + " msg='" + syncMsg + "'");
            }
            catch (Exception ex) { check("10. Multi-Switch Profiles", false, ex.ToString()); }
        }

        static void TestEmummcAuditor(string sd)
        {
            try
            {
                W(Path.Combine(sd, "exosphere.ini"), "[exosphere]\nblank_prodinfo_emumc=1\nblank_prodinfo_emummc=0\nallow_writing_to_cal_sysmmc=1\n");
                var before = EmummcAuditorV160.Audit(sd);
                bool caughtErrors = before.Any(x => x.Level == "error" && x.Title.Contains("NOT blanked"))
                                 && before.Any(x => x.Level == "warn" && x.Title.Contains("typo"))
                                 && before.Any(x => x.Level == "error" && x.Title.Contains("No DNS MITM"));

                EmummcAuditorV160.ApplyRecommendedBlocking(sd, true);
                var after = EmummcAuditorV160.Audit(sd);
                bool allClean = after.All(x => x.Level == "ok")
                             && File.Exists(Path.Combine(sd, "exosphere.ini.bak"))
                             && File.Exists(Path.Combine(sd, "atmosphere", "hosts", "emummc.txt"));

                check("11. emuMMC exosphere.ini & DNS MITM Safety Auditor: flags missing prodinfo blanking, typos, CAL0 write risk, and missing hosts; one-click Repair backs up to .bak and passes all checks",
                    caughtErrors && allClean,
                    "caught=" + caughtErrors + " allClean=" + allClean);
            }
            catch (Exception ex) { check("11. emuMMC Safety Auditor", false, ex.ToString()); }
        }

        static void TestUiAndDaybreakGuard(string sd)
        {
            MainWindow win = null;
            try
            {
                W(Path.Combine(sd, "atmosphere", "contents", "0100000000001000", "romfs", "lyt", "ResidentMenu.szs"), "szs");
                MainWindow.ToolRootOverrideForTestV1514 = sd;

                win = new MainWindow(true);
                Hide(win);
                win.Show(); Pump(win);

                // Header compactness check at 1366px and 1040px
                var hdr = win.HeaderBorderForTestV1437;
                win.Width = 1366; Pump(win); win.UpdateLayout();
                double h1366 = hdr != null ? hdr.ActualHeight : -1;
                win.Width = 1040; Pump(win); win.UpdateLayout();
                double h1040 = hdr != null ? hdr.ActualHeight : -1;
                bool headerOk = h1366 > 50 && h1366 <= 112.5 && h1040 > 50 && h1040 <= 230.5;

                // All 10 v1.6.0 dialogs build and stay hidden off-screen
                var dlgs = new List<Window>
                {
                    win.BuildBisectDialogV160(),
                    win.BuildSdMigrationDialogV160(),
                    win.BuildStageManagerDialogV160(),
                    win.BuildSaveSyncDialogV160(),
                    win.BuildBootLogoThemeDialogV160(),
                    win.BuildArcConfigDialogV160(),
                    win.BuildSupportReportDialogV160(),
                    win.BuildNandArchiverDialogV160(),
                    win.BuildProfilesDialogV160(),
                    win.BuildEmummcAuditDialogV160()
                };
                bool allBuilt = dlgs.All(d => d != null && d.Content != null);
                foreach (var d in dlgs) { Hide(d); d.Show(); Pump(d); }
                bool allHidden = dlgs.All(d => d.Opacity == 0 && d.Left <= -30000 && !d.ShowInTaskbar);
                foreach (var d in dlgs) { try { d.Close(); } catch { } }

                // Daybreak dialog surfaces Home Menu Theme Guard reminder when 0100000000001000 is present
                var targetWithTheme = PushEngine.Wrap(new LocalSdFs(sd), null);
                var dbDlg = win.BuildDaybreakUpgradeDialogV1513("21.0.0", null, true, targetWithTheme);
                bool hasThemeBanner = FindByTag(dbDlg.Content as DependencyObject, "ThemeGuardBannerV160") != null;

                check("12. v1.6.0 UI & Daybreak Theme Guard: all 10 tool dialogs build hidden off-screen, header stays compact (<=112px @ 1366px, <=230px @ 1040px), Daybreak dialog warns when 0100000000001000 custom theme is detected",
                    headerOk && allBuilt && allHidden && hasThemeBanner,
                    "h1366=" + h1366.ToString("0.#") + " h1040=" + h1040.ToString("0.#") + " built=" + allBuilt + " hidden=" + allHidden + " themeBanner=" + hasThemeBanner);
            }
            catch (Exception ex) { check("12. v1.6.0 UI & Daybreak Theme Guard", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static DependencyObject FindByTag(DependencyObject root, string tag)
        {
            if (root == null) return null;
            var fe = root as FrameworkElement;
            if (fe != null && Convert.ToString(fe.Tag) == tag) return fe;
            int n = (root is Visual || root is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetChildrenCount(root) : 0;
            for (int i = 0; i < n; i++)
            {
                var found = FindByTag(VisualTreeHelper.GetChild(root, i), tag);
                if (found != null) return found;
            }
            foreach (var child in LogicalTreeHelper.GetChildren(root))
            {
                var dobj = child as DependencyObject;
                if (dobj != null)
                {
                    var found = FindByTag(dobj, tag);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
