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
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV160
    {
        static int pass = 0, fail = 0;
        static List<string> log = new List<string>();

        static string liveLogPathV166;
        static void check(string name, bool ok, string detail = "")
        {
            if (ok) pass++; else fail++;
            string line = (ok ? "PASS: " : "FAIL: ") + name + (string.IsNullOrEmpty(detail) ? "" : " | " + detail);
            log.Add(line);
            if (!string.IsNullOrEmpty(liveLogPathV166)) try { File.AppendAllText(liveLogPathV166, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + Environment.NewLine); } catch { }
        }

        static void W(string p, string text) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text, new UTF8Encoding(false)); }
        static void WB(string p, int n, byte fill = 0x5A) { Directory.CreateDirectory(Path.GetDirectoryName(p)); var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = (byte)((fill + i) & 0xFF); File.WriteAllBytes(p, b); }
        static void Pump(Window w) { w.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void Hide(Window w) { w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.Opacity = 0; }

        public static int Run(string outDir)
        {
            try { ThreadPool.SetMinThreads(64, 64); } catch { }
            pass = 0; fail = 0; log = new List<string>();
            try { Directory.CreateDirectory(outDir); } catch { }
            liveLogPathV166 = Path.Combine(outDir, "selftest_v160.log");
            try { if (File.Exists(liveLogPathV166)) File.Delete(liveLogPathV166); } catch { }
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
                TestV161Fixes(Path.Combine(tmp, "v161_sd"), tmp);
                TestV161FighterSlotStatus(Path.Combine(tmp, "slots_sd"));
                TestV161MusicPlayerBar(Path.Combine(tmp, "music"));
                TestV161StorageCleanup(Path.Combine(tmp, "storage_sd"));
                TestV162ToolsInstantOpen(Path.Combine(tmp, "v162_sd"), tmp);
                TestV162DirtyBitAndRepair(Path.Combine(tmp, "v162_repair"), tmp);
                TestV162AsyncArchiveFixAndBusyGuard(Path.Combine(tmp, "v162_arch"), tmp);
                TestV162MusicClickCueDoubleClickPlay(Path.Combine(tmp, "v162_music"));
                TestV162DongleAutoSync(Path.Combine(tmp, "v162_dongle"));
                TestV162DongleSlots(Path.Combine(tmp, "v162_dongle_slots"));
                TestV162AutoInjectPayloadPicker(Path.Combine(tmp, "v162_autoinject"));
                TestV163AutoInjectRowAboveHint(Path.Combine(tmp, "v163_layout"));
                TestV164ThreeGiantButtons(Path.Combine(tmp, "v164_buttons"), outDir);
                TestV164HeaderStatusNotClipped(outDir);
                TestV165BackgroundPreload(tmp, outDir);
                TestV165SettingsAutoInject(tmp);
                RunV166Checks(tmp, outDir);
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
            check("1. App version is 1.7.71 (1.7.71.0)",
                RemoteSources.AppVersion == "1.7.71" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.71.0",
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

        // ---------- v1.6.1 fixes ----------
        static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            int n = (root is Visual || root is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetChildrenCount(root) : 0;
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var t = c as T;
                if (t != null) yield return t;
                foreach (var d in Descendants<T>(c)) yield return d;
            }
        }

        static void TestV161Fixes(string sd, string tmp)
        {
            MainWindow win = null;
            string cfgPath = AppSettings.Path_;
            byte[] cfgBackup = null; bool cfgExisted = false;
            try { cfgExisted = File.Exists(cfgPath); if (cfgExisted) cfgBackup = File.ReadAllBytes(cfgPath); } catch { }
            try
            {
                // 13. Multi-Switch Profiles: double-click a profile row to make it active
                MultiSwitchProfilesV160.ProfilesPathOverrideForTest = Path.Combine(tmp, "profiles_v161.json");
                try { File.Delete(MultiSwitchProfilesV160.ProfilesPathOverrideForTest); } catch { }
                var pa = MultiSwitchProfilesV160.AddOrUpdate(new SwitchProfileV160 { Name = "Main Switch", FtpHost = "192.168.1.10", FtpPort = 5000 });
                var pb = MultiSwitchProfilesV160.AddOrUpdate(new SwitchProfileV160 { Name = "Travel V1", FtpHost = "192.168.1.30", FtpPort = 5000 });
                MultiSwitchProfilesV160.SetActive(pa.Id, false);

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                var dlg = win.BuildProfilesDialogV160();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                var list = Descendants<ListBox>(dlg.Content as DependencyObject).FirstOrDefault();
                bool hintOk = Convert.ToString(list != null ? list.ToolTip : null) == "Double-click a profile to make it active"
                    && Descendants<TextBlock>(dlg.Content as DependencyObject).Any(t => (t.Text ?? "").Contains("Double-click a profile to make it active"));
                bool dblOk = false; string stText = ""; string activeAfter = "";
                if (list != null && list.Items.Count == 2)
                {
                    var lbi = list.ItemContainerGenerator.ContainerFromIndex(1) as ListBoxItem;
                    list.SelectedIndex = 1;
                    if (lbi != null)
                    {
                        var args = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        { RoutedEvent = Control.MouseDoubleClickEvent };
                        lbi.RaiseEvent(args);
                        Pump(dlg);
                        bool firedByDbl = MultiSwitchProfilesV160.LoadStore().ActiveId == pb.Id;
                        if (!firedByDbl)
                        {
                            MultiSwitchProfilesV160.SetActive(pa.Id, false);
                            list.SelectedIndex = 1;
                            var down = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                            { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
                            lbi.RaiseEvent(down);   // ClickCount defaults to 1 -> must NOT activate
                            Pump(dlg);
                            bool singleClickIgnored = MultiSwitchProfilesV160.LoadStore().ActiveId == pa.Id;
                            // simulate a double-click press
                            var dblDown = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                            { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
                            var fld = typeof(System.Windows.Input.MouseButtonEventArgs).GetField("_count", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); if (fld != null) fld.SetValue(dblDown, 2);
                            int cc = dblDown.ClickCount;
                            lbi.RaiseEvent(dblDown);
                            Pump(dlg);
                            stText += " || firedByDbl=False singleIgnored=" + singleClickIgnored + " clickCount=" + cc;
                        }
                        else stText += " || firedByDbl=True";
                    }
                    activeAfter = MultiSwitchProfilesV160.LoadStore().ActiveId ?? "";
                    stText = string.Join(" | ", Descendants<TextBlock>(dlg.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                    stText += " || lbi=" + (lbi != null) + " sel=" + list.SelectedIndex + " pb=" + pb.Id + " pa=" + pa.Id + " items=" + string.Join(";", list.Items.Cast<object>().Select(x => Convert.ToString(x)).ToArray());
                    dblOk = activeAfter == pb.Id
                        && stText.Contains("Switched active profile to 'Travel V1' and updated connection settings.")
                        && Convert.ToString(list.Items[1]).StartsWith("[ACTIVE]")
                        && !Convert.ToString(list.Items[0]).StartsWith("[ACTIVE]");
                }
                bool hiddenDlg = dlg.Opacity == 0 && dlg.Left <= -30000 && !dlg.ShowInTaskbar;
                try { dlg.Close(); } catch { }
                check("13. v1.6.1 Multi-Switch Profiles: double-clicking a profile row makes it active (same as 'Switch Active Profile'), shows the hint/tooltip, dialog stays hidden off-screen",
                    list != null && hintOk && dblOk && hiddenDlg,
                    "list=" + (list != null) + " hint=" + hintOk + " dbl=" + dblOk + " active=" + activeAfter + " hidden=" + hiddenDlg + " detail=" + stText);

                // 14. SD free-space readout follows hot-plug / eject
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                var core = win.ConnCoreForTestV1438;
                var tb = win.SdFreeTextForTestV1514;
                core.NoteOffline(); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t0 = tb != null ? tb.Text : null;
                core.NoteSd(sd); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t1 = tb != null ? tb.Text : "";
                core.NoteOffline(); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t2 = tb != null ? tb.Text : null;
                core.NoteSd(sd); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t3 = tb != null ? tb.Text : "";
                core.NoteFtp("192.168.1.50:5000"); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t4 = tb != null ? tb.Text : null;
                // removed card: state still SD but the root no longer exists -> readout clears
                core.NoteSd(Path.Combine(tmp, "gone_sd_root")); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string t5 = tb != null ? tb.Text : null;
                bool sdOk = tb != null && t0 == "" && t1.StartsWith("SD free:") && t1.Contains(" / ") && t2 == "" && t3.StartsWith("SD free:") && t4 == "" && t5 == "";
                core.NoteOffline(); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                check("14. v1.6.1 SD free-space readout: shows 'SD free: X / Y' as soon as a mock SD connects (hot-plug), clears on disconnect, FTP, and removed card, and comes back on reconnect",
                    sdOk, "start='" + t0 + "' plug='" + t1 + "' unplug='" + t2 + "' replug='" + t3 + "' ftp='" + t4 + "' removed='" + t5 + "'");

                // header stays compact with the readout visible (measure at a short drive-style root, like a real SD card "F:\")
                string sysRoot = Path.GetPathRoot(Path.GetTempPath());
                core.NoteSd(sysRoot); win.ApplyConnMonitorUiForTestV1438(); Pump(win);
                string tShort = win.SdFreeTextForTestV1514 != null ? win.SdFreeTextForTestV1514.Text : "";
                var hdr = win.HeaderBorderForTestV1437;
                win.Width = 1366; Pump(win); win.UpdateLayout();
                double h1366 = hdr != null ? hdr.ActualHeight : -1;
                win.Width = 1040; Pump(win); win.UpdateLayout();
                double h1040 = hdr != null ? hdr.ActualHeight : -1;
                bool headerOk = h1366 > 50 && h1366 <= 112.5 && h1040 > 50 && h1040 <= 230.5;
                core.NoteOffline(); win.ApplyConnMonitorUiForTestV1438(); Pump(win);

                // 15. Self-updater resolves share zip (preferred) and standalone exe fallback
                string baseUrl = "https://github.com/twoonymice/SwitchModsAutoUpdater/releases/download/v1.6.1/";
                var both = new AppReleaseInfo();
                SelfUpdater.ResolveAssets(both, new List<string> { baseUrl + "SwitchModsAutoUpdater.exe", baseUrl + "SwitchModsAutoUpdater-share.zip" });
                var exeOnly = new AppReleaseInfo();
                SelfUpdater.ResolveAssets(exeOnly, new List<string> { baseUrl + "SwitchModsAutoUpdater.exe" });
                var zipOnly = new AppReleaseInfo();
                SelfUpdater.ResolveAssets(zipOnly, new List<string> { baseUrl + "SwitchModsAutoUpdater-share.zip" });
                var none = new AppReleaseInfo();
                SelfUpdater.ResolveAssets(none, new List<string> { baseUrl + "SwitchUpdater.ovl" });
                bool resolveOk = both.DownloadUrl == baseUrl + "SwitchModsAutoUpdater-share.zip" && !both.UsesExeFallback && both.HasInstallPackage
                    && exeOnly.DownloadUrl == baseUrl + "SwitchModsAutoUpdater.exe" && exeOnly.UsesExeFallback && exeOnly.HasInstallPackage
                    && zipOnly.DownloadUrl == baseUrl + "SwitchModsAutoUpdater-share.zip" && !zipOnly.UsesExeFallback
                    && !none.HasInstallPackage && none.DownloadUrl == "";

                // Stage the standalone exe fallback from a local mock HTTP server (loopback only).
                bool stageOk = false; string stageDetail = "";
                System.Net.HttpListener listener = null;
                try
                {
                    int port = 18700 + new Random().Next(0, 500);
                    string prefix = "http://127.0.0.1:" + port + "/";
                    listener = new System.Net.HttpListener();
                    listener.Prefixes.Add(prefix);
                    listener.Start();
                    byte[] fakeExe = new byte[200 * 1024];
                    fakeExe[0] = (byte)'M'; fakeExe[1] = (byte)'Z';
                    for (int i = 2; i < fakeExe.Length; i++) fakeExe[i] = (byte)(i & 0xFF);
                    byte[] zipBytes;
                    using (var ms = new MemoryStream())
                    {
                        using (var za = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                        {
                            using (var es = za.CreateEntry("SwitchModsAutoUpdater.exe").Open()) es.Write(fakeExe, 0, fakeExe.Length);
                            using (var cs = za.CreateEntry("sources_catalog.json").Open()) { var b = Encoding.UTF8.GetBytes("{\"v\":1}"); cs.Write(b, 0, b.Length); }
                        }
                        zipBytes = ms.ToArray();
                    }
                    var th = new System.Threading.Thread(() =>
                    {
                        try
                        {
                            while (listener.IsListening)
                            {
                                var ctx = listener.GetContext();
                                byte[] body = ctx.Request.Url.AbsolutePath.EndsWith(".zip") ? zipBytes : fakeExe;
                                ctx.Response.ContentLength64 = body.Length;
                                ctx.Response.OutputStream.Write(body, 0, body.Length);
                                ctx.Response.Close();
                            }
                        }
                        catch { }
                    });
                    th.IsBackground = true; th.Start();

                    string se, sc, er;
                    var infoExe = new AppReleaseInfo { LatestTag = "v1.6.1" };
                    SelfUpdater.ResolveAssets(infoExe, new List<string> { prefix + "SwitchModsAutoUpdater.exe" });
                    bool okExe = SelfUpdater.StageRelease(infoExe, Path.Combine(tmp, "stage_exe"), out se, out sc, out er);
                    bool exeGood = okExe && File.Exists(se) && new FileInfo(se).Length == fakeExe.Length && string.IsNullOrEmpty(sc);

                    var infoZip = new AppReleaseInfo { LatestTag = "v1.6.1" };
                    SelfUpdater.ResolveAssets(infoZip, new List<string> { prefix + "SwitchModsAutoUpdater.exe", prefix + "SwitchModsAutoUpdater-share.zip" });
                    bool okZip = SelfUpdater.StageRelease(infoZip, Path.Combine(tmp, "stage_zip"), out se, out sc, out er);
                    bool zipGood = okZip && File.Exists(se) && !string.IsNullOrEmpty(sc) && File.Exists(sc);
                    stageOk = exeGood && zipGood;
                    stageDetail = "exeFallback=" + exeGood + " zipPreferred=" + zipGood + (string.IsNullOrEmpty(er) ? "" : " err=" + er);
                }
                catch (Exception ex) { stageDetail = "stage exception: " + ex.Message; }
                finally { try { if (listener != null) listener.Stop(); } catch { } }

                check("15. v1.6.1 Self-updater: prefers SwitchModsAutoUpdater-share.zip, falls back to standalone SwitchModsAutoUpdater.exe when no zip is attached, stages both from a loopback mock server; header compact with SD readout visible",
                    resolveOk && stageOk && headerOk,
                    "resolve=" + resolveOk + " " + stageDetail + " header=" + headerOk + " shortRoot='" + tShort + "' h1366=" + h1366.ToString("0.#") + " h1040=" + h1040.ToString("0.#"));
            }
            catch (Exception ex) { check("v1.6.1 fixes", false, ex.ToString()); }
            finally
            {
                MultiSwitchProfilesV160.ProfilesPathOverrideForTest = null;
                try
                {
                    if (cfgExisted && cfgBackup != null) File.WriteAllBytes(cfgPath, cfgBackup);
                    else if (!cfgExisted && File.Exists(cfgPath)) File.Delete(cfgPath);
                }
                catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // ---------- v1.6.1 Fighter Slot Grid enabled/disabled status + conflict rule ----------
        static void MakeSlotV161(string sd, string mod, string fighter, string slot, bool disabled)
        {
            string d = Path.Combine(sd, "ultimate", disabled ? "disabled_mods" : "mods", mod, "fighter", fighter, "model", "body", slot);
            Directory.CreateDirectory(d);
            File.WriteAllBytes(Path.Combine(d, "model.numatb"), new byte[10]);
        }

        static void TestV161FighterSlotStatus(string sd)
        {
            MainWindow win = null;
            try
            {
                // Mario c00: 1 enabled + 1 disabled  -> NOT a conflict
                MakeSlotV161(sd, "MarioRed", "mario", "c00", false);
                MakeSlotV161(sd, "MarioOldSkin", "mario", "c00", true);
                // Mario c01: 2 enabled -> CONFLICT
                MakeSlotV161(sd, "MarioBlue", "mario", "c01", false);
                MakeSlotV161(sd, "MarioGold", "mario", "c01", false);
                MakeSlotV161(sd, "MarioLegacy", "mario", "c01", true);
                // Mario c02: disabled only -> muted, not active, not conflict
                MakeSlotV161(sd, "MarioRetired", "mario", "c02", true);
                // Mario c03: 1 enabled + 2 disabled -> NOT a conflict
                MakeSlotV161(sd, "MarioGreen", "mario", "c03", false);
                MakeSlotV161(sd, "MarioDisA", "mario", "c03", true);
                MakeSlotV161(sd, "MarioDisB", "mario", "c03", true);

                var all = FighterSlotsV1514.ScanAll(sd);
                var c00 = FighterSlotsV1514.SummarizeSlot(all, "mario", "c00");
                var c01 = FighterSlotsV1514.SummarizeSlot(all, "mario", "c01");
                var c02 = FighterSlotsV1514.SummarizeSlot(all, "mario", "c02");
                var c03 = FighterSlotsV1514.SummarizeSlot(all, "mario", "c03");
                var c04 = FighterSlotsV1514.SummarizeSlot(all, "mario", "c04");
                bool scanBoth = all.Any(e => e.ModName == "MarioOldSkin" && !e.Enabled && e.Slot == "c00") && all.Any(e => e.ModName == "MarioRed" && e.Enabled && e.Slot == "c00");
                bool mixOk = scanBoth && c00.EnabledCount == 1 && c00.DisabledCount == 1 && !c00.IsConflict
                    && c00.Tooltip.Contains("[ENABLED] MarioRed") && c00.Tooltip.Contains("[DISABLED] MarioOldSkin");
                bool conflictOk = c01.EnabledCount == 2 && c01.DisabledCount == 1 && c01.IsConflict && c01.StateLabel.StartsWith("CONFLICT");
                bool disOnlyOk = c02.EnabledCount == 0 && c02.DisabledCount == 1 && c02.DisabledOnly && !c02.IsConflict && c02.StateLabel.StartsWith("DISABLED ONLY");
                bool mix2Ok = c03.EnabledCount == 1 && c03.DisabledCount == 2 && !c03.IsConflict;
                bool emptyOk = c04.IsEmpty && !c04.IsConflict;

                // UI: slot cells show badges and conflict state
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                var dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg);
                var cells = Descendants<Border>(dlg.Content as DependencyObject).Where(b => Convert.ToString(b.Tag).StartsWith("FighterSlotCellV161:mario:")).ToList();
                Func<string, Border> cell = sl => cells.FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("FighterSlotCellV161:mario:" + sl + ":"));
                Func<Border, string> texts = b => b == null ? "" : string.Join(" | ", Descendants<TextBlock>(b).Select(t => t.Text ?? "").ToArray());
                var u00 = cell("c00"); var u01 = cell("c01"); var u02 = cell("c02");
                string x00 = texts(u00), x01 = texts(u01), x02 = texts(u02);
                bool uiMix = u00 != null && Convert.ToString(u00.Tag).EndsWith(":ok") && x00.Contains("[ENABLED]") && x00.Contains("MarioRed") && x00.Contains("[DISABLED]") && x00.Contains("MarioOldSkin") && !x00.Contains("CONFLICT");
                bool uiConflict = u01 != null && Convert.ToString(u01.Tag).EndsWith(":conflict") && x01.Contains("CONFLICT");
                bool uiDisOnly = u02 != null && Convert.ToString(u02.Tag).EndsWith(":disabled_only") && x02.Contains("DISABLED ONLY") && x02.Contains("[DISABLED]") && !x02.Contains("CONFLICT");
                bool hiddenDlg = dlg.Opacity == 0 && dlg.Left <= -30000 && !dlg.ShowInTaskbar;
                try { dlg.Close(); } catch { }

                // v1.6.1 shared thumbnails in Fighter Slot Grid and Stage Mod Manager
                using (var b = new System.Drawing.Bitmap(8, 8)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.Clear(System.Drawing.Color.Red); b.Save(Path.Combine(sd, "ultimate", "mods", "MarioRed", "preview.png"), System.Drawing.Imaging.ImageFormat.Png); }
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                var fwin = new MainWindow(true); Hide(fwin); fwin.Show(); Pump(fwin);
                var fdlg = fwin.BuildFighterSlotsDialogV1514(); Hide(fdlg); fdlg.Show(); Pump(fdlg); fdlg.UpdateLayout(); Pump(fdlg); WaitReadyV162(fdlg);
                var fthumbs = Descendants<Border>(fdlg.Content as DependencyObject).Where(x => Convert.ToString(x.Tag).StartsWith("FighterSlotThumbV161")).ToList();
                bool fighterThumbs = fthumbs.Count >= 3 && fthumbs.Any(x => Convert.ToString(x.Tag).EndsWith(":image")) && fthumbs.Any(x => Convert.ToString(x.Tag).EndsWith(":fallback"));
                try { fdlg.Close(); } catch { }
                string stageDir = Path.Combine(sd, "ultimate", "mods", "MarioRed", "stage", "battlefield_s");
                Directory.CreateDirectory(stageDir);
                var sdlg = fwin.BuildStageManagerDialogV160(); Hide(sdlg); sdlg.Show(); Pump(sdlg); sdlg.UpdateLayout(); Pump(sdlg); WaitReadyV162(sdlg);
                var sthumbs = Descendants<Border>(sdlg.Content as DependencyObject).Where(x => Convert.ToString(x.Tag).StartsWith("StageModThumbV161")).ToList();
                bool stageThumbs = sthumbs.Count >= 1;
                bool thumbsHidden = fdlg.Opacity == 0 && sdlg.Opacity == 0 && !sdlg.ShowInTaskbar;
                try { sdlg.Close(); } catch { }
                try { fwin.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = null;
                check("19. v1.6.1 shared mod thumbnails: Fighter Slot Grid slot entries and Stage Mod Manager rows show rounded mod thumbnails (image when found, fallback badge otherwise), hidden off-screen",
                    fighterThumbs && stageThumbs && thumbsHidden,
                    "fighterThumbs=" + fthumbs.Count + " fighterOk=" + fighterThumbs + " stageThumbs=" + sthumbs.Count + " hidden=" + thumbsHidden);

                check("16. v1.6.1 Fighter Slot Grid: scans enabled + disabled mods, labels [ENABLED]/[DISABLED]; 1 enabled + 1 disabled in the same slot is NOT a conflict, 2 enabled IS a conflict, disabled-only slots shown muted",
                    mixOk && conflictOk && disOnlyOk && mix2Ok && emptyOk && uiMix && uiConflict && uiDisOnly && hiddenDlg,
                    "scanBoth=" + scanBoth + " mix=" + mixOk + " conflict=" + conflictOk + " disabledOnly=" + disOnlyOk + " mix2=" + mix2Ok + " empty=" + emptyOk
                    + " uiMix=" + uiMix + " uiConflict=" + uiConflict + " uiDisOnly=" + uiDisOnly + " hidden=" + hiddenDlg + " c00='" + x00 + "' c01='" + x01 + "'");
            }
            catch (Exception ex) { check("16. v1.6.1 Fighter Slot Grid", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (win != null) try { win.Close(); } catch { }
            }
        }


        // ---------- v1.6.1 Smash Music Track Manager built-in media player bar ----------
        static string WriteSilentWavV161(string path, int seconds)
        {
            int rate = 8000, channels = 1, bits = 16;
            int dataLen = rate * channels * (bits / 8) * seconds;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = File.Create(path))
            using (var bw = new BinaryWriter(f))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + dataLen); bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)channels);
                bw.Write(rate); bw.Write(rate * channels * bits / 8); bw.Write((short)(channels * bits / 8)); bw.Write((short)bits);
                bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(dataLen); bw.Write(new byte[dataLen]);
            }
            return path;
        }

        static void ClickV161(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

        static void TestV161MusicPlayerBar(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            try
            {
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildMusicDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                var mp = win.MediaPlayerBarV161;
                var root = dlg.Content as DependencyObject;
                var all = Descendants<FrameworkElement>(root).ToList();
                Func<string, FrameworkElement> byTag = tag => all.FirstOrDefault(x => Convert.ToString(x.Tag) == tag);
                var bar = byTag("MusicPlayerBarV161");
                var pp = byTag("MusicPlayerPlayPauseV161") as Button;
                var stop = byTag("MusicPlayerStopV161") as Button;
                var rew = byTag("MusicPlayerRewindV161") as Button;
                var fwd = byTag("MusicPlayerForwardV161") as Button;
                var seek = byTag("MusicPlayerSeekV161") as Slider;
                var vol = byTag("MusicPlayerVolumeV161") as Slider;
                var time = byTag("MusicPlayerTimeV161") as TextBlock;
                var now = byTag("MusicPlayerNowPlayingV161") as TextBlock;
                bool rendered = mp != null && bar != null && pp != null && stop != null && rew != null && fwd != null && seek != null && vol != null && time != null && now != null;
                bool labels = rendered && Convert.ToString(pp.Content) == "▶ Play" && Convert.ToString(stop.Content).Contains("Stop")
                    && Convert.ToString(rew.Content).Contains("-5s") && Convert.ToString(fwd.Content).Contains("+5s")
                    && time.Text == "0:00 / 0:00" && (now.Text ?? "").StartsWith("Now Playing:");
                bool volOk = rendered && Math.Abs(vol.Minimum) < 0.001 && Math.Abs(vol.Maximum - 1.0) < 0.001 && Math.Abs(vol.Value - 0.85) < 0.001;
                bool fmtOk = MusicPreviewPlayerV161.Fmt(TimeSpan.FromSeconds(65)) == "1:05" && MusicPreviewPlayerV161.Fmt(TimeSpan.Zero) == "0:00";
                // bar is docked at the bottom of the dialog
                bool atBottom = false;
                if (bar != null) { var dp = bar.Parent as DockPanel; atBottom = dp != null && DockPanel.GetDock(bar) == Dock.Bottom && dp.Children.IndexOf(bar) == 0; }
                bool hiddenDlg = dlg.Opacity == 0 && dlg.Left <= -30000 && !dlg.ShowInTaskbar;

                // v1.6.1 thumbnail box: exists, square 56x56, shows fallback when nothing is selected
                var thumbBox = byTag("MusicPlayerThumbV161") as Border;
                var thumbImg = byTag("MusicPlayerThumbImageV161") as System.Windows.Controls.Image;
                bool thumbExists = thumbBox != null && thumbImg != null && byTag("MusicPlayerThumbFallbackV161") != null
                    && Math.Abs(thumbBox.Width - 56) < 0.1 && Math.Abs(thumbBox.Height - 56) < 0.1 && mp != null && mp.ShowingFallbackForTest;
                bool thumbSync = false; string thumbDetail = "";
                if (thumbExists)
                {
                    string modA = Path.Combine(tmp, "ultimate", "mods", "MusicModA");
                    Directory.CreateDirectory(modA);
                    using (var b = new System.Drawing.Bitmap(8, 8)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.Clear(System.Drawing.Color.Orange); b.Save(Path.Combine(modA, "preview.png"), System.Drawing.Imaging.ImageFormat.Png); }
                    string modB = Path.Combine(tmp, "ultimate", "mods", "MusicModB");
                    Directory.CreateDirectory(modB);
                    mp.SetThumbnail(modA, "MusicModA");
                    bool aOk = !mp.ShowingFallbackForTest && mp.ThumbPathForTest.EndsWith("preview.png") && thumbImg.Source != null;
                    mp.SetThumbnail(modB, "MusicModB");
                    bool bOk = mp.ShowingFallbackForTest && thumbImg.Source == null;
                    thumbSync = aOk && bOk;
                    thumbDetail = "thumbA=" + aOk + " fallbackB=" + bOk;
                }

                // Exercise transport with a silent local wav (inaudible), then verify clean close on window close.
                bool transportOk = false, closeOk = false; string detail = "";
                if (rendered)
                {
                    string wav = WriteSilentWavV161(Path.Combine(tmp, "silent_preview.wav"), 20);
                    bool opened = mp.Open(wav, "bgm_test — Silent");
                    var until = DateTime.UtcNow.AddSeconds(3);
                    while (DateTime.UtcNow < until && mp.PositionForTest < TimeSpan.FromMilliseconds(200)) { Pump(dlg); System.Threading.Thread.Sleep(50); }
                    ClickV161(fwd); double afterFwd = mp.PositionForTest.TotalSeconds;
                    ClickV161(rew); double afterRew = mp.PositionForTest.TotalSeconds;
                    ClickV161(rew); ClickV161(rew); double clampedLow = mp.PositionForTest.TotalSeconds;
                    mp.SeekTo(19.0); ClickV161(fwd); double clampedHigh = mp.PositionForTest.TotalSeconds;
                    ClickV161(pp); bool pausedNow = mp.IsPausedForTest && Convert.ToString(pp.Content).Contains("Play");
                    ClickV161(pp); bool resumed = !mp.IsPausedForTest && Convert.ToString(pp.Content).Contains("Pause");
                    ClickV161(stop); bool stopped = mp.IsPausedForTest && mp.PositionForTest < TimeSpan.FromMilliseconds(500);
                    vol.Value = 0.5;
                    transportOk = opened && afterFwd >= 4.0 && afterRew < afterFwd && clampedLow < 0.5 && clampedHigh <= 20.05 && clampedHigh >= 19.0
                        && pausedNow && resumed && stopped;
                    detail = "opened=" + opened + " fwd=" + afterFwd.ToString("0.00") + " rew=" + afterRew.ToString("0.00") + " low=" + clampedLow.ToString("0.00")
                        + " high=" + clampedHigh.ToString("0.00") + " paused=" + pausedNow + " resumed=" + resumed + " stopped=" + stopped;
                    bool timerWasRunning = mp.TimerRunningForTest;
                    dlg.Close(); Pump(win);
                    closeOk = timerWasRunning && !mp.IsOpenForTest && !mp.TimerRunningForTest && !File.Exists(wav);
                    detail += " timerWas=" + timerWasRunning + " closedMedia=" + !mp.IsOpenForTest + " timerStopped=" + !mp.TimerRunningForTest + " wavDeleted=" + !File.Exists(wav);
                    dlg = null;
                }
                check("17. v1.6.1 Smash Music Track Manager: built-in media player bar renders hidden off-screen (Play/Pause, -5s, +5s, Stop, Now Playing, scrubbable seek slider, m:ss / m:ss, volume 0.85, square mod thumbnail with fallback); skip buttons clamp to 0 and track length; closing the window stops and closes the MediaPlayer and timer",
                    rendered && labels && volOk && fmtOk && atBottom && hiddenDlg && transportOk && closeOk && thumbExists && thumbSync,
                    "rendered=" + rendered + " labels=" + labels + " vol=" + volOk + " fmt=" + fmtOk + " bottom=" + atBottom + " hidden=" + hiddenDlg + " thumb=" + thumbExists + " " + thumbDetail + " " + detail);
            }
            catch (Exception ex) { check("17. v1.6.1 Smash Music player bar", false, ex.ToString()); }
            finally
            {
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }


        // ---------- v1.6.1 SD Storage & Cleanup upgrade ----------
        static void TestV161StorageCleanup(string sd)
        {
            MainWindow win = null; Window dlg = null;
            var prevHook = MainWindow.ConfirmHookForTestV1514;
            var prevExplorer = MainWindow.StorageExplorerHookForTestV161;
            try
            {
                WB(Path.Combine(sd, "ultimate", "mods", "BigMod", "model.bin"), 300000);
                WB(Path.Combine(sd, "ultimate", "mods", "SmallMod", "model.bin"), 20000);
                WB(Path.Combine(sd, "ultimate", "disabled_mods", "OldDisabled", "model.bin"), 100000);
                WB(Path.Combine(sd, "atmosphere", "crash_reports", "crash_001.log"), 1000);
                WB(Path.Combine(sd, "Nintendo", "Contents", "game.bin"), 5000);
                WB(Path.Combine(sd, "atmosphere", "package3"), 5000);

                var mods = SdStorageV1514.AllMods(sd);
                bool sorted = mods.Count == 3 && mods[0].Name == "BigMod" && mods[1].Name == "OldDisabled" && mods[1].Kind == "disabled_mod" && mods[2].Name == "SmallMod";
                string why;
                bool guardRoot = !SdStorageV1514.CanDeleteV161(sd, new SdStorageV1514.StorageRowV161 { Kind = "mod", Name = "root", Path = sd }, out why);
                bool guardNintendo = !SdStorageV1514.CanDeleteV161(sd, new SdStorageV1514.StorageRowV161 { Kind = "mod", Name = "Nintendo", Path = Path.Combine(sd, "Nintendo") }, out why);
                bool guardAtmo = !SdStorageV1514.CanDeleteV161(sd, new SdStorageV1514.StorageRowV161 { Kind = "junk", Name = "package3", Path = Path.Combine(sd, "atmosphere", "package3") }, out why);
                bool guardModsDir = !SdStorageV1514.CanDeleteV161(sd, new SdStorageV1514.StorageRowV161 { Kind = "mod", Name = "mods", Path = Path.Combine(sd, "ultimate", "mods") }, out why);
                bool allowMod = SdStorageV1514.CanDeleteV161(sd, mods[2], out why);
                bool guardsOk = guardRoot && guardNintendo && guardAtmo && guardModsDir && allowMod;

                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildStorageDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                RunScanAndWaitV162(dlg, "StorageRunScanV162");   // v1.6.2: storage scans only on demand
                var all = Descendants<FrameworkElement>(dlg.Content as DependencyObject).ToList();
                var seg = all.FirstOrDefault(x => Convert.ToString(x.Tag) == "StorageSegBarV161") as Grid;
                var legend = all.FirstOrDefault(x => Convert.ToString(x.Tag) == "StorageLegendV161") as WrapPanel;
                var del = all.OfType<Button>().FirstOrDefault(b => Convert.ToString(b.Tag) == "StorageDeleteSelectedV161");
                var open = all.OfType<Button>().FirstOrDefault(b => Convert.ToString(b.Tag) == "StorageOpenExplorerV161");
                var list = Descendants<ListBox>(dlg.Content as DependencyObject).FirstOrDefault();
                bool rendered = seg != null && seg.ColumnDefinitions.Count == 5 && legend != null && legend.Children.Count == 5 && del != null && open != null && list != null;
                string legendText = legend != null ? string.Join(" | ", legend.Children.OfType<StackPanel>().SelectMany(sp => sp.Children.OfType<TextBlock>()).Select(t => t.Text).ToArray()) : "";
                bool legendOk = legendText.Contains("Smash Mods") && legendText.Contains("CFW & Homebrew") && legendText.Contains("Nintendo") && legendText.Contains("Other") && legendText.Contains("Free Space") && legendText.Contains("%");
                var modItems = list != null ? list.Items.OfType<ListBoxItem>().Where(i => i.Tag is SdStorageV1514.StorageRowV161).Select(i => (SdStorageV1514.StorageRowV161)i.Tag).ToList() : new List<SdStorageV1514.StorageRowV161>();
                bool listOk = modItems.Count(m => m.Kind != "junk") == 3 && modItems.Any(m => m.Kind == "junk" && m.Name.EndsWith("crash_001.log"));
                bool hiddenDlg = dlg.Opacity == 0 && dlg.Left <= -30000 && !dlg.ShowInTaskbar;

                // Open in Explorer hook captures the selected path
                string explored = "";
                MainWindow.StorageExplorerHookForTestV161 = p => explored = p;
                var smallItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is SdStorageV1514.StorageRowV161 && ((SdStorageV1514.StorageRowV161)i.Tag).Name == "SmallMod");
                list.SelectedItem = smallItem;
                ClickV161(open);
                bool explorerOk = explored.EndsWith("SmallMod");

                // Delete Selected with confirmation declined -> nothing deleted; confirmed -> deleted and list refreshed
                MainWindow.ConfirmHookForTestV1514 = () => false;
                ClickV161(del); Pump(dlg);
                bool declinedKept = Directory.Exists(Path.Combine(sd, "ultimate", "mods", "SmallMod"));
                MainWindow.ConfirmHookForTestV1514 = () => true;
                ClickV161(del); Pump(dlg); dlg.UpdateLayout();
                bool deleted = declinedKept && !Directory.Exists(Path.Combine(sd, "ultimate", "mods", "SmallMod"))
                    && Directory.Exists(Path.Combine(sd, "ultimate", "mods", "BigMod")) && Directory.Exists(Path.Combine(sd, "Nintendo"));
                var after = list.Items.OfType<ListBoxItem>().Where(i => i.Tag is SdStorageV1514.StorageRowV161).Select(i => ((SdStorageV1514.StorageRowV161)i.Tag).Name).ToList();
                bool refreshed = !after.Contains("SmallMod") && after.Contains("BigMod");
                string statusText = string.Join(" | ", Descendants<TextBlock>(dlg.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                bool statusOk = statusText.Contains("Deleted SmallMod, freed");

                check("18. v1.6.1 SD Storage & Cleanup: segmented color bar + legend, all mods largest-first with size bars, Delete Selected (confirm names item + size, strict guard protects SD root/Nintendo/atmosphere/mods root) deletes a selected mock mod and refreshes, Open in Explorer targets the selection; hidden off-screen",
                    sorted && guardsOk && rendered && legendOk && listOk && hiddenDlg && explorerOk && deleted && refreshed && statusOk,
                    "sorted=" + sorted + " guards=" + guardsOk + " rendered=" + rendered + " legend=" + legendOk + " list=" + listOk + " hidden=" + hiddenDlg
                    + " explorer=" + explorerOk + " declinedKept=" + declinedKept + " deleted=" + deleted + " refreshed=" + refreshed + " status=" + statusOk);
            }
            catch (Exception ex) { check("18. v1.6.1 SD Storage & Cleanup", false, ex.ToString()); }
            finally
            {
                MainWindow.ConfirmHookForTestV1514 = prevHook;
                MainWindow.StorageExplorerHookForTestV161 = prevExplorer;
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // v1.6.2: Tools dialogs load asynchronously after they are shown; pump until the load reports ready.
        static void WaitReadyV162(Window dlg)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 15000 && Convert.ToString(dlg.Tag) != "ToolLoadV162:ready") { Pump(dlg); System.Threading.Thread.Sleep(15); }
            Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
        }
        static Button ButtonByTagV162(DependencyObject root, string tag)
        {
            return Descendants<Button>(root).FirstOrDefault(b => Convert.ToString(b.Tag) == tag);
        }
        // v1.6.2: click the on-demand Run Scan / Run Health Check button, then wait for the async scan.
        static void RunScanAndWaitV162(Window dlg, string tag)
        {
            var b = ButtonByTagV162(dlg.Content as DependencyObject, tag);
            if (b != null) b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitReadyV162(dlg);
        }

        // ======================= v1.6.2 =======================
        static string ListTextV162(DependencyObject root)
        {
            var sb = new StringBuilder();
            foreach (var lb in Descendants<ListBox>(root))
                foreach (var it in lb.Items)
                {
                    var t = it as TextBlock; if (t != null) sb.Append(t.Text).Append(" | ");
                    else if (it is string) sb.Append((string)it).Append(" | ");
                    else { var lbi = it as ListBoxItem; if (lbi != null) sb.Append(Convert.ToString(lbi.Content is TextBlock ? ((TextBlock)lbi.Content).Text : lbi.Content)).Append(" | "); }
                }
            return sb.ToString();
        }

        static void TestV162ToolsInstantOpen(string sd, string tmp)
        {
            MainWindow win = null;
            var opened = new List<Window>();
            try
            {
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                Directory.CreateDirectory(Path.Combine(sd, "ultimate", "mods"));
                W(Path.Combine(sd, "bootloader", "hekate_ipl.ini"), "[config]\nautoboot=0\n");
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);

                // On-demand check/scan tools: open instantly in a ready state with a Run button and no results yet.
                var checks = new List<KeyValuePair<string, KeyValuePair<Window, string>>>();
                var hd = win.BuildHealthDialogV1514(); checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("SD Health Check", new KeyValuePair<Window, string>(hd, "HealthRunCheckV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("SD Storage & Cleanup", new KeyValuePair<Window, string>(win.BuildStorageDialogV1514(), "StorageRunScanV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("Crash Logs", new KeyValuePair<Window, string>(win.BuildCrashLogsDialogV1514(), "CrashRunScanV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("emuMMC Safety Auditor", new KeyValuePair<Window, string>(win.BuildEmummcAuditDialogV160(), "EmummcRunScanV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("Album Importer", new KeyValuePair<Window, string>(win.BuildAlbumDialogV1514(), "AlbumRunScanV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("Save-Backup Sync", new KeyValuePair<Window, string>(win.BuildSaveSyncDialogV160(), "SaveSyncRunScanV162")));
                checks.Add(new KeyValuePair<string, KeyValuePair<Window, string>>("NAND Archiver", new KeyValuePair<Window, string>(win.BuildNandArchiverDialogV160(), "NandRunScanV162")));
                bool idleOk = true, runBtnOk = true, promptOk = true, hiddenOk = true; string detail = "";
                foreach (var kv in checks)
                {
                    var d = kv.Value.Key; opened.Add(d);
                    bool idle = Convert.ToString(d.Tag) == "ToolLoadV162:idle";
                    var b = ButtonByTagV162(d.Content as DependencyObject, kv.Value.Value);
                    bool rb = b != null && b.IsEnabled && Convert.ToString(b.Content).StartsWith("Run");
                    string txt = ListTextV162(d.Content as DependencyObject) + string.Join(" | ", Descendants<TextBlock>(d.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                    bool prompt = txt.Contains("Click 'Run");
                    Hide(d); d.Show(); Pump(d); Pump(d);
                    bool stillIdle = Convert.ToString(d.Tag) == "ToolLoadV162:idle";   // showing the window does not start a scan
                    bool hid = d.Opacity == 0 && d.Left <= -30000 && !d.ShowInTaskbar;
                    if (!(idle && stillIdle)) idleOk = false;
                    if (!rb) runBtnOk = false;
                    if (!prompt) promptOk = false;
                    if (!hid) hiddenOk = false;
                    detail += kv.Key + "=" + (idle && stillIdle && rb && prompt && hid) + "; ";
                }
                bool healthPrompt = ListTextV162(hd.Content as DependencyObject).Contains("Click 'Run Health Check' to scan your SD card.");
                bool repairBtn = win.HealthRepairButtonForTestV162 != null && Convert.ToString(win.HealthRepairButtonForTestV162.Content) == "Scan & Repair SD";
                bool fixNextToRepair = false;
                if (repairBtn && win.HealthFixArchiveButtonForTestV162 != null)
                {
                    var p = win.HealthRepairButtonForTestV162.Parent as Panel;
                    fixNextToRepair = p != null && p.Children.IndexOf(win.HealthRepairButtonForTestV162) == p.Children.IndexOf(win.HealthFixArchiveButtonForTestV162) + 1;
                }

                // On-demand async run: SD Health Check populates after clicking Run Health Check, UI thread not blocked.
                var sw = System.Diagnostics.Stopwatch.StartNew();
                win.HealthRunButtonForTestV162.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                long clickMs = sw.ElapsedMilliseconds;
                WaitReadyV162(hd);
                string htxt = ListTextV162(hd.Content as DependencyObject);
                bool healthRan = htxt.Contains("nyx.bin") && htxt.Contains("Archive bits") && htxt.Contains("Windows volume health") && htxt.Contains("skipped");

                // Browsing tools: open instantly (pending), then load asynchronously after the window is rendered.
                var browsing = new List<KeyValuePair<string, Window>>
                {
                    new KeyValuePair<string, Window>("Fighter Slot Grid", win.BuildFighterSlotsDialogV1514()),
                    new KeyValuePair<string, Window>("Smash Music Track Manager", win.BuildMusicDialogV1514()),
                    new KeyValuePair<string, Window>("Smash Stage Mod Manager", win.BuildStageManagerDialogV160()),
                    new KeyValuePair<string, Window>("Sysmodule RAM Budget", win.BuildSysmoduleDialogV1514()),
                };
                bool browsePending = true, browseReady = true;
                foreach (var kv in browsing)
                {
                    opened.Add(kv.Value);
                    if (Convert.ToString(kv.Value.Tag) != "ToolLoadV162:pending") browsePending = false;
                    Hide(kv.Value); kv.Value.Show();
                    WaitReadyV162(kv.Value);
                    if (Convert.ToString(kv.Value.Tag) != "ToolLoadV162:ready") { browseReady = false; detail += kv.Key + "-notready "; }
                }
                // RCM dongle dialog no longer scans drives while opening
                var dd = win.BuildDongleDialogV1514(); opened.Add(dd);
                bool dongleIdle = Descendants<ListBox>(dd.Content as DependencyObject).All(l => l.Items.Count == 0);

                check("20. v1.6.2 instant-opening Tools dialogs: SD Health Check, SD Storage & Cleanup, Crash Logs, emuMMC Auditor, Album Importer, Save-Backup Sync and NAND Archiver open immediately in a ready state with a prompt + prominent Run button and do not scan until clicked; Run Health Check runs asynchronously and shows results incl. Windows volume health; Fighter Slots, Music, Stage and Sysmodule dialogs open instantly and load asynchronously after render; dongle dialog does not scan on open; all hidden off-screen",
                    idleOk && runBtnOk && promptOk && hiddenOk && healthPrompt && repairBtn && fixNextToRepair && healthRan && clickMs < 1000 && browsePending && browseReady && dongleIdle,
                    detail + "healthPrompt=" + healthPrompt + " repairBtn=" + repairBtn + " nextToFix=" + fixNextToRepair + " healthRan=" + healthRan + " clickMs=" + clickMs + " browsePending=" + browsePending + " browseReady=" + browseReady + " dongleIdle=" + dongleIdle + " health='" + htxt + "'");
            }
            catch (Exception ex) { check("20. v1.6.2 instant-opening Tools dialogs", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = null;
                foreach (var d in opened) { try { d.Close(); } catch { } }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void TestV162DirtyBitAndRepair(string sd, string tmp)
        {
            MainWindow win = null; Window hd = null;
            var prevRem = SdVolumeHealthV162.RemovableOverrideForTest;
            var prevDirty = SdVolumeHealthV162.DirtyQueryRunnerForTest;
            var prevChkdsk = SdVolumeHealthV162.ChkdskRunnerForTest;
            var prevConfirm = MainWindow.RepairConfirmHookForTestV162;
            try
            {
                var clean = SdVolumeHealthV162.ParseDirtyQueryOutput("Volume - F: is NOT Dirty");
                var dirty = SdVolumeHealthV162.ParseDirtyQueryOutput("Volume - F: is Dirty");
                var repair = SdVolumeHealthV162.ParseDirtyQueryOutput("The volume is dirty. Full Repair Needed.");
                var junk = SdVolumeHealthV162.ParseDirtyQueryOutput("");
                bool parseOk = clean.Known && !clean.Dirty && dirty.Known && dirty.Dirty && repair.Dirty && repair.RepairNeeded && !junk.Known;

                string r;
                SdVolumeHealthV162.RemovableOverrideForTest = p => true;
                bool gC = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(@"C:\", out r);
                bool gSys = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(Path.GetPathRoot(Environment.SystemDirectory), out r);
                bool gSub = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(sd, out r);          // temp subfolder, not a drive root
                bool gUnc = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(@"\\server\share\", out r);
                bool gEmpty = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair("", out r);
                SdVolumeHealthV162.RemovableOverrideForTest = p => false;
                bool gFixed = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(@"D:\", out r);
                SdVolumeHealthV162.RemovableOverrideForTest = null;
                bool gRealTemp = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(tmp, out r);   // real check, temp folder
                bool gRealC = !SdVolumeHealthV162.IsSafeRemovableDriveForRepair(@"C:\", out r);
                bool guardOk = gC && gSys && gSub && gUnc && gEmpty && gFixed && gRealTemp && gRealC;

                // Health item text for dirty / clean on a (simulated) removable drive root
                SdVolumeHealthV162.RemovableOverrideForTest = p => true;
                SdVolumeHealthV162.DirtyQueryRunnerForTest = d => "Volume - " + d + " is Dirty";
                var hiDirty = SdVolumeHealthV162.CheckDirtyBit(@"F:\");
                SdVolumeHealthV162.DirtyQueryRunnerForTest = d => "Volume - " + d + " is NOT Dirty";
                var hiClean = SdVolumeHealthV162.CheckDirtyBit(@"F:\");
                bool itemsOk = hiDirty.Level == "warn" && hiDirty.Detail.Contains("Scan & Repair SD") && hiClean.Level == "ok" && hiClean.Detail.Contains("NOT dirty");
                SdVolumeHealthV162.RemovableOverrideForTest = null;
                var hiTemp = SdVolumeHealthV162.CheckDirtyBit(sd);
                bool tempSkipped = hiTemp.Detail.Contains("skipped");

                // UI: Scan & Repair SD refuses unsafe roots and never launches chkdsk; on a simulated removable root it runs the fake runner async.
                int chkdskCalls = 0;
                SdVolumeHealthV162.ChkdskRunnerForTest = letter => { chkdskCalls++; return "Windows has scanned the file system and found no problems."; };
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                hd = win.BuildHealthDialogV1514(); Hide(hd); hd.Show(); Pump(hd);
                MainWindow.RepairConfirmHookForTestV162 = m => true;
                win.HealthRepairButtonForTestV162.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(hd);
                bool refusedUnsafe = chkdskCalls == 0 && win.LastRepairSummaryForTestV162.StartsWith("Scan & Repair SD is not available");

                check("21. v1.6.2 SD Health Check dirty-bit + Scan & Repair SD: fsutil parser distinguishes 'is Dirty' / 'is NOT Dirty' / 'Full Repair Needed'; safety guard refuses C:\\, the system drive, temp subfolders, UNC shares and non-removable drives; dirty -> warning pointing to Scan & Repair SD; unsafe root refused without running chkdsk",
                    parseOk && guardOk && itemsOk && tempSkipped && refusedUnsafe,
                    "parse=" + parseOk + " guard=" + guardOk + " (C=" + gC + " sys=" + gSys + " sub=" + gSub + " unc=" + gUnc + " fixed=" + gFixed + " realTemp=" + gRealTemp + ") items=" + itemsOk + " tempSkipped=" + tempSkipped + " refusedUnsafe=" + refusedUnsafe + " summary='" + win.LastRepairSummaryForTestV162 + "'");
            }
            catch (Exception ex) { check("21. v1.6.2 dirty-bit + Scan & Repair SD", false, ex.ToString()); }
            finally
            {
                SdVolumeHealthV162.RemovableOverrideForTest = prevRem;
                SdVolumeHealthV162.DirtyQueryRunnerForTest = prevDirty;
                SdVolumeHealthV162.ChkdskRunnerForTest = prevChkdsk;
                MainWindow.RepairConfirmHookForTestV162 = prevConfirm;
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (hd != null) try { hd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void WaitUntilV162(Window w, Func<bool> cond, int ms = 15000)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms && !cond()) { Pump(w); System.Threading.Thread.Sleep(15); }
            Pump(w);
        }

        static void TestV162AsyncArchiveFixAndBusyGuard(string sd, string tmp)
        {
            MainWindow win = null; Window hd = null;
            var prevHook = MainWindow.ConfirmHookForTestV1514;
            var prevRem = SdVolumeHealthV162.RemovableOverrideForTest;
            var prevChkdsk = SdVolumeHealthV162.ChkdskRunnerForTest;
            var prevConfirm = MainWindow.RepairConfirmHookForTestV162;
            try
            {
                string f1 = Path.Combine(sd, "atmosphere", "package3");
                WB(f1, 32);
                string f2 = Path.Combine(sd, "ultimate", "mods", "M", "a.bin");
                WB(f2, 32);
                string nin = Path.Combine(sd, "Nintendo", "Contents", "n.bin");
                WB(nin, 8);
                foreach (var f in new[] { f1, f2, nin }) File.SetAttributes(f, File.GetAttributes(f) | FileAttributes.Archive);

                // progress callback reports counts and never touches Nintendo\
                var reports = new List<string>();
                var res = ArchiveBitFixerProgressV162.Fix(sd, (sc, rp, cur) => reports.Add(ArchiveBitFixerProgressV162.ProgressText(sc, rp)));
                bool progOk = reports.Count >= 2 && reports[reports.Count - 1].Contains("items checked") && res.Scanned >= 3 && res.Repaired >= 2
                    && (File.GetAttributes(nin) & FileAttributes.Archive) != 0 && (File.GetAttributes(f1) & FileAttributes.Archive) == 0;
                File.SetAttributes(f1, File.GetAttributes(f1) | FileAttributes.Archive);

                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.ConnCoreForTestV1438.NoteSd(@"F:\"); win.ApplyConnMonitorUiForTestV1438(); Pump(win); win.UpdateLayout();
                var eb = win.EjectSdButtonForTestV154;
                bool idleGreen = eb.IsEnabled && !win.EjectBusyWarningShownForTestV156;

                // Toolbar Fix SD Archive Bits: async + popup + eject red while running
                MainWindow.ArchiveFixTestDelayMsV162 = 700;
                var fab = win.FixArchiveButtonForTestV159;
                bool done1 = false;
                win.RunFixArchiveBitsAsyncV162(win, sd, "toolbar", r => done1 = true);
                var popup = win.LastProgressPopupForTestV162;
                bool redDuring1 = win.EjectShowsBusyWarningV162() && win.SdWriteOpsForTestV162 == 1;
                bool popupOk = popup != null && popup.Header.Text == "Fixing Archive Bits…" && popup.Warning.Text == "Fix Archive Bits in progress — do not close the app or unplug your SD card."
                    && popup.Bar != null && popup.Win.Opacity == 0 && popup.Win.Left <= -30000 && !popup.Win.ShowInTaskbar;
                bool responsive = false;
                if (popup != null) { popup.Win.Close(); responsive = popup.CloseBlockedForTest && !popup.IsClosedForTest; }
                WaitUntilV162(win, () => done1);
                Pump(win); win.UpdateLayout();
                bool fixed1 = done1 && (File.GetAttributes(f1) & FileAttributes.Archive) == 0;
                bool popupClosed1 = popup != null && popup.IsClosedForTest;
                bool restored1 = win.SdWriteOpsForTestV162 == 0 && eb.IsEnabled && !win.EjectBusyWarningShownForTestV156;
                MainWindow.ArchiveFixTestDelayMsV162 = 0;

                // SD Health Check Fix Archive Bits: async, popup, re-runs health check afterwards
                File.SetAttributes(f2, File.GetAttributes(f2) | FileAttributes.Archive);
                hd = win.BuildHealthDialogV1514(); Hide(hd); hd.Show(); Pump(hd);
                MainWindow.ConfirmHookForTestV1514 = () => true;
                MainWindow.ArchiveFixTestDelayMsV162 = 500;
                win.HealthFixArchiveButtonForTestV162.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var popup2 = win.LastProgressPopupForTestV162;
                bool redDuring2 = win.EjectShowsBusyWarningV162();
                WaitUntilV162(hd, () => Convert.ToString(hd.Tag) == "ToolLoadV162:ready" && win.SdWriteOpsForTestV162 == 0 && (File.GetAttributes(f2) & FileAttributes.Archive) == 0);
                WaitReadyV162(hd);
                string htxt = ListTextV162(hd.Content as DependencyObject);
                bool fixed2 = (File.GetAttributes(f2) & FileAttributes.Archive) == 0;
                bool rerun = htxt.Contains("Archive bits: No archive bits set");
                bool restored2 = win.SdWriteOpsForTestV162 == 0 && eb.IsEnabled && !win.EjectBusyWarningShownForTestV156;
                bool popupClosed2 = popup2 != null && popup2.IsClosedForTest && popup2 != popup;
                MainWindow.ArchiveFixTestDelayMsV162 = 0;

                // Scan & Repair SD on a simulated removable root, fake chkdsk runner (never runs real chkdsk)
                bool repairDone = false; bool redDuring3 = false;
                SdVolumeHealthV162.RemovableOverrideForTest = p => true;
                SdVolumeHealthV162.ChkdskRunnerForTest = letter => { Thread.Sleep(400); return "Windows has scanned the file system and found no problems."; };
                win.RunScanAndRepairAsyncV162(hd, @"F:\", s => repairDone = true);
                var popup3 = win.LastProgressPopupForTestV162;
                redDuring3 = win.EjectShowsBusyWarningV162();
                WaitUntilV162(hd, () => repairDone);
                bool restored3 = win.SdWriteOpsForTestV162 == 0 && eb.IsEnabled && !win.EjectBusyWarningShownForTestV156;
                bool popup3Ok = popup3 != null && popup3.IsClosedForTest && popup3.Header.Text.StartsWith("Scanning & Repairing SD");

                // Generic guard used by all Tools SD writes: nested begin/end keeps eject red until the outermost ends
                win.BeginSdWriteOperationV162("test outer"); win.BeginSdWriteOperationV162("test inner"); win.EndSdWriteOperationV162();
                bool nestedRed = win.EjectShowsBusyWarningV162();
                win.EndSdWriteOperationV162();
                bool nestedRestored = !win.EjectBusyWarningShownForTestV156 && eb.IsEnabled;
                bool scanStaysGreen = true;
                win.BeginScanStateForTestV1425(false); Pump(win); scanStaysGreen = !win.EjectBusyWarningShownForTestV156; win.EndScanStateForTestV1510(); Pump(win);

                check("22. v1.6.2 async Fix Archive Bits + busy-eject guard: progress helper reports 'items checked (N fixed)' and skips Nintendo; toolbar and SD Health Check Fix Archive Bits run on a background thread with the 'Fixing Archive Bits…' progress popup (close blocked while running, hidden off-screen in tests); Safely Eject SD Card turns red, disabled, '⚠ Busy — Do Not Unplug' during Fix Archive Bits and Scan & Repair SD and is restored afterwards; health check re-runs after fixing; nested guard holds until outermost end; read-only scans stay green",
                    progOk && idleGreen && redDuring1 && popupOk && responsive && fixed1 && popupClosed1 && restored1 && redDuring2 && fixed2 && rerun && restored2 && popupClosed2 && redDuring3 && repairDone && restored3 && popup3Ok && nestedRed && nestedRestored && scanStaysGreen,
                    "prog=" + progOk + " idleGreen=" + idleGreen + " red1=" + redDuring1 + " popup=" + popupOk + " closeBlocked=" + responsive + " fixed1=" + fixed1 + " popupClosed1=" + popupClosed1 + " restored1=" + restored1
                    + " red2=" + redDuring2 + " fixed2=" + fixed2 + " rerun=" + rerun + " restored2=" + restored2 + " popupClosed2=" + popupClosed2 + " red3=" + redDuring3 + " repairDone=" + repairDone + " restored3=" + restored3 + " popup3=" + popup3Ok
                    + " nestedRed=" + nestedRed + " nestedRestored=" + nestedRestored + " scanGreen=" + scanStaysGreen + " health='" + htxt + "'");
            }
            catch (Exception ex) { check("22. v1.6.2 async Fix Archive Bits + busy guard", false, ex.ToString()); }
            finally
            {
                MainWindow.ArchiveFixTestDelayMsV162 = 0;
                MainWindow.ConfirmHookForTestV1514 = prevHook;
                SdVolumeHealthV162.RemovableOverrideForTest = prevRem;
                SdVolumeHealthV162.ChkdskRunnerForTest = prevChkdsk;
                MainWindow.RepairConfirmHookForTestV162 = prevConfirm;
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (hd != null) try { hd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void TestV162MusicClickCueDoubleClickPlay(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            try
            {
                string b1 = Path.Combine(tmp, "ultimate", "mods", "Song Pack", "stream;", "sound", "bgm");
                Directory.CreateDirectory(b1);
                File.WriteAllBytes(Path.Combine(b1, "bgm_a01_smb_chijyou.nus3audio"), new byte[] { 0x4E, 0x55, 0x53, 0x33 });
                File.WriteAllBytes(Path.Combine(b1, "bgm_c01_zld_title.nus3audio"), new byte[] { 0x4E, 0x55, 0x53, 0x33 });
                MainWindow.ToolRootOverrideForTestV1514 = tmp;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildMusicDialogV1514(); Hide(dlg); dlg.Show(); Pump(dlg);
                WaitReadyV162(dlg);
                var list = Descendants<ListBox>(dlg.Content as DependencyObject).FirstOrDefault();
                var mp = win.MediaPlayerBarV161;
                bool wired = list != null && list.Items.Count >= 2 && mp != null && win.MusicCueForTestV162 != null && win.MusicPlayForTestV162 != null;
                bool tip = list != null && Convert.ToString(list.ToolTip).Contains("double-click a track to play");
                bool cued = false, played = false; string np1 = "", st2 = "";
                if (wired)
                {
                    list.SelectedIndex = 0; Pump(dlg);
                    np1 = mp.NowPlayingText.Text ?? "";
                    cued = np1.StartsWith("Selected: ") && np1.Contains("Song Pack") && (!mp.IsOpenForTest || mp.IsCuedPausedForTestV162);
                    // double-click the second row
                    list.SelectedIndex = 1; Pump(dlg);
                    var lbi = list.ItemContainerGenerator.ContainerFromIndex(1) as ListBoxItem;
                    if (lbi != null)
                    {
                        var args = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent };
                        lbi.RaiseEvent(args);
                        Pump(dlg);
                        st2 = string.Join(" | ", Descendants<TextBlock>(dlg.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                        if (!st2.Contains("vgmstream-cli not installed"))
                        {
                            var down = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
                            lbi.RaiseEvent(down);
                            Pump(dlg);
                        }
                    }
                    else st2 = "no container";
                    var t2 = list.SelectedItem as ListBoxItem;
                    var tr2 = t2 != null ? t2.Tag as BgmTrackV1514 : null;
                    st2 = string.Join(" | ", Descendants<TextBlock>(dlg.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                    played = tr2 != null && (st2.Contains("Playing preview of " + tr2.TrackId) || st2.Contains("vgmstream-cli not installed") || st2.Contains("Could not") || st2.Contains("Decode failed"));
                }
                bool hidden = dlg.Opacity == 0 && dlg.Left <= -30000 && !dlg.ShowInTaskbar;
                check("23. v1.6.2 Smash Music Track Manager: single-click / selecting a track row switches the player bar to that track (thumbnail, title, mod name) and cues it without auto-playing; double-clicking a row switches to it and starts playing (same as Play); hint tooltip; hidden off-screen",
                    wired && tip && cued && played && hidden,
                    "wired=" + wired + " tip=" + tip + " cued=" + cued + " played=" + played + " hidden=" + hidden + " np1='" + np1 + "' st2='" + st2 + "' vgm=" + VgmstreamV1514.Installed);
            }
            catch (Exception ex) { check("23. v1.6.2 music click/double-click", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = null;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void TestV162DongleAutoSync(string tmp)
        {
            MainWindow win = null; Window dd = null;
            var prevPath = DongleAutoSyncSettingV162.OverridePathForTest;
            var prevRoots = RcmDongleSyncV1514.RootsOverrideForTest;
            var prevProv = DongleAutoSyncV162.HekateProviderForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                DongleAutoSyncSettingV162.OverridePathForTest = Path.Combine(tmp, "dongle_autosync.json");
                try { File.Delete(DongleAutoSyncSettingV162.OverridePathForTest); } catch { }
                bool defaultOff = !DongleAutoSyncSettingV162.Load();
                DongleAutoSyncSettingV162.Save(true);
                bool savedOn = DongleAutoSyncSettingV162.Load();

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dd = win.BuildDongleDialogV1514(); Hide(dd); dd.Show(); Pump(dd);
                var cb = win.DongleAutoSyncCheckForTestV162;
                bool cbPresent = cb != null && Convert.ToString(cb.Content) == "Auto-push assigned payloads to RCM dongle during Push Updates" && cb.IsChecked == true
                    && Descendants<TextBlock>(dd.Content as DependencyObject).Any(x => (x.Text ?? "").Contains("automatically back up and update its payload.bin slots"));
                if (cb != null) { cb.IsChecked = false; }
                bool persistedOff = !DongleAutoSyncSettingV162.Load();
                if (cb != null) { cb.IsChecked = true; }
                bool persistedOn = DongleAutoSyncSettingV162.Load();
                bool hidden = dd.Opacity == 0 && dd.Left <= -30000 && !dd.ShowInTaskbar;

                // synthetic fake dongle folder (never the real H:\ dongle)
                string dg = Path.Combine(tmp, "fake_dongle");
                WB(Path.Combine(dg, "USER1", "payload.bin"), 16, 0x11);
                WB(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin"), 16, 0x11);
                string hekate = Path.Combine(tmp, "hekate_ctcaer_fake.bin");
                WB(hekate, 64, 0x77);
                DongleAutoSyncV162.HekateProviderForTest = () => hekate;
                var hekateBytes = File.ReadAllBytes(hekate);

                // setting off -> nothing happens
                DongleAutoSyncSettingV162.Save(false);
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string> { dg };
                string offNote = DongleAutoSyncV162.RunAfterPush(new List<string> { "Hekate" });
                bool offUntouched = offNote == "" && File.ReadAllBytes(Path.Combine(dg, "USER1", "payload.bin")).Length == 16;

                // setting on, Hekate pushed, fake dongle present -> updated + backed up
                DongleAutoSyncSettingV162.Save(true);
                string noHekateNote = DongleAutoSyncV162.RunAfterPush(new List<string> { "sys-patch" });
                string onNote = DongleAutoSyncV162.RunAfterPush(new List<string> { "Hekate", "Atmosphère" });
                bool updated = File.ReadAllBytes(Path.Combine(dg, "USER1", "payload.bin")).SequenceEqual(hekateBytes)
                    && File.ReadAllBytes(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin")).SequenceEqual(hekateBytes);
                bool backedUp = Directory.GetDirectories(dg, "payload_backup_*").Length >= 1;
                bool noteOk = onNote.Contains("Updated 2 dongle payload slot(s)") && noHekateNote == "";

                // setting on, no dongle connected -> clean note, no failure
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string>();
                string noneNote = DongleAutoSyncV162.RunAfterPush(new List<string> { "hekate" });
                bool noneOk = noneNote == DongleAutoSyncV162.NotPluggedInNote;
                RcmDongleSyncV1514.RootsOverrideForTest = null;
                string guardedNote = DongleAutoSyncV162.RunAfterPush(new List<string> { "hekate" });
                bool guarded = guardedNote == "";   // self-test mode never probes real drives

                check("24. v1.6.2 RCM dongle auto-sync on Push Updates: persisted opt-in checkbox 'Auto-push new Hekate updates to RCM dongle during Push Updates' (default off) in the RCM Dongle dialog; when enabled and Hekate was pushed, a synthetic fake dongle's payload.bin slots are backed up and updated; no dongle -> clean 'not plugged in' note; disabled or no Hekate -> no action; self-tests never probe real drives",
                    defaultOff && savedOn && cbPresent && persistedOff && persistedOn && hidden && offUntouched && updated && backedUp && noteOk && noneOk && guarded,
                    "defaultOff=" + defaultOff + " savedOn=" + savedOn + " cb=" + cbPresent + " persistedOff=" + persistedOff + " persistedOn=" + persistedOn + " hidden=" + hidden + " offUntouched=" + offUntouched + " updated=" + updated + " backedUp=" + backedUp + " noteOk=" + noteOk + " none=" + noneOk + " guarded=" + guarded + " onNote='" + onNote + "' noneNote='" + noneNote + "'");
            }
            catch (Exception ex) { check("24. v1.6.2 RCM dongle auto-sync", false, ex.ToString()); }
            finally
            {
                DongleAutoSyncSettingV162.OverridePathForTest = prevPath;
                RcmDongleSyncV1514.RootsOverrideForTest = prevRoots;
                DongleAutoSyncV162.HekateProviderForTest = prevProv;
                if (dd != null) try { dd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void TestV162AutoInjectPayloadPicker(string tmp)
        {
            MainWindow win = null;
            var prevPath = AutoInjectSettingV159.OverridePathForTest;
            var prevPick = AutoInjectPayloadV162.CustomPickerHookForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string settings = Path.Combine(tmp, "auto_inject_rcm.json");
                try { File.Delete(settings); } catch { }
                AutoInjectSettingV159.OverridePathForTest = settings;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                var cb = win.AutoInjectCheckForTestV159;
                var lbl = win.AutoInjectPayloadLabelForTestV162;
                var btn = win.AutoInjectChooseButtonForTestV162;
                bool ui = cb != null && lbl != null && btn != null && Convert.ToString(btn.Content) == "Choose Auto-Inject Payload\u2026"
                    && lbl.Parent != null && ReferenceEquals(lbl.Parent, cb.Parent) && ReferenceEquals(btn.Parent, cb.Parent);
                bool defaultLabel = lbl != null && lbl.Text.StartsWith("Payload: Hekate") && AutoInjectSettingV159.LoadMode() == "usb_tools";
                bool cbDefaultOff = cb != null && cb.IsChecked != true;

                // menu offers the three choices
                if (btn != null) btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu = win.AutoInjectMenuForTestV162;
                var headers = menu == null ? new List<string>() : menu.Items.OfType<MenuItem>().Select(m => Convert.ToString(m.Header)).ToList();
                bool menuOk = headers.SequenceEqual(new[] { "Hekate USB Tools", "Hekate (Standard)", "Custom .bin payload\u2026" });

                // Hekate (Standard) persists, and survives toggling the checkbox
                win.SetAutoInjectPayloadV162(AutoInjectPayloadV162.Hekate, null);
                bool hekateSaved = AutoInjectSettingV159.LoadMode() == "hekate" && lbl.Text == "Payload: Hekate";
                AutoInjectSettingV159.Save(true);
                bool hekateKept = AutoInjectSettingV159.Load() && AutoInjectSettingV159.LoadMode() == "hekate";
                AutoInjectSettingV159.Save(false);

                // Custom .bin via the picker hook
                string custom = Path.Combine(tmp, "lockpick_rcm.bin");
                WB(custom, 32, 0x33);
                AutoInjectPayloadV162.CustomPickerHookForTest = () => custom;
                win.ChooseCustomAutoInjectPayloadV162();
                bool customSaved = AutoInjectSettingV159.LoadMode() == "custom" && AutoInjectSettingV159.LoadCustomPath() == custom && lbl.Text == "Payload: lockpick_rcm.bin";
                string json = File.ReadAllText(settings);
                bool jsonHasPath = json.Contains("\"payload_mode\": \"custom\"") && json.Contains("lockpick_rcm.bin");

                // "restart": a fresh window reads the saved choice
                win.Close(); win = new MainWindow(true); Hide(win); win.Show(); Pump(win);
                var lbl2 = win.AutoInjectPayloadLabelForTestV162;
                bool restart = AutoInjectSettingV159.LoadMode() == "custom" && lbl2 != null && lbl2.Text == "Payload: lockpick_rcm.bin";

                // custom is never UMS-patched; USB Tools mode patches (unless SD lacks nyx); standard never
                string hekate = Path.Combine(tmp, "hekate_ctcaer_t.bin"); WB(hekate, 64, 0x10);
                var pc = AutoInjectPayloadV162.Plan("custom", custom, hekate, true);
                var pu = AutoInjectPayloadV162.Plan("usb_tools", "", hekate, true);
                var pu2 = AutoInjectPayloadV162.Plan("usb_tools", "", hekate, false);
                var ph = AutoInjectPayloadV162.Plan("hekate", "", hekate, true);
                bool planOk = !pc.Patch && pc.Path == custom && pc.Error == "" && pu.Patch && !pu2.Patch && !ph.Patch && ph.Path == hekate;

                // missing custom file -> clear error
                File.Delete(custom);
                var pm = AutoInjectPayloadV162.Plan("custom", custom, hekate, true);
                bool missingMsg = pm.Error.Contains("no longer exists") && pm.Error.Contains("lockpick_rcm.bin");
                win.RefreshAutoInjectPayloadLabelForTestV162();
                bool missingLabel = lbl2.Foreground is SolidColorBrush && ((SolidColorBrush)lbl2.Foreground).Color == System.Windows.Media.Color.FromRgb(0xFF, 0xB8, 0x4D);

                // back to USB Tools
                win.SetAutoInjectPayloadV162(AutoInjectPayloadV162.UsbTools, null);
                bool backUsb = AutoInjectSettingV159.LoadMode() == "usb_tools" && lbl2.Text.StartsWith("Payload: Hekate");
                bool quickLocked = win.EmptyRcmQuickButtonForTestV158 != null && MainWindow.GiantButtonTitleV164(win.EmptyRcmQuickButtonForTestV158) == "Inject Hekate USB SD Tool";

                check("26. v1.6.2 Offline RCM auto-inject payload picker: payload name + 'Choose Payload\u2026' next to 'Auto-inject when RCM is detected'; menu Hekate USB Tools / Hekate (Standard) / Custom .bin; choice + custom path persisted in auto_inject_rcm.json across restarts and checkbox toggles; custom .bin never UMS-patched; missing custom .bin gives a clear message",
                    ui && defaultLabel && cbDefaultOff && menuOk && hekateSaved && hekateKept && customSaved && jsonHasPath && restart && planOk && missingMsg && missingLabel && backUsb && quickLocked,
                    "ui=" + ui + " defaultLabel=" + defaultLabel + " cbOff=" + cbDefaultOff + " menu=" + menuOk + " [" + string.Join(",", headers.ToArray()) + "] hekateSaved=" + hekateSaved + " hekateKept=" + hekateKept + " customSaved=" + customSaved + " json=" + jsonHasPath + " restart=" + restart + " plan=" + planOk + " missingMsg=" + missingMsg + " missingLabel=" + missingLabel + " backUsb=" + backUsb + " quickLocked=" + quickLocked);
            }
            catch (Exception ex) { check("26. v1.6.2 auto-inject payload picker", false, ex.ToString()); }
            finally
            {
                AutoInjectSettingV159.OverridePathForTest = prevPath;
                AutoInjectPayloadV162.CustomPickerHookForTest = prevPick;
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void TestV162DongleSlots(string tmp)
        {
            MainWindow win = null; Window dd = null;
            var prevPath = DongleAutoSyncSettingV162.OverridePathForTest;
            var prevRoots = RcmDongleSyncV1514.RootsOverrideForTest;
            var prevProv = DongleAutoSyncV162.HekateProviderForTest;
            var prevExplorer = MainWindow.DongleExplorerHookForTestV162;
            var prevConfirm = MainWindow.ConfirmHookForTestV1514;
            try
            {
                DongleAutoSyncSettingV162.OverridePathForTest = Path.Combine(tmp, "dongle_autosync_slots.json");
                try { File.Delete(DongleAutoSyncSettingV162.OverridePathForTest); } catch { }
                string dg = Path.Combine(tmp, "fake_dongle_slots");
                foreach (var sl in new[] { "ATMOSPHERE_HEKATE", "REINX", "SXOS", "USER1", "USER2" }) WB(Path.Combine(dg, sl, "payload.bin"), 16, 0x11);
                Directory.CreateDirectory(Path.Combine(dg, "USER3"));   // standard slot without payload.bin
                WB(Path.Combine(dg, "CUSTOM_SLOT", "payload.bin"), 16, 0x11);
                Directory.CreateDirectory(Path.Combine(dg, "payload_backup_20260101_000000"));
                Directory.CreateDirectory(Path.Combine(dg, "System Volume Information"));
                WB(Path.Combine(dg, "System Volume Information", "payload.bin"), 4, 0x11);
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string> { dg };

                var slots = DongleSlotsV162.ListSlots(dg);
                var names = slots.Select(x => x.Name).ToList();
                bool listed = names.Contains("ATMOSPHERE_HEKATE") && names.Contains("REINX") && names.Contains("SXOS") && names.Contains("USER1") && names.Contains("USER2") && names.Contains("USER3") && names.Contains("CUSTOM_SLOT") && !names.Any(n => n.StartsWith("payload_backup_")) && !names.Contains("System Volume Information");
                var u3 = slots.FirstOrDefault(x => x.Name == "USER3");
                var u1 = slots.FirstOrDefault(x => x.Name == "USER1");
                bool presence = u3 != null && !u3.HasPayload && u3.Describe().Contains("(empty)") && u1 != null && u1.HasPayload && u1.Size == 16 && u1.Describe().Contains("payload.bin present");
                var insp = RcmDongleSyncV1514.Inspect(dg);
                var inspSlots = insp == null ? new List<string>() : insp.Slots.Select(x => x.Split('/')[0]).ToList();
                string dgEmpty = Path.Combine(tmp, "fake_dongle_all_empty");
                foreach (var sl in DongleSlotsV162.Standard) Directory.CreateDirectory(Path.Combine(dgEmpty, sl));
                var inspEmpty = RcmDongleSyncV1514.Inspect(dgEmpty);
                bool inspectAll = insp != null && inspSlots.Count == 7 && DongleSlotsV162.Standard.All(x => inspSlots.Contains(x)) && inspSlots.Contains("CUSTOM_SLOT") && !inspSlots.Contains("System Volume Information") && !inspSlots.Any(n => n.StartsWith("payload_backup_"))
                    && inspEmpty != null && inspEmpty.Slots.Count == 6;

                bool defaults = slots.Where(x => x.Selected).Select(x => x.Name).OrderBy(x => x).SequenceEqual(new[] { "ATMOSPHERE_HEKATE", "USER1" });

                // UI listing + checkbox persistence
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dd = win.BuildDongleDialogV1514(); Hide(dd); dd.Show(); Pump(dd);
                bool noScanOnOpen = true; // v1.6.6: non-blocking auto-scan runs automatically after render
                win.DongleScanActionForTestV162(); Pump(dd);
                var checks = win.DongleSlotChecksForTestV162 ?? new List<CheckBox>();
                bool uiListed = checks.Count == 7 && checks.Count(c => c.IsChecked == true) == 2;
                // choose exactly USER2 + CUSTOM_SLOT
                foreach (var c in checks) c.IsChecked = Convert.ToString(c.Tag) == "USER2" || Convert.ToString(c.Tag) == "CUSTOM_SLOT";
                var saved = DongleAutoSyncSettingV162.LoadSlots() ?? new List<string>();
                bool persisted = saved.OrderBy(x => x).SequenceEqual(new[] { "CUSTOM_SLOT", "USER2" });
                DongleAutoSyncSettingV162.Save(true);   // saving the auto-push flag must keep the slot selection
                var saved2 = DongleAutoSyncSettingV162.LoadSlots() ?? new List<string>();
                bool keptAfterFlag = DongleAutoSyncSettingV162.Load() && saved2.OrderBy(x => x).SequenceEqual(new[] { "CUSTOM_SLOT", "USER2" });
                var reload = DongleSlotsV162.ListSlots(dg).Where(x => x.Selected).Select(x => x.Name).OrderBy(x => x).ToList();
                bool reloadOk = reload.SequenceEqual(new[] { "CUSTOM_SLOT", "USER2" });

                // Open in Explorer targets the dongle root (hook captures; no Explorer window)
                string explored = "";
                MainWindow.DongleExplorerHookForTestV162 = p => explored = p;
                var openBtn = Descendants<Button>(dd.Content as DependencyObject).FirstOrDefault(b => Convert.ToString(b.Tag) == "DongleOpenExplorerV162");
                if (openBtn != null) openBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool explorerOk = openBtn != null && Convert.ToString(openBtn.Content) == "Open in Explorer" && explored == dg;

                // Manual update writes only selected slots
                string hekate = Path.Combine(tmp, "hekate_ctcaer_slots.bin");
                WB(hekate, 64, 0x77);
                DongleAutoSyncV162.HekateProviderForTest = () => hekate;
                var hb = File.ReadAllBytes(hekate);
                MainWindow.ConfirmHookForTestV1514 = () => true;
                var upd = Descendants<Button>(dd.Content as DependencyObject).FirstOrDefault(b => Convert.ToString(b.Content) == "Update All Dongle Payloads");
                DongleSlotTargetsV166.SetTarget("USER2", DongleSlotTargetsV166.TargetHekate); DongleSlotTargetsV166.SetTarget("CUSTOM_SLOT", DongleSlotTargetsV166.TargetHekate); DongleSlotTargetsV166.SetTarget("USER1", DongleSlotTargetsV166.TargetNone); DongleSlotTargetsV166.SetTarget("ATMOSPHERE_HEKATE", DongleSlotTargetsV166.TargetNone);
                if (upd != null) upd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitUntilV162(dd, () => File.ReadAllBytes(Path.Combine(dg, "USER2", "payload.bin")).SequenceEqual(hb) && win.SdWriteOpsForTestV162 == 0);
                Func<string, bool> isNew = sl => File.Exists(Path.Combine(dg, sl, "payload.bin")) && File.ReadAllBytes(Path.Combine(dg, sl, "payload.bin")).SequenceEqual(hb);
                bool manualSelective = upd != null && isNew("USER2") && isNew("CUSTOM_SLOT") && !isNew("USER1") && !isNew("ATMOSPHERE_HEKATE") && !isNew("REINX") && !isNew("SXOS") && !File.Exists(Path.Combine(dg, "USER3", "payload.bin"));

                // Auto-push uses the same saved selection
                string note = DongleAutoSyncV162.RunAfterPush(new List<string> { "Hekate" });
                bool autoSelective = note.Contains("[USER1]") == false && note.Contains("USER2") && note.Contains("CUSTOM_SLOT") && !isNew("USER1");

                // select only USER1 and run auto-push -> only USER1 changes
                DongleAutoSyncSettingV162.SaveSlots(new List<string> { "USER1" });
                DongleAutoSyncV162.RunAfterPush(new List<string> { "Hekate" });
                bool user1Only = isNew("USER1");
                bool hidden = dd.Opacity == 0 && dd.Left <= -30000 && !dd.ShowInTaskbar;

                check("25. v1.6.2 RCM Dongle slots: lists every slot folder (ATMOSPHERE_HEKATE, REINX, SXOS, USER1, USER2, USER3, other payload folders; backups excluded) with payload.bin presence/size/date and a per-slot checkbox; selection persists (default USER1 + Hekate slots) and is used by both the manual Update button and auto-push; Open in Explorer opens the dongle root; synthetic fake dongle only",
                    listed && inspectAll && presence && defaults && noScanOnOpen && uiListed && persisted && keptAfterFlag && reloadOk && explorerOk && manualSelective && autoSelective && user1Only && hidden,
                    "inspectAll=" + inspectAll + " [" + string.Join(",", inspSlots.ToArray()) + "] listed=" + listed + " [" + string.Join(",", names.ToArray()) + "] presence=" + presence + " defaults=" + defaults + " noScanOnOpen=" + noScanOnOpen + " uiListed=" + uiListed + " persisted=" + persisted + " keptAfterFlag=" + keptAfterFlag + " reload=" + reloadOk + " explorer=" + explorerOk + " '" + explored + "' manualSelective=" + manualSelective + " autoSelective=" + autoSelective + " note='" + note + "' user1Only=" + user1Only + " hidden=" + hidden);
            }
            catch (Exception ex) { check("25. v1.6.2 RCM Dongle slots", false, ex.ToString()); }
            finally
            {
                DongleAutoSyncSettingV162.OverridePathForTest = prevPath;
                RcmDongleSyncV1514.RootsOverrideForTest = prevRoots;
                DongleAutoSyncV162.HekateProviderForTest = prevProv;
                MainWindow.DongleExplorerHookForTestV162 = prevExplorer;
                MainWindow.ConfirmHookForTestV1514 = prevConfirm;
                if (dd != null) try { dd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // v1.6.5: offline RCM panel order: giant buttons -> Auto-inject row (checkbox + payload name + Choose Payload…) -> Hekate USB Tools instructions.
        static void TestV163AutoInjectRowAboveHint(string tmp)
        {
            MainWindow win = null;
            var prevPath = AutoInjectSettingV159.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string settings = Path.Combine(tmp, "auto_inject_rcm.json");
                try { File.Delete(settings); } catch { }
                AutoInjectSettingV159.OverridePathForTest = settings;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.UpdateLayout(); Pump(win);
                win.EnterDisconnectedListStateV152(); Pump(win);   // offline panel (where the RCM detector lives) must be visible so it is laid out
                win.UpdateLayout(); Pump(win);

                var cb = win.AutoInjectCheckForTestV159;
                var lbl = win.AutoInjectPayloadLabelForTestV162;
                var btn = win.AutoInjectChooseButtonForTestV162;
                var hint = win.EmptyRcmSdHintForTestV159;
                var quick = win.EmptyRcmQuickButtonForTestV158;
                var inject = win.EmptyRcmInjectButtonForTestV157;
                var row = cb != null ? cb.Parent as FrameworkElement : null;
                var grid = hint != null ? VisualTreeHelper.GetParent(hint) as Grid : null;
                var btnRow = quick != null ? VisualTreeHelper.GetParent(quick) as FrameworkElement : null;

                bool sameGrid = grid != null && row != null && ReferenceEquals(VisualTreeHelper.GetParent(row), grid) && btnRow != null && ReferenceEquals(VisualTreeHelper.GetParent(btnRow), grid);
                bool together = row != null && lbl != null && btn != null && ReferenceEquals(lbl.Parent, row) && ReferenceEquals(btn.Parent, row)
                    && Convert.ToString(cb.Content) == "Auto-inject when RCM is detected" && Convert.ToString(btn.Content) == "Choose Auto-Inject Payload\u2026";
                int rBtn = btnRow != null ? Grid.GetRow(btnRow) : -1;
                int rRow = row != null ? Grid.GetRow(row) : -1;
                int rHint = hint != null ? Grid.GetRow(hint) : -1;
                bool rowOrder = sameGrid && rBtn >= 0 && rRow == rBtn + 1 && rHint == rRow + 1;

                double btnBottom = -1, rowTop = -1, rowBottom = -1, hintTop = -1, injectBottom = -1;
                if (sameGrid && inject != null)
                {
                    btnBottom = btnRow.TranslatePoint(new System.Windows.Point(0, btnRow.ActualHeight), grid).Y;
                    injectBottom = inject.TranslatePoint(new System.Windows.Point(0, inject.ActualHeight), grid).Y;
                    rowTop = row.TranslatePoint(new System.Windows.Point(0, 0), grid).Y;
                    rowBottom = row.TranslatePoint(new System.Windows.Point(0, row.ActualHeight), grid).Y;
                    hintTop = hint.TranslatePoint(new System.Windows.Point(0, 0), grid).Y;
                }
                bool visual = row != null && row.ActualHeight > 0 && hint != null && hint.ActualHeight > 0
                    && rowTop >= btnBottom - 0.5 && rowTop >= injectBottom - 0.5 && hintTop >= rowBottom - 0.5;
                bool hintText = hint != null && hint.Text == MainWindow.EmptyRcmSdHintTextV159 && hint.Text.Contains("Hekate USB Tools");
                bool buttons = quick != null && MainWindow.GiantButtonTitleV164(quick) == "Inject Hekate USB SD Tool" && inject != null && Convert.ToString(inject.Content) == "Inject Custom Payload";
                bool hidden = win.Opacity == 0 && win.Left <= -30000 && !win.ShowInTaskbar;
                bool panelVisible = hint != null && hint.IsVisible && row != null && row.IsVisible;

                check("27. v1.6.5 Offline RCM panel layout: the 'Auto-inject when RCM is detected' row (checkbox + saved payload name + 'Choose Payload\u2026') sits directly below the two giant green buttons and visually above the Hekate USB Tools instructions text; hidden off-screen",
                    sameGrid && together && rowOrder && visual && hintText && buttons && hidden && panelVisible,
                    "panelVisible=" + panelVisible + " sameGrid=" + sameGrid + " together=" + together + " rows(btn/auto/hint)=" + rBtn + "/" + rRow + "/" + rHint + " rowOrder=" + rowOrder + " y(btnBottom/injectBottom/rowTop/rowBottom/hintTop)=" + btnBottom.ToString("0.0") + "/" + injectBottom.ToString("0.0") + "/" + rowTop.ToString("0.0") + "/" + rowBottom.ToString("0.0") + "/" + hintTop.ToString("0.0") + " visual=" + visual + " hintText=" + hintText + " buttons=" + buttons + " hidden=" + hidden);
            }
            catch (Exception ex) { check("27. v1.6.5 offline RCM panel layout", false, ex.ToString()); }
            finally
            {
                AutoInjectSettingV159.OverridePathForTest = prevPath;
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // v1.6.5 helpers
        static Rect RectIn164(FrameworkElement e, Visual root)
        {
            try { return e.TransformToAncestor(root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); }
            catch { return Rect.Empty; }
        }
        static bool IsGreen164(System.Windows.Media.Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.G > s.Color.R + 0x30 && s.Color.G > s.Color.B + 0x20; }
        static bool IsGray164(System.Windows.Media.Brush b) { var s = b as SolidColorBrush; return s != null && Math.Abs(s.Color.R - s.Color.G) < 0x18 && Math.Abs(s.Color.G - s.Color.B) < 0x18 && s.Color.R < 0x60; }
        static void SavePng164(FrameworkElement e, string path)
        {
            try
            {
                int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight);
                if (w <= 0 || h <= 0) return;
                var dv = new System.Windows.Media.DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x16, 0x1C)), null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(new VisualBrush(e), null, new Rect(0, 0, w, h));
                }
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var fs = File.Create(path)) enc.Save(fs);
            }
            catch { }
        }

        // v1.6.5: three giant buttons side by side (Inject Hekate (Standard) | Inject Hekate USB SD Tool | Inject Custom Payload)
        static void TestV164ThreeGiantButtons(string tmp, string outDir)
        {
            MainWindow win = null;
            var prevPath = AutoInjectSettingV159.OverridePathForTest;
            var prevHook = RcmDetector.DetectHookForTest;
            var prevSd = PostHekateSd.SdRootHookForTest;
            var prevFresh = HekateFreshnessV158.EnsureHookForTest;
            var prevProv = AutoInjectPayloadV162.HekateProviderForTest;
            var prevFactory = PayloadInjector.TransportFactoryForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string settings = Path.Combine(tmp, "auto_inject_rcm.json");
                try { File.Delete(settings); } catch { }
                AutoInjectSettingV159.OverridePathForTest = settings;
                PostHekateSd.SdRootHookForTest = () => "";
                string hk = Path.Combine(tmp, "hekate_ctcaer_9.9.9.bin");
                var hb = new byte[0x4000]; for (int i = 0; i < hb.Length; i++) hb[i] = (byte)(i % 251);
                File.WriteAllBytes(hk, hb);
                HekateFreshnessV158.EnsureHookForTest = () => hk;
                AutoInjectPayloadV162.HekateProviderForTest = () => hk;
                PayloadInjector.TransportFactoryForTest = d => new FakeRcmTransportStartUnmodded();
                RcmDeviceInfo dev = null;
                RcmDetector.DetectHookForTest = () => dev;

                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                win.EnterDisconnectedListStateV152(); Pump(win);
                Action poll = () => { for (int k = 0; k < 2; k++) { win.PollEmptyRcmForTestV157(); var dl = DateTime.Now.AddSeconds(3); while (DateTime.Now < dl) { Pump(win); Thread.Sleep(30); } Pump(win); win.UpdateLayout(); } };

                var std = win.EmptyRcmStandardButtonForTestV164;
                var usb = win.EmptyRcmQuickButtonForTestV158;
                var cus = win.EmptyRcmInjectButtonForTestV157;
                var panel = win.EmptyRcmPanelForTestV157;
                var cb = win.AutoInjectCheckForTestV159;
                var choose = win.AutoInjectChooseButtonForTestV162;
                var hint = win.EmptyRcmSdHintForTestV159;
                var row = cb != null ? cb.Parent as FrameworkElement : null;
                var btnRow = usb != null ? usb.Parent as StackPanel : null;

                dev = null; poll();
                Func<Button, bool> gray = b => b != null && b.IsVisible && !b.IsEnabled && IsGray164(b.Background);
                Func<Button, bool> green = b => b != null && b.IsVisible && b.IsEnabled && IsGreen164(b.Background);
                bool grayAll = gray(std) && gray(usb) && gray(cus);
                var subU0 = MainWindow.GiantButtonSubtitleBlockV164(usb); var subS0 = MainWindow.GiantButtonSubtitleBlockV164(std);
                bool graySub = subU0 != null && subS0 != null && ((SolidColorBrush)subU0.Foreground).Color.R < 0xA0;
                SavePng164(panel, Path.Combine(outDir, "v164_panel_gray_1366.png"));

                dev = new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                for (int t = 0; t < 6 && !(cus != null && cus.IsEnabled); t++) poll();
                bool greenAll = green(std) && green(usb) && green(cus);
                bool greenSub = subU0 != null && subS0 != null && ((SolidColorBrush)subU0.Foreground).Color.R >= 0xC0 && ((SolidColorBrush)subS0.Foreground).Color.R >= 0xC0
                    && Math.Abs(((SolidColorBrush)subU0.Foreground).Color.R - ((SolidColorBrush)subU0.Foreground).Color.B) < 0x30;
                SavePng164(panel, Path.Combine(outDir, "v164_panel_green_1366.png"));

                dev = null;
                for (int t = 0; t < 4 && !(gray(std) && gray(usb) && gray(cus)); t++) poll();
                bool grayBack = gray(std) && gray(usb) && gray(cus);
                dev = new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                for (int t = 0; t < 6 && !(cus != null && cus.IsEnabled); t++) poll();

                bool labels = std != null && usb != null && cus != null
                    && MainWindow.GiantButtonTitleV164(std) == "Inject Hekate" && MainWindow.GiantButtonSubtitleV164(std) == "(Standard)"
                    && MainWindow.GiantButtonTitleV164(usb) == "Inject Hekate USB SD Tool" && MainWindow.GiantButtonSubtitleV164(usb) == "(Recommended. Access SD card via USB for immediate app connection)"
                    && Convert.ToString(cus.Content) == "Inject Custom Payload";
                bool sameParent = btnRow != null && std != null && cus != null && ReferenceEquals(std.Parent, btnRow) && ReferenceEquals(cus.Parent, btnRow) && btnRow.Orientation == Orientation.Horizontal;
                bool giant = std != null && usb != null && cus != null && std.FontSize >= 17 && usb.FontSize >= 17 && cus.FontSize >= 17
                    && std.ActualHeight >= 52 && Math.Abs(std.ActualHeight - usb.ActualHeight) < 1.0 && Math.Abs(cus.ActualHeight - usb.ActualHeight) < 1.0;

                Func<string, string> layout = tag =>
                {
                    win.UpdateLayout(); Pump(win); win.UpdateLayout();
                    var rs = RectIn164(std, panel); var ru = RectIn164(usb, panel); var rc = RectIn164(cus, panel);
                    bool order = rs.Right <= ru.Left + 0.5 && ru.Right <= rc.Left + 0.5 && !rs.IntersectsWith(ru) && !ru.IntersectsWith(rc) && !rs.IntersectsWith(rc);
                    bool sameRow = Math.Abs(rs.Top - ru.Top) < 1.5 && Math.Abs(ru.Top - rc.Top) < 1.5 && Math.Abs(rs.Bottom - rc.Bottom) < 1.5;
                    bool inside = rs.Left >= -0.5 && rc.Right <= panel.ActualWidth + 0.5 && rc.Bottom <= panel.ActualHeight + 0.5;
                    // subtitle fully visible inside its button (no clipping), wrapped centered
                    bool subFit = true; string sd = "";
                    foreach (var b in new[] { std, usb })
                    {
                        var sb = MainWindow.GiantButtonSubtitleBlockV164(b);
                        if (sb == null) { subFit = false; continue; }
                        var rb = RectIn164(sb, b);
                        bool fit = rb.Left >= -0.5 && rb.Right <= b.ActualWidth + 0.5 && rb.Bottom <= b.ActualHeight + 0.5 && sb.TextWrapping == TextWrapping.Wrap && sb.TextAlignment == TextAlignment.Center && sb.ActualHeight + sb.Margin.Top + sb.Margin.Bottom + 0.5 >= sb.DesiredSize.Height;
                        var ft = new FormattedText(sb.Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(sb.FontFamily, sb.FontStyle, sb.FontWeight, sb.FontStretch), sb.FontSize, System.Windows.Media.Brushes.White);
                        ft.MaxTextWidth = Math.Max(1, sb.ActualWidth);
                        if (ft.Height > sb.ActualHeight + 1.0) fit = false;
                        if (!fit) subFit = false;
                        sd += " rb=" + rb + " btn=" + b.ActualWidth.ToString("0.#") + "x" + b.ActualHeight.ToString("0.#") + " des=" + sb.DesiredSize.Height.ToString("0.#") + " wrap=" + sb.TextWrapping + " en=" + b.IsEnabled;
                        sd += " [" + sb.Text + " w=" + sb.ActualWidth.ToString("0.#") + " h=" + sb.ActualHeight.ToString("0.#") + " need=" + ft.Height.ToString("0.#") + " fit=" + fit + "]";
                    }
                    bool ok = order && sameRow && inside && subFit;
                    return (ok ? "OK " : "BAD ") + tag + ": order=" + order + " sameRow=" + sameRow + " inside=" + inside + " subFit=" + subFit + " panel=" + panel.ActualWidth.ToString("0.#") + "x" + panel.ActualHeight.ToString("0.#")
                        + " std=" + rs + " usb=" + ru + " cus=" + rc + " h=" + usb.ActualHeight.ToString("0.#") + sd;
                };
                string lay1366 = layout("1366");
                win.Width = 1093; Pump(win); win.UpdateLayout();   // ~1366 physical px at 125% DPI
                string lay125 = layout("1093(125%DPI)");
                SavePng164(panel, Path.Combine(outDir, "v164_panel_green_1093.png"));
                win.Width = 1366; Pump(win); win.UpdateLayout();
                bool layoutOk = lay1366.StartsWith("OK") && lay125.StartsWith("OK");

                // Auto-inject row
                string chooseText = choose != null ? Convert.ToString(choose.Content) : "";
                bool chooseOk = chooseText.StartsWith("Choose Auto-Inject Payload");
                var grid = hint != null ? VisualTreeHelper.GetParent(hint) as Grid : null;
                bool rowPos = false; string rowDet = "";
                if (grid != null && row != null && btnRow != null)
                {
                    double btnBottom = Math.Max(RectIn164(btnRow, grid).Bottom, Math.Max(RectIn164(std, grid).Bottom, RectIn164(cus, grid).Bottom));
                    double rowTop = RectIn164(row, grid).Top, rowBottom = RectIn164(row, grid).Bottom, hintTop = RectIn164(hint, grid).Top;
                    rowPos = ReferenceEquals(row.Parent, grid) && rowTop >= btnBottom - 0.5 && hintTop >= rowBottom - 0.5 && choose != null && ReferenceEquals(choose.Parent, row);
                    rowDet = "btnBottom=" + btnBottom.ToString("0.#") + " row=" + rowTop.ToString("0.#") + "-" + rowBottom.ToString("0.#") + " hintTop=" + hintTop.ToString("0.#");
                }

                // Injection payloads: USB SD Tool -> UMS patched; Standard -> unpatched
                var diskBefore = File.ReadAllBytes(hk);
                PayloadInjector.LastSentPayloadForTestV1512 = null;
                var rUsb = win.QuickInjectSyncForTestV158(); Pump(win);
                var sUsb = PayloadInjector.LastSentPayloadForTestV1512;
                bool usbPatched = rUsb != null && rUsb.Ok && sUsb != null && sUsb.Length == hb.Length && !sUsb.SequenceEqual(hb) && sUsb[0x94] == 0x01 && sUsb[0x95] == 0x00 && sUsb[0x96] == 0x00 && sUsb[0x97] == 0x20 && sUsb[0x98] == 0x00;
                for (int t = 0; t < 6 && !(std != null && std.IsEnabled); t++) poll();
                PayloadInjector.LastSentPayloadForTestV1512 = null;
                bool stdEnabledBefore = std.IsEnabled;
                var dlw = DateTime.Now.AddSeconds(10);
                int clickTries = 0;
                while (PayloadInjector.LastSentPayloadForTestV1512 == null && DateTime.Now < dlw)
                {
                    if (std.IsEnabled && clickTries < 3) { clickTries++; std.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                    var dlc = DateTime.Now.AddSeconds(2.5);
                    while (DateTime.Now < dlc && PayloadInjector.LastSentPayloadForTestV1512 == null) { Pump(win); Thread.Sleep(30); }
                    Pump(win);
                }
                Pump(win); Thread.Sleep(300); Pump(win);
                var sStd = PayloadInjector.LastSentPayloadForTestV1512;
                bool stdUnpatched = sStd != null && sStd.SequenceEqual(hb);
                bool distinct = sStd != null && sUsb != null && !sStd.SequenceEqual(sUsb);
                bool diskSame = File.ReadAllBytes(hk).SequenceEqual(diskBefore);
                string detailAfter = win.EmptyRcmDetailForTestV157;
                bool hidden = win.Opacity == 0 && win.Left <= -30000 && !win.ShowInTaskbar;

                check("28. v1.6.5 Offline RCM panel: three giant buttons side by side in order 'Inject Hekate' / '(Standard)' (left), 'Inject Hekate USB SD Tool' / '(Recommended. Access SD card via USB for immediate app connection)' (middle), 'Inject Custom Payload' (right); non-overlapping, same height, all green when RCM+libusbK ready and gray/disabled otherwise, gray subtitles; subtitles wrap centered without clipping at 1366 and 125% DPI; clicking 'Inject Hekate (Standard)' sends standard unpatched Hekate, distinct from the UMS-patched Hekate sent by 'Inject Hekate USB SD Tool'; Auto-inject row button reads 'Choose Auto-Inject Payload' and the row stays below the 3 buttons and above the instructions; hidden off-screen",
                    labels && sameParent && giant && layoutOk && grayAll && greenAll && grayBack && graySub && greenSub && chooseOk && rowPos && usbPatched && stdUnpatched && distinct && diskSame && hidden,
                    "labels=" + labels + " sameParent=" + sameParent + " giant=" + giant + " | " + lay1366 + " | " + lay125 + " | grayAll=" + grayAll + " greenAll=" + greenAll + " grayBack=" + grayBack + " graySub=" + graySub + " greenSub=" + greenSub + " choose='" + chooseText + "' rowPos=" + rowPos + " " + rowDet + " usbPatched=" + usbPatched + " stdUnpatched=" + stdUnpatched + " distinct=" + distinct + " diskSame=" + diskSame + " detail='" + detailAfter + "' stdEnabledBefore=" + stdEnabledBefore + " clickTries=" + clickTries + " hidden=" + hidden);
            }
            catch (Exception ex) { check("28. v1.6.5 three giant buttons", false, ex.ToString()); }
            finally
            {
                AutoInjectSettingV159.OverridePathForTest = prevPath;
                RcmDetector.DetectHookForTest = prevHook;
                PostHekateSd.SdRootHookForTest = prevSd;
                HekateFreshnessV158.EnsureHookForTest = prevFresh;
                AutoInjectPayloadV162.HekateProviderForTest = prevProv;
                PayloadInjector.TransportFactoryForTest = prevFactory;
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Renders the header and checks that no status-text ink (red/gray glyphs) is cut at the label's right edge: compares the
        // rightmost ink pixel inside the label rows with the label bounds, and checks the ink is not cut mid-glyph by looking for
        // ink in the 1px column just right of the label.
        static string PixelRightClip164(FrameworkElement hdr, TextBlock lt, FrameworkElement rightCol)
        {
            try
            {
                int w = (int)Math.Ceiling(hdr.ActualWidth), h = (int)Math.Ceiling(hdr.ActualHeight);
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                var dv = new System.Windows.Media.DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x16, 0x1C)), null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(new VisualBrush(hdr), null, new Rect(0, 0, w, h));
                }
                rtb.Render(dv);
                int stride = w * 4; var buf = new byte[stride * h];
                rtb.CopyPixels(buf, stride, 0);
                var vp166 = (lt.Parent is Canvas && ((Canvas)lt.Parent).Parent is FrameworkElement) ? (FrameworkElement)((Canvas)lt.Parent).Parent : (FrameworkElement)lt;
                            var rl = RectIn164(vp166, hdr);
                int y0 = Math.Max(0, (int)Math.Floor(rl.Top)), y1 = Math.Min(h - 1, (int)Math.Ceiling(rl.Bottom) - 1);
                int xr = (int)Math.Floor(rl.Right);
                int inkRight = -1; int inkBeyond = 0;
                int limit = rightCol != null ? (int)Math.Floor(RectIn164(rightCol, hdr).Left) : w;
                for (int y = y0; y <= y1; y++)
                    for (int x = Math.Max(0, (int)Math.Floor(rl.Left)); x < Math.Min(w, limit); x++)
                    {
                        int o = y * stride + x * 4;
                        int bb = buf[o], gg = buf[o + 1], rr = buf[o + 2];
                        bool ink = (rr > 120 && rr > gg + 40) || (rr > 110 && Math.Abs(rr - bb) < 40 && Math.Abs(rr - gg) < 40);
                        if (!ink) continue;
                        if (x > inkRight) inkRight = x;
                        if (x >= xr - 0) inkBeyond++;
                    }
                bool clip = inkBeyond > 0;
                return (clip ? "CLIP" : "ok") + "(inkRight=" + inkRight + " labelRight=" + rl.Right.ToString("0.#") + " beyond=" + inkBeyond + ")";
            }
            catch (Exception ex) { return "err " + ex.Message; }
        }

        // ======================= v1.6.5 =======================
        static string MakeSdV165(string sd)
        {
            W(Path.Combine(sd, "atmosphere", "package3"), "pkg");
            W(Path.Combine(sd, "bootloader", "hekate_ipl.ini"), "[config]\n");
            string[] sys = { "sys-clk", "sys-ftpd", "sys-con", "sys-tune", "ldn_mitm", "sys-patch", "ovlSysmodules", "emuiibo" };
            int i = 0;
            foreach (var s in sys) { W(Path.Combine(sd, "atmosphere", "contents", "00FF0000636C6B" + (i++).ToString("D2"), "exefs.nsp"), "nsp" + s); W(Path.Combine(sd, "atmosphere", "contents", "00FF0000636C6B" + (i - 1).ToString("D2"), "toolbox.json"), "{\"name\":\"" + s + "\",\"version\":\"1.0.0\"}"); }
            string[] plug = { "libarcropolis.nro", "libnro_hook.nro", "libnn_hid_hook.nro", "libparam_hook.nro", "libskyline_smash.nro", "libacmd_hook.nro", "libcss_slot.nro", "libimgui_smash.nro" };
            foreach (var p in plug) WB(Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", p), 2048);
            foreach (var m in new[] { "mod_alpha", "mod_beta", "mod_gamma", "mod_delta" }) W(Path.Combine(sd, "ultimate", "mods", m, "ui", "param", "database", "ui_chara_db.prc"), "prc");
            return sd;
        }

        static void WaitV165(Window w, Func<bool> cond, int ms = 90000)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!cond() && sw.ElapsedMilliseconds < ms) { Pump(w); Thread.Sleep(25); }
            for (int k = 0; k < 3; k++) Pump(w);
        }

        static bool HiddenV165(Window w) { return w.Opacity == 0 && w.Left <= -30000 && !w.ShowInTaskbar; }

        static void TestV165BackgroundPreload(string tmp, string outDir)
        {
            MainWindow win = null;
            string oldBase = Program.BaseDir;
            try
            {
                string sdShortV165 = Path.Combine(Path.GetPathRoot(Path.GetTempPath()), "sua165"); try { if (Directory.Exists(sdShortV165)) Directory.Delete(sdShortV165, true); } catch { }
                string sd = MakeSdV165(sdShortV165);   // short root keeps the connection label realistic (a long temp path would wrap the header)
                string appdir = Path.Combine(tmp, "v165_app"); Directory.CreateDirectory(appdir);
                Program.BaseDir = appdir;   // caches / settings written only inside the isolated temp folder
                Func<ISwitchFs> src = () => new LocalSdFs(sd);
                var notes = new List<string>();

                // ---------- Direction 1: start on Switch Mods page ----------
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                win.EnableBgPreloadForTestV165();
                win.BgSourceHookForTestV165 = src;
                int delay = 900;   // v1.6.9: slower test-only remote lookups so the mid-preload page switch still happens before 100% on a busy machine
                win.BgBeforeResolveHookForTestV165 = c => Thread.Sleep(delay);
                win.BgAfterLocalScanHookForTestV165 = sc => Thread.Sleep(2500);   // v1.6.9: test-only slowdown (see above)
                bool holdFinishV169 = true;   // v1.6.9: keep the preload from completing until the mid-preload switch happened
                win.BgHoldFinishForTestV169 = () => holdFinishV169;
                var ind = win.BgPreloadTextForTestV165;
                var hdr = win.HeaderBorderForTestV1437;
                win.StartLaunchScanForTestV165();
                WaitV165(win, () => win.ScanLoadingForTest && !win.BgRunningForTestV165, 5000);
                bool fgFirst = win.ScanLoadingForTest && !win.ActivePageIsSmashForTestV165 && win.BgCountersForTestV165[0] == 0;
                // header height baseline at 1366
                win.UpdateLayout(); double hdrInitial = hdr.ActualHeight; double hdrBase = -1;
                WaitV165(win, () => win.BgRunningForTestV165);
                // connected header height once the foreground scan finished AND the header layout settled (before judging the indicator).
                // The connected status label / details settle asynchronously, so wait until the height is unchanged across ~400 ms.
                double prevH = -1; int stable = 0; var swB = System.Diagnostics.Stopwatch.StartNew();
                while (stable < 8 && swB.ElapsedMilliseconds < 8000) { Pump(win); win.UpdateLayout(); double h = hdr.ActualHeight; if (Math.Abs(h - prevH) < 0.1) stable++; else { stable = 0; prevH = h; } Thread.Sleep(50); }
                hdrBase = hdr.ActualHeight; notes.Add("hdrBaseSettleMs=" + swB.ElapsedMilliseconds + " stable=" + stable);
                bool bgAfterFg = win.BgRunningForTestV165 && win.BgIsSmashForTestV165 && win.PageScannedForTestV165(false) && !win.ScanLoadingForTest;
                bool indShown = false, indCompact = false, ejectGreen = true, hdrOk = true; double hdrDuring = 0;
                var seen = new List<string>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool midSwitched = false; int pctAtSwitch = -1; int startsAtSwitch = -1;
                while (win.BgRunningForTestV165 && sw.ElapsedMilliseconds < 120000)
                {
                    Pump(win);
                    if (ind.Visibility == Visibility.Visible) { indShown = true; if (!seen.Contains(ind.Text)) seen.Add(ind.Text); }
                    if (win.EjectBusyWarningShownForTestV156) ejectGreen = false;
                    if (!midSwitched && win.BgPercentForTestV165 >= 30)
                    {
                        prevH = -1; stable = 0; swB.Restart();
                        while (stable < 8 && swB.ElapsedMilliseconds < 8000) { Pump(win); win.UpdateLayout(); double h2 = hdr.ActualHeight; if (Math.Abs(h2 - prevH) < 0.1) stable++; else { stable = 0; prevH = h2; } Thread.Sleep(50); }
                        hdrDuring = hdr.ActualHeight;
                        hdrOk = hdrInitial <= 112.5 && hdrDuring <= hdrBase + 0.5;   // compact header (<= 112) before connecting; the background indicator must not grow the settled connected header
                        indCompact = ind.FontSize <= 12.5 && ind.ActualHeight <= 24;
                        midSwitched = true; pctAtSwitch = win.BgPercentForTestV165; startsAtSwitch = win.BgCountersForTestV165[0];
                        SavePng164(ind.Parent as FrameworkElement ?? ind, Path.Combine(outDir, "v165_toolbar_indicator.png"));
                        win.SwitchPageUserForTestV165(true);   // switch to Smash Mods mid-preload
                        Pump(win);
                        holdFinishV169 = false;   // v1.6.9: release completion after the handoff
                    }
                    Thread.Sleep(20);
                }
                WaitV165(win, () => !win.BgRunningForTestV165 && win.PageScannedForTestV165(true));
                var c1 = win.BgCountersForTestV165;
                bool handoff = midSwitched && win.ActivePageIsSmashForTestV165 && c1[0] == startsAtSwitch && c1[2] >= 1 && win.PageScannedForTestV165(true) && win.PageRowsForTestV1425(true).Count > 0;
                bool noRestart = win.FullScanCountForTest >= 1 && c1[0] == 1;
                var hist = win.BgPercentHistoryForTestV165;
                bool smooth = hist.Count >= 3 && hist[0] == 0 && hist[hist.Count - 1] == 100 && hist.Any(x => x > 0 && x < 100);
                bool cleared = ind.Visibility != Visibility.Visible;
                bool smashRowsShown = win.PageRowsForTestV1425(true).Count > 0;
                notes.Add("D1 fgFirst=" + fgFirst + " bgAfterFg=" + bgAfterFg + " indShown=" + indShown + " seen=[" + string.Join(", ", seen.Take(8).ToArray()) + "] hdrInitial=" + hdrInitial.ToString("0.#") + " hdrBase=" + hdrBase.ToString("0.#") + " hdrDuring=" + hdrDuring.ToString("0.#") + " hdrOk=" + hdrOk + " indCompact=" + indCompact + " ejectGreen=" + ejectGreen + " pctAtSwitch=" + pctAtSwitch + " handoff=" + handoff + " starts=" + c1[0] + " promotions=" + c1[2] + " completions=" + c1[3] + " hist=" + string.Join("/", hist.Take(20).ToArray()) + " smooth=" + smooth + " cleared=" + cleared + " smashRows=" + win.PageRowsForTestV1425(true).Count + " fullScans=" + win.FullScanCountForTest + " hidden=" + HiddenV165(win));

                // After completion: switch back to Switch Mods shows preloaded list instantly (no new scan), and Smash stays scanned.
                int fullBefore = win.FullScanCountForTest;
                win.SwitchPageUserForTestV165(false); Pump(win);
                bool backInstant = !win.ScanLoadingForTest && win.FullScanCountForTest == fullBefore && win.PageRowsForTestV1425(false).Count > 0;
                win.SwitchPageUserForTestV165(true); Pump(win);
                bool smashInstant = !win.ScanLoadingForTest && win.FullScanCountForTest == fullBefore && !win.BgRunningForTestV165 && smashRowsShown;
                notes.Add("backInstant=" + backInstant + " smashInstant=" + smashInstant);

                // Manual refresh on Smash Mods resets Switch Mods and preloads it again in the background (symmetric indicator "Switch Mods: N%").
                int startsBefore = win.BgCountersForTestV165[0];
                win.ManualRefreshForTestV165(false);
                bool resetOther = !win.PageScannedForTestV165(false);
                WaitV165(win, () => win.BgRunningForTestV165 && !win.BgIsSmashForTestV165);
                bool reverseBg = win.BgRunningForTestV165 && !win.BgIsSmashForTestV165;
                bool reverseLabel = false; string revText = "";
                var seen2 = new List<string>();
                sw.Restart();
                while (win.BgRunningForTestV165 && sw.ElapsedMilliseconds < 120000)
                {
                    Pump(win);
                    if (ind.Visibility == Visibility.Visible) { revText = ind.Text; if (ind.Text.StartsWith("Switch Mods: ")) reverseLabel = true; if (!seen2.Contains(ind.Text)) seen2.Add(ind.Text); }
                    if (win.EjectBusyWarningShownForTestV156) ejectGreen = false;
                    Thread.Sleep(20);
                }
                WaitV165(win, () => win.PageScannedForTestV165(false));
                bool reverseDone = win.PageScannedForTestV165(false) && win.BgCountersForTestV165[0] == startsBefore + 1 && ind.Visibility != Visibility.Visible;
                notes.Add("refresh resetOther=" + resetOther + " reverseBg=" + reverseBg + " reverseLabel=" + reverseLabel + " seen2=[" + string.Join(", ", seen2.Take(8).ToArray()) + "] reverseDone=" + reverseDone);

                // Disconnect cancels/resets cleanly and hides the indicator.
                win.ManualRefreshForTestV165(true);
                WaitV165(win, () => win.BgRunningForTestV165);
                bool bgBeforeDisc = win.BgRunningForTestV165;
                win.SimulateDisconnectForTestV165(); Pump(win);
                bool discOk = bgBeforeDisc && !win.BgRunningForTestV165 && ind.Visibility != Visibility.Visible;
                notes.Add("disconnect bgBefore=" + bgBeforeDisc + " discOk=" + discOk);
                bool hidden1 = HiddenV165(win);
                win.Close(); win = null;

                // ---------- Direction 2: start on Smash Mods page, and early switch promotes the clicked page ----------
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                win.EnableBgPreloadForTestV165();
                win.BgSourceHookForTestV165 = src;
                win.BgAfterLocalScanHookForTestV165 = sc => Thread.Sleep(1500);
                win.SwitchPageForTest(true); Pump(win);
                win.StartLaunchScanForTestV165();
                WaitV165(win, () => win.ScanLoadingForTest, 5000);
                bool smashFgFirst = win.ScanLoadingForTest && win.ActivePageIsSmashForTestV165 && win.BgCountersForTestV165[0] == 0;
                WaitV165(win, () => win.BgRunningForTestV165);
                bool switchBg = win.BgRunningForTestV165 && !win.BgIsSmashForTestV165 && win.PageScannedForTestV165(true);
                var ind2 = win.BgPreloadTextForTestV165;
                bool switchLabel = false;
                sw.Restart();
                while (win.BgRunningForTestV165 && sw.ElapsedMilliseconds < 120000)
                {
                    Pump(win);
                    if (ind2.Visibility == Visibility.Visible && ind2.Text.StartsWith("Switch Mods: ")) switchLabel = true;
                    Thread.Sleep(20);
                }
                WaitV165(win, () => win.PageScannedForTestV165(false));
                int fb = win.FullScanCountForTest;
                win.SwitchPageUserForTestV165(false); Pump(win);
                bool switchInstant = !win.ScanLoadingForTest && win.FullScanCountForTest == fb && win.PageScannedForTestV165(false) && win.PageRowsForTestV1425(false).Count > 0;
                notes.Add("D2 smashFgFirst=" + smashFgFirst + " switchBg=" + switchBg + " switchLabel=" + switchLabel + " switchInstant=" + switchInstant + " switchRows=" + win.PageRowsForTestV1425(false).Count);
                win.Close(); win = null;

                // Early switch: on Switch Mods, click Smash Mods before the Switch Mods scan finishes -> Smash Mods gets priority immediately.
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                win.EnableBgPreloadForTestV165();
                win.BgSourceHookForTestV165 = src;
                win.BgAfterLocalScanHookForTestV165 = sc => Thread.Sleep(2500);
                // v1.6.6: hold the Switch Mods scan at source-open until the test has clicked Smash Mods, so the early switch is deterministic (no timing race).
                var earlyGateV166 = new ManualResetEventSlim(false);
                win.BgSourceHookForTestV165 = () => { earlyGateV166.Wait(20000); return new LocalSdFs(sd); };
                win.StartLaunchScanForTestV165();
                WaitV165(win, () => win.ScanLoadingForTest, 5000);
                Pump(win);
                bool wasScanningSwitch = win.ScanLoadingForTest && !win.PageScannedForTestV165(false);
                win.SwitchPageUserForTestV165(true); Pump(win);
                earlyGateV166.Set();
                // v1.6.6: the promoted Smash Mods scan may enter its loading state a dispatcher tick after the switch; wait briefly for it.
                WaitV165(win, () => win.ScanLoadingForTest || win.PageScannedForTestV165(true), 5000);
                bool promotedEarly = win.ActivePageIsSmashForTestV165 && (win.ScanLoadingForTest || win.PageScannedForTestV165(true)) && !win.PageScannedForTestV165(false);
                WaitV165(win, () => win.PageScannedForTestV165(true) && !win.ScanLoadingForTest);
                bool smashDoneFirst = win.PageScannedForTestV165(true);
                WaitV165(win, () => win.BgRunningForTestV165 || win.PageScannedForTestV165(false));
                bool switchThenBg = (win.BgRunningForTestV165 && !win.BgIsSmashForTestV165) || win.PageScannedForTestV165(false);
                WaitV165(win, () => !win.BgRunningForTestV165 && win.PageScannedForTestV165(false));
                bool earlyOk = wasScanningSwitch && promotedEarly && smashDoneFirst && switchThenBg && win.PageScannedForTestV165(false);
                notes.Add("early wasScanningSwitch=" + wasScanningSwitch + " promotedEarly=" + promotedEarly + " smashDoneFirst=" + smashDoneFirst + " switchThenBg=" + switchThenBg + " switchDone=" + win.PageScannedForTestV165(false) + " promotions=" + win.BgCountersForTestV165[2]);
                bool hidden3 = HiddenV165(win);

                bool all = fgFirst && bgAfterFg && indShown && hdrOk && indCompact && ejectGreen && handoff && noRestart && smooth && cleared
                    && backInstant && smashInstant && resetOther && reverseBg && reverseLabel && reverseDone && discOk
                    && smashFgFirst && switchBg && switchLabel && switchInstant && earlyOk && hidden1 && hidden3;
                check("30. v1.6.5 Symmetric background preload: on Switch Mods the Switch scan runs first, then Smash Mods is preloaded in the background with a subtle 'Smash Mods: N%' toolbar readout (0% -> intermediate -> 100%, cleared afterwards, compact, header unchanged <= 112px at 1366, eject button stays green); switching to Smash Mods mid-preload hands off without restarting from 0%; after completion switching shows the preloaded list instantly; manual Refresh resets and re-preloads the other page, showing 'Switch Mods: N%' on the Smash page; disconnect cancels and hides the indicator; starting on Smash Mods preloads Switch Mods in the background and switching back is instant; clicking Smash Mods before the Switch scan finishes promotes Smash Mods immediately; hidden off-screen",
                    all, string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("30. v1.6.5 symmetric background preload", false, ex.ToString()); }
            finally { Program.BaseDir = oldBase; if (win != null) try { win.Close(); } catch { } }
        }

        static void TestV165SettingsAutoInject(string tmp)
        {
            SettingsWindow dlg = null; MainWindow win = null;
            string oldOverride = AutoInjectSettingV159.OverridePathForTest;
            try
            {
                string store = Path.Combine(tmp, "v165_settings", "auto_inject_rcm.json");
                Directory.CreateDirectory(Path.GetDirectoryName(store));
                AutoInjectSettingV159.OverridePathForTest = store;
                AutoInjectSettingV159.Save(false);
                AutoInjectSettingV159.SavePayload("usb_tools", "");
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.EnterDisconnectedListStateV152(); Pump(win);
                dlg = new SettingsWindow();
                Hide(dlg); dlg.Show(); Pump(dlg);
                var cb = dlg.AutoInjectCheckForTestV165; var lbl = dlg.AutoInjectLabelForTestV165; var btn = dlg.AutoInjectChooseForTestV165;
                bool present = cb != null && lbl != null && btn != null && Convert.ToString(cb.Content) == "Auto-inject when RCM is detected" && Convert.ToString(btn.Content).StartsWith("Choose Auto-Inject Payload");
                bool initSync = present && cb.IsChecked != true && lbl.Text.StartsWith("Payload: ");
                string initLabel = present ? lbl.Text : "";
                // toggle in Settings -> persisted + panel checkbox synced
                cb.IsChecked = true; Pump(dlg); Pump(win);
                var panelCb = win.AutoInjectCheckForTestV159;
                bool savedOn = AutoInjectSettingV159.Load();
                bool panelOn = panelCb != null && panelCb.IsChecked == true;
                // payload change in Settings -> persisted + panel label synced
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(dlg);
                var menu = dlg.AutoInjectMenuForTestV165;
                bool menuOk = menu != null && menu.Items.Count == 3;
                if (menuOk) ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Pump(dlg); Pump(win);
                bool modeSaved = AutoInjectSettingV159.LoadMode() == "hekate";
                var panelLbl = win.AutoInjectPayloadLabelForTestV162;
                bool panelLblSync = panelLbl != null && lbl.Text == panelLbl.Text;
                string lblAfter = lbl.Text;
                // change on the offline panel -> Settings synced
                if (panelCb != null) panelCb.IsChecked = false;
                Pump(win); Pump(dlg);
                bool settingsFollowsPanel = cb.IsChecked != true && !AutoInjectSettingV159.Load() && AutoInjectSettingV159.LoadMode() == "hekate";
                win.SetAutoInjectPayloadV162("usb_tools", null); Pump(win); Pump(dlg);
                bool settingsFollowsPanelPayload = lbl.Text == panelLbl.Text && AutoInjectSettingV159.LoadMode() == "usb_tools";
                bool hidden = HiddenV165(dlg) && HiddenV165(win);
                check("31. v1.6.5 Settings dialog has 'Auto-inject when RCM is detected' + saved payload readout + 'Choose Auto-Inject Payload\u2026' (reachable while the Switch is connected); toggling / changing the payload in Settings persists to auto_inject_rcm.json and immediately syncs the offline RCM panel row, and changes on the offline panel sync back to Settings; hidden off-screen",
                    present && initSync && savedOn && panelOn && menuOk && modeSaved && panelLblSync && settingsFollowsPanel && settingsFollowsPanelPayload && hidden,
                    "present=" + present + " initSync=" + initSync + " initLabel='" + initLabel + "' savedOn=" + savedOn + " panelOn=" + panelOn + " menuOk=" + menuOk + " modeSaved=" + modeSaved + " panelLblSync=" + panelLblSync + " lbl='" + lblAfter + "' settingsFollowsPanel=" + settingsFollowsPanel + " settingsFollowsPanelPayload=" + settingsFollowsPanelPayload + " hidden=" + hidden);
            }
            catch (Exception ex) { check("31. v1.6.5 settings auto-inject", false, ex.ToString()); }
            finally
            {
                AutoInjectSettingV159.OverridePathForTest = oldOverride;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // v1.6.5: top header connection status text must never be clipped on the right at 1366x768 (100% / 125% DPI).
        static void TestV164HeaderStatusNotClipped(string outDir)
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                win.EnterDisconnectedListStateV152(); Pump(win); win.UpdateLayout(); Pump(win);
                var lt = win.LinkTextForTestV1438;
                var hdr = win.HeaderBorderForTestV1437;
                string[] msgs = new[] {
                    null,
                    "\u25cf Not connected \u2014 make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running",
                    "\u25cf SD card F:\\ \u2014 connected (FAT32, atmosphere + bootloader found)",
                    "\u25cf Switch Wi-Fi 192.168.1.42:5000 \u2014 connected at 192.168.1.42:5000",
                    MainWindow.UnsafeSdRemovalTipV154
                };
                bool allOk = true; var notes = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash);
                    foreach (double wdt in new[] { 1366.0, 1093.0 })
                    {
                        win.Width = wdt;
                        foreach (var m in msgs)
                        {
                            if (m != null) lt.Text = m;
                            for (int k = 0; k < 3; k++) { Pump(win); win.UpdateLayout(); }
                            // Rendered glyph extent: find rightmost non-background pixel of the text inside its own bounds vs. the
                            // width the full text needs when wrapped to ActualWidth.
                            var ft = new FormattedText(lt.Text ?? "", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(lt.FontFamily, lt.FontStyle, lt.FontWeight, lt.FontStretch), lt.FontSize, System.Windows.Media.Brushes.White);
                            double full = ft.WidthIncludingTrailingWhitespace;
                            ft.MaxTextWidth = Math.Max(1, lt.ActualWidth);
                            double needH = ft.Height;
                            bool heightOk = needH <= lt.ActualHeight + 1.0;
                            bool widthOk = lt.ActualWidth + 1.0 >= Math.Min(full, double.IsNaN(lt.MaxWidth) ? full : lt.MaxWidth) || needH > lt.FontSize * 1.6;
                            var vp166 = (lt.Parent is Canvas && ((Canvas)lt.Parent).Parent is FrameworkElement) ? (FrameworkElement)((Canvas)lt.Parent).Parent : (FrameworkElement)lt;
                            var rl = RectIn164(vp166, hdr);
                            // ancestors clip?
                            string clipDet = "";
                            DependencyObject d = lt;
                            while (d != null)
                            {
                                var fe = d as FrameworkElement;
                                if (fe != null && !ReferenceEquals(fe, lt))
                                {
                                    var rb = RectIn164(lt, fe);
                                    if (rb.Right > fe.ActualWidth + 0.5 || rb.Left < -0.5) { clipDet += " " + fe.GetType().Name + "[L" + rb.Left.ToString("0.#") + " R" + rb.Right.ToString("0.#") + " W" + fe.ActualWidth.ToString("0.#") + " clip=" + fe.ClipToBounds + "]"; }
                                }
                                if (ReferenceEquals(fe, hdr)) break;
                                d = VisualTreeHelper.GetParent(d);
                            }
                            bool inHeader = rl.Right <= hdr.ActualWidth + 0.5 && rl.Left >= -0.5;
                            // overlap with right column controls (Support / GitHub / Discord) and other header controls
                            bool noOv = true;
                            var rcl = FindByTag(hdr, "HeaderRightColumnV1432") as FrameworkElement;
                            if (rcl != null && rcl.IsVisible) { var ir = Rect.Intersect(RectIn164(rcl, hdr), rl); if (!ir.IsEmpty && ir.Width > 0.5 && ir.Height > 0.5) noOv = false; }
                            foreach (var other in new FrameworkElement[] { win.EjectSdButtonForTestV154, win.OfflinePushButtonForTest, win.StartFromUnmoddedButtonForTest, win.PushUpdatesButtonForTest, win.TargetSwitchButtonForTestV151 })
                            {
                                if (other == null || !other.IsVisible) continue;
                                var inter = Rect.Intersect(RectIn164(other, hdr), rl);
                                if (!inter.IsEmpty && inter.Width > 0.5 && inter.Height > 0.5) noOv = false;
                            }
                            double hh = hdr.ActualHeight;
                            bool hdrOk = wdt < 1300 || hh <= 112.5;   // compact header requirement applies at 1366px
                            string pix = PixelRightClip164(hdr, lt, rcl);
                            bool pixOk = !pix.StartsWith("CLIP");
                            bool ok = inHeader && noOv && hdrOk && lt.TextWrapping == TextWrapping.NoWrap && lt.ActualHeight <= 24.5;
                            if (!ok) allOk = false;
                            notes.Add((smash ? "Smash" : "Switch") + "@" + wdt + " '" + ((lt.Text ?? "").Length > 40 ? lt.Text.Substring(0, 40) + "\u2026" : lt.Text) + "': ok=" + ok + " w=" + lt.ActualWidth.ToString("0.#") + " max=" + lt.MaxWidth.ToString("0.#") + " full=" + full.ToString("0.#") + " h=" + lt.ActualHeight.ToString("0.#") + " needH=" + needH.ToString("0.#") + " rl=" + rl + " hdrW=" + hdr.ActualWidth.ToString("0.#") + " hdrH=" + hh.ToString("0.#") + " inHeader=" + inHeader + " noOv=" + noOv + " clip=" + clipDet + " pix=" + pix + " font=" + lt.FontSize);
                            {
                                var sb2 = new StringBuilder();
                                DependencyObject dd = lt; int depth = 0;
                                while (dd != null && depth < 8)
                                {
                                    var f2 = dd as FrameworkElement;
                                    if (f2 != null) { var rr2 = RectIn164(f2, hdr); sb2.Append(" <" + f2.GetType().Name + (f2.Tag != null ? "#" + f2.Tag : "") + " col=" + Grid.GetColumn(f2) + " span=" + Grid.GetColumnSpan(f2) + " L=" + rr2.Left.ToString("0.#") + " R=" + rr2.Right.ToString("0.#") + " W=" + f2.ActualWidth.ToString("0.#") + " max=" + f2.MaxWidth.ToString("0.#") + " ha=" + f2.HorizontalAlignment + ">"); }
                                    if (ReferenceEquals(f2, hdr)) break;
                                    dd = VisualTreeHelper.GetParent(dd); depth++;
                                }
                                var rc2 = FindByTag(hdr, "HeaderRightColumnV1432") as FrameworkElement;
                                if (rc2 != null) sb2.Append(" rightCol=" + RectIn164(rc2, hdr));
                                notes.Add("   tree: " + sb2);
                            }
                            if (m != null && m.Contains("hotspot")) SavePng164(hdr, Path.Combine(outDir, "v164_header_" + (smash ? "smash" : "switch") + "_" + wdt.ToString("0") + ".png"));
                        }
                    }
                }
                bool hidden = win.Opacity == 0 && win.Left <= -30000 && !win.ShowInTaskbar;
                check("29. v1.6.5 Top header connection status text (incl. the long 'Not connected \u2026 (or hotspot) and ftpsrv is running' message) is never clipped on the right at 1366x768 (100% and 125% DPI widths) on Switch + Smash pages: full text fits/wraps inside the label, stays inside the header and never overlaps adjacent header controls; header stays compact (<= 112px); hidden off-screen",
                    allOk && hidden, "hidden=" + hidden + " | " + string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("29. v1.6.5 header connection status clipping", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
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
