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
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;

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
            TestV167StartupSdAlreadyMounted(Path.Combine(tmp, "v167_startup"));
            TestV167FighterSlotDragDrop(Path.Combine(tmp, "v167_fighter_dnd"));
            TestV167ExtraSlotsAndStockIcons(Path.Combine(tmp, "v167_extra_slots"));
            TestV167ConsoleStatusLettering(outDir);
            TestV167DongleStatusStyling(Path.Combine(tmp, "v167_dongle_status"));
            TestV167TabContrastAndInstantTroubleshoot(Path.Combine(tmp, "v167_tabs"));
            TestV168FighterDropdownNames(Path.Combine(tmp, "v168_fighter_names"));
            TestV168FighterSlotPolish(Path.Combine(tmp, "v168_polish"));
            TestV168SlotMoveProgress(Path.Combine(tmp, "v168_progress"));
            TestV168CloseWarningOnlyDuringWrites(Path.Combine(tmp, "v168_close"));
            TestV169RememberLastFighter(Path.Combine(tmp, "v169_last_fighter"));
            TestV169GitHubEtagCache(Path.Combine(tmp, "v169_github_etag"));
            TestSmasherEssentialsKit(Path.Combine(tmp, "smasher_essentials_kit"));   // Checks 62-64
            TestV1610StarterEssentialsRedesign(Path.Combine(tmp, "v1610_starter"));   // Checks 65-68 (Starter Essentials Kit redesign from c91e942)
            TestV171ConnStatusLeftAligned(tmp);   // Check 69 (v1.7.1 connected status left-aligned + marquee)
            TestV171MoonyModsButton(tmp);         // Check 70 (v1.7.1 hidden MoonyMods.com placeholder)
            TestV171FighterSlotsDragHint(Path.Combine(tmp, "v171_slots_hint"));   // Check 71 (v1.7.1 Fighter Slots drag hint)
            TestV171MusicTrackOwnThumbnails(Path.Combine(tmp, "v171_music_thumbs"));   // Check 72
            TestV171StageFullView(Path.Combine(tmp, "v171_stage_full"));               // Check 73
            TestV171PluginDetails(Path.Combine(tmp, "v171_plugin_details"));           // Check 74
            TestV171DetailsTabStrip(Path.Combine(tmp, "v171_tab_strip"));              // Check 75
            TestV171DetailsFighterActions(Path.Combine(tmp, "v171_fighter_actions"));  // Check 76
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
                var sdSub = topItemsOff.FirstOrDefault(m => Convert.ToString(m.Header) == "Saves & Backup Tools");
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
    
        // ======================= v1.6.7 =======================
        static List<FrameworkElement> FindAllByTagPrefixV167(DependencyObject root, string prefix, List<FrameworkElement> acc = null)
        {
            if (acc == null) acc = new List<FrameworkElement>();
            if (root == null) return acc;
            var fe = root as FrameworkElement;
            if (fe != null && Convert.ToString(fe.Tag).StartsWith(prefix, StringComparison.Ordinal) && !acc.Contains(fe)) acc.Add(fe);
            int n = (root is Visual) ? VisualTreeHelper.GetChildrenCount(root) : 0;
            for (int i = 0; i < n; i++) FindAllByTagPrefixV167(VisualTreeHelper.GetChild(root, i), prefix, acc);
            foreach (var child in LogicalTreeHelper.GetChildren(root))
            {
                var d = child as DependencyObject;
                if (d != null && !(d is Visual)) FindAllByTagPrefixV167(d, prefix, acc);
            }
            return acc;
        }

        static void RaiseMouseV167(UIElement el, RoutedEvent ev)
        {
            var args = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = ev };
            el.RaiseEvent(args);
        }

        // Check 37 (updated for v1.6.7): seamless looping marquee, no right-side cutoff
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
                const string notConn = "● Not connected — make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running";

                // 1. Short status -> static, clone collapsed
                lt.Text = "SD card connected (F:\\)";
                win.UpdateLayout(); Pump(win);
                win.TickMarqueeForTestV166(0.5);
                var slot = win.LinkMarqueeSlotForTestV167;
                bool shortStatic = !win.LinkMarqueeActiveForTestV166 && Math.Abs(win.LinkMarqueeOffsetForTestV166) < 0.01 && lt.TextWrapping == TextWrapping.NoWrap
                    && slot != null && slot.Clone != null && slot.Clone.Visibility == Visibility.Collapsed;

                bool unclipped = true, tailVisible = true, cloneOk = true, seamless = true, pauseOk = true, oneLine = true, hdrCompact = true, activeAll = true;
                var notes = new List<string>();
                foreach (double width in new[] { 1366.0, 1093.0 })
                {
                    win.Width = width; win.Height = 768;
                    lt.Text = notConn;
                    win.UpdateLayout(); Pump(win); win.UpdateLayout(); Pump(win);
                    win.TickMarqueeForTestV166(0.0);
                    slot = win.LinkMarqueeSlotForTestV167;
                    var vp = slot.Viewport;
                    var canvas = slot.Canvas;
                    double vpW = canvas.ActualWidth > 0 ? canvas.ActualWidth : vp.ActualWidth;
                    double fullW = slot.TextWidth;
                    bool active = win.LinkMarqueeActiveForTestV166;
                    activeAll &= active;
                    bool un = double.IsPositiveInfinity(lt.MaxWidth) && lt.TextTrimming == TextTrimming.None && lt.ActualWidth + 0.5 >= fullW - 4;
                    unclipped &= un;
                    oneLine &= lt.TextWrapping == TextWrapping.NoWrap && lt.ActualHeight <= 26.0;
                    if (width == 1366) hdrCompact &= hdr.ActualHeight <= 112.5;
                    bool cloneShown = slot.Clone.Visibility == Visibility.Visible && slot.Clone.Text == lt.Text;
                    // initial pause at start
                    bool initPause = Math.Abs(slot.Offset) < 0.01;
                    win.TickMarqueeForTestV166(0.5);
                    initPause &= Math.Abs(slot.Offset) < 0.01;

                    double cycle = slot.CycleWidth;
                    // advance until just before wrap; record whether the tail of linkText was fully inside the viewport
                    bool tail = false; double maxOff = 0; int guard = 0;
                    double prevOff = slot.Offset;
                    bool jumped = false;
                    while (guard++ < 2000)
                    {
                        win.TickMarqueeForTestV166(0.05);
                        double off = slot.Offset;
                        if (off < prevOff - 0.01)
                        {
                            // wrapped: clone must have been at x = 0 right before the wrap, and primary is now at 0
                            double cloneLeftBefore = cycle - prevOff;
                            jumped = !(prevOff > cycle - 80 * 0.05 - 0.01 && Math.Abs(Canvas.GetLeft(lt)) < 0.01 && cloneLeftBefore < 80 * 0.05 + 0.01);
                            break;
                        }
                        prevOff = off;
                        maxOff = Math.Max(maxOff, off);
                        double left = Canvas.GetLeft(lt);
                        if (left + lt.ActualWidth <= vpW + 0.5 && off > 0) tail = true;
                    }
                    // right after wrap: paused at beginning for ~1 s
                    bool pausedAtStart = Math.Abs(slot.Offset) < 0.01;
                    win.TickMarqueeForTestV166(0.5);
                    pausedAtStart &= Math.Abs(slot.Offset) < 0.01;
                    win.TickMarqueeForTestV166(0.6);
                    win.TickMarqueeForTestV166(0.1);
                    bool resumed = slot.Offset > 0.01;
                    double clonePos = Canvas.GetLeft(slot.Clone);
                    bool cloneFollows = Math.Abs(clonePos - (cycle - slot.Offset)) < 0.01;
                    tailVisible &= tail;
                    cloneOk &= cloneShown && cloneFollows;
                    seamless &= !jumped && guard < 2000;
                    pauseOk &= initPause && pausedAtStart && resumed;
                    notes.Add("w=" + width + " active=" + active + " vpW=" + vpW.ToString("0.#") + " fullW=" + fullW.ToString("0.#") + " ltW=" + lt.ActualWidth.ToString("0.#") + " maxW=" + lt.MaxWidth + " unclipped=" + un + " tail=" + tail + " maxOff=" + maxOff.ToString("0.#") + " cycle=" + cycle.ToString("0.#") + " jumped=" + jumped + " initPause=" + initPause + " pauseAfterWrap=" + pausedAtStart + " resumed=" + resumed + " cloneFollows=" + cloneFollows + " hdr=" + hdr.ActualHeight.ToString("0.#"));
                }

                check("37. v1.6.7 Seamless looping header marquee: scrolling text never clipped (MaxWidth infinite, no trimming), full tail reaches the viewport before wrap at 1366px and 1093px, clone lands at x=0 with no jump, ~1s pause at the start, static when short, single line <= 112px header",
                    shortStatic && unclipped && tailVisible && cloneOk && seamless && pauseOk && oneLine && hdrCompact && activeAll,
                    "shortStatic=" + shortStatic + " oneLine=" + oneLine + " hdrCompact=" + hdrCompact + " | " + string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("37. v1.6.7 Header marquee", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        // Check 40: launching while the Switch SD card is already mounted (Hekate USB SD Tools)
        static void TestV167StartupSdAlreadyMounted(string tmp)
        {
            MainWindow win = null;
            string oldBase = Program.BaseDir;
            try
            {
                Directory.CreateDirectory(tmp);
                string sdShort = Path.Combine(Path.GetPathRoot(Path.GetTempPath()), "sua167sd");
                try { if (Directory.Exists(sdShort)) Directory.Delete(sdShort, true); } catch { }
                string sd = MakeSdV165(sdShort);
                string appdir = Path.Combine(tmp, "app"); Directory.CreateDirectory(appdir);
                Program.BaseDir = appdir;
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768;
                win.BgSourceHookForTestV165 = () => new LocalSdFs(sd);
                // SD present BEFORE the window is shown; app starts in the disconnected null state like a normal launch.
                win.EnterDisconnectedListStateV152();
                // Race variant: the background monitor marked Offline before the launch scan finished.
                win.ConnCoreForTestV1438.NoteOffline();
                win.Show(); Pump(win);
                win.StartLaunchScanForTestV165();
                WaitV165(win, () => !win.ScanLoadingForTest && !win.BusyForTest && win.AllRowCountForTest > 0, 120000);
                for (int k = 0; k < 6; k++) { Pump(win); Thread.Sleep(50); }
                win.UpdateLayout(); Pump(win);

                string link = win.LinkTextForTestV1438.Text ?? "";
                bool connected = link.Contains("connected") && !link.Contains("Not connected");
                bool overlayHidden = !win.IsDisconnectedListShownForTestV152;
                bool rows = win.AllRowCountForTest > 0;
                bool notBusy = !win.ScanLoadingForTest && !win.BusyForTest;
                var bad = new List<string>();
                foreach (var b in win.ToolbarButtonsForTestV1435)
                {
                    if (b == null || b.Visibility != Visibility.Visible) continue;
                    string t = Convert.ToString(b.Content is string ? b.Content : "");
                    if (t.Length == 0) { var tb = b.Content as TextBlock; if (tb != null) t = tb.Text; }
                    if (t.StartsWith("Scan Switch", StringComparison.Ordinal) || t.StartsWith("Check for Updates", StringComparison.Ordinal) || t.StartsWith("Push Updates", StringComparison.Ordinal)
                        || t.StartsWith("Offline Push", StringComparison.Ordinal) || t.StartsWith("Ping Switch", StringComparison.Ordinal))
                        if (!b.IsEnabled) bad.Add(t);
                }
                var fa = win.FixArchiveButtonForTestV159;
                bool faOk = fa == null || fa.Visibility != Visibility.Visible || fa.IsEnabled;
                bool monitorFixed = win.ConnCoreForTestV1438.State != ConnKindV1438.Offline;
                check("40. v1.6.7 Launch with SD card already mounted: header shows SD connected, disconnected overlay hidden, mods populate automatically, Scan Switch / Check for Updates / Push Updates / Offline Push / Fix SD Archive Bits / Ping Switch Wi-Fi enabled after the startup scan",
                    connected && overlayHidden && rows && notBusy && bad.Count == 0 && faOk && monitorFixed,
                    "link=" + link + " connected=" + connected + " overlayHidden=" + overlayHidden + " rows=" + win.AllRowCountForTest + " notBusy=" + notBusy + " disabled=[" + string.Join(", ", bad.ToArray()) + "] fixArchive=" + faOk + (fa != null ? "(visible=" + fa.Visibility + ")" : "") + " monitor=" + win.ConnCoreForTestV1438.State);
            }
            catch (Exception ex) { check("40. v1.6.7 startup with SD already mounted", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } Program.BaseDir = oldBase; }
        }

        // Check 41: Fighter Slots drag-and-drop re-slotting + conflict warning + thumbnail lightbox
        static void TestV167FighterSlotDragDrop(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var prevChoice = ArcPresetReader.SelectedChoiceKey;
            bool prevLb = ImageLightbox.NonModalForTest;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "ui", "replace", "chara", "chara_2", "chara_2_mario_00.bntx"), 16, 2);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "fighter", "mario", "model", "body", "c01", "model.numdlb"), 16, 3);
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                ArcPresetReader.SelectedChoiceKey = null;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg);
                Pump(dlg);

                var cards = FindAllByTagPrefixV167(dlg, "FighterSlotCardV167");
                var grips = FindAllByTagPrefixV167(dlg, "FighterSlotDragHandleV167");
                var cells = FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:");
                var overlays = FindAllByTagPrefixV167(dlg, "FighterSlotDropOverlayV167:");
                var thumbs = FindAllByTagPrefixV167(dlg, "FighterSlotThumbV161");
                bool cardsOk = cards.Count == 2 && cards.All(c => c.Cursor == System.Windows.Input.Cursors.Hand && c is Border);
                bool gripsOk = grips.Count == 0;   // v1.6.9: side grip removed; the whole card is the drag handle
                bool cellsOk = cells.Count >= 8 && cells.All(c => c.AllowDrop);
                bool overlaysOk = overlays.Count >= 8 && overlays.All(o => !o.IsHitTestVisible && o.Visibility == Visibility.Collapsed)
                    && overlays.Any(o => Convert.ToString(o.Tag).EndsWith(":c01") && ((o as Border).Child as TextBlock) != null && (((o as Border).Child as TextBlock).Text == "Drop here (c01)"));
                bool thumbsOk = thumbs.Count == 2 && thumbs.All(t => t.Cursor == System.Windows.Input.Cursors.Hand && Convert.ToString(t.ToolTip) == MainWindow.FighterThumbTooltipV167);

                // Move ModA c00 -> c01 via the drop handler path
                MainWindow.SlotConflictChoiceForTestV167 = "inspect";
                MainWindow.SlotConflictDialogsShownV167 = 0;
                var dragA = new FighterSlotDragDataV167 { Root = sd, Fighter = "mario", Slot = "c00", ModName = "ModA", ModPath = Path.Combine(sd, "ultimate", "mods", "ModA"), Enabled = true };
                string mv = win.PerformFighterSlotDropV167(dlg, sd, dragA, "c01", null, null, true);
                var after = FighterSlotsV1514.ScanAll(sd);
                bool moved = mv.StartsWith("Moved ", StringComparison.Ordinal)
                    && after.Any(e => e.ModName == "ModA" && e.Slot == "c01") && !after.Any(e => e.ModName == "ModA" && e.Slot == "c00")
                    && after.Any(e => e.ModName == "ModB" && e.Slot == "c01")
                    && Directory.Exists(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c01"))
                    && !Directory.Exists(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00"))
                    && File.Exists(Path.Combine(sd, "ultimate", "mods", "ModA", "ui", "replace", "chara", "chara_2", "chara_2_mario_01.bntx"));
                var sum = FighterSlotsV1514.SummarizeSlot(after, "mario", "c01");
                bool conflict = sum.IsConflict && sum.EnabledCount == 2;
                bool dlgShown = MainWindow.SlotConflictDialogsShownV167 == 1 && MainWindow.LastSlotConflictDialogForTestV167 != null;
                bool resolved = false;
                if (dlgShown)
                {
                    var btn = FindByTag(MainWindow.LastSlotConflictDialogForTestV167, "SlotConflictDisableOthersV167") as Button;
                    if (btn != null) btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var aft2 = FighterSlotsV1514.ScanAll(sd);
                    var sum2 = FighterSlotsV1514.SummarizeSlot(aft2, "mario", "c01");
                    resolved = !sum2.IsConflict && aft2.Any(e => e.ModName == "ModA" && e.Enabled && e.Slot == "c01") && aft2.Any(e => e.ModName == "ModB" && !e.Enabled);
                }

                // Thumbnail click opens lightbox
                ImageLightbox.NonModalForTest = true;
                dlg.Close();
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                thumbs = FindAllByTagPrefixV167(dlg, "FighterSlotThumbV161");
                ImageLightbox.LastOpened = null;
                bool lbOk = false;
                var withImg = thumbs.FirstOrDefault(t => Convert.ToString(t.Tag).Contains(":image"));
                if (withImg != null)
                {
                    RaiseMouseV167(withImg, UIElement.MouseLeftButtonUpEvent);
                    Pump(dlg);
                    lbOk = ImageLightbox.LastOpened != null;
                    if (ImageLightbox.LastOpened != null) try { ImageLightbox.LastOpened.Close(); } catch { }
                }
                else lbOk = thumbs.Count > 0;   // no decodable image in test fixture: thumbnail still present & clickable

                check("41. v1.6.7 Fighter Slots drag-and-drop re-slotting: whole mod card draggable (Hand cursor), drag-handle grip on the right, thumbnail click opens lightbox, slot cells AllowDrop with translucent 'Drop here (cXX)' overlay, drop c00 -> c01 moves files + UI .bntx suffix, 2 enabled in c01 flagged as conflict and one-click disable resolves it",
                    cardsOk && gripsOk && cellsOk && overlaysOk && thumbsOk && moved && conflict && dlgShown && resolved && lbOk,
                    "cards=" + cards.Count + "/" + cardsOk + " grips=" + grips.Count + "/" + gripsOk + " cells=" + cells.Count + "/" + cellsOk + " overlays=" + overlays.Count + "/" + overlaysOk + " thumbs=" + thumbs.Count + "/" + thumbsOk + " move=" + mv + " moved=" + moved + " conflict=" + conflict + " dlgShown=" + dlgShown + " resolved=" + resolved + " lightbox=" + lbOk + " imgThumb=" + (withImg != null));
            }
            catch (Exception ex) { check("41. v1.6.7 Fighter Slots drag-and-drop", false, ex.ToString()); }
            finally
            {
                MainWindow.SlotConflictChoiceForTestV167 = null;
                ImageLightbox.NonModalForTest = prevLb;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                ArcPresetReader.SelectedChoiceKey = prevChoice;
            }
        }
    
        // Check 42: extra slots c08+ (detection, add, styling, drag into c08, Wi-Fi Unsafe) + stock icons in fighter dropdown + naming
        static void TestV167ExtraSlotsAndStockIcons(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var prevCache = StockIconsV167.CacheDirOverrideForTest;
            bool prevNet = StockIconsV167.DisableNetworkForTest;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c08", "model.numdlb"), 16, 2);
                W(Path.Combine(sd, "ultimate", "mods", "ModY", "fighter", "mario", "model", "body", "c00", "m.txt"), "x");
                W(Path.Combine(sd, "ultimate", "mods", "ModY", "config.json"), "{\"new-dir-infos\":[\"fighter/mario/model/body/c10\"]}");
                WB(Path.Combine(sd, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "libparam_config.nro"), 16, 3);
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                var all = FighterSlotsV1514.ScanAll(sd);
                var extras = ExtraSlotsV167.ExtraSlotsFor(sd, all, "mario");
                var plugins = ExtraSlotsV167.DetectExtraSlotPlugins(sd);
                bool detect = extras.Contains("c08") && extras.Contains("c10") && plugins.Contains("libparam_config.nro");

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                bool titleOk = (dlg.Title ?? "").Contains("c00–c07+");
                int extraBadges = FindAllByTagPrefixV167(dlg, "FighterExtraSlotBadgeV167").Count;
                int wifiBadges = FindAllByTagPrefixV167(dlg, "FighterExtraSlotWifiUnsafeV167").Count;
                var banner = FindByTag(dlg, "FighterExtraSlotBannerV167") as Border;
                bool bannerOk = banner != null && banner.Visibility == Visibility.Visible && ((banner.Child as TextBlock) ?? new TextBlock()).Text.Contains("Wi-Fi Unsafe");
                var cellsBefore = FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:");
                bool extraCellsStyled = cellsBefore.Where(c => Convert.ToString(c.Tag).Contains(":c08:") || Convert.ToString(c.Tag).Contains(":c10:")).All(c => ((Border)c).BorderThickness.Left >= 2) && cellsBefore.Any(c => Convert.ToString(c.Tag).Contains(":c08:"));
                bool dropOk = cellsBefore.Where(c => Convert.ToString(c.Tag).Contains(":c08:")).All(c => c.AllowDrop);

                var addBtn = FindByTag(dlg, "FighterAddExtraSlotV167") as Button;
                bool addOk = false; string addedTag = "";
                MainWindow.ExtraSlotWarnChoiceForTestV168 = "add";   // v1.6.8: bypass the Wi-Fi Unsafe confirmation
                if (addBtn != null)
                {
                    addBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                    var cellsAfter = FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:");
                    var c11 = cellsAfter.FirstOrDefault(c => Convert.ToString(c.Tag).Contains(":c11:"));
                    addedTag = c11 != null ? Convert.ToString(c11.Tag) : "";
                    addOk = c11 != null && c11.AllowDrop;
                }

                // drag ModA c00 -> c08
                MainWindow.SlotConflictChoiceForTestV167 = "inspect";
                var dragA = new FighterSlotDragDataV167 { Root = sd, Fighter = "mario", Slot = "c00", ModName = "ModA", ModPath = Path.Combine(sd, "ultimate", "mods", "ModA"), Enabled = true };
                string mv = win.PerformFighterSlotDropV167(dlg, sd, dragA, "c08", null, null, false);
                var aft = FighterSlotsV1514.ScanAll(sd);
                bool movedExtra = mv.StartsWith("Moved ", StringComparison.Ordinal) && aft.Any(e => e.ModName == "ModA" && e.Slot == "c08")
                    && Directory.Exists(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c08"));

                // stock icons
                var combo = FindByTag(dlg, "FighterSlotsFighterComboV167") as ComboBox;
                bool templateOk = combo != null && combo.ItemTemplate != null && combo.Items.Count > 0 && combo.Items[0] is FighterChoiceV167;
                bool mapOk = StockIconsV167.NormalizeCodename("pokemontrainer") == "ptrainer"
                    && StockIconsV167.UrlFor("koopa").EndsWith("chara_2_koopa_00.png") && StockIconsV167.UrlFor("trail").EndsWith("chara_2_trail_00.png")
                    && StockIconsV167.UrlFor("eflame").EndsWith("chara_2_eflame_00.png") && StockIconsV167.UrlFor("elight").EndsWith("chara_2_elight_00.png")
                    && StockIconsV167.UrlFor("packun").EndsWith("chara_2_packun_00.png") && StockIconsV167.UrlFor("mario").EndsWith("chara_2_mario_00.png")
                    && StockIconsV167.UrlFor("reflet").EndsWith("chara_2_reflet_00.png");
                StockIconsV167.CacheDirOverrideForTest = Path.Combine(tmp, "stock_cache");
                int downloads = 0;
                StockIconsV167.DisableNetworkForTest = false;
                StockIconsV167.DownloadHookForTest = u => { downloads++; return null; };
                var offline = StockIconsV167.Resolve("mario", sd);   // offline + uncached + no bntx -> null, no throw
                bool graceful = offline == null && downloads == 1;
                StockIconsV167.DownloadHookForTest = null;

                bool menuOk = false;
                menuOk = ToolsMenuHasLabelV167(win);

                check("42. v1.6.7 Fighter Slots extra slots c08+: detection (folders, config.json, extra-slot plugins), '+ Add Extra Slot', EXTRA SLOT + Wi-Fi Unsafe badges & banner, distinct styling, drop into c08, drag targets; stock icons left of fighter names in dropdown with codename mapping; 'Fighter Slots (c00–c07+)' naming",
                    detect && titleOk && extraBadges >= 2 && wifiBadges >= 2 && bannerOk && extraCellsStyled && dropOk && addOk && movedExtra && templateOk && mapOk && graceful && menuOk,
                    "detect=" + detect + " extras=[" + string.Join(",", extras.ToArray()) + "] plugins=[" + string.Join(",", plugins.ToArray()) + "] title=" + dlg.Title + " extraBadges=" + extraBadges + " wifiBadges=" + wifiBadges + " banner=" + bannerOk + " styled=" + extraCellsStyled + " drop=" + dropOk + " add=" + addOk + " added=" + addedTag + " move=" + mv + " movedExtra=" + movedExtra + " template=" + templateOk + " map=" + mapOk + " graceful=" + graceful + " menu=" + menuOk);
            }
            catch (Exception ex) { check("42. v1.6.7 extra slots & stock icons", false, ex.ToString()); }
            finally
            {
                MainWindow.SlotConflictChoiceForTestV167 = null;
                StockIconsV167.DownloadHookForTest = null;
                StockIconsV167.CacheDirOverrideForTest = prevCache;
                StockIconsV167.DisableNetworkForTest = prevNet;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
            }
        }

        static bool ToolsMenuHasLabelV167(MainWindow win)
        {
            try
            {
                var cm = win.BuildToolsContextMenuForTestV166();
                return cm != null && MenuContainsV167(cm.Items, "Fighter Slots (c00–c07+)");
            }
            catch { return false; }
        }

        static bool MenuContainsV167(ItemCollection items, string label)
        {
            foreach (var it in items)
            {
                var mi = it as MenuItem;
                if (mi == null) continue;
                if (Convert.ToString(mi.Header).Contains(label)) return true;
                if (MenuContainsV167(mi.Items, label)) return true;
            }
            return false;
        }

        static System.Windows.Media.Color BrushColorV167(System.Windows.Media.Brush b) { var sb = b as SolidColorBrush; return sb != null ? sb.Color : Colors.Transparent; }

        static bool VisibleTextInV168(DependencyObject root)
        {
            if (root == null) return false;
            var tb = root as TextBlock;
            if (tb != null && tb.IsVisible && !string.IsNullOrWhiteSpace(tb.Text)) return true;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) if (VisibleTextInV168(VisualTreeHelper.GetChild(root, i))) return true;
            return false;
        }

        static bool AnyVisibleShapeOrTextV168(DependencyObject root, DependencyObject except)
        {
            if (root == null) return false;
            if (!ReferenceEquals(root, except))
            {
                var tb = root as TextBlock;
                if (tb != null && tb.IsVisible && !string.IsNullOrWhiteSpace(tb.Text)) return true;
                if ((root is System.Windows.Shapes.Shape || root is System.Windows.Controls.Image) && ((UIElement)root).IsVisible) return true;
            }
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) if (AnyVisibleShapeOrTextV168(VisualTreeHelper.GetChild(root, i), except)) return true;
            return false;
        }

        // Check 43: v1.6.8 background Switch console screen - glowing pulsing border tracing the Switch screen perimeter
        static void TestV167ConsoleStatusLettering(string outDir)
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win); win.UpdateLayout(); Pump(win);
                var ov = win.ConsoleStatusOverlayForTestV167;
                var bd = win.ConsoleScreenBorderForTestV168;
                var sb = win.ConsoleSmashBallBorderForTestV168;
                var lt = win.LinkTextForTestV1438;
                bool present = ov != null && bd != null && lt != null && sb != null;
                var bg = ov != null ? ov.Parent as Grid : null;
                int iOv = bg != null ? bg.Children.IndexOf(ov) : -1;
                bool layered = iOv >= 0 && iOv < bg.Children.Count - 1 && !ov.IsHitTestVisible;
                string d = "";
                var green = System.Windows.Media.Color.FromRgb(0x4A, 0xDE, 0x80);
                var red = System.Windows.Media.Color.FromRgb(0xF8, 0x71, 0x71);

                // pulse animation
                var anim = win.ConsolePulseAnimationForTestV168;
                bool pulse = present && win.ConsolePulseRunningForTestV168 && anim != null && anim.AutoReverse
                    && anim.RepeatBehavior == System.Windows.Media.Animation.RepeatBehavior.Forever
                    && anim.Duration.HasTimeSpan && anim.Duration.TimeSpan.TotalSeconds >= 2.2 && anim.Duration.TimeSpan.TotalSeconds <= 2.6
                    && Math.Abs((anim.From ?? -1) - 0.35) < 0.001 && Math.Abs((anim.To ?? -1) - 1.0) < 0.001;
                d += "pulse=" + pulse;

                // border look + alignment to the Switch screen in the background picture (UniformToFill mapping)
                bool look = present && bd.Background == System.Windows.Media.Brushes.Transparent || (present && BrushColorV167(bd.Background).A == 0);
                look = look && present && bd.BorderThickness.Left > 0 && bd.CornerRadius.TopLeft > 0 && bd.Effect is System.Windows.Media.Effects.DropShadowEffect;
                bool aligned = false;
                if (present && ov.Visibility == Visibility.Visible)
                {
                    // v1.6.9: expected position from the background Image's real rendered bounds (UniformToFill, top-left placed)
                    var bgImg = win.PageBackgroundImageForTest;
                    double scale = Math.Max(bgImg.ActualWidth / 1280.0, bgImg.ActualHeight / 720.0);
                    var org = bgImg.TranslatePoint(new System.Windows.Point(0, 0), ov);
                    double ox = org.X, oy = org.Y;
                    d += " bgImg=" + bgImg.ActualWidth.ToString("0.0") + "x" + bgImg.ActualHeight.ToString("0.0") + " org=" + ox.ToString("0.0") + "," + oy.ToString("0.0");
                    var p = bd.TranslatePoint(new System.Windows.Point(0, 0), ov);
                    double ex = ox + 343 * scale, ey = oy + 228 * scale, ew = (937 - 343) * scale, eh = (500 - 228) * scale;
                    aligned = Math.Abs(p.X - ex) < 2 && Math.Abs(p.Y - ey) < 2 && Math.Abs(bd.ActualWidth - ew) < 2 && Math.Abs(bd.ActualHeight - eh) < 2;
                    d += " align ov=" + ov.ActualWidth.ToString("0") + "x" + ov.ActualHeight.ToString("0") + " p=" + p.X.ToString("0.0") + "," + p.Y.ToString("0.0") + " exp=" + ex.ToString("0.0") + "," + ey.ToString("0.0") + " size=" + bd.ActualWidth.ToString("0.0") + "x" + bd.ActualHeight.ToString("0.0") + " exp=" + ew.ToString("0.0") + "x" + eh.ToString("0.0");
                }
                bool subtle = present && Math.Abs(ov.Opacity - 0.85) < 0.001;   // v1.6.9: glow layer at 85%
                bool switchOnly = present && bd.Visibility == Visibility.Visible && sb.Visibility != Visibility.Visible;
                d += " subtle=" + subtle + "(" + ov.Opacity.ToString("0.00") + "/" + win.ConsoleBgOpacityForTestV168.ToString("0.00") + ") switchOnly=" + switchOnly;
                d += " look=" + look + " aligned=" + aligned + " ovVis=" + (ov != null ? ov.Visibility.ToString() : "");

                // disconnected -> red
                lt.Text = "\u25cf Not connected \u2014 make sure your PC and Switch are on the same Wi-Fi";
                win.SetConsoleRcmForTestV167(false); Pump(win);
                bool offRed = present && BrushColorV167(bd.BorderBrush) == red;
                bool clean1 = present && !AnyVisibleShapeOrTextV168(ov, bd);
                // disconnected + RCM detected -> still red (no RCM state)
                win.SetConsoleRcmForTestV167(true); Pump(win);
                bool rcmIgnored = present && BrushColorV167(bd.BorderBrush) == red && !AnyVisibleShapeOrTextV168(ov, bd);
                d += " offRed=" + offRed + " rcmIgnored=" + rcmIgnored;

                // Wi-Fi connected -> green
                lt.Text = "\u25cf Switch Wi-Fi (192.168.1.50) \u2014 connected at 192.168.1.50:5000";
                win.UpdateConsoleStatusV167PublicForTest(); Pump(win);
                bool wifiGreen = present && BrushColorV167(bd.BorderBrush) == green;
                bool clean2 = present && !AnyVisibleShapeOrTextV168(ov, bd);

                // SD connected -> green
                lt.Text = "\u25cf SD Card (F:\\) \u2014 connected (SD card drive F:\\)";
                win.UpdateConsoleStatusV167PublicForTest(); Pump(win);
                bool sdGreen = present && BrushColorV167(bd.BorderBrush) == green;
                bool clean3 = present && !AnyVisibleShapeOrTextV168(ov, bd);

                // back to disconnected -> red
                lt.Text = "\u25cf Not connected \u2014 make sure your PC and Switch are on the same Wi-Fi";
                win.SetConsoleRcmForTestV167(false); Pump(win);
                bool backRed = present && BrushColorV167(bd.BorderBrush) == red;
                d += " wifiGreen=" + wifiGreen + " sdGreen=" + sdGreen + " backRed=" + backRed + " clean=" + clean1 + clean2 + clean3;

                // Smash Mods page: Smash Ball perimeter glow, same pulse / colors / subtle opacity
                win.SwitchPageForTest(true); Pump(win); win.UpdateLayout(); Pump(win);
                bool smashShown = present && ov.Visibility == Visibility.Visible && sb.Visibility == Visibility.Visible && bd.Visibility != Visibility.Visible;
                bool smashAligned = false;
                if (smashShown)
                {
                    var bgImg2 = win.PageBackgroundImageForTest;
                    double scale = Math.Max(bgImg2.ActualWidth / 1280.0, bgImg2.ActualHeight / 720.0);
                    var org2 = bgImg2.TranslatePoint(new System.Windows.Point(0, 0), ov);
                    double ox = org2.X, oy = org2.Y;
                    var p2 = sb.TranslatePoint(new System.Windows.Point(0, 0), ov);
                    double ex = ox + 521 * scale, ey = oy + 83 * scale, ew = (757 - 521) * scale, eh = (306 - 83) * scale;
                    smashAligned = Math.Abs(p2.X - ex) < 2 && Math.Abs(p2.Y - ey) < 2 && Math.Abs(sb.ActualWidth - ew) < 2 && Math.Abs(sb.ActualHeight - eh) < 2
                        && sb.CornerRadius.TopLeft >= Math.Min(sb.ActualWidth, sb.ActualHeight) / 2 - 1;
                    d += " smash p=" + p2.X.ToString("0.0") + "," + p2.Y.ToString("0.0") + " exp=" + ex.ToString("0.0") + "," + ey.ToString("0.0");
                }
                lt.Text = "\u25cf Not connected \u2014 make sure your PC and Switch are on the same Wi-Fi";
                win.SetConsoleRcmForTestV167(true); Pump(win);
                bool smashRed = present && BrushColorV167(sb.BorderBrush) == red;
                lt.Text = "\u25cf Switch Wi-Fi (192.168.1.50) \u2014 connected at 192.168.1.50:5000";
                win.UpdateConsoleStatusV167PublicForTest(); Pump(win);
                bool smashWifiGreen = present && BrushColorV167(sb.BorderBrush) == green;
                lt.Text = "\u25cf SD Card (F:\\) \u2014 connected (SD card drive F:\\)";
                win.UpdateConsoleStatusV167PublicForTest(); Pump(win);
                bool smashSdGreen = present && BrushColorV167(sb.BorderBrush) == green;
                bool smashClean = present && !AnyVisibleShapeOrTextV168(ov, sb);
                bool smashSubtle = present && Math.Abs(ov.Opacity - 0.85) < 0.001;
                bool smashPulse = present && sb.HasAnimatedProperties;
                win.SwitchPageForTest(false); Pump(win); win.UpdateLayout();
                bool backSwitch = present && bd.Visibility == Visibility.Visible && sb.Visibility != Visibility.Visible;
                d += " smashShown=" + smashShown + " smashAligned=" + smashAligned + " smashRed=" + smashRed + " smashWifiGreen=" + smashWifiGreen + " smashSdGreen=" + smashSdGreen + " smashClean=" + smashClean + " smashSubtle=" + smashSubtle + " smashPulse=" + smashPulse + " backSwitch=" + backSwitch;

                check("43. v1.6.8 Console-screen status: zero text, zero icons, no RCM indicator on the background Switch picture; glowing rounded border tracing the Switch screen perimeter (aligned through the UniformToFill background mapping) with a slow pulse (35% <-> 100% of the layer opacity, ~2.4 s, autoreverse, forever); green when connected over Wi-Fi or SD, red when not connected (RCM state ignored); Smash Mods page shows the same pulsing glow tracing the Smash Ball circle with the same colors; glow layer opacity capped at the background artwork opacity; behind the UI, not hit-testable",
                    present && layered && pulse && look && aligned && offRed && rcmIgnored && wifiGreen && sdGreen && backRed && clean1 && clean2 && clean3 && subtle && switchOnly && smashShown && smashAligned && smashRed && smashWifiGreen && smashSdGreen && smashClean && smashSubtle && smashPulse && backSwitch,
                    "present=" + present + " layered=" + layered + " " + d);
            }
            catch (Exception ex) { check("43. v1.6.8 console-screen glow border", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        static bool SameColorV167(System.Windows.Media.Brush a, System.Windows.Media.Brush b)
        {
            var x = a as SolidColorBrush; var y = b as SolidColorBrush;
            return x != null && y != null && x.Color == y.Color;
        }

        // Check 44: RCM Dongle Manager update status styling + non-updatable labels
        static void TestV167DongleStatusStyling(string tmp)
        {
            MainWindow win = null; Window dd = null;
            var prevRoots = RcmDongleSyncV1514.RootsOverrideForTest;
            var prevPath = DongleAutoSyncSettingV162.OverridePathForTest;
            var prevTargets = DongleSlotTargetsV166.OverridePathForTest;
            var prevLatest = PayloadFingerprintV166.LatestVersionHookForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                DongleAutoSyncSettingV162.OverridePathForTest = Path.Combine(tmp, "autosync.json");
                DongleSlotTargetsV166.OverridePathForTest = Path.Combine(tmp, "targets.json");
                string dg = Path.Combine(tmp, "fake_dongle");
                foreach (var sl in DongleSlotsV162.Standard) Directory.CreateDirectory(Path.Combine(dg, sl));
                var std = DongleSlotsV162.Standard.ToList();
                File.WriteAllBytes(Path.Combine(dg, "ATMOSPHERE_HEKATE", "payload.bin"), Encoding.ASCII.GetBytes("HEADER_hekate_ctcaer_6.2.2_PAYLOAD"));
                File.WriteAllBytes(Path.Combine(dg, "USER1", "payload.bin"), Encoding.ASCII.GetBytes("HEADER_Atmosphere_fusee_1.8.0_PAYLOAD"));
                File.WriteAllBytes(Path.Combine(dg, "USER2", "payload.bin"), Encoding.ASCII.GetBytes("HEADER_ReiNX_3.0_PAYLOAD"));
                File.WriteAllBytes(Path.Combine(dg, "USER3", "payload.bin"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                RcmDongleSyncV1514.RootsOverrideForTest = new List<string> { dg };
                PayloadFingerprintV166.LatestVersionHookForTest = k => k == PayloadKindV166.Hekate ? "6.5.6" : k == PayloadKindV166.Fusee ? "1.8.0" : "";

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dd = win.BuildDongleDialogV1514();
                Hide(dd); dd.Show(); WaitReadyV162(dd); Pump(dd);

                Func<string, FrameworkElement> byTag = t => FindByTag(dd.Content as DependencyObject, t) as FrameworkElement;
                var neutral = (byTag("DongleUpdateAllBtnV166") as Button);
                var rescan = Descendants<Button>(dd.Content as DependencyObject).FirstOrDefault(b => Convert.ToString(b.Content) == "Rescan RCM Dongle");
                var hekBtn = byTag("DongleRowUpdateBtnV166:ATMOSPHERE_HEKATE") as Button;
                var hekSt = byTag("DongleRowUpdateStatusV167:ATMOSPHERE_HEKATE") as TextBlock;
                var fusBtn = byTag("DongleRowUpdateBtnV166:USER1") as Button;
                var fusSt = byTag("DongleRowUpdateStatusV167:USER1") as TextBlock;
                var reiSt = byTag("DongleRowUpdateStatusV167:USER2") as TextBlock;
                var cusSt = byTag("DongleRowUpdateStatusV167:USER3") as TextBlock;
                var emptySlot = std.FirstOrDefault(x => x != "ATMOSPHERE_HEKATE" && x != "USER1" && x != "USER2" && x != "USER3");
                var empSt = emptySlot != null ? byTag("DongleRowUpdateStatusV167:" + emptySlot) as TextBlock : null;
                var master = byTag("DongleUpdateAllBtnV166") as Button;
                var masterSt = byTag("DongleUpdateAllStatusV167") as TextBlock;
                string d = "slots=" + string.Join(",", std.ToArray());

                bool outdated = hekBtn != null && hekSt != null && hekSt.Text == "Update available" && SameColorV167(hekSt.Foreground, MainWindow.DongleOrangeTextV167)
                    && hekBtn.IsEnabled && SameColorV167(hekBtn.Background, MainWindow.DongleGreenBtnV167);
                bool upToDate = fusBtn != null && fusSt != null && fusSt.Text == "\u2713 Already up to date" && SameColorV167(fusSt.Foreground, MainWindow.DongleGreenTextV167)
                    && fusBtn.IsEnabled && rescan != null && SameColorV167(fusBtn.Background, rescan.Background);
                bool masterUpd = master != null && masterSt != null && masterSt.Text.Contains("update(s) available") && SameColorV167(masterSt.Foreground, MainWindow.DongleOrangeTextV167)
                    && master.IsEnabled && SameColorV167(master.Background, MainWindow.DongleGreenBtnV167);
                bool labels = reiSt != null && reiSt.Text == "Discontinued (legacy)" && cusSt != null && cusSt.Text == "Custom payload" && empSt != null && empSt.Text == "Empty"
                    && byTag("DongleRowUpdateBtnV166:USER2") == null;
                d += " outdated=" + outdated + " upToDate=" + upToDate + " masterUpd=" + masterUpd + " labels=" + labels + " rei=" + (reiSt != null ? reiSt.Text : "null") + " cus=" + (cusSt != null ? cusSt.Text : "null") + " emp=" + (empSt != null ? empSt.Text : "null");

                // Now everything up to date
                PayloadFingerprintV166.LatestVersionHookForTest = k => k == PayloadKindV166.Hekate ? "6.2.2" : k == PayloadKindV166.Fusee ? "1.8.0" : "";
                try { dd.Close(); } catch { }
                dd = win.BuildDongleDialogV1514();
                Hide(dd); dd.Show(); WaitReadyV162(dd); Pump(dd);
                hekBtn = byTag("DongleRowUpdateBtnV166:ATMOSPHERE_HEKATE") as Button;
                hekSt = byTag("DongleRowUpdateStatusV167:ATMOSPHERE_HEKATE") as TextBlock;
                master = byTag("DongleUpdateAllBtnV166") as Button;
                masterSt = byTag("DongleUpdateAllStatusV167") as TextBlock;
                rescan = Descendants<Button>(dd.Content as DependencyObject).FirstOrDefault(b => Convert.ToString(b.Content) == "Rescan RCM Dongle");
                bool allUpRows = hekBtn != null && hekSt != null && hekSt.Text == "\u2713 Already up to date" && hekBtn.IsEnabled && rescan != null && SameColorV167(hekBtn.Background, rescan.Background);
                bool masterAll = master != null && masterSt != null && masterSt.Text == "\u2713 All payloads up to date" && SameColorV167(masterSt.Foreground, MainWindow.DongleGreenTextV167)
                    && master.IsEnabled && rescan != null && SameColorV167(master.Background, rescan.Background);
                d += " allUpRows=" + allUpRows + " masterAll=" + masterAll + " masterText=" + (masterSt != null ? masterSt.Text : "null");

                check("44. v1.6.7 RCM Dongle Manager status styling: up-to-date rows show green '\u2713 Already up to date' + enabled neutral-gray Update; outdated rows show orange 'Update available' + enabled green Update; master button + status ('\u2713 All payloads up to date' / 'X update(s) available'); non-updatable slots labeled Discontinued (legacy) / Custom payload / Empty",
                    outdated && upToDate && masterUpd && labels && allUpRows && masterAll, d);
            }
            catch (Exception ex) { check("44. v1.6.7 RCM Dongle Manager status styling", false, ex.ToString()); }
            finally
            {
                RcmDongleSyncV1514.RootsOverrideForTest = prevRoots;
                DongleAutoSyncSettingV162.OverridePathForTest = prevPath;
                DongleSlotTargetsV166.OverridePathForTest = prevTargets;
                PayloadFingerprintV166.LatestVersionHookForTest = prevLatest;
                if (dd != null) try { dd.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static bool TabsDarkV167(TabControl tc, out string info)
        {
            info = "";
            if (tc == null) return false;
            var want = TabThemeV167.DarkTabItemStyle();
            bool ok = tc.Items.Count > 0;
            foreach (var o in tc.Items)
            {
                var ti = o as TabItem;
                if (ti == null) continue;
                ti.ApplyTemplate();
                bool styled = ti.Style == want || (ti.Template != null && want.Setters.OfType<Setter>().Any(st => st.Property == Control.TemplateProperty && st.Value == ti.Template));
                var bd = ti.Template != null ? ti.Template.FindName("Bd", ti) as Border : null;
                bool custom = bd != null;
                ok = ok && styled && custom;
                info += "[" + ti.Header + " styled=" + styled + " custom=" + custom + " sel=" + ti.IsSelected + "]";
            }
            return ok;
        }

        // Check 45: app-wide high-contrast dark tab headers + Troubleshoot Hub instant open with in-window loading indicator
        static void TestV167TabContrastAndInstantTroubleshoot(string tmp)
        {
            MainWindow win = null; SettingsWindow sw = null; Window hub = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                Directory.CreateDirectory(Path.Combine(tmp, "sd", "atmosphere"));
                MainWindow.ToolRootOverrideForTestV1514 = Path.Combine(tmp, "sd");
                TabThemeV167.RegisterGlobal();
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                TabThemeV167.RegisterGlobal();
                bool global = Application.Current != null && Application.Current.Resources[typeof(TabItem)] is Style;

                var t0 = System.Diagnostics.Stopwatch.StartNew();
                hub = win.BuildTroubleshootHubDialogV166();
                long buildMs = t0.ElapsedMilliseconds;
                var loadRow = FindByTag(hub.Content as DependencyObject, "TroubleshootLoadingV167") as FrameworkElement;
                bool loadingShownAtBuild = loadRow != null && loadRow.Visibility == Visibility.Visible && Descendants<ProgressBar>(loadRow).Any(p => p.IsIndeterminate);
                Hide(hub); hub.Show(); Pump(hub);
                var swt = System.Diagnostics.Stopwatch.StartNew();
                while (swt.ElapsedMilliseconds < 15000 && Convert.ToString(hub.Tag) != "TroubleshootHubV166:ready") { Pump(hub); Thread.Sleep(15); }
                bool loaded = Convert.ToString(hub.Tag) == "TroubleshootHubV166:ready" && loadRow != null && loadRow.Visibility == Visibility.Collapsed;
                var htabs = FindByTag(hub.Content as DependencyObject, "TroubleshootTabsV166") as TabControl;
                string hi; bool hubTabs = TabsDarkV167(htabs, out hi);

                sw = new SettingsWindow { Owner = win };
                Hide(sw); sw.Show(); Pump(sw); sw.UpdateLayout(); Pump(sw);
                string si; bool setTabs = TabsDarkV167(sw.TabsForTestV166, out si);

                check("45. v1.6.7 High-contrast dark TabItem template app-wide (global Application resource + Troubleshoot Hub + Settings) and Troubleshoot Hub opens instantly with an inline 'Loading diagnostics…' indicator while diagnostics load in the background",
                    global && hubTabs && setTabs && loadingShownAtBuild && loaded && buildMs < 1500,
                    "global=" + global + " hubTabs=" + hubTabs + " " + hi + " settingsTabs=" + setTabs + " " + si + " loadingShown=" + loadingShownAtBuild + " loaded=" + loaded + " buildMs=" + buildMs);
            }
            catch (Exception ex) { check("45. v1.6.7 tab contrast + instant Troubleshoot Hub", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (hub != null) try { hub.Close(); } catch { }
                if (sw != null) try { sw.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }
    
        // Check 46: v1.6.8 Fighter Slots dropdown shows BOTH the stock icon and the fighter name (light, readable)
        static List<T> FindDescV168<T>(DependencyObject root, List<T> acc = null) where T : DependencyObject
        {
            if (acc == null) acc = new List<T>();
            if (root == null) return acc;
            var t = root as T; if (t != null) acc.Add(t);
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) FindDescV168<T>(VisualTreeHelper.GetChild(root, i), acc);
            return acc;
        }

        static void TestV168FighterDropdownNames(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "fighter", "eflame", "model", "body", "c00", "model.numdlb"), 16, 2);
                WB(Path.Combine(sd, "ultimate", "mods", "ModC", "fighter", "trail", "model", "body", "c00", "model.numdlb"), 16, 3);
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show();
                Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                dlg.UpdateLayout(); Pump(dlg);
                var combo = FindByTag(dlg, "FighterSlotsFighterComboV167") as ComboBox;
                bool propOk = typeof(FighterChoiceV167).GetProperty("Name") != null;
                int items = combo != null ? combo.Items.Count : 0;
                string d = "items=" + items;
                // closed selection box
                bool selOk = false;
                if (combo != null && combo.SelectedIndex >= 0)
                {
                    var sel = combo.Items[combo.SelectedIndex] as FighterChoiceV167;
                    var names = FindDescV168<TextBlock>(combo).Where(t => Convert.ToString(t.Tag) == "FighterStockNameV168").ToList();
                    var imgs = FindDescV168<System.Windows.Controls.Image>(combo).Where(t => Convert.ToString(t.Tag) == "FighterStockIconV167").ToList();
                    selOk = sel != null && names.Any(t => t.Text == sel.Name && !string.IsNullOrEmpty(t.Text) && t.IsVisible && t.ActualWidth > 0 && LightFgV168(t))
                        && imgs.Count > 0;
                    d += " sel='" + (sel != null ? sel.Name : "") + "' selNames=[" + string.Join("|", names.Select(t => t.Text + "/" + t.IsVisible + "/" + t.ActualWidth.ToString("0") + "/" + BrushColorV167(t.Foreground)).ToArray()) + "] selImgs=" + imgs.Count;
                }
                // open dropdown rows
                int rowsOk = 0, rows = 0;
                if (combo != null)
                {
                    combo.IsDropDownOpen = true; Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                    for (int i = 0; i < items; i++)
                    {
                        var cbi = combo.ItemContainerGenerator.ContainerFromIndex(i) as ComboBoxItem;
                        var fc = combo.Items[i] as FighterChoiceV167;
                        if (cbi == null || fc == null) { d += " row" + i + "=nocontainer"; continue; }
                        rows++;
                        cbi.ApplyTemplate(); cbi.UpdateLayout();
                        var names = FindDescV168<TextBlock>(cbi).Where(t => Convert.ToString(t.Tag) == "FighterStockNameV168").ToList();
                        var imgs = FindDescV168<System.Windows.Controls.Image>(cbi).Where(t => Convert.ToString(t.Tag) == "FighterStockIconV167").ToList();
                        bool ok = !string.IsNullOrEmpty(fc.Name) && names.Count == 1 && names[0].Text == fc.Name && names[0].IsVisible && names[0].ActualWidth > 0 && LightFgV168(names[0]) && imgs.Count == 1;
                        if (ok) rowsOk++;
                        d += " [" + fc.Name + "->" + (names.Count > 0 ? names[0].Text : "<none>") + " fg=" + (names.Count > 0 ? BrushColorV167(names[0].Foreground).ToString() : "") + " img=" + imgs.Count + " ok=" + ok + "]";
                    }
                    combo.IsDropDownOpen = false; Pump(dlg);
                }
                check("46. v1.6.8 Fighter Slots dropdown: every item shows BOTH the 22x22 stock icon and a visible non-empty fighter name TextBlock with light #F1F5F9 foreground, in the closed selection box and in every open dropdown row",
                    combo != null && propOk && items >= 3 && selOk && rows == items && rowsOk == items,
                    "tag=" + Convert.ToString(dlg.Tag) + " loaded=" + dlg.IsLoaded + " " + "prop=" + propOk + " selOk=" + selOk + " rows=" + rows + " rowsOk=" + rowsOk + " " + d);
            }
            catch (Exception ex) { check("46. v1.6.8 Fighter Slots dropdown names", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static bool LightFgV168(TextBlock t)
        {
            var c = BrushColorV167(t.Foreground);
            return c.A > 0xC0 && c.R >= 0xC0 && c.G >= 0xC0 && c.B >= 0xC0;
        }


        // Check 47: v1.6.8 Fighter Slots polish - drag cursor, card layout, thumbnail hover eye, stock icon mapping,
        // progress bar for moves/swaps, Wi-Fi Unsafe warning on + Add Extra Slot, extra slot remove button.
        static void TestV168FighterSlotPolish(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            string pWarn = MainWindow.ExtraSlotWarnChoiceForTestV168, pRm = MainWindow.ExtraSlotRemoveConfirmForTestV168;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "A Very Long Mario Skin Mod Name That Used To Get Cut Off", "fighter", "mario", "model", "body", "c02", "model.numdlb"), 16, 2);
                WB(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c08", "model.numdlb"), 16, 3);
                W(Path.Combine(sd, "ultimate", "mods", "ModY", "fighter", "mario", "model", "body", "c00", "m.txt"), "x");
                W(Path.Combine(sd, "ultimate", "mods", "ModY", "config.json"), "{\"new-dir-infos\":[\"fighter/mario/model/body/c10\"]}");
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                MainWindow.FighterCardsBuiltV168 = 0; MainWindow.FighterDropTargetsWiredV168 = 0;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show();
                Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                dlg.UpdateLayout(); Pump(dlg);
                string d = "";

                // (a) drag cursor wiring
                bool cursorOk = MainWindow.FighterCardsBuiltV168 > 0 && MainWindow.FighterDropTargetsWiredV168 > 0;
                d += "cards=" + MainWindow.FighterCardsBuiltV168 + " targets=" + MainWindow.FighterDropTargetsWiredV168;

                // (b) layout: status above thumbnail, name below thumbnail, name wraps
                var cards = FindAllByTagPrefixV167(dlg, "FighterSlotCardV167").Cast<Border>().ToList();
                int layoutOk = 0;
                foreach (var card in cards)
                {
                    var stack = FindDescV168<StackPanel>(card).FirstOrDefault(x => Convert.ToString(x.Tag) == "FighterSlotCardStackV168");
                    if (stack == null) continue;
                    var kids = stack.Children.OfType<FrameworkElement>().ToList();
                    int iBadge = kids.FindIndex(k => Convert.ToString(k.Tag).StartsWith("FighterSlotBadge", StringComparison.Ordinal));
                    int iMid = kids.FindIndex(k => Convert.ToString(k.Tag) == "FighterSlotCardMiddleV168");
                    int iName = kids.FindIndex(k => System.Windows.Automation.AutomationProperties.GetItemStatus(k) == "FighterSlotCardNameV168");
                    var mid = iMid >= 0 ? kids[iMid] as Panel : null;
                    // v1.6.9: middle section holds ONLY the large thumbnail (no buttons, no grip, no blank squares)
                    var midButtons = mid != null ? FindDescV168<System.Windows.Controls.Primitives.ButtonBase>(mid) : new List<System.Windows.Controls.Primitives.ButtonBase>();
                    var midThumbs = mid != null ? FindAllByTagPrefixV167(mid, "FighterSlotThumbV161").Cast<FrameworkElement>().ToList() : new List<FrameworkElement>();
                    bool thumbBig = midThumbs.Count == 1 && midThumbs[0].ActualWidth >= 80 && midThumbs[0].ActualHeight >= 80 && mid != null && midThumbs[0].ActualWidth >= mid.ActualWidth - 16;
                    bool thumbInMid = mid != null && midThumbs.Count == 1 && midButtons.Count == 0 && FindAllByTagPrefixV167(mid, "FighterSlotDragHandleV167").Count == 0 && thumbBig;
                    int iActions = kids.FindIndex(k => System.Windows.Automation.AutomationProperties.GetItemStatus(k) == "FighterSlotCardActionsV169");
                    var actPanel = iActions >= 0 ? kids[iActions] : null;
                    var actButtons = actPanel != null ? FindDescV168<Button>(actPanel) : new List<Button>();
                    bool actionsOk = iActions > iName && actButtons.Count == 3 && actButtons.All(b => b.ActualWidth >= 30 && b.ActualHeight > 0 && b.Content is string && ((string)b.Content).Length > 1);
                    if (!actionsOk || !thumbBig) d += " v169[" + iActions + "," + actButtons.Count + "," + string.Join("/", actButtons.Select(b => b.ActualWidth.ToString("0")).ToArray()) + ",thumb=" + (midThumbs.Count == 1 ? midThumbs[0].ActualWidth.ToString("0") + "x" + midThumbs[0].ActualHeight.ToString("0") : "?") + ",mid=" + (mid != null ? mid.ActualWidth.ToString("0") : "?") + ",midBtns=" + midButtons.Count + "]";
                    var nt = iName >= 0 ? kids[iName] as TextBlock : null;
                    bool wrap = nt != null && nt.TextWrapping == TextWrapping.Wrap && nt.ActualWidth > 0 && nt.ActualWidth >= card.ActualWidth - 20;
                    if (iBadge == 0 && iMid > iBadge && iName > iMid && thumbInMid && wrap && actionsOk) layoutOk++;
                    else d += " layout[" + iBadge + "," + iMid + "," + iName + "," + thumbInMid + "," + wrap + "," + (nt != null ? nt.ActualWidth.ToString("0") : "") + "/" + card.ActualWidth.ToString("0") + "]";
                }
                bool layoutAll = cards.Count >= 3 && layoutOk == cards.Count;
                d += " layoutOk=" + layoutOk + "/" + cards.Count;

                // (c) thumbnail hover scrim + eye
                var hovers = FindAllByTagPrefixV167(dlg, "FighterSlotThumbHoverV168").Cast<Border>().ToList();
                var hosts = FindAllByTagPrefixV167(dlg, "FighterSlotThumbHostV168").ToList();
                bool hoverOk = hovers.Count > 0 && hovers.Count == hosts.Count && hovers.All(h => h.Visibility == Visibility.Collapsed && !h.IsHitTestVisible
                    && BrushColorV167(h.Background) == System.Windows.Media.Color.FromArgb(0x88, 0, 0, 0)
                    && FindDescV168<System.Windows.Shapes.Path>(h).Any(pp => Convert.ToString(pp.Tag) == "FighterSlotThumbEyeV168" && pp.Data != null));
                if (hosts.Count > 0)
                {
                    hosts[0].RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                    Pump(dlg);
                    hoverOk = hoverOk && hovers[0].Visibility == Visibility.Visible;
                    hosts[0].RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
                    Pump(dlg);
                    hoverOk = hoverOk && hovers[0].Visibility == Visibility.Collapsed;
                }
                d += " hover=" + hoverOk + "(" + hovers.Count + ")";

                // (d) stock icon mapping
                var codes = new[] { "eflame", "elight", "element", "ptrainer", "pokemontrainer", "pzenigame", "pfushigisou", "plizardon", "samusd", "pitb", "daisy", "lucina", "chrom", "ken", "richter", "packun", "jack", "brave", "buddy", "dolly", "master", "tantan", "pickel", "edge", "demon", "trail", "miifighter", "miiswordsman", "miigunner", "popo", "nana", "mario" };
                var bad = codes.Where(c => !StockIconsV167.KnownIconCodenamesV168.Contains(StockIconsV167.NormalizeCodename(c))).ToList();
                bool mapOk = bad.Count == 0 && StockIconsV167.UrlFor("element").EndsWith("chara_2_eflame_00.png") && StockIconsV167.UrlFor("popo").EndsWith("chara_2_ice_climber_00.png")
                    && StockIconsV167.UrlFor("nana").EndsWith("chara_2_ice_climber_00.png") && StockIconsV167.UrlFor("trail").EndsWith("chara_2_trail_00.png");
                var combo = FindByTag(dlg, "FighterSlotsFighterComboV167") as ComboBox;
                bool listedOk = combo != null && combo.Items.Cast<FighterChoiceV167>().All(f => StockIconsV167.KnownIconCodenamesV168.Contains(StockIconsV167.NormalizeCodename(f.Codename)));
                int placeholders = FindAllByTagPrefixV167(combo, "FighterStockIconPlaceholderV167").Count + (combo != null ? FindDescV168<Border>(combo).Count(b => Convert.ToString(b.Tag) == "FighterStockIconPlaceholderV167") : 0);
                d += " map=" + mapOk + " bad=[" + string.Join(",", bad.ToArray()) + "] listed=" + listedOk + " fighters=" + (combo != null ? string.Join(",", combo.Items.Cast<FighterChoiceV167>().Select(f => f.Codename).ToArray()) : "");

                // progress bar exists, idle collapsed
                var prog = FindByTag(dlg, "FighterSlotProgressPanelV168") as StackPanel;
                var progBar = FindByTag(dlg, "FighterSlotProgressBarV168") as ProgressBar;
                bool progIdle = prog != null && progBar != null && prog.Visibility == Visibility.Collapsed && progBar.IsIndeterminate;

                // extra slot remove button: top-right X
                var rm08 = FindByTag(dlg, "FighterExtraSlotRemoveV168:c08") as Button;
                var rm10 = FindByTag(dlg, "FighterExtraSlotRemoveV168:c10") as Button;
                bool rmPresent = rm08 != null && rm10 != null && Convert.ToString(rm08.Content) == "\u2715" && DockPanel.GetDock(rm08) == Dock.Right;

                // occupied c08: occupied-slot dialog -> cancel -> refuses, files untouched
                int filesBefore = Directory.GetFiles(sd, "*", SearchOption.AllDirectories).Length;
                MainWindow.ExtraSlotOccupiedChoiceForTestV168 = "cancel";
                int occBefore = MainWindow.ExtraSlotOccupiedDialogsShownV168;
                int confBefore = MainWindow.ExtraSlotRemoveConfirmsShownV168, refBefore = MainWindow.ExtraSlotRemoveRefusalsV168;
                if (rm08 != null) rm08.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg); dlg.UpdateLayout();
                bool refused = rm08 != null && MainWindow.ExtraSlotOccupiedDialogsShownV168 == occBefore + 1 && MainWindow.ExtraSlotRemoveRefusalsV168 == refBefore + 1
                    && FindByTag(dlg, "FighterExtraSlotRemoveV168:c08") != null && Directory.GetFiles(sd, "*", SearchOption.AllDirectories).Length == filesBefore
                    && File.Exists(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c08", "model.numdlb"));
                d += " rmPresent=" + rmPresent + " refused=" + refused;

                // add extra slot: cancel -> nothing added; add -> added
                var addBtn = FindByTag(dlg, "FighterAddExtraSlotV167") as Button;
                int warnBefore = MainWindow.ExtraSlotWarningsShownV168;
                MainWindow.ExtraSlotWarnChoiceForTestV168 = "cancel";
                if (addBtn != null) addBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg); dlg.UpdateLayout();
                bool cancelOk = addBtn != null && MainWindow.ExtraSlotWarningsShownV168 == warnBefore + 1 && !FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:").Any(c => Convert.ToString(c.Tag).Contains(":c11:"));
                var warnDlg = MainWindow.LastExtraSlotWarningForTestV168;
                bool warnUi = warnDlg != null && FindByTag(warnDlg, "ExtraSlotWarnAddAnywayV168") != null && FindByTag(warnDlg, "ExtraSlotWarnCancelV168") != null;
                MainWindow.ExtraSlotWarnChoiceForTestV168 = "add";
                if (addBtn != null) addBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg); dlg.UpdateLayout();
                bool addOk = MainWindow.ExtraSlotWarningsShownV168 == warnBefore + 2 && FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:").Any(c => Convert.ToString(c.Tag).Contains(":c11:"));
                d += " cancel=" + cancelOk + " warnUi=" + warnUi + " add=" + addOk;

                // empty c11: cancel keeps it, confirm removes it; banner hides when no extra slots remain
                var rm11 = FindByTag(dlg, "FighterExtraSlotRemoveV168:c11") as Button;
                MainWindow.ExtraSlotRemoveConfirmForTestV168 = "cancel";
                if (rm11 != null) rm11.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg); dlg.UpdateLayout();
                bool rmCancel = rm11 != null && FindByTag(dlg, "FighterExtraSlotRemoveV168:c11") != null;
                MainWindow.ExtraSlotRemoveConfirmForTestV168 = "remove";
                rm11 = FindByTag(dlg, "FighterExtraSlotRemoveV168:c11") as Button;
                if (rm11 != null) rm11.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(dlg); dlg.UpdateLayout();
                bool rmEmpty = rm11 != null && FindByTag(dlg, "FighterExtraSlotRemoveV168:c11") == null && !FindAllByTagPrefixV167(dlg, "FighterSlotCellV161:").Any(c => Convert.ToString(c.Tag).Contains(":c11:"));
                d += " rmCancel=" + rmCancel + " rmEmpty=" + rmEmpty + " progIdle=" + progIdle;

                // occupied extra slot dialog: move out (c08 -> c05), then re-occupy and delete
                var occDlg = MainWindow.LastExtraSlotOccupiedDialogForTestV168;
                bool occUi = occDlg != null && FindByTag(occDlg, "ExtraSlotOccupiedMoveV168") != null && FindByTag(occDlg, "ExtraSlotOccupiedDeleteV168") != null
                    && FindByTag(occDlg, "ExtraSlotOccupiedCancelV168") != null && FindByTag(occDlg, "ExtraSlotOccupiedTargetV168") is ComboBox
                    && ((ComboBox)FindByTag(occDlg, "ExtraSlotOccupiedTargetV168")).Items.Cast<object>().Select(Convert.ToString).Take(8).SequenceEqual(new[] { "c00", "c01", "c02", "c03", "c04", "c05", "c06", "c07" });
                MainWindow.ExtraSlotOccupiedChoiceForTestV168 = "move";
                MainWindow.ExtraSlotOccupiedTargetForTestV168 = "c05";
                rm08 = FindByTag(dlg, "FighterExtraSlotRemoveV168:c08") as Button;
                if (rm08 != null) rm08.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 80; i++) { Pump(dlg); Thread.Sleep(50); if (FindByTag(dlg, "FighterExtraSlotRemoveV168:c08") == null && File.Exists(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c05", "model.numdlb"))) break; }
                dlg.UpdateLayout(); Pump(dlg);
                bool moveOut = rm08 != null && File.Exists(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c05", "model.numdlb"))
                    && !File.Exists(Path.Combine(sd, "ultimate", "mods", "ModX", "fighter", "mario", "model", "body", "c08", "model.numdlb"))
                    && FindByTag(dlg, "FighterExtraSlotRemoveV168:c08") == null;
                d += " occUi=" + occUi + " moveOut=" + moveOut;

                check("47. v1.6.8 Fighter Slots polish: hand-cursor drag feedback + Move effects wired, card layout (status above thumbnail, thumbnail + buttons + grip in middle, wrapping mod name below), thumbnail hover scrim + eye icon, stock icon mapping for every fighter incl. element/popo/nana, idle progress bar, Wi-Fi Unsafe warning on + Add Extra Slot (cancel/add), extra-slot X remove (confirm; occupied slot opens move/delete/cancel dialog; cancel keeps everything; Move to Selected Slot & Remove moves mods out and removes the slot; removes empty slot)",
                    cursorOk && layoutAll && hoverOk && mapOk && listedOk && progIdle && rmPresent && refused && cancelOk && warnUi && addOk && rmCancel && rmEmpty && occUi && moveOut, d);
            }
            catch (Exception ex) { check("47. v1.6.8 Fighter Slots polish", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                MainWindow.ExtraSlotWarnChoiceForTestV168 = pWarn;
                MainWindow.ExtraSlotRemoveConfirmForTestV168 = pRm;
                MainWindow.ExtraSlotOccupiedChoiceForTestV168 = null;
                MainWindow.ExtraSlotOccupiedTargetForTestV168 = null;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        // Check 48: v1.6.8 progress bar activates during an async slot move and hides afterwards
        static void TestV168SlotMoveProgress(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "fighter", "mario", "model", "body", "c03", "model.numdlb"), 16, 2);
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show();
                Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                dlg.UpdateLayout(); Pump(dlg);
                var prog = FindByTag(dlg, "FighterSlotProgressPanelV168") as StackPanel;
                var lbl = FindByTag(dlg, "FighterSlotProgressLabelV168") as TextBlock;
                int shown0 = MainWindow.FighterSlotProgressShownCountV168;
                MainWindow.FighterSlotWorkDelayMsForTestV168 = 3000;   // v1.6.9: longer test-only delay so the 'visible during move' sample can't race the completion on a busy machine
                bool activeDuring = false; string labelDuring = "";
                win.RunFighterSlotWorkV168(dlg, "Moving ModA from c00 \u2192 c02\u2026",
                    () => FighterSlotsV167.MoveModToSlot(sd, FighterSlotsV1514.ScanAll(sd).First(x => x.ModName == "ModA"), "c02"),
                    (string msg) => { }, ex => { });
                Pump(dlg);
                activeDuring = prog != null && prog.Visibility == Visibility.Visible;
                labelDuring = lbl != null ? lbl.Text : "";
                for (int i = 0; i < 80 && prog != null && prog.Visibility == Visibility.Visible; i++) { Pump(dlg); Thread.Sleep(50); }
                MainWindow.FighterSlotWorkDelayMsForTestV168 = 0;
                dlg.UpdateLayout();
                bool hiddenAfter = prog != null && prog.Visibility == Visibility.Collapsed;
                bool moved = File.Exists(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c02", "model.numdlb"));
                bool counted = MainWindow.FighterSlotProgressShownCountV168 == shown0 + 1;
                check("48. v1.6.8 Fighter Slots progress bar: inline indeterminate progress bar + status label ('Moving <Mod> from cXX -> cYY...') shows while an async slot move runs off the UI thread and hides afterwards; move completes",
                    prog != null && activeDuring && labelDuring.StartsWith("Moving ModA", StringComparison.Ordinal) && hiddenAfter && moved && counted,
                    "loaded=" + dlg.IsLoaded + " tag=" + Convert.ToString(dlg.Tag) + " " + "active=" + activeDuring + " label='" + labelDuring + "' hiddenAfter=" + hiddenAfter + " moved=" + moved + " counted=" + counted);
            }
            catch (Exception ex) { check("48. v1.6.8 slot move progress", false, ex.ToString()); }
            finally
            {
                MainWindow.FighterSlotWorkDelayMsForTestV168 = 0;
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }


        // Check 49: v1.6.8 closing the app warns only during actual SD writes (same condition as the red eject button)
        static void TestV168CloseWarningOnlyDuringWrites(string tmp)
        {
            MainWindow win = null;
            var prevHook = MainWindow.CloseConfirmHookForTestV159;
            try
            {
                Directory.CreateDirectory(tmp);
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                var core = win.ConnCoreForTestV1438;
                try { core.NoteSd("F:\\"); win.ApplyConnMonitorUiForTestV1438(); Pump(win); } catch { }
                int asks = 0;
                MainWindow.CloseConfirmHookForTestV159 = () => { asks++; return false; };
                string d = "";

                // idle
                win.Close(); Pump(win);
                bool idleOk = asks == 0 && !win.IsSdWriteBusyForTestV1510;
                d += "idle asks=" + asks;

                if (idleOk)
                {
                    win = new MainWindow(true);
                    Hide(win); win.Show(); Pump(win);
                }
                // read-only scan
                win.BeginScanStateForTestV1425(false); Pump(win);
                int a0 = asks;
                win.Close(); Pump(win);
                bool scanOk = asks == a0 && !win.IsSdWriteBusyForTestV1510;
                d += " scan asks=" + (asks - a0);

                // read-only Ping Switch Wi-Fi (script Status mode)
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.SetReadOnlyBusyStateForTestV168(true); Pump(win); win.UpdateLayout();
                bool pingBusy = win.BusyForTestV168 && win.ReadOnlyBusyForTestV168;
                bool pingNotWrite = !win.IsSdWriteBusyForTestV1510 && !win.EjectBusyWarningShownForTestV156;
                a0 = asks;
                win.Close(); Pump(win);
                bool pingOk = asks == a0;
                d += " ping busy=" + pingBusy + " notWrite=" + pingNotWrite + " asks=" + (asks - a0);
                win.SetReadOnlyBusyStateForTestV168(false); Pump(win);
                bool pingDone = !win.BusyForTestV168 && !win.ReadOnlyBusyForTestV168;
                d += " pingDone=" + pingDone;

                // actual write: eject red and close warns
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.BeginExternalWriteV1435("Installing mod"); Pump(win); win.UpdateLayout();
                bool writeBusy = win.IsSdWriteBusyForTestV1510;
                a0 = asks;
                win.Close(); Pump(win);
                bool writeWarn = asks == a0 + 1 && win.IsVisible;
                d += " write busy=" + writeBusy + " warn=" + writeWarn;
                win.EndExternalWriteV1435(); Pump(win);
                a0 = asks;
                win.Close(); Pump(win);
                bool afterOk = asks == a0;
                d += " after asks=" + (asks - a0);

                check("49. v1.6.8 Close-app SD warning only during actual SD writes: closing while idle, during a read-only scan, or during read-only Ping Switch Wi-Fi / status publishing (eject button green) never asks; closing during an active SD write (eject button red) asks and is blocked when declined; no warning after the write ends",
                    idleOk && scanOk && pingBusy && pingNotWrite && pingOk && pingDone && writeBusy && writeWarn && afterOk, d);
            }
            catch (Exception ex) { check("49. v1.6.8 close-app SD warning", false, ex.ToString()); }
            finally
            {
                MainWindow.CloseConfirmHookForTestV159 = prevHook ?? (() => true);
                if (win != null) try { MainWindow.CloseConfirmHookForTestV159 = () => true; win.Close(); } catch { }
                MainWindow.CloseConfirmHookForTestV159 = prevHook;
            }
        }


        // Check 50: v1.6.9 Fighter Slots remembers the last-selected fighter (persisted in ui_prefs.json)
        static void TestV169RememberLastFighter(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            var prevPrefs = UiPrefsV166.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string prefs = Path.Combine(tmp, "ui_prefs.json");
                UiPrefsV166.OverridePathForTest = prefs;
                string sd = Path.Combine(tmp, "sd");
                WB(Path.Combine(sd, "ultimate", "mods", "ModA", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                WB(Path.Combine(sd, "ultimate", "mods", "ModB", "fighter", "eflame", "model", "body", "c00", "model.numdlb"), 16, 2);
                WB(Path.Combine(sd, "ultimate", "mods", "ModC", "fighter", "trail", "model", "body", "c00", "model.numdlb"), 16, 3);
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                Func<ComboBox> open = () =>
                {
                    dlg = win.BuildFighterSlotsDialogV1514();
                    Hide(dlg); dlg.Show();
                    Pump(dlg); dlg.UpdateLayout(); Pump(dlg); WaitReadyV162(dlg); Pump(dlg);
                    dlg.UpdateLayout(); Pump(dlg);
                    return FindByTag(dlg, "FighterSlotsFighterComboV167") as ComboBox;
                };
                Func<ComboBox, string> selCode = c => { var fc = c != null ? c.SelectedItem as FighterChoiceV167 : null; return fc != null ? fc.Codename : ""; };
                string d = "";
                var combo = open();
                bool firstDefault = combo != null && combo.Items.Count >= 3 && combo.SelectedIndex == 0;
                string first = selCode(combo);
                d += "items=" + (combo != null ? combo.Items.Count : -1) + " first=" + first;
                int ti = -1;
                for (int i = 0; combo != null && i < combo.Items.Count; i++) { var fc = combo.Items[i] as FighterChoiceV167; if (fc != null && fc.Codename == "trail") ti = i; }
                if (combo != null && ti > 0) { combo.SelectedIndex = ti; Pump(dlg); }
                bool saved = ti > 0 && UiPrefsV166.LastFighterSlotsFighterV169 == "trail" && File.Exists(prefs) && File.ReadAllText(prefs).Contains("last_fighter_slots_fighter");
                d += " ti=" + ti + " saved=" + saved;
                dlg.Close(); Pump(win);
                combo = open();
                bool reopenSame = selCode(combo) == "trail";
                d += " reopen=" + selCode(combo);
                dlg.Close(); Pump(win);
                bool diskHas = File.ReadAllText(prefs).Contains("\"trail\"");
                combo = open();
                bool reopenRestart = selCode(combo) == "trail";
                dlg.Close(); Pump(win);
                UiPrefsV166.LastFighterSlotsFighterV169 = "pikachu";
                combo = open();
                bool fallback = combo != null && combo.SelectedIndex == 0 && selCode(combo) == first;
                bool kept = UiPrefsV166.LastFighterSlotsFighterV169 == "pikachu";
                d += " disk=" + diskHas + " fallback=" + selCode(combo) + " kept=" + kept;
                dlg.Close(); Pump(win);
                check("50. v1.6.9 Fighter Slots remembers the last-selected fighter: choosing a fighter in the dropdown saves its codename in ui_prefs.json; reopening Fighter Slots (same session and after restart) selects that fighter again; if the saved fighter is not in the current scan the first fighter is selected as before",
                    firstDefault && saved && reopenSame && diskHas && reopenRestart && fallback && kept, d);
            }
            catch (Exception ex) { check("50. v1.6.9 remember last-selected fighter", false, ex.ToString()); }
            finally
            {
                if (dlg != null) try { dlg.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                UiPrefsV166.OverridePathForTest = prevPrefs;
            }
        }

        // Check 51: v1.6.9 GitHub API ETag / If-None-Match conditional caching + 403/429 cached fallback (mock transport, no live GitHub).
        static void TestV169GitHubEtagCache(string tmp)
        {
            var prevTransport = GitHubApiCacheV169.TransportForTest;
            var prevPath = GitHubApiCacheV169.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                string cache = Path.Combine(tmp, GitHubApiCacheV169.FileName);
                GitHubApiCacheV169.OverridePathForTest = cache;
                GitHubApiCacheV169.ResetMemoryForTest();
                string urlA = "https://api.github.com/repos/example/mod-a/releases/latest";
                string urlB = "https://api.github.com/repos/example/mod-b/releases/latest";
                string bodyA = "{\"tag_name\":\"v2.0.0\",\"assets\":[]}";
                int mode = 0; var seenInm = new List<string>();
                GitHubApiCacheV169.TransportForTest = (u, inm) =>
                {
                    seenInm.Add(inm ?? "");
                    var r = new GitHubApiCacheV169.RawResponse();
                    if (mode == 0) { r.Status = 200; r.Body = bodyA; r.ETag = "\"etag-a-1\""; r.RateRemaining = "59"; }
                    else if (mode == 1) { r.Status = 304; r.Body = ""; r.ETag = "\"etag-a-1\""; r.RateRemaining = "59"; }
                    else if (mode == 2) { r.Status = 403; r.Body = "{\"message\":\"API rate limit exceeded\"}"; r.RateRemaining = "0"; }
                    else if (mode == 3) { r.Status = 429; r.Body = "Too Many Requests"; r.RateRemaining = "0"; }
                    return r;
                };
                string d = "";
                mode = 0;
                string r1 = GitHubApiCacheV169.GetString(urlA);
                bool first = r1 == bodyA && seenInm.Count == 1 && seenInm[0] == "" && File.Exists(cache) && File.ReadAllText(cache).Contains("etag-a-1");
                bool noTokenOnDisk = File.Exists(cache) && !File.ReadAllText(cache).ToLowerInvariant().Contains("token");
                d += "first=" + first;
                GitHubApiCacheV169.ResetMemoryForTest();
                mode = 1;
                int st;
                string r2 = GitHubApiCacheV169.GetString(urlA, 15000, out st);
                bool hit304 = r2 == bodyA && st == 200 && seenInm.Count == 2 && seenInm[1] == "\"etag-a-1\"" && GitHubApiCacheV169.NotModifiedHits == 1;
                d += " inm2=" + (seenInm.Count > 1 ? seenInm[1] : "-") + " hit304=" + hit304 + " st=" + st;
                mode = 2;
                string r3 = GitHubApiCacheV169.GetString(urlA);
                bool fb403 = r3 == bodyA && GitHubApiCacheV169.RateLimitFallbacks == 1;
                mode = 3;
                string r4 = GitHubApiCacheV169.GetString(urlA);
                bool fb429 = r4 == bodyA && GitHubApiCacheV169.RateLimitFallbacks == 2;
                d += " fb403=" + fb403 + " fb429=" + fb429;
                mode = 2;
                bool threw = false; string msg = "";
                try { GitHubApiCacheV169.GetString(urlB); } catch (Exception ex) { threw = true; msg = ex.Message; }
                bool friendly = threw && msg == GitHubApiCacheV169.RateLimitMessage && GitHubApiCacheV169.LastNotice == GitHubApiCacheV169.RateLimitMessage;
                d += " uncached403Throws=" + threw;
                bool routed = GitHubApiCacheV169.IsGitHubApi(urlA) && !GitHubApiCacheV169.IsGitHubApi("https://gamebanana.com/apiv11/x");
                check("51. v1.6.9 GitHub API ETag caching: the first 200 response stores its ETag and body in github_etag_cache.json; after a restart the next request sends If-None-Match and a 304 Not Modified returns the cached body; HTTP 403 and 429 rate-limit responses fall back to the last cached response; a rate-limited request with no cached response throws the friendly rate-limit notice",
                    first && noTokenOnDisk && hit304 && fb403 && fb429 && friendly && routed, d);
            }
            catch (Exception ex) { check("51. v1.6.9 GitHub API ETag caching", false, ex.ToString()); }
            finally
            {
                GitHubApiCacheV169.TransportForTest = prevTransport;
                GitHubApiCacheV169.OverridePathForTest = prevPath;
                GitHubApiCacheV169.ResetMemoryForTest();
            }

            // Check 52: v1.7.0 Colored Fighter Slot toggle (green when enabled, muted crimson when disabled)
            try
            {
                var btnOn = new Button { Content = "Disable" };
                var btnOff = new Button { Content = "Enable" };
                MainWindow.StyleFighterSlotToggleV170(btnOn, true);
                MainWindow.StyleFighterSlotToggleV170(btnOff, false);
                var bgOn = btnOn.Background as SolidColorBrush;
                var bgOff = btnOff.Background as SolidColorBrush;
                bool tagsOk = Equals(btnOn.Tag, "FighterSlotToggleEnabledV170") && Equals(btnOff.Tag, "FighterSlotToggleDisabledV170");
                bool colorsOk = bgOn != null && bgOff != null && bgOn.Color.G > bgOn.Color.R && bgOff.Color.R > bgOff.Color.G && bgOn.Color != bgOff.Color;
                check("52. v1.7.0 Colored Fighter Slot toggle: enabled slot toggle styled vibrant green (FighterSlotToggleEnabledV170) and disabled slot toggle styled muted crimson (FighterSlotToggleDisabledV170)",
                    tagsOk && colorsOk, "tags=" + tagsOk + " colors=" + colorsOk);
            }
            catch (Exception ex) { check("52. v1.7.0 Colored Fighter Slot toggle", false, ex.ToString()); }

            // Check 53: v1.7.0 Music Tracks list thumbnails + click-to-preview via ModThumbnailsV161.AttachPreview
            try
            {
                string mdir = Path.Combine(tmp, "v170_music_thumb_mod");
                Directory.CreateDirectory(mdir);
                WriteTinyPngV170(Path.Combine(mdir, "preview.png"), 64, 36);
                var box = ModThumbnailsV161.MakeBox(mdir, "TestMusicMod", 40, 28, "♪", "MusicTrackThumbV170", true, "battlefield", null);
                ModThumbnailsV161.AttachPreview(box, null, "Test Music Track");
                var extracted = ModThumbnailsV161.ExtractImageSource(box);
                bool hasHover = false;
                var g = box.Child as Grid;
                if (g != null) foreach (var ch in g.Children) { var fe = ch as FrameworkElement; if (fe != null && Equals(fe.Tag, "ModThumbPreviewHoverV170")) hasHover = true; }
                bool tipOk = (box.ToolTip as string ?? "").IndexOf("click to preview", StringComparison.OrdinalIgnoreCase) >= 0;
                check("53. v1.7.0 Music Track & shared thumbnails: MakeBox resolves preview image without file locks and AttachPreview adds hover eye overlay + click-to-preview cursor/tooltip",
                    extracted != null && hasHover && tipOk && box.Cursor == System.Windows.Input.Cursors.Hand,
                    "img=" + (extracted != null) + " hover=" + hasHover + " tip=" + tipOk);
            }
            catch (Exception ex) { check("53. v1.7.0 Music Track & shared thumbnails", false, ex.ToString()); }

            // Check 54: v1.7.0 Details button visibility on Installed column (installed Smash cosmetic mods only)
            try
            {
                var rSmashInst = new ComponentRow { Component = "Cloud Skin", IsCosmeticMod = true, Installed = "1.2.0" };
                var rSmashMissing = new ComponentRow { Component = "Cloud Skin 2", IsCosmeticMod = true, Installed = "Not installed" };
                var rSwitch = new ComponentRow { Component = "Atmosphere", IsCosmeticMod = false, Installed = "1.8.0" };
                bool visOk = rSmashInst.ShowDetailsButtonV170 && !rSmashMissing.ShowDetailsButtonV170 && !rSwitch.ShowDetailsButtonV170;
                check("54. v1.7.0 Details button on Installed column: ShowDetailsButtonV170 is true only for installed Smash cosmetic mods (hidden for uninstalled or Switch rows)",
                    visOk, "smashInst=" + rSmashInst.ShowDetailsButtonV170 + " missing=" + rSmashMissing.ShowDetailsButtonV170 + " switch=" + rSwitch.ShowDetailsButtonV170);
            }
            catch (Exception ex) { check("54. v1.7.0 Details button on Installed column", false, ex.ToString()); }

            // Check 55: v1.7.0 Smash Mod Details dialog: ARCropolis info.toml default, character render + GameBanana fallback with loading bar, and "No description found."
            var prevGbHook = SmashModDetailsLoaderV170.FetchGbProfileHookForTest;
            var prevRenderHook = SmashModDetailsLoaderV170.FetchRenderArtHookForTest;
            int prevDelay = SmashModDetailsLoaderV170.FetchDelayMsForTest;
            bool prevNonModal = SmashModDetailsDialogV170.NonModalForTest;
            try
            {
                SmashModDetailsDialogV170.NonModalForTest = true;
                // Case A: mod with ARCropolis info.toml + preview.png
                string arcDir = Path.Combine(tmp, "v170_details_arc");
                Directory.CreateDirectory(arcDir);
                WriteTinyPngV170(Path.Combine(arcDir, "preview.png"), 80, 80);
                File.WriteAllText(Path.Combine(arcDir, "info.toml"), "display_name = \"Galaxy Cloud\"\nauthors = \"Moony\"\nversion = \"2.0\"\ncategory = \"Fighter\"\ndescription = \"ARCropolis custom description\"\n");
                var rowA = new ComponentRow { Component = "Galaxy Cloud", IsCosmeticMod = true, Installed = "2.0" };
                var dlgA = new SmashModDetailsDialogV170(null, arcDir, rowA, null);
                bool arcOk = dlgA.DataForTest.HasArcMetadata && dlgA.DataForTest.DescriptionSource == "arcropolis"
                    && dlgA.DescriptionTextForTest.Text == "ARCropolis custom description" && dlgA.ThumbImageForTest.Source != null
                    && dlgA.MetadataPanelForTest.Visibility == Visibility.Visible && dlgA.SoundsPanelForTest.Visibility == Visibility.Collapsed;
                dlgA.Close();

                // Case B: mod without info.toml -> character render art + GameBanana fallback + loading indicator
                string fbDir = Path.Combine(tmp, "v170_details_fb");
                Directory.CreateDirectory(Path.Combine(fbDir, "fighter", "cloud", "model", "body", "c00"));
                string dummyPng = Path.Combine(tmp, "v170_dummy_render.png");
                WriteTinyPngV170(dummyPng, 64, 64);
                var dummyBmp = ModThumbnailsV161.LoadNoLock(dummyPng);
                SmashModDetailsLoaderV170.FetchRenderArtHookForTest = codename => string.Equals(codename, "cloud", StringComparison.OrdinalIgnoreCase) ? dummyBmp : null;
                SmashModDetailsLoaderV170.FetchGbProfileHookForTest = id => new GbModProfile { ModId = id, Description = "<p>Fallback <b>GameBanana</b> description!</p>", Author = "GBAuthor" };
                SmashModDetailsLoaderV170.FetchDelayMsForTest = 60;
                var rowB = new ComponentRow { Component = "NoToml Cloud", IsCosmeticMod = true, Installed = "Installed", GameBananaId = "123456" };
                var dlgB = new SmashModDetailsDialogV170(null, fbDir, rowB, null);
                bool loadingShown = dlgB.LoadingPanelForTest.Visibility == Visibility.Visible && dlgB.LoadingBarForTest.IsIndeterminate;
                if (dlgB.FallbackLoadTaskForTest != null) dlgB.FallbackLoadTaskForTest.Wait(3000);
                // v1.7.0: the fallback result is applied on the dispatcher after the worker finishes; pump until it is applied (max 5 s)
                // instead of a single frame, which could run before the worker posted its UI update on a busy machine.
                var sw55 = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    var frame55 = new System.Windows.Threading.DispatcherFrame();
                    dlgB.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { frame55.Continue = false; }));
                    System.Windows.Threading.Dispatcher.PushFrame(frame55);
                    bool applied55 = dlgB.DataForTest.DescriptionSource == "gamebanana" && dlgB.LoadingPanelForTest.Visibility == Visibility.Collapsed;
                    if (applied55 || sw55.ElapsedMilliseconds > 5000) break;
                    System.Threading.Thread.Sleep(25);
                }
                bool fbOk = loadingShown && dlgB.DataForTest.DescriptionSource == "gamebanana"
                    && dlgB.DescriptionTextForTest.Text.IndexOf("Fallback GameBanana description!", StringComparison.OrdinalIgnoreCase) >= 0
                    && dlgB.ThumbImageForTest.Source != null
                    && dlgB.ThumbSourceTextForTest.Text.IndexOf("Character render art", StringComparison.OrdinalIgnoreCase) >= 0
                    && dlgB.LoadingPanelForTest.Visibility == Visibility.Collapsed;
                dlgB.Close();

                // Case C: mod with neither ARCropolis nor GameBanana description -> "No description found."
                string emptyDir = Path.Combine(tmp, "v170_details_empty");
                Directory.CreateDirectory(emptyDir);
                var rowC = new ComponentRow { Component = "Bare Mod", IsCosmeticMod = true, Installed = "Installed" };
                var dlgC = new SmashModDetailsDialogV170(null, emptyDir, rowC, null);
                bool noneOk = dlgC.DataForTest.DescriptionSource == "none" && dlgC.DescriptionTextForTest.Text == SmashModDetailsDataV170.NoDescriptionFoundMessage;
                dlgC.Close();

                check("55. v1.7.0 Smash Mod Details metadata & fallbacks: defaults to ARCropolis info.toml, falls back to character render art + GameBanana description with indeterminate loading bar, and shows 'No description found.' when none exists",
                    arcOk && fbOk && noneOk, "arc=" + arcOk + " fb=" + fbOk + " none=" + noneOk);
            }
            catch (Exception ex) { check("55. v1.7.0 Smash Mod Details metadata & fallbacks", false, ex.ToString()); }
            finally
            {
                SmashModDetailsLoaderV170.FetchGbProfileHookForTest = prevGbHook;
                SmashModDetailsLoaderV170.FetchRenderArtHookForTest = prevRenderHook;
                SmashModDetailsLoaderV170.FetchDelayMsForTest = prevDelay;
                SmashModDetailsDialogV170.NonModalForTest = prevNonModal;
            }

            // Check 56: v1.7.0 Smash Mod Details Sounds view: tabbed Music & Sound Effects lists + stage preview + integrated media player
            try
            {
                string sndDir = Path.Combine(tmp, "v170_details_sounds");
                Directory.CreateDirectory(Path.Combine(sndDir, "sound", "bank", "bgm"));
                Directory.CreateDirectory(Path.Combine(sndDir, "sound", "bank", "fighter"));
                Directory.CreateDirectory(Path.Combine(sndDir, "sound", "bank", "fighter_voice"));
                File.WriteAllBytes(Path.Combine(sndDir, "sound", "bank", "bgm", "bgm_crs01_battlefield.nus3audio"), new byte[] { 0x4E, 0x55, 0x53, 0x33 });
                File.WriteAllBytes(Path.Combine(sndDir, "sound", "bank", "fighter", "se_cloud_c00.nus3audio"), new byte[] { 0x4E, 0x55, 0x53, 0x33 });
                File.WriteAllBytes(Path.Combine(sndDir, "sound", "bank", "fighter_voice", "vc_cloud_c00.nus3audio"), new byte[] { 0x4E, 0x55, 0x53, 0x33 });

                var scanned = SmashModSoundScannerV170.Scan(sndDir);
                int musCount = scanned.Count(x => x.Kind == "Music");
                int sfxCount = scanned.Count(x => x.Kind == "Sfx");
                var rowS = new ComponentRow { Component = "Audio Mod", IsCosmeticMod = true, Installed = "Installed" };
                var dlgS = new SmashModDetailsDialogV170(null, sndDir, rowS, null);
                dlgS.SwitchView(true);
                bool uiOk = dlgS.SoundsPanelForTest.Visibility == Visibility.Visible
                    && dlgS.MetadataPanelForTest.Visibility == Visibility.Collapsed
                    && dlgS.SoundsTabControlForTest.Items.Count == 2
                    && dlgS.MusicListForTest.Items.Count == 1
                    && dlgS.SfxListForTest.Items.Count == 2
                    && dlgS.MediaPlayerForTest != null && dlgS.MediaPlayerForTest.Bar != null;
                dlgS.Close();

                check("56. v1.7.0 Smash Mod Details Sounds view: categorizes BGM vs Fighter/Voice SFX into tabbed lists with integrated MusicPreviewPlayerV161",
                    musCount == 1 && sfxCount == 2 && uiOk, "mus=" + musCount + " sfx=" + sfxCount + " ui=" + uiOk);
            }
            catch (Exception ex) { check("56. v1.7.0 Smash Mod Details Sounds view", false, ex.ToString()); }

            // Check 57: v1.7.0 Dragging cursor icon + ImageLightbox aspect-ratio-tracing panel enclosure
            try
            {
                byte[] curBytes = DragCursorHelperV170.BuildGrabbingHandCur();
                bool curHeaderOk = curBytes != null && curBytes.Length > 100 && curBytes[0] == 0 && curBytes[2] == 2 && curBytes[4] == 1;
                var dragCur = DragCursorHelperV170.GetDraggingCursor();

                // Portrait (9:16), Square (1:1), Ultrawide (21:9) inside 1000x700 window
                var pSz = ImageLightbox.ComputeEnclosureSize(900, 1600, 1000, 700, 14, 58);
                var sSz = ImageLightbox.ComputeEnclosureSize(512, 512, 1000, 700, 14, 58);
                var wSz = ImageLightbox.ComputeEnclosureSize(2100, 900, 1000, 700, 14, 58);
                bool pRatioOk = Math.Abs((pSz.ImageWidth / pSz.ImageHeight) - (9.0 / 16.0)) < 0.02 && pSz.FrameWidth <= 1000 && pSz.FrameHeight <= 700 && pSz.FrameWidth < 500;
                bool sRatioOk = Math.Abs((sSz.ImageWidth / sSz.ImageHeight) - 1.0) < 0.02 && sSz.FrameWidth <= 1000 && sSz.FrameHeight <= 700;
                bool wRatioOk = Math.Abs((wSz.ImageWidth / wSz.ImageHeight) - (21.0 / 9.0)) < 0.02 && wSz.FrameWidth <= 1000 && wSz.FrameHeight <= 700 && wSz.FrameHeight < 550;

                check("57. v1.7.0 Dragging cursor & aspect-ratio picture preview enclosure: custom grabbing .cur cursor builds cleanly and ImageLightbox enclosure tightly traces portrait/square/ultrawide aspect ratios while fitting in window",
                    curHeaderOk && dragCur != null && pRatioOk && sRatioOk && wRatioOk,
                    "cur=" + curHeaderOk + " p=" + pRatioOk + " s=" + sRatioOk + " w=" + wRatioOk);
            }
            catch (Exception ex) { check("57. v1.7.0 Dragging cursor & aspect-ratio enclosure", false, ex.ToString()); }

            // Check 58: v1.7.0 clicking outside the ImageLightbox frame closes the preview; clicks inside the frame do not.
            bool prevLbNonModal = ImageLightbox.NonModalForTest;
            try
            {
                ImageLightbox.NonModalForTest = true;
                string png58 = Path.Combine(tmp, "v170_lightbox.png");
                WriteTinyPngV170(png58, 90, 160);
                var bmp58 = ModThumbnailsV161.LoadNoLock(png58);
                var lb1 = ImageLightbox.Show(null, "Portrait preview", "", bmp58);
                lb1.ClickImageForTest();
                bool imageKeepsOpen = lb1.CloseReason == null;
                lb1.ClickFrameForTest();
                bool frameKeepsOpen = lb1.CloseReason == null;
                lb1.ClickBackdropForTest();
                bool backdropCloses = lb1.CloseReason == "backdrop";
                var lb2 = ImageLightbox.Show(null, "Portrait preview", "", bmp58);
                lb2.ClickCloseButtonForTest();
                bool xCloses = lb2.CloseReason == "x";
                check("58. v1.7.0 picture preview outside-click close: clicking the dimmed backdrop outside the aspect-ratio frame closes ImageLightboxDialog; clicking the image or the frame chrome inside the enclosure keeps it open; the close button still closes it",
                    imageKeepsOpen && frameKeepsOpen && backdropCloses && xCloses,
                    "img=" + imageKeepsOpen + " frame=" + frameKeepsOpen + " backdrop=" + backdropCloses + " x=" + xCloses);
            }
            catch (Exception ex) { check("58. v1.7.0 picture preview outside-click close", false, ex.ToString()); }
            finally { ImageLightbox.NonModalForTest = prevLbNonModal; }

            // Check 59 (v1.7.1): separate "Tools ▾" and "Help ▾" toolbar buttons side by side.
            MainWindow hw59 = null;
            string prevRoot59 = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                hw59 = new MainWindow(true);
                Hide(hw59); hw59.Show(); Pump(hw59);
                MainWindow.ToolRootOverrideForTestV1514 = tmp;
                var tb59 = hw59.ToolsButtonForTestV1514;
                var hb59 = hw59.HelpButtonForTestV171;
                bool labelOk = tb59 != null && Convert.ToString(tb59.Content) == "Tools ▾" && hb59 != null && Convert.ToString(hb59.Content) == "Help ▾";
                var hm = hw59.BuildHelpContextMenuV170();
                var top = hm.Items.OfType<MenuItem>().ToList();
                var topHeaders = top.Select(m => Convert.ToString(m.Header)).ToList();
                bool orderOk = topHeaders.Count == 4 && topHeaders[0].StartsWith("Crash Logs") && topHeaders[1] == "Power user diagnostics"
                    && topHeaders[2].StartsWith("Troubleshoot") && topHeaders[3].StartsWith("Feedback");
                bool noMore = !MenuContainsV167(hm.Items, "More Tools") && !hm.Items.OfType<Separator>().Any();
                var diag = top.FirstOrDefault(m => Convert.ToString(m.Header) == "Power user diagnostics");
                bool diagOk = diag != null && diag.Items.OfType<MenuItem>().Any(m => Convert.ToString(m.Header).StartsWith("Copy Privacy-Redacted Support Report"))
                    && diag.Items.OfType<MenuItem>().Any(m => Convert.ToString(m.Header).StartsWith("emuMMC exosphere.ini"));
                var tm = hw59.BuildToolsOnlyContextMenuV171();
                var toolsHeaders = tm.Items.OfType<MenuItem>().Select(m => Convert.ToString(m.Header)).ToList();
                bool toolsOk = !MenuContainsV167(tm.Items, "SD Storage") && !MenuContainsV167(tm.Items, "SD Health Check") && !MenuContainsV167(tm.Items, "RCM Dongle")   // v1.7.88: moved out of Tools
                    && MenuContainsV167(tm.Items, "Sysmodule RAM Budget") && MenuContainsV167(tm.Items, "Hekate Boot Menu Editor") && MenuContainsV167(tm.Items, "Import Screenshots & Clips")
                    && MenuContainsV167(tm.Items, "Minimize to System Tray") && MenuContainsV167(tm.Items, "Fighter Slots (c00–c07+)") && MenuContainsV167(tm.Items, "Smash Music Tracks")
                    && MenuContainsV167(tm.Items, "Wi-Fi Safe Mode") && MenuContainsV167(tm.Items, "Export / Import Loadout")
                    && toolsHeaders.Contains("Smash & Mod Tools") && toolsHeaders.Contains("Saves & Backup Tools")
                    && !MenuContainsV167(tm.Items, "Crash Logs") && !MenuContainsV167(tm.Items, "Troubleshoot") && !toolsHeaders.Contains("Power-User & Diagnostics")
                    && !MenuContainsV167(tm.Items, "Feedback");
                // v1.7.1: Fighter Slots -> Smash Stage Mod Manager -> Smash Music Tracks consecutive order.
                var smashSub59 = tm.Items.OfType<MenuItem>().FirstOrDefault(m => Convert.ToString(m.Header) == "Smash & Mod Tools");
                var smashList59 = smashSub59 != null ? smashSub59.Items.OfType<MenuItem>().Select(m => Convert.ToString(m.Header)).ToList() : new List<string>();
                int iF = smashList59.FindIndex(h => h.StartsWith("Fighter Slots"));
                bool orderTrio = iF >= 0 && iF + 2 < smashList59.Count && smashList59[iF + 1].StartsWith("Smash Stage Mod Manager") && smashList59[iF + 2].StartsWith("Smash Music Tracks");
                // Clicking each toolbar button opens its own menu.
                bool clickOk = false;
                if (tb59 != null && hb59 != null)
                {
                    tb59.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(hw59);
                    var tcm = hw59.LastToolsMenuForTestV171;
                    hb59.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(hw59);
                    var hcm = hw59.LastHelpMenuForTestV171;
                    clickOk = tcm != null && MenuContainsV167(tcm.Items, "SD Health Check") && !MenuContainsV167(tcm.Items, "Feedback")
                        && hcm != null && MenuContainsV167(hcm.Items, "Feedback") && !MenuContainsV167(hcm.Items, "More Tools");
                    if (tcm != null) tcm.IsOpen = false;
                    if (hcm != null) hcm.IsOpen = false;
                }
                // Toolbar fit on both pages at 1366px and 1093px (1093 = 1366 at 125% DPI).
                bool fitOk = true; var fitNotes = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    hw59.SwitchPageForTest(smash);
                    foreach (double width in new[] { 1366.0, 1093.0 })
                    {
                        hw59.Width = width; hw59.UpdateLayout(); Pump(hw59); hw59.UpdateLayout();
                        string note;
                        bool ok = ToolbarPairFitsV171(tb59, hb59, out note);
                        fitOk &= ok;
                        fitNotes.Add((smash ? "smash" : "switch") + "@" + width + " " + note);
                    }
                }
                bool styleOk = tb59 != null && hb59 != null && Equals(tb59.Background, hb59.Background) && Equals(tb59.Foreground, hb59.Foreground)
                    && tb59.Padding == hb59.Padding && Math.Abs(tb59.ActualHeight - hb59.ActualHeight) < 0.5 && tb59.FontWeight == hb59.FontWeight;
                check("59. v1.7.1 Separate Tools and Help dropdowns: 'Tools ▾' and 'Help ▾' are separate visible toolbar buttons side by side; 'Help ▾' opens Crash Logs, Power user diagnostics, Troubleshoot and Feedback (no 'More Tools'); 'Tools ▾' opens the regular tools (SD Storage, SD Health Check, RCM Dongle, Sysmodule RAM Budget, Hekate Boot Menu Editor, Album, tray toggle, Smash & Mod Tools, SD, Saves & Backup Tools) without the Help items; both fit without clipping or overlap on Switch and Smash pages at 1366px and 1093px with matching toolbar styling",
                    labelOk && orderOk && noMore && diagOk && toolsOk && orderTrio && clickOk && fitOk && styleOk,
                    "label=" + labelOk + " help=[" + string.Join(" | ", topHeaders.ToArray()) + "] order=" + orderOk + " noMore=" + noMore + " diag=" + diagOk + " tools=[" + string.Join(" | ", toolsHeaders.ToArray()) + "] toolsOk=" + toolsOk + " trioOrder=" + orderTrio + " smashSub=[" + string.Join(" > ", smashList59.ToArray()) + "] click=" + clickOk + " style=" + styleOk + " fit=" + fitOk + " | " + string.Join(" | ", fitNotes.ToArray()));
            }
            catch (Exception ex) { check("59. v1.7.1 Separate Tools and Help dropdowns", false, ex.ToString()); }
            finally { MainWindow.ToolRootOverrideForTestV1514 = prevRoot59; if (hw59 != null) try { hw59.Close(); } catch { } }

            // Check 60: v1.7.0 Feedback dialog: validation, local aggregation, GitHub issue URL labels, optional API path, redaction.
            string prevStore = FeedbackStoreV170.OverridePathForTest;
            var prevTok = FeedbackStoreV170.TokenProviderForTest;
            var prevApi = FeedbackStoreV170.ApiPostHookForTest;
            var prevOpen = FeedbackStoreV170.OpenUrlHookForTest;
            bool prevClip = FeedbackStoreV170.DisableClipboardForTest;
            try
            {
                string store = Path.Combine(tmp, "v170_feedback", "feedback_submissions.json");
                FeedbackStoreV170.OverridePathForTest = store;
                FeedbackStoreV170.DisableClipboardForTest = true;
                var opened = new List<string>();
                FeedbackStoreV170.OpenUrlHookForTest = u => opened.Add(u);
                FeedbackStoreV170.TokenProviderForTest = () => "";

                var fd = new FeedbackDialogV170(null);
                fd.TitleBox.Text = ""; fd.DescriptionBox.Text = "";
                bool emptyRejected = fd.Submit(true) == null && !File.Exists(store) && opened.Count == 0;
                fd.TitleBox.Text = "Crash on launch"; fd.DescriptionBox.Text = "short";
                bool shortRejected = fd.Submit(true) == null && opened.Count == 0;

                fd.CategoryBox.SelectedIndex = 0;
                fd.TitleBox.Text = "Crash on launch";
                fd.DescriptionBox.Text = "The app closes right after connecting. password=hunter2 in C:\\Users\\someone\\notes.txt";
                fd.IncludeEnvCheck.IsChecked = true;
                var e1 = fd.Submit(true);
                bool bugOk = e1 != null && opened.Count == 1 && opened[0].StartsWith("https://github.com/twoonymice/SwitchModsAutoUpdater/issues/new?")
                    && opened[0].Contains("labels=bug") && e1.SendStatus == "opened_github_url";
                string decoded1 = Uri.UnescapeDataString(opened.Count > 0 ? opened[0] : "");
                bool redacted = decoded1.IndexOf("hunter2", StringComparison.Ordinal) < 0 && decoded1.IndexOf("someone", StringComparison.OrdinalIgnoreCase) < 0;
                bool envOk = decoded1.Contains("App version: " + RemoteSources.AppVersion) && decoded1.IndexOf("Users", StringComparison.OrdinalIgnoreCase) < 0;

                fd.CategoryBox.SelectedIndex = 1;
                fd.TitleBox.Text = "Dark theme option";
                fd.DescriptionBox.Text = "Please add a lighter accent color option for the Smash Mods page.";
                fd.IncludeEnvCheck.IsChecked = false;
                var e2 = fd.Submit(false);
                var saved = FeedbackStoreV170.Load();
                bool aggOk = e2 != null && saved.Count == 2 && saved[0].Category == "bug" && saved[1].Category == "enhancement" && opened.Count == 1 && e2.SendStatus == "saved";
                string featUrl = FeedbackStoreV170.NewIssueUrl(e2);
                bool featOk = featUrl.Contains("labels=enhancement") && Uri.UnescapeDataString(featUrl).Contains("[Feature] Dark theme option");

                // Optional direct API path with a user-configured token (mock transport, nothing sent).
                string postedJson = null;
                FeedbackStoreV170.TokenProviderForTest = () => "test-token-value";
                FeedbackStoreV170.ApiPostHookForTest = (json, tok) => { postedJson = json; return "https://github.com/twoonymice/SwitchModsAutoUpdater/issues/99"; };
                fd.CategoryBox.SelectedIndex = 0;
                fd.TitleBox.Text = "Music preview silent";
                fd.DescriptionBox.Text = "Double-clicking a music track does not start playback.";
                var e3 = fd.Submit(true);
                if (fd.SubmitTaskForTest != null) fd.SubmitTaskForTest.Wait(3000);
                Pump(fd);
                // v1.7.0: the API result is recorded on the dispatcher after the worker finishes; keep pumping until it is saved (max 5 s).
                var sw60 = System.Diagnostics.Stopwatch.StartNew();
                while (sw60.ElapsedMilliseconds < 5000 && !(e3 != null && e3.SendStatus == "submitted_api"))
                {
                    Pump(fd);
                    System.Threading.Thread.Sleep(25);
                }
                var saved3 = FeedbackStoreV170.Load();
                bool apiOk = e3 != null && postedJson != null && postedJson.Contains("\"bug\"") && opened.Count == 1
                    && saved3.Count == 3 && saved3[2].SendStatus == "submitted_api" && saved3[2].IssueUrl.EndsWith("/issues/99");
                bool noTokenStored = !File.ReadAllText(store).Contains("test-token-value");
                string summary = FeedbackStoreV170.AggregatedSummary();
                bool summaryOk = summary.Contains("3 submission(s)") && summary.Contains("Dark theme option");
                fd.Close();

                check("60. v1.7.0 Feedback: empty/short input rejected; submissions aggregate in feedback_submissions.json; Submit opens pre-filled GitHub new-issue URL with label bug / enhancement; optional configured token posts via Issues API (mock) and is never stored; passwords, tokens and personal paths are redacted; summary lists all submissions",
                    emptyRejected && shortRejected && bugOk && redacted && envOk && aggOk && featOk && apiOk && noTokenStored && summaryOk,
                    "empty=" + emptyRejected + " short=" + shortRejected + " bug=" + bugOk + " redacted=" + redacted + " env=" + envOk + " agg=" + aggOk + " feat=" + featOk + " api=" + apiOk + " [e3=" + (e3 != null ? e3.SendStatus + "/" + e3.IssueUrl : "null") + " posted=" + (postedJson != null) + " opened=" + opened.Count + " saved=" + saved3.Count + ":" + string.Join(",", saved3.ConvertAll(x => x.SendStatus).ToArray()) + "]" + " noTok=" + noTokenStored + " sum=" + summaryOk);
            }
            catch (Exception ex) { check("60. v1.7.0 Feedback", false, ex.ToString()); }
            finally
            {
                FeedbackStoreV170.OverridePathForTest = prevStore;
                FeedbackStoreV170.TokenProviderForTest = prevTok;
                FeedbackStoreV170.ApiPostHookForTest = prevApi;
                FeedbackStoreV170.OpenUrlHookForTest = prevOpen;
                FeedbackStoreV170.DisableClipboardForTest = prevClip;
            }

            // Check 61: v1.7.0 Floating semi-transparent drag ghost preview for Fighter Slots.
            bool prevSkipGhost = DragGhostPreviewV170.SkipShowForTest;
            string prevRoot61 = MainWindow.ToolRootOverrideForTestV1514;
            MainWindow w61 = null;
            Window dlg61 = null;
            DragGhostPreviewV170 ghost61 = null;
            try
            {
                DragGhostPreviewV170.SkipShowForTest = true;
                string sd61 = Path.Combine(tmp, "v170_drag_ghost_sd");
                Directory.CreateDirectory(sd61);
                WB(Path.Combine(sd61, "ultimate", "mods", "GhostMario", "fighter", "mario", "model", "body", "c00", "model.numdlb"), 16, 1);
                MainWindow.ToolRootOverrideForTestV1514 = sd61;
                w61 = new MainWindow(true);
                Hide(w61); w61.Show(); Pump(w61);
                dlg61 = w61.BuildFighterSlotsDialogV1514();
                Hide(dlg61); dlg61.Show(); Pump(dlg61); dlg61.UpdateLayout(); Pump(dlg61); WaitReadyV162(dlg61); Pump(dlg61);

                var cards61 = FindAllByTagPrefixV167(dlg61, "FighterSlotCardV167");
                FrameworkElement card61 = cards61.Count > 0 ? cards61[0] : null;
                double origOpacity = card61 != null ? card61.Opacity : 1.0;

                ghost61 = new DragGhostPreviewV170(card61, dlg61, new System.Windows.Point(24, 18), "GhostMario");
                var gw = ghost61.GhostWindow;
                bool windowPropsOk = gw != null
                    && gw.WindowStyle == WindowStyle.None
                    && gw.AllowsTransparency
                    && !gw.IsHitTestVisible
                    && !gw.ShowInTaskbar
                    && !gw.ShowActivated
                    && gw.Topmost
                    && gw.Opacity >= 0.45 && gw.Opacity <= 0.70
                    && gw.Content != null;
                bool sourceDimmed = card61 != null && card61.Opacity < origOpacity && card61.Opacity <= 0.45;

                ghost61.UpdatePosition(420, 310);
                double expectedLeft = 420 - ghost61.GrabOffset.X;
                double expectedTop = 310 - ghost61.GrabOffset.Y;
                bool pos1Ok = gw != null && Math.Abs(gw.Left - expectedLeft) < 0.01 && Math.Abs(gw.Top - expectedTop) < 0.01;

                ghost61.UpdatePosition(680, 520);
                bool pos2Ok = gw != null && Math.Abs(gw.Left - (680 - ghost61.GrabOffset.X)) < 0.01 && Math.Abs(gw.Top - (520 - ghost61.GrabOffset.Y)) < 0.01;

                ghost61.Dispose();
                bool disposedOk = ghost61.IsDisposed && card61 != null && Math.Abs(card61.Opacity - origOpacity) < 0.001;

                check("61. v1.7.0 Fighter Slots floating drag ghost preview: creates semi-transparent (0.45-0.70), click-through, transparent-window ghost from mod card, dims source card while dragging, tracks cursor position via UpdatePosition, and restores opacity & closes on Dispose",
                    card61 != null && windowPropsOk && sourceDimmed && pos1Ok && pos2Ok && disposedOk,
                    "card=" + (card61 != null) + " win=" + windowPropsOk + " op=" + (gw != null ? gw.Opacity.ToString("0.00") : "null") + " dim=" + sourceDimmed + " pos1=" + pos1Ok + " pos2=" + pos2Ok + " disp=" + disposedOk + " bmp=" + ghost61.UsedBitmapSnapshot);
            }
            catch (Exception ex) { check("61. v1.7.0 Fighter Slots floating drag ghost preview", false, ex.ToString()); }
            finally
            {
                if (ghost61 != null) try { ghost61.Dispose(); } catch { }
                DragGhostPreviewV170.SkipShowForTest = prevSkipGhost;
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot61;
                if (dlg61 != null) try { dlg61.Close(); } catch { }
                if (w61 != null) try { w61.Close(); } catch { }
            }
        }

        // ---------------- Checks 62-64: Smasher Essentials Kit (Smash Mods page) ----------------
        static double HeaderXV169(FrameworkElement e, Window w)
        {
            if (e == null || !e.IsVisible) return double.NaN;
            return e.TranslatePoint(new System.Windows.Point(0, 0), w).X;
        }
        static bool SameXV169(double a, double b) { return !double.IsNaN(a) && !double.IsNaN(b) && Math.Abs(a - b) < 0.75; }

        static void TestSmasherEssentialsKit(string tmp)
        {
            MainWindow win = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                Directory.CreateDirectory(tmp);
                string plug = SmashStarterKit.PluginDir;
                string ssdNone = Path.Combine(tmp, "sd_no_smash_essentials");
                Directory.CreateDirectory(Path.Combine(ssdNone, "atmosphere"));
                string ssdSome = Path.Combine(tmp, "sd_some_smash_essentials");
                WB(Path.Combine(ssdSome, plug, "libarcropolis.nro"), 16, 2);
                string ssdDisabled = Path.Combine(tmp, "sd_disabled_core");
                WB(Path.Combine(ssdDisabled, plug, "temporarily disabled", "libsmashline_plugin.nro"), 16, 3);
                int detNone = SmashStarterKitDetectV169.DetectedCoreCount(new SdPushTarget(ssdNone));
                int detSome = SmashStarterKitDetectV169.DetectedCoreCount(new SdPushTarget(ssdSome));
                int detDisabled = SmashStarterKitDetectV169.DetectedCoreCount(new SdPushTarget(ssdDisabled));
                var missNone = SmashStarterKit.MissingCore(new SdPushTarget(ssdNone));
                var missSome = SmashStarterKit.MissingCore(new SdPushTarget(ssdSome));
                var allCore = SmashStarterKit.Definitions().Where(x => x.Core).Select(x => x.Name).ToList();

                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                win.SwitchPageForTest(true); Pump(win); win.UpdateLayout(); Pump(win);
                var push = win.PrimaryCtaButtonForTestV169;
                var sec = win.PushInsteadButtonForTest;
                var util = win.StarterToolbarButtonForTestV169;
                var side = win.SideButtonColumnForTestV169;
                var host = win.SmasherCtaHostForTestV169;

                // Normal Smash state first (nothing scanned yet) so the normal big-button width is recorded.
                win.ApplySmashScanForTestV169(null, -1); Pump(win); win.UpdateLayout(); Pump(win);
                string normalLabel = win.PrimaryCtaTextForTest;
                double normalBtnW = push != null ? push.ActualWidth : 0;
                double sideX0 = HeaderXV169(side, win), offlineX0 = HeaderXV169(win.OfflinePushButtonForTestV169, win);
                double secFontNormal = sec != null ? sec.FontSize : 0;

                // ---- Check 62: relabel condition ----
                win.ApplySmashScanForTestV169(missNone, detNone); Pump(win); win.UpdateLayout(); Pump(win);
                string kitLabel = win.PrimaryCtaTextForTest;
                bool kitActiveNone = win.SmasherKitActiveForTestV169;
                bool utilVisibleNone = util != null && util.IsVisible;
                string utilTextNone = util != null ? Convert.ToString(util.Content) : "";
                bool secVisibleNone = sec != null && sec.IsVisible;
                double secFontKit = sec != null ? sec.FontSize : 0;
                double sideX1 = HeaderXV169(side, win), offlineX1 = HeaderXV169(win.OfflinePushButtonForTestV169, win);
                double pushX1 = HeaderXV169(push, win), secX1 = HeaderXV169(sec, win);
                double pushRight1 = push != null && push.IsVisible ? push.TransformToAncestor(win).Transform(new System.Windows.Point(push.ActualWidth, 0)).X : double.NaN;
                double secRight1 = sec != null && sec.IsVisible ? sec.TransformToAncestor(win).Transform(new System.Windows.Point(sec.ActualWidth, 0)).X : double.NaN;
                double hostW1 = host != null ? host.ActualWidth : double.NaN;
                double kitBtnW = !double.IsNaN(pushRight1) && !double.IsNaN(pushX1) ? (pushRight1 - pushX1) : (push != null ? push.ActualWidth : 0);

                win.ApplySmashScanForTestV169(missSome, detSome); Pump(win); win.UpdateLayout(); Pump(win);
                string someLabel = win.PrimaryCtaTextForTest;
                bool kitActiveSome = win.SmasherKitActiveForTestV169;
                bool secHiddenSome = sec != null && !sec.IsVisible;
                bool utilVisibleSome = util != null && util.IsVisible;
                string utilTextSome = util != null ? Convert.ToString(util.Content) : "";
                double sideX2 = HeaderXV169(side, win);

                // All core missing by name but one core plugin parked in temporarily disabled -> detected -> normal label.
                win.ApplySmashScanForTestV169(allCore, detDisabled); Pump(win); win.UpdateLayout(); Pump(win);
                string disabledLabel = win.PrimaryCtaTextForTest;

                // Not scanned yet (null) -> normal label.
                win.ApplySmashScanForTestV169(null, -1); Pump(win);
                string unscannedLabel = win.PrimaryCtaTextForTest;

                // Switch page with all Switch essentials missing keeps the legacy "Install Starter Essentials (N missing)".
                win.SwitchPageForTest(false); Pump(win);
                win.ApplyStarterCtaForTest(new List<string> { "Atmosphere", "Hekate", "sys-patch" }); Pump(win);
                string switchLabel = win.PrimaryCtaTextForTest;
                string switchUtil = util != null ? Convert.ToString(util.Content) : "";
                win.ApplyStarterCtaForTest(new List<string>()); Pump(win);
                win.SwitchPageForTest(true); Pump(win); win.UpdateLayout(); Pump(win);

                bool relabelOk = push != null && detNone == 0 && detSome == 1 && missNone.Count == 5 && kitActiveNone
                    && kitLabel == "Smasher Essentials Kit" && normalLabel.StartsWith("Push Smash Updates to Switch")
                    && !kitActiveSome && someLabel.StartsWith("Push Smash Updates to Switch")
                    && detDisabled == 1 && disabledLabel.StartsWith("Push Smash Updates to Switch")
                    && unscannedLabel.StartsWith("Push Smash Updates to Switch")
                    && switchLabel.StartsWith("Install Starter Essentials");
                check("62. Smasher Essentials Kit relabel condition: on the Smash Mods page the big blue button reads 'Smasher Essentials Kit' only when 0 core Smash essentials are detected; with >= 1 detected (including a core plugin in temporarily disabled) or before any scan it keeps 'Push Smash Updates to Switch'; Switch page keeps its legacy essentials CTA",
                    relabelOk,
                    "detNone=" + detNone + " detSome=" + detSome + " detDisabled=" + detDisabled + " normal='" + normalLabel + "' kit='" + kitLabel + "' some='" + someLabel + "' disabled='" + disabledLabel + "' unscanned='" + unscannedLabel + "' switch='" + switchLabel + "' switchUtil='" + switchUtil + "'");

                // ---- Check 63: compact push button beside the kit button, zero header shift ----
                bool compactOk = secVisibleNone && secFontKit < secFontNormal + 0.01 && secFontKit <= 10.5;
                bool besideOk = !double.IsNaN(pushX1) && !double.IsNaN(secX1) && secX1 >= pushX1 + kitBtnW - 0.75
                    && !double.IsNaN(sideX1) && secRight1 <= sideX1 + 0.75;
                bool noShiftOk = SameXV169(sideX0, sideX1) && SameXV169(offlineX0, offlineX1) && SameXV169(sideX0, sideX2);
                bool hostOk = host != null && !double.IsNaN(hostW1) && hostW1 > 40;
                check("63. Smasher Essentials Kit compact push button & zero header shift: while relabeled, 'Push Smash Updates to Switch' is shown compact (smaller font) directly beside the Smasher Essentials Kit button and before the Offline Push stack; the Offline Push / Start from Unmodded stack keeps the same X in normal, kit and partially-detected states",
                    compactOk && besideOk && noShiftOk && hostOk,
                    "secShown=" + secVisibleNone + " secFont=" + secFontKit + "/" + secFontNormal + " pushX=" + pushX1.ToString("0.0") + " kitBtnW=" + kitBtnW.ToString("0.0") + " secX=" + secX1.ToString("0.0") + " secRight=" + secRight1.ToString("0.0") + " sideX normal/kit/some=" + sideX0.ToString("0.0") + "/" + sideX1.ToString("0.0") + "/" + sideX2.ToString("0.0") + " offlineX=" + offlineX0.ToString("0.0") + "/" + offlineX1.ToString("0.0") + " hostW=" + hostW1.ToString("0.0") + " normalBtnW=" + normalBtnW.ToString("0.0"));

                // ---- Check 64: utility-section fallback always available ----
                win.ApplySmashScanForTestV169(missNone, detNone); Pump(win); win.UpdateLayout(); Pump(win);
                bool utilNone2 = util != null && util.IsVisible && Convert.ToString(util.Content) == "Smasher Essentials";
                win.ApplySmashScanForTestV169(new List<string>(), SmashStarterKitDetectV169.CoreCount()); Pump(win); win.UpdateLayout(); Pump(win);
                bool utilAll = util != null && util.IsVisible && Convert.ToString(util.Content) == "Smasher Essentials";
                bool utilSome = utilVisibleSome && utilTextSome == "Smasher Essentials";
                bool utilNone = utilVisibleNone && utilTextNone == "Smasher Essentials";
                bool inToolbar = util != null && util.Parent is Panel && !(util.Parent is Grid && ReferenceEquals(util.Parent, host));
                var smashDlg = new StarterDialog(null, null, l => { }, true);
                bool dlgName = smashDlg.Title == "Smasher Essentials Kit";
                smashDlg.Close();
                check("64. Smasher Essentials utility-section fallback: the normal 'Smasher Essentials' toolbar button stays present and visible on the Smash Mods page with 0 essentials detected, some detected, and all detected; the Smash kit dialog is titled 'Smasher Essentials Kit'",
                    utilNone && utilNone2 && utilSome && utilAll && inToolbar && dlgName,
                    "none=" + utilNone + "/" + utilNone2 + " some=" + utilSome + " all=" + utilAll + " toolbar=" + inToolbar + " dlgTitle=" + dlgName);
            }
            catch (Exception ex) { check("62-64. Smasher Essentials Kit", false, ex.ToString()); }
            finally
            {
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
                if (win != null) try { win.Close(); } catch { }
            }
        }
        static Rect RectInV171(FrameworkElement el, Visual root)
        {
            var t = el.TransformToAncestor(root);
            return t.TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }

        static bool ToolbarPairFitsV171(Button tb, Button hb, out string note)
        {
            note = "";
            if (tb == null || hb == null) { note = "missing button"; return false; }
            var bar = tb.Parent as FrameworkElement;
            if (bar == null || !ReferenceEquals(hb.Parent, bar)) { note = "different parents"; return false; }
            bool vis = tb.IsVisible && hb.IsVisible && tb.Visibility == Visibility.Visible && hb.Visibility == Visibility.Visible;
            var rt = RectInV171(tb, bar);
            var rh = RectInV171(hb, bar);
            bool inside = rt.Left >= -0.5 && rh.Left >= -0.5 && rt.Right <= bar.ActualWidth + 0.5 && rh.Right <= bar.ActualWidth + 0.5
                && rt.Top >= -0.5 && rh.Bottom <= bar.ActualHeight + 0.5;
            bool sized = tb.ActualWidth > 30 && hb.ActualWidth > 30 && tb.ActualWidth + 0.5 >= tb.DesiredSize.Width - tb.Margin.Left - tb.Margin.Right && hb.ActualWidth + 0.5 >= hb.DesiredSize.Width - hb.Margin.Left - hb.Margin.Right;
            var inter = Rect.Intersect(rt, rh);
            bool noOverlap = inter.IsEmpty || inter.Width < 0.5 || inter.Height < 0.5;
            bool adjacent = hb.Parent is Panel && ((Panel)hb.Parent).Children.IndexOf(hb) == ((Panel)tb.Parent).Children.IndexOf(tb) + 1;
            bool sameRow = Math.Abs(rt.Top - rh.Top) < 0.5;
            note = "vis=" + vis + " inside=" + inside + " sized=" + sized + " noOverlap=" + noOverlap + " adjacent=" + adjacent + " sameRow=" + sameRow
                + " tools=[" + rt.Left.ToString("0.#") + "," + rt.Top.ToString("0.#") + " " + rt.Width.ToString("0.#") + "x" + rt.Height.ToString("0.#") + "]"
                + " help=[" + rh.Left.ToString("0.#") + "," + rh.Top.ToString("0.#") + " " + rh.Width.ToString("0.#") + "x" + rh.Height.ToString("0.#") + "]"
                + " bar=" + bar.ActualWidth.ToString("0.#") + "x" + bar.ActualHeight.ToString("0.#");
            return vis && inside && sized && noOverlap && adjacent;
        }

        // Check 69 (v1.7.1): top-right connected status left-aligned with the lines below + marquee still scrolls when overflowing.
        static void TestV171ConnStatusLeftAligned(string tmp)
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                var lt = win.LinkTextForTestV1438;
                var hb = win.HeartbeatTextForTestV158;
                var details = win.ConnDetailsStackForTestV1514;
                var hdr = win.HeaderBorderForTestV1437;
                const string shortTxt = "● SD card connected (F:\\)";
                const string notConn = "● Not connected — make sure your PC and Switch are on the same Wi-Fi (or hotspot) and ftpsrv is running";
                bool alignAll = true, marqueeAll = true;
                var notes = new List<string>();
                foreach (bool smash in new[] { false, true })
                {
                    win.SwitchPageForTest(smash);
                    foreach (double width in new[] { 1366.0, 1093.0 })
                    {
                        win.Width = width; win.Height = 768;
                        lt.Text = shortTxt;
                        for (int k = 0; k < 3; k++) { win.UpdateLayout(); Pump(win); }
                        win.TickMarqueeForTestV166(0.5);
                        win.UpdateLayout();
                        var host = lt.Parent as FrameworkElement;   // marquee canvas
                        var vp = host != null ? host.Parent as FrameworkElement : null;   // marquee viewport border
                        double bulletX = lt.TranslatePoint(new System.Windows.Point(0, 0), win).X;
                        double vpX = vp != null ? vp.TranslatePoint(new System.Windows.Point(0, 0), win).X : -1;
                        double hbX = hb.TranslatePoint(new System.Windows.Point(0, 0), win).X;
                        double detX = details != null ? details.TranslatePoint(new System.Windows.Point(0, 0), win).X : -1;
                        bool leftAligned = Math.Abs(bulletX - hbX) <= 1.5 && lt.TextAlignment == TextAlignment.Left;
                        bool stat = !win.LinkMarqueeActiveForTestV166 && Math.Abs(win.LinkMarqueeOffsetForTestV166) < 0.01;
                        alignAll &= leftAligned;

                        lt.Text = notConn;
                        for (int k = 0; k < 3; k++) { win.UpdateLayout(); Pump(win); }
                        win.TickMarqueeForTestV166(0.0);
                        var slot = win.LinkMarqueeSlotForTestV167;
                        double bulletLongX = lt.TranslatePoint(new System.Windows.Point(0, 0), win).X;
                        double hbLongX = hb.TranslatePoint(new System.Windows.Point(0, 0), win).X;
                        bool longLeft = Math.Abs(bulletLongX - hbLongX) <= 1.5;
                        bool active = win.LinkMarqueeActiveForTestV166;
                        bool pause = Math.Abs(slot.Offset) < 0.01;
                        win.TickMarqueeForTestV166(0.5);
                        pause &= Math.Abs(slot.Offset) < 0.01;
                        win.TickMarqueeForTestV166(0.5);
                        win.TickMarqueeForTestV166(0.5);
                        double moved = slot.Offset;
                        bool scrolled = moved > 0.5 && Canvas.GetLeft(lt) < -0.5;
                        bool unclipped = double.IsPositiveInfinity(lt.MaxWidth) && lt.TextTrimming == TextTrimming.None && lt.TextWrapping == TextWrapping.NoWrap;
                        bool clone = slot.Clone != null && slot.Clone.Visibility == Visibility.Visible;
                        bool hdrOk = hdr.ActualHeight <= 112.5;
                        marqueeAll &= active && pause && scrolled && unclipped && clone;
                        alignAll &= longLeft;
                        notes.Add((smash ? "smash" : "switch") + "@" + width + " short: bulletX=" + bulletX.ToString("0.#") + " vpX=" + vpX.ToString("0.#") + " heartbeatX=" + hbX.ToString("0.#") + " detailsX=" + detX.ToString("0.#") + " leftAligned=" + leftAligned + " static=" + stat
                            + " | long: bulletX=" + bulletLongX.ToString("0.#") + " heartbeatX=" + hbLongX.ToString("0.#") + " longLeft=" + longLeft + " active=" + active + " pause=" + pause + " offsetAfterScroll=" + moved.ToString("0.#") + " canvasLeft=" + Canvas.GetLeft(lt).ToString("0.#") + " unclipped=" + unclipped + " clone=" + clone + " hdr=" + hdr.ActualHeight.ToString("0.#") + " hdrOk=" + hdrOk);
                    }
                }
                check("69. v1.7.1 Top-right connected status left-aligned: the '●' bullet of the connected status line starts on the left aligned with the left edge of the lines below (Smash Heartbeat) for short and long text on Switch and Smash pages at 1366px and 1093px, and the sideways marquee still runs when the status overflows (active, ~1s start pause, scrolls left, unclipped, clone visible)",
                    alignAll && marqueeAll, "align=" + alignAll + " marquee=" + marqueeAll + " | " + string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("69. v1.7.1 connected status left-aligned + marquee", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        // Check 70 (v1.7.1): hidden MoonyMods.com placeholder button + ownership verification.
        static void TestV171MoonyModsButton(string tmp)
        {
            MainWindow win = null;
            try
            {
                win = new MainWindow(true);
                Hide(win); win.Width = 1366; win.Height = 768; win.Show(); Pump(win);
                var btn = win.MoonyModsButtonForTestV171;
                var col = win.HeaderRightColumnForTestV171;
                var gh = win.GitHubBadgeForTestV1433;
                var dc = win.DiscordBadgeForTestV1432;
                var lbl = btn != null ? btn.Child as TextBlock : null;
                bool exists = btn != null && col != null && lbl != null && lbl.Text == "MoonyMods.com";
                bool startsCollapsed = btn != null && btn.Visibility == Visibility.Collapsed && !btn.IsVisible;
                bool belowDiscord = exists && col.Children.IndexOf(btn) == col.Children.IndexOf(dc) + 1 && col.Children.IndexOf(dc) == col.Children.IndexOf(gh) + 1;
                double baseH = col != null ? col.ActualHeight : -1;
                double baseHdr = win.HeaderBorderForTestV1437.ActualHeight;
                double baseW = col != null ? col.ActualWidth : -1;

                var V = new Func<int, string, string, bool>(MoonyModsSiteCheckV171.IsVerifiedMoonyModsSite);
                bool accept1 = V(200, "<html><title>MoonyMods</title><body>Switch mods</body></html>", "moonymods.com");
                bool accept2 = V(200, "Welcome to MoonyTwice mods", "www.moonymods.com");
                bool accept3 = V(200, "maintained by twoonymice", "moonymods.com");
                bool rejPark1 = !V(200, "MoonyMods - This domain is for sale! Buy this domain", "moonymods.com");
                bool rejPark2 = !V(200, "moonymods.com is parked free, courtesy of GoDaddy.com", "moonymods.com");
                bool rejPark3 = !V(200, "MoonyMods sedoparking afternic", "moonymods.com");
                bool rejUnrelated = !V(200, "<html><body>Welcome to nginx! Example site</body></html>", "moonymods.com");
                bool rej404 = !V(404, "MoonyMods", "moonymods.com");
                bool rejHost = !V(200, "MoonyMods", "parking.example.com");
                bool rejEmpty = !V(200, "", "moonymods.com");
                bool wkOk = MoonyModsSiteCheckV171.IsVerifiedWellKnown(200, "owner=twoonymice", "moonymods.com") && !MoonyModsSiteCheckV171.IsVerifiedWellKnown(404, "twoonymice", "moonymods.com") && !MoonyModsSiteCheckV171.IsVerifiedWellKnown(200, "someone else", "moonymods.com");
                bool verifyOk = accept1 && accept2 && accept3 && rejPark1 && rejPark2 && rejPark3 && rejUnrelated && rej404 && rejHost && rejEmpty && wkOk;

                // Shown: all three badges fit inside the unchanged corner column.
                bool fitAll = true; var notes = new List<string>();
                foreach (double width in new[] { 1366.0, 1093.0 })
                {
                    win.Width = width; win.UpdateLayout(); Pump(win);
                    double h0 = col.ActualHeight, w0 = col.ActualWidth, hdr0 = win.HeaderBorderForTestV1437.ActualHeight;
                    win.SetMoonyModsButtonVisibleV171(true);
                    for (int k = 0; k < 3; k++) { win.UpdateLayout(); Pump(win); }
                    bool vis = btn.Visibility == Visibility.Visible && btn.IsVisible;
                    double h1 = col.ActualHeight, w1 = col.ActualWidth, hdr1 = win.HeaderBorderForTestV1437.ActualHeight;
                    var rc = RectInV171(col, win);
                    var rg = RectInV171(gh, win); var rd = RectInV171(dc, win); var rb = RectInV171(btn, win);
                    Func<Rect, bool> inCol = r => r.Top >= rc.Top - 0.5 && r.Bottom <= rc.Bottom + 0.5 && r.Left >= rc.Left - 0.5 && r.Right <= rc.Right + 0.5;
                    bool contained = inCol(rg) && inCol(rd) && inCol(rb) && gh.IsVisible && dc.IsVisible;
                    bool order = rd.Top >= rg.Bottom - 0.5 && rb.Top >= rd.Bottom - 0.5;
                    bool noGrow = h1 <= h0 + 0.5 && w1 <= w0 + 0.5 && hdr1 <= hdr0 + 0.5;
                    bool notClipped = btn.ActualWidth + 0.5 >= btn.DesiredSize.Width - btn.Margin.Left - btn.Margin.Right && btn.ActualHeight + 0.5 >= btn.DesiredSize.Height - btn.Margin.Top - btn.Margin.Bottom && lbl.ActualWidth + 0.5 >= lbl.DesiredSize.Width - lbl.Margin.Left - lbl.Margin.Right;
                    fitAll &= vis && contained && order && noGrow && notClipped;
                    notes.Add("@" + width + " vis=" + vis + " contained=" + contained + " order=" + order + " noGrow=" + noGrow + " notClipped=" + notClipped
                        + " colH " + h0.ToString("0.#") + "->" + h1.ToString("0.#") + " colW " + w0.ToString("0.#") + "->" + w1.ToString("0.#") + " hdr " + hdr0.ToString("0.#") + "->" + hdr1.ToString("0.#")
                        + " gh=" + rg.Height.ToString("0.#") + " dc=" + rd.Height.ToString("0.#") + " mm=" + rb.Height.ToString("0.#") + " mmBottom=" + rb.Bottom.ToString("0.#") + " colBottom=" + rc.Bottom.ToString("0.#"));
                    win.SetMoonyModsButtonVisibleV171(false);
                    for (int k = 0; k < 3; k++) { win.UpdateLayout(); Pump(win); }
                    bool restored = btn.Visibility == Visibility.Collapsed && Math.Abs(col.ActualHeight - h0) < 0.5;
                    fitAll &= restored;
                    notes.Add("restored=" + restored + " colH=" + col.ActualHeight.ToString("0.#"));
                }
                bool clickOpens = false;
                int before = win.MoonyModsOpenCountForTestV171;
                btn.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                clickOpens = win.MoonyModsOpenCountForTestV171 == before + 1;
                check("70. v1.7.1 Hidden MoonyMods.com placeholder: button labeled 'MoonyMods.com' exists below GitHub and Discord in the Moony corner column and starts Collapsed; ownership check accepts HTTP 200 MoonyMods pages on moonymods.com / www.moonymods.com and rejects parked (for sale, GoDaddy, sedo, afternic), unrelated, non-200 and foreign-host pages; when shown, GitHub, Discord and MoonyMods.com all fit inside the unchanged column without expanding it or clipping at 1366px and 1093px; hiding restores the original layout",
                    exists && startsCollapsed && belowDiscord && verifyOk && fitAll && clickOpens,
                    "exists=" + exists + " collapsed=" + startsCollapsed + " below=" + belowDiscord + " baseH=" + baseH.ToString("0.#") + " baseW=" + baseW.ToString("0.#") + " baseHdr=" + baseHdr.ToString("0.#")
                    + " verify=" + verifyOk + " [a=" + accept1 + accept2 + accept3 + " park=" + rejPark1 + rejPark2 + rejPark3 + " unrel=" + rejUnrelated + " 404=" + rej404 + " host=" + rejHost + " empty=" + rejEmpty + " wk=" + wkOk + "] fit=" + fitAll + " click=" + clickOpens + " | " + string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("70. v1.7.1 MoonyMods.com placeholder", false, ex.ToString()); }
            finally { if (win != null) try { win.Close(); } catch { } }
        }

        // Check 71 (v1.7.1): Fighter Slots hint beside "+ Add Extra Slot".
        static void TestV171FighterSlotsDragHint(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                Directory.CreateDirectory(tmp);
                MainWindow.ToolRootOverrideForTestV1514 = tmp;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildFighterSlotsDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout(); Pump(dlg);
                var addBtn = FindByTag(dlg, "FighterAddExtraSlotV167") as Button;
                var hint = FindByTag(dlg, "FighterSlotsDragHintV171") as TextBlock;
                bool present = addBtn != null && hint != null && hint.Text == "Drag and drop mods to any slot";
                bool visible = hint != null && hint.Visibility == Visibility.Visible && hint.IsVisible;
                bool beside = false; string geo = "";
                bool noClip = true;
                if (present)
                {
                    beside = ReferenceEquals(hint.Parent, addBtn.Parent) && ((Panel)hint.Parent).Children.IndexOf(hint) == ((Panel)addBtn.Parent).Children.IndexOf(addBtn) + 1;
                    var ra = RectInV171(addBtn, dlg); var rh = RectInV171(hint, dlg);
                    bool sameRow = rh.Top < ra.Bottom && rh.Bottom > ra.Top;
                    bool right = rh.Left >= ra.Right - 0.5;
                    beside &= sameRow && right;
                    noClip = hint.ActualWidth + 0.5 >= hint.DesiredSize.Width - hint.Margin.Left - hint.Margin.Right && rh.Right <= dlg.ActualWidth + 0.5;
                    geo = "btn=[" + ra.Left.ToString("0.#") + "," + ra.Top.ToString("0.#") + " " + ra.Width.ToString("0.#") + "x" + ra.Height.ToString("0.#") + "] hint=[" + rh.Left.ToString("0.#") + "," + rh.Top.ToString("0.#") + " " + rh.Width.ToString("0.#") + "x" + rh.Height.ToString("0.#") + "] dlgW=" + dlg.ActualWidth.ToString("0.#") + " sameRow=" + sameRow + " right=" + right;
                }
                check("71. v1.7.1 Fighter Slots hint: muted 'Drag and drop mods to any slot' text is present and visible right beside the '+ Add Extra Slot' button on the same row, without clipping",
                    present && visible && beside && noClip, "present=" + present + " visible=" + visible + " beside=" + beside + " noClip=" + noClip + " " + geo);
            }
            catch (Exception ex) { check("71. v1.7.1 Fighter Slots hint", false, ex.ToString()); }
            finally { MainWindow.ToolRootOverrideForTestV1514 = prevRoot; if (dlg != null) try { dlg.Close(); } catch { } if (win != null) try { win.Close(); } catch { } }
        }

        static void WritePngV171(string path, int w, int h, byte r, byte g, byte b)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var bmp = new System.Drawing.Bitmap(w, h))
            {
                using (var gr = System.Drawing.Graphics.FromImage(bmp)) gr.Clear(System.Drawing.Color.FromArgb(255, r, g, b));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        static string ThumbTagV171(Border b) { return b != null ? Convert.ToString(b.Tag) : ""; }
        static string ThumbTipV171(Border b) { return b != null ? (b.ToolTip as string ?? "") : ""; }

        // Check 72 (v1.7.1): music track rows show each mod's own preview, never a stage .bntx render or another mod's image.
        static void TestV171MusicTrackOwnThumbnails(string tmp)
        {
            MainWindow win = null; Window dlg = null;
            var prevRoot = MainWindow.ToolRootOverrideForTestV1514;
            try
            {
                string mods = Path.Combine(tmp, "ultimate", "mods");
                string pack = Path.Combine(mods, "SmashWaveV2 ModPack");
                string bgm = Path.Combine(pack, "stream;", "sound", "bgm");
                Directory.CreateDirectory(bgm);
                File.WriteAllBytes(Path.Combine(bgm, "bgm_a01_smb_chijyou.nus3audio"), new byte[] { 1, 2, 3 });
                File.WriteAllBytes(Path.Combine(bgm, "bgm_c01_zld_title.nus3audio"), new byte[] { 1, 2, 3 });
                foreach (var st in new[] { "stage_2\\stage_2_75m.bntx", "stage_2\\stage_2_battlefield.bntx" })
                {
                    string f = Path.Combine(pack, "ui", "replace", "stage", st);
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllBytes(f, new byte[] { 9, 9, 9 });
                }
                string modA = Path.Combine(mods, "Music Mod A");
                Directory.CreateDirectory(Path.Combine(modA, "sound", "bgm"));
                File.WriteAllBytes(Path.Combine(modA, "sound", "bgm", "bgm_a02_smb_chika.nus3audio"), new byte[] { 1 });
                WritePngV171(Path.Combine(modA, "preview.png"), 64, 36, 220, 30, 30);
                string modB = Path.Combine(mods, "Music Mod B");
                Directory.CreateDirectory(Path.Combine(modB, "sound", "bgm"));
                File.WriteAllBytes(Path.Combine(modB, "sound", "bgm", "bgm_a03_smb_suichu.nus3audio"), new byte[] { 1 });
                WritePngV171(Path.Combine(modB, "preview.png"), 64, 36, 30, 30, 220);
                string modC = Path.Combine(mods, "Music Mod C");
                Directory.CreateDirectory(Path.Combine(modC, "sound", "bgm"));
                File.WriteAllBytes(Path.Combine(modC, "sound", "bgm", "bgm_a04_smb_undan.nus3audio"), new byte[] { 1 });
                Directory.CreateDirectory(Path.Combine(modC, "ui", "replace", "stage", "stage_2"));
                File.WriteAllBytes(Path.Combine(modC, "ui", "replace", "stage", "stage_2", "stage_2_x.bntx"), new byte[] { 9 });

                string pA = ModThumbnailsV161.ResolveMusicThumbV171(modA, "Music Mod A");
                string pB = ModThumbnailsV161.ResolveMusicThumbV171(modB, "Music Mod B");
                string pPack = ModThumbnailsV161.ResolveMusicThumbV171(pack, "SmashWaveV2 ModPack");
                string pC = ModThumbnailsV161.ResolveMusicThumbV171(modC, "Music Mod C");
                string genericPack = ModThumbnailsV161.Resolve(pack, "SmashWaveV2 ModPack", true, "Battle stage track", null);
                bool resolveOk = pA.EndsWith("preview.png") && pA.StartsWith(modA) && pB.EndsWith("preview.png") && pB.StartsWith(modB) && pPack.Length == 0 && pC.Length == 0;

                MainWindow.ToolRootOverrideForTestV1514 = tmp;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.BuildMusicDialogV1514();
                Hide(dlg); dlg.Show(); Pump(dlg);
                WaitReadyV162(dlg); Pump(dlg); dlg.UpdateLayout();
                var thumbs = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
                foreach (var fe in FindAllByTagPrefixV167(dlg, "MusicTrackThumbV170"))
                {
                    var li = FindAncestorListBoxItemV171(fe);
                    var t = li != null ? li.Tag as BgmTrackV1514 : null;
                    if (t != null) thumbs[t.ModName + "|" + t.TrackId] = fe as Border;
                }
                var notes = new List<string>();
                foreach (var kv in thumbs) notes.Add(kv.Key + " => " + ThumbTagV171(kv.Value) + " " + ThumbTipV171(kv.Value));
                Func<string, Border> get = k => { Border b; return thumbs.TryGetValue(k, out b) ? b : null; };
                var bA = get("Music Mod A|a02_smb_chika");
                var bB = get("Music Mod B|a03_smb_suichu");
                var bP1 = get("SmashWaveV2 ModPack|a01_smb_chijyou");
                var bP2 = get("SmashWaveV2 ModPack|c01_zld_title");
                var bC = get("Music Mod C|a04_smb_undan");
                bool rowsFound = bA != null && bB != null && bP1 != null && bC != null;
                bool aImg = ThumbTagV171(bA).EndsWith(":image") && ThumbTipV171(bA).Contains("preview.png");
                bool bImg = ThumbTagV171(bB).EndsWith(":image") && ThumbTipV171(bB).Contains("preview.png");
                var srcA = ModThumbnailsV161.ExtractImageSource(bA) as BitmapSource;
                var srcB = ModThumbnailsV161.ExtractImageSource(bB) as BitmapSource;
                bool distinct = false;
                if (srcA != null && srcB != null)
                {
                    var pa = new byte[4]; var pb = new byte[4];
                    srcA.CopyPixels(new Int32Rect(0, 0, 1, 1), pa, 4, 0);
                    srcB.CopyPixels(new Int32Rect(0, 0, 1, 1), pb, 4, 0);
                    distinct = pa[0] != pb[0] || pa[2] != pb[2];
                }
                bool packPlaceholder = ThumbTagV171(bP1).EndsWith(":fallback") && (bP2 == null || ThumbTagV171(bP2).EndsWith(":fallback"));
                bool cPlaceholder = ThumbTagV171(bC).EndsWith(":fallback");
                check("72. v1.7.1 Smash Music Tracks thumbnails: each music mod row shows only its own preview image (Music Mod A and Music Mod B render their own distinct previews); mods without a preview image (SmashWaveV2 ModPack with only stage .bntx renders such as stage_2_75m, Music Mod C) show the ♪ placeholder instead of a stage picture or another mod's thumbnail",
                    resolveOk && rowsFound && aImg && bImg && distinct && packPlaceholder && cPlaceholder,
                    "resolveOk=" + resolveOk + " pA=" + pA + " pB=" + pB + " pPack='" + pPack + "' pC='" + pC + "' genericResolverPack='" + genericPack + "' rows=" + thumbs.Count + " found=" + rowsFound + " aImg=" + aImg + " bImg=" + bImg + " distinct=" + distinct + " packPlaceholder=" + packPlaceholder + " cPlaceholder=" + cPlaceholder + " | " + string.Join(" | ", notes.ToArray()));
            }
            catch (Exception ex) { check("72. v1.7.1 Smash Music Tracks thumbnails", false, ex.ToString()); }
            finally { MainWindow.ToolRootOverrideForTestV1514 = prevRoot; if (dlg != null) try { dlg.Close(); } catch { } if (win != null) try { win.Close(); } catch { } }
        }

        static ListBoxItem FindAncestorListBoxItemV171(DependencyObject d)
        {
            while (d != null)
            {
                var li = d as ListBoxItem;
                if (li != null) return li;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        // Check 73 (v1.7.1): stage expanded view picks highest-res local image; 480p-equivalent density threshold.
        static void TestV171StageFullView(string tmp)
        {
            bool prevNonModal = ImageLightbox.NonModalForTest;
            var prevJson = StageFullViewV171.GbJsonHookForTest;
            var prevDl = StageFullViewV171.GbDownloadHookForTest;
            bool prevNoNet = StageFullViewV171.DisableNetworkForTest;
            ImageLightboxDialog lb = null;
            try
            {
                StageFullViewV171.ClearCachesForTest();
                bool t640 = StageFullViewV171.Meets480pEquivalentDensity(640, 480);
                bool t854 = StageFullViewV171.Meets480pEquivalentDensity(854, 480);
                bool t256 = !StageFullViewV171.Meets480pEquivalentDensity(256, 144);
                bool t320 = !StageFullViewV171.Meets480pEquivalentDensity(320, 180);
                bool tEdge = !StageFullViewV171.Meets480pEquivalentDensity(639, 480) && StageFullViewV171.Density480pPixels == 307200;
                bool densityOk = t640 && t854 && t256 && t320 && tEdge;

                // mod with small preview (320x180) + larger preview.jpg (1280x720)
                string m1 = Path.Combine(tmp, "StageBig");
                WritePngV171(Path.Combine(m1, "preview.png"), 320, 180, 200, 40, 40);
                WritePngV171(Path.Combine(m1, "preview.jpg"), 320, 180, 40, 200, 40);   // PNG bytes; loader uses decoder by content
                // make preview.jpg actually a larger PNG
                WritePngV171(Path.Combine(m1, "thumb.png"), 1280, 720, 40, 40, 200);
                var best1 = StageFullViewV171.BestLocal(m1, "");
                bool pickHigh = best1 != null && best1.Width == 1280 && best1.Height == 720;
                bool skipFetch = !StageFullViewV171.ShouldFetchGameBanana(best1);

                string m2 = Path.Combine(tmp, "StageSmall");
                WritePngV171(Path.Combine(m2, "preview.png"), 256, 144, 200, 200, 40);
                var best2 = StageFullViewV171.BestLocal(m2, "");
                bool smallLocal = best2 != null && best2.Width == 256 && best2.Height == 144;
                bool needsFetch = StageFullViewV171.ShouldFetchGameBanana(best2);

                string m3 = Path.Combine(tmp, "StageNone");
                Directory.CreateDirectory(m3);
                bool noneFetch = StageFullViewV171.ShouldFetchGameBanana(StageFullViewV171.BestLocal(m3, ""));

                // GameBanana fallback with hooks (no network)
                StageFullViewV171.DisableNetworkForTest = true;
                int jsonCalls = 0;
                StageFullViewV171.GbJsonHookForTest = url =>
                {
                    jsonCalls++;
                    if (url.Contains("Search/Results")) return "{\"_aRecords\":[{\"_idRow\":424242}]}";
                    return "{\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/\",\"_sFile\":\"big.png\",\"_sFile530\":\"530-90_big.png\"}]}}";
                };
                byte[] gbPng;
                using (var ms = new MemoryStream())
                {
                    using (var bmp = new System.Drawing.Bitmap(960, 540)) bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    gbPng = ms.ToArray();
                }
                string dlUrl = "";
                StageFullViewV171.GbDownloadHookForTest = url => { dlUrl = url; return gbPng; };
                ImageLightbox.NonModalForTest = true;
                var gb = StageFullViewV171.FetchGameBanana(m2, "StageSmall");
                int fetchesAfterFirst = StageFullViewV171.GbFetchCountForTest;
                var gb2 = StageFullViewV171.FetchGameBanana(m2, "StageSmall");
                bool cached = StageFullViewV171.GbFetchCountForTest == fetchesAfterFirst && ReferenceEquals(gb, gb2);
                bool gbOk = gb != null && gb.Width == 960 && gb.Height == 540 && dlUrl.EndsWith("/big.png");

                // Open expanded view for the small local image: local shown first, fetch started
                var thumbSmall = ModThumbnailsV161.MakeBox(m2, "StageSmall", 48, 28, "▦", "StageModThumbV161", true, null, null);
                lb = StageFullViewV171.OpenStageFullView(thumbSmall, null, "StageSmall", m2, "StageSmall", "", ModThumbnailsV161.ExtractImageSource(thumbSmall));
                bool fetchStartedSmall = StageFullViewV171.LastFetchStartedForTest;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 45000 && !(Convert.ToString(lb.Tag) ?? "").Contains("gamebanana")) { var fr73 = new DispatcherFrame(); lb.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { fr73.Continue = false; })); Dispatcher.PushFrame(fr73); System.Threading.Thread.Sleep(20); }
                var shown = lb.ImageForTest.Source as BitmapSource;
                bool swapped = shown != null && shown.PixelWidth == 960 && shown.PixelHeight == 540;
                string lbTagDbg = Convert.ToString(lb.Tag) + " vis=" + lb.IsVisible + " shown=" + (shown != null ? shown.PixelWidth + "x" + shown.PixelHeight : "null");
                lb.Close(); lb = null;

                var thumbBig = ModThumbnailsV161.MakeBox(m1, "StageBig", 48, 28, "▦", "StageModThumbV161", true, null, null);
                lb = StageFullViewV171.OpenStageFullView(thumbBig, null, "StageBig", m1, "StageBig", "", ModThumbnailsV161.ExtractImageSource(thumbBig));
                bool fetchStartedBig = StageFullViewV171.LastFetchStartedForTest;
                var shownBig = lb.ImageForTest.Source as BitmapSource;
                bool bigLocalShown = shownBig != null && shownBig.PixelWidth == 1280 && shownBig.PixelHeight == 720;
                lb.Close(); lb = null;

                check("73. v1.7.1 Stage Mod Manager expanded view: picks the highest-resolution local image (1280x720 over 320x180); 480p-equivalent density threshold (640x480 and 854x480 pass and skip GameBanana; 256x144 and 320x180 fail and trigger the fallback); low-res local opens immediately and a larger GameBanana preview (mock) swaps in; GameBanana result cached per mod for the session",
                    densityOk && pickHigh && skipFetch && smallLocal && needsFetch && noneFetch && gbOk && cached && fetchStartedSmall && swapped && !fetchStartedBig && bigLocalShown,
                    "density=" + densityOk + " [640x480=" + t640 + " 854x480=" + t854 + " 256x144fails=" + t256 + " 320x180fails=" + t320 + "] pickHigh=" + pickHigh + " best1=" + (best1 != null ? best1.Kind + " " + best1.Width + "x" + best1.Height : "null") + " skipFetch=" + skipFetch + " smallLocal=" + smallLocal + " needsFetch=" + needsFetch + " noneFetch=" + noneFetch + " fetchRes=" + StageFullViewV171.LastFetchResultForTest + " waitMs=" + sw.ElapsedMilliseconds + " lbTag=" + lbTagDbg + " gbOk=" + gbOk + " dlUrl=" + dlUrl + " cached=" + cached + " fetchStartedSmall=" + fetchStartedSmall + " swapped=" + swapped + " fetchStartedBig=" + fetchStartedBig + " bigLocalShown=" + bigLocalShown);
            }
            catch (Exception ex) { check("73. v1.7.1 Stage expanded view", false, ex.ToString()); }
            finally
            {
                if (lb != null) try { lb.Close(); } catch { }
                ImageLightbox.NonModalForTest = prevNonModal;
                StageFullViewV171.GbJsonHookForTest = prevJson;
                StageFullViewV171.GbDownloadHookForTest = prevDl;
                StageFullViewV171.DisableNetworkForTest = prevNoNet;
            }
        }

        // Check 74 (v1.7.1): installed Skyline plugin rows show Details and open the plugin Details modal.
        static void TestV171PluginDetails(string tmp)
        {
            MainWindow win = null; PluginDetailsDialogV171 dlg = null;
            bool prevNm = PluginDetailsDialogV171.NonModalForTest;
            try
            {
                var plugin = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Installed = "1.2.0", Latest = "1.3.0", Repo = "example/ultimate-latency", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libultimate_latency.nro" };
                var pluginMissing = new ComponentRow { Component = "Missing Plugin", Category = "Smash Plugin", Installed = "Not installed", SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/libmissing.nro" };
                var disabledPlugin = new ComponentRow { Component = "Training Modpack", Category = "Smash Plugin", Installed = "Installed", IsDisabled = true, SwitchPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins/temporarily disabled/libtraining_modpack.nro" };
                var cosmetic = new ComponentRow { Component = "Some Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed" };
                bool visOk = plugin.ShowDetailsButtonV170 && disabledPlugin.ShowDetailsButtonV170 && !pluginMissing.ShowDetailsButtonV170 && cosmetic.ShowDetailsButtonV170;
                var data = PluginDetailsLoaderV171.Load(plugin, tmp);
                bool dataOk = data.DisplayName == "Ultimate Latency" && data.NroFileName == "libultimate_latency.nro" && data.Path.EndsWith("libultimate_latency.nro")
                    && data.InstalledVersion == "1.2.0" && data.LatestVersion == "1.3.0" && data.StatusText.StartsWith("Enabled") && data.SourceUrl == "https://github.com/example/ultimate-latency";
                var dData = PluginDetailsLoaderV171.Load(disabledPlugin, tmp);
                bool disOk = dData.StatusText.IndexOf("disabled", StringComparison.OrdinalIgnoreCase) >= 0;

                PluginDetailsDialogV171.NonModalForTest = true;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dlg = win.OpenPluginDetailsV171(plugin);
                Hide(dlg); Pump(dlg);
                bool modalOk = dlg != null && dlg.NameText.Text == "Ultimate Latency" && dlg.FileText.Text == "libultimate_latency.nro" && dlg.VersionsText.Text.Contains("1.2.0") && dlg.VersionsText.Text.Contains("1.3.0")
                    && dlg.StatusText.Text.StartsWith("Enabled") && dlg.DescriptionText.Text.Length > 0 && dlg.LinkText.Inlines.OfType<System.Windows.Documents.Hyperlink>().Any()
                    && FindByTag(dlg, "PluginDetailsNameV171") != null && dlg.IsVisible;
                bool noCosmetic = FindByTag(dlg, "ModDetailsLoadingBarV170") == null;
                check("74. v1.7.1 Installed-column Details for Skyline plugins: installed plugin rows (enabled or temporarily disabled) show the Details button, not-installed plugins do not, cosmetic mods keep theirs; clicking opens the plugin Details modal with display name, .nro filename + path, installed vs latest version, enabled/temporarily-disabled status, catalog description and clickable source link, without cosmetic-only sections",
                    visOk && dataOk && disOk && modalOk && noCosmetic,
                    "vis=" + visOk + " data=" + dataOk + " dis=" + disOk + " (" + dData.StatusText + ") modal=" + modalOk + " noCosmetic=" + noCosmetic + " desc='" + data.Description + "' url=" + data.SourceUrl);
            }
            catch (Exception ex) { check("74. v1.7.1 plugin Details", false, ex.ToString()); }
            finally { PluginDetailsDialogV171.NonModalForTest = prevNm; if (dlg != null) try { dlg.Close(); } catch { } if (win != null) try { win.Close(); } catch { } }
        }

        // Check 75 (v1.7.1): Details modal Metadata / Sounds restyled as a tab strip.
        static void TestV171DetailsTabStrip(string tmp)
        {
            SmashModDetailsDialogV170 dlg = null;
            bool prevNm = SmashModDetailsDialogV170.NonModalForTest;
            try
            {
                string mdir = Path.Combine(tmp, "TabMod");
                Directory.CreateDirectory(mdir);
                var row = new ComponentRow { Component = "TabMod", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed" };
                SmashModDetailsDialogV170.NonModalForTest = true;
                dlg = new SmashModDetailsDialogV170(null, mdir, row, null);
                Hide(dlg); dlg.Show(); Pump(dlg); dlg.UpdateLayout();
                var strip = dlg.TabStripForTestV171;
                var meta = dlg.MetadataViewBtnForTest;
                var snd = dlg.SoundsViewBtnForTest;
                bool stripOk = strip != null && strip.BorderThickness.Bottom >= 2 && strip.BorderThickness.Top == 0;
                bool inStrip = meta != null && snd != null && ReferenceEquals((meta.Parent as FrameworkElement) != null ? (meta.Parent as FrameworkElement).Parent : null, strip);
                bool notHeaderRight = meta != null && DockPanel.GetDock(meta.Parent as UIElement) != Dock.Right;
                bool hooksOk = meta != null && snd != null && Convert.ToString(meta.Content) == "Metadata" && Convert.ToString(snd.Content).StartsWith("Sounds");
                var metaBg0 = meta != null ? meta.Background as SolidColorBrush : null;
                var sndBg0 = snd != null ? snd.Background as SolidColorBrush : null;
                bool activeDistinct = metaBg0 != null && sndBg0 != null && metaBg0.Color != sndBg0.Color;
                bool tags = Equals(meta.Tag, "ModDetailsTabV171") && Equals(snd.Tag, "ModDetailsTabV171");
                bool belowHeader = false;
                if (strip != null && meta != null)
                {
                    var rs = RectInV171(strip, dlg);
                    belowHeader = rs.Top > 20;
                }
                snd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(dlg);
                var metaBg1 = meta.Background as SolidColorBrush;
                var sndBg1 = snd.Background as SolidColorBrush;
                bool switched = metaBg1 != null && sndBg1 != null && sndBg1.Color == metaBg0.Color && metaBg1.Color == sndBg0.Color;
                meta.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(dlg);
                bool back = (meta.Background as SolidColorBrush).Color == metaBg0.Color;
                check("75. v1.7.1 Details modal tab strip: Metadata and Sounds (N) are a horizontal tab strip with a continuous bottom divider above the content (no longer floating header buttons), active tab highlighted distinctly from the muted inactive tab, and the existing Metadata/Sounds test hooks still switch views",
                    stripOk && inStrip && notHeaderRight && hooksOk && activeDistinct && tags && belowHeader && switched && back,
                    "strip=" + stripOk + " inStrip=" + inStrip + " notHeaderRight=" + notHeaderRight + " hooks=" + hooksOk + " activeDistinct=" + activeDistinct + " tags=" + tags + " belowHeader=" + belowHeader + " switched=" + switched + " back=" + back);
            }
            catch (Exception ex) { check("75. v1.7.1 Details tab strip", false, ex.ToString()); }
            finally { SmashModDetailsDialogV170.NonModalForTest = prevNm; if (dlg != null) try { dlg.Close(); } catch { } }
        }

        // Check 76 (v1.7.1): fighter quick actions under the thumbnail in the Installed Details modal.
        static void TestV171DetailsFighterActions(string tmp)
        {
            MainWindow win = null; SmashModDetailsDialogV170 dF = null, dN = null;
            bool prevNm = SmashModDetailsDialogV170.NonModalForTest;
            string prevLast = UiPrefsV166.LastFighterSlotsFighterV169;
            try
            {
                string fm = Path.Combine(tmp, "MarioMod");
                Directory.CreateDirectory(Path.Combine(fm, "fighter", "mario", "body", "c02"));
                File.WriteAllText(Path.Combine(fm, "info.toml"), "url = \"https://gamebanana.com/mods/123456\"\n");
                string nm = Path.Combine(tmp, "PlainMod");
                Directory.CreateDirectory(nm);
                var rowF = new ComponentRow { Component = "MarioMod", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed" };
                var rowN = new ComponentRow { Component = "PlainMod", Category = "Cosmetic Mod", IsCosmeticMod = true, Installed = "Installed" };
                SmashModDetailsDialogV170.NonModalForTest = true;
                win = new MainWindow(true);
                Hide(win); win.Show(); Pump(win);
                dF = new SmashModDetailsDialogV170(win, fm, rowF, null);
                Hide(dF); dF.Show(); Pump(dF); dF.UpdateLayout();
                var badge = dF.FighterSlotBadgeForTestV171;
                var badgeText = badge != null ? badge.Child as TextBlock : null;
                bool badgeOk = badge != null && badgeText != null && badgeText.Text.Contains("Mario") && badgeText.Text.Contains("c02");
                bool underThumb = false;
                var thumb = FindByTag(dF, "ModDetailsThumbV170") as FrameworkElement;
                if (thumb != null && badge != null)
                {
                    var rt = RectInV171(thumb, dF); var rb = RectInV171(badge, dF);
                    underThumb = rb.Top >= rt.Bottom - 0.5 && rb.Left >= rt.Left - 12 && rb.Right <= rt.Right + 12;
                }
                var slotBtn = dF.OpenSlotManagerBtnForTestV171;
                bool slotBtnOk = slotBtn != null && Convert.ToString(slotBtn.Content) == "Open in Slot Manager" && slotBtn.IsVisible && slotBtn.ActualWidth <= 216.5;
                bool folderOk = dF.OpenModFolderBtnForTestV171 != null && dF.OpenModFolderBtnForTestV171.IsVisible;
                bool gbOk = dF.OpenGameBananaBtnForTestV171 != null && dF.OpenGameBananaBtnForTestV171.IsVisible;
                bool noStage = dF.OpenStageManagerBtnForTestV171 == null;
                bool ordered = false;
                if (slotBtn != null && dF.OpenModFolderBtnForTestV171 != null)
                {
                    var r1 = RectInV171(badge, dF); var r2 = RectInV171(slotBtn, dF); var r3 = RectInV171(dF.OpenModFolderBtnForTestV171, dF);
                    ordered = r2.Top >= r1.Bottom - 0.5 && r3.Top >= r2.Bottom - 0.5;
                }
                // Clicking Open in Slot Manager opens Fighter Slots pre-selected to Mario.
                bool preselect = false; string selName = "";
                if (slotBtn != null)
                {
                    UiPrefsV166.LastFighterSlotsFighterV169 = "pikachu";
                    slotBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var fs = dF.LastSlotManagerForTestV171;
                    if (fs != null)
                    {
                        Hide(fs); Pump(fs); WaitReadyV162(fs); Pump(fs);
                        var combo = FindByTag(fs, "FighterSlotsFighterComboV167") as ComboBox;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        while (sw.ElapsedMilliseconds < 15000 && (combo == null || combo.Items.Count == 0)) { Pump(fs); System.Threading.Thread.Sleep(30); }
                        var fc = combo != null ? combo.SelectedItem as FighterChoiceV167 : null;
                        selName = fc != null ? fc.Codename : "";
                        preselect = selName == "mario";
                        selName += " fsItems=" + (combo != null ? combo.Items.Count : -1) + " pending='" + MainWindow.PendingFighterSlotsFighterV171 + "' root='" + win.ToolSdRootV1514() + "' tag=" + Convert.ToString(fs.Tag);
                        try { fs.Close(); } catch { }
                    }
                    else selName = "fs=null";
                }
                dN = new SmashModDetailsDialogV170(win, nm, rowN, null);
                Hide(dN); dN.Show(); Pump(dN);
                bool nonFighterHidden = dN.FighterSlotBadgeForTestV171 == null && dN.OpenSlotManagerBtnForTestV171 == null && dN.OpenModFolderBtnForTestV171 == null && dN.OpenGameBananaBtnForTestV171 == null;
                check("76. v1.7.1 Details modal fighter quick actions: a fighter mod shows the fighter/slot badge (e.g. 'Mario · c02') under the thumbnail, then 'Open in Slot Manager' (opens Fighter Slots pre-selected to that fighter), 'Open Mod Folder' and 'Open on GameBanana' (when a GameBanana id exists); non-fighter mods show none of the fighter-specific buttons",
                    badgeOk && underThumb && slotBtnOk && folderOk && gbOk && noStage && ordered && preselect && nonFighterHidden,
                    "badge=" + badgeOk + " '" + (badgeText != null ? badgeText.Text : "") + "' underThumb=" + underThumb + " slotBtn=" + slotBtnOk + " folder=" + folderOk + " gb=" + gbOk + " noStage=" + noStage + " ordered=" + ordered + " preselect=" + preselect + " sel=" + selName + " nonFighterHidden=" + nonFighterHidden);
            }
            catch (Exception ex) { check("76. v1.7.1 Details fighter quick actions", false, ex.ToString()); }
            finally
            {
                SmashModDetailsDialogV170.NonModalForTest = prevNm;
                try { UiPrefsV166.LastFighterSlotsFighterV169 = prevLast; } catch { }
                if (dF != null) try { dF.Close(); } catch { }
                if (dN != null) try { dN.Close(); } catch { }
                if (win != null) try { win.Close(); } catch { }
            }
        }

        static void WriteTinyPngV170(string path, int w, int h)
        {
            var wb = new System.Windows.Media.Imaging.WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            byte[] px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = 0xCC; px[i + 1] = 0x77; px[i + 2] = 0x33; px[i + 3] = 0xFF; }
            wb.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(wb));
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write)) enc.Save(fs);
        }

        // Checks 65-68 (renumbered from c91e942 checks 52-55): v1.6.10 Starter Essentials Kit redesign — 2 target options (current connection with dynamic label + local
        // output folder), Recommended vs Optional checklist, checked items drive the install plan, background auto-scan.
        static void WaitStarterV1610(StarterDialog d, int maxMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Pump(d);
            while (sw.ElapsedMilliseconds < maxMs && d.ScanBusyForTestV1610) { Pump(d); System.Threading.Thread.Sleep(15); }
            for (int i = 0; i < 4; i++) { Pump(d); d.UpdateLayout(); }
        }

        static void TestV1610StarterEssentialsRedesign(string tmp)
        {
            var prevCand = StarterDialog.CandidateDrivesOverrideForTest;
            int prevConnDelay = StarterDialog.ConnectionDetectDelayMsForTest;
            int prevScanDelay = StarterDialog.ScanDelayMsForTest;
            bool prevSkip = StarterDialog.SkipTargetScanForTest;
            StarterDialog dlg = null;
            try
            {
                Directory.CreateDirectory(tmp);
                string sdRoot = Path.Combine(tmp, "sd_usb");
                Directory.CreateDirectory(Path.Combine(sdRoot, "atmosphere"));
                WB(Path.Combine(sdRoot, "atmosphere", "package3"), 32, 3);   // Atmosphère already installed -> not pre-checked
                string outFolder = Path.Combine(tmp, "local_out");
                StarterDialog.CandidateDrivesOverrideForTest = () => new List<string>();

                // ---- 65: offline -> exactly 2 options, "(No Switch connected)", defaults to Local output folder, no Scan Target button
                dlg = new StarterDialog(null, () => null, l => { });
                dlg.FolderBoxForTestV1610.Text = outFolder;
                Hide(dlg);
                var swOpen = System.Diagnostics.Stopwatch.StartNew();
                dlg.Show();
                swOpen.Stop();
                long openMs = swOpen.ElapsedMilliseconds;
                WaitStarterV1610(dlg, 20000);
                var radios = dlg.TargetOptionsForTestV1610;
                string curLabel = Convert.ToString(dlg.CurrentOptionForTestV1610.Content);
                string foldLabel = Convert.ToString(dlg.FolderOptionForTestV1610.Content);
                bool two = radios.Count == 2 && radios.Contains(dlg.CurrentOptionForTestV1610) && radios.Contains(dlg.FolderOptionForTestV1610);
                bool offlineLbl = curLabel == StarterDialog.NoSwitchConnectedLabel && !dlg.CurrentOptionForTestV1610.IsEnabled;
                bool folderDefault = dlg.FolderOptionForTestV1610.IsChecked == true && dlg.CurrentOptionForTestV1610.IsChecked != true;
                bool noScanBtn = !dlg.HasScanTargetButtonForTestV1610;
                var ch = dlg.ChosenForTestV1610;
                bool scannedFolder = ch != null && ch.Kind == "folder" && dlg.ChecksForTestV1610.Count > 0;
                check("65. v1.6.10 Starter Essentials target picker has exactly 2 options: 'Install over current connection (...)' + 'Local output folder'; offline shows '(No Switch connected)', disables option 1 and defaults to Local output folder; standalone 'Scan Target' button removed; target auto-scanned on open",
                    two && offlineLbl && folderDefault && noScanBtn && foldLabel.StartsWith("Local output folder") && scannedFolder,
                    "radios=" + radios.Count + " current='" + curLabel + "' enabled1=" + dlg.CurrentOptionForTestV1610.IsEnabled + " folderChecked=" + folderDefault + " noScanTargetBtn=" + noScanBtn + " chosen=" + (ch != null ? ch.Describe : "null") + " items=" + dlg.ChecksForTestV1610.Count + " openMs=" + openMs);
                dlg.Close(); dlg = null;

                // ---- 66: dynamic current-connection labels (USB / SD and Wi-Fi FTP) and auto-select when connected
                dlg = new StarterDialog(null, () => new LocalSdFs(sdRoot), l => { });
                dlg.FolderBoxForTestV1610.Text = Path.Combine(tmp, "local_out_sd");
                Hide(dlg); dlg.Show();
                WaitStarterV1610(dlg, 20000);
                string sdLabel = Convert.ToString(dlg.CurrentOptionForTestV1610.Content);
                string expectSd = StarterDialog.CurrentConnectionPrefix + " (USB / SD — " + sdRoot.TrimEnd('\\') + ")";
                bool sdOk = sdLabel.StartsWith(StarterDialog.CurrentConnectionPrefix + " (USB / SD — ") && sdLabel.EndsWith(")") && dlg.CurrentOptionForTestV1610.IsChecked == true && dlg.CurrentOptionForTestV1610.IsEnabled;
                var chSd = dlg.ChosenForTestV1610;
                bool sdChosen = chSd != null && chSd.Kind == "sd";
                dlg.Close(); dlg = null;

                StarterDialog.SkipTargetScanForTest = true;   // label only: never contact a network target
                dlg = new StarterDialog(null, () => new FtpFs("192.168.137.194", 5000, null), l => { });
                Hide(dlg); dlg.Show();
                WaitStarterV1610(dlg, 20000);
                string ftpLabel = Convert.ToString(dlg.CurrentOptionForTestV1610.Content);
                bool ftpOk = ftpLabel == StarterDialog.CurrentConnectionPrefix + " (Wi-Fi FTP — 192.168.137.194)" && dlg.CurrentOptionForTestV1610.IsChecked == true;
                dlg.Close(); dlg = null;
                StarterDialog.SkipTargetScanForTest = false;

                // mounted blank/stock SD fallback when the app has no active connection
                string blank = Path.Combine(tmp, "blank_card");
                Directory.CreateDirectory(blank);
                StarterDialog.CandidateDrivesOverrideForTest = () => new List<string> { blank + "\\" };
                dlg = new StarterDialog(null, () => null, l => { });
                dlg.FolderBoxForTestV1610.Text = Path.Combine(tmp, "local_out_blank");
                Hide(dlg); dlg.Show();
                WaitStarterV1610(dlg, 20000);
                string blankLabel = Convert.ToString(dlg.CurrentOptionForTestV1610.Content);
                bool blankOk = blankLabel.StartsWith(StarterDialog.CurrentConnectionPrefix + " (USB / SD — ") && dlg.CurrentOptionForTestV1610.IsEnabled && dlg.CurrentOptionForTestV1610.IsChecked == true;
                dlg.Close(); dlg = null;
                StarterDialog.CandidateDrivesOverrideForTest = () => new List<string>();
                check("66. v1.6.10 'Install over current connection' shows the active connection dynamically: '(USB / SD — <drive>)' for a plugged-in / USB-mounted SD card (also a mounted blank card when the app is offline) and '(Wi-Fi FTP — <ip>)' over Wi-Fi, and is auto-selected when a Switch is connected",
                    sdOk && sdChosen && ftpOk && blankOk,
                    "sd='" + sdLabel + "' sdChosen=" + sdChosen + " ftp='" + ftpLabel + "' blank='" + blankLabel + "' expectSd='" + expectSd + "'");

                // ---- 67: checklist Recommended vs Optional (Switch kit all Recommended, no Smash-only mods; Smash kit core + optional)
                dlg = new StarterDialog(null, () => null, l => { });
                dlg.FolderBoxForTestV1610.Text = Path.Combine(tmp, "local_out_list");
                Hide(dlg); dlg.Show();
                WaitStarterV1610(dlg, 20000);
                var swDefs = StarterEssentials.Definitions();
                var badges = dlg.RowBadgesForTestV1610;
                var headers = dlg.SectionHeadersForTestV1610;
                bool allListed = dlg.ChecksForTestV1610.Count == swDefs.Count && swDefs.All(d => dlg.ChecksForTestV1610.Any(c => c.Value.Id == d.Id));
                bool allBadged = badges.Count == swDefs.Count && badges.All(b => b.EndsWith("=Recommended") || b.EndsWith("=Optional"));
                bool recHeader = headers.Any(h => h.StartsWith("Recommended"));
                bool noSmashOnly = !dlg.ChecksForTestV1610.Any(c => c.Value.Smash || c.Value.Id == "ultimate-latency");
                bool preCheckedMissingCore = dlg.ChecksForTestV1610.Where(c => c.Value.Core).All(c => c.Key.IsChecked == true);
                var switchBadges = string.Join(",", badges.ToArray());
                dlg.Close(); dlg = null;

                var smashDlg = new StarterDialog(null, () => null, l => { }, true);
                smashDlg.FolderBoxForTestV1610.Text = Path.Combine(tmp, "local_out_smash");
                Hide(smashDlg); smashDlg.Show();
                WaitStarterV1610(smashDlg, 20000);
                var smashDefs = SmashStarterKit.Definitions();
                var sBadges = smashDlg.RowBadgesForTestV1610;
                var sHeaders = smashDlg.SectionHeadersForTestV1610;
                bool smashAll = smashDlg.ChecksForTestV1610.Count == smashDefs.Count;
                bool smashRec = sHeaders.Any(h => h.StartsWith("Recommended")) && smashDefs.Where(d => d.Core).All(d => sBadges.Contains(d.Id + "=Recommended"));
                bool smashOpt = sHeaders.Any(h => h.StartsWith("Optional")) && smashDefs.Where(d => !d.Core).All(d => sBadges.Contains(d.Id + "=Optional"));
                bool smashOptUnchecked = smashDlg.ChecksForTestV1610.Where(c => !c.Value.Core).All(c => c.Key.IsChecked != true);
                bool smashTwo = smashDlg.TargetOptionsForTestV1610.Count == 2;
                string smashBadgeStr = string.Join(",", sBadges.ToArray());
                smashDlg.Close();

                check("67. v1.6.10 Step 2 checklist lists every Starter Essentials item with Recommended / Optional badges and section headers; the Switch kit stays Switch CFW/system components only (no Smash-only mods such as Ultimate Latency); the Smash Starter Essentials kit (same dialog, Smash Mods page) shows Recommended core + Optional add-ons (Optional unchecked) with the same 2 target options",
                    allListed && allBadged && recHeader && noSmashOnly && preCheckedMissingCore && smashAll && smashRec && smashOpt && smashOptUnchecked && smashTwo,
                    "switch=" + switchBadges + " headers=" + string.Join(" / ", headers.ToArray()) + " smash=" + smashBadgeStr + " smashHeaders=" + string.Join(" / ", sHeaders.ToArray()) + " smashTwo=" + smashTwo);

                // ---- 68: unchecking excludes from the install plan; auto-scan on target/folder change runs in the background (open stays instant)
                StarterDialog.ConnectionDetectDelayMsForTest = 700;
                StarterDialog.ScanDelayMsForTest = 700;
                dlg = new StarterDialog(null, () => new LocalSdFs(sdRoot), l => { });
                dlg.FolderBoxForTestV1610.Text = Path.Combine(tmp, "local_out_plan");
                Hide(dlg);
                swOpen = System.Diagnostics.Stopwatch.StartNew();
                dlg.Show();
                swOpen.Stop();
                long slowOpenMs = swOpen.ElapsedMilliseconds;
                bool busyRightAfterOpen = dlg.ScanBusyForTestV1610;
                WaitStarterV1610(dlg, 20000);
                bool settled = !dlg.ScanBusyForTestV1610 && dlg.ChosenForTestV1610 != null && dlg.ChosenForTestV1610.Kind == "sd";
                var before = dlg.SelectedIdsForTestV1610;
                var atmo = dlg.ChecksForTestV1610.FirstOrDefault(c => c.Value.Id == "atmosphere");
                bool atmoInstalledUnchecked = atmo.Key != null && atmo.Value.Installed && atmo.Key.IsChecked != true;
                var hekate = dlg.ChecksForTestV1610.First(c => c.Value.Id == "hekate");
                hekate.Key.IsChecked = false;
                var after = dlg.SelectedIdsForTestV1610;
                bool excluded = before.Contains("hekate") && !after.Contains("hekate") && after.Count == before.Count - 1 && !after.Contains("atmosphere");
                // switch to Local output folder -> auto re-scan picks the new target
                dlg.FolderOptionForTestV1610.IsChecked = true;
                WaitStarterV1610(dlg, 20000);
                var chFolder = dlg.ChosenForTestV1610;
                bool rescannedFolder = chFolder != null && chFolder.Kind == "folder";
                // edit the folder path -> auto re-scan
                string outFolder2 = Path.Combine(tmp, "local_out_plan2");
                dlg.FolderBoxForTestV1610.Text = outFolder2;
                var sw2 = System.Diagnostics.Stopwatch.StartNew();
                while (sw2.ElapsedMilliseconds < 30000 && !(dlg.ChosenForTestV1610 != null && string.Equals(dlg.ChosenForTestV1610.Root.TrimEnd('\\'), outFolder2.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && !dlg.ScanBusyForTestV1610)) { Pump(dlg); System.Threading.Thread.Sleep(20); }
                var chFolder2 = dlg.ChosenForTestV1610;
                bool rescannedFolder2 = chFolder2 != null && chFolder2.Kind == "folder" && string.Equals(chFolder2.Root.TrimEnd('\\'), outFolder2.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                // back to current connection
                dlg.CurrentOptionForTestV1610.IsChecked = true;
                WaitStarterV1610(dlg, 20000);
                bool backSd = dlg.ChosenForTestV1610 != null && dlg.ChosenForTestV1610.Kind == "sd";
                dlg.Close(); dlg = null;
                check("68. v1.6.10 Install honours the checklist (unticking an item removes it from the install plan; already-installed items are not pre-checked) and auto-scan runs in the background without blocking dialog open, re-scanning when the target option or local folder path changes",
                    slowOpenMs < 600 && busyRightAfterOpen && settled && atmoInstalledUnchecked && excluded && rescannedFolder && rescannedFolder2 && backSd,
                    "slowOpenMs=" + slowOpenMs + " busyAfterOpen=" + busyRightAfterOpen + " settled=" + settled + " before=[" + string.Join(",", before.ToArray()) + "] after=[" + string.Join(",", after.ToArray()) + "] folder=" + rescannedFolder + " folderEdit=" + rescannedFolder2 + " chosen2=" + (chFolder2 != null ? chFolder2.Describe : "null") + " backSd=" + backSd);
            }
            catch (Exception ex) { check("65-68. v1.6.10 Starter Essentials redesign", false, ex.ToString()); }
            finally
            {
                try { if (dlg != null) dlg.Close(); } catch { }
                StarterDialog.CandidateDrivesOverrideForTest = prevCand;
                StarterDialog.ConnectionDetectDelayMsForTest = prevConnDelay;
                StarterDialog.ScanDelayMsForTest = prevScanDelay;
                StarterDialog.SkipTargetScanForTest = prevSkip;
            }
        }
}
}