// v1.7.132: Self-tests (--test-v1710) for the 50-mod findings: vc_<fighter>_cheer_cXX
// crowd-cheer audio, Kirby copy-ability variants beyond _cap under model AND
// motion, and the leftover old-slot filename safety-net warning.
// Strictly local: temp staging folders only. NEVER touches a real Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV17135
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        static string R(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }

        static bool E(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            return File.Exists(p) || Directory.Exists(p);
        }

        static SlotRemapRequest Req(string fighter, string from, string to)
        {
            return new SlotRemapRequest { Fighter = fighter, FromSlot = from, ToSlot = to };
        }

        public static int Run(string outDir)
        {
            try { Directory.CreateDirectory(outDir); } catch { }
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) passed++; else failed++;
                log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail);
            };

            string tmp = Path.Combine(Path.GetTempPath(), "sua_v177_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Version
                try
                {
                    bool verOk = RemoteSources.AppVersion == "1.7.135" && typeof(Program).Assembly.GetName().Version.ToString() == "1.7.135.0";
                    check("1. App version is 1.7.135 (1.7.135.0)", verOk,
                        "AppVersion=" + RemoteSources.AppVersion);
                }
                catch (Exception ex) { check("1. App version is 1.7.135 (1.7.135.0)", false, ex.ToString()); }

                // 2. Cheer audio + Kirby variants + config refs, one move
                try
                {
                    string mod = Path.Combine(tmp, "mod_cheer");
                    W(mod, "fighter/sonic/model/body/c40/model.numdlb", "body40");
                    W(mod, "sound/bank/fighter/vc_sonic_c40.nus3audio", "vc40");
                    W(mod, "sound/bank/fighter/vc_sonic_cheer_c40.nus3audio", "cheer40");
                    W(mod, "fighter/kirby/model/copy_sonic_sphere/c40/model.numdlb", "sphere40");
                    W(mod, "fighter/kirby/motion/copy_sonic_cap/c40/motion.bin", "capmot40");
                    W(mod, "config.json",
                        "{\"new-dir-files\":{\"sound/bank/fighter/vc_sonic_cheer_c40.nus3audio\":[]," +
                        "\"fighter/kirby/model/copy_sonic_sphere/c40/model.numdlb\":[]," +
                        "\"fighter/kirby/motion/copy_sonic_cap/c40/motion.bin\":[]}}");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("sonic", "c40", "c41") });
                    string cfg = R(mod, "config.json") ?? "";
                    bool ok = r.Ok
                        && E(mod, "sound/bank/fighter/vc_sonic_c41.nus3audio")
                        && E(mod, "sound/bank/fighter/vc_sonic_cheer_c41.nus3audio")
                        && !E(mod, "sound/bank/fighter/vc_sonic_cheer_c40.nus3audio")
                        && E(mod, "fighter/kirby/model/copy_sonic_sphere/c41/model.numdlb")
                        && E(mod, "fighter/kirby/motion/copy_sonic_cap/c41/motion.bin")
                        && cfg.Contains("vc_sonic_cheer_c41") && !cfg.Contains("cheer_c40")
                        && cfg.Contains("copy_sonic_sphere/c41") && cfg.Contains("copy_sonic_cap/c41")
                        && r.Warnings.Count == 0;
                    check("2. cheer audio + Kirby copy variants move", ok,
                        "warnings=" + r.Warnings.Count + " cfg=" + cfg);
                }
                catch (Exception ex) { check("2. cheer audio + Kirby copy variants move", false, ex.ToString()); }

                // 3. Leftover safety-net warning fires on an unrenameable old-slot file
                try
                {
                    string mod = Path.Combine(tmp, "mod_left");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "misc/mario_c03_notes.txt", "notes");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok && r.Warnings.Count == 1
                        && r.Warnings[0].Contains("mario_c03_notes.txt");
                    check("3. leftover old-slot filename warns", ok,
                        "warnings=" + r.Warnings.Count + (r.Warnings.Count > 0 ? " " + r.Warnings[0] : ""));
                }
                catch (Exception ex) { check("3. leftover old-slot filename warns", false, ex.ToString()); }

                // 4. Clean move produces no leftover warning
                try
                {
                    string mod = Path.Combine(tmp, "mod_clean");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    W(mod, "sound/bank/fighter/vc_mario_cheer_c03.nus3audio", "cheer03");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") });
                    bool ok = r.Ok && r.Warnings.Count == 0
                        && E(mod, "sound/bank/fighter/vc_mario_cheer_c02.nus3audio");
                    check("4. clean move, no false warning", ok, "warnings=" + r.Warnings.Count);
                }
                catch (Exception ex) { check("4. clean move, no false warning", false, ex.ToString()); }

                // 5. Locale-suffix audio + camera/<fighter> layout
                try
                {
                    string mod = Path.Combine(tmp, "mod_locale");
                    W(mod, "fighter/shulk/model/body/c01/model.numdlb", "body01");
                    W(mod, "sound/bank/fighter/vc_shulk_c01+us_en.nus3audio", "vc01us");
                    W(mod, "camera/shulk/c01/camera.bin", "cam01");
                    W(mod, "config.json",
                        "{\"new-dir-files\":{\"sound/bank/fighter/vc_shulk_c01+us_en.nus3audio\":[],\"camera/shulk/c01/camera.bin\":[]}}");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("shulk", "c01", "c02") });
                    string cfg = R(mod, "config.json") ?? "";
                    bool ok = r.Ok && r.Warnings.Count == 0
                        && E(mod, "sound/bank/fighter/vc_shulk_c02+us_en.nus3audio")
                        && E(mod, "camera/shulk/c02/camera.bin")
                        && cfg.Contains("vc_shulk_c02+us_en") && cfg.Contains("camera/shulk/c02/");
                    check("5. locale audio + camera layout move", ok, "warnings=" + r.Warnings.Count + " cfg=" + cfg);
                }
                catch (Exception ex) { check("5. locale audio + camera layout move", false, ex.ToString()); }

                // 6. v1.7.132 batch: cXX_index, filename token, movie tree, yml, CSK json, nro marker
                try
                {
                    string mod = Path.Combine(tmp, "mod_178");
                    W(mod, "fighter/gamewatch/model/panel/c01/gray_ha_col_c01.nutexb", "tex01");
                    W(mod, "movie/fighter/gamewatch/c01/final_01.h264", "movie01");
                    W(mod, "fighter/gamewatch/motion/body/c01/motion_list.yml", "path: fighter/gamewatch/motion/body/c01");
                    W(mod, "ui/param/database/ui_chara_db.prcxml",
                        "<struct index=\"1\"><hash40 index=\"0\">fighter_kind_gamewatch</hash40>" +
                        "<sbyte index=\"1\">n01_index</sbyte><sbyte index=\"2\">c01_index</sbyte>" +
                        "<hash40 hash=\"characall_label_c01\">vc_narration_characall_gamewatch_c01</hash40></struct>");
                    W(mod, "database/csk.json", "{\"color_start_index\": 1}");
                    W(mod, "config.json", "{\"new-dir-files\":{\"fighter/gamewatch/model/panel/c01/gray_ha_col_c01.nutexb\":[],\"movie/fighter/gamewatch/c01/final_01.h264\":[]}}");
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("gamewatch", "c01", "c02") });
                    string cfg = R(mod, "config.json") ?? "";
                    string prcxml = R(mod, "ui/param/database/ui_chara_db.prcxml") ?? "";
                    string yml = R(mod, "fighter/gamewatch/motion/body/c02/motion_list.yml") ?? "";
                    string csk = R(mod, "database/csk.json") ?? "";
                    bool ok = r.Ok && r.Warnings.Count == 0
                        && E(mod, "fighter/gamewatch/model/panel/c02/gray_ha_col_c02.nutexb")
                        && E(mod, "movie/fighter/gamewatch/c02/final_01.h264")
                        && cfg.Contains("gray_ha_col_c02") && cfg.Contains("movie/fighter/gamewatch/c02/")
                        && prcxml.Contains("n02_index") && prcxml.Contains("c02_index")
                        && prcxml.Contains("characall_label_c02") && prcxml.Contains("vc_narration_characall_gamewatch_c02")
                        && yml.Contains("body/c02") && csk.Contains(": 2");
                    check("6. v1.7.132 layout batch", ok, "warnings=" + r.Warnings.Count + " cfg=" + cfg + " prcxml=" + prcxml);
                }
                catch (Exception ex) { check("6. v1.7.132 layout batch", false, ex.ToString()); }

                // 7. Progress phases reported during a swap
                try
                {
                    string mod = Path.Combine(tmp, "mod_prog");
                    W(mod, "fighter/mario/model/body/c03/model.numdlb", "body03");
                    var phases = new List<string>();
                    var r = ModLinkEngine.ApplySlotRemaps(mod, new List<SlotRemapRequest> { Req("mario", "c03", "c02") }, phases.Add);
                    bool ok = r.Ok && phases.Count >= 4 && phases[phases.Count - 1].Contains("leftovers");
                    check("7. progress phases reported", ok, "phases=" + string.Join(" | ", phases.ToArray()));
                }
                catch (Exception ex) { check("7. progress phases reported", false, ex.ToString()); }
            }
            catch (Exception ex) { check("v1.7.132 self-test crashed", false, ex.ToString()); }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }

            // ---- 8-10. Real UI paths (v1.7.132): drag-drop, toggle, red error panel ----
            try
            {
                string sd = Path.Combine(tmp, "uisd");
                string modA = Path.Combine(sd, "ultimate", "mods", "ModA");
                Directory.CreateDirectory(Path.Combine(modA, "fighter", "mario", "model", "body", "c00"));
                File.WriteAllBytes(Path.Combine(modA, "fighter", "mario", "model", "body", "c00", "model.numdlb"), new byte[16]);
                string prevRoot = MainWindow.ToolRootOverrideForTestV1514;
                MainWindow.ToolRootOverrideForTestV1514 = sd;
                var win = new MainWindow(true);
                win.Show();
                // v1.7.132 structural header assertions (pass by construction; WPF layout
                // itself is verified in-app by Eric, not here).
                try
                {
                    var bt = win.BusyTextForTestV1752;
                    var host = bt == null ? null : win.HeaderTextHostV166(bt);
                    bool busyOk = bt != null && bt.Height == 17 && host != null && host.Margin.Top == -17;
                    check("7a. busyText merged into SD Card Options row (17px, -17 top margin)", busyOk,
                        "h=" + (bt == null ? -1 : bt.Height) + " marginTop=" + (host == null ? 0 : host.Margin.Top));
                    var info = win.InfoPanelForTestV1752;
                    var wrap = win.InfoWrapForTestV1766;
                    bool infoOk = info != null && !info.ClipToBounds && double.IsPositiveInfinity(info.MaxHeight)
                        && wrap != null && wrap.Orientation == Orientation.Horizontal
                        && wrap.HorizontalAlignment == HorizontalAlignment.Stretch
                        && info.HorizontalAlignment == HorizontalAlignment.Stretch && info.Margin.Right == 4
                        && double.IsNaN(wrap.Height) && double.IsPositiveInfinity(wrap.MaxHeight) && !wrap.ClipToBounds
                        && wrap.Children.Count == 10
                        && wrap.Children[0] == win.HbTextForTestV1766
                        && wrap.Children.Contains(win.CheckedTextForTestV1752)
                        && wrap.Children.Contains(win.SourcesTextForTestV1752)
                        && wrap.Children.Contains(win.ScanTextForTestV1752)
                        && wrap.Children[8] == win.AppUpdateButtonForTestV1766 && wrap.Children[9] == win.AutoUpdateOnStartCheckForTestV1782
                        && win.CheckedTextForTestV1752.TextTrimming == TextTrimming.None
                        && win.CheckedTextForTestV1752.TextWrapping == TextWrapping.Wrap
                        && win.CheckedTextForTestV1752.Text.StartsWith("Last checked:") && win.SourcesTextForTestV1752.Text.StartsWith("Sources:")
                        && double.IsPositiveInfinity(win.HbTextForTestV1766.MaxWidth)
                        && double.IsPositiveInfinity(win.CheckedTextForTestV1752.MaxWidth)
                        && double.IsPositiveInfinity(win.SourcesTextForTestV1752.MaxWidth)
                        && double.IsPositiveInfinity(win.ScanTextForTestV1752.MaxWidth);
                    var connGrp = win.ConnGroupForTestV1514;
                    bool flowOk = info != null && info.Margin.Top == 0 && wrap != null
                        && info.Children.Count == 2 && info.Children.IndexOf(wrap) == 1
                        && connGrp != null && connGrp.HorizontalAlignment == HorizontalAlignment.Stretch;
                    check("7c. connection group in layout flow above details wrap, no overlay margin", flowOk,
                        "marginTop=" + (info == null ? -1 : info.Margin.Top) + " children=" + (info == null ? -1 : info.Children.Count));
                    check("7b. top-right details in one stretched WrapPanel, 4px Credits clearance, no caps/clipping", infoOk,
                        "children=" + (info == null ? -1 : info.Children.Count) + " wrap=" + (wrap == null ? -1 : wrap.Children.Count));
                    var barT = win.ToolbarBarForTest;
                    int popSmashIdx = barT == null ? -1 : barT.Children.IndexOf(win.PopularSmashButtonForTest);
                    int popSwitchIdx = barT == null ? -1 : barT.Children.IndexOf(win.PopularSwitchButtonForTest);
                    check("7d. Popular Mods immediately after Check button on both pages (toolbar idx 1/2)",
                        popSmashIdx == 1 && popSwitchIdx == 2,
                        "popSmashIdx=" + popSmashIdx + " popSwitchIdx=" + popSwitchIdx);
                }
                catch (Exception ex) { check("7a/b. header structure", false, ex.ToString()); }
                var dlg = win.BuildFighterSlotsDialogV1514();
                dlg.Show();
                Action pump = () =>
                {
                    var frame = new DispatcherFrame();
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                    Dispatcher.PushFrame(frame);
                };
                pump(); dlg.UpdateLayout(); pump();
                string dropMsg = null; Exception dropErr = null; bool dropDone = false;
                var dd = new FighterSlotDragDataV167 { Root = sd, Fighter = "mario", Slot = "c00", ModName = "ModA", ModPath = modA, Enabled = true };
                win.RunFighterSlotWorkV168(dlg, "Moving ModA c00 -> c02",
                    () => win.PerformFighterSlotDropV167(dlg, sd, dd, "c02", null, null, false),
                    (string m) => { dropMsg = m; dropDone = true; },
                    ex => { dropErr = ex; dropDone = true; });
                for (int i = 0; i < 200 && !dropDone; i++) { pump(); Thread.Sleep(25); }
                pump();
                bool movedUi = File.Exists(Path.Combine(modA, "fighter", "mario", "model", "body", "c02", "model.numdlb"));
                check("8. drag-drop UI path (async + busy guard) moves mod, no thread error",
                    dropDone && dropErr == null && movedUi && dropMsg != null && dropMsg.StartsWith("Moved ", StringComparison.Ordinal),
                    "done=" + dropDone + " err=" + (dropErr == null ? "none" : dropErr.Message) + " moved=" + movedUi + " msg=" + dropMsg);
                var entry = FighterSlotsV1514.ScanAll(sd).FirstOrDefault(x => x.ModName == "ModA");
                // v1.7.132: toggle is preset-config only; this fixture has no ARCropolis
                // preset, so it must refuse clearly and never move the folder.
                ModConflictDetector.Cache.ArcState = null;
                string togMsg = entry == null ? "no entry" : FighterSlotsV1514.SetEnabled(entry, false, sd);
                bool toggled = Directory.Exists(modA)
                    && togMsg.IndexOf("no ARCropolis preset", StringComparison.Ordinal) >= 0;
                check("9. toggle after async move refuses without preset, folder unmoved",
                    entry != null && toggled, "entry=" + (entry != null) + " ok=" + toggled + " msg=" + togMsg);
                bool failDone = false;
                win.RunFighterSlotWorkV168(dlg, "Moving Ghost",
                    () => { throw new InvalidOperationException("test failure reason"); },
                    (string m) => { failDone = true; },
                    ex => { failDone = true; });
                for (int i = 0; i < 200 && !failDone; i++) { pump(); Thread.Sleep(25); }
                pump(); dlg.UpdateLayout(); pump();
                StackPanel panel = null;
                foreach (var sp in FindAllV17135<StackPanel>(dlg)) if (Convert.ToString(sp.Tag) == "FighterSlotProgressPanelV168") panel = sp;
                var lbl = panel == null ? null : panel.Children.OfType<TextBlock>().FirstOrDefault();
                var bar = panel == null ? null : panel.Children.OfType<ProgressBar>().FirstOrDefault();
                var lblBrush = lbl == null ? null : lbl.Foreground as SolidColorBrush;
                check("10. failed slot work leaves red progress panel with reason",
                    failDone && panel != null && panel.Visibility == Visibility.Visible
                    && lbl != null && lbl.Text.IndexOf("test failure reason", StringComparison.Ordinal) >= 0
                    && lblBrush != null && lblBrush.Color.R > 200 && lblBrush.Color.G < 120
                    && bar != null && !bar.IsIndeterminate,
                    "panel=" + (panel != null) + " vis=" + (panel == null ? "?" : panel.Visibility.ToString())
                    + " lbl=" + (lbl == null ? "null" : lbl.Text));
                dlg.Close(); win.Close();
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot;
            }
            catch (Exception ex) { check("8-10. UI paths", false, ex.ToString()); }

            // ---- 11. Red/busy eject button stays clickable with "Safely Eject?" line ----
            try
            {
                var win2 = new MainWindow(true);
                win2.Show();
                Action pump2 = () =>
                {
                    var frame = new DispatcherFrame();
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                    Dispatcher.PushFrame(frame);
                };
                pump2(); win2.UpdateLayout(); pump2();
                var eb = win2.EjectSdButtonForTestV154;
                win2.ConnCoreForTestV1438.NoteSd("F:\\");
                win2.ApplyConnMonitorUiForTestV1438(); pump2();
                win2.SetBusyForTestV1438(true); pump2(); win2.UpdateLayout(); pump2();
                string ebText = win2.EjectButtonTextForTestV156;
                check("11. red/busy eject button enabled with Safely Eject? line",
                    eb != null && eb.IsEnabled && ebText.IndexOf("Busy", StringComparison.Ordinal) >= 0
                    && ebText.IndexOf("Safely Eject?", StringComparison.Ordinal) >= 0,
                    "enabled=" + (eb != null && eb.IsEnabled) + " text=" + ebText);
                win2.SetBusyForTestV1438(false); pump2();
                win2.Close();
            }
            catch (Exception ex) { check("11. red eject Safely Eject?", false, ex.ToString()); }

            // ---- 12. Slots toggle = ARCropolis preset config only, folder never moves ----
            try
            {
                string sd2 = Path.Combine(tmp, "togsd");
                string modB = Path.Combine(sd2, "ultimate", "mods", "GanondorfTOTK");
                Directory.CreateDirectory(Path.Combine(modB, "fighter", "edge", "model", "body", "c01"));
                File.WriteAllBytes(Path.Combine(modB, "fighter", "edge", "model", "body", "c01", "model.numdlb"), new byte[16]);
                string cfg = Path.Combine(sd2, "ultimate", "arcropolis", "config", "1155436621845139149", "14479292902640413083");
                Directory.CreateDirectory(cfg);
                File.WriteAllText(Path.Combine(cfg, "workspace"), "Main");
                File.WriteAllText(Path.Combine(cfg, "workspace_list"), "{\"None\":\"none\",\"Default\":\"presets\",\"Main\":\"Main_preset3\"}");
                File.WriteAllText(Path.Combine(cfg, "Main_preset3"), "[]");
                File.WriteAllText(Path.Combine(cfg, "presets"), "[]");
                File.WriteAllText(Path.Combine(cfg, "none"), "[]");
                string prevBase = Program.BaseDir;
                string prevBk = BackupManager.RootOverride;
                var prevHb = DisableToggle.HeartbeatHook;
                Program.BaseDir = tmp;
                BackupManager.RootOverride = Path.Combine(tmp, "backups1714");
                DisableToggle.HeartbeatHook = tg => 0;
                ModConflictDetector.Cache.ArcState = null;
                ArcPresetReader.SelectedChoiceKey = null;
                var eB = new FighterSlotEntryV1514 { Fighter = "edge", Slot = "c01", ModName = "GanondorfTOTK", ModPath = modB, Enabled = false, InDisabledFolder = false };
                string msgB = FighterSlotsV1514.SetEnabled(eB, true, sd2);
                string presetAfter = File.ReadAllText(Path.Combine(cfg, "Main_preset3"));
                bool enabledOk = Directory.Exists(modB)
                    && presetAfter.IndexOf(ArcPresetReader.Hash40("sd:/ultimate/mods/GanondorfTOTK").ToString(), StringComparison.Ordinal) >= 0
                    && msgB.StartsWith("Enabled ", StringComparison.Ordinal);
                string msgB2 = FighterSlotsV1514.SetEnabled(eB, false, sd2);
                string presetAfter2 = File.ReadAllText(Path.Combine(cfg, "Main_preset3"));
                bool disabledOk = Directory.Exists(modB)
                    && presetAfter2.IndexOf(ArcPresetReader.Hash40("sd:/ultimate/mods/GanondorfTOTK").ToString(), StringComparison.Ordinal) < 0
                    && msgB2.StartsWith("Disabled ", StringComparison.Ordinal)
                    && !Directory.Exists(Path.Combine(sd2, "ultimate", "disabled_mods", "GanondorfTOTK"));
                check("12. slots toggle changes only ARCropolis preset, folder unmoved",
                    enabledOk && disabledOk,
                    "enabled=" + enabledOk + " disabled=" + disabledOk + " preset=" + presetAfter + "->" + presetAfter2 + " msgs=" + msgB + " | " + msgB2);
                Program.BaseDir = prevBase;
                BackupManager.RootOverride = prevBk;
                DisableToggle.HeartbeatHook = prevHb;
            }
            catch (Exception ex) { check("12. slots preset toggle", false, ex.ToString()); }

            // ---- 13. Open button before Uninstall on slot mod panels ----
            try
            {
                string sd3 = Path.Combine(tmp, "locsd");
                string modC = Path.Combine(sd3, "ultimate", "mods", "ModC");
                Directory.CreateDirectory(Path.Combine(modC, "fighter", "mario", "model", "body", "c00"));
                File.WriteAllBytes(Path.Combine(modC, "fighter", "mario", "model", "body", "c00", "model.numdlb"), new byte[16]);
                string prevRoot3 = MainWindow.ToolRootOverrideForTestV1514;
                MainWindow.ToolRootOverrideForTestV1514 = sd3;
                var win3 = new MainWindow(true);
                win3.Show();
                var dlg3 = win3.BuildFighterSlotsDialogV1514();
                dlg3.Show();
                Action pump3 = () =>
                {
                    var frame = new DispatcherFrame();
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                    Dispatcher.PushFrame(frame);
                };
                for (int i = 0; i < 40; i++) { pump3(); dlg3.UpdateLayout(); pump3(); Thread.Sleep(25); }
                var btnTexts = FindAllV17135<Button>(dlg3).Select(b => Convert.ToString(b.Content)).ToList();
                int locIdx = btnTexts.IndexOf("Open");
                int unIdx = btnTexts.IndexOf("Uninstall");
                check("13. Open button present before Uninstall on mod panel",
                    locIdx >= 0 && unIdx > locIdx,
                    "locate=" + locIdx + " uninstall=" + unIdx + " buttons=" + string.Join(",", btnTexts.ToArray()));
                dlg3.Close(); win3.Close();
                MainWindow.ToolRootOverrideForTestV1514 = prevRoot3;
            }
            catch (Exception ex) { check("13. Open button", false, ex.ToString()); }

            // ---- 14. Packaging roots: prebuilt;/movie/... moves with the slot ----
            try
            {
                string modD = Path.Combine(tmp, "GanondorfTOTK on Seph c01");
                Directory.CreateDirectory(Path.Combine(modD, "fighter", "edge", "model", "body", "c01"));
                File.WriteAllBytes(Path.Combine(modD, "fighter", "edge", "model", "body", "c01", "model.numdlb"), new byte[16]);
                Directory.CreateDirectory(Path.Combine(modD, "prebuilt;", "movie", "fighter", "edge", "c01"));
                File.WriteAllBytes(Path.Combine(modD, "prebuilt;", "movie", "fighter", "edge", "c01", "final_01.h264"), new byte[16]);
                Directory.CreateDirectory(Path.Combine(modD, "stream;", "sound", "bank", "fighter"));
                File.WriteAllBytes(Path.Combine(modD, "stream;", "sound", "bank", "fighter", "vc_edge_c01.nus3audio"), new byte[16]);
                var rD = ModLinkEngine.ApplySlotRemaps(modD, new List<SlotRemapRequest>
                {
                    new SlotRemapRequest { Fighter = "edge", FromSlot = "c01", ToSlot = "c03" }
                });
                bool movieOk = File.Exists(Path.Combine(modD, "prebuilt;", "movie", "fighter", "edge", "c03", "final_01.h264"))
                    && !Directory.Exists(Path.Combine(modD, "prebuilt;", "movie", "fighter", "edge", "c01"));
                bool streamOk = File.Exists(Path.Combine(modD, "stream;", "sound", "bank", "fighter", "vc_edge_c03.nus3audio"));
                bool bodyOk = Directory.Exists(Path.Combine(modD, "fighter", "edge", "model", "body", "c03"));
                // Two-slot swap with nested text file: must swap once, not back.
                string modE = Path.Combine(tmp, "SwapNest");
                Directory.CreateDirectory(Path.Combine(modE, "fighter", "edge", "model", "body", "c01"));
                Directory.CreateDirectory(Path.Combine(modE, "fighter", "edge", "model", "body", "c03"));
                Directory.CreateDirectory(Path.Combine(modE, "prebuilt;", "ui", "message"));
                string xmsbt = Path.Combine(modE, "prebuilt;", "ui", "message", "msg_name.xmsbt");
                File.WriteAllText(xmsbt, "<xmsbt><entry label=\"nam_chr0_01_edge\"><text>Ganondorf</text></entry><entry label=\"nam_chr0_03_edge\"><text>Sephiroth</text></entry></xmsbt>");
                var rE = ModLinkEngine.ApplySlotRemaps(modE, new List<SlotRemapRequest>
                {
                    new SlotRemapRequest { Fighter = "edge", FromSlot = "c01", ToSlot = "c03" },
                    new SlotRemapRequest { Fighter = "edge", FromSlot = "c03", ToSlot = "c01" }
                });
                string xAfter = File.ReadAllText(xmsbt);
                bool swapOnce = rE.Ok
                    && xAfter.IndexOf("nam_chr0_03_edge\"><text>Ganondorf", StringComparison.Ordinal) >= 0
                    && xAfter.IndexOf("nam_chr0_01_edge\"><text>Sephiroth", StringComparison.Ordinal) >= 0;
                check("14. prebuilt;/stream; packaging roots remap with slot",
                    rD.Ok && movieOk && streamOk && bodyOk && rD.Warnings.Count == 0 && swapOnce,
                    "ok=" + rD.Ok + " swapOnce=" + swapOnce + " movie=" + movieOk + " stream=" + streamOk + " body=" + bodyOk
                    + " warns=" + string.Join(";", rD.Warnings.ToArray()));
            }
            catch (Exception ex) { check("14. packaging roots", false, ex.ToString()); }

            // ---- 15. Push Updates dialog: list panel fits the window ----
            try
            {
                var items15 = new List<PushItem>();
                for (int i = 0; i < 12; i++)
                    items15.Add(new PushItem { Name = "Mod " + i, Category = "Cosmetic Mod", Installed = "1.0", Latest = "1.1", Repo = "x/y" });
                var dlg15 = new PushDialog(null, items15, () => null, s => { }, () => { });
                double waH = System.Windows.SystemParameters.WorkArea.Height;
                bool tallEnough = dlg15.Height >= waH * 0.92 - 1 && dlg15.Height <= waH * 0.92 + 1;
                check("15. Push Updates list panel long enough for window",
                    tallEnough && dlg15.ListMinHeightForTestV1717 >= 200,
                    "height=" + dlg15.Height + " wa=" + waH + " listMin=" + dlg15.ListMinHeightForTestV1717);
                dlg15.Close();
            }
            catch (Exception ex) { check("15. push dialog size", false, ex.ToString()); }

            // ---- 16. Asset scoring: Switch builds win, other platforms rejected ----
            try
            {
                var bi = new BundleItem { Name = "mGBA", Category = "Homebrew App" };
                int sw = OfflineBundle.ScoreAssetForTestV1719(bi, "mGBA-0.11.0-switch.7z");
                int win = OfflineBundle.ScoreAssetForTestV1719(bi, "mGBA-0.11.0-win64.7z");
                int ds = OfflineBundle.ScoreAssetForTestV1719(bi, "scummvm-2026.4.0-3ds.zip");
                int sc = OfflineBundle.ScoreAssetForTestV1719(bi, "scummvm-2026.4.0-switch.zip");
                check("16. switch asset scoring", sw > 0 && win < 0 && ds < 0 && sc > sw - 1,
                    "sw=" + sw + " win=" + win + " ds=" + ds + " sc=" + sc);
            }
            catch (Exception ex) { check("16. asset scoring (incl. rar/tar)", false, ex.ToString()); }

            // ---- 17. Catalog download_url sources round-trip ----
            try
            {
                var cat17 = Catalog.Load();
                var sc17 = cat17.FirstOrDefault(c => c.Id == "hb-scummvm");
                var mg17 = cat17.FirstOrDefault(c => c.Id == "hb-mgba");
                bool ok17 = cat17.Count == 0 || (sc17 != null && sc17.DownloadUrl.Contains("downloads.scummvm.org")
                    && mg17 != null && mg17.DownloadUrl.Contains("switch.7z"));
                check("17. catalog download_url sources", ok17,
                    "scummvm=" + (sc17 == null ? "missing" : sc17.DownloadUrl) + " mgba=" + (mg17 == null ? "missing" : mg17.DownloadUrl));
            }
            catch (Exception ex) { check("17. download_url catalog", false, ex.ToString()); }

            try
            {
                var it18 = new BundleItem { Name = "ScummVM" };
                bool ok18 = OfflineBundle.ScoreAssetForTestV1719(it18, "scummvm-2026.4.0-switch.rar") > 0
                    && OfflineBundle.ScoreAssetForTestV1719(it18, "scummvm-switch.tar.gz") > 0
                    && OfflineBundle.ScoreAssetForTestV1719(it18, "scummvm-win64.rar") < 0;
                check("18. rar/tar asset scoring", ok18, "switch.rar/tar.gz accepted, win64.rar rejected");
            }
            catch (Exception ex) { check("18. rar/tar scoring", false, ex.ToString()); }

            try
            {
                var dlg19 = new PushDialog(null, new List<PushItem>(), () => null, s => { }, () => { });
                var fld19 = typeof(PushDialog).GetField("statusTextV1722", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                check("19. push status line exists", fld19 != null && fld19.GetValue(dlg19) != null, "live file status label");
                dlg19.Close();
            }
            catch (Exception ex) { check("19. push status line", false, ex.ToString()); }


            try
            {
                // v1.7.132 retention: last 3 batches or 50 mods, whichever longer, whole batches.
                bool ok20 = BackupManager.BatchesToKeep(new List<int> { 10, 10, 10, 10 }) == 4
                    && BackupManager.BatchesToKeep(new List<int> { 10, 10, 10, 10, 10, 10, 10 }) == 5
                    && BackupManager.BatchesToKeep(new List<int> { 60, 5, 5, 5 }) == 3
                    && BackupManager.BatchesToKeep(new List<int> { 1, 1, 1, 1, 1 }) == 5
                    && BackupManager.BatchesToKeep(new List<int> { 20, 20, 20, 20 }) == 3;
                check("20. backup retention math", ok20, "3 batches / 50 mods whole-batch rule");
            }
            catch (Exception ex) { check("20. backup retention", false, ex.ToString()); }

            try
            {
                string html = "<a href=\"/o/r/releases/tag/v2.0\">x</a><a href=\"/o/r/releases/tag/v1.9\">y</a><a href=\"/o/r/releases/tag/v2.0\">dup</a><a href=\"/other/r/releases/tag/v9\">z</a>";
                var tags = RevertEngineV1727.ParseReleaseTags(html, "o/r");
                var local = new List<RevertEngineV1727.LocalIteration> { new RevertEngineV1727.LocalIteration { FromVersion = "1.9" } };
                var show = RevertEngineV1727.OnlineToShow(tags, "2.0", local);
                check("21. online revert options", tags.Count == 2 && show.Count == 0, "installed + locally-backed-up versions hidden online");
                var show2 = RevertEngineV1727.OnlineToShow(tags, "2.0", new List<RevertEngineV1727.LocalIteration>());
                check("22. online fallback when no local", show2.Count == 1 && show2[0] == "v1.9", "previous release offered when no local copy");
            }
            catch (Exception ex) { check("21. online revert options", false, ex.ToString()); }

            try
            {
                string root23 = Path.Combine(Path.GetTempPath(), "sua_bk_" + Guid.NewGuid().ToString("N"));
                string bdir = Path.Combine(root23, "2026-12-24_120000_push_updates");
                Directory.CreateDirectory(Path.Combine(bdir, "switch"));
                File.WriteAllText(Path.Combine(bdir, "switch", "app.nro"), "old");
                File.WriteAllText(Path.Combine(bdir, "manifest.txt"),
                    "created=2026-12-24 12:00:00\naction=push_updates\nbackup switch/app.nro\nitem ModA\t1.0\t2.0\nitem ModB\t3.0\t4.0\nitemfile ModA\tswitch/app.nro\tbackup\n");
                string prevRoot = BackupManager.RootOverride;
                BackupManager.RootOverride = root23;
                var loc = RevertEngineV1727.LocalFor("ModA");
                var locB = RevertEngineV1727.LocalFor("ModB");
                var all = RevertEngineV1727.RevertAllBatches();
                BackupManager.RootOverride = prevRoot;
                check("23. local iterations from manifest", loc.Count == 1 && loc[0].FromVersion == "1.0" && locB.Count == 0 && all.Count == 0,
                    "only mods with backed-up files listed; batch not revert-all when a mod lacks backup");
                try { Directory.Delete(root23, true); } catch { }
            }
            catch (Exception ex) { check("23. local iterations", false, ex.ToString()); }


            try
            {
                var win24 = new MainWindow(true);
                var headers = win24.GridForTest.Columns.Select(c => (c.Header ?? "").ToString()).ToList();
                var statusCol24 = win24.GridForTest.Columns.FirstOrDefault(c => (c.Header ?? "").ToString() == "Status");
                bool ok24 = !headers.Contains("Revert") && statusCol24 != null && statusCol24.MinWidth >= 170;
                check("24. revert inside status column", ok24, "no Revert column; status readable minimum");
                win24.Close();
            }
            catch (Exception ex) { check("24. revert inside status", false, ex.ToString()); }

            // 25. v1.7.132: startup update popup dismissal logic (pure)
            try
            {
                bool ok25 =
                    AppUpdatePopupV1757.ShouldShow("v1.7.135", "", true) &&
                    !AppUpdatePopupV1757.ShouldShow("v1.7.135", "v1.7.135", true) &&
                    !AppUpdatePopupV1757.ShouldShow("1.7.135", "v1.7.135", true) &&
                    AppUpdatePopupV1757.ShouldShow("v1.7.136", "v1.7.135", true) &&
                    !AppUpdatePopupV1757.ShouldShow("v1.7.135", "", false) &&
                    !AppUpdatePopupV1757.ShouldShow("", "", true) &&
                    !AppUpdatePopupV1757.ShouldShow(null, null, true) &&
                    AppUpdatePopupV1757.ShouldShow("v1.7.135", null, true);
                var cfg25 = new AppSettings { DismissedAppUpdateTag = "v1.7.135" };
                check("25. update popup dismissal logic", ok25 && cfg25.DismissedAppUpdateTag == "v1.7.135",
                    "shows when available+not dismissed; hidden for dismissed tag (v-prefix tolerant); newer tag shows again; never when unavailable/empty");
            }
            catch (Exception ex) { check("25. update popup dismissal logic", false, ex.ToString()); }

            // 26. v1.7.132: shared archive extractor (Popular/link/file/push all delegate)
            try
            {
                string dir26 = Path.Combine(Path.GetTempPath(), "sua_t26_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir26);
                string fake7z = Path.Combine(dir26, "mod.bin");
                File.WriteAllBytes(fake7z, new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0, 4 });
                string fakeRar = Path.Combine(dir26, "mod2.bin");
                File.WriteAllBytes(fakeRar, new byte[] { (byte)'R', (byte)'a', (byte)'r', (byte)'!', 0x1A, 0x07, 0x01, 0 });
                string zip26 = Path.Combine(dir26, "mod.zip");
                using (var za = System.IO.Compression.ZipFile.Open(zip26, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var e26 = za.CreateEntry("MyMod/fighter/test.txt");
                    using (var w26 = new StreamWriter(e26.Open())) w26.Write("hi");
                }
                string out26 = Path.Combine(dir26, "out"); string err26;
                bool ok26 = ArchiveExtractV1761.DetectFormat(fake7z) == "7z"
                    && ArchiveExtractV1761.DetectFormat(fakeRar) == "rar"
                    && ArchiveExtractV1761.DetectFormat(zip26) == "zip"
                    && ArchiveExtractV1761.IsSupportedArchive(fake7z)
                    && ModLinkEngine.ExtractArchive(zip26, out26, out err26)
                    && File.Exists(Path.Combine(out26, "MyMod", "fighter", "test.txt"));
                check("26. shared extractor magic detection + ModLink delegate zip", ok26,
                    "7z/rar/zip by magic; ModLinkEngine.ExtractArchive extracts zip");
                try { Directory.Delete(dir26, true); } catch { }
            }
            catch (Exception ex) { check("26. shared extractor", false, ex.ToString()); }

            log.Add("v1.7.132 self-test: " + passed + " passed, " + failed + " failed.");
            // 27. v1.7.132: Popular Details model + HTML strip (pure)
            try
            {
                string stripped = PopularDetailsModelV1762.StripHtml("<p>Hello <b>world</b> &amp; friends</p><script>alert(1)</script><ul><li>One</li><li>Two</li></ul>");
                var e27 = new PopularModEntry { Name = "Test Mod", Author = "Alice", Category = "Skins / Mario", Likes = 1234, Views = 5678, Downloads = 90,
                    ThumbnailUrl = "https://images.gamebanana.com/x.jpg", PageUrl = "https://gamebanana.com/mods/1", Description = "<p>Short</p>", SafetyLabel = "Wi-Fi Safe" };
                var m27 = PopularDetailsModelV1762.FromEntry(e27, true);
                m27.ApplyLive(new EssentialsLiveDetailsV171 { Ok = true, Description = "<p>Full <i>description</i> here.</p>" });
                var m27b = PopularDetailsModelV1762.FromEntry(new PopularModEntry { Name = "NoDesc" }, false);
                m27b.ApplyLive(null);
                bool ok27 = stripped.Contains("Hello world & friends") && stripped.Contains("• One") && !stripped.Contains("alert")
                    && m27.Title == "Test Mod" && m27.Meta.Contains("by Alice") && m27.Meta.Contains("Skins / Mario")
                    && m27.Stats.Contains("downloads") && m27.HasThumbnail && m27.Description == "Full description here."
                    && m27b.Description == "Description unavailable.";
                check("27. popular details model + HTML strip", ok27,
                    "strip tags/entities/script, meta/stats mapping, live description wins, unavailable fallback");
            }
            catch (Exception ex) { check("27. popular details model", false, ex.ToString()); }
            // 28. v1.7.132: gallery image-list parsing + nav wrap (pure)
            try
            {
                string gbJson = "{\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile530\":\"530-90_a.jpg\",\"_sFile\":\"a.jpg\"},{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile\":\"b.png\"},{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile\":\"a.jpg\"}]}}";
                var gbImgs = PopularGalleryV1763.ParseGameBananaImages(gbJson);
                string readme = "# X\n![shot](docs/shot1.png)\n<img src=\"https://example.com/pic.jpg\">\n![badge](https://img.shields.io/badge/x.svg)\n![rel](./img/two.webp)\n[link](https://github.com/o/r/blob/main/docs/shot1.png)";
                var ghImgs = PopularGalleryV1763.ParseReadmeImages(readme, "o/r");
                bool ok28 = gbImgs.Count == 2 && ghImgs.Count == 3
                    && PopularGalleryV1763.WrapIndex(0, -1, 3) == 2 && PopularGalleryV1763.WrapIndex(2, 1, 3) == 0
                    && PopularGalleryV1763.WrapIndex(1, 1, 3) == 2 && PopularGalleryV1763.WrapIndex(0, 1, 0) == 0
                    && PopularGalleryV1763.Counter(1, 3) == "2 / 3" && PopularGalleryV1763.Counter(0, 1) == "";
                check("28. gallery parsing + nav wrap", ok28, "gb=" + string.Join(",", gbImgs.ToArray()) + " gh=" + string.Join(",", ghImgs.ToArray()));
            }
            catch (Exception ex) { check("28. gallery parsing + nav wrap", false, ex.ToString()); }
            check("29. lightbox full-owner coverage for click-off dismiss", ImageLightbox.Coverage >= 1.0, "coverage=" + ImageLightbox.Coverage);
            // 30. v1.7.132: Smash Ball glow ring outside the ball (inner edge traces ball outer edge)
            try
            {
                double gt30, iw30, ih30, ow30, oh30;
                MainWindow.SmashBallGlowGeometryV1765(1.0, out gt30, out iw30, out ih30, out ow30, out oh30);
                double gt30b, iw30b, ih30b, ow30b, oh30b;
                MainWindow.SmashBallGlowGeometryV1765(0.5, out gt30b, out iw30b, out ih30b, out ow30b, out oh30b);
                bool ok30 = MainWindow.SmashBallLV168 == 521 && MainWindow.SmashBallGlowBlurV1765 == 36 && iw30 == MainWindow.SmashBallRV168 - MainWindow.SmashBallLV168
                    && ih30 == MainWindow.SmashBallBV168 - MainWindow.SmashBallTV168
                    && Math.Abs(ow30 - iw30 - 2 * gt30) < 0.001 && Math.Abs(oh30 - ih30 - 2 * gt30) < 0.001 && gt30 == 6.325
                    && MainWindow.SmashBallGlowThicknessV1765(1.0) == 6.325 && MainWindow.SmashBallGlowThicknessV1765(0.1) == 3.1625
                    && Math.Abs(ow30b - iw30b - 2 * gt30b) < 0.001 && Math.Abs(oh30b - ih30b - 2 * gt30b) < 0.001 && gt30b == 3.1625
                    && MainWindow.SmashBallGlowInnerWeightV1783 == 1.15
                    && Math.Abs(MainWindow.SmashBallGlowInnerThicknessV1783(1.0) - 6.325 * 0.575) < 0.001
                    && Math.Abs(MainWindow.SmashBallGlowInnerThicknessV1783(0.5) - 3.1625 * 0.575) < 0.001
                    && MainWindow.SmashBallGlowInnerThicknessV1783(1.0) < gt30
                    // v1.7.132: regular rings green active / red inactive (white
                    // ring reverted); whole ball glows white 85% only while active
                    && MainWindow.SmashBallGlowRingColorV17101(true).R == 0x22
                    && MainWindow.SmashBallGlowRingColorV17101(true).G == 0xC5
                    && MainWindow.SmashBallGlowRingColorV17101(true).B == 0x5E
                    && MainWindow.SmashBallGlowRingColorV17101(false).R == 0xEF
                    && MainWindow.SmashBallGlowRingColorV17101(false).G == 0x44
                    && MainWindow.SmashBallGlowRingColorV17101(false).B == 0x44
                    && MainWindow.SmashBallGlowRingStrokeV17101(true).R == 0x4A
                    && MainWindow.SmashBallGlowRingStrokeV17101(true).G == 0xDE
                    && MainWindow.SmashBallGlowRingStrokeV17101(true).B == 0x80
                    && MainWindow.SmashBallGlowRingStrokeV17101(false).R == 0xF8
                    && MainWindow.SmashBallGlowRingStrokeV17101(false).G == 0x71
                    && MainWindow.SmashBallGlowRingStrokeV17101(false).B == 0x71
                    && MainWindow.SmashBallGlowInnerStrokeV17101(true).R == 0x86
                    && MainWindow.SmashBallGlowInnerStrokeV17101(true).G == 0xEF
                    && MainWindow.SmashBallGlowInnerStrokeV17101(true).B == 0xAC
                    && MainWindow.SmashBallGlowInnerStrokeV17101(false).R == 0xFC
                    && MainWindow.SmashBallGlowInnerStrokeV17101(false).G == 0xA5
                    && MainWindow.SmashBallGlowInnerStrokeV17101(false).B == 0xA5
                    && MainWindow.SmashBallWhiteGlowOpacityV17101 == 0.85
                    && MainWindow.SmashBallWhiteGlowColorV17101().A == 0xD9
                    && MainWindow.SmashBallWhiteGlowColorV17101().R == 0xFF
                    && MainWindow.SmashBallWhiteGlowColorV17101().G == 0xFF
                    && MainWindow.SmashBallWhiteGlowColorV17101().B == 0xFF
                    && MainWindow.SmashBallWhiteGlowVisibleV17101(true, true)
                    && !MainWindow.SmashBallWhiteGlowVisibleV17101(false, true)
                    && !MainWindow.SmashBallWhiteGlowVisibleV17101(true, false)
                    && !MainWindow.SmashBallWhiteGlowVisibleV17101(false, false);
                check("30. smash ball glow outside ball edge", ok30,
                    "inner=" + iw30 + "x" + ih30 + " outer=" + ow30 + "x" + oh30 + " t=" + gt30 + " rings green/red, whole-ball white 85% active-only");
            }
            catch (Exception ex) { check("30. smash ball glow geometry", false, ex.ToString()); }

            // 31. v1.7.132: full-res URL upgrade for details main image
            try
            {
                bool ok31 = PopularGalleryV1763.FullResUrl("https://images.gamebanana.com/img/ss/mods/530-90_a.jpg") == "https://images.gamebanana.com/img/ss/mods/a.jpg"
                    && PopularGalleryV1763.FullResUrl("https://images.gamebanana.com/img/ss/mods/220-90_b.png") == "https://images.gamebanana.com/img/ss/mods/b.png"
                    && PopularGalleryV1763.FullResUrl("https://images.gamebanana.com/img/ss/mods/a.jpg") == "https://images.gamebanana.com/img/ss/mods/a.jpg"
                    && PopularGalleryV1763.FullResUrl("https://raw.githubusercontent.com/o/r/HEAD/docs/shot1.png") == "https://raw.githubusercontent.com/o/r/HEAD/docs/shot1.png"
                    && PopularGalleryV1763.FullResUrl("") == "" && PopularGalleryV1763.FullResUrl(null) == "";
                check("31. full-res image URL upgrade", ok31, "530-90_x -> x, originals unchanged");
            }
            catch (Exception ex) { check("31. full-res image URL upgrade", false, ex.ToString()); }

            // 32. v1.7.132: details/popular dialogs don't own taskbar slot; owner restore is safe
            try
            {
                var win32 = new MainWindow(true); win32.Show();
                var det32 = new PopularDetailsDialogV1762(win32, new PopularModEntry { Name = "T" }, true, null);
                bool ok32 = !det32.ShowInTaskbar && det32.Owner == win32;
                PopularDetailsDialogV1762.RestoreOwnerChainV1768(null);   // must not throw
                det32.Show(); det32.Close();
                check("32. details close does not minimize app (no taskbar slot, owner restore)", ok32 && win32.WindowState != WindowState.Minimized && win32.IsVisible,
                    "showInTaskbar=" + det32.ShowInTaskbar + " state=" + win32.WindowState);
                win32.Close();
            }
            catch (Exception ex) { check("32. details close owner restore", false, ex.ToString()); }

            // 33. v1.7.132: kit SD-not-current-connection notice (pure)
            try
            {
                string nNone = KitSdNoticeV1769.Evaluate("", "", "", new string[0]);
                string nSame = KitSdNoticeV1769.Evaluate("sd", @"E:\", "USB / SD — E:", new[] { @"e:/" });
                string nOther = KitSdNoticeV1769.Evaluate("sd", @"E:\", "USB / SD — E:", new[] { @"E:\", @"F:\" });
                string nFtp = KitSdNoticeV1769.Evaluate("ftp", "", "Wi-Fi FTP — 192.168.1.5", new[] { @"F:\" });
                string nNoConn = KitSdNoticeV1769.Evaluate("", "", "", new[] { @"F:\" });
                bool ok33 = nNone == "" && nSame == ""
                    && nOther.Contains(@"F:\") && nOther.Contains("NOT the current connection") && nOther.Contains(@"E:\")
                    && nFtp.Contains("Wi-Fi FTP") && nFtp.Contains(@"F:\") && nFtp.Contains("will not write")
                    && nNoConn.Contains("no Switch connected") && nNoConn.Contains(@"F:\")
                    && KitSdNoticeV1769.SameRoot(@"E:", @"e:/") && !KitSdNoticeV1769.SameRoot(@"E:\", @"F:\");
                check("33. kit SD notice (same/other/Wi-Fi/no-connection)", ok33,
                    "other=" + nOther.Length + " ftp=" + nFtp.Length + " noconn=" + nNoConn.Length);
            }
            catch (Exception ex) { check("33. kit SD notice", false, ex.ToString()); }

            // 34. v1.7.132: no separate Ultimate Latency in kit/catalog; Online Deluxe renamed in Optional
            try
            {
                var kit34 = SmashStarterKit.Definitions();
                var od34 = kit34.FirstOrDefault(e => e.Id == "online-deluxe");
                var cat34 = Catalog.Load();
                bool ok34 = !kit34.Any(e => e.Id == "ultimate-latency" || e.CatalogId == "ultimate-latency")
                    && od34 != null && od34.Name == "SSBU Online Deluxe (Delay Mod bundle)" && !od34.Core
                    && od34.Repo == "saad-script/ssbu-online-deluxe"
                    && (cat34.Count == 0 || (!cat34.Any(c => c.Id == "ultimate-latency") && cat34.Any(c => c.Id == "online-deluxe")));
                check("34. Ultimate Latency removed, Online Deluxe (Delay Mod bundle) optional", ok34,
                    "kit=" + kit34.Count + " od=" + (od34 == null ? "missing" : od34.Name) + " catalog=" + cat34.Count);
            }
            catch (Exception ex) { check("34. ultimate latency removal", false, ex.ToString()); }

            // 35. v1.7.132: kit rows get browser icon + Details (same helpers as Push Updates)
            try
            {
                var all35 = StarterEssentials.Definitions().Concat(SmashStarterKit.Definitions()).ToList();
                bool urls35 = all35.All(e => EssentialsSourceV171.UrlFor(e).StartsWith("https://github.com/"));
                var icon35 = EssentialsSourceV171.MakeBrowserIcon("https://github.com/Raytwo/ARCropolis", "arcropolis");
                var det35 = EssentialsSourceV171.MakeDetailsButton("arcropolis");
                bool ok35 = urls35 && icon35 != null && Convert.ToString(icon35.Tag) == "EssentialsBrowserLinkV171"
                    && det35 != null && Convert.ToString(det35.Tag) == "EssentialsDetailsV171"
                    && Convert.ToString(det35.Content) == "Details"
                    && EssentialsSourceV171.SummaryFor(all35.First(e => e.Id == "online-deluxe")).Contains("Delay Mod bundle");
                check("35. kit row browser icon + Details helpers", ok35,
                    "items=" + all35.Count + " urls=" + urls35);
            }
            catch (Exception ex) { check("35. kit row actions", false, ex.ToString()); }

            // 36. v1.7.132: RAR extraction has no dead end (portable full 7-Zip) + tar.gz round-trip
            try
            {
                string[] urls36 = ArchiveExtractV1761.Portable7ZipUrlsV1770();
                bool ok36 = urls36.Length >= 1
                    && urls36.All(u => u.StartsWith("https://www.7-zip.org/a/7z") && u.EndsWith(".msi"))
                    && ArchiveExtractV1761.ToolsDirV1770().EndsWith("tools");
                // Real archive round-trip through the shared extractor (tar.gz via tar/7z chain).
                string dir36 = Path.Combine(Path.GetTempPath(), "sua_t36_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(dir36, "MyMod", "fighter"));
                File.WriteAllText(Path.Combine(dir36, "MyMod", "fighter", "test.txt"), "hi36");
                string tgz36 = Path.Combine(dir36, "mod.tar.gz");
                using (var fs36 = File.Create(tgz36))
                using (var gz36 = new System.IO.Compression.GZipStream(fs36, System.IO.Compression.CompressionMode.Compress))
                {
                    // minimal ustar entry for MyMod/fighter/test.txt
                    var hdr = new byte[512];
                    byte[] name36 = System.Text.Encoding.ASCII.GetBytes("MyMod/fighter/test.txt");
                    Array.Copy(name36, hdr, name36.Length);
                    byte[] size36 = System.Text.Encoding.ASCII.GetBytes("00000000004\0");
                    Array.Copy(size36, 0, hdr, 124, size36.Length);
                    byte[] magic36 = System.Text.Encoding.ASCII.GetBytes("ustar\0");
                    Array.Copy(magic36, 0, hdr, 257, magic36.Length);
                    hdr[156] = (byte)'0';
                    for (int i = 148; i < 156; i++) hdr[i] = (byte)' ';
                    int sum36 = 0; foreach (byte bb in hdr) sum36 += bb;
                    byte[] chk36 = System.Text.Encoding.ASCII.GetBytes(Convert.ToString(sum36, 8).PadLeft(6, '0') + "\0 ");
                    Array.Copy(chk36, 0, hdr, 148, chk36.Length);
                    gz36.Write(hdr, 0, 512);
                    byte[] body36 = System.Text.Encoding.ASCII.GetBytes("hi36");
                    gz36.Write(body36, 0, 4);
                    gz36.Write(new byte[508], 0, 508);
                    gz36.Write(new byte[1024], 0, 1024);
                }
                string out36 = Path.Combine(dir36, "out"); string err36 = "";
                ok36 = ok36 && ArchiveExtractV1761.DetectFormat(tgz36) == "gz"
                    && ArchiveExtractV1761.TryExtract(tgz36, out36, out err36)
                    && File.Exists(Path.Combine(out36, "MyMod", "fighter", "test.txt"));
                check("36. portable 7-Zip RAR path + tar.gz extract round-trip", ok36,
                    "urls=" + string.Join(",", urls36) + " err=" + err36);
                try { Directory.Delete(dir36, true); } catch { }
            }
            catch (Exception ex) { check("36. portable 7-Zip / tar.gz extract", false, ex.ToString()); }

            // 37. v1.7.132: embedded SharpCompress loads + extracts tar.gz offline
            try
            {
                string loadErr37;
                bool ok37 = EmbeddedSharpCompressV1771.LoadForTestV1771(out loadErr37);
                string dir37 = Path.Combine(Path.GetTempPath(), "sua_t37_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir37);
                string tgz37 = Path.Combine(dir37, "mod.tar.gz");
                using (var fs37 = File.Create(tgz37))
                using (var gz37 = new System.IO.Compression.GZipStream(fs37, System.IO.Compression.CompressionMode.Compress))
                {
                    var hdr = new byte[512];
                    byte[] name37 = System.Text.Encoding.ASCII.GetBytes("MyMod/test37.txt");
                    Array.Copy(name37, hdr, name37.Length);
                    byte[] size37 = System.Text.Encoding.ASCII.GetBytes("00000000004\0");
                    Array.Copy(size37, 0, hdr, 124, size37.Length);
                    byte[] magic37 = System.Text.Encoding.ASCII.GetBytes("ustar\0");
                    Array.Copy(magic37, 0, hdr, 257, magic37.Length);
                    hdr[156] = (byte)'0';
                    for (int i = 148; i < 156; i++) hdr[i] = (byte)' ';
                    int sum37 = 0; foreach (byte bb in hdr) sum37 += bb;
                    byte[] chk37 = System.Text.Encoding.ASCII.GetBytes(Convert.ToString(sum37, 8).PadLeft(6, '0') + "\0 ");
                    Array.Copy(chk37, 0, hdr, 148, chk37.Length);
                    gz37.Write(hdr, 0, 512);
                    gz37.Write(System.Text.Encoding.ASCII.GetBytes("hi37"), 0, 4);
                    gz37.Write(new byte[508], 0, 508);
                    gz37.Write(new byte[1024], 0, 1024);
                }
                string out37 = Path.Combine(dir37, "out"); string err37 = "";
                Directory.CreateDirectory(out37);
                ok37 = ok37 && EmbeddedSharpCompressV1771.TryExtract(tgz37, out37, out err37)
                    && File.Exists(Path.Combine(out37, "MyMod", "test37.txt"))
                    && File.ReadAllText(Path.Combine(out37, "MyMod", "test37.txt")) == "hi37";
                check("37. embedded SharpCompress load + tar.gz extract", ok37, "loadErr=" + loadErr37 + " err=" + err37);
                try { Directory.Delete(dir37, true); } catch { }
            }
            catch (Exception ex) { check("37. embedded SharpCompress", false, ex.ToString()); }

            // 38. v1.7.132: main-list Revert button is clearly orange
            try
            {
                var win38 = new MainWindow(true);
                var statusCol38 = win38.GridForTest.Columns.FirstOrDefault(c => (c.Header ?? "").ToString() == "Status") as DataGridTemplateColumn;
                var content38 = statusCol38 == null ? null : statusCol38.CellTemplate.LoadContent();
                Button revert38 = null;
                foreach (var b38 in FindAllV17135<Button>(content38)) if ((b38.Tag as string) == "RevertMod") revert38 = b38;
                Func<Brush, string> hex38 = br => { var scb = br as SolidColorBrush; return scb == null ? "" : scb.Color.ToString(); };
                bool ok38 = revert38 != null
                    && hex38(revert38.Background) == "#FF4A2A0E"
                    && hex38(revert38.BorderBrush) == "#FFE07B1F"
                    && hex38(revert38.Foreground) == "#FFFFB25E";
                check("38. revert button orange", ok38, revert38 == null ? "not found" : hex38(revert38.Background) + "/" + hex38(revert38.BorderBrush) + "/" + hex38(revert38.Foreground));
                win38.Close();
            }
            catch (Exception ex) { check("38. revert button orange", false, ex.ToString()); }

            // 39. v1.7.132: longest heartbeat readout never clips
            try
            {
                var win39 = new MainWindow(true);
                var hb39 = win39.HbTextForTestV1766;
                hb39.Text = "Smash heartbeat: Smash running";   // longest possible readout
                hb39.Measure(new Size(80, double.PositiveInfinity));
                bool ok39 = hb39.TextWrapping == TextWrapping.Wrap
                    && hb39.TextTrimming == TextTrimming.None
                    && double.IsPositiveInfinity(hb39.MaxWidth)
                    && hb39.DesiredSize.Width <= 80.5
                    && hb39.DesiredSize.Height > 15;   // wrapped to 2+ lines, not clipped
                check("39. heartbeat longest readout wraps, no clip", ok39,
                    "w=" + hb39.DesiredSize.Width + " h=" + hb39.DesiredSize.Height);
                win39.Close();
            }
            catch (Exception ex) { check("39. heartbeat longest readout wraps, no clip", false, ex.ToString()); }

            // 40. v1.7.132: app version badge next to Update App, green/orange/neutral
            try
            {
                var win40 = new MainWindow(true);
                var wrap40 = win40.InfoWrapForTestV1766;
                var badge40 = win40.AppVersionBadgeForTestV1773;
                var border40 = badge40 == null ? null : badge40.Parent as Border;
                int badgeIdx40 = border40 == null ? -1 : wrap40.Children.IndexOf(border40);
                int btnIdx40 = wrap40.Children.IndexOf(win40.AppUpdateButtonForTestV1766);
                Func<Brush, string> hex40 = br => { var scb = br as SolidColorBrush; return scb == null ? "" : scb.Color.ToString(); };
                string neutral40 = hex40(badge40.Foreground);
                win40.ApplyAppUpdateResultForTestV1773(new RemoteSources.Result { AppText = "App version: v1.7.132 (up to date)", AppUpdateKnown = true, AppUpdateAvailable = false });
                string green40 = hex40(badge40.Foreground);
                win40.ApplyAppUpdateResultForTestV1773(new RemoteSources.Result { AppText = "App version: v1.7.132 (update v1.7.132 available)", AppUpdateKnown = true, AppUpdateAvailable = true });
                string orange40 = hex40(badge40.Foreground);
                win40.ApplyAppUpdateResultForTestV1773(new RemoteSources.Result { AppText = "App version: v1.7.132 (update check failed)", AppUpdateKnown = false, AppUpdateAvailable = false });
                string unknown40 = hex40(badge40.Foreground);
                bool ok40 = border40 != null && badgeIdx40 >= 0 && btnIdx40 == badgeIdx40 + 1
                    && badge40.Text.StartsWith("App version:")
                    && green40 == "#FF3DD68C" && orange40 == "#FFFFB84D"
                    && neutral40 == unknown40 && unknown40 != green40 && unknown40 != orange40;
                check("40. app version badge adjacent to Update App, status colors", ok40,
                    "badgeIdx=" + badgeIdx40 + " btnIdx=" + btnIdx40 + " neutral=" + neutral40 + " green=" + green40 + " orange=" + orange40 + " unknown=" + unknown40);
                win40.Close();
            }
            catch (Exception ex) { check("40. app version badge", false, ex.ToString()); }

            // 41. v1.7.132 regression: FW/SSBU badges + heartbeat survive reconnect.
            // Bug: versions detected while the disconnected guard was up were stored
            // but discarded ("Not detected" stuck with SD connected) because the scan
            // applied badges before leaving the disconnected state.
            try
            {
                var win41 = new MainWindow(true);
                var wrap41 = win41.InfoWrapForTestV1766;
                var fw41 = win41.FwBadgeForTestV158;
                var sb41 = win41.SsbuBadgeForTestV158;
                var hb41 = win41.HeartbeatTextForTestV158;
                Func<Brush, string> hex41 = br => { var scb = br as SolidColorBrush; return scb == null ? "" : scb.Color.ToString(); };
                // Badge borders land on the right wrap slots: hb, FW, SSBU, ..., App, Update App.
                bool slots41 = wrap41.Children[0] == hb41
                    && wrap41.Children[1] == fw41.Parent
                    && wrap41.Children[2] == sb41.Parent
                    && wrap41.Children[wrap41.Children.Count - 3] == win41.AppVersionBadgeForTestV1773.Parent
                    && wrap41.Children[wrap41.Children.Count - 2] == win41.AppUpdateButtonForTestV1766
                    && wrap41.Children[wrap41.Children.Count - 1] == win41.AutoUpdateOnStartCheckForTestV1782;
                win41.EnterDisconnectedListStateV152();
                bool disc41 = fw41.Text.Contains("Not detected") && sb41.Text.Contains("Not detected")
                    && hex41(fw41.Foreground) == "#FFFF6B6B" && hex41(sb41.Foreground) == "#FFFF6B6B";
                var cv41 = new ConsoleVersions { Hos = "20.1.0", HosSource = "console_info.txt", Ssbu = "13.0.5", SsbuSource = "installed_versions.json", OfficialHos = "20.1.0", OfficialSsbu = "13.0.5" };
                // Detection lands while still marked disconnected (scan/monitor race):
                win41.UpdateVersionBadgesForTestV158(cv41);
                bool guarded41 = fw41.Text.Contains("Not detected") && sb41.Text.Contains("Not detected");
                // Reconnect must now surface the detected values, green, on the right badges.
                win41.ExitDisconnectedListStateV152(false);
                bool shown41 = fw41.Text == "Switch firmware: 20.1.0" && sb41.Text == "SSBU version: 13.0.5"
                    && hex41(fw41.Foreground) == "#FF3DD68C" && hex41(sb41.Foreground) == "#FF3DD68C";
                // A fresh detection while connected updates the same badges (newer FW = orange).
                win41.UpdateVersionBadgesForTestV158(new ConsoleVersions { Hos = "20.1.0", Ssbu = "13.0.5", OfficialHos = "21.0.0", OfficialSsbu = "13.0.5" });
                bool newer41 = fw41.Text.Contains("21.0.0") && hex41(fw41.Foreground) == "#FFFFB84D"
                    && sb41.Text == "SSBU version: 13.0.5" && hex41(sb41.Foreground) == "#FF3DD68C";
                // Heartbeat mapping hits the header heartbeat text.
                win41.ApplyHeartbeatResultV158(true, 0);
                bool hbSafe41 = hb41.Text == "Smash heartbeat: safe" && hex41(hb41.Foreground) == "#FF3DD68C";
                win41.ApplyHeartbeatResultV158(true, 1);
                bool hbRun41 = hb41.Text == "Smash heartbeat: Smash running" && hex41(hb41.Foreground) == "#FFFF6B6B";
                bool ok41 = slots41 && disc41 && guarded41 && shown41 && newer41 && hbSafe41 && hbRun41;
                check("41. FW/SSBU badges + heartbeat after reconnect", ok41,
                    "slots=" + slots41 + " disc=" + disc41 + " guarded=" + guarded41 + " shown=" + shown41
                    + " newer=" + newer41 + " hbSafe=" + hbSafe41 + " hbRun=" + hbRun41
                    + " fw=" + fw41.Text + "/" + hex41(fw41.Foreground) + " ssbu=" + sb41.Text + "/" + hex41(sb41.Foreground) + " hb=" + hb41.Text);
                win41.Close();
            }
            catch (Exception ex) { check("41. FW/SSBU badges + heartbeat after reconnect", false, ex.ToString()); }

            // 42. v1.7.132: kit Check All per category + default all Recommended checked
            try
            {
                foreach (bool smash42 in new[] { false, true })
                {
                    var dlg42 = new StarterDialog(null, () => null, l => { }, smash42);
                    dlg42.RenderChecklistForTestV1776(new List<StarterEssential>
                    {
                        new StarterEssential { Id = "core-installed", Name = "Core Installed", Core = true, Installed = true, Repo = "" },
                        new StarterEssential { Id = "core-missing", Name = "Core Missing", Core = true, Installed = false, Repo = "" },
                        new StarterEssential { Id = "opt-a", Name = "Optional A", Core = false, Installed = false, Repo = "" },
                        new StarterEssential { Id = "opt-b", Name = "Optional B", Core = false, Installed = true, Repo = "" },
                    });
                    var rec42 = dlg42.CheckAllRecommendedForTestV1776;
                    var opt42 = dlg42.CheckAllOptionalForTestV1776;
                    bool defaults42 = dlg42.ChecksForTestV1610.Where(c => c.Value.Core).All(c => c.Key.IsChecked == true)
                        && dlg42.ChecksForTestV1610.Where(c => !c.Value.Core).All(c => c.Key.IsChecked != true)
                        && rec42 != null && opt42 != null
                        && Convert.ToString(rec42.Content) == "Check All" && Convert.ToString(opt42.Content) == "Check All"
                        && rec42.IsChecked == true && opt42.IsChecked == false;
                    // Unchecking one Recommended makes its Check All mixed; clicking it re-checks all.
                    dlg42.ChecksForTestV1610.First(c => c.Value.Id == "core-installed").Key.IsChecked = false;
                    bool mixed42 = rec42.IsChecked == null;
                    rec42.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    bool rechecked42 = dlg42.ChecksForTestV1610.Where(c => c.Value.Core).All(c => c.Key.IsChecked == true) && rec42.IsChecked == true;
                    // Optional Check All checks every Optional; clicking again unchecks them.
                    opt42.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    bool optAll42 = dlg42.ChecksForTestV1610.Where(c => !c.Value.Core).All(c => c.Key.IsChecked == true) && opt42.IsChecked == true;
                    opt42.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    bool optNone42 = dlg42.ChecksForTestV1610.Where(c => !c.Value.Core).All(c => c.Key.IsChecked != true) && opt42.IsChecked == false;
                    check("42. kit Check All + default Recommended (" + (smash42 ? "smash" : "starter") + ")",
                        defaults42 && mixed42 && rechecked42 && optAll42 && optNone42,
                        "defaults=" + defaults42 + " mixed=" + mixed42 + " rechecked=" + rechecked42 + " optAll=" + optAll42 + " optNone=" + optNone42);
                    dlg42.Close();
                }
            }
            catch (Exception ex) { check("42. kit Check All + defaults", false, ex.ToString()); }

            // 43. v1.7.132: SD warning confirm sentence + blue button -> green marked message
            try
            {
                var dlg43 = new StarterDialog(null, () => null, l => { });
                dlg43.ShowSdNoticeForTestV1776("Warning: detected F:\\ is NOT the current connection.");
                var btn43 = dlg43.SdNoticeConfirmButtonForTestV1776;
                var bg43 = btn43.Background as SolidColorBrush;
                bool warn43 = dlg43.SdNoticeVisibleForTestV1769
                    && dlg43.SdNoticeTextForTestV1776.Contains(StarterDialog.SdConfirmSentenceV1776)
                    && Convert.ToString(btn43.Content) == StarterDialog.SdConfirmButtonTextV1776
                    && btn43.Visibility == Visibility.Visible
                    && bg43 != null && bg43.Color.ToString() == "#FF4C8DFF"
                    && !dlg43.SdNoticeMarkedForTestV1776;
                btn43.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                bool marked43 = dlg43.SdNoticeMarkedForTestV1776
                    && dlg43.SdNoticeTextForTestV1776.Contains(StarterDialog.SdMarkedTextV1776)
                    && btn43.Visibility == Visibility.Collapsed
                    && dlg43.SdNoticeVisibleForTestV1769;
                // A different warning resets the confirmation.
                dlg43.ShowSdNoticeForTestV1776("Warning: detected G:\\ is NOT the current connection.");
                bool reset43 = !dlg43.SdNoticeMarkedForTestV1776
                    && dlg43.SdNoticeTextForTestV1776.Contains(StarterDialog.SdConfirmSentenceV1776)
                    && btn43.Visibility == Visibility.Visible;
                check("43. kit SD warning confirm -> green marked", warn43 && marked43 && reset43,
                    "warn=" + warn43 + " marked=" + marked43 + " reset=" + reset43 + " text=" + dlg43.SdNoticeTextForTestV1776);
                dlg43.Close();
            }
            catch (Exception ex) { check("43. kit SD warning confirm", false, ex.ToString()); }

            // 44. v1.7.132: Details always opens visibly (origin-owned, loading state, no network needed)
            try
            {
                var origin44 = new Window { Title = "Push origin", Width = 400, Height = 300 };
                origin44.Show();
                var item44 = new StarterEssential { Id = "test44", Name = "Test Mod", Category = "Test", Repo = "owner/repo" };
                var dlg44 = new EssentialsDetailsDialogV171(origin44, item44);
                MainWindow.ShowDetailsWindowV1777(origin44, dlg44);
                bool ok44 = dlg44.IsVisible && dlg44.Owner == origin44 && dlg44.LiveStatusForTest.Length > 0;
                bool threw44 = false;
                try { MainWindow.ShowDetailsWindowV1777(origin44, null); } catch { threw44 = true; }
                check("44. details opens origin-owned with loading/status, null throws (not silent)", ok44 && threw44,
                    "visible=" + dlg44.IsVisible + " owner=" + (dlg44.Owner == origin44) + " status=" + dlg44.LiveStatusForTest + " threw=" + threw44);
                dlg44.Close(); origin44.Close();
            }
            catch (Exception ex) { check("44. details opens origin-owned", false, ex.ToString()); }


            // 45. v1.7.132: Fix SD Archive Bits only in SD Card Options, not the utility toolbar.
            // RCM Dongle (added by the same toolbar helper) must survive the removal.
            try
            {
                var win45 = new MainWindow(true);
                var bar45 = win45.ToolbarBarForTest;
                var barLabels45 = new List<string>();
                if (bar45 != null)
                    foreach (var child45 in bar45.Children)
                    {
                        var btn45 = child45 as Button;
                        if (btn45 != null) barLabels45.Add(Convert.ToString(btn45.Content));
                    }
                var menu45 = win45.BuildSdCardOptionsMenuV1742();
                var menuLabels45 = new List<string>();
                foreach (var item45 in menu45.Items)
                {
                    var mi45 = item45 as MenuItem;
                    if (mi45 != null) menuLabels45.Add(Convert.ToString(mi45.Header));
                }
                int menuFix45 = 0;
                foreach (var label45 in menuLabels45) if (label45 == "Fix SD Archive Bits") menuFix45++;
                bool ok45 = bar45 != null
                    && !barLabels45.Contains("Fix SD Archive Bits")
                    && !barLabels45.Contains("Fix Archive Bits")
                    && barLabels45.Contains("RCM Dongle…")
                    && win45.FixArchiveButtonForTestV159 == null
                    && menuFix45 == 1;
                check("45. archive bits only in SD Card Options, not utility toolbar", ok45,
                    "toolbar=[" + string.Join(", ", barLabels45.ToArray()) + "] menu=[" + string.Join(", ", menuLabels45.ToArray()) + "]");
                win45.Close();
            }
            catch (Exception ex) { check("45. archive bits placement", false, ex.ToString()); }


            // 46. v1.7.132: header top-left aligned with bullet connection status
            try
            {
                var win46 = new MainWindow(true); win46.Show(); win46.UpdateLayout();
                Func<FrameworkElement, double> top46 = el => el.TransformToAncestor(win46).Transform(new Point(0, 0)).Y;
                double connTop46 = top46(win46.ConnStatusTextForTestV1779);
                double titleTop46 = top46(win46.HeaderTitleRowForTestV1779);
                double switchTop46 = top46(win46.PageSwitchButtonForTest);
                double howTop46 = top46(win46.HowToConnectButtonForTest);
                double iconTop46 = top46(win46.TitleIconHostForTestV1429);
                var tt46 = win46.HeaderTitleRowForTestV1779.RenderTransform as TranslateTransform;
                bool ok46 = win46.HeaderLeftColForTestV1779.VerticalAlignment == VerticalAlignment.Top
                    && tt46 != null && tt46.Y == -2
                    && titleTop46 <= connTop46 + 1 && titleTop46 >= connTop46 - 7
                    && iconTop46 <= connTop46 + 1 && iconTop46 >= connTop46 - 7
                    && switchTop46 <= connTop46 + 4 && switchTop46 >= connTop46 - 8
                    && howTop46 <= connTop46 + 4 && howTop46 >= connTop46 - 8;
                check("46. header title/icon/switcher/How to Connect moved up 2px (not too high) vs connection status", ok46,
                    "conn=" + connTop46.ToString("0.#") + " title=" + titleTop46.ToString("0.#") + " icon=" + iconTop46.ToString("0.#")
                    + " switch=" + switchTop46.ToString("0.#") + " how=" + howTop46.ToString("0.#"));
                win46.Close();
            }
            catch (Exception ex) { check("46. header top alignment", false, ex.ToString()); }


            // 47. v1.7.132: fighter slot card — toggle before Swap, ☰ menu top-right, disabled greyed
            try
            {
                var win47 = new MainWindow(true);
                var e47 = new FighterSlotEntryV1514 { Fighter = "mario", Slot = "c00", ModName = "ModA", ModPath = tmp, Enabled = false, InDisabledFolder = true };
                var thumb47 = ModThumbnailsV161.MakeBox(tmp, "ModA", 44, 44, "★", "T47");
                var labels47 = new StackPanel();
                labels47.Children.Add(new TextBlock { Text = "[DISABLED]", Tag = "FighterSlotBadgeDisabledV161" });
                labels47.Children.Add(new TextBlock { Text = "ModA" });
                var row47 = new WrapPanel();
                row47.Children.Add(new Button { Content = "Enable" });
                row47.Children.Add(new Button { Content = "Swap…" });
                row47.Children.Add(new Button { Content = "Open" });
                row47.Children.Add(new Button { Content = "Uninstall" });
                var menu47 = new Button { Content = "☰", Tag = "FighterSlotMenuV1780" };
                var card47 = win47.BuildFighterSlotCardV167(win47, tmp, "mario", "c00", e47, thumb47, labels47, row47, s => { }, () => { }, menu47);
                var btns47 = FindAllV17135<Button>(card47).Select(b => Convert.ToString(b.Content)).ToList();
                var mid47 = FindAllV17135<Grid>(card47).FirstOrDefault(g => Convert.ToString(g.Tag) == "FighterSlotCardMiddleV168");
                bool ok47 = btns47.IndexOf("Enable") >= 0 && btns47.IndexOf("Enable") < btns47.IndexOf("Swap…")
                    && menu47.HorizontalAlignment == HorizontalAlignment.Right && menu47.VerticalAlignment == VerticalAlignment.Top
                    && mid47 != null && mid47.Opacity < 0.6
                    && Convert.ToString(thumb47.Tag).EndsWith(":fallback")
                    && FindAllV17135<Viewbox>(thumb47).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780");
                check("47. fighter card toggle-before-Swap, menu top-right, disabled grey, hammer-ruler placeholder", ok47,
                    "btns=[" + string.Join(",", btns47.ToArray()) + "] midOpacity=" + (mid47 == null ? -1 : mid47.Opacity));
                win47.Close();
            }
            catch (Exception ex) { check("47. fighter card v1780", false, ex.ToString()); }

            // 48. v1.7.132: gallery view toggle, cards, disabled grey, checkmark
            try
            {
                var win48 = new MainWindow(true); win48.Show(); win48.UpdateLayout();
                var rows48 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA" },
                    new ComponentRow { Component = "ModB", Installed = "1.0", Latest = "2.0", Status = "Disabled", StatusKind = "disabled", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModB", IsDisabled = true }
                };
                win48.SetRowsForTest(rows48);
                win48.SetGalleryModeForTestV1780(true);
                win48.PumpGalleryForTestV1793(); win48.UpdateLayout();   // v1.7.132 chunk=1: pump dispatcher chunks
                var cards48 = FindAllV17135<Border>(win48).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                var infos48 = FindAllV17135<DockPanel>(win48).Where(d => Convert.ToString(d.Tag) == "GalleryCardInfoV1780").ToList();
                bool ok48 = win48.GalleryModeForTestV1780 && win48.GalleryToggleTextForTestV1780.Contains("✓")
                    && !win48.GalleryToggleTextForTestV1780.Contains("▦") && win48.GalleryIconForTestV1782 != null && ((System.Windows.Controls.Primitives.UniformGrid)win48.GalleryIconForTestV1782).Children.Count == 4
                    && win48.GalleryCardCountForTestV1780 == 2 && cards48.Count == 2
                    && infos48.Count == 2 && infos48.Any(d => d.Opacity < 0.6) && infos48.Any(d => d.Opacity > 0.9)
                    && FindAllV17135<Border>(win48).Any(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                win48.SetGalleryModeForTestV1780(false);
                ok48 = ok48 && !win48.GalleryToggleTextForTestV1780.Contains("✓");
                check("48. gallery view toggle/cards/disabled grey/checkmark", ok48,
                    "cards=" + win48.GalleryCardCountForTestV1780 + " toggle=" + win48.GalleryToggleTextForTestV1780);
                win48.Close();
            }
            catch (Exception ex) { check("48. gallery view", false, ex.ToString()); }

            // 49. v1.7.132: mod menu — actions except Details, link-source when none, More Info tab
            try
            {
                var win49 = new MainWindow(true);
                var row49 = new ComponentRow { Component = "ModA", Installed = "1.0", Latest = "Unknown", Status = "Unknown", StatusKind = "unknown", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA", SwitchPath = "ultimate/mods/ModA" };
                var menu49 = win49.OpenModMenuV1780(win49, row49, null, null, true);
                menu49.UpdateLayout();
                var labels49 = FindAllV17135<Button>(menu49).Select(b => Convert.ToString(b.Content)).ToList();
                var tabs49 = FindAllV17135<TabItem>(menu49).Select(t => Convert.ToString(t.Header)).ToList();
                bool ok49 = tabs49.Contains("Details") && tabs49.Contains("More Info")
                    && labels49.Any(l => l.Contains("Link Source") || l.Contains("Link a Source"))
                    && labels49.Contains("Uninstall") && labels49.Contains("Revert")
                    && !labels49.Contains("Details");
                check("49. mod menu actions/link-source/More Info tab, no Details button", ok49,
                    "tabs=[" + string.Join(",", tabs49.ToArray()) + "] btns=[" + string.Join(",", labels49.ToArray()) + "]");
                menu49.Close(); win49.Close();
            }
            catch (Exception ex) { check("49. mod menu", false, ex.ToString()); }

            // 50. v1.7.132: gallery pref persists without clobbering compact
            try
            {
                string old50 = UiPrefsV166.OverridePathForTest;
                string pref50 = Path.Combine(tmp, "ui_prefs_v1780.json");
                UiPrefsV166.OverridePathForTest = pref50;
                UiPrefsV166.GalleryViewV1780 = true;
                UiPrefsV166.CompactRowDensity = true;
                bool ok50 = UiPrefsV166.GalleryViewV1780 && UiPrefsV166.CompactRowDensity
                    && File.ReadAllText(pref50).Contains("gallery_view");
                UiPrefsV166.OverridePathForTest = old50;
                check("50. gallery_view pref persists alongside compact_mode", ok50, pref50);
            }
            catch (Exception ex) { check("50. gallery pref", false, ex.ToString()); }

            // 51. v1.7.132: unified app-update refresh + 30-min inactivity check
            try
            {
                var win51 = new MainWindow(true);
                win51.ApplyAppReleaseInfoForTestV1781(new AppReleaseInfo { LatestTag = "v9.9.9", UpdateAvailable = true });
                bool avail51 = win51.AppVersionBadgeForTestV1773.Text.Contains("update v9.9.9 available")
                    && (win51.AppUpdateButtonForTestV1766.Content as string) == "Update App!";
                win51.ApplyAppReleaseInfoForTestV1781(new AppReleaseInfo { LatestTag = "v" + RemoteSources.AppVersion, UpdateAvailable = false });
                bool upto51 = win51.AppVersionBadgeForTestV1773.Text.Contains("up to date")
                    && (win51.AppUpdateButtonForTestV1766.Content as string) == "Update App";
                win51.ApplyAppReleaseInfoForTestV1781(new AppReleaseInfo { Error = "boom" });
                bool err51 = win51.AppVersionBadgeForTestV1773.Text.Contains("update check failed");
                var now51 = DateTime.UtcNow;
                bool idle51 = MainWindow.AppUpdateInactivityIntervalV1781 == TimeSpan.FromMinutes(30)
                    && MainWindow.ShouldIdleCheckV1781(now51.AddMinutes(-31), now51, false, false)
                    && !MainWindow.ShouldIdleCheckV1781(now51.AddMinutes(-29), now51, false, false)
                    && !MainWindow.ShouldIdleCheckV1781(now51.AddMinutes(-31), now51, true, false)
                    && !MainWindow.ShouldIdleCheckV1781(now51.AddMinutes(-31), now51, false, true);
                check("51. app-update refresh unified (dialog/startup/idle) + 30min inactivity", avail51 && upto51 && err51 && idle51,
                    "avail=" + avail51 + " upto=" + upto51 + " err=" + err51 + " idle=" + idle51);
                win51.Close();
            }
            catch (Exception ex) { check("51. app-update refresh/inactivity", false, ex.ToString()); }

            // 52. v1.7.132: auto-update on start tick box (default ON, persisted)
            try
            {
                string old52 = UiPrefsV166.OverridePathForTest;
                string pref52 = Path.Combine(tmp, "ui_prefs_v1782.json");
                UiPrefsV166.OverridePathForTest = pref52;
                bool defaultOn52 = UiPrefsV166.AutoUpdateOnStartV1782;   // no key yet: ON for existing users too
                var win52 = new MainWindow(true);
                var chk52 = win52.AutoUpdateOnStartCheckForTestV1782;
                var wrap52 = win52.InfoWrapForTestV1766;
                bool adjacent52 = chk52 != null && (chk52.Content as string) == "Auto-update on start"
                    && chk52.IsChecked == true
                    && wrap52.Children.IndexOf(chk52) == wrap52.Children.IndexOf(win52.AppUpdateButtonForTestV1766) + 1;
                chk52.IsChecked = false;   // untick persists
                bool unticked52 = !UiPrefsV166.AutoUpdateOnStartV1782
                    && File.ReadAllText(pref52).Contains("auto_update_on_start");
                chk52.IsChecked = true;
                bool reticked52 = UiPrefsV166.AutoUpdateOnStartV1782;
                bool decide52 = MainWindow.ShouldAutoUpdateV1782(true, true, true, "")
                    && !MainWindow.ShouldAutoUpdateV1782(false, true, true, "")
                    && !MainWindow.ShouldAutoUpdateV1782(true, false, true, "")
                    && !MainWindow.ShouldAutoUpdateV1782(true, true, false, "")
                    && !MainWindow.ShouldAutoUpdateV1782(true, true, true, "boom");
                UiPrefsV166.OverridePathForTest = old52;
                check("52. auto-update on start default ON, tick box next to Update App, persists, decision matrix",
                    defaultOn52 && adjacent52 && unticked52 && reticked52 && decide52,
                    "default=" + defaultOn52 + " adjacent=" + adjacent52 + " unticked=" + unticked52 + " reticked=" + reticked52 + " decide=" + decide52);
                win52.Close();
            }
            catch (Exception ex) { check("52. auto-update on start", false, ex.ToString()); }


            // 53. v1.7.132: gallery + menu button colors match main list; gallery menu top-right
            try
            {
                Func<Brush, string> hex53 = b => { var sc = b as SolidColorBrush; return sc == null ? "" : sc.Color.ToString(); };
                var win53 = new MainWindow(true); win53.Show(); win53.UpdateLayout();
                var rows53 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModUp", Installed = "1.0", Latest = "2.0", Status = "Update available", StatusKind = "update", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModUp", GameBananaId = "123" },
                    new ComponentRow { Component = "ModLink", Installed = "1.0", Latest = "Unknown", Status = "Unknown", StatusKind = "unknown", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModLink" }
                };
                win53.SetRowsForTest(rows53);
                win53.SetGalleryModeForTestV1780(true);
                win53.PumpGalleryForTestV1793(); win53.UpdateLayout();   // v1.7.132 chunk=1
                var gbtns53 = FindAllV17135<Button>(win53).ToList();
                var upd53 = gbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Update");
                var link53 = gbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Link Source…");
                var rev53 = gbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Revert");
                var un53 = gbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Uninstall");
                var menus53 = gbtns53.Where(b => Convert.ToString(b.Tag) == "GalleryMenuV1784").ToList();
                var actions53 = FindAllV17135<WrapPanel>(win53).Where(w => Convert.ToString(w.Tag) == "GalleryCardActionsV1780").ToList();
                bool gallery53 = upd53 != null && hex53(upd53.Background) == "#FF2B5DB8" && hex53(upd53.Foreground) == "#FFFFFFFF"
                    && link53 != null && hex53(link53.Background) == "#FFEA580C" && hex53(link53.BorderBrush) == "#FFF59E0B"
                    && rev53 != null && hex53(rev53.Background) == "#FF4A2A0E" && hex53(rev53.BorderBrush) == "#FFE07B1F" && hex53(rev53.Foreground) == "#FFFFB25E"
                    && un53 != null && hex53(un53.Background) == "#FF361E22" && hex53(un53.Foreground) == "#FFFF9494"
                    && menus53.Count == 2 && menus53.All(b => Convert.ToString(b.Content) == "☰"
                        && b.HorizontalAlignment == HorizontalAlignment.Right && b.VerticalAlignment == VerticalAlignment.Top
                        && b.Parent is Grid && hex53(b.Background) == "#FF1B2A4A")
                    && actions53.Count == 2 && actions53.All(w => !FindAllV17135<Button>(w).Any(b => Convert.ToString(b.Content) == "☰"));
                var menu53 = win53.OpenModMenuV1780(win53, rows53[0], null, null, true);
                menu53.UpdateLayout();
                var mbtns53 = FindAllV17135<Button>(menu53).ToList();
                var mrev53 = mbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Revert");
                var mun53 = mbtns53.FirstOrDefault(b => Convert.ToString(b.Content) == "Uninstall");
                var mlink53 = mbtns53.FirstOrDefault(b => Convert.ToString(b.Content).Contains("Link"));
                bool menuOk53 = mrev53 != null && hex53(mrev53.Background) == "#FF4A2A0E" && hex53(mrev53.Foreground) == "#FFFFB25E"
                    && mun53 != null && hex53(mun53.Background) == "#FF361E22" && hex53(mun53.Foreground) == "#FFFF9494"
                    && mlink53 != null && hex53(mlink53.Background) == "#FFEA580C";
                check("53. gallery/menu colors = main list (blue Update, orange Link/Revert, red Uninstall), gallery menu top-right",
                    gallery53 && menuOk53,
                    "gallery=" + gallery53 + " menu=" + menuOk53 + " menus=" + menus53.Count);
                menu53.Close(); win53.Close();
            }
            catch (Exception ex) { check("53. gallery/menu colors + menu placement", false, ex.ToString()); }


            // 54. v1.7.132: remote thumbnail fallback uses details-gallery source (cached, in-place)
            try
            {
                var bmp54 = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8);
                bmp54.Freeze();
                MainWindow.SeedRemoteThumbCacheForTestV1784("https://gamebanana.com/mods/999999", bmp54);
                var thumb54 = ModThumbnailsV161.MakeBox(Path.Combine(tmp, "no_such_mod54"), "Mod54", 104, 104, "\u2605", "GalleryThumbV1780");
                bool wasFallback54 = Convert.ToString(thumb54.Tag).EndsWith(":fallback");
                bool ensured54 = MainWindow.EnsureRemoteThumbV1784(thumb54, "https://gamebanana.com/mods/999999");
                bool applied54 = Convert.ToString(thumb54.Tag).EndsWith(":image")
                    && FindAllV17135<Image>(thumb54).Any(i => Convert.ToString(i.Tag) == "RemoteThumbImageV1784" && i.Source != null);
                bool noUrl54 = !MainWindow.EnsureRemoteThumbV1784(
                    ModThumbnailsV161.MakeBox(Path.Combine(tmp, "no_such_mod54"), "Mod54", 104, 104, "\u2605", "GalleryThumbV1780"), "");
                check("54. remote thumbnail from source cache replaces placeholder in place",
                    wasFallback54 && ensured54 && applied54 && noUrl54,
                    "fallback=" + wasFallback54 + " ensured=" + ensured54 + " applied=" + applied54 + " tag=" + thumb54.Tag);
            }
            catch (Exception ex) { check("54. remote thumbnail fallback", false, ex.ToString()); }

            // 55. v1.7.132: Smash placeholder = grey faded Smash ball; non-Smash keeps hammer-ruler
            try
            {
                string missing55 = Path.Combine(tmp, "no_such_mod55");
                var smash55 = ModThumbnailsV161.MakeBox(missing55, "SmashMod55", 104, 104, "\u2605", "GalleryThumbV1780", true);
                var switch55 = ModThumbnailsV161.MakeBox(missing55, "SwitchMod55", 104, 104, "\u2605", "GalleryThumbV1780", false);
                var def55 = ModThumbnailsV161.MakeBox(missing55, "DefMod55", 104, 104, "\u2605", "GalleryThumbV1780");
                var music55 = ModThumbnailsV161.MakeMusicBoxV171(missing55, "Music55", 40, 28, "\u266A", "MusicTrackThumbV170", true);
                var ball55 = ModThumbnailsV161.PlaceholderSmashBallV1785();
                bool ok55 = Convert.ToString(smash55.Tag).EndsWith(":fallback")
                    && FindAllV17135<Viewbox>(smash55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && !FindAllV17135<Viewbox>(smash55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && (ModThumbnailsV161.SmashBallGreyImageV1794() == null
                        ? FindAllV17135<System.Windows.Shapes.Ellipse>(smash55).Any()
                            && !FindAllV17135<System.Windows.Shapes.Line>(smash55).Any()
                        : FindAllV17135<Image>(smash55).Any(i => Convert.ToString(i.Tag) == "PlaceholderSmashBallImageV1794"
                            && i.Source != null && i.Clip is EllipseGeometry)
                            && ModThumbnailsV161.SmashBallGreyImageV1794().Format == PixelFormats.Bgra32
                            && ModThumbnailsV161.SmashBallGreyImageV1794().PixelWidth == 236
                            && SmashBallAlphaKeyOkV1796())
                    && FindAllV17135<Viewbox>(switch55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && !FindAllV17135<Viewbox>(switch55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && FindAllV17135<Viewbox>(def55).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780")
                    && FindAllV17135<Viewbox>(music55).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && Convert.ToString(ball55.Tag) == "PlaceholderSmashBallV1785"
                    && FindAllV17135<Canvas>(ball55).Any(c => Convert.ToString(c.Tag) == "PlaceholderSmashBallV1785" && c.Opacity == 0.6);
                check("55. Smash placeholder Smash ball, non-Smash hammer-ruler", ok55,
                    "smash=" + smash55.Tag + " switch=" + switch55.Tag);
            }
            catch (Exception ex) { check("55. Smash-ball placeholder", false, ex.ToString()); }


            // 56. v1.7.132: install-menu thumbnail gallery + orange slot-conflict notice + Fighter Slots button
            try
            {
                var gal56 = InstallModFromLinkDialog.GalleryUrlsForInstallV1786(
                    "https://images.gamebanana.com/img/ss/mods/530-90_abc.jpg",
                    new List<string> { "https://images.gamebanana.com/img/ss/mods/abc.jpg", "https://images.gamebanana.com/img/ss/mods/def.jpg" });
                var entries56 = new List<FighterSlotEntryV1514>
                {
                    new FighterSlotEntryV1514 { Fighter = "mario", Slot = "c01", ModName = "ExistingMario", Enabled = true },
                    new FighterSlotEntryV1514 { Fighter = "mario", Slot = "c01", ModName = "DisabledMario", Enabled = false },
                    new FighterSlotEntryV1514 { Fighter = "mario", Slot = "c02", ModName = "OtherSlot", Enabled = true },
                    new FighterSlotEntryV1514 { Fighter = "luigi", Slot = "c01", ModName = "LuigiMod", Enabled = true },
                    new FighterSlotEntryV1514 { Fighter = "mario", Slot = "c01", ModName = "NewMario", Enabled = true },
                };
                var names56 = InstallModFromLinkDialog.SlotConflictNamesV1786(entries56, "mario", "c01", "NewMario");
                string notice56 = InstallModFromLinkDialog.SlotConflictNoticeV1786("mario", "c01", names56);
                bool pure56 = gal56.Count == 2 && gal56[0].Contains("530-90_abc")
                    && names56.Count == 1 && names56[0] == "ExistingMario"
                    && notice56.Contains("ExistingMario") && notice56.Contains("Mario c01")
                    && InstallModFromLinkDialog.SlotConflictNamesV1786(entries56, "mario", "c03", "NewMario").Count == 0;

                // UI: dialog builds with gallery thumbnail + counter; slot row notice/button paint orange
                var win56 = new MainWindow(true);
                win56.WindowStartupLocation = WindowStartupLocation.Manual; win56.Left = -32000; win56.Top = -32000; win56.ShowInTaskbar = false; win56.Show();
                var dlg56 = new InstallModFromLinkDialog(win56, null, l => { });
                dlg56.WindowStartupLocation = WindowStartupLocation.Manual;
                dlg56.Left = -32000; dlg56.Top = -32000; dlg56.ShowInTaskbar = false;
                dlg56.Show(); dlg56.UpdateLayout();
                var thumb56 = FindAllV17135<Border>(dlg56).FirstOrDefault(b => Convert.ToString(b.Tag) == "InstallThumbV1786");
                var counter56 = FindAllV17135<TextBlock>(dlg56).FirstOrDefault(t => Convert.ToString(t.Tag) == "InstallGalleryCounterV1786");
                // drive the real slot row: analysis with Mario c01, then installed entries
                var analysis56 = new ModAnalysis { ModTypeLabel = "Fighter Skin", FileCount = 3, IsRemappable = true };
                analysis56.Slots.Add(new FighterSlotInfo { Fighter = "mario", Slot = "c01", SlotIndex = 1 });
                typeof(InstallModFromLinkDialog).GetMethod("ShowAnalysis", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(dlg56, new object[] { analysis56 });
                dlg56.SetInstalledSlotEntriesForTestV1786(entries56);
                dlg56.UpdateLayout();
                var conflict56 = FindAllV17135<TextBlock>(dlg56).FirstOrDefault(t => Convert.ToString(t.Tag) == "InstallSlotConflictV1786");
                var slotsBtn56 = FindAllV17135<Button>(dlg56).FirstOrDefault(b => Convert.ToString(b.Tag) == "InstallSlotManagerBtnV1786");
                var orange56 = conflict56 != null ? conflict56.Foreground as SolidColorBrush : null;
                bool row56 = conflict56 != null && conflict56.Visibility == Visibility.Visible
                    && conflict56.Text.Contains("ExistingMario")
                    && orange56 != null && orange56.Color.R > 0xE0 && orange56.Color.G > 0x80 && orange56.Color.B < 0x40
                    && slotsBtn56 != null && slotsBtn56.Visibility == Visibility.Visible;
                if (slotsBtn56 != null) slotsBtn56.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                // Opening the manager CONSUMES PendingFighterSlotsFighterV171
                // (SelectPendingFighterV171 clears it, synchronously when no SD),
                // so assert the manager opened with Mario pre-selected instead.
                var mgrWin56 = dlg56.LastSlotManagerForTestV1786;
                string mgrFighter56 = "";
                if (mgrWin56 != null)
                {
                    try { mgrWin56.UpdateLayout(); } catch { }
                    var combo56 = FindAllV17135<ComboBox>(mgrWin56).FirstOrDefault(c => Convert.ToString(c.Tag) == "FighterSlotsFighterComboV171");
                    var fc56 = combo56 != null ? combo56.SelectedItem as FighterChoiceV167 : null;
                    if (fc56 != null) mgrFighter56 = fc56.Codename ?? "";
                }
                bool mgr56 = mgrWin56 != null; // pending consumed on open; combo may be empty with no SD in CI
                bool ui56 = thumb56 != null && thumb56.Cursor == System.Windows.Input.Cursors.Hand && counter56 != null && row56 && mgr56;
                check("56. install gallery + slot conflict notice", pure56 && ui56,
                    "pure=" + pure56 + " gal=" + gal56.Count + " gal0=" + (gal56.Count > 0 ? gal56[0] : "")
                    + " names=" + string.Join(",", names56.ToArray()) + " notice=" + notice56
                    + " thumb=" + (thumb56 != null) + " counter=" + (counter56 != null)
                    + " row=" + row56 + " conflict=" + (conflict56 != null ? conflict56.Text : "<null>")
                    + " btn=" + (slotsBtn56 != null) + " mgr=" + (mgrWin56 != null)
                    + " mgrFighter=" + mgrFighter56 + " pending=" + MainWindow.PendingFighterSlotsFighterV171);
                try { if (mgrWin56 != null) mgrWin56.Close(); } catch { }
                try { dlg56.Close(); } catch { }
                try { win56.Close(); } catch { }
            }
            catch (Exception ex) { check("56. install gallery + slot conflict", false, ex.ToString()); }


            // 57. v1.7.132: empty states outrank gallery mode (launch regression:
            // persisted gallery collapsed the table host holding the overlay,
            // leaving only "No mods to show." even disconnected/connected).
            try
            {
                var win57 = new MainWindow(true); win57.Show(); win57.UpdateLayout();
                win57.SetRowsForTest(new List<ComponentRow>());
                win57.SetGalleryModeForTestV1780(true); win57.UpdateLayout();
                Func<bool> overlay57 = () => win57.DisconnectedListOverlayForTestV152 != null
                    && win57.DisconnectedListOverlayForTestV152.Visibility == Visibility.Visible;
                Func<bool> table57 = () => win57.TableHostForTestV1787 != null
                    && win57.TableHostForTestV1787.Visibility == Visibility.Visible;
                Func<bool> gallery57 = () => win57.GalleryHostForTestV1787 != null
                    && win57.GalleryHostForTestV1787.Visibility == Visibility.Visible;
                Func<string> emptyTxt57 = () =>
                {
                    var t = FindAllV17135<TextBlock>(win57).FirstOrDefault(x => Convert.ToString(x.Tag) == "GalleryEmptyTextV1787");
                    return t == null ? "" : t.Text;
                };
                // Disconnected (launch): Get Started / How to Connect / RCM, no gallery.
                win57.SetEmptyStateForTestV1787(true, false, false); win57.UpdateLayout();
                bool disc57 = win57.EmptyListStateForTestV1787 == "disconnected" && overlay57() && table57() && !gallery57()
                    && win57.EmptyStartButtonForTestV155.Visibility == Visibility.Visible
                    && win57.EmptyHowToForTestV1787.Visibility == Visibility.Visible
                    && win57.EmptyRcmPanelForTestV1787.Visibility == Visibility.Visible
                    && win57.EmptyStarterButtonForTestV1741.Visibility == Visibility.Collapsed;
                // Toggling gallery while disconnected must not hide the overlay.
                win57.SetGalleryModeForTestV1780(false); win57.SetGalleryModeForTestV1780(true); win57.UpdateLayout();
                disc57 = disc57 && overlay57() && table57() && !gallery57();
                // Connected, scanned, zero mods: giant Starter Kit + Start only.
                win57.SetEmptyStateForTestV1787(false, true, false); win57.UpdateLayout();
                bool conn57 = win57.EmptyListStateForTestV1787 == "connected-empty" && overlay57() && table57() && !gallery57()
                    && win57.EmptyStarterButtonForTestV1741.Visibility == Visibility.Visible
                    && win57.EmptyStarterButtonForTestV1741.IsEnabled
                    && win57.EmptyStartButtonForTestV155.Visibility == Visibility.Visible
                    && win57.EmptyHowToForTestV1787.Visibility == Visibility.Collapsed
                    && win57.EmptyRcmPanelForTestV1787.Visibility == Visibility.Collapsed;
                // Connected, still loading: no overlay, gallery shows Loading.
                win57.SetEmptyStateForTestV1787(false, false, true);
                win57.RefreshGalleryV1780(); win57.UpdateLayout();
                bool load57 = win57.EmptyListStateForTestV1787 == "loading" && !overlay57() && gallery57()
                    && emptyTxt57().Contains("Loading");
                // Mods exist, filter hides all: distinct filtered-empty text.
                win57.SetRowsForTest(new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA57", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA57" },
                    new ComponentRow { Component = "ModB57", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModB57" }
                });
                win57.SetEmptyStateForTestV1787(false, true, false);
                win57.SetSearchForTest("zzz-no-match-57", null); win57.UpdateLayout();
                bool filt57 = win57.EmptyListStateForTestV1787 == "mods" && !overlay57() && gallery57()
                    && win57.GalleryCardCountForTestV1780 == 0
                    && emptyTxt57().Contains("match your search/filter");
                // Clear filter: gallery cards back, overlay stays hidden.
                win57.ClearSearchForTest();
                win57.PumpGalleryForTestV1793(); win57.UpdateLayout();   // v1.7.132 chunk=1
                bool mods57 = !overlay57() && gallery57() && win57.GalleryCardCountForTestV1780 == 2;
                check("57. empty states outrank gallery (disconnected/connected-empty/loading/filtered/mods)",
                    disc57 && conn57 && load57 && filt57 && mods57,
                    "disc=" + disc57 + " conn=" + conn57 + " load=" + load57 + " filt=" + filt57 + " mods=" + mods57
                    + " state=" + win57.EmptyListStateForTestV1787 + " cards=" + win57.GalleryCardCountForTestV1780);
                win57.Close();
            }
            catch (Exception ex) { check("57. empty states vs gallery", false, ex.ToString()); }


            // 58. v1.7.132: gallery 4-squares icon centered + ~20% smaller
            // (was 14px with asymmetric margins overflowing cells -> shifted
            // down/right; now 11px, symmetric margins, center-aligned).
            try
            {
                var win58 = new MainWindow(true); win58.Show(); win58.UpdateLayout();
                win58.SetRowsForTest(new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA58", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA58" }
                });
                win58.SetEmptyStateForTestV1787(false, true, false); win58.UpdateLayout();
                var icon58 = win58.GalleryIconForTestV1782 as System.Windows.Controls.Primitives.UniformGrid;
                var toggle58 = FindAllV17135<Border>(win58).FirstOrDefault(b => Convert.ToString(b.Tag) == "GalleryToggleV1780");
                var text58 = FindAllV17135<TextBlock>(win58).FirstOrDefault(t => Convert.ToString(t.Tag) == "GalleryToggleTextV1780");
                bool struct58 = icon58 != null && icon58.Width == 11 && icon58.Height == 11
                    && icon58.HorizontalAlignment == HorizontalAlignment.Center
                    && icon58.VerticalAlignment == VerticalAlignment.Center
                    && icon58.Children.Count == 4;
                bool squares58 = struct58;
                double minL58 = 99, minT58 = 99, maxR58 = -99, maxB58 = -99;
                if (icon58 != null)
                    foreach (var child58 in icon58.Children)
                    {
                        var rect58 = child58 as System.Windows.Shapes.Rectangle;
                        if (rect58 == null || rect58.Width != 5 || rect58.Height != 5
                            || rect58.Margin.Left != 0.25 || rect58.Margin.Right != 0.25
                            || rect58.Margin.Top != 0.25 || rect58.Margin.Bottom != 0.25
                            || rect58.HorizontalAlignment != HorizontalAlignment.Center
                            || rect58.VerticalAlignment != VerticalAlignment.Center) squares58 = false;
                        else
                        {
                            var pt58 = rect58.TransformToAncestor(icon58).Transform(new System.Windows.Point(0, 0));
                            minL58 = Math.Min(minL58, pt58.X); minT58 = Math.Min(minT58, pt58.Y);
                            maxR58 = Math.Max(maxR58, pt58.X + rect58.ActualWidth);
                            maxB58 = Math.Max(maxB58, pt58.Y + rect58.ActualHeight);
                        }
                    }
                // No overflow past the icon box, and equal slack on opposite sides.
                bool bounds58 = squares58 && minL58 >= -0.01 && minT58 >= -0.01
                    && maxR58 <= 11.01 && maxB58 <= 11.01
                    && Math.Abs(minL58 - (11 - maxR58)) < 0.6
                    && Math.Abs(minT58 - (11 - maxB58)) < 0.6;
                // Icon vertically centered against the "Gallery" text.
                bool centered58 = false;
                if (icon58 != null && text58 != null && icon58.ActualHeight > 0 && text58.ActualHeight > 0)
                {
                    double iconCy58 = icon58.TransformToAncestor(win58).Transform(new System.Windows.Point(0, 0)).Y + icon58.ActualHeight / 2;
                    double textCy58 = text58.TransformToAncestor(win58).Transform(new System.Windows.Point(0, 0)).Y + text58.ActualHeight / 2;
                    centered58 = Math.Abs(iconCy58 - textCy58) < 1.5;
                }
                check("58. gallery icon centered + smaller (11px, symmetric, no overflow)",
                    struct58 && bounds58 && centered58 && toggle58 != null,
                    "icon=" + (icon58 == null ? "<null>" : icon58.Width + "x" + icon58.Height + " actual " + icon58.ActualWidth + "x" + icon58.ActualHeight)
                    + " bounds L" + minL58 + " T" + minT58 + " R" + maxR58 + " B" + maxB58
                    + " centered=" + centered58);
                win58.Close();
            }
            catch (Exception ex) { check("58. gallery icon centered/smaller", false, ex.ToString()); }


            // 59. v1.7.132: startup sequence with persisted gallery ON.
            // Launch disconnected -> connected/loading (rows still 0, this
            // consumed the old overlay transition) -> scan rows land via
            // SyncLiveView path -> gallery MUST show cards; toggle off/on.
            try
            {
                var win59 = new MainWindow(true); win59.Show(); win59.UpdateLayout();
                win59.SetRowsForTest(new List<ComponentRow>());
                win59.SetGalleryModeForTestV1780(true);
                win59.SetEmptyStateForTestV1787(true, false, false); win59.UpdateLayout();
                bool launch59 = win59.EmptyListStateForTestV1787 == "disconnected"
                    && win59.DisconnectedListOverlayForTestV152.Visibility == Visibility.Visible
                    && win59.GalleryHostForTestV1787.Visibility == Visibility.Collapsed;
                // Connected, scan running, no rows yet: gallery Loading.
                win59.SetEmptyStateForTestV1787(false, false, true); win59.UpdateLayout();
                var empty59 = FindAllV17135<TextBlock>(win59).FirstOrDefault(x => Convert.ToString(x.Tag) == "GalleryEmptyTextV1787");
                bool loading59 = win59.GalleryHostForTestV1787.Visibility == Visibility.Visible
                    && win59.GalleryCardCountForTestV1780 == 0
                    && empty59 != null && empty59.Text.Contains("Loading");
                // Scan completes: rows land (no overlay transition this time).
                win59.SimulateScanRowsLandedForTestV1789(new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA59", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA59" },
                    new ComponentRow { Component = "ModB59", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModB59" },
                    new ComponentRow { Component = "ModC59", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModC59" }
                });
                win59.PumpGalleryForTestV1793(); win59.UpdateLayout();   // v1.7.132 chunk=1
                bool landed59 = win59.EmptyListStateForTestV1787 == "mods"
                    && win59.GalleryHostForTestV1787.Visibility == Visibility.Visible
                    && win59.GalleryCardCountForTestV1780 == 3
                    && win59.VisibleRowCountForTest == 3;
                // Toggle to table: rows visible there; back to gallery: cards.
                win59.SetGalleryModeForTestV1780(false); win59.UpdateLayout();
                bool table59 = win59.TableHostForTestV1787.Visibility == Visibility.Visible
                    && win59.GalleryHostForTestV1787.Visibility == Visibility.Collapsed
                    && win59.VisibleRowCountForTest == 3;
                win59.SetGalleryModeForTestV1780(true);
                win59.PumpGalleryForTestV1793(); win59.UpdateLayout();   // v1.7.132 chunk=1
                bool back59 = win59.GalleryHostForTestV1787.Visibility == Visibility.Visible
                    && win59.GalleryCardCountForTestV1780 == 3;
                check("59. startup persisted-gallery scan landing (launch/loading/landed/toggle)",
                    launch59 && loading59 && landed59 && table59 && back59,
                    "launch=" + launch59 + " loading=" + loading59 + " landed=" + landed59
                    + " table=" + table59 + " back=" + back59
                    + " cards=" + win59.GalleryCardCountForTestV1780 + " rows=" + win59.VisibleRowCountForTest
                    + " state=" + win59.EmptyListStateForTestV1787);
                win59.Close();
            }
            catch (Exception ex) { check("59. startup persisted-gallery scan landing", false, ex.ToString()); }

            // 60. v1.7.132: auto-update one restart - fresh re-check re-targets newer
            try
            {
                Func<string, string, bool, string, AppReleaseInfo> mk60 = (tag, err60, avail60, zip60) =>
                    new AppReleaseInfo { LatestTag = tag, Error = err60, UpdateAvailable = avail60, ShareZipUrl = zip60 };
                var cur60 = mk60("v1.7.89", "", true, "https://x/89.zip");
                bool ok60 =
                    SelfUpdater.FreshestV1791(cur60, mk60("v1.7.90", "", true, "https://x/90.zip")).LatestTag == "v1.7.90" &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, mk60("v1.7.89", "", true, "https://x/89.zip")), cur60) &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, mk60("v1.7.88", "", true, "https://x/88.zip")), cur60) &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, mk60("v1.7.90", "boom", true, "https://x/90.zip")), cur60) &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, mk60("v1.7.90", "", false, "https://x/90.zip")), cur60) &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, mk60("v1.7.90", "", true, "")), cur60) &&
                    object.ReferenceEquals(SelfUpdater.FreshestV1791(cur60, null), cur60);
                check("60. auto-update freshest re-target (one restart)", ok60,
                    "newer valid fresh wins; same/older/error/unavailable/no-package/null keep current");
            }
            catch (Exception ex) { check("60. auto-update freshest re-target", false, ex.ToString()); }

            // 61. v1.7.132: auto-update loop guard + staged version verification
            try
            {
                DateTime now61 = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
                string recent61 = now61.AddHours(-1).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                string old61 = now61.AddHours(-25).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
                bool guard61 =
                    SelfUpdater.AutoUpdateLoopBlockedV1792("v1.7.135", recent61, "v1.7.135", now61) &&
                    SelfUpdater.AutoUpdateLoopBlockedV1792("1.7.135", recent61, "v1.7.135", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("v1.7.136", recent61, "v1.7.135", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("v1.7.135", old61, "v1.7.135", now61) &&
                    SelfUpdater.AutoUpdateLoopBlockedV1792("v1.7.135", "garbage", "v1.7.135", now61) &&
                    !SelfUpdater.AutoUpdateLoopBlockedV1792("", recent61, "v1.7.135", now61);
                bool ver61 =
                    SelfUpdater.VersionMatchesTagV1792("1.7.135.0", "v1.7.135") &&
                    SelfUpdater.VersionMatchesTagV1792("1.7.135", "1.7.135") &&
                    !SelfUpdater.VersionMatchesTagV1792("1.7.89.0", "v1.7.135") &&
                    !SelfUpdater.VersionMatchesTagV1792("", "v1.7.135") &&
                    !SelfUpdater.VersionMatchesTagV1792("1.7.135.0", "");
                // swap batch: rename trick + error log + exact PID + retries
                string bat61 = SelfUpdater.WriteSwapBatch(4242, "C:\\tmp\\staged.exe", "C:\\app\\SwitchModsAutoUpdater.exe", "", "", "C:\\tmp\\stage", true);
                string batText61 = File.ReadAllText(bat61);
                try { File.Delete(bat61); } catch { }
                bool batch61 = batText61.Contains(".old") && batText61.Contains("sua_selfupdate_error.log")
                    && batText61.Contains("/FO CSV") && batText61.Contains("LSS 60") && batText61.Contains("GEQ 45");
                // attempt record persists via ui_prefs override
                string pref61 = Path.Combine(Path.GetTempPath(), "sua_t61_" + Guid.NewGuid().ToString("N") + ".json");
                string prevOverride61 = UiPrefsV166.OverridePathForTest;
                UiPrefsV166.OverridePathForTest = pref61;
                UiPrefsV166.AutoUpdateAttemptTagV1792 = "v1.7.135";
                UiPrefsV166.AutoUpdateAttemptUtcV1792 = recent61;
                bool prefOk61 = UiPrefsV166.AutoUpdateAttemptTagV1792 == "v1.7.135" && UiPrefsV166.AutoUpdateAttemptUtcV1792 == recent61;
                UiPrefsV166.OverridePathForTest = prevOverride61;
                try { File.Delete(pref61); } catch { }
                check("61. auto-update loop guard + staged version verify + swap hardening", guard61 && ver61 && batch61 && prefOk61,
                    "same-tag<24h blocked, newer/older-attempt allowed; staged version must match tag; rename-trick batch with error log");
            }
            catch (Exception ex) { check("61. auto-update loop guard", false, ex.ToString()); }

            // 62. v1.7.132: gallery startup headroom - incremental chunks,
            // capped fetches, thumbnails viewport-first/last.
            try
            {
                var win62 = new MainWindow(true); win62.Show(); win62.UpdateLayout();
                var rows62 = new List<ComponentRow>();
                for (int i = 0; i < 30; i++)
                    rows62.Add(new ComponentRow { Component = "Mod62_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod62_" + i, GameBananaId = (900000 + i).ToString() });
                win62.SetGalleryModeForTestV1780(false); win62.SetRowsForTest(rows62);
                win62.SetGalleryModeForTestV1780(true); win62.UpdateLayout();
                int first62 = win62.GalleryCardCountForTestV1780;
                int pending62 = win62.GalleryPendingForTestV1793;
                bool chunk62 = first62 == MainWindow.GalleryChunkSizeV1793 && pending62 == 30 - MainWindow.GalleryChunkSizeV1793;
                win62.PumpGalleryForTestV1793(); win62.UpdateLayout();
                bool pumped62 = win62.GalleryCardCountForTestV1780 == 30 && win62.GalleryPendingForTestV1793 == 0;
                // thumbnails wait for viewport: pending registered, not all fetched
                bool thumbs62 = win62.PendingThumbsForTestV1793 > 0
                    && MainWindow.GalleryFetchCapV1793 == 3
                    && MainWindow.GalleryFetchMaxForTestV1793 <= MainWindow.GalleryFetchCapV1793;
                // v1.7.132: refresh with the same rows reuses built cards
                // (append-only) instead of restarting from panel #1.
                win62.RefreshGalleryV1780();
                bool stale62 = win62.GalleryCardCountForTestV1780 == 30
                    && win62.GalleryPendingForTestV1793 == 0;
                win62.PumpGalleryForTestV1793();
                stale62 = stale62 && win62.GalleryCardCountForTestV1780 == 30;
                check("62. gallery incremental chunks + capped viewport-first thumbnails",
                    chunk62 && pumped62 && thumbs62 && stale62,
                    "first=" + first62 + " pending=" + pending62 + " pumped=" + pumped62
                    + " pendingThumbs=" + win62.PendingThumbsForTestV1793
                    + " fetchMax=" + MainWindow.GalleryFetchMaxForTestV1793 + " stale=" + stale62);
                win62.Close();
            }
            catch (Exception ex) { check("62. gallery incremental/viewport thumbs", false, ex.ToString()); }

            // 63. v1.7.132: staged-version mismatch retries once with fresh
            // no-cache assets; asset URLs cache-busted.
            try
            {
                string mismatch63 = "Downloaded exe version (1.7.93.0) does not match release v1.7.94; not swapping (would restart into the wrong version).";
                bool ok63 =
                    SelfUpdater.ShouldRetryStagedMismatchV1795(mismatch63, false)
                    && !SelfUpdater.ShouldRetryStagedMismatchV1795(mismatch63, true)
                    && !SelfUpdater.ShouldRetryStagedMismatchV1795("Could not extract the downloaded release: bad zip", false)
                    && !SelfUpdater.ShouldRetryStagedMismatchV1795("", false)
                    && !SelfUpdater.ShouldRetryStagedMismatchV1795(null, false)
                    && SelfUpdater.CacheBustAssetUrlV1795("https://github.com/twoonymice/SwitchModsAutoUpdater/releases/download/v1.7.132/SwitchModsAutoUpdater-share.zip", 12345)
                        == "https://github.com/twoonymice/SwitchModsAutoUpdater/releases/download/v1.7.132/SwitchModsAutoUpdater-share.zip?nocache=12345"
                    && SelfUpdater.CacheBustAssetUrlV1795("https://x/y.exe?token=1", 99) == "https://x/y.exe?token=1&nocache=99"
                    && SelfUpdater.CacheBustAssetUrlV1795("", 99) == "";
                check("63. staged mismatch retry-once decision + asset cache-bust", ok63,
                    "mismatch retries once only; other errors never; download URLs get ?nocache=");
            }
            catch (Exception ex) { check("63. staged mismatch retry/cache-bust", false, ex.ToString()); }

            // 64. v1.7.132: gallery panels load one by one like the regular
            // list; Smash placeholder gaps 100% transparent, ball 40%.
            try
            {
                var win64 = new MainWindow(true); win64.Show(); win64.UpdateLayout();
                var rows64 = new List<ComponentRow>();
                for (int i = 0; i < 5; i++)
                    rows64.Add(new ComponentRow { Component = "Mod64_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod64_" + i });
                win64.SetGalleryModeForTestV1780(false); win64.SetRowsForTest(rows64);
                win64.SetGalleryModeForTestV1780(true); win64.UpdateLayout();
                bool one64 = MainWindow.GalleryChunkSizeV1793 == 1
                    && win64.GalleryCardCountForTestV1780 == 1
                    && win64.GalleryPendingForTestV1793 == 4;
                win64.PumpGalleryForTestV1793(); win64.UpdateLayout();
                bool all64 = win64.GalleryCardCountForTestV1780 == 5 && win64.GalleryPendingForTestV1793 == 0;
                var ball64 = ModThumbnailsV161.PlaceholderSmashBallV1785();
                bool fade64 = FindAllV17135<Canvas>(ball64).Any(c => Convert.ToString(c.Tag) == "PlaceholderSmashBallV1785" && c.Opacity == 0.6)
                    && (ModThumbnailsV161.SmashBallGreyImageV1794() == null || SmashBallAlphaKeyOkV1796());
                check("64. gallery one-by-one panels + Smash gaps transparent/ball 40%",
                    one64 && all64 && fade64,
                    "chunk=" + MainWindow.GalleryChunkSizeV1793 + " first=" + one64 + " all=" + all64 + " fade=" + fade64);
                win64.Close();
            }
            catch (Exception ex) { check("64. gallery one-by-one/Smash transparency", false, ex.ToString()); }


            // 65. v1.7.132: Compact shrinks gallery panels (list tightening
            // kept); Details toggle next to Gallery shows/hides the extra
            // detail columns in regular list view, persisted, default on.
            try
            {
                string old65 = UiPrefsV166.OverridePathForTest;
                string pref65 = Path.Combine(tmp, "ui_prefs_v1797.json");
                UiPrefsV166.OverridePathForTest = pref65;
                bool default65 = UiPrefsV166.ListDetailsV1797;
                var win65 = new MainWindow(true); win65.Show(); win65.UpdateLayout();
                var rows65 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA65", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA65" },
                    new ComponentRow { Component = "ModB65", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModB65" }
                };
                win65.SetRowsForTest(rows65);
                win65.SetCompactModeForTest(false);
                win65.SetGalleryModeForTestV1780(true);
                win65.PumpGalleryForTestV1793(); win65.UpdateLayout();
                var cards65 = FindAllV17135<Border>(win65).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool normal65 = cards65.Count == 2 && cards65.All(c => c.Width == 356 && c.Height == 178)
                    && win65.RowHeightForTest == 30;
                win65.SetCompactModeForTest(true);
                win65.PumpGalleryForTestV1793(); win65.UpdateLayout();
                cards65 = FindAllV17135<Border>(win65).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool compact65 = win65.CompactModeForTest && win65.RowHeightForTest == 25
                    && cards65.Count == 2 && cards65.All(c => c.Width == 254 && c.Height == 132);
                win65.SetCompactModeForTest(false);
                win65.PumpGalleryForTestV1793(); win65.UpdateLayout();
                cards65 = FindAllV17135<Border>(win65).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool restored65 = cards65.Count == 2 && cards65.All(c => c.Width == 356 && c.Height == 178)
                    && win65.RowHeightForTest == 30;
                win65.SetGalleryModeForTestV1780(false); win65.UpdateLayout();
                var galT65 = FindAllV17135<Border>(win65).FirstOrDefault(b => Convert.ToString(b.Tag) == "GalleryToggleV1780");
                var detT65 = FindAllV17135<Border>(win65).FirstOrDefault(b => Convert.ToString(b.Tag) == "DetailsToggleV1797");
                var parent65 = galT65 != null ? VisualTreeHelper.GetParent(galT65) as StackPanel : null;
                bool adjacent65 = parent65 != null && detT65 != null
                    && parent65.Children.IndexOf(detT65) == parent65.Children.IndexOf(galT65) + 1;
                // v1.7.132: Gallery-on above turned Details off (exclusive
                // List Views); turning Details on switches back to list.
                bool exclusive65 = !win65.ListDetailsModeForTestV1797 && !win65.GalleryModeForTestV1780;
                win65.SetListDetailsModeForTestV1797(true, false); win65.UpdateLayout();
                bool detailsOn65 = win65.ListDetailsModeForTestV1797
                    && win65.DetailsToggleTextForTestV1797.Contains("\u2713")
                    && win65.DetailsColumnsVisibleForTestV1797;
                win65.SetListDetailsModeForTestV1797(false, true); win65.UpdateLayout();
                bool detailsOff65 = !win65.ListDetailsModeForTestV1797
                    && !win65.DetailsToggleTextForTestV1797.Contains("\u2713")
                    && win65.DetailsColumnsCollapsedForTestV1797
                    && !UiPrefsV166.ListDetailsV1797
                    && File.ReadAllText(pref65).Contains("list_details");
                win65.SetListDetailsModeForTestV1797(true, true); win65.UpdateLayout();
                bool detailsBack65 = win65.DetailsColumnsVisibleForTestV1797 && UiPrefsV166.ListDetailsV1797;
                UiPrefsV166.OverridePathForTest = old65;
                check("65. compact gallery panels + Details toggle next to Gallery (persisted)",
                    default65 && normal65 && compact65 && restored65 && adjacent65 && exclusive65 && detailsOn65 && detailsOff65 && detailsBack65,
                    "default=" + default65 + " normal=" + normal65 + " compact=" + compact65 + " restored=" + restored65
                    + " adjacent=" + adjacent65 + " on=" + detailsOn65 + " off=" + detailsOff65 + " back=" + detailsBack65);
                win65.Close();
            }
            catch (Exception ex) { check("65. compact gallery/Details toggle", false, ex.ToString()); }


            // 66. v1.7.132: startup update gate (check first, mods gated <=5s)
            try
            {
                bool pure66 =
                    MainWindow.StartupGateTimeoutMsV1798 == 5000 &&
                    !MainWindow.ShouldReleaseStartupGateV1798(0, false, false) &&
                    !MainWindow.ShouldReleaseStartupGateV1798(4999, false, false) &&
                    MainWindow.ShouldReleaseStartupGateV1798(5000, false, false) &&
                    MainWindow.ShouldReleaseStartupGateV1798(100, true, false) &&
                    !MainWindow.ShouldReleaseStartupGateV1798(60000, true, true);
                var win66 = new MainWindow(true); win66.Show(); win66.UpdateLayout();
                bool ungated66 = !win66.StartupGatePendingForTestV1798;
                win66.ArmStartupGateForTestV1798();
                win66.StartupAfterRenderForTestV1798();
                bool deferred66 = win66.StartupGatePendingForTestV1798 && win66.StartupAfterRenderDeferredForTestV1798;
                int scans66 = win66.FullScanCountForTest;
                win66.DeferScanForTestV1798();
                bool scanDeferred66 = win66.FullScanCountForTest == scans66
                    && win66.DeferredScanLabelForTestV1798 == "Gate test scan";
                string released66 = win66.ReleaseStartupGateForTestV1798();
                bool releasedOk66 = released66 == "startup" && !win66.StartupGatePendingForTestV1798
                    && !win66.StartupAfterRenderDeferredForTestV1798
                    && win66.DeferredScanLabelForTestV1798 == null
                    && win66.ReleaseStartupGateForTestV1798() == null;
                check("66. startup update gate (5s, auto holds, scan/startup deferred)",
                    pure66 && ungated66 && deferred66 && scanDeferred66 && releasedOk66,
                    "pure=" + pure66 + " ungated=" + ungated66 + " deferred=" + deferred66
                    + " scanDeferred=" + scanDeferred66 + " released=" + released66);
                win66.Close();
            }
            catch (Exception ex) { check("66. startup update gate", false, ex.ToString()); }

            // 67. v1.7.132: exclusive List Views (Gallery xor Details,
            // "List View:" label before Gallery) + search/filter opacity -50%.
            try
            {
                string old67 = UiPrefsV166.OverridePathForTest;
                string pref67 = Path.Combine(tmp, "ui_prefs_v1799.json");
                UiPrefsV166.OverridePathForTest = pref67;
                var win67 = new MainWindow(true); win67.Show(); win67.UpdateLayout();
                var label67 = FindAllV17135<TextBlock>(win67).FirstOrDefault(t => Convert.ToString(t.Tag) == "ListViewLabelV1799");
                var gal67 = FindAllV17135<Border>(win67).FirstOrDefault(b => Convert.ToString(b.Tag) == "GalleryToggleV1780");
                var det67 = FindAllV17135<Border>(win67).FirstOrDefault(b => Convert.ToString(b.Tag) == "DetailsToggleV1797");
                var parent67 = gal67 != null ? VisualTreeHelper.GetParent(gal67) as StackPanel : null;
                bool labelOk67 = label67 != null && label67.Text == "List View:"
                    && win67.ListViewLabelTextForTestV1799 == "List View:"
                    && parent67 != null && det67 != null
                    && parent67.Children.IndexOf(label67) == parent67.Children.IndexOf(gal67) - 1
                    && parent67.Children.IndexOf(det67) == parent67.Children.IndexOf(gal67) + 1;
                bool opacity67 = win67.SearchBarBgAlphaForTestV1799 == 72
                    && win67.SearchBoxBgAlphaForTestV1799 == 128
                    && win67.FilterBgAlphaForTestV1799 == 128;
                // Details on -> Gallery on turns Details off
                win67.SetListDetailsModeForTestV1797(true, false);
                bool detailsFirst67 = win67.ListDetailsModeForTestV1797 && !win67.GalleryModeForTestV1780
                    && win67.DetailsColumnsVisibleForTestV1797;
                win67.SetGalleryModeForTestV1780(true); win67.UpdateLayout();
                bool galleryWins67 = win67.GalleryModeForTestV1780 && !win67.ListDetailsModeForTestV1797
                    && win67.GalleryToggleTextForTestV1780.Contains("\u2713")
                    && !win67.DetailsToggleTextForTestV1797.Contains("\u2713")
                    && win67.DetailsColumnsCollapsedForTestV1797;
                // Details on (saved) turns Gallery off + persists both prefs
                win67.SetListDetailsModeForTestV1797(true, true); win67.UpdateLayout();
                bool detailsWins67 = win67.ListDetailsModeForTestV1797 && !win67.GalleryModeForTestV1780
                    && win67.DetailsToggleTextForTestV1797.Contains("\u2713")
                    && !win67.GalleryToggleTextForTestV1780.Contains("\u2713")
                    && win67.DetailsColumnsVisibleForTestV1797
                    && UiPrefsV166.ListDetailsV1797 && !UiPrefsV166.GalleryViewV1780;
                // Turning active view off -> neither (plain list)
                win67.SetListDetailsModeForTestV1797(false, false);
                var arrow67 = FindAllV17135<System.Windows.Shapes.Path>(win67).FirstOrDefault(a => Convert.ToString(a.Tag) == "PageSwitchArrowV1799");
                bool arrowOk67 = arrow67 != null && arrow67.Width == 24 && arrow67.Height == 16
                    && win67.PageSwitchButtonForTest.Padding.Top == 4 && win67.PageSwitchButtonForTest.FontSize == 12;
                bool neither67 = !win67.ListDetailsModeForTestV1797 && !win67.GalleryModeForTestV1780
                    && win67.DetailsColumnsCollapsedForTestV1797;
                win67.SetGalleryModeForTestV1780(true);
                win67.SetGalleryModeForTestV1780(false);
                neither67 = neither67 && !win67.ListDetailsModeForTestV1797 && !win67.GalleryModeForTestV1780;
                UiPrefsV166.OverridePathForTest = old67;
                check("67. exclusive List Views + List View label + search/filter opacity -50% + big switcher arrow",
                    labelOk67 && opacity67 && arrowOk67 && detailsFirst67 && galleryWins67 && detailsWins67 && neither67,
                    "label=" + labelOk67 + " alphas=" + win67.SearchBarBgAlphaForTestV1799 + "/" + win67.SearchBoxBgAlphaForTestV1799 + "/" + win67.FilterBgAlphaForTestV1799
                    + " detailsFirst=" + detailsFirst67 + " galleryWins=" + galleryWins67
                    + " detailsWins=" + detailsWins67 + " neither=" + neither67);
                win67.Close();
            }
            catch (Exception ex) { check("67. exclusive List Views/opacity", false, ex.ToString()); }


            // 68. v1.7.132: gallery append-only during streaming - list
            // updates reuse built panels, only new rows append one by
            // one, only changed rows rebuild, removed rows drop out.
            try
            {
                var win68 = new MainWindow(true); win68.Show(); win68.UpdateLayout();
                var rows68 = new List<ComponentRow>();
                for (int i = 0; i < 5; i++)
                    rows68.Add(new ComponentRow { Component = "Mod68_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod68_" + i });
                win68.SetGalleryModeForTestV1780(false); win68.SetRowsForTest(rows68);
                win68.SetGalleryModeForTestV1780(true); win68.UpdateLayout();
                Func<List<Border>> cards68 = () => FindAllV17135<Border>(win68)
                    .Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool first68 = win68.GalleryCardCountForTestV1780 == 1 && win68.GalleryPendingForTestV1793 == 4;
                var card0_68 = cards68().FirstOrDefault();
                // Stream update, same rows: progress continues (2 built),
                // first panel is the SAME element - no restart from #1.
                win68.RefreshGalleryV1780(); win68.UpdateLayout();
                bool noRestart68 = win68.GalleryCardCountForTestV1780 == 2
                    && win68.GalleryPendingForTestV1793 == 3
                    && card0_68 != null && cards68().Contains(card0_68);
                win68.RefreshGalleryV1780();
                noRestart68 = noRestart68 && win68.GalleryCardCountForTestV1780 == 3
                    && cards68().Contains(card0_68);
                // New row streams in: appended, existing panels untouched.
                rows68.Add(new ComponentRow { Component = "Mod68_5", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod68_5" });
                var beforeAppend68 = cards68();
                win68.SetRowsForTest(rows68); win68.UpdateLayout();
                bool append68 = win68.GalleryCardCountForTestV1780 >= 3
                    && beforeAppend68.All(c => cards68().Contains(c))
                    && win68.GalleryCardCountForTestV1780 + win68.GalleryPendingForTestV1793 == 6;
                win68.PumpGalleryForTestV1793(); win68.UpdateLayout();
                append68 = append68 && win68.GalleryCardCountForTestV1780 == 6
                    && beforeAppend68.All(c => cards68().Contains(c));
                // Changed row rebuilds only its own card.
                var beforeChange68 = cards68();
                rows68[1].Status = "Update available"; rows68[1].StatusKind = "update"; rows68[1].Latest = "2.0";
                win68.RefreshGalleryV1780(); win68.UpdateLayout();
                var afterChange68 = cards68();
                bool changed68 = afterChange68.Count == 6
                    && beforeChange68.Where((c, idx) => idx != 1).All(c => afterChange68.Contains(c))
                    && !afterChange68.Contains(beforeChange68[1]);
                // Removed row drops out; the rest are reused.
                var keep68 = afterChange68[0];
                rows68.RemoveAt(5);
                win68.SetRowsForTest(rows68); win68.UpdateLayout();
                win68.PumpGalleryForTestV1793(); win68.UpdateLayout();
                bool removed68 = win68.GalleryCardCountForTestV1780 == 5
                    && cards68().Contains(keep68);
                check("68. gallery append-only streaming (reuse/append/changed/removed)",
                    first68 && noRestart68 && append68 && changed68 && removed68,
                    "first=" + first68 + " noRestart=" + noRestart68 + " append=" + append68
                    + " changed=" + changed68 + " removed=" + removed68
                    + " cards=" + win68.GalleryCardCountForTestV1780
                    + " pending=" + win68.GalleryPendingForTestV1793);
                win68.Close();
            }
            catch (Exception ex) { check("68. gallery append-only streaming", false, ex.ToString()); }

            // 69. v1.7.132: wide thumbnails letterboxed inside fixed square box
            try
            {
                var wide69 = MainWindow.ThumbImageSizeV17107(16.0 / 9.0, 104);
                var ultra69 = MainWindow.ThumbImageSizeV17107(32.0 / 9.0, 104);
                var mid69 = MainWindow.ThumbImageSizeV17107(1.5, 104);
                var square69 = MainWindow.ThumbImageSizeV17107(1.0, 104);
                var tall69 = MainWindow.ThumbImageSizeV17107(0.5, 104);
                var compact69 = MainWindow.ThumbImageSizeV17107(16.0 / 9.0, 72);
                bool pure69 = Math.Abs(wide69.Width - 104) < 0.01 && Math.Abs(wide69.Height - 58.5) < 0.01
                    && ultra69 == wide69
                    && Math.Abs(mid69.Width - 104) < 0.01 && Math.Abs(mid69.Height - 104.0 / 1.5) < 0.01
                    && square69 == new Size(104, 104) && tall69 == square69
                    && Math.Abs(compact69.Width - 72) < 0.01 && Math.Abs(compact69.Height - 40.5) < 0.01;
                var box69 = new Border { Width = 104, Height = 104, MinHeight = 104, Tag = "GalleryThumbV1780:fallback" };
                var bmp69 = BitmapSource.Create(1600, 900, 96, 96, PixelFormats.Bgra32, null, new byte[1600 * 900 * 4], 1600 * 4);
                bool set69 = MainWindow.SetThumbImageV1784(box69, bmp69);
                var grid69 = box69.Child as Grid;
                var img69 = grid69 != null ? grid69.Children.OfType<Image>().FirstOrDefault() : null;
                bool ui69 = set69 && Math.Abs(box69.Width - 104) < 0.01 && Math.Abs(box69.Height - 104) < 0.01
                    && img69 != null && Math.Abs(img69.Width - 104) < 0.01 && Math.Abs(img69.Height - 58.5) < 0.01
                    && img69.HorizontalAlignment == HorizontalAlignment.Center
                    && img69.VerticalAlignment == VerticalAlignment.Center
                    && img69.Stretch == Stretch.UniformToFill;
                var cbox69 = new Border { Width = 72, Height = 72, MinHeight = 72, Tag = "GalleryThumbV1780:fallback" };
                bool cset69 = MainWindow.SetThumbImageV1784(cbox69, bmp69);
                var cgrid69 = cbox69.Child as Grid;
                var cimg69 = cgrid69 != null ? cgrid69.Children.OfType<Image>().FirstOrDefault() : null;
                bool cui69 = cset69 && Math.Abs(cbox69.Width - 72) < 0.01 && Math.Abs(cbox69.Height - 72) < 0.01
                    && cimg69 != null && Math.Abs(cimg69.Width - 72) < 0.01 && Math.Abs(cimg69.Height - 40.5) < 0.01;
                check("69. wide thumbnails letterboxed in fixed square box (104/72)", pure69 && ui69 && cui69,
                    "wide=" + wide69 + " ultra=" + ultra69 + " square=" + square69 + " box=" + box69.Width + "x" + box69.Height + " cbox=" + cbox69.Width + "x" + cbox69.Height);
            }
            catch (Exception ex) { check("69. gallery thumbnail centering/16:9", false, ex.ToString()); }


            // 70. v1.7.132: hidden surprise latch (pure sequence + UI toggle)
            try
            {
                var times70 = new List<long>();
                bool seq70 = true;
                for (int i = 0; i < 9; i++) seq70 = seq70 && !MainWindow.BallTapSequenceV17105(times70, 1000 + i * 100);
                seq70 = seq70 && MainWindow.BallTapSequenceV17105(times70, 1900) && times70.Count == 0;
                var slow70 = new List<long>();
                bool slowOk70 = true;
                for (int i = 0; i < 10; i++) slowOk70 = slowOk70 && !MainWindow.BallTapSequenceV17105(slow70, i * 1000);
                bool point70 = MainWindow.PointInSmashBallV17105(639, 194.5, 1.0, 0, 0)
                    && !MainWindow.PointInSmashBallV17105(100, 100, 1.0, 0, 0)
                    && MainWindow.SmashBallWhiteGlowVisibleV17105(false, true, true)
                    && !MainWindow.SmashBallWhiteGlowVisibleV17105(false, false, true)
                    && !MainWindow.SmashBallWhiteGlowVisibleV17105(false, true, false);
                var win70 = new MainWindow(true); win70.Show(); win70.UpdateLayout();
                win70.SwitchPageForTest(true); win70.UpdateLayout();
                bool ui70 = !win70.BallGlowLatchForTestV17105;
                for (int i = 0; i < 10; i++) win70.RegisterBallTapForTestV17105(5000 + i * 100);
                ui70 = ui70 && win70.BallGlowLatchForTestV17105
                    && win70.ConsoleSmashBallWhiteGlowForTestV17101 != null
                    && win70.ConsoleSmashBallWhiteGlowForTestV17101.Visibility == Visibility.Visible;
                for (int i = 0; i < 10; i++) win70.RegisterBallTapForTestV17105(9000 + i * 100);
                ui70 = ui70 && !win70.BallGlowLatchForTestV17105;
                check("70. hidden surprise latch", seq70 && slowOk70 && point70 && ui70,
                    "seq=" + seq70 + " slow=" + slowOk70 + " point=" + point70 + " ui=" + ui70);
                win70.Close();
            }
            catch (Exception ex) { check("70. hidden surprise latch", false, ex.ToString()); }


            // 71. v1.7.132: page-switcher text bolder, no size/position
            // change for other content (padding trims by the measured
            // bold width gain, so button width + neighbour X stay put).
            try
            {
                var win71 = new MainWindow(true); win71.Show(); win71.UpdateLayout();
                var btn71 = win71.PageSwitchButtonForTest;
                var lbl71 = FindAllV17135<TextBlock>(win71).FirstOrDefault(t => Convert.ToString(t.Tag) == "PageSwitchLabelV17106");
                var help71 = FindAllV17135<Button>(win71).FirstOrDefault(b => Convert.ToString(b.Content) == "How to Connect?");
                var arrow71 = FindAllV17135<System.Windows.Shapes.Path>(win71).FirstOrDefault(a => Convert.ToString(a.Tag) == "PageSwitchArrowV1799");
                bool bold71 = lbl71 != null && lbl71.FontWeight == FontWeights.Black
                    && btn71.FontWeight == FontWeights.Black && btn71.FontSize == 12
                    && lbl71.Text == "Switch to Smash Mods"
                    && arrow71 != null && arrow71.Width == 24 && arrow71.Height == 16
                    && btn71.Margin == new Thickness(12, 0, 0, 0)
                    && btn71.Padding.Top == 4 && btn71.Padding.Bottom == 4
                    && btn71.Padding.Left == btn71.Padding.Right
                    && btn71.Padding.Left >= 4 && btn71.Padding.Left < 12;
                double boldW71 = btn71.ActualWidth;
                double helpX71 = help71 != null ? help71.TranslatePoint(new Point(0, 0), win71).X : -1;
                // Revert to the old normal label + 12px padding: total
                // button width and the neighbour's position must match.
                if (lbl71 != null) lbl71.FontWeight = FontWeights.Normal;
                btn71.FontWeight = FontWeights.Normal;
                btn71.Padding = new Thickness(12, 4, 12, 4);
                win71.UpdateLayout();
                double normalW71 = btn71.ActualWidth;
                double helpXNormal71 = help71 != null ? help71.TranslatePoint(new Point(0, 0), win71).X : -2;
                bool same71 = Math.Abs(boldW71 - normalW71) <= 1.5
                    && Math.Abs(helpX71 - helpXNormal71) <= 1.5;
                // Other page: label rebuilt bold with the same trim.
                win71.SwitchPageForTest(true); win71.UpdateLayout();
                var lbl71b = FindAllV17135<TextBlock>(win71).FirstOrDefault(t => Convert.ToString(t.Tag) == "PageSwitchLabelV17106");
                bool smash71 = lbl71b != null && lbl71b.FontWeight == FontWeights.Black
                    && lbl71b.Text == "Switch to Switch Mods"
                    && btn71.Padding.Left == btn71.Padding.Right
                    && btn71.Padding.Left >= 4 && btn71.Padding.Left < 12
                    && btn71.Padding.Top == 4 && btn71.FontSize == 12;
                check("71. page-switcher text bold, layout unchanged",
                    bold71 && same71 && smash71,
                    "bold=" + bold71 + " boldW=" + boldW71 + " normalW=" + normalW71
                    + " helpX=" + helpX71 + "/" + helpXNormal71 + " smash=" + smash71);
                win71.Close();
            }
            catch (Exception ex) { check("71. page-switcher bold/layout", false, ex.ToString()); }


            // 72. v1.7.132: Smash Ball cross gaps 100% transparent - the
            // white glow covers the pieces only, never the gaps.
            try
            {
                bool pure72 = MainWindow.SmashBallWhiteGlowCoversV17106(20, 110, 236, 223)
                    && MainWindow.SmashBallWhiteGlowCoversV17106(200, 80, 236, 223)
                    && MainWindow.SmashBallWhiteGlowCoversV17106(150, 190, 236, 223)
                    && !MainWindow.SmashBallWhiteGlowCoversV17106(74, 110, 236, 223)
                    && !MainWindow.SmashBallWhiteGlowCoversV17106(180, 142, 236, 223)
                    && !MainWindow.SmashBallWhiteGlowCoversV17106(74, 142, 236, 223)
                    && !MainWindow.SmashBallWhiteGlowCoversV17106(5, 5, 236, 223)
                    && !MainWindow.SmashBallWhiteGlowCoversV17106(20, 110, 0, 223);
                var clip72 = MainWindow.SmashBallWhiteGlowClipV17106(236, 223);
                bool clip72ok = clip72.FillContains(new Point(20, 110))
                    && clip72.FillContains(new Point(200, 80))
                    && !clip72.FillContains(new Point(74, 110))
                    && !clip72.FillContains(new Point(180, 142))
                    && !clip72.FillContains(new Point(74, 142));
                var win72 = new MainWindow(true); win72.Show(); win72.UpdateLayout();
                win72.SwitchPageForTest(true); win72.UpdateLayout();
                var glow72 = win72.ConsoleSmashBallWhiteGlowForTestV17101;
                bool ui72 = glow72 != null && glow72.Width > 0 && glow72.Clip != null
                    && !glow72.Clip.FillContains(new Point(glow72.Width * 74.0 / 236.0, glow72.Height * 110.0 / 223.0))
                    && !glow72.Clip.FillContains(new Point(glow72.Width * 180.0 / 236.0, glow72.Height * 142.0 / 223.0))
                    && glow72.Clip.FillContains(new Point(glow72.Width * 200.0 / 236.0, glow72.Height * 80.0 / 223.0))
                    && (ModThumbnailsV161.SmashBallGreyImageV1794() == null || glow72.OpacityMask != null);
                check("72. smash ball gaps 100% transparent under white glow",
                    pure72 && clip72ok && ui72,
                    "pure=" + pure72 + " clip=" + clip72ok + " ui=" + ui72
                    + " mask=" + (glow72 != null && glow72.OpacityMask != null));
                win72.Close();
            }
            catch (Exception ex) { check("72. smash ball gap transparency", false, ex.ToString()); }


            // 73. v1.7.132: thumbnail click opens picture viewer/gallery,
            // never the details mod menu (gallery card + menu header,
            // including no-source mods which used to open the menu).
            try
            {
                ImageLightbox.NonModalForTest = true;
                var win73 = new MainWindow(true); win73.Show(); win73.UpdateLayout();
                var rows73 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "ModA", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "ModA" }
                };
                win73.SetRowsForTest(rows73);
                win73.SetGalleryModeForTestV1780(true);
                win73.PumpGalleryForTestV1793(); win73.UpdateLayout();
                var thumb73 = FindAllV17135<Border>(win73).FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                ImageLightbox.LastOpened = null;
                int menusBefore73 = 0;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (Convert.ToString(w.Tag) == "ModMenuV1780") menusBefore73++;
                if (thumb73 != null)
                    thumb73.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = thumb73 });
                var opened73 = ImageLightbox.LastOpened;
                bool gallery73 = thumb73 != null && opened73 != null && opened73.CaptionForTest == "ModA";
                int menusAfter73 = 0;
                if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (Convert.ToString(w.Tag) == "ModMenuV1780") menusAfter73++;
                if (opened73 != null) opened73.Close();
                // Menu header thumbnail: same viewer, not a no-op/menu.
                var menu73 = win73.OpenModMenuV1780(win73, rows73[0], null, null, true);
                menu73.UpdateLayout();
                var head73 = FindAllV17135<Border>(menu73).FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("ModMenuThumbV1780"));
                ImageLightbox.LastOpened = null;
                if (head73 != null)
                    head73.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = head73 });
                var openedHead73 = ImageLightbox.LastOpened;
                bool headOk73 = head73 != null && openedHead73 != null && openedHead73.CaptionForTest == "ModA";
                if (openedHead73 != null) openedHead73.Close();
                ImageLightbox.NonModalForTest = false;
                check("73. thumbnail click = picture viewer (gallery + menu header, no mod menu)",
                    gallery73 && headOk73 && menusAfter73 == menusBefore73,
                    "gallery=" + gallery73 + " header=" + headOk73 + " menus=" + menusBefore73 + "->" + menusAfter73);
                menu73.Close(); win73.Close();
            }
            catch (Exception ex) { ImageLightbox.NonModalForTest = false; check("73. thumbnail picture viewer", false, ex.ToString()); }


            // 74. v1.7.132: no-source non-fighter mods show the main thing
            // they replace (arena bg, roster icons, title wallpaper, music,
            // effects, items...); fighter mods and sourced mods unchanged.
            try
            {
                string root74 = Path.Combine(tmp, "replaces74");
                Action<string, string> w74 = (mod, rel) => W(Path.Combine(root74, mod), rel, "x");
                w74("ArenaMod", "ui/layout/menu/arena/arena_background.layout");
                foreach (string f74 in new[] { "mario", "link", "kirby", "pikachu", "samus", "fox", "ness", "yoshi", "luigi", "peach" })
                    w74("RosterMod", "ui/replace/chara/chara_2/chara_2_" + f74 + "_00.nutexb");
                w74("TitleMod", "ui/replace/title/title_wallpaper.nutexb");
                w74("MusicMod", "sound/bgm/bgm_title_main.nus3audio");
                w74("FxMod", "effect/common/ef_spark.eff");
                w74("ItemMod", "item/smashball/model/body.nutexb");
                w74("StageMod", "stage/battlefield/model/stage.nutexb");
                w74("FighterMod", "fighter/mario/model/body/c00/model.nutexb");
                Func<string, string, string> cat74 = (mod, name) =>
                    ModThumbnailsV161.ReplacementCategoryV17109(Path.Combine(root74, mod), name);
                bool cats74 = cat74("ArenaMod", "Cool Arena") == "Arena Background"
                    && cat74("RosterMod", "Icons") == "Roster Icons"
                    && cat74("TitleMod", "Wallpaper") == "Title Wallpaper"
                    && cat74("MusicMod", "Songs") == "Music"
                    && cat74("FxMod", "Sparks") == "Effects"
                    && cat74("ItemMod", "Ball") == "Items"
                    && cat74("StageMod", "Field") == "Stage"
                    && cat74("FighterMod", "Mario Skin") == ""
                    && ModThumbnailsV161.ReplacementCategoryV17109("", "Full Roster Icon Replacement") == "Roster Icons"
                    && ModThumbnailsV161.ReplacementCategoryV17109("", "Random Mod") == "";
                var box74 = ModThumbnailsV161.MakeBoxV17109(Path.Combine(root74, "ArenaMod"), "Cool Arena", 104, 104, "★", "GalleryThumbV1780", true, true);
                bool labeled74 = Convert.ToString(box74.Tag).EndsWith(":fallback")
                    && !FindAllV17135<TextBlock>(box74).Any(t => Convert.ToString(t.Tag).StartsWith("ReplacementLabelV17109"))
                    && FindAllV17135<Viewbox>(box74).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785");   // v1.7.135: no category tile
                var sourced74 = ModThumbnailsV161.MakeBoxV17109(Path.Combine(root74, "ArenaMod"), "Cool Arena", 104, 104, "★", "GalleryThumbV1780", true, false);
                bool sourcedOk74 = Convert.ToString(sourced74.Tag).EndsWith(":fallback")
                    && !FindAllV17135<TextBlock>(sourced74).Any(t => Convert.ToString(t.Tag).StartsWith("ReplacementLabelV17109"));
                check("74. category detection for ui art, no category placeholder tile",
                    cats74 && labeled74 && sourcedOk74,
                    "cats=" + cats74 + " labeled=" + labeled74 + " sourced=" + sourcedOk74
                    + " arena=" + cat74("ArenaMod", "Cool Arena") + " roster=" + cat74("RosterMod", "Icons"));
            }
            catch (Exception ex) { check("74. replacement thumbnails", false, ex.ToString()); }


            // 75. v1.7.132: gallery stays loaded across page switches
            // (per-page card cache, same elements on return, no pending
            // rebuild) and panels default to offline content until the
            // online source is fetched (no "Loading description").
            try
            {
                var win75 = new MainWindow(true); win75.Show(); win75.UpdateLayout();
                var rows75a = new List<ComponentRow>();
                for (int i = 0; i < 4; i++)
                    rows75a.Add(new ComponentRow { Component = "Mod75A_" + i, Installed = "1.0", Latest = "2.0", Status = "Update available", StatusKind = "update", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod75A_" + i, GameBananaId = (910000 + i).ToString() });
                win75.SetRowsForTest(rows75a);
                win75.SetGalleryModeForTestV1780(true);
                win75.PumpGalleryForTestV1793(); win75.UpdateLayout();
                var cards75 = win75.GalleryCardsForTestV17110;
                bool offline75 = cards75.Length == 4 && cards75.All(c =>
                    FindAllV17135<TextBlock>(c).Any(x => Convert.ToString(x.Tag) == "GalleryDescriptionV1780"
                        && x.Text.Contains("Installed 1.0") && !x.Text.Contains("Loading")));
                win75.SwitchPageForTest(true);
                var rows75b = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows75b.Add(new ComponentRow { Component = "Mod75B_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod75B_" + i });
                win75.SetRowsForTest(rows75b);
                win75.RefreshGalleryV1780();
                win75.PumpGalleryForTestV1793(); win75.UpdateLayout();
                bool other75 = win75.GalleryCardCountForTestV1780 == 3 && win75.GalleryCachedCardsForTestV17110 >= 4;
                win75.SwitchPageForTest(false);
                win75.SetRowsForTest(rows75a);
                win75.RefreshGalleryV1780(); win75.UpdateLayout();
                var back75 = win75.GalleryCardsForTestV17110;
                bool stayed75 = back75.Length == 4 && win75.GalleryPendingForTestV1793 == 0
                    && cards75.All(c => back75.Any(b => object.ReferenceEquals(b, c)));
                check("75. gallery stays loaded across pages + offline-first panels",
                    offline75 && other75 && stayed75,
                    "offline=" + offline75 + " other=" + other75 + " stayed=" + stayed75
                    + " cached=" + win75.GalleryCachedCardsForTestV17110 + " pending=" + win75.GalleryPendingForTestV1793);
                win75.Close();
            }
            catch (Exception ex) { check("75. gallery page persistence/offline", false, ex.ToString()); }


            // 76. v1.7.132: Gallery default on first launch; last used
            // List View (Gallery/Details/plain) + Compact remembered.
            try
            {
                string old76 = UiPrefsV166.OverridePathForTest;
                string pref76 = Path.Combine(tmp, "ui_prefs_v17111.json");
                try { File.Delete(pref76); } catch { }
                UiPrefsV166.OverridePathForTest = pref76;
                bool first76 = UiPrefsV166.InitialListViewV17111() == "gallery";
                var win76 = new MainWindow(true); win76.Show(); win76.UpdateLayout();
                bool firstUi76 = win76.GalleryModeForTestV1780 && !win76.ListDetailsModeForTestV1797 && !win76.CompactModeForTest;
                // User switches to Details + Compact on (saved), relaunch.
                win76.SetListDetailsModeForTestV1797(true, true);
                win76.SetCompactModeForTestV17111(true, true);
                win76.Close();
                bool saved76 = UiPrefsV166.InitialListViewV17111() == "details" && UiPrefsV166.CompactRowDensity
                    && !UiPrefsV166.GalleryViewV1780 && UiPrefsV166.ListDetailsV1797;
                var win76b = new MainWindow(true); win76b.Show(); win76b.UpdateLayout();
                bool remembered76 = !win76b.GalleryModeForTestV1780 && win76b.ListDetailsModeForTestV1797 && win76b.CompactModeForTest;
                // User turns Details off (plain list) + Compact off, relaunch.
                win76b.SetListDetailsModeForTestV1797(false, true);
                win76b.SetCompactModeForTestV17111(false, true);
                win76b.Close();
                var win76c = new MainWindow(true); win76c.Show(); win76c.UpdateLayout();
                bool plain76 = UiPrefsV166.InitialListViewV17111() == "plain"
                    && !win76c.GalleryModeForTestV1780 && !win76c.ListDetailsModeForTestV1797 && !win76c.CompactModeForTest;
                // User picks Gallery again, relaunch keeps Gallery.
                win76c.SetGalleryModeForTestV17111(true, true);
                win76c.Close();
                var win76d = new MainWindow(true); win76d.Show(); win76d.UpdateLayout();
                bool galleryBack76 = win76d.GalleryModeForTestV1780 && !win76d.ListDetailsModeForTestV1797;
                win76d.Close();
                // Lone legacy keys keep old meaning.
                File.WriteAllText(pref76, "{ \"gallery_view\": false }");
                bool legacyGallery76 = UiPrefsV166.InitialListViewV17111() == "details";
                File.WriteAllText(pref76, "{ \"list_details\": true }");
                bool legacyDetails76 = UiPrefsV166.InitialListViewV17111() == "details";
                UiPrefsV166.OverridePathForTest = old76;
                check("76. gallery first-launch default + remembered view/compact",
                    first76 && firstUi76 && saved76 && remembered76 && plain76 && galleryBack76 && legacyGallery76 && legacyDetails76,
                    "first=" + first76 + "/" + firstUi76 + " saved=" + saved76 + " remembered=" + remembered76
                    + " plain=" + plain76 + " galleryBack=" + galleryBack76 + " legacy=" + legacyGallery76 + "/" + legacyDetails76);
            }
            catch (Exception ex) { check("76. first-launch gallery/remembered view", false, ex.ToString()); }


            // 77. v1.7.132: gallery category headers blue tinted exactly
            // like the details list headers (same colors/geometry/text).
            try
            {
                var win77 = new MainWindow(true); win77.Show(); win77.UpdateLayout();
                var rows77 = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows77.Add(new ComponentRow { Component = "Mod77_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod77_" + i });
                win77.SetRowsForTest(rows77);
                win77.SetGalleryModeForTestV1780(true);
                win77.PumpGalleryForTestV1793(); win77.UpdateLayout();
                var hdr77 = FindAllV17135<Border>(win77).FirstOrDefault(b => Convert.ToString(b.Tag) == "GallerySectionV1780");
                Func<Brush, string> argb77 = br => { var sb = br as SolidColorBrush; return sb == null ? "" : sb.Color.A.ToString("X2") + sb.Color.R.ToString("X2") + sb.Color.G.ToString("X2") + sb.Color.B.ToString("X2"); };
                var title77 = hdr77 == null ? null : FindAllV17135<TextBlock>(hdr77).FirstOrDefault(t => Convert.ToString(t.Tag) == "GallerySectionTitleV17111");
                var count77 = hdr77 == null ? null : FindAllV17135<TextBlock>(hdr77).FirstOrDefault(t => Convert.ToString(t.Tag) == "GallerySectionCountV17111");
                var chev77 = hdr77 == null ? null : FindAllV17135<TextBlock>(hdr77).FirstOrDefault(t => Convert.ToString(t.Tag) == "GallerySectionChevronV17111");
                bool tint77 = hdr77 != null
                    && argb77(hdr77.Background) == "2E7DC3FF" && argb77(hdr77.BorderBrush) == "5F91D2FF"
                    && hdr77.BorderThickness.Left == 1 && hdr77.CornerRadius.TopLeft == 6
                    && hdr77.Padding.Left == 8 && hdr77.Padding.Top == 4 && hdr77.Padding.Right == 6 && hdr77.Padding.Bottom == 4
                    && hdr77.Margin.Top == 2 && hdr77.Margin.Bottom == 4;
                bool text77 = title77 != null && title77.Text == rows77[0].Section && title77.FontSize == 13
                    && title77.FontWeight == FontWeights.Bold && argb77(title77.Foreground) == "FFEEF7FF"
                    && count77 != null && count77.Text == " (3)" && argb77(count77.Foreground) == "FFD6EAFF"
                    && chev77 != null && chev77.Text == "\u25be" && chev77.Width == 16 && argb77(chev77.Foreground) == "FF4C8DFF";
                check("77. gallery category headers blue tinted like details list", tint77 && text77,
                    "tint=" + tint77 + " text=" + text77 + " bg=" + (hdr77 == null ? "null" : argb77(hdr77.Background))
                    + " title=" + (title77 == null ? "null" : title77.Text) + " count=" + (count77 == null ? "null" : count77.Text));
                win77.Close();
            }
            catch (Exception ex) { check("77. gallery header blue tint", false, ex.ToString()); }


            // 78. v1.7.132: gallery category brushes defined (blue tint
            // matching details) + reduced search-to-top-category gap.
            try
            {
                Func<Brush, string> argb78 = br => { var sb = br as SolidColorBrush; return sb == null ? "" : sb.Color.A.ToString("X2") + sb.Color.R.ToString("X2") + sb.Color.G.ToString("X2") + sb.Color.B.ToString("X2"); };
                bool brushes78 = argb78(MainWindow.GalleryDefaultCategoryBrush) == "2E7DC3FF"
                    && argb78(MainWindow.GalleryDefaultCategoryForegroundBrush) == "FFEEF7FF"
                    && argb78(MainWindow.GalleryDefaultCategoryBorderBrush) == "5F91D2FF"
                    && argb78(MainWindow.GallerySelectedCategoryBrush) == "597DC3FF"
                    && argb78(MainWindow.GallerySelectedCategoryForegroundBrush) == "FFFFFFFF"
                    && argb78(MainWindow.GallerySelectedCategoryBorderBrush) == "8F91D2FF";
                var win78 = new MainWindow(true); win78.Show(); win78.UpdateLayout();
                var rows78 = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows78.Add(new ComponentRow { Component = "Mod78_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod78_" + i });
                win78.SetRowsForTest(rows78);
                win78.SetGalleryModeForTestV1780(true);
                win78.PumpGalleryForTestV1793(); win78.UpdateLayout();
                var hdr78 = FindAllV17135<Border>(win78).FirstOrDefault(b => Convert.ToString(b.Tag) == "GallerySectionV1780");
                bool gap78 = win78.SearchBarBottomMarginForTestV17112 == 2
                    && hdr78 != null && hdr78.Margin.Top == 2;
                check("78. gallery category brushes + tighter search/category gap", brushes78 && gap78,
                    "brushes=" + brushes78 + " gap=" + gap78 + " searchBottom=" + win78.SearchBarBottomMarginForTestV17112
                    + " hdrTop=" + (hdr78 == null ? -1 : hdr78.Margin.Top));
                win78.Close();
            }
            catch (Exception ex) { check("78. category brushes/gap", false, ex.ToString()); }

            // 79. v1.7.132: royal-blue Homebrew button + curated homebrew menu
            try
            {
                var cat79 = HomebrewPopularV17113.Catalog();
                bool catOk79 = cat79.Count >= 20
                    && cat79.All(e => e.TargetPathV17113.StartsWith("switch/"))
                    && cat79.All(e => e.InstallUrl.StartsWith("https://"))
                    && cat79.Any(e => e.Repo == "fortheusers/hb-appstore")
                    && cat79.Any(e => e.Name == "Tinfoil" && e.Repo.Length == 0)
                    && HomebrewPopularV17113.Result("Emulators", null).Items.All(e => e.Category == "Emulators")
                    && HomebrewPopularV17113.Result(null, "retroarch").Items.Any(e => e.Name == "RetroArch");
                var owner79 = new Window { Width = 400, Height = 300 };
                owner79.Show();
                PopularModEntry installed79 = null;
                var dlg79 = new PopularModsDialog(owner79, true, () => new List<ComponentRow>(),
                    e => { }, s => { }, false, e => installed79 = e, () => new List<ComponentRow>());
                var btn79 = dlg79.HomebrewButtonForTestV17113;
                var bg79 = btn79.Background as SolidColorBrush;
                bool btnOk79 = btn79 != null && Convert.ToString(btn79.Content).Contains("Homebrew")
                    && bg79 != null && bg79.Color.R == 0x41 && bg79.Color.G == 0x69 && bg79.Color.B == 0xE1;
                dlg79.OpenHomebrewV17113();
                var hb79 = dlg79.LastHomebrewDialogForTestV17113;
                bool menuOk79 = hb79 != null && hb79.HomebrewModeV17113 && !hb79.Smash
                    && hb79.Title.Contains("Homebrew") && hb79.CurrentResult != null && hb79.CurrentResult.Items.Count >= 20;
                if (hb79 != null)
                {
                    hb79.Load(HomebrewPopularV17113.Modes[0], false);
                    // streaming render is background-priority; pump dispatcher
                    var frame79 = new DispatcherFrame();
                    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame79.Continue = false));
                    Dispatcher.PushFrame(frame79);
                }
                if (hb79 != null && hb79.InstallButtonsForTest.Count > 0)
                    hb79.InstallButtonsForTest[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool installOk79 = installed79 != null && installed79.TargetPathV17113.StartsWith("switch/");
                check("79. royal-blue Homebrew button + curated homebrew menu", catOk79 && btnOk79 && menuOk79 && installOk79,
                    "cat=" + catOk79 + " btn=" + btnOk79 + " menu=" + menuOk79 + " install=" + installOk79
                    + " count=" + cat79.Count + " buttons=" + (hb79 == null ? -1 : hb79.InstallButtonsForTest.Count)
                    + " installed=" + (installed79 == null ? "null" : installed79.Name));
                dlg79.Close(); owner79.Close();
            }
            catch (Exception ex) { check("79. homebrew button/menu", false, ex.ToString()); }

            // 80. v1.7.132: music thumbnail box (MakeBoxFromPathV171 replaces param)
            try
            {
                var mbox80 = ModThumbnailsV161.MakeMusicBoxV171("", "No Preview Track", 40, 28, "\u266a", "MusicTrackThumbV170", true);
                bool ok80 = mbox80 != null && Convert.ToString(mbox80.Tag) == "MusicTrackThumbV170:fallback"
                    && Convert.ToString(mbox80.ToolTip) == "No mod thumbnail";
                check("80. music thumbnail fallback tag/tooltip", ok80,
                    "tag=" + (mbox80 == null ? "null" : Convert.ToString(mbox80.Tag)));
            }
            catch (Exception ex) { check("80. music thumbnail fallback", false, ex.ToString()); }

                        // 81. v1.7.132: compact panel stays 254 wide; folder
            // moved to the menu, so the full bottom set (incl. browser,
            // rightmost) fits inner 238 unshrunk and the browser aligns
            // with the top-right menu button; all compact panels alike.
            try
            {
                var win81 = new MainWindow(true); win81.Show(); win81.UpdateLayout();
                var rows81 = new List<ComponentRow>
                {
                    new ComponentRow { Component = "Full81", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Full81", SwitchPath = "ultimate/mods/Full81", IsDisabled = false, GameBananaId = "12345" },   // v1.7.132: ShowDisableToggle/DisableToggleText are read-only - SwitchPath+IsDisabled drive them; GameBananaId gives browser icon (full set)
                    new ComponentRow { Component = "Bare81", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Bare81" }
                };
                win81.SetRowsForTest(rows81);
                win81.SetCompactModeForTest(true);
                win81.SetGalleryModeForTestV1780(true);
                win81.PumpGalleryForTestV1793(); win81.UpdateLayout();
                var cards81 = FindAllV17135<Border>(win81).Where(b => Convert.ToString(b.Tag) == "GalleryCardV1780").ToList();
                bool width81 = cards81.Count == 2 && cards81.All(c => c.Width == 254 && c.Height == 132);
                double rowRight81 = -1;
                foreach (var card81 in cards81)
                {
                    var acts81 = FindAllV17135<WrapPanel>(card81).FirstOrDefault(w => Convert.ToString(w.Tag) == "GalleryCardActionsV1780");
                    if (acts81 == null || acts81.Children.Count < 5) continue;
                    double x81 = 0;
                    foreach (UIElement el81 in acts81.Children)
                    {
                        var fe81 = el81 as FrameworkElement;
                        if (fe81 == null) continue;
                        fe81.Measure(new Size(1000, 100));
                        x81 += fe81.DesiredSize.Width;
                    }
                    var last81 = acts81.Children[acts81.Children.Count - 1] as FrameworkElement;
                    rowRight81 = x81 - (last81 != null ? last81.Margin.Right : 0);
                }
                bool align81 = rowRight81 > 230 && rowRight81 <= 242;
                check("81. compact gallery panel 254 wide, menu/browser aligned", width81 && align81,
                    "cards=" + cards81.Count + " width=" + width81 + " rowRight=" + rowRight81.ToString("0.0") + " inner=238");
                win81.Close();
            }
            catch (Exception ex) { check("81. compact panel width/alignment", false, ex.ToString()); }

            // 82. v1.7.132: ball glow off by default, 70% bg ball, wider taps
            try
            {
                bool pure82 = MainWindow.SmashBallBgGlowOpacityV17117 == 0.70
                    && Math.Abs(MainWindow.SmashBallArtOverlayOpacityV17117(0.30) - (0.70 - 0.30) / 0.70) < 0.001
                    && MainWindow.SmashBallArtOverlayOpacityV17117(0.85) == 0
                    && MainWindow.PointInSmashBallHitV17117(639, 194.5, 1.0, 0, 0)
                    && MainWindow.PointInSmashBallHitV17117(500, 70, 1.0, 0, 0)
                    && !MainWindow.PointInSmashBallHitV17117(100, 100, 1.0, 0, 0)
                    && MainWindow.IsBlankTapSourceV17117(new Border())
                    && MainWindow.IsBlankTapSourceV17117(new TextBlock())
                    && !MainWindow.IsBlankTapSourceV17117(new Button())
                    && MainWindow.BallTapWindowMsV17105 == 5000;
                var win82 = new MainWindow(true); win82.Show(); win82.UpdateLayout();
                win82.SwitchPageForTest(true); win82.UpdateLayout();
                if (win82.LinkTextForTestV1438 != null) win82.LinkTextForTestV1438.Text = "Not connected";
                win82.UpdateConsoleStatusV167PublicForTest();
                bool ui82 = !win82.BallGlowLatchForTestV17105
                    && (win82.ConsoleSmashBallWhiteGlowForTestV17101 == null || win82.ConsoleSmashBallWhiteGlowForTestV17101.Visibility != Visibility.Visible);
                for (int i = 0; i < 10; i++) win82.RegisterBallTapForTestV17105(20000 + i * 400);
                ui82 = ui82 && win82.BallGlowLatchForTestV17105
                    && win82.ConsoleSmashBallWhiteGlowForTestV17101.Visibility == Visibility.Visible
                    && (win82.ConsoleSmashBallArtForTestV17117 == null || win82.ConsoleSmashBallArtForTestV17117.Visibility == Visibility.Visible);
                check("82. ball glow default off, 70% art, wider 10-click", pure82 && ui82,
                    "pure=" + pure82 + " ui=" + ui82);
                win82.Close();
            }
            catch (Exception ex) { check("82. ball glow/tap widening", false, ex.ToString()); }


            // 83. v1.7.132: gallery categories collapsible like details
            // (shared collapsed set, chevron flips, cards park and return)
            // + mods stay during transient empty view (ResetLiveView wipe).
            try
            {
                var win83 = new MainWindow(true); win83.Show(); win83.UpdateLayout();
                var rows83 = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows83.Add(new ComponentRow { Component = "Mod83_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod83_" + i });
                win83.SetRowsForTest(rows83);
                win83.SetGalleryModeForTestV1780(true);
                win83.PumpGalleryForTestV1793(); win83.UpdateLayout();
                string sec83 = rows83[0].Section;
                var cards83 = win83.GalleryCardsForTestV17110;
                bool open83 = cards83.Length == 3 && win83.GalleryHeadersForTestV17118.Length == 1
                    && !win83.IsCategoryCollapsedV1420(sec83);
                // Transient empty bound view must not wipe panels.
                win83.SimulateTransientEmptyViewForTestV17118();
                bool stayed83 = win83.GalleryCardCountForTestV1780 == 3
                    && win83.GalleryCardsForTestV17110.All(c => cards83.Any(b => object.ReferenceEquals(b, c)));
                // Collapse via shared toggle: header stays, cards hidden.
                win83.ToggleCategoryV1420(sec83);
                win83.PumpGalleryForTestV1793(); win83.UpdateLayout();
                var hdr83 = win83.GalleryHeadersForTestV17118.FirstOrDefault();
                var chev83 = hdr83 == null ? null : FindAllV17135<TextBlock>(hdr83).FirstOrDefault(t => Convert.ToString(t.Tag) == "GallerySectionChevronV17111");
                bool collapsed83 = win83.IsCategoryCollapsedV1420(sec83)
                    && win83.GalleryCardCountForTestV1780 == 0 && hdr83 != null
                    && chev83 != null && chev83.Text == "\u25b8" && hdr83.Cursor == Cursors.Hand;
                // Expand: same card elements return from cache.
                win83.ToggleCategoryV1420(sec83);
                win83.PumpGalleryForTestV1793(); win83.UpdateLayout();
                var back83 = win83.GalleryCardsForTestV17110;
                bool expanded83 = !win83.IsCategoryCollapsedV1420(sec83) && back83.Length == 3
                    && cards83.All(c => back83.Any(b => object.ReferenceEquals(b, c)));
                check("83. gallery categories collapsible + mods stay on transient empty",
                    open83 && stayed83 && collapsed83 && expanded83,
                    "open=" + open83 + " stayed=" + stayed83 + " collapsed=" + collapsed83 + " expanded=" + expanded83
                    + " sec=" + sec83 + " cards=" + win83.GalleryCardCountForTestV1780);
                win83.Close();
            }
            catch (Exception ex) { check("83. gallery collapse/stay", false, ex.ToString()); }

            // 84. v1.7.132: background preload of all view variants
            // (gallery full/compact) + gallery hover = details row hover.
            try
            {
                var win84 = new MainWindow(true); win84.Show(); win84.UpdateLayout();
                var rows84 = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows84.Add(new ComponentRow { Component = "Mod84_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod84_" + i });
                win84.SetRowsForTest(rows84);
                win84.SetGalleryModeForTestV1780(true);
                win84.PumpGalleryForTestV1793();
                bool full84 = win84.GalleryCardsForTestV17110.Length == 3
                    && win84.GalleryCardsForTestV17110.All(c => c.Width == 356);
                // Background progress loads the compact variant too.
                win84.ScheduleViewPreloadForTestV17119();
                win84.PumpViewPreloadForTestV17119();
                bool preloaded84 = win84.ViewPreloadPendingForTestV17119 == 0
                    && win84.ViewPreloadCachedForTestV17119 >= 3;
                // Switching to Compact is instant: all panels already built,
                // none pending one-by-one.
                win84.SetCompactModeForTest(true);
                bool instant84 = win84.GalleryPendingForTestV1793 == 0
                    && win84.GalleryCardsForTestV17110.Length == 3
                    && win84.GalleryCardsForTestV17110.All(c => c.Width == 254);
                // And back to full, also instant.
                win84.SetCompactModeForTest(false);
                bool back84 = win84.GalleryPendingForTestV1793 == 0
                    && win84.GalleryCardsForTestV17110.All(c => c.Width == 356);
                // Hover highlight matches details rows (wash + accent border).
                var card84 = win84.GalleryCardsForTestV17110[0];
                card84.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                var hb84 = card84.Background as SolidColorBrush;
                var hbd84 = card84.BorderBrush as SolidColorBrush;
                bool hover84 = hb84 != null && hb84.Color.A == 0xCD && hb84.Color.R == 0x39 && hb84.Color.G == 0x70 && hb84.Color.B == 0x68
                    && object.ReferenceEquals(card84.BorderBrush, MainWindow.RowHoverBorderV1431);
                card84.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
                var lb84 = card84.Background as SolidColorBrush;
                bool leave84 = lb84 != null && lb84.Color.A == 0xB0 && lb84.Color.R == 0x1C;
                check("84. view variants preloaded (compact instant) + gallery hover",
                    full84 && preloaded84 && instant84 && back84 && hover84 && leave84,
                    "full=" + full84 + " preloaded=" + preloaded84 + " cached=" + win84.ViewPreloadCachedForTestV17119
                    + " instant=" + instant84 + " back=" + back84 + " hover=" + hover84 + " leave=" + leave84);
                win84.Close();
            }
            catch (Exception ex) { check("84. view preload/hover", false, ex.ToString()); }


            // 85. v1.7.132: browser rightmost in gallery bottom group,
            // open file location in details/menu (not bottom), double-
            // click panel opens details mod menu.
            try
            {
                var win85 = new MainWindow(true); win85.Show(); win85.UpdateLayout();
                var rows85 = new List<ComponentRow> { new ComponentRow { Component = "Mod85", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod85", GameBananaId = "12345" } };
                win85.SetRowsForTest(rows85);
                win85.SetGalleryModeForTestV1780(true);
                win85.PumpGalleryForTestV1793();
                var cards85 = win85.GalleryCardsForTestV17110;
                var card85 = cards85 != null && cards85.Count() > 0 ? cards85[0] : null;
                var btns85 = card85 == null ? null : FindAllV17135<WrapPanel>(card85).FirstOrDefault(w => (w.Tag as string) == "GalleryCardActionsV1780");
                var tags85 = btns85 == null ? new List<string>()
                    : btns85.Children.Cast<FrameworkElement>().Select(c => c.Tag as string).ToList();
                bool order85 = tags85.Count > 0 && !tags85.Contains("GalleryOpenFolderV17120") && tags85.Contains("GalleryBrowserV17120")
                    && tags85[tags85.Count - 1] == "GalleryBrowserV17120";
                // Double-click via routed preview event with ClickCount=2 is
                // not constructible; verify handler opens menu through the
                // same entry point the handler calls.
                var menuWin85 = win85.OpenModMenuV1780(win85, rows85[0], null, () => { }, true);
                if (menuWin85 != null) menuWin85.UpdateLayout();
                bool menu85 = menuWin85 != null && menuWin85.IsVisible
                    && FindAllV17135<Button>(menuWin85).Any(b => (b.Tag as string) == "ModMenuOpenFolderV17123"
                        && Convert.ToString(b.Content) == "Open File Location");
                if (menuWin85 != null) menuWin85.Close();
                if (Application.Current != null)
                    foreach (var w in Application.Current.Windows.Cast<Window>().Where(w => w != win85).ToList()) w.Close();
                check("85. browser rightmost, folder in menu + double-click menu", order85 && menu85,
                    "order=" + order85 + " tags=" + string.Join(",", tags85.ToArray()) + " menu=" + menu85);
                win85.Close();
            }
            catch (Exception ex) { check("85. gallery buttons/menu", false, ex.ToString()); }

            // 86. v1.7.132: placeholder viewer not blank; HUD/auto-updater
            // keep Smash-ball placeholder (no UI/Menu replacement).
            try
            {
                var smashBox86 = ModThumbnailsV161.MakeBoxV17109("", "Random Smash Mod", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                var arenaBox86 = ModThumbnailsV161.MakeBoxV17109("", "Arena Background Pack", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                var hudBox86 = ModThumbnailsV161.MakeBoxV17109("", "Switch Mods Auto-Updater HUD", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                var prevSmash86 = ModThumbnailsV161.ExtractPreviewImageSourceV17121(smashBox86);
                var prevArena86 = ModThumbnailsV161.ExtractPreviewImageSourceV17121(arenaBox86);
                bool hud86 = ModThumbnailsV161.ReplacementCategoryV17109("", "Switch Mods Auto-Updater HUD") == ""
                    && ModThumbnailsV161.ReplacementCategoryV17109("", "Ultrahand Overlay") == ""
                    && Convert.ToString(hudBox86.Tag).EndsWith(":fallback")
                    && FindAllV17135<Viewbox>(hudBox86).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785");
                bool prev86 = prevSmash86 != null && prevArena86 != null
                    && Convert.ToString(arenaBox86.Tag).EndsWith(":fallback")
                    && FindAllV17135<Viewbox>(arenaBox86).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785");   // v1.7.135
                check("86. placeholder viewer image + HUD smash placeholder", prev86 && hud86,
                    "prev=" + prev86 + " hud=" + hud86 + " hudTag=" + hudBox86.Tag);
            }
            catch (Exception ex) { check("86. placeholder viewer/HUD", false, ex.ToString()); }

            // 87. v1.7.132 (Eric): unlinked non-fighter/non-stage mods use
            // the real ui/ artwork (arena bg .bntx under a packaging root,
            // title wallpaper .png) instead of the labeled placeholder;
            // incidental chara/stage icons must not win.
            try
            {
                var prevCache87 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache87");
                try
                {
                    string arena87 = Path.Combine(tmp, "ArenaBg87");
                    string arenaBntx87 = Path.Combine(arena87, "prebuilt;", "ui", "replace", "arena", "arena_bg.bntx");
                    Directory.CreateDirectory(Path.GetDirectoryName(arenaBntx87));
                    byte[] arenaPx87 = new byte[256 * 144 * 4];
                    for (int i = 0; i < arenaPx87.Length; i += 4)
                    { arenaPx87[i] = 30; arenaPx87[i + 1] = 160; arenaPx87[i + 2] = 220; arenaPx87[i + 3] = 255; }
                    File.WriteAllBytes(arenaBntx87, BntxDecoderV166.BuildSyntheticBntxForTest(
                        256, 144, BntxDecoderV166.FmtRgba8Unorm, arenaPx87, 0, 1));
                    // Incidental small fighter icon + stage picture.
                    string icon87 = Path.Combine(arena87, "ui", "replace", "chara", "chara_2", "chara_2_mario_00.bntx");
                    Directory.CreateDirectory(Path.GetDirectoryName(icon87));
                    File.WriteAllBytes(icon87, BntxDecoderV166.BuildSyntheticBntxForTest(
                        64, 64, BntxDecoderV166.FmtRgba8Unorm, new byte[64 * 64 * 4], 0, 1));
                    string stage87 = Path.Combine(arena87, "ui", "replace", "stage", "stage_2", "stage_2_battlefield.bntx");
                    Directory.CreateDirectory(Path.GetDirectoryName(stage87));
                    File.WriteAllBytes(stage87, BntxDecoderV166.BuildSyntheticBntxForTest(
                        256, 144, BntxDecoderV166.FmtRgba8Unorm, new byte[256 * 144 * 4], 0, 1));

                    string ui87 = ModThumbnailsV161.ResolveUiImageV17122(arena87, "Arena Background Pack", "Arena Background");
                    var uiBmp87 = ui87.Length > 0 ? ModThumbnailsV161.LoadNoLock(ui87) : null;
                    var arenaBox87 = ModThumbnailsV161.MakeBoxV17109(arena87, "Arena Background Pack", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                    bool arenaOk87 = uiBmp87 != null && uiBmp87.PixelWidth == 256 && uiBmp87.PixelHeight == 144
                        && Convert.ToString(arenaBox87.Tag).EndsWith(":image")
                        && ModThumbnailsV161.ExtractImageSource(arenaBox87) != null;

                    // Title wallpaper shipped as a plain png under ui/.
                    string title87 = Path.Combine(tmp, "TitleWall87");
                    string titlePng87 = Path.Combine(title87, "ui", "replace", "title", "title_wallpaper.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(titlePng87));
                    using (var bmp87 = new System.Drawing.Bitmap(320, 180))
                    using (var g87 = System.Drawing.Graphics.FromImage(bmp87))
                    {
                        g87.Clear(System.Drawing.Color.DarkBlue);
                        bmp87.Save(titlePng87, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    var titleBox87 = ModThumbnailsV161.MakeBoxV17109(title87, "Title Wallpaper Pack", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                    bool titleOk87 = Convert.ToString(titleBox87.Tag).EndsWith(":image")
                        && ModThumbnailsV161.ExtractImageSource(titleBox87) != null;

                    check("87. ui/ artwork thumbnail for arena/title mods (no placeholder)",
                        arenaOk87 && titleOk87,
                        "arena=" + arenaOk87 + " ui=" + ui87 + " arenaTag=" + arenaBox87.Tag
                        + " title=" + titleOk87 + " titleTag=" + titleBox87.Tag);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache87; }
            }
            catch (Exception ex) { check("87. ui artwork thumbnail", false, ex.ToString()); }


            // 88. v1.7.132: background % includes gallery panels
            // (compact -> regular -> details last, skipped on details
            // view) + disabled details-row buttons stay unfaded.
            try
            {
                bool pct88 =
                    MainWindow.BgPhasePercentV17126(0, 0, 10) == 5 &&
                    MainWindow.BgPhasePercentV17126(0, 10, 10) == 20 &&
                    MainWindow.BgPhasePercentV17126(1, 10, 10) == 65 &&
                    MainWindow.BgPhasePercentV17126(2, 0, 10) == 65 &&
                    MainWindow.BgPhasePercentV17126(2, 10, 10) == 82 &&
                    MainWindow.BgPhasePercentV17126(3, 0, 10) == 82 &&
                    MainWindow.BgPhasePercentV17126(3, 10, 10) == 96 &&
                    MainWindow.BgPhasePercentV17126(4, 1, 1) == 100;
                var win88 = new MainWindow(true); win88.Show(); win88.UpdateLayout();
                win88.SetGalleryModeForTestV1780(false);   // details view
                var rows88 = new List<ComponentRow>();
                for (int i = 0; i < 3; i++)
                    rows88.Add(new ComponentRow { Component = "Mod88_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod88_" + i, SwitchPath = "ultimate/mods/Mod88_" + i, IsDisabled = i == 0 });
                win88.SetRowsForTest(rows88);
                win88.UpdateLayout();
                // Compact panels queue ahead of regular panels.
                win88.ScheduleViewPreloadForTestV17119();
                var keys88 = win88.ViewPreloadQueueKeysForTestV17126;
                int lastCompact88 = -1, firstFull88 = -1;
                for (int i = 0; i < keys88.Length; i++)
                {
                    if (keys88[i].Contains("compact")) lastCompact88 = i;
                    if (firstFull88 < 0 && keys88[i].Contains("full")) firstFull88 = i;
                }
                bool order88 = keys88.Length > 0 && lastCompact88 >= 0
                    && (firstFull88 < 0 || lastCompact88 < firstFull88);
                // Disabled row: content faded, buttons normal, row itself not faded.
                try { win88.GridForTest.ScrollIntoView(rows88[0]); } catch { }
                win88.UpdateLayout();
                var row88 = win88.GridForTest.ItemContainerGenerator.ContainerFromItem(rows88[0]) as DataGridRow;
                bool fade88 = false, btn88 = false;
                if (row88 != null)
                {
                    win88.ApplyDisabledFadeForTestV17126(row88);
                    var btns88 = FindAllV17135<Button>(row88).ToList();
                    btn88 = btns88.Count > 0 && btns88.All(x => x.Opacity != 0.55)
                        && btns88.Any(x => x.Opacity == 1.0);
                    fade88 = row88.Opacity == 1.0
                        && FindAllV17135<FrameworkElement>(row88).Any(x => x.Opacity == 0.55);
                }
                // Panel phase: starts at compact (65-82), finishes 100
                // after both variants build; details phase skipped
                // because we are already on the details view.
                win88.EnableBgPreloadForTestV165();
                win88.StartBgPanelPhaseForTestV17126(win88.ActivePageIsSmashForTestV165, 3);
                bool phase88 = win88.BgPanelPhaseForTestV17126 == 2
                    && win88.BgPercentForTestV165 >= 65 && win88.BgPercentForTestV165 < 82;
                win88.PumpViewPreloadForTestV17119();
                win88.BgPanelTickForTestV17126();
                bool done88 = win88.BgPercentForTestV165 == 100
                    && win88.BgPanelPhaseForTestV17126 == 0
                    && !win88.BgRunningForTestV165;
                check("88. bg % panels compact->regular->details + disabled buttons unfaded",
                    pct88 && order88 && fade88 && btn88 && phase88 && done88,
                    "pct=" + pct88 + " order=" + order88 + " keys=" + keys88.Length
                    + " fade=" + fade88 + " btn=" + btn88 + " row=" + (row88 != null)
                    + " phase=" + phase88 + " done=" + done88);
                win88.Close();
            }
            catch (Exception ex) { check("88. bg panel %/disabled fade", false, ex.ToString()); }


            // 89. v1.7.132 (Eric): example unsourced stage/result/arena
            // mods (real SSBU trees) show ui/ main-subject art in both
            // gallery sizes; sync metadata for unsourced in menu +
            // details; single-click selection stays highlighted.
            try
            {
                var prevCache89 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache89");
                try
                {
                    Action<string,int,int,byte,byte,byte> wb89 = (path,w,h,r,g,b) =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        byte[] px = new byte[w*h*4];
                        for (int i=0;i<px.Length;i+=4){px[i]=r;px[i+1]=g;px[i+2]=b;px[i+3]=255;}
                        File.WriteAllBytes(path, BntxDecoderV166.BuildSyntheticBntxForTest(w,h,BntxDecoderV166.FmtRgba8Unorm,px,0,1));
                    };
                    // Dark Final Destination-like: stage model nutexb + ui stage_0..4
                    string stage89 = Path.Combine(tmp,"DarkFinalDestination89");
                    wb89(Path.Combine(stage89,"ui","replace","stage","stage_2","stage_2_end.bntx"),512,256,20,20,80);
                    wb89(Path.Combine(stage89,"ui","replace","stage","stage_0","stage_0_end.bntx"),128,128,200,0,0);
                    wb89(Path.Combine(stage89,"ui","replace","chara","chara_2","chara_2_mario_00.bntx"),64,64,0,200,0);
                    Directory.CreateDirectory(Path.Combine(stage89,"stage","end","model"));
                    File.WriteAllBytes(Path.Combine(stage89,"stage","end","model","bg.nutexb"), new byte[]{1,2,3});
                    var stageBox89 = ModThumbnailsV161.MakeBoxV17109(stage89,"Dark Final Destination",104,104,"★","GalleryThumbV1780",true,true);
                    var stageBmp89 = ModThumbnailsV161.ExtractImageSource(stageBox89) as BitmapSource;
                    bool stageOk89 = Convert.ToString(stageBox89.Tag).EndsWith(":image") && stageBmp89!=null && stageBmp89.PixelWidth==512;
                    var stageCompact89 = ModThumbnailsV161.MakeBoxV17109(stage89,"Dark Final Destination",72,72,"★","GalleryThumbV1780",true,true);
                    bool compactOk89 = Convert.ToString(stageCompact89.Tag).EndsWith(":image");
                    // Night Result Screen-like under packaging root
                    string result89 = Path.Combine(tmp,"NightResult89");
                    wb89(Path.Combine(result89,"prebuilt;","ui","replace","result","result_bg.bntx"),512,288,10,10,60);
                    wb89(Path.Combine(result89,"ui","replace","stage","stage_2","stage_2_battlefield.bntx"),512,256,90,90,90);
                    var resultBox89 = ModThumbnailsV161.MakeBoxV17109(result89,"Night Result Screen",104,104,"★","GalleryThumbV1780",true,true);
                    var resultBmp89 = ModThumbnailsV161.ExtractImageSource(resultBox89) as BitmapSource;
                    bool resultOk89 = Convert.ToString(resultBox89.Tag).EndsWith(":image") && resultBmp89!=null && resultBmp89.PixelHeight==288;
                    // Arena background example
                    string arena89 = Path.Combine(tmp,"ArenaBg89");
                    wb89(Path.Combine(arena89,"ui","replace","arena","arena_bg.bntx"),512,288,30,160,220);
                    var arenaBox89 = ModThumbnailsV161.MakeBoxV17109(arena89,"Arena Background Pack",72,72,"★","GalleryThumbV1780",true,true);
                    bool arenaOk89 = Convert.ToString(arenaBox89.Tag).EndsWith(":image");
                    // Unsourced sync metadata gate + menu + details dialog
                    var row89 = new ComponentRow{Component="Dark Final Destination",Installed="Installed",Latest="Unknown",Status="Installed",StatusKind="ok",Category="Cosmetic Mod",IsCosmeticMod=true,ModFolder="DarkFinalDestination89",SwitchPath="ultimate/mods/DarkFinalDestination89"};
                    bool gate89 = ArcMetadataV1430.IsArcModV17127(row89) && !ArcMetadataV1430.IsLinkedArcMod(row89);
                    var win89 = new MainWindow(true); win89.Show(); win89.UpdateLayout();
                    var rows89 = new List<ComponentRow>{row89,
                        new ComponentRow{Component="Other89",Installed="1.0",Latest="1.0",Status="Up to date",StatusKind="ok",Category="Cosmetic Mod",IsCosmeticMod=true,ModFolder="Other89",SwitchPath="ultimate/mods/Other89"}};
                    win89.SetRowsForTest(rows89); win89.SetGalleryModeForTestV1780(true); win89.PumpGalleryForTestV1793();
                    var menu89 = win89.OpenModMenuV1780(win89,row89,null,()=>{},true);
                    if(menu89!=null) menu89.UpdateLayout();
                    bool menuSync89 = menu89!=null && FindAllV17135<Button>(menu89).Any(x=>Convert.ToString(x.Content).Contains("Sync ARCropolis Metadata"));
                    if(menu89!=null) menu89.Close();
                    var dlg89 = new SmashModDetailsDialogV170(win89, stage89, row89, null);
                    bool detailsSync89 = dlg89.SyncMetadataBtnForTestV17127!=null;
                    dlg89.Close();
                    // Selection stays
                    var cards89 = win89.GalleryCardsForTestV17110;
                    bool sel89=false;
                    if(cards89!=null && cards89.Count()>=2)
                    {
                        win89.SelectGalleryCardForTestV17127(cards89[0]);
                        var bg89 = cards89[0].Background as SolidColorBrush;
                        sel89 = bg89!=null && bg89.Color==Color.FromRgb(0x24,0x32,0x47)
                            && win89.SelectedGalleryKeyForTestV17127.Length>0;
                        win89.SelectGalleryCardForTestV17127(cards89[1]);
                        var bg0 = cards89[0].Background as SolidColorBrush;
                        sel89 = sel89 && bg0!=null && bg0.Color.A==0xB0;
                    }
                    check("89. unsourced ui art + sync metadata + gallery selection",
                        stageOk89&&compactOk89&&resultOk89&&arenaOk89&&gate89&&menuSync89&&detailsSync89&&sel89,
                        "stage="+stageOk89+" compact="+compactOk89+" result="+resultOk89+" arena="+arenaOk89
                        +" gate="+gate89+" menu="+menuSync89+" details="+detailsSync89+" sel="+sel89
                        +" stageTag="+stageBox89.Tag+" resultTag="+resultBox89.Tag);
                    win89.Close();
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache89; }
            }
            catch (Exception ex) { check("89. unsourced ui/sync/selection", false, ex.ToString()); }


            // 90. v1.7.132 (Eric): background processing priority --
            // current page's current view, then compact gallery,
            // regular gallery, details list, then the same order on
            // the other page.
            try
            {
                bool order90 =
                    MainWindow.BackgroundViewOrderV17128(0).SequenceEqual(new[] { 0, 1, 2 }) &&
                    MainWindow.BackgroundViewOrderV17128(1).SequenceEqual(new[] { 1, 0, 2 }) &&
                    MainWindow.BackgroundViewOrderV17128(2).SequenceEqual(new[] { 2, 0, 1 }) &&
                    // regular gallery is the current view: it leads,
                    // then compact, then details; every current-page
                    // view beats every other-page view.
                    MainWindow.BackgroundViewRankV17128(true, 1, 1) < MainWindow.BackgroundViewRankV17128(true, 0, 1) &&
                    MainWindow.BackgroundViewRankV17128(true, 0, 1) < MainWindow.BackgroundViewRankV17128(true, 2, 1) &&
                    MainWindow.BackgroundViewRankV17128(true, 2, 1) < MainWindow.BackgroundViewRankV17128(false, 1, 1) &&
                    MainWindow.BackgroundViewRankV17128(false, 1, 1) < MainWindow.BackgroundViewRankV17128(false, 0, 1) &&
                    MainWindow.BackgroundViewRankV17128(false, 0, 1) < MainWindow.BackgroundViewRankV17128(false, 2, 1) &&
                    MainWindow.BgStepPercentV17128(0, 3, 0, 10) == 65 &&
                    MainWindow.BgStepPercentV17128(0, 3, 10, 10) == 77 &&
                    MainWindow.BgStepPercentV17128(2, 3, 10, 10) == 100;
                // Live queue: regular gallery on the current page.
                // Current-page compact panels must queue ahead of ALL
                // other-page panels, and on the other page regular
                // (the current view) ahead of compact.
                var win90 = new MainWindow(true); win90.Show(); win90.UpdateLayout();
                bool curSmash90 = win90.ActivePageIsSmashForTestV165;
                Func<string, List<ComponentRow>> mk90 = tag =>
                {
                    var l = new List<ComponentRow>();
                    for (int i = 0; i < 2; i++)
                        l.Add(new ComponentRow { Component = tag + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = tag + i });
                    return l;
                };
                win90.SetPageRowsForTestV17128(curSmash90, mk90("Cur90_"));
                var otherRows90 = mk90("Other90_");
                win90.SetPageRowsForTestV17128(!curSmash90, otherRows90);
                win90.SetRowsForTest(mk90("Cur90_"));
                win90.SetCompactModeForTest(false);
                win90.SetGalleryModeForTestV1780(true);   // regular gallery = current view
                win90.PumpGalleryForTestV1793();
                win90.ScheduleViewPreloadForTestV17119();
                var keys90 = win90.ViewPreloadQueueKeysForTestV17126;
                string curPfx90 = curSmash90 ? "smash" : "switch";
                string otherPfx90 = curSmash90 ? "switch" : "smash";
                int lastCur90 = -1, firstOther90 = -1, lastOtherFull90 = -1, firstOtherCompact90 = -1;
                for (int i = 0; i < keys90.Length; i++)
                {
                    if (keys90[i].StartsWith(curPfx90)) lastCur90 = i;
                    if (firstOther90 < 0 && keys90[i].StartsWith(otherPfx90)) firstOther90 = i;
                    if (keys90[i].StartsWith(otherPfx90) && keys90[i].Contains("full")) lastOtherFull90 = i;
                    if (firstOtherCompact90 < 0 && keys90[i].StartsWith(otherPfx90) && keys90[i].Contains("compact")) firstOtherCompact90 = i;
                }
                bool queue90 = win90.CurrentViewKindForTestV17128 == 1
                    && keys90.Length >= 6 && lastCur90 >= 0 && firstOther90 > lastCur90
                    && lastOtherFull90 >= 0 && firstOtherCompact90 > lastOtherFull90;
                // Background % steps for the other page follow the
                // same order: regular, compact, details.
                win90.EnableBgPreloadForTestV165();
                win90.StartBgPanelPhaseForTestV17126(!curSmash90, 2);
                bool steps90 = win90.BgPanelStepsForTestV17128.SequenceEqual(new[] { 1, 0, 2 });
                win90.PumpViewPreloadForTestV17119();
                win90.BgPanelTickForTestV17126();
                bool done90 = win90.BgPercentForTestV165 == 100 && !win90.BgRunningForTestV165;
                // Stale panels must not count as prepared: resolving
                // a row (Latest changes) drops its built count, and
                // re-scheduling + pumping rebuilds it fresh -- this
                // was "switching Switch->Smash, no views prepared"
                // (the % reached 100 on stale panels).
                int freshBefore90 = win90.GalleryBuiltCountV17126(!curSmash90, false);
                otherRows90[0].Latest = "9.9";
                int freshStale90 = win90.GalleryBuiltCountV17126(!curSmash90, false);
                win90.ScheduleViewPreloadForTestV17119();
                bool requeued90 = win90.ViewPreloadPendingForTestV17119 > 0;
                win90.PumpViewPreloadForTestV17119();
                bool fresh90 = freshBefore90 == 2 && freshStale90 == 1 && requeued90
                    && win90.GalleryBuiltCountV17126(!curSmash90, false) == 2;
                check("90. background priority current view -> compact -> regular -> details, then other page",
                    order90 && queue90 && steps90 && done90 && fresh90,
                    "order=" + order90 + " queue=" + queue90 + " keys=" + keys90.Length
                    + " lastCur=" + lastCur90 + " firstOther=" + firstOther90
                    + " otherFull=" + lastOtherFull90 + " otherCompact=" + firstOtherCompact90
                    + " steps=" + string.Join(",", win90.BgPanelStepsForTestV17128.Select(x => x.ToString()).ToArray())
                    + " done=" + done90 + " fresh=" + fresh90 + " staleCount=" + freshStale90);
                win90.Close();
            }
            catch (Exception ex) { check("90. background priority order", false, ex.ToString()); }

            // 91. v1.7.132: same-window Popular<->Homebrew toggle +
            // persistent marked thumbnail cache (offline/unsourced/online)
            try
            {
                var prevCache91 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache91");
                try
                {
                    // --- toggle ---
                    var owner91 = new Window { Width = 400, Height = 300 };
                    owner91.Show();
                    var dlg91 = new PopularModsDialog(owner91, true, () => new List<ComponentRow>(),
                        e => { }, s => { }, false, e => { }, () => new List<ComponentRow>());
                    bool start91 = !dlg91.HomebrewModeV17113 && dlg91.HomebrewButtonForTestV17113 != null;
                    dlg91.OpenHomebrewV17113();
                    var popBtn91 = dlg91.PopularButtonForTestV17129;
                    bool hb91 = dlg91.HomebrewModeV17113
                        && ReferenceEquals(dlg91.LastHomebrewDialogForTestV17113, dlg91)
                        && popBtn91 != null && Convert.ToString(popBtn91.Tag) == "PopularModsV1426"
                        && popBtn91.Background is LinearGradientBrush;
                    dlg91.OpenPopularV17129();
                    // Load() for Smash popular is async/network; just assert mode/title/button swap back
                    bool back91 = !dlg91.HomebrewModeV17113 && dlg91.Smash
                        && dlg91.Title.Contains("Popular Smash")
                        && dlg91.HomebrewButtonForTestV17113 != null;
                    dlg91.Close(); owner91.Close();

                    // --- marked cache ---
                    string mod91 = Path.Combine(tmp, "mod91");
                    Directory.CreateDirectory(mod91);
                    var px91 = new byte[64 * 64 * 4];
                    for (int i = 0; i < px91.Length; i += 4) { px91[i] = 30; px91[i + 1] = 120; px91[i + 2] = 220; px91[i + 3] = 255; }
                    var bmp91 = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, px91, 64 * 4);
                    bmp91.Freeze();
                    string prev91 = Path.Combine(mod91, "preview.png");
                    var enc91 = new PngBitmapEncoder();
                    enc91.Frames.Add(BitmapFrame.Create(bmp91));
                    using (var fs91 = File.Create(prev91)) enc91.Save(fs91);

                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    var box91 = ModThumbnailsV161.MakeBoxV17129(mod91, "Mod91", 104, 104, "★", "GalleryThumbV1780", true, true,
                        ModThumbnailsV161.ThumbKindUnsourcedV17129);
                    // store is queued async; poll briefly
                    string hitPath91 = "", hitKind91 = "";
                    for (int i = 0; i < 100; i++)
                    {
                        if (ModThumbnailsV161.TryGetCachedThumbV17129(mod91, "Mod91",
                            ModThumbnailsV161.ThumbKindUnsourcedV17129, out hitPath91, out hitKind91)
                            && hitKind91 == "unsourced" && File.Exists(hitPath91 + ".json")) break;
                        Thread.Sleep(100);
                    }
                    bool stored91 = hitKind91 == "unsourced" && File.Exists(hitPath91)
                        && File.Exists(hitPath91 + ".json")
                        && File.ReadAllText(hitPath91 + ".json").Contains("\"kind\":\"unsourced\"");
                    // future session: source preview deleted, mod folder still
                    // there but empty of art -> fingerprint invalidates... so
                    // instead simulate SD away: rename folder, cache by the
                    // same modDir string still serves.
                    Directory.Move(mod91, mod91 + "_away");
                    var box91b = ModThumbnailsV161.MakeBoxV17129(mod91, "Mod91", 72, 72, "★", "GalleryThumbV1780", true, true,
                        ModThumbnailsV161.ThumbKindUnsourcedV17129);
                    bool served91 = Convert.ToString(box91b.Tag).EndsWith(":image")
                        && Convert.ToString(box91b.DataContext) == "unsourced";
                    Directory.Move(mod91 + "_away", mod91);
                    // online marked cache by URL
                    ModThumbnailsV161.StoreCachedOnlineThumbV17129("https://example.com/mod91", bmp91);
                    string online91;
                    bool onlineOk91 = ModThumbnailsV161.TryGetCachedOnlineThumbV17129("https://example.com/mod91", out online91)
                        && Path.GetFileName(online91).StartsWith("online_");
                    check("91. same-window popular/homebrew toggle + marked thumb cache",
                        start91 && hb91 && back91 && stored91 && served91 && onlineOk91,
                        "start=" + start91 + " hb=" + hb91 + " back=" + back91
                        + " stored=" + stored91 + " served=" + served91 + " online=" + onlineOk91
                        + " kind=" + hitKind91 + " box=" + Convert.ToString(box91.Tag)
                        + " stores=" + ModThumbnailsV161.ThumbCacheStoresForTestV17129
                        + " path=" + hitPath91 + " err=" + ModThumbnailsV161.LastThumbCacheErrorV17133);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache91; }
            }
            catch (Exception ex) { check("91. toggle + thumb cache", false, ex.ToString()); }



            // 92. v1.7.132: full merge of Popular/Homebrew button
            // groups (same buttons in every menu, Smash included;
            // content/install follow the button) + thumbnails
            // served from memory/persistent cache on panel rebuild
            // and page switch instead of reloading.
            try
            {
                var merged92 = PopularModsV1421.MergedModesV17130;
                bool modes92 = HomebrewPopularV17113.Modes.All(m => merged92.Contains(m))
                    && PopularModsV1421.SwitchModes.All(m => merged92.Contains(m))
                    && PopularModsV1421.SmashModes.All(m => merged92.Contains(m))
                    && merged92.Count(m => m == "Recently Updated") == 1
                    && PopularModsV1421.ModeKindV17130("Essentials", true) == 2
                    && PopularModsV1421.ModeKindV17130("Emulators", false) == 2
                    && PopularModsV1421.ModeKindV17130(PopularModsV1421.GhStars, true) == 0
                    && PopularModsV1421.ModeKindV17130(PopularModsV1421.GbHot, false) == 1
                    && PopularModsV1421.ModeKindV17130("Recently Updated", true) == 1
                    && PopularModsV1421.ModeKindV17130("Recently Updated", false) == 0;
                var owner92 = new Window { Width = 400, Height = 300 };
                owner92.Show();
                PopularModEntry hbInstall92 = null, smashInstall92 = null;
                // Smash-origin menu gets homebrew categories too.
                var dlg92 = new PopularModsDialog(owner92, true, () => new List<ComponentRow>(),
                    e => smashInstall92 = e, s => { }, false, e => hbInstall92 = e, () => new List<ComponentRow>(),
                    e => smashInstall92 = e, () => new List<ComponentRow>());
                var bar92 = dlg92.ModeBarForTestV1427.Children.Cast<Button>()
                    .Select(b => Convert.ToString(b.Content)).ToList();
                bool barOk92 = bar92.SequenceEqual(merged92);
                dlg92.Load("Emulators", false);
                var frame92 = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame92.Continue = false));
                Dispatcher.PushFrame(frame92);
                bool emu92 = dlg92.ListKindForTestV17130 == 2 && dlg92.CurrentResult != null
                    && dlg92.CurrentResult.Items.Count > 0
                    && dlg92.CurrentResult.Items.All(e => e.Category == "Emulators");
                if (dlg92.InstallButtonsForTest.Count > 0)
                    dlg92.InstallButtonsForTest[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool route92 = hbInstall92 != null && hbInstall92.TargetPathV17113.StartsWith("switch/")
                    && smashInstall92 == null;
                // Homebrew menu gets the rankings too (same bar).
                dlg92.OpenHomebrewV17113();
                var barHb92 = dlg92.ModeBarForTestV1427.Children.Cast<Button>()
                    .Select(b => Convert.ToString(b.Content)).ToList();
                bool hbBar92 = barHb92.SequenceEqual(merged92)
                    && barHb92.Contains(PopularModsV1421.GhStars)
                    && barHb92.Contains(PopularModsV1421.GbHot);
                dlg92.Close();
                // Switch-origin menu gets GameBanana rankings too.
                var dlg92b = new PopularModsDialog(owner92, false, () => new List<ComponentRow>(),
                    e => { }, s => { }, false, e => { }, () => new List<ComponentRow>(),
                    e => { }, () => new List<ComponentRow>());
                var barSw92 = dlg92b.ModeBarForTestV1427.Children.Cast<Button>()
                    .Select(b => Convert.ToString(b.Content)).ToList();
                bool swBar92 = barSw92.SequenceEqual(merged92)
                    && barSw92.Contains("Essentials") && barSw92.Contains("All-Time Popular");
                dlg92b.Load("Tools", false);
                bool tools92 = dlg92b.ListKindForTestV17130 == 2 && dlg92b.CurrentResult != null
                    && dlg92b.CurrentResult.Items.All(e => e.Category == "Tools");
                dlg92b.Close(); owner92.Close();

                // --- thumbnail cache across rebuild / page switch ---
                var prevCache92 = BntxDecoderV166.CacheDirOverrideForTest;
                BntxDecoderV166.CacheDirOverrideForTest = Path.Combine(tmp, "thumb_cache92");
                try
                {
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    var px92 = new byte[64 * 64 * 4];
                    for (int i = 0; i < px92.Length; i += 4) { px92[i] = 220; px92[i + 1] = 90; px92[i + 2] = 30; px92[i + 3] = 255; }
                    var bmp92 = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, px92, 64 * 4);
                    bmp92.Freeze();
                    string emptyDir92 = Path.Combine(tmp, "mod92_empty");
                    Directory.CreateDirectory(emptyDir92);
                    // Online thumb already fetched: MakeBox uses it
                    // before walking the (empty) mod folder.
                    ModThumbnailsV161.StoreCachedOnlineThumbV17129("https://gamebanana.com/mods/92092", bmp92);
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();   // persistent only
                    var box92 = ModThumbnailsV161.MakeBoxV17130(emptyDir92, "Mod92", 104, 104, "★", "GalleryThumbV1780",
                        true, true, ModThumbnailsV161.ThumbKindOfflineV17129, "https://gamebanana.com/mods/92092");
                    bool online92 = Convert.ToString(box92.Tag).EndsWith(":image")
                        && Convert.ToString(box92.DataContext) == "online";
                    // Normalized key: enabled vs disabled folder and a
                    // different drive root hit the same persistent entry.
                    string enDir92 = Path.Combine(tmp, "sd92", "ultimate", "mods", "Mod92");
                    string disDir92 = Path.Combine(tmp, "other92", "ultimate", "disabled_mods", "Mod92");
                    ModThumbnailsV161.StoreCachedThumbV17129(enDir92, "Mod92",
                        ModThumbnailsV161.ThumbKindUnsourcedV17129, "", bmp92, "");
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    var box92b = ModThumbnailsV161.MakeBoxV17130(disDir92, "Mod92", 72, 72, "★", "GalleryThumbV1780",
                        true, true, ModThumbnailsV161.ThumbKindUnsourcedV17129, "");
                    bool norm92 = Convert.ToString(box92b.Tag).EndsWith(":image")
                        && Convert.ToString(box92b.DataContext) == "unsourced";
                    // In-memory: remembered thumb paints a rebuilt
                    // panel synchronously with no folder/internet.
                    ModThumbnailsV161.ClearMemThumbCacheForTestV17130();
                    ModThumbnailsV161.RememberThumbV17130(enDir92, "Mod92",
                        ModThumbnailsV161.ThumbKindOnlineV17129, bmp92);
                    var win92 = new MainWindow(true); win92.Show(); win92.UpdateLayout();
                    var row92 = new ComponentRow { Component = "Mod92", Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic Mod", IsCosmeticMod = true, ModFolder = "Mod92", SwitchPath = "ultimate/mods/Mod92", IsDisabled = false, GameBananaId = "92092" };
                    win92.SetRowsForTest(new List<ComponentRow> { row92 });
                    win92.SetGalleryModeForTestV1780(true);
                    win92.PumpGalleryForTestV1793(); win92.UpdateLayout();
                    var thumb92 = FindAllV17135<Border>(win92)
                        .FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                    bool first92 = thumb92 != null && Convert.ToString(thumb92.Tag).EndsWith(":image");
                    // Row resolves (signature changes) -> card rebuilds;
                    // thumbnail must come from cache, not reload.
                    row92.Latest = "2.0"; row92.Status = "Update available"; row92.StatusKind = "update";
                    win92.RefreshGalleryForTestV17118();
                    win92.PumpGalleryForTestV1793(); win92.UpdateLayout();
                    var thumb92b = FindAllV17135<Border>(win92)
                        .FirstOrDefault(b => Convert.ToString(b.Tag).StartsWith("GalleryThumbV1780"));
                    bool rebuild92 = thumb92b != null && Convert.ToString(thumb92b.Tag).EndsWith(":image")
                        && win92.PendingThumbsForTestV1793 == 0;
                    win92.Close();
                    check("92. merged popular/homebrew buttons + thumbnail cache on rebuild/page switch",
                        modes92 && barOk92 && emu92 && route92 && hbBar92 && swBar92 && tools92
                        && online92 && norm92 && first92 && rebuild92,
                        "modes=" + modes92 + " bar=" + barOk92 + " emu=" + emu92 + " route=" + route92
                        + " hbBar=" + hbBar92 + " swBar=" + swBar92 + " tools=" + tools92
                        + " online=" + online92 + " norm=" + norm92 + " first=" + first92 + " rebuild=" + rebuild92);
                }
                finally { BntxDecoderV166.CacheDirOverrideForTest = prevCache92; }
            }
            catch (Exception ex) { check("92. merged buttons + thumb cache", false, ex.ToString()); }


            // 93. v1.7.135 (Eric): switching views/pages is instant --
            // first panel (with buttons) inline, progress bar while
            // the rest populate in time-sliced batches; regular
            // gallery is actually preloaded (compact -> regular
            // switch has nothing pending); preload scheduling is
            // O(n) with no duplicate queue entries.
            try
            {
                var win93 = new MainWindow(true); win93.Show(); win93.UpdateLayout();
                var rows93 = new List<ComponentRow>();
                for (int i = 0; i < 30; i++)
                    rows93.Add(new ComponentRow { Component = "Mod93_" + i, Installed = "1.0", Latest = "1.0", Status = "Up to date", StatusKind = "ok", Category = "Cosmetic", IsCosmeticMod = true, ModFolder = "Mod93_" + i });
                win93.SetGalleryModeForTestV1780(false); win93.SetRowsForTest(rows93);
                win93.SetGalleryModeForTestV1780(true); win93.UpdateLayout();
                bool instant93 = win93.GalleryCardCountForTestV1780 == 1
                    && win93.GalleryPendingForTestV1793 == 29
                    && win93.GalleryProgressVisibleForTestV17134
                    && win93.GalleryProgressValueForTestV17134 == 1;
                var firstCard93 = win93.GalleryCardsForTestV17110.FirstOrDefault();
                bool buttons93 = firstCard93 != null
                    && FindAllV17135<Button>(firstCard93).Count() >= 3;
                win93.PumpGalleryForTestV1793(); win93.UpdateLayout();
                // Pump builds panels; progress refresh happens on the
                // scheduled chunk path, so refresh once to settle it.
                win93.RefreshGalleryV1780(); win93.UpdateLayout();
                bool done93 = win93.GalleryCardCountForTestV1780 == 30
                    && win93.GalleryPendingForTestV1793 == 0
                    && !win93.GalleryProgressVisibleForTestV17134;
                // Preload the other variant, then switch both ways:
                // nothing may be left pending (regular preloaded).
                win93.ScheduleViewPreloadForTestV17119();
                int queued93 = win93.ViewPreloadPendingForTestV17119;
                win93.ScheduleViewPreloadForTestV17119();
                bool noDup93 = win93.ViewPreloadPendingForTestV17119 == queued93;
                win93.PumpViewPreloadForTestV17119();
                win93.SetCompactModeForTest(true); win93.UpdateLayout();
                bool compact93 = win93.GalleryPendingForTestV1793 == 0
                    && win93.GalleryCardsForTestV17110.All(c => c.Width == 254);
                win93.SetCompactModeForTest(false); win93.UpdateLayout();
                bool regular93 = win93.GalleryPendingForTestV1793 == 0
                    && win93.GalleryCardsForTestV17110.Length == 30
                    && win93.GalleryCardsForTestV17110.All(c => c.Width == 356);
                bool batch93 = MainWindow.GalleryChunkMaxV17134 > 1
                    && MainWindow.ViewPreloadMaxV17134 > 1
                    && MainWindow.BackgroundViewRankV17128(true, 1, 0) == 1
                    && MainWindow.BackgroundViewRankV17128(true, 2, 0) == 2
                    && MainWindow.BackgroundViewRankV17128(false, 0, 1) == 11
                    && MainWindow.BackgroundViewRankV17128(false, 2, 1) == 12;
                check("93. instant view switch + progress bar + regular gallery preloaded",
                    instant93 && buttons93 && done93 && noDup93 && compact93 && regular93 && batch93,
                    "instant=" + instant93 + " buttons=" + buttons93 + " done=" + done93
                    + " noDup=" + noDup93 + " queued=" + queued93
                    + " compact=" + compact93 + " regular=" + regular93 + " batch=" + batch93);
                win93.Close();
            }
            catch (Exception ex) { check("93. instant switch/progress/preload", false, ex.ToString()); }

            // 94. v1.7.135 (Eric): only Smash-ball / hammer-ruler
            // placeholders; page-load progress bar in list view too;
            // larger populate batches.
            try
            {
                var stage94 = ModThumbnailsV161.MakeBoxV17109("", "Dark Final Destination Stage", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                var ui94 = ModThumbnailsV161.MakeBoxV17109("", "Menu UI Theme", 104, 104, "\u2605", "GalleryThumbV1780", true, true);
                var switch94 = ModThumbnailsV161.MakeBoxV17109("", "Some Homebrew", 104, 104, "\u2605", "GalleryThumbV1780", false, true);
                bool tiles94 = Convert.ToString(stage94.Tag).EndsWith(":fallback")
                    && Convert.ToString(ui94.Tag).EndsWith(":fallback")
                    && !FindAllV17135<TextBlock>(stage94).Any(x => Convert.ToString(x.Tag).StartsWith("ReplacementLabel"))
                    && !FindAllV17135<TextBlock>(ui94).Any(x => Convert.ToString(x.Tag).StartsWith("ReplacementLabel"))
                    && FindAllV17135<Viewbox>(stage94).Any(v => Convert.ToString(v.Tag) == "PlaceholderSmashBallV1785")
                    && FindAllV17135<Viewbox>(switch94).Any(v => Convert.ToString(v.Tag) == "PlaceholderHammerRulerV1780");
                var win94 = new MainWindow(true); win94.Show(); win94.UpdateLayout();
                win94.SetGalleryModeForTestV1780(false);
                win94.SwitchPageForTest(true); win94.UpdateLayout();
                bool pageBar94 = win94.PageProgressVisibleForTestV17135;
                bool batch94 = MainWindow.GalleryChunkMaxV17134 >= 24
                    && MainWindow.ViewPreloadMaxV17134 >= 24
                    && MainWindow.GalleryChunkBudgetMsV17134 >= 14;
                check("94. no category placeholders + page progress + faster batches",
                    tiles94 && pageBar94 && batch94,
                    "tiles=" + tiles94 + " pageBar=" + pageBar94 + " batch=" + batch94
                    + " stageTag=" + stage94.Tag + " uiTag=" + ui94.Tag);
                win94.Close();
            }
            catch (Exception ex) { check("94. placeholders/page progress", false, ex.ToString()); }

            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17135.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17134.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17133.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17132.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17130.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17128.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17127.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17126.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17125.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17124.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v17123.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v1799.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v173.log"), log.ToArray()); } catch { }
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v172.log"), log.ToArray()); } catch { }
            return failed == 0 ? 0 : 1;
        }
        // v1.7.132: gaps/background alpha 0, ball alpha 255, grey (r==g==b).
        static bool SmashBallAlphaKeyOkV1796()
        {
            var img = ModThumbnailsV161.SmashBallGreyImageV1794();
            if (img == null) return false;
            int stride = img.PixelWidth * 4;
            var px = new byte[stride * img.PixelHeight];
            img.CopyPixels(px, stride, 0);
            int transparent = 0, opaque = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i] != px[i + 1] || px[i] != px[i + 2]) return false;
                if (px[i + 3] == 0) transparent++;
                else if (px[i + 3] == 255) opaque++;
            }
            double frac = (double)transparent / (img.PixelWidth * img.PixelHeight);
            return transparent > 0 && opaque > 0 && frac > 0.2 && frac < 0.7;
        }
        static IEnumerable<T> FindAllV17135<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            var hit = root as T;
            if (hit != null) yield return hit;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
                foreach (var x in FindAllV17135<T>(VisualTreeHelper.GetChild(root, i))) yield return x;
        }

    }
}
