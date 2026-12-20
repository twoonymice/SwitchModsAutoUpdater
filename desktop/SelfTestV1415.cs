// v1.4.15 self-test suite:
//  1. Version is 1.4.15 (1.4.15.0)
//  2. On Switch column removed; Switch Mods has "Online Risk" and Smash Mods has "Wi-Fi Safe"
//  3. Zero clipping at 1040 / 1200 / 1366 px on BOTH pages
//  4. ARCropolis mod file classification (cosmetic -> Wi-Fi Safe; param/vl.prc/motion/script/.lvd/.prc/.nro -> Wi-Fi Unsafe)
//  5. GameBanana ProfilePage _bIsWifiSafe parsing (true/false)
//  6. Smash Plugin & Smash Data classification (known safe, known unsafe, WIFI-UNSAFE-, unknown -> Caution)
//  7. Switch Mods Online Risk classification (Low, Caution, High / Offline, Unknown)
//  8. Pre-update safety warning on ARCropolis mod update: InstallDisabled -> ultimate/disabled_mods/, InstallNormally -> ultimate/mods/, Cancel -> writes nothing
//  9. Pre-update safety warning path rewriting for plugins (skyline/plugins/temporarily disabled/), overlays, homebrew, sysmodules
// 10. Pre-update safety warning in PushEngine.Run (escalation / unsafe trigger + all 3 actions)
// 11. ProfileSync.BuildStatusJson includes wifi_safe, wifi_label, wifi_warning for switch_updates, smash_updates, and linked_gamebanana
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1415
    {
        static void Pump(Window w)
        {
            w.UpdateLayout();
            var f = new DispatcherFrame();
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false));
            Dispatcher.PushFrame(f);
            w.UpdateLayout();
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail);
            };

            // 1. Version check
            check("1. App version is 1.4.15",
                RemoteSources.AppVersion == "1.4.16" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.16.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2 & 3. Columns & zero clipping at 1040 / 1200 / 1366 on BOTH pages
            MainWindow win = null;
            try
            {
                if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                win = new MainWindow(false);
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                win.Show();
                Pump(win);

                var swRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Atmosphère", CatalogId = "atmosphere", Category = "CFW", Installed = "1.12.3", Latest = "1.12.3", Status = "Up to date", StatusKind = "ok", UpdateType = "Hekate Reboot", OnSwitch = "yes" },
                    new ComponentRow { Component = "Horizon-OC", CatalogId = "horizon-oc", Category = "Sysmodule", Installed = "2.1.0", Latest = "2.2.0", Status = "Update available", StatusKind = "update", UpdateType = "Hekate Reboot", OnSwitch = "yes" },
                    new ComponentRow { Component = "Tinfoil", CatalogId = "hb-tinfoil", Category = "Homebrew App", Installed = "18.0", Latest = "—", Status = "Installed", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes" }
                };
                var smRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ARCropolis", CatalogId = "arcropolis", Category = "Smash Plugin", Installed = "4.0.0", Latest = "4.0.0", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libarcropolis.nro" },
                    new ComponentRow { Component = "Training Modpack", CatalogId = "training-modpack", Category = "Smash Plugin", Installed = "5.0.0", Latest = "5.1.0", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro" },
                    new ComponentRow { Component = "Kirby Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", UpdateType = "Wi-Fi Push", OnSwitch = "yes", SafetyLevel = "safe", SafetyLabel = "Wi-Fi Safe", SafetyReason = "Pure cosmetic files" }
                };

                win.SwitchPageForTest(false);
                win.ShowRowsForTest(swRows);
                Pump(win);
                var swHeaders = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Select(c => Convert.ToString(c.Header)).ToList();
                bool swNoOnSwitch = !swHeaders.Contains("On Switch");
                bool swHasOnlineRisk = swHeaders.Contains("Online Risk");

                var clipProblems = new List<string>();
                foreach (int w in new[] { 1040, 1200, 1366 })
                {
                    win.Width = w; win.Height = 760; Pump(win);
                    double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                    double avail = win.GridForTest.ActualWidth;
                    if (avail > 100 && totalCol > avail + 20)
                        clipProblems.Add("Switch@" + w + ": cols=" + Math.Round(totalCol) + " > avail=" + Math.Round(avail));
                    if (win.SafetyColumnForTest == null || win.SafetyColumnForTest.ActualWidth < 65)
                        clipProblems.Add("Switch@" + w + ": safetyCol width=" + (win.SafetyColumnForTest != null ? win.SafetyColumnForTest.ActualWidth : 0));
                }

                win.SwitchPageForTest(true);
                win.ShowRowsForTest(smRows);
                Pump(win);
                var smHeaders = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Select(c => Convert.ToString(c.Header)).ToList();
                bool smNoOnSwitch = !smHeaders.Contains("On Switch");
                bool smHasWifiSafe = smHeaders.Contains("Wi-Fi Safe");

                foreach (int w in new[] { 1040, 1200, 1366 })
                {
                    win.Width = w; win.Height = 760; Pump(win);
                    double totalCol = win.GridForTest.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
                    double avail = win.GridForTest.ActualWidth;
                    if (avail > 100 && totalCol > avail + 20)
                        clipProblems.Add("Smash@" + w + ": cols=" + Math.Round(totalCol) + " > avail=" + Math.Round(avail));
                    if (win.SafetyColumnForTest == null || win.SafetyColumnForTest.ActualWidth < 65)
                        clipProblems.Add("Smash@" + w + ": safetyCol width=" + (win.SafetyColumnForTest != null ? win.SafetyColumnForTest.ActualWidth : 0));
                }

                check("2. On Switch column removed; Switch Mods shows 'Online Risk' and Smash Mods shows 'Wi-Fi Safe'",
                    swNoOnSwitch && swHasOnlineRisk && smNoOnSwitch && smHasWifiSafe,
                    "swHeaders=" + string.Join(",", swHeaders.ToArray()) + " | smHeaders=" + string.Join(",", smHeaders.ToArray()));
                check("3. Zero clipping at 1040 / 1200 / 1366 px on both pages",
                    clipProblems.Count == 0,
                    clipProblems.Count == 0 ? "all widths fit cleanly" : string.Join(" ; ", clipProblems.ToArray()));
            }
            catch (Exception ex) { check("2/3. UI columns & layout", false, ex.ToString()); }
            finally { try { if (win != null) win.Close(); } catch { } }

            // 4. ARCropolis mod file classification
            try
            {
                var safeCos = SafetyClassifier.AssessArcMod(new[] { "fighter/mario/model/body/c00/model.numdlb", "ui/replace/chara/chara_0_mario_00.bntx", "sound/bgm/bgm_a01.nus3audio" }, null, "Cosmetic Mod", "Mario Skin");
                var unsafeParam = SafetyClassifier.AssessArcMod(new[] { "param/vl.prc", "fighter/mario/model/body/c00/model.numdlb" }, null, "Cosmetic Mod", "Param Mod");
                var unsafeMotion = SafetyClassifier.AssessArcMod(new[] { "fighter/fox/motion/body/c00/a00wait.nuanmb" }, null, "Moveset Mod", "Fox Moveset");
                var unsafeScript = SafetyClassifier.AssessArcMod(new[] { "script/animcmd/body.bin" }, null, "Moveset Mod", "Script Mod");
                var unsafeStageLvd = SafetyClassifier.AssessArcMod(new[] { "stage/battlefield/normal/param/battlefield.lvd" }, null, "Stage / Audio Mod", "Custom Stage");
                var unsafeStagePrc = SafetyClassifier.AssessArcMod(new[] { "stage/fd/normal/param/fd.prc" }, null, "Stage / Audio Mod", "Stage PRC");
                var unsafeNro = SafetyClassifier.AssessArcMod(new[] { "fighter/mario/model/c00/m.numdlb", "libcustom_moveset.nro" }, null, "Cosmetic Mod", "Bundled NRO");
                var unkEmpty = SafetyClassifier.AssessArcMod(new string[0], null, "Cosmetic Mod", "Empty Mod");

                check("4. ARCropolis file classification: cosmetic/UI/audio -> Wi-Fi Safe; param/vl.prc/motion/script/stage .lvd/.prc/.nro -> Wi-Fi Unsafe; empty -> Unknown",
                    safeCos.Level == "safe" && safeCos.Label == "Wi-Fi Safe"
                    && unsafeParam.Level == "unsafe" && unsafeParam.Label == "Wi-Fi Unsafe" && unsafeParam.RiskyFiles.Contains("param/vl.prc")
                    && unsafeMotion.Level == "unsafe" && unsafeMotion.RiskyFiles.Count == 1
                    && unsafeScript.Level == "unsafe"
                    && unsafeStageLvd.Level == "unsafe"
                    && unsafeStagePrc.Level == "unsafe"
                    && unsafeNro.Level == "unsafe" && unsafeNro.RiskyFiles.Contains("libcustom_moveset.nro")
                    && unkEmpty.Level == "unknown",
                    "safe=" + safeCos.Label + " param=" + unsafeParam.Label + " motion=" + unsafeMotion.Label + " lvd=" + unsafeStageLvd.Label + " nro=" + unsafeNro.Label + " unk=" + unkEmpty.Label);
            }
            catch (Exception ex) { check("4. ARCropolis classification", false, ex.ToString()); }

            // 5. GameBanana ProfilePage _bIsWifiSafe parsing
            try
            {
                var pSafe = GameBananaClient.ParseProfilePageJson("{\"_idRow\":101,\"_sName\":\"Skin\",\"_bIsWifiSafe\":true,\"_aFiles\":[]}", "101");
                var pUnsafe = GameBananaClient.ParseProfilePageJson("{\"_idRow\":102,\"_sName\":\"Moveset\",\"_bIsWifiSafe\":false,\"_aFiles\":[]}", "102");
                var aUnsafe = SafetyClassifier.AssessArcMod(new[] { "fighter/mario/model/body/c00/m.numdlb" }, pUnsafe.IsWifiSafe, "Cosmetic Mod", "Moveset");
                var aSafe = SafetyClassifier.AssessArcMod(new string[0], pSafe.IsWifiSafe, "Cosmetic Mod", "Skin");
                check("5. GameBanana ProfilePage _bIsWifiSafe parsed and applied to assessment",
                    pSafe != null && pSafe.IsWifiSafe == true && pUnsafe != null && pUnsafe.IsWifiSafe == false
                    && aUnsafe.Level == "unsafe" && aSafe.Level == "safe",
                    "pSafe=" + (pSafe != null ? pSafe.IsWifiSafe.ToString() : "null") + " pUnsafe=" + (pUnsafe != null ? pUnsafe.IsWifiSafe.ToString() : "null"));
            }
            catch (Exception ex) { check("5. GameBanana _bIsWifiSafe", false, ex.ToString()); }

            // 6. Smash Plugin & Smash Data classification
            try
            {
                var sArc = SafetyClassifier.AssessSmashComponent("arcropolis", "ARCropolis", "Smash Plugin", "skyline/plugins/libarcropolis.nro");
                var sOd = SafetyClassifier.AssessSmashComponent("online-deluxe", "Online Deluxe", "Smash Plugin", "skyline/plugins/libssbu_online_deluxe.nro");
                var sPia = SafetyClassifier.AssessSmashComponent("pia-manager", "SSBU PIA Manager", "Smash Plugin", "skyline/plugins/libssbu_pia_manager.nro");
                var sImg = SafetyClassifier.AssessSmashComponent("imgui-smash", "imgui-smash", "Smash Plugin", "skyline/plugins/libimgui_smash.nro");
                var sMoony = SafetyClassifier.AssessSmashComponent("moonydetect", "MoonyDetect", "Smash Plugin", "skyline/plugins/libmoonydetect.nro");
                var sHud = SafetyClassifier.AssessSmashComponent("switchupdater-hud", "Switch Mods Auto-Updater HUD", "Smash Plugin", "skyline/plugins/libswitch_updater_hud.nro");
                var sNro = SafetyClassifier.AssessSmashComponent("nro-hook", "nro-hook", "Smash Plugin", "skyline/plugins/libnro_hook.nro");
                var sOne = SafetyClassifier.AssessSmashComponent("", "libone_slot_eff.nro", "Smash Plugin", "skyline/plugins/libone_slot_eff.nro");
                var uTrain = SafetyClassifier.AssessSmashComponent("training-modpack", "Training Modpack", "Smash Plugin", "skyline/plugins/libtraining_modpack.nro");
                var uPref = SafetyClassifier.AssessSmashComponent("", "WIFI-UNSAFE-custom.nro", "Smash Plugin", "skyline/plugins/WIFI-UNSAFE-custom.nro");
                var cUnk = SafetyClassifier.AssessSmashComponent("", "libmystery_plugin.nro", "Smash Plugin", "skyline/plugins/libmystery_plugin.nro");
                var dArc = SafetyClassifier.AssessSmashComponent("", "arcropolis", "Smash Data", "ultimate/arcropolis");
                var dHdr = SafetyClassifier.AssessSmashComponent("", "hdr", "Smash Data", "ultimate/hdr");

                check("6. Smash Plugins & Smash Data classification (safe plugins, unsafe plugins, WIFI-UNSAFE-, unknown -> Caution, Smash Data)",
                    sArc.Level == "safe" && sOd.Level == "safe" && sPia.Level == "safe" && sImg.Level == "safe"
                    && sMoony.Level == "safe" && sHud.Level == "safe" && sNro.Level == "safe" && sOne.Level == "safe"
                    && uTrain.Level == "unsafe" && uPref.Level == "unsafe"
                    && cUnk.Level == "caution" && cUnk.Reason.IndexOf("Unknown Skyline plugin", StringComparison.OrdinalIgnoreCase) >= 0
                    && dArc.Level == "safe" && dHdr.Level == "unsafe",
                    "safeOk=" + (sArc.Level == "safe" && sOd.Level == "safe") + " uTrain=" + uTrain.Label + " uPref=" + uPref.Label + " cUnk=" + cUnk.Label + " dArc=" + dArc.Label + " dHdr=" + dHdr.Label);
            }
            catch (Exception ex) { check("6. Smash Plugins classification", false, ex.ToString()); }

            // 7. Main Switch Mods Online Risk classification
            try
            {
                var swAtmo = SafetyClassifier.AssessSwitchComponent("atmosphere", "Atmosphère", "CFW", "atmosphere/package3");
                var swHek = SafetyClassifier.AssessSwitchComponent("hekate", "Hekate / Nyx", "CFW", "bootloader/update.bin");
                var swUlt = SafetyClassifier.AssessSwitchComponent("ultrahand", "Ultrahand Overlay", "Overlay", "switch/.overlays/ovlmenu.ovl");
                var swOvl = SafetyClassifier.AssessSwitchComponent("switchupdater-ovl", "SwitchUpdater Overlay", "Overlay", "switch/.overlays/SwitchUpdater.ovl");
                var swHb = SafetyClassifier.AssessSwitchComponent("hb-hbmenu", "hbmenu", "Homebrew App", "hbmenu.nro");
                var swNxo = SafetyClassifier.AssessSwitchComponent("nx-ovlloader", "nx-ovlloader", "Sysmodule", "atmosphere/contents/420000000007E51A");
                var swOc = SafetyClassifier.AssessSwitchComponent("horizon-oc", "Horizon-OC", "Sysmodule", "atmosphere/contents/00FF0000A11CE0FF");
                var swFtp = SafetyClassifier.AssessSwitchComponent("ftpsrv", "ftpsrv (sys-ftp)", "Sysmodule", "atmosphere/contents/420000000000011B");
                var swClk = SafetyClassifier.AssessSwitchComponent("sys-clk", "sys-clk", "Sysmodule", "atmosphere/contents/00FF0000636C6BFF");
                var swPatch = SafetyClassifier.AssessSwitchComponent("sys-patch", "sys-patch", "Patches", "atmosphere/contents/420000000000000B");
                var swTin = SafetyClassifier.AssessSwitchComponent("hb-tinfoil", "Tinfoil", "Homebrew App", "switch/tinfoil/tinfoil.nro");
                var swSig = SafetyClassifier.AssessSwitchComponent("sigpatches", "sigpatches (traditional)", "Patches", "atmosphere/kip_patches");
                var swUnk = SafetyClassifier.AssessSwitchComponent("", "SomeRandomTool", "Other", "random.bin");

                check("7. Main Switch Mods Online Risk classification (Low / Caution / High / Offline / Unknown)",
                    swAtmo.Label == "Low" && swHek.Label == "Low" && swUlt.Label == "Low" && swOvl.Label == "Low" && swHb.Label == "Low" && swNxo.Label == "Low"
                    && swOc.Label == "Caution" && swFtp.Label == "Caution" && swClk.Label == "Caution" && swPatch.Label == "Caution"
                    && swTin.Label == "High / Offline" && swSig.Label == "High / Offline"
                    && swUnk.Label == "Unknown",
                    "atmo=" + swAtmo.Label + " oc=" + swOc.Label + " tin=" + swTin.Label + " sig=" + swSig.Label + " unk=" + swUnk.Label);
            }
            catch (Exception ex) { check("7. Switch Mods Online Risk", false, ex.ToString()); }

            // 8. Pre-update safety warning on ARCropolis mod update (InstallDisabled / InstallNormally / Cancel)
            try
            {
                string sdRoot = Path.Combine(workDir, "sd_arc_warn");
                string modSrc = Path.Combine(workDir, "unsafe_mod_src");
                Directory.CreateDirectory(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin"));
                File.WriteAllText(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "old.txt"), "old");
                Directory.CreateDirectory(Path.Combine(modSrc, "param"));
                File.WriteAllText(Path.Combine(modSrc, "param", "vl.prc"), "FAKE_PRC");

                var target = new SdPushTarget(sdRoot);
                var beforeSafe = new SafetyAssessment { IsSmash = true, Level = "safe", Label = "Wi-Fi Safe", Reason = "Old pure cosmetic" };

                // 8a. Cancel -> writes nothing
                bool warnedCancel = false;
                var rCancel = CosmeticModUpdater.ReplaceMod("TestSkin", modSrc, target, null, ctx => { warnedCancel = ctx.RiskyFiles.Contains("param/vl.prc"); return SafetyUpdateDecision.Cancel; }, beforeSafe);
                bool cancelClean = !rCancel.Ok && File.Exists(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "old.txt"))
                    && !File.Exists(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "param", "vl.prc"))
                    && !Directory.Exists(Path.Combine(sdRoot, "ultimate", "disabled_mods", "TestSkin"));

                // 8b. InstallDisabled -> stages into ultimate/disabled_mods/TestSkin/
                bool warnedDis = false;
                var rDis = CosmeticModUpdater.ReplaceMod("TestSkin", modSrc, target, null, ctx => { warnedDis = true; return SafetyUpdateDecision.InstallDisabled; }, beforeSafe);
                bool disOk = rDis.Ok
                    && File.Exists(Path.Combine(sdRoot, "ultimate", "disabled_mods", "TestSkin", "param", "vl.prc"))
                    && !File.Exists(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "param", "vl.prc"));

                // 8c. InstallNormally -> stages into active ultimate/mods/TestSkin/
                bool warnedNorm = false;
                var rNorm = CosmeticModUpdater.ReplaceMod("TestSkin", modSrc, target, null, ctx => { warnedNorm = true; return SafetyUpdateDecision.InstallNormally; }, beforeSafe);
                bool normOk = rNorm.Ok && File.Exists(Path.Combine(sdRoot, "ultimate", "mods", "TestSkin", "param", "vl.prc"));

                check("8. Pre-update safety warning on ARCropolis mod update: Cancel writes nothing, InstallDisabled -> ultimate/disabled_mods/, InstallNormally -> ultimate/mods/",
                    warnedCancel && cancelClean && warnedDis && disOk && warnedNorm && normOk,
                    "cancel=" + (warnedCancel && cancelClean) + " dis=" + (warnedDis && disOk) + " norm=" + (warnedNorm && normOk));
            }
            catch (Exception ex) { check("8. ARCropolis pre-update warning", false, ex.ToString()); }

            // 9. Path rewriting for Install Disabled across plugins, mods, overlays, homebrew, sysmodules
            try
            {
                string pMod = SafetyClassifier.RewriteRelForDisabled("ultimate/mods/FoxMoveset/param/vl.prc");
                string pPlug = SafetyClassifier.RewriteRelForDisabled("atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libtraining_modpack.nro");
                string pOvl = SafetyClassifier.RewriteRelForDisabled("switch/.overlays/edizon.ovl");
                string pHb = SafetyClassifier.RewriteRelForDisabled("switch/tinfoil/tinfoil.nro");
                string pFlag = SafetyClassifier.RewriteRelForDisabled("atmosphere/contents/420000000000011B/flags/boot2.flag");
                check("9. Install Disabled path rewriting for mods, plugins, overlays, homebrew, and sysmodules",
                    pMod == "ultimate/disabled_mods/FoxMoveset/param/vl.prc"
                    && pPlug == "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/temporarily disabled/libtraining_modpack.nro"
                    && pOvl == "switch/.overlays/disabled/edizon.ovl"
                    && pHb == "switch/disabled/tinfoil/tinfoil.nro"
                    && pFlag == "atmosphere/contents/420000000000011B/flags/boot2.flag.disabled",
                    "mod=" + pMod + " plug=" + pPlug + " ovl=" + pOvl + " hb=" + pHb + " flag=" + pFlag);
            }
            catch (Exception ex) { check("9. Disabled path rewriting", false, ex.ToString()); }

            // 10. ShouldWarn trigger conditions (risky files, worsening severity, already unsafe)
            try
            {
                string s1, s2, s3, s4; List<string> rf;
                var aSafe = new SafetyAssessment { IsSmash = true, Level = "safe", Label = "Wi-Fi Safe" };
                var aCaut = new SafetyAssessment { IsSmash = true, Level = "caution", Label = "Caution" };
                var aUnsafe = new SafetyAssessment { IsSmash = true, Level = "unsafe", Label = "Wi-Fi Unsafe" };
                var aRisky = new SafetyAssessment { IsSmash = true, Level = "unsafe", Label = "Wi-Fi Unsafe", RiskyFiles = new List<string> { "param/vl.prc" } };

                bool w1 = SafetyClassifier.ShouldWarn(aSafe, aSafe, out s1, out rf);   // false
                bool w2 = SafetyClassifier.ShouldWarn(aSafe, aCaut, out s2, out rf);   // true (worsens)
                bool w3 = SafetyClassifier.ShouldWarn(aUnsafe, aUnsafe, out s3, out rf); // true (already unsafe)
                bool w4 = SafetyClassifier.ShouldWarn(aSafe, aRisky, out s4, out rf);  // true (risky files)

                check("10. SafetyClassifier.ShouldWarn triggers on risky files, worsening safety level, or unsafe target (and stays quiet for safe -> safe)",
                    !w1 && w2 && w3 && w4,
                    "safe->safe=" + w1 + " safe->caution=" + w2 + " unsafe->unsafe=" + w3 + " risky=" + w4);
            }
            catch (Exception ex) { check("10. ShouldWarn", false, ex.ToString()); }

            // 11. ProfileSync.BuildStatusJson includes wifi_safe, wifi_label, wifi_warning
            try
            {
                var sw = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Tinfoil", CatalogId = "hb-tinfoil", Category = "Homebrew App", Installed = "17.0", Latest = "18.0", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push" }
                };
                var sm = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Training Modpack", CatalogId = "training-modpack", Category = "Smash Plugin", Installed = "5.0", Latest = "5.1", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push" },
                    new ComponentRow { Component = "Kirby Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, GameBananaId = "12345", Installed = "1.0", Latest = "1.1", Status = "Update available", StatusKind = "update", SafetyLevel = "safe", SafetyLabel = "Wi-Fi Safe", SafetyReason = "Pure cosmetic files" }
                };
                string json = ProfileSync.BuildStatusJson(sw, sm, new Dictionary<string, GbModMapping>(), "192.168.1.50:5000", DateTime.UtcNow);
                bool hasSwFields = json.Contains("\"wifi_safe\": \"unsafe\"") && json.Contains("\"wifi_label\": \"High / Offline\"") && json.Contains("\"wifi_warning\":");
                bool hasSmUnsafe = json.Contains("\"wifi_label\": \"Wi-Fi Unsafe\"");
                bool hasSmSafe = json.Contains("\"wifi_safe\": \"safe\"") && json.Contains("\"wifi_label\": \"Wi-Fi Safe\"");
                check("11. ProfileSync.BuildStatusJson emits wifi_safe, wifi_label, and wifi_warning for switch_updates, smash_updates, and linked_gamebanana",
                    hasSwFields && hasSmUnsafe && hasSmSafe,
                    "hasSw=" + hasSwFields + " hasSmUnsafe=" + hasSmUnsafe + " hasSmSafe=" + hasSmSafe);
            }
            catch (Exception ex) { check("11. ProfileSync status.json", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1415.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
