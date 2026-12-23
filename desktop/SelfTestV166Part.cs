// v1.6.6 self-tests (Checks 32-39):
// 32. 6-Tab Settings Window + Create emuMMC Walkthrough + SD Health Check emuMMC Guide button
// 33. Tools menu cleanup (no v1.6.0 tags), Smash grouping, Troubleshoot item, offline gray-out
// 34. RCM Dongle auto-scan on open, shared PayloadFingerprintV166, per-row Change Payload & Update, Master Update All
// 35. Offline RCM .bin drag-and-drop inspector, size/unknown checks, async outdated check & Use Latest Instead, never auto-injects
// 36. Unified Troubleshoot Hub (4 tabs) + Global Safe Boot Disable All Mods (preserving essentials) & exact Restore round-trip
// 37. Single-line brisk marquee/panning header status (static when fitting, brisk pan when overflowing, <= 112px at 1366px)
// 38. ARCropolis Profile/Workspace sync (0 enabled = 0 enabled, no fallback) + live selector dropdown across Smash tools
// 39. Pure C# .bntx decoder (Tegra X1 deswizzle + RGBA8/BC1/BC3/BC7) + local-first mod render thumbnail extraction & PNG cache
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV160
    {
        static void RunV166Checks(string tmp, string outDir)
        {
            TestV166SettingsAndEmuMmc(Path.Combine(tmp, "v166_settings"));
            TestV166ToolsMenuCleanupAndOfflineGrayOut(Path.Combine(tmp, "v166_tools_menu"));
            TestV166DongleAutoScanAndPayloadDetector(Path.Combine(tmp, "v166_dongle"));
            TestV166OfflinePayloadDropInspector(Path.Combine(tmp, "v166_payload_drop"));
            TestV166TroubleshootHubAndGlobalSafeBoot(Path.Combine(tmp, "v166_troubleshoot"));
            TestV166HeaderMarquee(outDir);
            TestV166ArcWorkspaceSyncAndDropdown(Path.Combine(tmp, "v166_arc_sync"));
            TestV166BntxDecoderAndLocalFirstThumbnails(Path.Combine(tmp, "v166_bntx"));
        }

        // Check 32: 6-Tab Settings + Create emuMMC Walkthrough + SD Health Check emuMMC Guide button
        static void TestV166SettingsAndEmuMmc(string tmp)
        {
            MainWindow win = null; SettingsWindow sw = null; Window walk = null; Window hd = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var prevDonglePath = DongleAutoSyncSettingV162.OverridePathForTest;
            var prevPrefsPath = UiPrefsV166.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string sdNoEmu = Path.Combine(tmp, "sd_no_emu");
                Directory.CreateDirectory(Path.Combine(sdNoEmu, "atmosphere"));
                Directory.CreateDirectory(Path.Combine(sdNoEmu, "bootloader"));
                DongleAutoSyncSettingV162.OverridePathForTest = Path.Combine(tmp, "dongle_sync.json");
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                MainWindow.ToolRootOverrideForTestV1514 = sdNoEmu;

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);

                sw = new SettingsWindow { Owner = win };
                Hide(sw); sw.Show(); Pump(sw);
                var tabs = sw.TabsForTestV166;
                var hdrs = tabs != null ? tabs.Items.OfType<TabItem>().Select(t => Convert.ToString(t.Header)).ToList() : new List<string>();
                bool sixTabs = hdrs.SequenceEqual(new[] { "Connection", "RCM & Payloads", "SD Card Management", "Appearance & QoL", "Updates & Backups", "Tracked Sources" });
                bool hiddenSw = sw.Opacity == 0 && sw.Left <= -30000 && !sw.ShowInTaskbar;

                // Synced dongle auto-push checkbox
                sw.DongleAutoPushCheckForTestV166.IsChecked = true; Pump(sw);
                bool syncOn = DongleAutoSyncSettingV162.Load();
                sw.DongleAutoPushCheckForTestV166.IsChecked = false; Pump(sw);
                bool syncOff = !DongleAutoSyncSettingV162.Load();

                // Guided Create emuMMC Walkthrough
                walk = win.BuildCreateEmuMmcWalkthroughV166();
                Hide(walk); walk.Show(); Pump(walk);
                var walkText = string.Join(" ", Descendants<TextBlock>(walk.Content as DependencyObject).Select(t => t.Text ?? "").ToArray());
                bool walkOk = walkText.Contains("FORMATS") && walkText.Contains("Partition SD Card") && walkText.Contains("Create emuMMC")
                    && FindByTag(walk.Content as DependencyObject, "EmuMmcInjectHekateBtnV166") != null
                    && FindByTag(walk.Content as DependencyObject, "EmuMmcVerifyBtnV166") != null;

                // SD Health Check shows "Create emuMMC Guide..." when emuMMC is missing
                hd = win.BuildHealthDialogV1514();
                Hide(hd); hd.Show(); Pump(hd);
                win.HealthRunButtonForTestV162.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                WaitReadyV162(hd); bool emuBtnShown = win.HealthCreateEmuMmcButtonForTestV166 != null && win.HealthCreateEmuMmcButtonForTestV166.Visibility == Visibility.Visible;

                check("32. v1.6.6 6-Tab Settings Window + Create emuMMC Walkthrough + SD Health Check emuMMC Guide button",
                    sixTabs && hiddenSw && syncOn && syncOff && walkOk && emuBtnShown,
                    "tabs=" + string.Join(",", hdrs.ToArray()) + " sync=" + syncOn + "/" + syncOff + " walk=" + walkOk + " emuBtn=" + emuBtnShown);
            }
            catch (Exception ex) { check("32. v1.6.6 6-Tab Settings & emuMMC", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                DongleAutoSyncSettingV162.OverridePathForTest = prevDonglePath;
                UiPrefsV166.OverridePathForTest = prevPrefsPath;
                if (hd != null) try { hd.Close(); } catch { }
                if (walk != null) try { walk.Close(); } catch { }
                if (sw != null) try { sw.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 33: Tools menu cleanup, Smash grouping, Troubleshoot, offline gray-out
        static void TestV166ToolsMenuCleanupAndOfflineGrayOut(string tmp)
        {
            MainWindow win = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                Directory.CreateDirectory(tmp);
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);

                // Offline state (no SD, no FTP)
                MainWindow.ToolRootOverrideForTestV1514 = "";
                var cmOff = win.BuildToolsContextMenuForTestV166();
                var topItemsOff = cmOff.Items.OfType<MenuItem>().ToList();
                var allOff = new List<MenuItem>();
                foreach (var mi in topItemsOff)
                {
                    allOff.Add(mi);
                    foreach (var sub in mi.Items.OfType<MenuItem>()) allOff.Add(sub);
                }

                bool noV160Tags = allOff.All(m => !(Convert.ToString(m.Header) ?? "").Contains("(v1.6.0)"));
                var smashSub = topItemsOff.FirstOrDefault(m => Convert.ToString(m.Header) == "Smash & Mod Tools");
                var sdSub = topItemsOff.FirstOrDefault(m => Convert.ToString(m.Header) == "SD, Saves & Backup Tools");
                var diagSub = topItemsOff.FirstOrDefault(m => Convert.ToString(m.Header) == "Power-User & Diagnostics");
                bool subHeadersOk = smashSub != null && sdSub != null && diagSub != null;

                var smashHeaders = smashSub != null ? smashSub.Items.OfType<MenuItem>().Select(m => Convert.ToString(m.Header)).ToList() : new List<string>();
                bool smashGrouped = smashHeaders.Any(h => h.StartsWith("Fighter Slots"))
                    && smashHeaders.Any(h => h.StartsWith("Smash Music Tracks"))
                    && smashHeaders.Any(h => h.StartsWith("Wi-Fi Safe Mode"))
                    && smashHeaders.Any(h => h.StartsWith("Export / Import Loadout"))
                    && smashHeaders.Any(h => h.StartsWith("Mod-Crash Bisect"))
                    && smashHeaders.Any(h => h.StartsWith("Smash Stage Mod Manager"))
                    && smashHeaders.Any(h => h.StartsWith("ARCropolis & Plugin Config"));
                bool notTopLevel = !topItemsOff.Any(m => (Convert.ToString(m.Header) ?? "").StartsWith("Fighter Slots") || (Convert.ToString(m.Header) ?? "").StartsWith("Smash Music"));

                Func<List<MenuItem>, string, MenuItem> findM = (items, prefix) => items.FirstOrDefault(m => (Convert.ToString(m.Header) ?? "").StartsWith(prefix));
                bool offlineDisabled = findM(allOff, "Crash Logs") != null && !findM(allOff, "Crash Logs").IsEnabled
                    && findM(allOff, "SD Storage") != null && !findM(allOff, "SD Storage").IsEnabled
                    && findM(allOff, "SD Health Check") != null && !findM(allOff, "SD Health Check").IsEnabled
                    && findM(allOff, "Fighter Slots") != null && !findM(allOff, "Fighter Slots").IsEnabled;

                bool offlineEnabled = findM(allOff, "RCM Dongle") != null && findM(allOff, "RCM Dongle").IsEnabled
                    && findM(allOff, "Troubleshoot") != null && findM(allOff, "Troubleshoot").IsEnabled
                    && findM(allOff, "Minimize to System Tray") != null && findM(allOff, "Minimize to System Tray").IsEnabled
                    && findM(allOff, "Copy Privacy-Redacted Support Report") != null && findM(allOff, "Copy Privacy-Redacted Support Report").IsEnabled
                    && findM(allOff, "Multi-Switch Profiles") != null && findM(allOff, "Multi-Switch Profiles").IsEnabled
                    && findM(allOff, "Guided SD-to-SD Migration") != null && findM(allOff, "Guided SD-to-SD Migration").IsEnabled
                    && findM(allOff, "Boot Logo Converter") != null && findM(allOff, "Boot Logo Converter").IsEnabled;

                // Online SD state
                MainWindow.ToolRootOverrideForTestV1514 = tmp;
                var cmOn = win.BuildToolsContextMenuForTestV166();
                var allOn = new List<MenuItem>();
                foreach (var mi in cmOn.Items.OfType<MenuItem>()) { allOn.Add(mi); foreach (var sub in mi.Items.OfType<MenuItem>()) allOn.Add(sub); }
                bool onlineEnabled = findM(allOn, "Crash Logs").IsEnabled && findM(allOn, "SD Health Check").IsEnabled && findM(allOn, "Fighter Slots").IsEnabled;

                check("33. v1.6.6 Tools dropdown cleanup (no v1.6.0 tags), Smash tools grouped in 'Smash & Mod Tools', Troubleshoot present, offline gray-out for SD/Crash Logs while keeping offline tools enabled",
                    noV160Tags && subHeadersOk && smashGrouped && notTopLevel && offlineDisabled && offlineEnabled && onlineEnabled,
                    "noV160=" + noV160Tags + " subs=" + subHeadersOk + " grouped=" + smashGrouped + " notTop=" + notTopLevel + " offDis=" + offlineDisabled + " offEn=" + offlineEnabled + " onEn=" + onlineEnabled);
            }
            catch (Exception ex) { check("33. v1.6.6 Tools dropdown cleanup & offline gray-out", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 34: RCM Dongle auto-scan, shared PayloadFingerprintV166, per-row Change/Update & Master Update All
        static void TestV166DongleAutoScanAndPayloadDetector(string tmp)
        {
            MainWindow win = null; Window dd = null;
            var prevRoots = RcmDongleSyncV1514.RootsOverrideForTest;
            var prevPath = DongleAutoSyncSettingV162.OverridePathForTest;
            var prevTargets = DongleSlotTargetsV166.OverridePathForTest;
            var prevHek = DongleAutoSyncV162.HekateProviderForTest;
            var prevFus = DongleSlotTargetsV166.FuseeProviderForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                DongleAutoSyncSettingV162.OverridePathForTest = Path.Combine(tmp, "autosync.json");
                DongleSlotTargetsV166.OverridePathForTest = Path.Combine(tmp, "targets.json");

                // Fingerprinter unit checks
                string pHek = Path.Combine(tmp, "hekate_old.bin"); File.WriteAllBytes(pHek, Encoding.ASCII.GetBytes("HEADER_hekate_ctcaer_6.2.2_PAYLOAD"));
                string pFus = Path.Combine(tmp, "fusee_old.bin"); File.WriteAllBytes(pFus, Encoding.ASCII.GetBytes("HEADER_Atmosphere_fusee_1.8.0_PAYLOAD"));
                string pLoc = Path.Combine(tmp, "lockpick.bin"); File.WriteAllBytes(pLoc, Encoding.ASCII.GetBytes("HEADER_Lockpick_RCM_1.9.10_PAYLOAD"));
                string pTeg = Path.Combine(tmp, "tegra.bin"); File.WriteAllBytes(pTeg, Encoding.ASCII.GetBytes("HEADER_TegraExplorer_4.0.0_PAYLOAD"));
                string pRei = Path.Combine(tmp, "reinx.bin"); File.WriteAllBytes(pRei, Encoding.ASCII.GetBytes("HEADER_ReiNX_3.0_PAYLOAD"));
                string pSx = Path.Combine(tmp, "sxos.bin"); File.WriteAllBytes(pSx, Encoding.ASCII.GetBytes("HEADER_SX OS_boot.dat_TX"));
                string pCus = Path.Combine(tmp, "custom.bin"); File.WriteAllBytes(pCus, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

                var iHek = PayloadFingerprintV166.InspectFile(pHek);
                var iFus = PayloadFingerprintV166.InspectFile(pFus);
                var iLoc = PayloadFingerprintV166.InspectFile(pLoc);
                var iTeg = PayloadFingerprintV166.InspectFile(pTeg);
                var iRei = PayloadFingerprintV166.InspectFile(pRei);
                var iSx = PayloadFingerprintV166.InspectFile(pSx);
                var iCus = PayloadFingerprintV166.InspectFile(pCus);
                var iEmp = PayloadFingerprintV166.InspectFile(Path.Combine(tmp, "missing.bin"));
                bool fpOk = iHek.Kind == PayloadKindV166.Hekate && iHek.DetectedVersion == "6.2.2"
                    && iFus.Kind == PayloadKindV166.Fusee && iFus.DetectedVersion == "1.8.0"
                    && iLoc.Kind == PayloadKindV166.LockpickRcm
                    && iTeg.Kind == PayloadKindV166.TegraExplorer
                    && iRei.Kind == PayloadKindV166.ReiNx
                    && iSx.Kind == PayloadKindV166.SxOs
                    && iCus.Kind == PayloadKindV166.Custom
                    && iEmp.Kind == PayloadKindV166.Empty;

                // Synthetic dongle with all 6 standard folders
                string dg = Path.Combine(tmp, "fake_dongle");
                foreach (var sl in DongleSlotsV162.Standard) Directory.CreateDirectory(Path.Combine(dg, sl));
                File.Copy(pHek, Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin"));
                File.Copy(pFus, Path.Combine(dg, "USER1", "payload.bin"));
                File.Copy(pCus, Path.Combine(dg, "USER3", "payload.bin"));

                string newHek = Path.Combine(tmp, "hekate_6.5.6.bin"); File.WriteAllBytes(newHek, Encoding.ASCII.GetBytes("NEW_hekate_ctcaer_6.5.6_DATA"));
                string newFus = Path.Combine(tmp, "fusee_1.9.1.bin"); File.WriteAllBytes(newFus, Encoding.ASCII.GetBytes("NEW_fusee_1.9.1_DATA"));
                DongleAutoSyncV162.HekateProviderForTest = () => newHek;
                DongleSlotTargetsV166.FuseeProviderForTest = () => newFus;
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string> { dg };

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dd = win.BuildDongleDialogV1514();
                Hide(dd); dd.Show();
                WaitReadyV162(dd);

                var checks = win.DongleSlotChecksForTestV162 ?? new List<CheckBox>();
                bool autoScanned = checks.Count == 6
                    && checks.Any(c => Convert.ToString(c.Content).Contains("Hekate detected (v6.2.2)"))
                    && checks.Any(c => Convert.ToString(c.Content).Contains("Fusee (Atmosphère) detected (v1.8.0)"));
                bool hasRowButtons = FindByTag(dd.Content as DependencyObject, "DongleChangePayloadBtnV166:ATMOSPHERE_HEKATE") != null
                    && FindByTag(dd.Content as DependencyObject, "DongleRowUpdateBtnV166:ATMOSPHERE_HEKATE") != null
                    && FindByTag(dd.Content as DependencyObject, "DongleRowUpdateBtnV166:USER1") != null;

                // Assign USER2 -> Fusee, USER3 -> None/Skip, then run Master Update All
                DongleSlotTargetsV166.SetTarget("USER2", DongleSlotTargetsV166.TargetFusee);
                DongleSlotTargetsV166.SetTarget("USER3", DongleSlotTargetsV166.TargetNone);
                string masterMsg = DongleSlotTargetsV166.UpdateAllAssignedSlots(dg);
                bool hekUpd = File.ReadAllBytes(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin")).SequenceEqual(File.ReadAllBytes(newHek));
                bool fus1Upd = File.ReadAllBytes(Path.Combine(dg, "USER1", "payload.bin")).SequenceEqual(File.ReadAllBytes(newFus));
                bool fus2Upd = File.ReadAllBytes(Path.Combine(dg, "USER2", "payload.bin")).SequenceEqual(File.ReadAllBytes(newFus));
                bool user3Untouched = File.ReadAllBytes(Path.Combine(dg, "USER3", "payload.bin")).SequenceEqual(File.ReadAllBytes(pCus));

                check("34. v1.6.6 RCM Dongle auto-scan on open, shared PayloadFingerprintV166, per-row Change/Update buttons & Master Update All Payloads",
                    fpOk && autoScanned && hasRowButtons && hekUpd && fus1Upd && fus2Upd && user3Untouched,
                    "fp=" + fpOk + " autoScan=" + autoScanned + " rowBtns=" + hasRowButtons + " upd=" + hekUpd + "/" + fus1Upd + "/" + fus2Upd + " skip=" + user3Untouched + " msg=" + masterMsg);
            }
            catch (Exception ex) { check("34. v1.6.6 RCM Dongle auto-scan & payload detector", false, ex.ToString()); }
            finally
            {
                RcmDongleSyncV1514.RootsOverrideForTest = prevRoots;
                DongleAutoSyncSettingV162.OverridePathForTest = prevPath;
                DongleSlotTargetsV166.OverridePathForTest = prevTargets;
                DongleAutoSyncV162.HekateProviderForTest = prevHek;
                DongleSlotTargetsV166.FuseeProviderForTest = prevFus;
                if (dd != null) try { dd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 35: Offline RCM .bin drag-and-drop inspector & outdated check
        static void TestV166OfflinePayloadDropInspector(string tmp)
        {
            MainWindow win = null; Window d1 = null, d2 = null, d3 = null;
            var prevHook = PayloadFingerprintV166.LatestVersionHookForTest;
            var prevInj = MainWindow.OfflinePayloadInjectHookForTestV166;
            var prevRcm = MainWindow.OfflineRcmReadyOverrideForTestV166;
            var prevAuto = AutoInjectSettingV159.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                AutoInjectSettingV159.OverridePathForTest = Path.Combine(tmp, "auto_inject.json");
                PayloadFingerprintV166.LatestVersionHookForTest = k => k == PayloadKindV166.Hekate ? "6.5.6" : "1.9.1";
                int injectCalls = 0;
                MainWindow.OfflinePayloadInjectHookForTestV166 = p => injectCalls++;
                MainWindow.OfflineRcmReadyOverrideForTestV166 = true;

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);

                // 1. Outdated Hekate .bin -> opens immediately, never auto-injects, flags Outdated & shows Use Latest Instead
                string oldHek = Path.Combine(tmp, "hekate_6.2.2.bin");
                File.WriteAllBytes(oldHek, Encoding.ASCII.GetBytes("hekate_ctcaer_6.2.2_sample_payload"));
                d1 = win.HandleOfflinePayloadDropV166(oldHek);
                WaitUntilV162(d1, () => Convert.ToString(d1.Tag) == "OfflinePayloadInspectorV166:ready");
                var freshLbl = FindByTag(d1.Content as DependencyObject, "PayloadFreshnessLabelV166") as TextBlock;
                var useLatest = FindByTag(d1.Content as DependencyObject, "PayloadUseLatestBtnV166") as Button;
                var prog = FindByTag(d1.Content as DependencyObject, "PayloadFreshnessProgressV166") as ProgressBar;
                var setAuto = FindByTag(d1.Content as DependencyObject, "PayloadSetAutoInjectBtnV166") as Button;
                bool outdatedOk = injectCalls == 0 && freshLbl != null && freshLbl.Text.Contains("Outdated") && freshLbl.Text.Contains("6.5.6")
                    && useLatest != null && useLatest.Visibility == Visibility.Visible && prog != null && prog.Visibility == Visibility.Collapsed;
                if (setAuto != null) setAuto.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool setAutoOk = AutoInjectSettingV159.LoadMode() == AutoInjectPayloadV162.Custom && AutoInjectSettingV159.LoadCustomPath() == oldHek;

                // 2. Oversized .bin (> 126 KB) -> fails size validation & disables Inject Now
                string bigBin = Path.Combine(tmp, "too_big.bin");
                File.WriteAllBytes(bigBin, new byte[140 * 1024]);
                d2 = win.HandleOfflinePayloadDropV166(bigBin); Pump(d2);
                var inj2 = FindByTag(d2.Content as DependencyObject, "PayloadInjectNowBtnV166") as Button;
                bool bigBlocked = win.LastInspectedPayloadForTestV166 != null && !win.LastInspectedPayloadForTestV166.SizeValid && inj2 != null && !inj2.IsEnabled;

                // 3. Unknown custom .bin -> shows honest caution
                string unkBin = Path.Combine(tmp, "mystery.bin");
                File.WriteAllBytes(unkBin, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x11, 0x22, 0x33, 0x44 });
                d3 = win.HandleOfflinePayloadDropV166(unkBin); Pump(d3);
                var det3 = FindByTag(d3.Content as DependencyObject, "PayloadDetectedLabelV166") as TextBlock;
                bool unkWarn = det3 != null && det3.Text.Contains("Unknown custom payload");

                check("35. v1.6.6 Offline RCM .bin drag-and-drop inspector: never auto-injects, validates <= 126 KB size, flags outdated Hekate & reveals Use Latest Instead, cautions on unknown custom .bin, Set as Auto-Inject syncs",
                    outdatedOk && setAutoOk && bigBlocked && unkWarn && injectCalls == 0,
                    "outdated=" + outdatedOk + " setAuto=" + setAutoOk + " bigBlocked=" + bigBlocked + " unkWarn=" + unkWarn + " injectCalls=" + injectCalls);
            }
            catch (Exception ex) { check("35. v1.6.6 Offline RCM payload drop inspector", false, ex.ToString()); }
            finally
            {
                PayloadFingerprintV166.LatestVersionHookForTest = prevHook;
                MainWindow.OfflinePayloadInjectHookForTestV166 = prevInj;
                MainWindow.OfflineRcmReadyOverrideForTestV166 = prevRcm;
                AutoInjectSettingV159.OverridePathForTest = prevAuto;
                if (d1 != null) try { d1.Close(); } catch { }
                if (d2 != null) try { d2.Close(); } catch { }
                if (d3 != null) try { d3.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 36: Unified Troubleshoot Hub & Global Safe Boot Disable All / Exact Restore
        static void TestV166TroubleshootHubAndGlobalSafeBoot(string tmp)
        {
            MainWindow win = null; Window hub = null;
            var prevSnap = GlobalModSafeBootV166.OverrideSnapshotPathForTest;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                Directory.CreateDirectory(tmp);
                string sd = Path.Combine(tmp, "sd");
                GlobalModSafeBootV166.OverrideSnapshotPathForTest = Path.Combine(tmp, "safe_boot_snap.json");
                MainWindow.ToolRootOverrideForTestV1514 = sd;

                // Seed plugins, Smash mods, essential + non-essential sysmodules
                string plug = Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "libtest_plugin.nro");
                WB(plug, 32, 0x11);
                string modA = Path.Combine(sd, "ultimate", "mods", "CoolSkin", "fighter", "mario", "c00", "model.numdlb");
                WB(modA, 16, 0x22);
                string essFtp = Path.Combine(sd, "atmosphere", "contents", "420000000000011B", "flags", "boot2.flag");
                string essPatch = Path.Combine(sd, "atmosphere", "contents", "420000000000000B", "flags", "boot2.flag");
                string nonEss = Path.Combine(sd, "atmosphere", "contents", "4200000000006482", "flags", "boot2.flag");
                WB(essFtp, 1, 0); WB(essPatch, 1, 0); WB(nonEss, 1, 0);

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                hub = win.BuildTroubleshootHubDialogV166();
                Hide(hub); hub.Show(); Pump(hub);
                var tabs = FindByTag(hub.Content as DependencyObject, "TroubleshootTabsV166") as TabControl;
                bool fourTabs = tabs != null && tabs.Items.Count == 4;

                // Disable All (preserving essentials)
                string disMsg = GlobalModSafeBootV166.DisableAll(sd, true, true, true);
                bool disabledOk = !File.Exists(plug)
                    && File.Exists(Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", DisableToggle.PluginDisabledDirName, "libtest_plugin.nro"))
                    && !Directory.Exists(Path.Combine(sd, "ultimate", "mods", "CoolSkin"))
                    && Directory.Exists(Path.Combine(sd, "ultimate", "disabled_mods", "CoolSkin"))
                    && File.Exists(essFtp) && File.Exists(essPatch)
                    && !File.Exists(nonEss) && File.Exists(nonEss + ".disabled")
                    && GlobalModSafeBootV166.HasSnapshot();

                // Restore exact state
                string resMsg = GlobalModSafeBootV166.Restore(sd);
                bool restoredOk = File.Exists(plug)
                    && Directory.Exists(Path.Combine(sd, "ultimate", "mods", "CoolSkin"))
                    && File.Exists(essFtp) && File.Exists(essPatch) && File.Exists(nonEss)
                    && !GlobalModSafeBootV166.HasSnapshot();

                check("36. v1.6.6 Unified Troubleshoot Hub (4 tabs) + Global Safe Boot Disable All Mods (preserving ftpsrv/sys-patch/nx-ovlloader) & exact Restore round-trip",
                    fourTabs && disabledOk && restoredOk,
                    "tabs=" + (tabs != null ? tabs.Items.Count : 0) + " dis=" + disabledOk + " res=" + restoredOk + " | " + disMsg + " | " + resMsg);
            }
            catch (Exception ex) { check("36. v1.6.6 Troubleshoot Hub & Global Safe Boot", false, ex.ToString()); }
            finally
            {
                GlobalModSafeBootV166.OverrideSnapshotPathForTest = prevSnap;
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (hub != null) try { hub.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 37: Single-line brisk marquee/panning header status
        static void TestV166HeaderMarquee(string outDir)
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win);
                win.Width = 1366; win.Height = 768;
                win.Show(); Pump(win);

                var lt = win.LinkTextForTestV1438;
                var hdr = win.HeaderBorderForTestV1437;

                // 1. Short status -> static, no animation
                lt.Text = "SD card connected (F:\\)";
                win.UpdateLayout(); Pump(win);
                win.TickMarqueeForTestV166(0.5);
                bool shortStatic = !win.LinkMarqueeActiveForTestV166 && Math.Abs(win.LinkMarqueeOffsetForTestV166) < 0.01 && lt.TextWrapping == TextWrapping.NoWrap;

                // 2. Very long status -> strictly 1 line, compact header <= 112px, marquee activates and pans horizontally
                lt.Text = "Not connected — make sure the Switch is on the same Wi-Fi network (or mobile hotspot) and ftpsrv is running, or plug in your Switch SD card via Hekate USB Tools";
                win.UpdateLayout(); Pump(win);
                win.TickMarqueeForTestV166(1.0); // finish initial pause
                win.TickMarqueeForTestV166(0.5); // advance briskly
                bool oneLine = lt.TextWrapping == TextWrapping.NoWrap && lt.ActualHeight <= 24.0;
                bool hdrCompact = hdr.ActualHeight <= 112.5;
                bool pans = win.LinkMarqueeActiveForTestV166 && win.LinkMarqueeOffsetForTestV166 > 10.0;

                check("37. v1.6.6 Single-line brisk marquee header status: static when text fits, stays strictly 1 line (<= 112px header at 1366px) and briskly pans horizontally when overflowing",
                    shortStatic && oneLine && hdrCompact && pans,
                    "shortStatic=" + shortStatic + " oneLine=" + oneLine + " ltH=" + lt.ActualHeight.ToString("0.#") + " hdrH=" + hdr.ActualHeight.ToString("0.#") + " active=" + win.LinkMarqueeActiveForTestV166 + " offset=" + win.LinkMarqueeOffsetForTestV166.ToString("0.#"));
            }
            catch (Exception ex) { check("37. v1.6.6 Header marquee", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        // Check 38: ARCropolis Profile / Workspace sync & selector dropdown across Smash tools
        static void TestV166ArcWorkspaceSyncAndDropdown(string tmp)
        {
            MainWindow win = null; Window fsDlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var prevChoice = ArcPresetReader.SelectedChoiceKey;
            try
            {
                Directory.CreateDirectory(tmp);
                string sd = Path.Combine(tmp, "sd");
                MainWindow.ToolRootOverrideForTestV1514 = sd;

                // Seed ModA and ModB with fighter, music, and stage files
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "stream;", "sound", "bgm", "bgm_a01_smb_chijou.nus3audio"), 32, 2);
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "stage", "battlefield", "normal", "model", "m.numdlb"), 16, 3);

                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "fighter", "mario", "model", "body", "c01", "model.numdlb"), 16, 4);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "stream;", "sound", "bgm", "bgm_a02_smb_chika.nus3audio"), 32, 5);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "stage", "end", "normal", "model", "m.numdlb"), 16, 6);

                // Create ARCropolis profile with 2 workspaces:
                // EmptyWS: 0 enabled hashes (empty presets file!)
                // OnlyModB: only ModB enabled
                string profDir = Path.Combine(sd, "ultimate", "arcropolis", "config", "0000000000000001", "0000000000000001");
                Directory.CreateDirectory(profDir);
                File.WriteAllText(Path.Combine(profDir, "workspace_list"), "{\"EmptyWS\":\"empty_presets\",\"OnlyModB\":\"modb_presets\"}", Encoding.UTF8);
                File.WriteAllText(Path.Combine(profDir, "empty_presets"), "", Encoding.UTF8);
                ulong hModB = ArcPresetReader.Hash40("sd:/ultimate/mods/ModB");
                File.WriteAllText(Path.Combine(profDir, "modb_presets"), "[" + hModB.ToString() + "]\n", Encoding.UTF8);
                File.WriteAllText(Path.Combine(profDir, "workspace"), "EmptyWS", Encoding.UTF8);

                var choices = ArcPresetReader.ListChoices(new LocalSdFs(sd));
                var emptyChoice = choices.FirstOrDefault(c => c.Label.Contains("EmptyWS"));
                var modBChoice = choices.FirstOrDefault(c => c.Label.Contains("OnlyModB"));

                // Under EmptyWS (0 mods enabled) -> Fighter Slots, Music, Stage ALL show 0 enabled (NO fallback!)
                var slotsEmpty = FighterSlotsV1514.ScanAll(sd, emptyChoice.Key);
                var musicEmpty = MusicManagerV1514.Scan(sd, emptyChoice.Key);
                var stagesEmpty = StageModManagerV160.Scan(sd, emptyChoice.Key);
                bool emptyZero = slotsEmpty.Count == 2 && slotsEmpty.All(e => !e.Enabled)
                    && musicEmpty.Count == 0
                    && stagesEmpty.Count == 2 && stagesEmpty.All(e => !e.Enabled);

                // Under OnlyModB -> ModB enabled, ModA disabled across all 3
                var slotsB = FighterSlotsV1514.ScanAll(sd, modBChoice.Key);
                var musicB = MusicManagerV1514.Scan(sd, modBChoice.Key);
                var stagesB = StageModManagerV160.Scan(sd, modBChoice.Key);
                bool modBOnly = slotsB.Any(e => e.ModName == "ModB" && e.Enabled) && slotsB.Any(e => e.ModName == "ModA" && !e.Enabled)
                    && musicB.Count == 1 && musicB[0].ModName == "ModB"
                    && stagesB.Any(e => e.ModName == "ModB" && e.Enabled) && stagesB.Any(e => e.ModName == "ModA" && !e.Enabled);

                // Live dropdown inside Fighter Slots dialog
                ArcPresetReader.SelectedChoiceKey = emptyChoice.Key;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                fsDlg = win.BuildFighterSlotsDialogV1514();
                Hide(fsDlg); fsDlg.Show(); WaitReadyV162(fsDlg);
                var arcCombo = FindByTag(fsDlg.Content as DependencyObject, "ArcWorkspaceComboV166") as ComboBox;
                bool comboPresent = arcCombo != null && arcCombo.Items.Count >= 2;
                if (arcCombo != null)
                {
                    for (int i = 0; i < arcCombo.Items.Count; i++)
                    {
                        var ci = arcCombo.Items[i] as ComboBoxItem;
                        if (ci != null && Convert.ToString(ci.Tag) == modBChoice.Key) { arcCombo.SelectedIndex = i; break; }
                    }
                    Pump(fsDlg);
                }
                bool switchedSynced = ArcPresetReader.SelectedChoiceKey == modBChoice.Key;

                check("38. v1.6.6 ARCropolis Profile/Workspace sync across Fighter Slots, Music & Stage Mod Manager (0 enabled = 0 enabled, no fallback) + live ARCropolis dropdown",
                    emptyChoice != null && modBChoice != null && emptyZero && modBOnly && comboPresent && switchedSynced,
                    "emptyZero=" + emptyZero + " modBOnly=" + modBOnly + " combo=" + comboPresent + " synced=" + switchedSynced);
            }
            catch (Exception ex) { check("38. v1.6.6 ARCropolis workspace sync & dropdown", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                ArcPresetReader.SelectedChoiceKey = prevChoice;
                if (fsDlg != null) try { fsDlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 39: Pure C# .bntx decoder (RGBA8, BC1, BC3, BC7 + Tegra X1 deswizzle) & local-first thumbnail extraction
        static void TestV166BntxDecoderAndLocalFirstThumbnails(string tmp)
        {
            var prevCache = BntxDecoderV166.CacheDirOverrideForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache");
                BntxDecoderV166.BntxDecodeCountForTest = 0;

                // 1. RGBA8 (8x8 swizzled, solid bright cyan R=40, G=200, B=240, A=255)
                byte[] rgbaLin = new byte[8 * 8 * 4];
                for (int i = 0; i < 64; i++) { rgbaLin[i * 4 + 0] = 40; rgbaLin[i * 4 + 1] = 200; rgbaLin[i * 4 + 2] = 240; rgbaLin[i * 4 + 3] = 255; }
                byte[] bntxRgba = BntxDecoderV166.BuildSyntheticBntxForTest(8, 8, BntxDecoderV166.FmtRgba8Unorm, rgbaLin, 0, 0);
                bool okRgba = false;
                using (var b = BntxDecoderV166.DecodeBytes(bntxRgba))
                {
                    if (b != null && b.Width == 8 && b.Height == 8)
                    {
                        var px = b.GetPixel(3, 5);
                        okRgba = px.R == 40 && px.G == 200 && px.B == 240 && px.A == 255;
                    }
                }

                // 2. BC1 (8x8 swizzled, solid red c0=0xF800, c1=0x0000, idx=0)
                byte[] bc1Lin = new byte[4 * 8];
                for (int i = 0; i < 4; i++) { BitConverter.GetBytes((ushort)0xF800).CopyTo(bc1Lin, i * 8); }
                byte[] bntxBc1 = BntxDecoderV166.BuildSyntheticBntxForTest(8, 8, BntxDecoderV166.FmtBc1Srgb, bc1Lin, 0, 0);
                bool okBc1 = false;
                using (var b = BntxDecoderV166.DecodeBytes(bntxBc1))
                {
                    if (b != null && b.Width == 8 && b.Height == 8)
                    {
                        var px = b.GetPixel(6, 6);
                        okBc1 = px.R > 240 && px.G < 10 && px.B < 10 && px.A == 255;
                    }
                }

                // 3. BC3 (8x8 swizzled, green c0=0x07E0, alpha=255)
                byte[] bc3Lin = new byte[4 * 16];
                for (int i = 0; i < 4; i++) { bc3Lin[i * 16 + 0] = 255; bc3Lin[i * 16 + 1] = 255; BitConverter.GetBytes((ushort)0x07E0).CopyTo(bc3Lin, i * 16 + 8); }
                byte[] bntxBc3 = BntxDecoderV166.BuildSyntheticBntxForTest(8, 8, BntxDecoderV166.FmtBc3Unorm, bc3Lin, 0, 0);
                bool okBc3 = false;
                using (var b = BntxDecoderV166.DecodeBytes(bntxBc3))
                {
                    if (b != null && b.Width == 8 && b.Height == 8)
                    {
                        var px = b.GetPixel(2, 7);
                        okBc3 = px.G > 240 && px.R < 10 && px.A == 255;
                    }
                }

                // 4. BC7 Mode 6 (1 subset, 7-bit RGBA + 1 p-bit = full 8-bit endpoints; solid blue R=0, G=128, B=255, A=255)
                // Mode 6 prefix = 0b01000000 (bit 6 = 1), followed by R0(7), R1(7), G0(7), G1(7), B0(7), B1(7), A0(7), A1(7), P0(1), P1(1), indices=0
                byte[] bc7Block = new byte[16];
                ulong lo = 0, hi = 0; int bp = 0;
                Action<int, int> put = (val, cnt) => { for (int k = 0; k < cnt; k++) { if (((val >> k) & 1) != 0) { if (bp < 64) lo |= (1UL << bp); else hi |= (1UL << (bp - 64)); } bp++; } };
                put(0x40, 7); // mode 6
                put(0, 7); put(0, 7);       // R0, R1
                put(64, 7); put(64, 7);     // G0, G1 -> ~128
                put(127, 7); put(127, 7);   // B0, B1 -> 255 with P=1
                put(127, 7); put(127, 7);   // A0, A1 -> 255 with P=1
                put(1, 1); put(1, 1);       // P0=1, P1=1
                BitConverter.GetBytes(lo).CopyTo(bc7Block, 0);
                BitConverter.GetBytes(hi).CopyTo(bc7Block, 8);
                byte[] bc7Lin = new byte[4 * 16];
                for (int i = 0; i < 4; i++) Buffer.BlockCopy(bc7Block, 0, bc7Lin, i * 16, 16);
                byte[] bntxBc7 = BntxDecoderV166.BuildSyntheticBntxForTest(8, 8, BntxDecoderV166.FmtBc7Srgb, bc7Lin, 0, 0);
                bool okBc7 = false;
                using (var b = BntxDecoderV166.DecodeBytes(bntxBc7))
                {
                    if (b != null && b.Width == 8 && b.Height == 8)
                    {
                        var px = b.GetPixel(5, 5);
                        okBc7 = px.R < 5 && px.G >= 120 && px.G <= 136 && px.B == 255 && px.A == 255;
                    }
                }

                // 5. Corrupt .bntx returns null gracefully
                bool corruptSafe = BntxDecoderV166.DecodeBytes(new byte[] { 0x42, 0x4E, 0x54, 0x58, 1, 2, 3 }) == null;

                // 6. Local-first priority: chara_1_mario_00.bntx, stage_2_battlefield.bntx, and disk cache hit
                string charaMod = Path.Combine(tmp, "MarioMod");
                string charaBntx = Path.Combine(charaMod, "ui", "replace", "chara", "chara_1", "chara_1_mario_00.bntx");
                Directory.CreateDirectory(Path.GetDirectoryName(charaBntx));
                File.WriteAllBytes(charaBntx, bntxBc7);
                string resolvedChara1 = ModThumbnailsV161.Resolve(charaMod, "MarioMod", false, "mario", "c00");
                int decAfter1 = BntxDecoderV166.BntxDecodeCountForTest;
                string resolvedChara2 = ModThumbnailsV161.Resolve(charaMod, "MarioMod", false, "mario", "c00");
                bool cacheHit = resolvedChara1.Length > 0 && resolvedChara1 == resolvedChara2 && File.Exists(resolvedChara1) && BntxDecoderV166.BntxDecodeCountForTest == decAfter1;

                string stageMod = Path.Combine(tmp, "StageMod");
                string stageBntx = Path.Combine(stageMod, "ui", "replace", "stage", "stage_2", "stage_2_battlefield.bntx");
                Directory.CreateDirectory(Path.GetDirectoryName(stageBntx));
                File.WriteAllBytes(stageBntx, bntxRgba);
                string resolvedStage = ModThumbnailsV161.Resolve(stageMod, "StageMod", true, "battlefield", null);
                bool stageOk = resolvedStage.Length > 0 && File.Exists(resolvedStage);

                // Music mod with bundled .bntx resolves locally via default Resolve(modDir, modName)
                string resolvedMusic = ModThumbnailsV161.Resolve(stageMod, "StageMod");
                bool musicOk = resolvedMusic.Length > 0 && File.Exists(resolvedMusic);

                check("39. v1.6.6 Pure C# .bntx decoder (Tegra X1 deswizzle + RGBA8/BC1/BC3/BC7 + corrupt guard) & local-first thumbnail extraction with PNG disk cache",
                    okRgba && okBc1 && okBc3 && okBc7 && corruptSafe && cacheHit && stageOk && musicOk,
                    "rgba=" + okRgba + " bc1=" + okBc1 + " bc3=" + okBc3 + " bc7=" + okBc7 + " corruptSafe=" + corruptSafe + " cacheHit=" + cacheHit + " stage=" + stageOk + " music=" + musicOk);
            }
            catch (Exception ex) { check("39. v1.6.6 BNTX decoder & local-first thumbnails", false, ex.ToString()); }
            finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache; }
        }
    }
}
